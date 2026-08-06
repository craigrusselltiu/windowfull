export const SESSION_KEY = "windowfullSession";

export function decideToggle(session, currentWindowId) {
  if (!session) {
    return "enter";
  }

  return session.popupWindowId === currentWindowId ? "restore" : "focus";
}

export function normalizeBounds(windowInfo) {
  return {
    left: Number.isFinite(windowInfo.left) ? windowInfo.left : 100,
    top: Number.isFinite(windowInfo.top) ? windowInfo.top : 100,
    width: Number.isFinite(windowInfo.width) ? Math.max(windowInfo.width, 320) : 1200,
    height: Number.isFinite(windowInfo.height) ? Math.max(windowInfo.height, 240) : 800
  };
}

export function createSession(windowInfo, tabInfo, popupWindowId) {
  return {
    popupWindowId,
    tabId: tabInfo.id,
    originWindowId: windowInfo.id,
    originIndex: tabInfo.index,
    originBounds: normalizeBounds(windowInfo),
    originState: windowInfo.state ?? "normal",
    controlsVisible: true
  };
}

export function clampTabIndex(index) {
  return Number.isInteger(index) && index >= 0 ? index : -1;
}
