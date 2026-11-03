// @ts-check
const { spawn, execSync } = require('child_process');
const path = require('path');

/** @type {import('child_process').ChildProcess | null} */
let sidecarProcess = null;

/** Path to the HUD service project. */
const SERVICE_PROJECT = path.join(__dirname, '..', 'src', 'NutsIQ.Hud.Service', 'NutsIQ.Hud.Service.csproj');

const SIDECAR_PORT = 9876;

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
 * Starts the .NET sidecar process. In development, runs via `dotnet run`.
 * @param {string} [hhDirectory] - Optional hand history directory override.
 */
async function startSidecar(hhDirectory) {
  if (sidecarProcess) return;

  // Clean up any orphaned sidecar from a previous crash.
  killPortOccupant();

  // Small delay to let the OS release the port after kill.
  await new Promise((resolve) => setTimeout(resolve, 500));

  const args = ['run', '--project', SERVICE_PROJECT, '--no-launch-profile'];
  if (hhDirectory) {
    args.push('--', hhDirectory);
  }

  console.log('[sidecar] Starting:', 'dotnet', args.join(' '));

  sidecarProcess = spawn('dotnet', args, {
    stdio: ['ignore', 'pipe', 'pipe'],
    env: { ...process.env, DOTNET_NOLOGO: '1' },
  });

  sidecarProcess.stdout?.on('data', (data) => {
    const text = data.toString().trim();
    if (text) console.log('[sidecar]', text);
  });

  sidecarProcess.stderr?.on('data', (data) => {
    const text = data.toString().trim();
    if (text) console.error('[sidecar:err]', text);
  });

  sidecarProcess.on('exit', (code) => {
    console.log(`[sidecar] Exited with code ${code}`);
    sidecarProcess = null;
  });

  // Wait for the sidecar to start its WebSocket server.
  await new Promise((resolve) => setTimeout(resolve, 3000));
}

/**
 * Gracefully stops the sidecar, then force-kills if needed.
 * Also kills any process on the port as a safety net for `dotnet run` children.
 */
async function stopSidecar() {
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

module.exports = { startSidecar, stopSidecar, stopSidecarSync, isSidecarRunning };
