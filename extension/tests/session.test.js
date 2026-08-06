import test from "node:test";
import assert from "node:assert/strict";
import {
  clampTabIndex,
  createSession,
  decideToggle,
  normalizeBounds
} from "../lib/session.js";

test("decideToggle enters without a session", () => {
  assert.equal(decideToggle(null, 10), "enter");
});

test("decideToggle restores only from the clean popup", () => {
  const session = { popupWindowId: 42 };
  assert.equal(decideToggle(session, 42), "restore");
  assert.equal(decideToggle(session, 12), "focus");
});

test("normalizeBounds supplies safe sizes", () => {
  assert.deepEqual(normalizeBounds({ left: 4, top: 8, width: 100, height: 80 }), {
    left: 4,
    top: 8,
    width: 320,
    height: 240
  });
});

test("createSession keeps only window and tab metadata", () => {
  const session = createSession(
    { id: 1, left: 10, top: 20, width: 900, height: 700, state: "normal" },
    { id: 2, index: 3, url: "https://private.example", title: "Private" },
    4
  );

  assert.equal(session.originWindowId, 1);
  assert.equal(session.tabId, 2);
  assert.equal(session.popupWindowId, 4);
  assert.equal("url" in session, false);
  assert.equal("title" in session, false);
});

test("clampTabIndex falls back to the end", () => {
  assert.equal(clampTabIndex(2), 2);
  assert.equal(clampTabIndex(-4), -1);
  assert.equal(clampTabIndex(undefined), -1);
});
