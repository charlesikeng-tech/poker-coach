#!/usr/bin/env node
// @ts-check
/**
 * Build script for the NutsIQ HUD sidecar.
 * Publishes the .NET service as a self-contained single-file executable
 * and compiles the macOS Swift window-detection helper.
 *
 * Usage:
 *   node scripts/build-sidecar.js           # build for current platform
 *   node scripts/build-sidecar.js --all     # build for all platforms (cross-compile)
 */
const { execSync } = require('child_process');
const path = require('path');
const fs = require('fs');

const APP_DIR = path.join(__dirname, '..');
const SERVICE_PROJECT = path.join(APP_DIR, '..', 'src', 'NutsIQ.Hud.Service', 'NutsIQ.Hud.Service.csproj');
const OUTPUT_DIR = path.join(APP_DIR, 'sidecar-bin');

const TARGETS = {
  darwin: { rid: 'osx-arm64', dir: 'osx-arm64', ext: '' },
  win32: { rid: 'win-x64', dir: 'win-x64', ext: '.exe' },
};

/**
 * Publish the .NET sidecar for a given target.
 * @param {{ rid: string, dir: string, ext: string }} target
 */
function buildDotnet(target) {
  const outDir = path.join(OUTPUT_DIR, target.dir);
  if (fs.existsSync(outDir)) fs.rmSync(outDir, { recursive: true });
  fs.mkdirSync(outDir, { recursive: true });

  console.log(`\n[build] Publishing .NET sidecar for ${target.rid}…`);
  const cmd = [
    'dotnet', 'publish', `"${SERVICE_PROJECT}"`,
    '-c', 'Release',
    '-r', target.rid,
    '--self-contained',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-o', `"${outDir}"`,
  ].join(' ');

  execSync(cmd, { stdio: 'inherit' });
  console.log(`[build] .NET sidecar ready: ${outDir}/NutsIQ.Hud.Service${target.ext}`);
}

/**
 * Compile the macOS Swift window-detection helper.
 */
function buildSwiftHelper() {
  const swiftSrc = path.join(APP_DIR, 'detect-window.swift');
  if (!fs.existsSync(swiftSrc)) {
    console.warn('[build] detect-window.swift not found — skipping Swift helper.');
    return;
  }

  // Place the binary alongside the .NET sidecar for macOS.
  const macDir = path.join(OUTPUT_DIR, 'osx-arm64');
  if (!fs.existsSync(macDir)) fs.mkdirSync(macDir, { recursive: true });

  const binPath = path.join(macDir, 'detect-window');
  console.log('\n[build] Compiling Swift helper…');
  execSync(`swiftc "${swiftSrc}" -o "${binPath}" -O -framework CoreGraphics`, { stdio: 'inherit' });
  console.log(`[build] Swift helper ready: ${binPath}`);
}

// ── Main ──
const buildAll = process.argv.includes('--all');
const platform = process.platform;

if (buildAll) {
  // Cross-compile both targets (requires corresponding .NET SDKs).
  for (const target of Object.values(TARGETS)) {
    buildDotnet(target);
  }
  if (platform === 'darwin') buildSwiftHelper();
} else {
  const target = TARGETS[platform];
  if (!target) {
    console.error(`[build] Unsupported platform: ${platform}`);
    process.exit(1);
  }
  buildDotnet(target);
  if (platform === 'darwin') buildSwiftHelper();
}

console.log('\n[build] Done ✓');
