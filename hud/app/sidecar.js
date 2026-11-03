// @ts-check
const { spawn, execSync } = require('child_process');
const path = require('path');
const fs = require('fs');
const { app } = require('electron');

/** @type {import('child_process').ChildProcess | null} */
let sidecarProcess = null;

// ── Persistent log file ──
const LOG_DIR = path.join(app.getPath('appData'), 'NutsIQ', 'logs');
const MAX_LOG_SIZE = 5 * 1024 * 1024; // 5 MB — rotate when exceeded
/** @type {fs.WriteStream | null} */
let logStream = null;

function ensureLogStream() {
  if (logStream) return;
  if (!fs.existsSync(LOG_DIR)) fs.mkdirSync(LOG_DIR, { recursive: true });
  const logPath = path.join(LOG_DIR, 'sidecar.log');
  // Rotate if too large.
  try {
    const stat = fs.statSync(logPath);
    if (stat.size > MAX_LOG_SIZE) {
      const prev = path.join(LOG_DIR, 'sidecar.prev.log');
      if (fs.existsSync(prev)) fs.unlinkSync(prev);
      fs.renameSync(logPath, prev);
    }
  } catch { /* file doesn't exist yet */ }
  logStream = fs.createWriteStream(logPath, { flags: 'a' });
}

function logToFile(/** @type {string} */ level, /** @type {string} */ text) {
  ensureLogStream();
  const ts = new Date().toISOString();
  logStream?.write(`${ts} [${level}] ${text}\n`);
}

// Auto-restart state.
let intentionalStop = false;
/** @type {string|undefined} */
let lastHhDirectory;
/** @type {number[]} */
const restartTimestamps = [];
const MAX_RESTARTS = 5;
const RESTART_WINDOW_MS = 5 * 60 * 1000;
const RESTART_DELAY_MS = 3000;
/** @type {((event: string, detail?: string) => void) | null} */
let statusCallback = null;

/**
 * Register a callback for sidecar lifecycle events.
 * @param {(event: string, detail?: string) => void} cb
 */
function onSidecarStatus(cb) {
  statusCallback = cb;
}

function emitStatus(/** @type {string} */ event, /** @type {string} */ detail) {
  if (statusCallback) statusCallback(event, detail);
}

/** Path to the HUD service project (dev mode only). */
const SERVICE_PROJECT = path.join(__dirname, '..', 'src', 'NutsIQ.Hud.Service', 'NutsIQ.Hud.Service.csproj');

const SIDECAR_PORT = 9876;

/**
 * Returns the path to the published sidecar binary when running in a packaged app,
 * or null when running in development (uses `dotnet run` instead).
 * @returns {string | null}
 */
function getPackagedSidecarPath() {
  if (!app.isPackaged) return null;
  const ext = process.platform === 'win32' ? '.exe' : '';
  return path.join(process.resourcesPath, 'sidecar', `NutsIQ.Hud.Service${ext}`);
}

/**
 * Kill any process occupying the sidecar port.
 * Handles orphaned sidecar from a previous session or crash.
 */
function killPortOccupant() {
  try {
    if (process.platform === 'win32') {
      const result = execSync(
        `netstat -ano | findstr :${SIDECAR_PORT} | findstr LISTENING`,
        { encoding: 'utf-8', stdio: ['pipe', 'pipe', 'ignore'] }
      );
      const lines = result.trim().split('\n');
      for (const line of lines) {
        const pid = line.trim().split(/\s+/).pop();
        if (pid && pid !== '0') {
          try { execSync(`taskkill /F /PID ${pid}`, { stdio: 'ignore' }); } catch { /* already dead */ }
        }
      }
    } else {
      execSync(`lsof -ti :${SIDECAR_PORT} | xargs kill -9`, { stdio: 'ignore' });
    }
  } catch {
    // No process on port — expected on clean start.
  }
}

/**
 * Starts the .NET sidecar process.
 * - In packaged mode: spawns the published self-contained binary from resources.
 * - In development: runs via `dotnet run`.
 * @param {string} [hhDirectory] - Optional hand history directory override.
 */
async function startSidecar(hhDirectory) {
  if (sidecarProcess) return;

  intentionalStop = false;
  lastHhDirectory = hhDirectory;

  // Clean up any orphaned sidecar from a previous crash.
  killPortOccupant();

  // Small delay to let the OS release the port after kill.
  await new Promise((resolve) => setTimeout(resolve, 500));

  const sidecarPath = getPackagedSidecarPath();
  let command, args;

  if (sidecarPath) {
    // Packaged mode: run the published binary directly.
    command = sidecarPath;
    args = hhDirectory ? [hhDirectory] : [];

    // Ensure executable permission on macOS/Linux.
    if (process.platform !== 'win32') {
      try { fs.chmodSync(sidecarPath, 0o755); } catch { /* ignore */ }
    }
  } else {
    // Development mode: use dotnet run.
    command = 'dotnet';
    args = ['run', '--project', SERVICE_PROJECT, '--no-launch-profile'];
    if (hhDirectory) args.push('--', hhDirectory);
  }

  console.log('[sidecar] Starting:', command, args.join(' '));
  logToFile('SYS', `Starting: ${command} ${args.join(' ')}`);

  sidecarProcess = spawn(command, args, {
    stdio: ['ignore', 'pipe', 'pipe'],
    env: { ...process.env, DOTNET_NOLOGO: '1' },
  });

  sidecarProcess.stdout?.on('data', (data) => {
    const text = data.toString().trim();
    if (text) {
      console.log('[sidecar]', text);
      logToFile('OUT', text);
    }
  });

  sidecarProcess.stderr?.on('data', (data) => {
    const text = data.toString().trim();
    if (text) {
      console.error('[sidecar:err]', text);
      logToFile('ERR', text);
    }
  });

  sidecarProcess.on('exit', (code) => {
    console.log(`[sidecar] Exited with code ${code}`);
    logToFile('SYS', `Exited with code ${code}`);
    sidecarProcess = null;

    if (intentionalStop) {
      emitStatus('stopped');
      return;
    }

    // Unexpected crash — attempt auto-restart with circuit breaker.
    emitStatus('crashed', `Exit code ${code}`);
    const now = Date.now();
    restartTimestamps.push(now);
    // Keep only timestamps within the window.
    while (restartTimestamps.length > 0 && now - restartTimestamps[0] > RESTART_WINDOW_MS) {
      restartTimestamps.shift();
    }

    if (restartTimestamps.length > MAX_RESTARTS) {
      console.error(`[sidecar] Too many restarts (${MAX_RESTARTS} in ${RESTART_WINDOW_MS / 1000}s) — giving up.`);
      emitStatus('failed', 'Too many restarts');
      return;
    }

    console.log(`[sidecar] Auto-restarting in ${RESTART_DELAY_MS}ms (attempt ${restartTimestamps.length}/${MAX_RESTARTS})…`);
    emitStatus('restarting', `Attempt ${restartTimestamps.length}/${MAX_RESTARTS}`);
    setTimeout(() => {
      if (!intentionalStop && !sidecarProcess) {
        startSidecar(lastHhDirectory).catch((e) => {
          console.error('[sidecar] Auto-restart failed:', e);
          emitStatus('failed', e.message);
        });
      }
    }, RESTART_DELAY_MS);
  });

  // Wait for the sidecar to start its WebSocket server.
  await new Promise((resolve) => setTimeout(resolve, 3000));
}

/**
 * Gracefully stops the sidecar, then force-kills if needed.
 * Also kills any process on the port as a safety net for `dotnet run` children.
 */
async function stopSidecar() {
  intentionalStop = true;
  const proc = sidecarProcess;
  sidecarProcess = null;

  if (proc && !proc.killed) {
    console.log('[sidecar] Stopping...');

    await new Promise((resolve) => {
      const timeout = setTimeout(() => {
        console.log('[sidecar] Force killing...');
        try { proc.kill('SIGKILL'); } catch { /* already dead */ }
        resolve(undefined);
      }, 3000);

      proc.on('exit', () => {
        clearTimeout(timeout);
        resolve(undefined);
      });

      // SIGINT triggers the graceful Console.CancelKeyPress handler in Program.cs.
      try { proc.kill('SIGINT'); } catch { /* already dead */ }
    });
  }

  // Safety net: `dotnet run` may leave its child alive.
  // Kill anything still on the port.
  killPortOccupant();
}

/**
 * Synchronous emergency kill — used in process 'exit' where async is not possible.
 */
function stopSidecarSync() {
  intentionalStop = true;
  const proc = sidecarProcess;
  sidecarProcess = null;
  if (proc && !proc.killed) {
    try { proc.kill('SIGKILL'); } catch { /* already dead */ }
  }
  killPortOccupant();
}

function isSidecarRunning() {
  return sidecarProcess !== null && !sidecarProcess.killed;
}

module.exports = { startSidecar, stopSidecar, stopSidecarSync, isSidecarRunning, onSidecarStatus };
