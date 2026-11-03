// @ts-check
const { spawn } = require('child_process');
const path = require('path');

/** @type {import('child_process').ChildProcess | null} */
let sidecarProcess = null;

/** Path to the HUD service project. */
const SERVICE_PROJECT = path.join(__dirname, '..', 'src', 'NutsIQ.Hud.Service', 'NutsIQ.Hud.Service.csproj');

/**
 * Starts the .NET sidecar process. In development, runs via `dotnet run`.
 * In production, runs the published self-contained executable.
 * @param {string} [hhDirectory] - Optional hand history directory override.
 */
async function startSidecar(hhDirectory) {
  if (sidecarProcess) return;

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

  // Wait a moment for the sidecar to start its WebSocket server.
  await new Promise((resolve) => setTimeout(resolve, 3000));
}

/** Gracefully stops the sidecar. */
async function stopSidecar() {
  if (!sidecarProcess) return;

  console.log('[sidecar] Stopping...');

  return new Promise((resolve) => {
    const timeout = setTimeout(() => {
      console.log('[sidecar] Force killing...');
      sidecarProcess?.kill('SIGKILL');
      resolve(undefined);
    }, 5000);

    sidecarProcess?.on('exit', () => {
      clearTimeout(timeout);
      resolve(undefined);
    });

    // Send SIGINT for graceful shutdown (triggers Ctrl+C handler in Program.cs).
    sidecarProcess?.kill('SIGINT');
  });
}

function isSidecarRunning() {
  return sidecarProcess !== null && !sidecarProcess.killed;
}

module.exports = { startSidecar, stopSidecar, isSidecarRunning };
