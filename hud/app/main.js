// @ts-check
const { app, BrowserWindow, Tray, Menu, nativeImage, ipcMain } = require('electron');
const path = require('path');
const fs = require('fs');
const { execFile } = require('child_process');
const { startSidecar, stopSidecar, stopSidecarSync, isSidecarRunning } = require('./sidecar');

/** @type {BrowserWindow | null} */
let mainWindow = null;
/** @type {BrowserWindow | null} */
let overlayWindow = null;
/** @type {Tray | null} */
let tray = null;
let isQuitting = false;

function createWindow() {
  mainWindow = new BrowserWindow({
    width: 480,
    height: 720,
    minWidth: 360,
    minHeight: 400,
    title: 'NutsIQ HUD',
    backgroundColor: '#0b1411',
    titleBarStyle: 'hiddenInset',
    trafficLightPosition: { x: 12, y: 12 },
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
      preload: path.join(__dirname, 'preload.js'),
    },
  });

  mainWindow.loadFile(path.join(__dirname, 'renderer', 'index.html'));

  // Hide to tray instead of quitting when the user closes the window.
  mainWindow.on('close', (e) => {
    if (!isQuitting) {
      e.preventDefault();
      mainWindow.hide();
    }
  });

  mainWindow.on('closed', () => {
    mainWindow = null;
    closeOverlay();
  });

  // Open DevTools in development.
  if (process.env.NODE_ENV === 'development') {
    mainWindow.webContents.openDevTools({ mode: 'detach' });
  }
}

// ── Tray icon ──
function createTray() {
  const trayIconPath = path.join(__dirname, 'build', 'tray-icon.png');
  const icon = nativeImage.createFromPath(trayIconPath).resize({ width: 18, height: 18 });
  tray = new Tray(icon);
  tray.setToolTip('NutsIQ HUD');

  const contextMenu = Menu.buildFromTemplate([
    {
      label: 'Show NutsIQ HUD',
      click: () => {
        if (mainWindow) { mainWindow.show(); mainWindow.focus(); }
        else createWindow();
      },
    },
    {
      label: 'Toggle Overlay',
      click: () => { if (overlayWindow) closeOverlay(); else createOverlay(); },
    },
    { type: 'separator' },
    {
      label: 'Quit',
      click: () => { isQuitting = true; app.quit(); },
    },
  ]);

  tray.setContextMenu(contextMenu);

  // Click on tray icon shows the main window.
  tray.on('click', () => {
    if (mainWindow) { mainWindow.show(); mainWindow.focus(); }
    else createWindow();
  });
}

app.whenReady().then(async () => {
  await startSidecar();
  createTray();
  createWindow();
  // Auto-open the overlay on launch.
  createOverlay();

  app.on('activate', () => {
    if (mainWindow) { mainWindow.show(); mainWindow.focus(); }
    else createWindow();
  });
});

// With a tray icon, keep running when all windows are closed.
// Quit only happens via tray > Quit, Cmd+Q, or signal.
app.on('window-all-closed', () => {
  // On non-macOS without tray, quit.
  if (process.platform !== 'darwin' && !tray) {
    isQuitting = true;
    stopSidecar().then(() => app.quit());
  }
});

// Safety net: before-quit fires on Cmd+Q, dock quit, etc.
app.on('before-quit', async (e) => {
  if (!isQuitting) {
    isQuitting = true;
    e.preventDefault();
    await stopSidecar();
    app.quit();
  }
});

// Last resort: synchronous kill on process exit (no async allowed here).
process.on('exit', () => {
  stopSidecarSync();
});

// Handle SIGINT/SIGTERM (e.g. Ctrl+C in terminal).
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, async () => {
    if (!isQuitting) {
      isQuitting = true;
      await stopSidecar();
    }
    app.quit();
  });
}

// Allow renderer to query sidecar status.
ipcMain.handle('sidecar-status', () => {
  return isSidecarRunning();
});

// --- Overlay window ---
function createOverlay() {
  if (overlayWindow) {
    overlayWindow.focus();
    return;
  }

  overlayWindow = new BrowserWindow({
    width: 1000,
    height: 700,
    transparent: true,
    frame: false,
    hasShadow: false,
    resizable: true,
    skipTaskbar: true,
    title: 'NutsIQ Overlay',
    backgroundColor: '#00000000', // required for macOS transparency
    show: false, // wait until ready-to-show
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
      preload: path.join(__dirname, 'preload.js'),
    },
  });

  overlayWindow.loadFile(path.join(__dirname, 'renderer', 'overlay.html'));

  // Show only once content is ready.
  overlayWindow.once('ready-to-show', () => {
    overlayWindow.show();
    // 'screen-saver' level: above fullscreen apps (e.g. Winamax).
    overlayWindow.setAlwaysOnTop(true, 'screen-saver');
    // Start tracking the Winamax table window position.
    startTracking();
  });

  // Click-through by default: transparent areas pass clicks to Winamax.
  // { forward: true } keeps mousemove events so the renderer can detect
  // when the cursor enters a stat box and toggle interactivity via IPC.
  overlayWindow.setIgnoreMouseEvents(true, { forward: true });

  overlayWindow.on('closed', () => {
    overlayWindow = null;
  });

  if (process.env.NODE_ENV === 'development') {
    overlayWindow.webContents.openDevTools({ mode: 'detach' });
  }
}

function closeOverlay() {
  stopTracking();
  if (overlayWindow) {
    overlayWindow.close();
    overlayWindow = null;
  }
}

ipcMain.handle('overlay-toggle', () => {
  if (overlayWindow) {
    closeOverlay();
  } else {
    createOverlay();
  }
});

ipcMain.handle('overlay-close', () => {
  closeOverlay();
});

// Toggle click-through: renderer calls this on mouseenter/mouseleave of stat boxes.
ipcMain.on('overlay-ignore-mouse', (_event, ignore) => {
  if (!overlayWindow || overlayWindow.isDestroyed()) return;
  if (ignore) {
    overlayWindow.setIgnoreMouseEvents(true, { forward: true });
  } else {
    overlayWindow.setIgnoreMouseEvents(false);
  }
});

// ─────────────────────────────────────────────────
// Winamax window auto-detection & overlay tracking
// ─────────────────────────────────────────────────
const TRACK_INTERVAL_MS = 1500;
/** @type {ReturnType<typeof setInterval> | null} */
let trackTimer = null;
/** @type {{ x: number, y: number, w: number, h: number } | null} */
let lastBounds = null;

// Swift helper binary for macOS (CGWindowListCopyWindowInfo — no Accessibility permission).
const DETECT_SWIFT_SRC = path.join(__dirname, 'detect-window.swift');
/** @type {string | null} */
let detectBinPath = null;

/**
 * Ensure the Swift detect-window helper binary is available.
 * - Packaged mode: pre-compiled binary in resources.
 * - Dev mode: compile from source, cache in userData.
 * @param {(ready: boolean) => void} cb
 */
function ensureDetectBinary(cb) {
  if (detectBinPath) { cb(true); return; }

  // In packaged mode, use the pre-compiled binary from resources.
  if (app.isPackaged) {
    const bundledBin = path.join(process.resourcesPath, 'sidecar', 'detect-window');
    if (fs.existsSync(bundledBin)) {
      try { fs.chmodSync(bundledBin, 0o755); } catch { /* ignore */ }
      detectBinPath = bundledBin;
      cb(true);
    } else {
      console.warn('[tracking] Bundled detect-window not found in resources.');
      cb(false);
    }
    return;
  }

  // Dev mode: compile from source.
  const binDir = app.getPath('userData');
  const binPath = path.join(binDir, 'detect-window');

  // Reuse existing binary if it's newer than the source.
  try {
    const srcMtime = fs.statSync(DETECT_SWIFT_SRC).mtimeMs;
    const binMtime = fs.statSync(binPath).mtimeMs;
    if (binMtime >= srcMtime) {
      detectBinPath = binPath;
      cb(true);
      return;
    }
  } catch { /* needs compilation */ }

  if (!fs.existsSync(binDir)) fs.mkdirSync(binDir, { recursive: true });
  console.log('[tracking] Compiling detect-window helper…');

  execFile('swiftc', [DETECT_SWIFT_SRC, '-o', binPath, '-O', '-framework', 'CoreGraphics'], { timeout: 60000 }, (err) => {
    if (err) {
      console.error('[tracking] Swift compilation failed:', err.message);
      cb(false);
      return;
    }
    console.log('[tracking] detect-window compiled:', binPath);
    detectBinPath = binPath;
    cb(true);
  });
}

function startTracking() {
  if (trackTimer) return;
  lastBounds = null;

  if (process.platform === 'darwin') {
    // Compile the Swift helper first, then start polling.
    ensureDetectBinary((ready) => {
      if (!ready) {
        console.warn('[tracking] Swift helper not available — overlay will not auto-track.');
        return;
      }
      trackOnce();
      trackTimer = setInterval(trackOnce, TRACK_INTERVAL_MS);
    });
  } else {
    // Windows: no compilation needed.
    trackOnce();
    trackTimer = setInterval(trackOnce, TRACK_INTERVAL_MS);
  }
}

function stopTracking() {
  if (trackTimer) {
    clearInterval(trackTimer);
    trackTimer = null;
  }
  lastBounds = null;
}

function trackOnce() {
  if (!overlayWindow) { stopTracking(); return; }
  detectWinamaxBounds((bounds) => {
    if (!overlayWindow || !bounds) return;
    // Only move/resize if the bounds actually changed.
    if (
      lastBounds &&
      lastBounds.x === bounds.x &&
      lastBounds.y === bounds.y &&
      lastBounds.w === bounds.w &&
      lastBounds.h === bounds.h
    ) {
      return;
    }
    lastBounds = bounds;
    overlayWindow.setBounds({ x: bounds.x, y: bounds.y, width: bounds.w, height: bounds.h });
  });
}

/**
 * Detect the Winamax poker table window bounds.
 * @param {(bounds: { x: number, y: number, w: number, h: number } | null) => void} cb
 */
function detectWinamaxBounds(cb) {
  if (process.platform === 'darwin') {
    detectWinamaxBoundsMac(cb);
  } else if (process.platform === 'win32') {
    detectWinamaxBoundsWin(cb);
  } else {
    cb(null);
  }
}

// ── macOS: Swift binary using CGWindowListCopyWindowInfo (no permission needed) ──
function detectWinamaxBoundsMac(cb) {
  if (!detectBinPath) { cb(null); return; }

  execFile(detectBinPath, [], { timeout: 3000 }, (err, stdout) => {
    if (err) { cb(null); return; }
    try {
      /** @type {{ x: number, y: number, w: number, h: number }[]} */
      const wins = JSON.parse(stdout.trim());
      if (wins.length === 0) { cb(null); return; }
      // Already sorted largest first by the Swift helper.
      cb(wins[0]);
    } catch {
      cb(null);
    }
  });
}

// ── Windows: PowerShell + user32.dll ──
function detectWinamaxBoundsWin(cb) {
  // PowerShell script that finds the Winamax table window bounds.
  const ps = `
    Add-Type @"
      using System;
      using System.Runtime.InteropServices;
      using System.Text;
      using System.Collections.Generic;
      public class WinFinder {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        public static List<string> Results = new List<string>();
        public static bool Callback(IntPtr hWnd, IntPtr lParam) {
          if (!IsWindowVisible(hWnd)) return true;
          int len = GetWindowTextLength(hWnd);
          if (len == 0) return true;
          var sb = new StringBuilder(len + 1);
          GetWindowText(hWnd, sb, sb.Capacity);
          string title = sb.ToString();
          if (title.IndexOf("Winamax", StringComparison.OrdinalIgnoreCase) < 0) return true;
          RECT r;
          GetWindowRect(hWnd, out r);
          int w = r.Right - r.Left; int h = r.Bottom - r.Top;
          if (w > 600 && h > 400) {
            Results.Add(title + "|" + r.Left + "," + r.Top + "," + w + "," + h);
          }
          return true;
        }
      }
"@
    [WinFinder]::EnumWindows([WinFinder+EnumWindowsProc]{ param($h,$l) [WinFinder]::Callback($h,$l) }, [IntPtr]::Zero)
    if ([WinFinder]::Results.Count -gt 0) {
      [WinFinder]::Results | Sort-Object { $_.Split('|')[1].Split(',') | ForEach-Object { [int]$_ } | Measure-Object -Sum | Select-Object -Expand Sum } -Descending | Select-Object -First 1
    }
  `;

  execFile('powershell', ['-NoProfile', '-Command', ps], { timeout: 3000 }, (err, stdout) => {
    if (err) { cb(null); return; }
    try {
      const line = stdout.trim();
      if (!line) { cb(null); return; }
      const parts = line.split('|');
      if (parts.length < 2) { cb(null); return; }
      const [x, y, w, h] = parts[1].split(',').map(Number);
      cb({ x, y, w, h });
    } catch {
      cb(null);
    }
  });
}

// --- HUD config persistence ---
const CONFIG_DIR = path.join(app.getPath('appData'), 'NutsIQ');
const CONFIG_PATH = path.join(CONFIG_DIR, 'hud-config.json');

ipcMain.handle('config-load', () => {
  try {
    if (fs.existsSync(CONFIG_PATH)) {
      return JSON.parse(fs.readFileSync(CONFIG_PATH, 'utf-8'));
    }
  } catch (e) {
    console.error('[config] Failed to load:', e.message);
  }
  return null;
});

ipcMain.handle('config-save', (_event, config) => {
  try {
    if (!fs.existsSync(CONFIG_DIR)) fs.mkdirSync(CONFIG_DIR, { recursive: true });
    fs.writeFileSync(CONFIG_PATH, JSON.stringify(config, null, 2), 'utf-8');
    // Forward config changes to overlay window.
    if (overlayWindow && !overlayWindow.isDestroyed()) {
      overlayWindow.webContents.send('config-changed', config);
    }
    return true;
  } catch (e) {
    console.error('[config] Failed to save:', e.message);
    return false;
  }
});
