// @ts-check
const { contextBridge, ipcRenderer } = require("electron");

contextBridge.exposeInMainWorld("nutsiq", {
  getSidecarStatus: () => ipcRenderer.invoke("sidecar-status"),
  loadConfig: () => ipcRenderer.invoke("config-load"),
  saveConfig: (/** @type {any} */ config) =>
    ipcRenderer.invoke("config-save", config),
  toggleOverlay: () => ipcRenderer.invoke("overlay-toggle"),
  closeOverlay: () => ipcRenderer.invoke("overlay-close"),
  overlayStatus: () => ipcRenderer.invoke("overlay-status"),
  selectDirectory: () => ipcRenderer.invoke("select-directory"),
  restartSidecar: (/** @type {string} */ hhDirectory) =>
    ipcRenderer.invoke("restart-sidecar", hhDirectory),
  setIgnoreMouse: (/** @type {boolean} */ ignore) =>
    ipcRenderer.send("overlay-ignore-mouse", ignore),
  onTrackingError: (/** @type {(reason: string) => void} */ cb) => {
    ipcRenderer.on("tracking-error", (_event, reason) => cb(reason));
  },
  onSidecarStatus: (
    /** @type {(event: string, detail?: string) => void} */ cb,
  ) => {
    ipcRenderer.on("sidecar-status", (_event, status, detail) =>
      cb(status, detail),
    );
  },
  onConfigChanged: (/** @type {(config: any) => void} */ cb) => {
    ipcRenderer.on("config-changed", (_event, config) => cb(config));
  },
  generateAiNote: (/** @type {string} */ statsText) =>
    ipcRenderer.invoke("generate-ai-note", statsText),
  generateExploitTips: (/** @type {string} */ statsText) =>
    ipcRenderer.invoke("generate-exploit-tips", statsText),
  syncStats: () => ipcRenderer.invoke("sync-stats"),
  // Auth
  authLogin: () => ipcRenderer.invoke("auth-login"),
  authLoginPassword: (
    /** @type {string} */ email,
    /** @type {string} */ password,
  ) => ipcRenderer.invoke("auth-login-password", email, password),
  authLogout: () => ipcRenderer.invoke("auth-logout"),
  authStatus: () => ipcRenderer.invoke("auth-status"),
  authApiFetch: (
    /** @type {string} */ endpoint,
    /** @type {RequestInit} */ options,
  ) => ipcRenderer.invoke("auth-api-fetch", endpoint, options),
  onUpdateStatus: (
    /** @type {(status: string, version?: string) => void} */ cb,
  ) => {
    ipcRenderer.on("update-status", (_event, status, version) =>
      cb(status, version),
    );
  },
  installUpdate: () => ipcRenderer.invoke("install-update"),
  readLogs: (/** @type {{ maxLines?: number }} */ opts) =>
    ipcRenderer.invoke("read-logs", opts),
});
