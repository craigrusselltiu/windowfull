import {
  SESSION_KEY,
  clampTabIndex,
  createSession,
  decideToggle,
  normalizeBounds
} from "./lib/session.js";

const NATIVE_HOST = "io.github.craigrusselltiu.windowfull";
const NATIVE_TIMEOUT_MS = 5000;

let nativePort = null;
let transition = Promise.resolve();
const pendingNativeRequests = new Map();

function requestId() {
  return crypto.randomUUID();
}

function connectNative() {
  if (nativePort) {
    return nativePort;
  }

  const port = chrome.runtime.connectNative(NATIVE_HOST);
  port.onMessage.addListener((message) => {
    const pending = pendingNativeRequests.get(message.requestId);
    if (!pending) {
      return;
    }

    clearTimeout(pending.timeout);
    pendingNativeRequests.delete(message.requestId);
    if (message.ok) {
      pending.resolve(message);
    } else {
      pending.reject(new Error(message.error ?? "The native companion rejected the request."));
    }
  });

  port.onDisconnect.addListener(() => {
    const error = chrome.runtime.lastError?.message ?? "The native companion disconnected.";
    nativePort = null;
    for (const pending of pendingNativeRequests.values()) {
      clearTimeout(pending.timeout);
      pending.reject(new Error(error));
    }
    pendingNativeRequests.clear();
  });

  nativePort = port;
  return port;
}

function sendNative(type, payload = {}) {
  const id = payload.requestId ?? requestId();
  const port = connectNative();

  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => {
      pendingNativeRequests.delete(id);
      reject(new Error("The native companion did not respond in time."));
    }, NATIVE_TIMEOUT_MS);

    pendingNativeRequests.set(id, { resolve, reject, timeout });
    port.postMessage({ ...payload, type, requestId: id });
  });
}

async function getSession() {
  const stored = await chrome.storage.session.get(SESSION_KEY);
  return stored[SESSION_KEY] ?? null;
}

async function setSession(session) {
  await chrome.storage.session.set({ [SESSION_KEY]: session });
}

async function clearSession() {
  await chrome.storage.session.remove(SESSION_KEY);
}

async function notification(title, message) {
  try {
    await chrome.notifications.create({
      type: "basic",
      iconUrl: "icons/windowfull.svg",
      title,
      message
    });
  } catch {
    // A notification is helpful but never worth masking the original result.
  }
}

async function currentBrowserWindow() {
  return chrome.windows.getLastFocused({ populate: true });
}

async function windowExists(windowId) {
  try {
    return await chrome.windows.get(windowId);
  } catch {
    return null;
  }
}

async function enterWindowfull(windowInfo) {
  if (windowInfo.type !== "normal") {
    throw new Error("Windowfull can only start from a normal browser window.");
  }

  const activeTab = windowInfo.tabs?.find((tab) => tab.active);
  if (!activeTab?.id || !windowInfo.id) {
    throw new Error("The browser did not provide an active tab to move.");
  }

  const operationId = requestId();
  const originBounds = normalizeBounds(windowInfo);
  await sendNative("prepare", {
    requestId: operationId,
    expectedBounds: originBounds
  });

  let popup;
  try {
    popup = await chrome.windows.create({
      tabId: activeTab.id,
      type: "popup",
      focused: true,
      ...originBounds
    });
  } catch (error) {
    await sendNative("cancel", { requestId: operationId }).catch(() => {});
    throw error;
  }

  if (!popup?.id) {
    await sendNative("cancel", { requestId: operationId }).catch(() => {});
    throw new Error("The browser created the popup without returning a window ID.");
  }

  const session = createSession(windowInfo, activeTab, popup.id);
  await setSession(session);

  try {
    await sendNative("attach", {
      requestId: operationId,
      browserWindowId: popup.id,
      expectedBounds: normalizeBounds(popup),
      initialState: session.originState
    });
  } catch (error) {
    await restoreSession(session, { detach: false });
    throw error;
  }
}

async function restoreSession(session, options = {}) {
  if (options.detach !== false) {
    await sendNative("detach", { browserWindowId: session.popupWindowId }).catch(() => {});
  }

  const tab = await chrome.tabs.get(session.tabId).catch(() => null);
  if (!tab) {
    await clearSession();
    return;
  }

  const origin = await windowExists(session.originWindowId);
  let restoredWindowId = null;

  if (origin?.type === "normal") {
    try {
      const moved = await chrome.tabs.move(session.tabId, {
        windowId: session.originWindowId,
        index: clampTabIndex(session.originIndex)
      });
      const movedTab = Array.isArray(moved) ? moved[0] : moved;
      restoredWindowId = movedTab.windowId;
      await chrome.tabs.update(session.tabId, { active: true });
    } catch {
      restoredWindowId = null;
    }
  }

  if (restoredWindowId === null) {
    const restored = await chrome.windows.create({
      tabId: session.tabId,
      type: "normal",
      focused: true,
      ...session.originBounds
    });
    restoredWindowId = restored?.id ?? null;

    if (restoredWindowId !== null && ["maximized", "minimized"].includes(session.originState)) {
      await chrome.windows.update(restoredWindowId, { state: session.originState });
    }
  } else {
    await chrome.windows.update(restoredWindowId, { focused: true });
  }

  await clearSession();
}

async function focusSession(session) {
  const popup = await windowExists(session.popupWindowId);
  if (!popup) {
    await clearSession();
    throw new Error("The previous Windowfull window no longer exists. Try the shortcut again.");
  }

  await sendNative("focus", { browserWindowId: session.popupWindowId });
  await chrome.windows.update(session.popupWindowId, { focused: true });
}

async function toggleWindowfull() {
  const windowInfo = await currentBrowserWindow();
  const session = await getSession();

  switch (decideToggle(session, windowInfo.id)) {
    case "enter":
      await enterWindowfull(windowInfo);
      break;
    case "restore":
      await restoreSession(session);
      break;
    case "focus":
      await focusSession(session);
      break;
  }
}

async function toggleControls() {
  const session = await getSession();
  if (!session) {
    throw new Error("There is no active Windowfull window.");
  }

  const response = await sendNative("toggleControls", {
    browserWindowId: session.popupWindowId
  });
  await setSession({ ...session, controlsVisible: response.controlsVisible });
}

function runExclusive(operation) {
  transition = transition
    .catch(() => {})
    .then(operation)
    .catch((error) => notification("Windowfull", error.message));
  return transition;
}

chrome.commands.onCommand.addListener((command) => {
  if (command === "toggle-windowfull") {
    runExclusive(toggleWindowfull);
  } else if (command === "toggle-controls") {
    runExclusive(toggleControls);
  }
});

chrome.action.onClicked.addListener(() => runExclusive(toggleWindowfull));

chrome.windows.onRemoved.addListener((windowId) => {
  runExclusive(async () => {
    const session = await getSession();
    if (session?.popupWindowId !== windowId) {
      return;
    }

    await sendNative("detach", { browserWindowId: windowId }).catch(() => {});
    await clearSession();
  });
});

chrome.runtime.onInstalled.addListener(({ reason }) => {
  if (reason === chrome.runtime.OnInstalledReason.INSTALL) {
    chrome.tabs.create({ url: chrome.runtime.getURL("onboarding.html") });
  }
});

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type === "run-e2e"
      && _sender.id === chrome.runtime.id
      && _sender.url === chrome.runtime.getURL("e2e.html")
      && _sender.tab?.id
      && _sender.tab?.windowId) {
    const probeTabId = _sender.tab.id;
    const probeWindowId = _sender.tab.windowId;
    runExclusive(async () => {
      await new Promise((resolve) => setTimeout(resolve, 3000));
      await chrome.tabs.update(probeTabId, { active: true });
      await chrome.windows.update(probeWindowId, { focused: true });
      await toggleWindowfull();
      const session = await getSession();
      await new Promise((resolve) => setTimeout(resolve, 2000));
      await sendNative("toggleMaximize", { browserWindowId: session.popupWindowId });
      await new Promise((resolve) => setTimeout(resolve, 2000));
      await sendNative("toggleMaximize", { browserWindowId: session.popupWindowId });
      await new Promise((resolve) => setTimeout(resolve, 2000));
      await toggleControls();
      await new Promise((resolve) => setTimeout(resolve, 2000));
      await toggleControls();
      await new Promise((resolve) => setTimeout(resolve, 3000));
      await toggleWindowfull();
    });
    sendResponse({ ok: true });
    return false;
  }

  if (message?.type === "check-native-host") {
    sendNative("ping")
      .then((response) => sendResponse({ ok: true, version: response.version }))
      .catch((error) => sendResponse({ ok: false, error: error.message }));
    return true;
  }

  return false;
});
