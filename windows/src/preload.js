/*
 * DeepSeek Peak Widget — безопасный мост между renderer и main-процессом.
 * contextIsolation: true, nodeIntegration: false, sandbox: true.
 */
'use strict';

const { contextBridge, ipcRenderer } = require('electron');

function subscribe(channel, callback) {
  const wrapped = (_event, payload) => {
    try {
      callback(payload);
    } catch (err) {
      console.error('[widget] Ошибка обработчика', channel, err);
    }
  };
  ipcRenderer.on(channel, wrapped);
  return () => ipcRenderer.removeListener(channel, wrapped);
}

contextBridge.exposeInMainWorld('widgetApi', {
  getState: () => ipcRenderer.invoke('app:get-state'),
  updateSettings: (patch) => ipcRenderer.invoke('settings:update', patch),
  resetSettings: () => ipcRenderer.invoke('settings:reset'),
  checkBalance: () => ipcRenderer.invoke('balance:check'),
  resetPosition: () => ipcRenderer.invoke('app:reset-position'),
  openExternal: (url) => ipcRenderer.invoke('app:open-external', url),
  openSettings: () => ipcRenderer.send('widget:open-settings'),
  showContextMenu: () => ipcRenderer.send('widget:context-menu'),
  reportHeight: (height) => ipcRenderer.send('widget:height', height),
  onConfigChanged: (callback) => subscribe('config:changed', callback),
  onBalanceState: (callback) => subscribe('balance:state', callback),
});
