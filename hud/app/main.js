// @ts-check
const {
  app,
  BrowserWindow,
  Tray,
  Menu,
  nativeImage,
  ipcMain,
  dialog,
  systemPreferences,
} = require("electron");
const path = require("path");
const fs = require("fs");
const { execFile } = require("child_process");
const {
  startSidecar,
  stopSidecar,
  stopSidecarSync,
  isSidecarRunning,
  onSidecarStatus,
} = require("./sidecar");
const { registerAuthIpc, handleDeepLink } = require("./auth");
const { autoUpdater } = require("electron-updater");

/** @type {BrowserWindow | null} */
let mainWindow = null;
/** @type {Map<string, { window: BrowserWindow, bounds: { x: number, y: number, w: number, h: number } }>} */
const overlayWindows = new Map();
/** @type {Tray | null} */
let tray = null;

// ── Main-process log ring buffer ──
const LOG_RING_MAX = 500;
/** @type {{ ts: string, level: string, text: string }[]} */
const logRing = [];

function pushLog(level, text) {
  const ts = new Date().toISOString();
  logRing.push({ ts, level, text });
  if (logRing.length > LOG_RING_MAX) logRing.shift();
}

// Intercept main-process console so entries land in the ring buffer.
const _origLog = console.log.bind(console);
const _origWarn = console.warn.bind(console);
const _origError = console.error.bind(console);

console.log = (...args) => {
  _origLog(...args);
  pushLog("OUT", args.join(" "));
};
console.warn = (...args) => {
  _origWarn(...args);
  pushLog("WARN", args.join(" "));
};
console.error = (...args) => {
  _origError(...args);
  pushLog("ERR", args.join(" "));
};
let isQuitting = false;

function createWindow() {
  // Adapt companion size to the screen — stays a narrow side panel.
  const { screen } = require("electron");
  const { width: sw, height: sh } = screen.getPrimaryDisplay().workAreaSize;
  const w = Math.round(Math.min(1200, Math.max(480, sw * 0.4)));
  const h = Math.round(Math.min(sh * 0.9, Math.max(600, sh * 0.75)));

  mainWindow = new BrowserWindow({
    width: w,
    height: h,
    minWidth: 480,
    minHeight: 400,
    title: "NutsIQ HUD",
    backgroundColor: "#0b1411",
    titleBarStyle: "hiddenInset",
    trafficLightPosition: { x: 12, y: 12 },
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
      preload: path.join(__dirname, "preload.js"),
    },
  });

  mainWindow.loadFile(path.join(__dirname, "renderer", "index.html"));

  // Hide to tray instead of quitting when the user closes the window.
  // Also close overlays — user can reopen from tray.
  mainWindow.on("close", (e) => {
    if (!isQuitting) {
      e.preventDefault();
      mainWindow.hide();
      closeAllOverlays();
      stopTracking();
    }
  });

  mainWindow.on("closed", () => {
    mainWindow = null;
    closeAllOverlays();
  });

  // Open DevTools in development.
  if (process.env.NODE_ENV === "development") {
    mainWindow.webContents.openDevTools({ mode: "detach" });
  }
}

// ── Tray icon ──
function createTray() {
  const trayIconPath = path.join(__dirname, "build", "tray-icon.png");
  const icon = nativeImage
    .createFromPath(trayIconPath)
    .resize({ width: 18, height: 18 });
  tray = new Tray(icon);
  tray.setToolTip("NutsIQ HUD");

  const contextMenu = Menu.buildFromTemplate([
    {
      label: "Show NutsIQ HUD",
      click: () => {
        if (mainWindow) {
          mainWindow.show();
          mainWindow.focus();
        } else createWindow();
        startTracking();
      },
    },
    {
      label: "Toggle Overlay",
      click: () => {
        if (overlayWindows.size > 0) {
          closeAllOverlays();
          stopTracking();
        } else startTracking();
      },
    },
    { type: "separator" },
    {
      label: "Quit",
      click: () => {
        isQuitting = true;
        app.quit();
      },
    },
  ]);

  tray.setContextMenu(contextMenu);

  // Click on tray icon shows the main window and restarts overlay tracking.
  tray.on("click", () => {
    if (mainWindow) {
      mainWindow.show();
      mainWindow.focus();
    } else createWindow();
    startTracking();
  });
}

// Register deep link protocol (nutsiq://).
if (process.defaultApp) {
  // Dev mode: register with the full path.
  if (process.argv.length >= 2)
    app.setAsDefaultProtocolClient("nutsiq", process.execPath, [
      path.resolve(process.argv[1]),
    ]);
} else {
  app.setAsDefaultProtocolClient("nutsiq");
}

// Handle deep link on macOS (open-url fires when app is already running).
app.on("open-url", (event, url) => {
  event.preventDefault();
  handleDeepLink(app, url);
});

app.whenReady().then(async () => {
  // Prompt for Accessibility permission (needed to read Winamax window titles
  // via AXUIElement — without it, overlays fall back to CGWindowList titles).
  // Non-blocking: the app continues regardless; permission is picked up on next poll.
  if (process.platform === "darwin") {
    const trusted = systemPreferences.isTrustedAccessibilityClient(true);
    if (!trusted) {
      console.log("[a11y] Accessibility not granted — macOS prompt triggered.");
      dialog
        .showMessageBox({
          type: "info",
          title: "Permission recommandée",
          message:
            "NutsIQ HUD fonctionne mieux avec la permission Accessibilité",
          detail:
            "Sans cette permission, les overlays peuvent ne pas distinguer vos tables.\n\n" +
            "Activez NutsIQ HUD dans :\nRéglages Système → Confidentialité → Accessibilité\n\n" +
            "Vous pouvez le faire maintenant sans quitter l'application.",
          buttons: ["Ouvrir les réglages", "OK"],
          defaultId: 1,
          cancelId: 1,
          noLink: true,
        })
        .then(({ response }) => {
          if (response === 0) {
            const { shell } = require("electron");
            shell.openExternal(
              "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility",
            );
          }
        });
    }
  }

  registerAuthIpc(app, () => mainWindow);
  await startSidecar();
  createTray();
  createWindow();
  // Start tracking — overlays appear automatically when Winamax table windows are detected.
  startTracking();

  // Start periodic HUD→Backend sync.
  startSyncTimer();

  // ── Auto-update (only in packaged mode) ──
  if (app.isPackaged) {
    autoUpdater.autoDownload = true;
    autoUpdater.autoInstallOnAppQuit = true;
    autoUpdater.logger = console;

    autoUpdater.on("update-available", (info) => {
      console.log("[updater] Update available:", info.version);
      if (mainWindow && !mainWindow.isDestroyed()) {
        mainWindow.webContents.send("update-status", "available", info.version);
      }
    });

    autoUpdater.on("update-downloaded", (info) => {
      console.log("[updater] Update downloaded:", info.version);
      if (mainWindow && !mainWindow.isDestroyed()) {
        mainWindow.webContents.send(
          "update-status",
          "downloaded",
          info.version,
        );
      }
    });

    autoUpdater.on("error", (err) => {
      console.error("[updater] Error:", err.message);
    });

    autoUpdater.checkForUpdatesAndNotify().catch((e) => {
      console.warn("[updater] Check failed:", e.message);
    });
  }

  // Forward sidecar lifecycle events to the companion renderer.
  onSidecarStatus((event, detail) => {
    console.log(`[sidecar-status] ${event}${detail ? ": " + detail : ""}`);
    if (mainWindow && !mainWindow.isDestroyed()) {
      mainWindow.webContents.send("sidecar-status", event, detail);
    }
  });

  app.on("activate", () => {
    if (mainWindow) {
      mainWindow.show();
      mainWindow.focus();
    } else createWindow();
  });
});

// With a tray icon, keep running when all windows are closed.
// Quit only happens via tray > Quit, Cmd+Q, or signal.
app.on("window-all-closed", () => {
  // On non-macOS without tray, quit.
  if (process.platform !== "darwin" && !tray) {
    isQuitting = true;
    stopSidecar()
      .catch(() => {})
      .then(() => app.quit());
  }
});

// Safety net: before-quit fires on Cmd+Q, dock quit, etc.
app.on("before-quit", async (e) => {
  if (!isQuitting) {
    isQuitting = true;
    e.preventDefault();
    stopSyncTimer();
    // Final sync before shutdown (best-effort, short timeout).
    await performSync().catch(() => {});
    await stopSidecar();
    app.quit();
  }
});

// Last resort: synchronous kill on process exit (no async allowed here).
process.on("exit", () => {
  stopSidecarSync();
});

// Handle SIGINT/SIGTERM (e.g. Ctrl+C in terminal).
for (const signal of ["SIGINT", "SIGTERM"]) {
  process.on(signal, async () => {
    if (!isQuitting) {
      isQuitting = true;
      await stopSidecar();
    }
    app.quit();
  });
}

// Allow renderer to pick a hand-history directory via native dialog.
ipcMain.handle("select-directory", async () => {
  const result = await dialog.showOpenDialog({
    title: "Sélectionner le répertoire Hand History",
    properties: ["openDirectory"],
    buttonLabel: "Sélectionner",
  });
  if (result.canceled || result.filePaths.length === 0) return null;
  return result.filePaths[0];
});

// Restart the sidecar with a new hand-history directory.
ipcMain.handle("restart-sidecar", async (_event, hhDirectory) => {
  console.log("[sidecar] Restarting with directory:", hhDirectory);
  await stopSidecar();
  await startSidecar(hhDirectory || undefined);
  return true;
});

// Allow renderer to query sidecar status.
ipcMain.handle("sidecar-status", () => {
  return isSidecarRunning();
});

// ─────────────────────────────────────────────────
// Multi-table overlay management
// One overlay window per detected Winamax table window.
// Each overlay receives the window title via query param so
// it can filter WebSocket updates to its own table.
// ─────────────────────────────────────────────────

/**
 * Create an overlay window positioned on a Winamax table window.
 * @param {string} windowKey  Unique key for this overlay (window title or fallback).
 * @param {string} windowTitle  Window title used to match WebSocket table names.
 * @param {{ x: number, y: number, w: number, h: number }} bounds
 * @param {number} tableIndex  Position index among detected windows (fallback when no title).
 */
function createOverlayForWindow(windowKey, windowTitle, bounds, tableIndex) {
  if (overlayWindows.has(windowKey)) return;

  const overlayWin = new BrowserWindow({
    x: bounds.x,
    y: bounds.y,
    width: bounds.w,
    height: bounds.h,
    transparent: true,
    frame: false,
    hasShadow: false,
    resizable: true,
    skipTaskbar: true,
    title: "NutsIQ Overlay",
    backgroundColor: "#00000000",
    show: false,
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
      preload: path.join(__dirname, "preload.js"),
    },
  });

  overlayWin.loadFile(path.join(__dirname, "renderer", "overlay.html"), {
    query: { windowTitle, tableIndex: String(tableIndex) },
  });

  overlayWin.once("ready-to-show", () => {
    overlayWin.show();
    overlayWin.setAlwaysOnTop(true, "screen-saver");
  });

  overlayWin.setIgnoreMouseEvents(true, { forward: true });

  overlayWin.on("closed", () => {
    overlayWindows.delete(windowKey);
  });

  if (process.env.NODE_ENV === "development") {
    overlayWin.webContents.openDevTools({ mode: "detach" });
  }

  overlayWindows.set(windowKey, { window: overlayWin, bounds });
  console.log(`[overlay] Created overlay for "${windowKey}"`);
}

/**
 * Close all overlay windows and clear the map.
 */
function closeAllOverlays() {
  for (const [key, entry] of overlayWindows) {
    if (entry.window && !entry.window.isDestroyed()) {
      entry.window.close();
    }
  }
  overlayWindows.clear();
}

ipcMain.handle("overlay-toggle", () => {
  if (overlayWindows.size > 0) {
    console.log(
      "[overlay] Toggle OFF — closing",
      overlayWindows.size,
      "overlay(s).",
    );
    closeAllOverlays();
    stopTracking();
    return { active: false, count: 0 };
  } else {
    console.log("[overlay] Toggle ON — starting tracking.");
    startTracking();
    return { active: true, count: 0, message: "Recherche des tables Winamax…" };
  }
});

ipcMain.handle("overlay-close", () => {
  closeAllOverlays();
  stopTracking();
});

ipcMain.handle("overlay-status", () => {
  return {
    tracking: trackTimer !== null,
    overlays: overlayWindows.size,
    detectMode: detectMethod ? detectMethod.mode : "none",
    detectReady: detectMethod !== null,
  };
});

// Toggle click-through: use event.sender to identify which overlay window.
ipcMain.on("overlay-ignore-mouse", (event, ignore) => {
  const win = BrowserWindow.fromWebContents(event.sender);
  if (!win || win.isDestroyed()) return;
  if (ignore) {
    win.setIgnoreMouseEvents(true, { forward: true });
  } else {
    win.setIgnoreMouseEvents(false);
  }
});

// ─────────────────────────────────────────────────
// Winamax window auto-detection & overlay tracking
// Polls for Winamax table windows and creates/updates/destroys overlays.
// ─────────────────────────────────────────────────
const TRACK_INTERVAL_MS = 1500;
/** @type {ReturnType<typeof setInterval> | null} */
let trackTimer = null;

// Swift helper for macOS window detection.
const DETECT_SWIFT_SRC = path.join(__dirname, "detect-window.swift");

/**
 * Detection mode:
 * - "binary": pre-compiled binary (fast, ~20ms)
 * - "interpreter": `swift <source>` via system interpreter (slower ~2s, but always works)
 * @type {{ mode: "binary" | "interpreter", cmd: string, args: string[] } | null}
 */
let detectMethod = null;

/**
 * Ensure a working detection method is available.
 * Tries compiled binary first, falls back to `swift` interpreter.
 * @param {(ready: boolean) => void} cb
 */
function ensureDetectBinary(cb) {
  if (detectMethod) {
    cb(true);
    return;
  }

  /**
   * Fallback: use the `swift` system interpreter to run the source directly.
   * Always available on macOS, no code-signing issues.
   */
  function fallbackToInterpreter() {
    // In packaged mode the source is inside the ASAR archive — `swift` can't read it.
    // Extract to a temp file in userData so the system interpreter can access it.
    let swiftSrc;
    if (app.isPackaged) {
      const asarSrc = path.join(__dirname, "detect-window.swift");
      const tempDir = app.getPath("userData");
      swiftSrc = path.join(tempDir, "detect-window.swift");
      try {
        const content = fs.readFileSync(asarSrc, "utf-8");
        fs.writeFileSync(swiftSrc, content, "utf-8");
        console.log("[tracking] Extracted Swift source to:", swiftSrc);
      } catch (e) {
        console.error("[tracking] Failed to extract Swift source:", e.message);
        cb(false);
        return;
      }
    } else {
      swiftSrc = DETECT_SWIFT_SRC;
    }
    console.log("[tracking] Trying swift interpreter with:", swiftSrc);
    // Test run with the interpreter.
    execFile("swift", [swiftSrc], { timeout: 15000 }, (err, stdout) => {
      if (err) {
        console.error("[tracking] swift interpreter failed:", err.message);
        cb(false);
        return;
      }
      console.log(
        "[tracking] Using swift interpreter (fallback). Test:",
        stdout.trim().slice(0, 120),
      );
      detectMethod = { mode: "interpreter", cmd: "swift", args: [swiftSrc] };
      cb(true);
    });
  }

  // ── Try compiled binary first ──
  const bundledBin = app.isPackaged
    ? path.join(process.resourcesPath, "sidecar", "detect-window")
    : null;

  // Dev mode: compile from source, cache in userData.
  if (!app.isPackaged) {
    const binDir = app.getPath("userData");
    const binPath = path.join(binDir, "detect-window");
    try {
      const srcMtime = fs.statSync(DETECT_SWIFT_SRC).mtimeMs;
      const binMtime = fs.statSync(binPath).mtimeMs;
      if (binMtime >= srcMtime) {
        detectMethod = { mode: "binary", cmd: binPath, args: [] };
        cb(true);
        return;
      }
    } catch {
      /* needs compilation */
    }
    if (!fs.existsSync(binDir)) fs.mkdirSync(binDir, { recursive: true });
    console.log("[tracking] Compiling detect-window helper…");
    execFile(
      "swiftc",
      [DETECT_SWIFT_SRC, "-o", binPath, "-O", "-framework", "CoreGraphics"],
      { timeout: 60000 },
      (err) => {
        if (err) {
          console.warn(
            "[tracking] Compilation failed, falling back to interpreter:",
            err.message,
          );
          fallbackToInterpreter();
          return;
        }
        console.log("[tracking] detect-window compiled:", binPath);
        detectMethod = { mode: "binary", cmd: binPath, args: [] };
        cb(true);
      },
    );
    return;
  }

  // ── Packaged mode: try bundled binary, fallback to interpreter ──
  if (bundledBin && fs.existsSync(bundledBin)) {
    try {
      fs.chmodSync(bundledBin, 0o755);
    } catch {
      /* ignore */
    }
    try {
      require("child_process").execSync(
        `xattr -rd com.apple.quarantine "${bundledBin}"`,
        { stdio: "ignore" },
      );
    } catch {
      /* OK */
    }
    // Verify execution.
    execFile(bundledBin, [], { timeout: 5000 }, (err) => {
      if (err) {
        console.warn(
          "[tracking] Compiled binary blocked:",
          err.message,
          "— falling back to swift interpreter.",
        );
        fallbackToInterpreter();
        return;
      }
      console.log("[tracking] Using compiled binary.");
      detectMethod = { mode: "binary", cmd: bundledBin, args: [] };
      cb(true);
    });
  } else {
    console.warn("[tracking] No bundled binary — trying swift interpreter.");
    fallbackToInterpreter();
  }
}

function startTracking() {
  if (trackTimer) return;

  if (process.platform === "darwin") {
    ensureDetectBinary((ready) => {
      if (!ready) {
        console.warn(
          "[tracking] Swift helper not available — overlay will not auto-track.",
        );
        return;
      }
      syncOverlays();
      trackTimer = setInterval(syncOverlays, TRACK_INTERVAL_MS);
    });
  } else {
    syncOverlays();
    trackTimer = setInterval(syncOverlays, TRACK_INTERVAL_MS);
  }
}

function stopTracking() {
  if (trackTimer) {
    clearInterval(trackTimer);
    trackTimer = null;
  }
}

/**
 * Core tracking loop: detect all Winamax windows and sync overlays.
 * - New window → create overlay.
 * - Window moved/resized → update overlay bounds.
 * - Window closed → destroy overlay.
 */
function syncOverlays() {
  detectWinamaxWindows((windows) => {
    if (!windows || windows.length === 0) {
      // No Winamax windows — close all overlays.
      if (overlayWindows.size > 0) closeAllOverlays();
      return;
    }

    const detectedKeys = new Set();

    for (let i = 0; i < windows.length; i++) {
      const win = windows[i];
      // Skip untitled windows — lobby or windows without a table title.
      if (!win.title) continue;
      const key = win.title;
      detectedKeys.add(key);

      const existing = overlayWindows.get(key);
      if (existing) {
        if (!existing.window.isDestroyed()) {
          // Update bounds if they changed.
          const b = existing.bounds;
          if (
            b.x !== win.x ||
            b.y !== win.y ||
            b.w !== win.w ||
            b.h !== win.h
          ) {
            existing.bounds = { x: win.x, y: win.y, w: win.w, h: win.h };
            existing.window.setBounds({
              x: win.x,
              y: win.y,
              width: win.w,
              height: win.h,
            });
          }
          // Re-enforce always-on-top — macOS can drop it on window switch.
          if (!existing.window.isAlwaysOnTop()) {
            existing.window.setAlwaysOnTop(true, "screen-saver");
          }
        }
      } else {
        // New window — create an overlay.
        createOverlayForWindow(
          key,
          win.title,
          {
            x: win.x,
            y: win.y,
            w: win.w,
            h: win.h,
          },
          i,
        );
      }
    }

    // Close overlays whose Winamax window has disappeared.
    for (const [key, entry] of overlayWindows) {
      if (!detectedKeys.has(key)) {
        console.log(
          `[overlay] Winamax window gone: "${key}" — closing overlay.`,
        );
        if (entry.window && !entry.window.isDestroyed()) {
          entry.window.close();
        }
        overlayWindows.delete(key);
      }
    }
  });
}

/**
 * Detect all Winamax poker table windows with their titles and bounds.
 * @param {(windows: { title: string, x: number, y: number, w: number, h: number }[]) => void} cb
 */
function detectWinamaxWindows(cb) {
  if (process.platform === "darwin") {
    detectWinamaxWindowsMac(cb);
  } else if (process.platform === "win32") {
    detectWinamaxWindowsWin(cb);
  } else {
    cb([]);
  }
}

// ── macOS: Swift-based window detection ──
function detectWinamaxWindowsMac(cb) {
  if (!detectMethod) {
    cb([]);
    return;
  }

  const timeout = detectMethod.mode === "interpreter" ? 10000 : 3000;
  execFile(detectMethod.cmd, detectMethod.args, { timeout }, (err, stdout) => {
    if (err) {
      console.error(
        `[tracking] detect (${detectMethod.mode}) error:`,
        err.message,
      );
      cb([]);
      return;
    }
    try {
      /** @type {{ title: string, x: number, y: number, w: number, h: number }[]} */
      const wins = JSON.parse(stdout.trim());
      if (wins.length > 0)
        console.log(
          `[tracking] Detected ${wins.length} window(s):`,
          wins.map((w) => w.title).join(", "),
        );
      cb(wins);
    } catch {
      cb([]);
    }
  });
}

// ── Windows: PowerShell + user32.dll ──
function detectWinamaxWindowsWin(cb) {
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
      [WinFinder]::Results
    }
  `;

  execFile(
    "powershell",
    ["-NoProfile", "-Command", ps],
    { timeout: 3000 },
    (err, stdout) => {
      if (err) {
        cb([]);
        return;
      }
      try {
        const lines = stdout.trim().split("\n").filter(Boolean);
        const results = lines
          .map((line) => {
            const parts = line.trim().split("|");
            if (parts.length < 2) return null;
            const title = parts[0];
            const [x, y, w, h] = parts[1].split(",").map(Number);
            return { title, x, y, w, h };
          })
          .filter(Boolean);
        cb(results);
      } catch {
        cb([]);
      }
    },
  );
}

// Allow renderer to trigger update install.
ipcMain.handle("install-update", () => {
  autoUpdater.quitAndInstall();
});

// --- AI note generation ---
// Tries the NutsIQ backend (if authenticated) first; falls back to direct Claude API.
const { apiFetch, getToken } = require("./auth");

ipcMain.handle("generate-ai-note", async (_event, statsText) => {
  if (!statsText) {
    console.warn("[ai-note] missing statsText");
    return null;
  }

  if (!getToken(app)) {
    console.warn("[ai-note] not authenticated");
    return null;
  }

  try {
    console.log("[ai-note] calling backend /api/hud/ai-note…");
    const response = await apiFetch(app, "/api/hud/ai-note", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ statsText }),
    });

    if (response.ok) {
      const data = await response.json();
      console.log("[ai-note] backend response:", data.note?.slice(0, 200));
      return data.note?.trim() || null;
    }

    const errBody = await response.text().catch(() => "(unreadable)");
    console.warn(`[ai-note] backend ${response.status}:`, errBody);
    return null;
  } catch (e) {
    console.error("[ai-note] backend unreachable:", e.message);
    return null;
  }
});

// --- AI exploit tips generation ---
ipcMain.handle("generate-exploit-tips", async (_event, statsText) => {
  if (!statsText) {
    console.warn("[exploit-tips] missing statsText");
    return null;
  }

  if (!getToken(app)) {
    console.warn("[exploit-tips] not authenticated");
    return null;
  }

  try {
    console.log("[exploit-tips] calling backend /api/hud/exploit-tips…");
    const response = await apiFetch(app, "/api/hud/exploit-tips", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ statsText }),
    });

    if (response.ok) {
      const data = await response.json();
      console.log("[exploit-tips] backend response:", data.tips?.slice(0, 200));
      return data.tips?.trim() || null;
    }

    const errBody = await response.text().catch(() => "(unreadable)");
    console.warn(`[exploit-tips] backend ${response.status}:`, errBody);
    return null;
  } catch (e) {
    console.error("[exploit-tips] backend unreachable:", e.message);
    return null;
  }
});

// --- HUD stats sync (HUD → Backend) ---
const SYNC_INTERVAL_MS = 5 * 60 * 1000; // 5 minutes
/** @type {ReturnType<typeof setInterval> | null} */
let syncTimer = null;

/**
 * Fetches all raw player stat counts from the sidecar HTTP endpoint,
 * then POSTs them to the NutsIQ backend for persistence.
 * @returns {Promise<{synced: number} | null>}
 */
async function performSync() {
  if (!getToken(app)) {
    return null;
  }

  // 1. Fetch raw stats from sidecar.
  /** @type {any[]} */
  let players;
  try {
    const res = await fetch("http://localhost:9876/stats");
    if (!res.ok) {
      console.warn(`[sync] sidecar /stats returned ${res.status}`);
      return null;
    }
    players = await res.json();
  } catch (e) {
    console.warn("[sync] sidecar unreachable:", e.message);
    return null;
  }

  if (!Array.isArray(players) || players.length === 0) {
    return null;
  }

  // 2. POST to backend in batches of 500 (server limit).
  const BATCH_SIZE = 500;
  let totalSynced = 0;
  try {
    for (let i = 0; i < players.length; i += BATCH_SIZE) {
      const batch = players.slice(i, i + BATCH_SIZE);
      const response = await apiFetch(app, "/api/hud/sync", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ players: batch }),
      });

      if (!response.ok) {
        const errBody = await response.text().catch(() => "(unreadable)");
        console.warn(`[sync] backend ${response.status}:`, errBody);
        return totalSynced > 0 ? { synced: totalSynced } : null;
      }

      const data = await response.json();
      totalSynced += data.synced ?? 0;
    }

    console.log(`[sync] synced ${totalSynced} players`);
    return { synced: totalSynced };
  } catch (e) {
    console.error("[sync] backend unreachable:", e.message);
    return totalSynced > 0 ? { synced: totalSynced } : null;
  }
}

function startSyncTimer() {
  if (syncTimer) return;
  syncTimer = setInterval(() => {
    performSync().catch((e) => console.error("[sync] unhandled:", e.message));
  }, SYNC_INTERVAL_MS);
  // Also sync immediately on start (with a short delay for sidecar startup).
  setTimeout(() => {
    performSync().catch((e) => console.error("[sync] initial:", e.message));
  }, 10_000);
}

function stopSyncTimer() {
  if (syncTimer) {
    clearInterval(syncTimer);
    syncTimer = null;
  }
}

ipcMain.handle("sync-stats", async () => {
  return performSync();
});

// --- HUD config persistence ---
const CONFIG_DIR = path.join(app.getPath("appData"), "NutsIQ");
const CONFIG_PATH = path.join(CONFIG_DIR, "hud-config.json");

ipcMain.handle("config-load", () => {
  try {
    if (fs.existsSync(CONFIG_PATH)) {
      return JSON.parse(fs.readFileSync(CONFIG_PATH, "utf-8"));
    }
  } catch (e) {
    console.error("[config] Failed to load:", e.message);
  }
  return null;
});

ipcMain.handle("config-save", (_event, config) => {
  try {
    if (!fs.existsSync(CONFIG_DIR))
      fs.mkdirSync(CONFIG_DIR, { recursive: true });
    fs.writeFileSync(CONFIG_PATH, JSON.stringify(config, null, 2), "utf-8");
    // Forward config changes to all overlay windows.
    for (const entry of overlayWindows.values()) {
      if (entry.window && !entry.window.isDestroyed()) {
        entry.window.webContents.send("config-changed", config);
      }
    }
    return true;
  } catch (e) {
    console.error("[config] Failed to save:", e.message);
    return false;
  }
});

// --- Admin logs ---
const SIDECAR_LOG_PATH = path.join(
  app.getPath("appData"),
  "NutsIQ",
  "logs",
  "sidecar.log",
);

ipcMain.handle("read-logs", (_event, { maxLines = 300 } = {}) => {
  /** @type {{ source: string, ts: string, level: string, text: string }[]} */
  const entries = [];

  // 1. Sidecar log file (tail).
  try {
    if (fs.existsSync(SIDECAR_LOG_PATH)) {
      const raw = fs.readFileSync(SIDECAR_LOG_PATH, "utf-8");
      const lines = raw.split("\n").filter(Boolean).slice(-maxLines);
      for (const line of lines) {
        // Format: 2026-11-10T12:34:56.789Z [LEVEL] text
        const m = line.match(/^(\S+)\s+\[(\w+)]\s+(.*)$/);
        if (m) {
          entries.push({
            source: "sidecar",
            ts: m[1],
            level: m[2],
            text: m[3],
          });
        } else {
          entries.push({ source: "sidecar", ts: "", level: "OUT", text: line });
        }
      }
    }
  } catch (e) {
    entries.push({
      source: "sidecar",
      ts: new Date().toISOString(),
      level: "ERR",
      text: `Failed to read sidecar log: ${e.message}`,
    });
  }

  // 2. Main-process ring buffer.
  for (const entry of logRing.slice(-maxLines)) {
    entries.push({ source: "app", ...entry });
  }

  // Sort chronologically.
  entries.sort((a, b) => (a.ts || "").localeCompare(b.ts || ""));

  return {
    entries: entries.slice(-maxLines),
    sidecarLogPath: SIDECAR_LOG_PATH,
  };
});
