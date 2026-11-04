// @ts-check
/**
 * HUD authentication module.
 * Manages the NutsIQ bearer token: login via BrowserWindow, secure storage via safeStorage,
 * deep link handler, and API helpers.
 */
const { BrowserWindow, safeStorage, ipcMain, shell } = require("electron");
const fs = require("fs");
const path = require("path");

/** @typedef {{ userId: string, displayName?: string, plan?: string, monthlyCredits?: number, creditsUsed?: number, purchasedCreditsBalance?: number }} AuthStatus */

const API_BASE_DEV = "http://localhost:5080";
const API_BASE_PROD = "https://app.nutsiq.com";

/** @type {BrowserWindow | null} */
let loginWindow = null;
/** @type {string | null} */
let cachedToken = null;
/** @type {((token: string) => void) | null} */
let pendingDeepLinkResolve = null;

/**
 * Returns the API base URL based on environment.
 */
function getApiBase() {
  return process.env.NODE_ENV === "development" ? API_BASE_DEV : API_BASE_PROD;
}

// ── Token persistence via Electron safeStorage (OS Keychain) ──

/**
 * Path to the encrypted token file.
 * @param {import('electron').App} app
 */
function tokenPath(app) {
  return path.join(app.getPath("userData"), ".nutsiq-token");
}

/**
 * Saves the raw token encrypted with the OS keychain.
 * @param {import('electron').App} app
 * @param {string} rawToken
 */
function saveToken(app, rawToken) {
  if (!safeStorage.isEncryptionAvailable()) {
    console.warn(
      "[auth] safeStorage not available — token will not be persisted.",
    );
    cachedToken = rawToken;
    return;
  }
  const encrypted = safeStorage.encryptString(rawToken);
  const dir = app.getPath("userData");
  if (!fs.existsSync(dir)) fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(tokenPath(app), encrypted);
  cachedToken = rawToken;
  console.log("[auth] Token saved to secure storage.");
}

/**
 * Loads the token from secure storage. Returns null if unavailable.
 * @param {import('electron').App} app
 * @returns {string | null}
 */
function loadToken(app) {
  if (cachedToken) return cachedToken;
  const p = tokenPath(app);
  if (!fs.existsSync(p)) return null;
  try {
    const encrypted = fs.readFileSync(p);
    cachedToken = safeStorage.decryptString(encrypted);
    return cachedToken;
  } catch (e) {
    console.error(
      "[auth] Failed to decrypt token:",
      /** @type {Error} */ (e).message,
    );
    return null;
  }
}

/**
 * Clears the stored token (logout).
 * @param {import('electron').App} app
 */
function clearToken(app) {
  cachedToken = null;
  const p = tokenPath(app);
  try {
    if (fs.existsSync(p)) fs.unlinkSync(p);
  } catch {
    /* ignore */
  }
  console.log("[auth] Token cleared.");
}

/**
 * Returns the current raw token or null.
 * @param {import('electron').App} app
 */
function getToken(app) {
  return cachedToken || loadToken(app);
}

// ── Login flow via BrowserWindow ──

/**
 * Opens a BrowserWindow to the NutsIQ login page.
 * The callback page returns a deep link or manual copy of the token.
 * @param {import('electron').App} app
 * @param {BrowserWindow | null} parentWindow
 * @returns {Promise<string | null>} The raw token, or null if cancelled.
 */
function openLoginWindow(app, parentWindow) {
  return new Promise((resolve) => {
    if (loginWindow && !loginWindow.isDestroyed()) {
      loginWindow.focus();
      return;
    }

    pendingDeepLinkResolve = (token) => {
      pendingDeepLinkResolve = null;
      saveToken(app, token);
      if (loginWindow && !loginWindow.isDestroyed()) loginWindow.close();
      resolve(token);
    };

    const callbackUrl = `${getApiBase()}/api/auth/hud/callback`;
    const loginUrl = `${getApiBase()}/api/auth/login?returnUrl=${encodeURIComponent("/api/auth/hud/callback")}`;

    loginWindow = new BrowserWindow({
      width: 480,
      height: 640,
      parent: parentWindow ?? undefined,
      modal: !!parentWindow,
      title: "NutsIQ — Connexion",
      backgroundColor: "#0d1117",
      webPreferences: {
        nodeIntegration: false,
        contextIsolation: true,
      },
    });

    loginWindow.loadURL(loginUrl);

    // Intercept navigation to the callback URL to extract the token.
    loginWindow.webContents.on("will-navigate", (event, url) => {
      handleCallbackNavigation(app, url, resolve);
    });
    loginWindow.webContents.on("did-navigate", (_event, url) => {
      // The callback page renders HTML with the token — let it load, the deep link or manual copy handles it.
    });

    // Intercept external links (e.g. Google's consent page opens fine in the window).
    loginWindow.webContents.setWindowOpenHandler(({ url }) => {
      shell.openExternal(url);
      return { action: "deny" };
    });

    loginWindow.on("closed", () => {
      loginWindow = null;
      // If user closed without completing, resolve null.
      if (pendingDeepLinkResolve) {
        pendingDeepLinkResolve = null;
        resolve(null);
      }
    });
  });
}

/**
 * Handles `nutsiq://auth?token=xxx` deep links.
 * Called from the app's open-url handler.
 * @param {import('electron').App} app
 * @param {string} url
 */
function handleDeepLink(app, url) {
  try {
    const parsed = new URL(url);
    if (parsed.protocol !== "nutsiq:" || parsed.hostname !== "auth") return;
    const token = parsed.searchParams.get("token");
    if (!token) return;

    console.log("[auth] Deep link received, token length:", token.length);
    saveToken(app, token);

    if (pendingDeepLinkResolve) {
      pendingDeepLinkResolve(token);
      pendingDeepLinkResolve = null;
    }
  } catch (e) {
    console.error(
      "[auth] Invalid deep link:",
      /** @type {Error} */ (e).message,
    );
  }
}

/**
 * @param {import('electron').App} _app
 * @param {string} _url
 * @param {(token: string | null) => void} _resolve
 */
function handleCallbackNavigation(_app, _url, _resolve) {
  // The callback page is rendered in the BrowserWindow — the token extraction happens via deep link.
  // No additional handling needed here.
}

// ── API helpers ──

/**
 * Calls the backend with the bearer token.
 * @param {import('electron').App} app
 * @param {string} endpoint  e.g. "/api/auth/hud/status"
 * @param {RequestInit} [options]
 * @returns {Promise<Response>}
 */
async function apiFetch(app, endpoint, options = {}) {
  const token = getToken(app);
  if (!token) throw new Error("Not authenticated");

  const url = `${getApiBase()}${endpoint}`;
  /** @type {Record<string, string>} */
  const headers = {
    Authorization: `Bearer ${token}`,
    .../** @type {Record<string, string>} */ ((options.headers) || {}),
  };

  return fetch(url, { ...options, headers });
}

/**
 * Checks if the stored token is valid by calling the status endpoint.
 * @param {import('electron').App} app
 * @returns {Promise<AuthStatus | null>}
 */
async function checkAuthStatus(app) {
  const token = getToken(app);
  if (!token) return null;

  try {
    const response = await apiFetch(app, "/api/auth/hud/status");
    if (!response.ok) {
      if (response.status === 401) clearToken(app);
      return null;
    }
    /** @type {AuthStatus} */
    const status = await response.json();

    // Fetch account details (plan, credits) — best effort, the HUD still works without it.
    try {
      const acct = await apiFetch(app, "/api/hud/account");
      if (acct.ok) {
        const data = await acct.json();
        status.plan = data.plan;
        status.monthlyCredits = data.monthlyCredits;
        status.creditsUsed = data.creditsUsed;
        status.purchasedCreditsBalance = data.purchasedCreditsBalance;
      } else if (acct.status === 403) {
        // Plan too low — report it so the UI can show the upgrade prompt.
        status.plan = "Starter";
        status.monthlyCredits = 0;
        status.creditsUsed = 0;
      }
    } catch {
      /* best effort */
    }

    return status;
  } catch (e) {
    console.error(
      "[auth] Status check failed:",
      /** @type {Error} */ (e).message,
    );
    return null;
  }
}

// ── Logout ──

/**
 * Revokes the token on the backend and clears local storage.
 * @param {import('electron').App} app
 */
async function logout(app) {
  try {
    await apiFetch(app, "/api/auth/hud/revoke", { method: "POST" });
  } catch {
    /* best effort */
  }
  clearToken(app);
}

// ── IPC registration ──

/**
 * Registers all auth-related IPC handlers. Call once from main.js.
 * @param {import('electron').App} app
 * @param {() => BrowserWindow | null} getMainWindow
 */
function registerAuthIpc(app, getMainWindow) {
  ipcMain.handle("auth-login", async () => {
    const token = await openLoginWindow(app, getMainWindow());
    if (!token) return null;
    const status = await checkAuthStatus(app);
    return status;
  });

  ipcMain.handle("auth-login-password", async (_event, email, password) => {
    try {
      const url = `${getApiBase()}/api/auth/hud/token`;
      const response = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ email, password }),
      });

      if (!response.ok) {
        const data = await response.json().catch(() => ({}));
        return {
          error: data.code || "INVALID_CREDENTIALS",
          status: response.status,
        };
      }

      const data = await response.json();
      saveToken(app, data.token);
      console.log("[auth] Password login succeeded for", data.displayName);
      return await checkAuthStatus(app);
    } catch (e) {
      console.error(
        "[auth] Password login failed:",
        /** @type {Error} */ (e).message,
      );
      return { error: "NETWORK_ERROR", status: 0 };
    }
  });

  ipcMain.handle("auth-logout", async () => {
    await logout(app);
    return true;
  });

  ipcMain.handle("auth-status", async () => {
    return await checkAuthStatus(app);
  });

  ipcMain.handle("auth-api-fetch", async (_event, endpoint, options) => {
    try {
      const response = await apiFetch(app, endpoint, options);
      const body = await response.text();
      return { ok: response.ok, status: response.status, body };
    } catch (e) {
      return { ok: false, status: 0, body: /** @type {Error} */ (e).message };
    }
  });
}

module.exports = {
  registerAuthIpc,
  handleDeepLink,
  getToken,
  loadToken,
  saveToken,
  clearToken,
  checkAuthStatus,
  apiFetch,
  getApiBase,
};
