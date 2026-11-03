// @ts-check
const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('nutsiq', {
  getSidecarStatus: () => ipcRenderer.invoke('sidecar-status'),
});
