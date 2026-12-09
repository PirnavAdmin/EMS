import test from "node:test";
import assert from "node:assert/strict";
import {
  acquireReliableLocation,
  classifyAccuracy,
  clearLocationCache,
  getGeolocationErrorMessage,
} from "./gpsLocation.js";

const mockGeolocation = (impl) => {
  const previousNavigator = globalThis.navigator;
  Object.defineProperty(globalThis, "navigator", {
    configurable: true,
    value: {
      geolocation: impl,
    },
  });
  return () => {
    Object.defineProperty(globalThis, "navigator", {
      configurable: true,
      value: previousNavigator,
    });
  };
};

test("classifyAccuracy allows <=300m and rejects >300m", () => {
  assert.equal(classifyAccuracy(25).tier, "excellent");
  assert.equal(classifyAccuracy(25).allowed, true);
  assert.equal(classifyAccuracy(150).tier, "good");
  assert.equal(classifyAccuracy(150).allowed, true);
  assert.equal(classifyAccuracy(250).tier, "acceptable");
  assert.equal(classifyAccuracy(250).allowed, true);
  assert.equal(classifyAccuracy(350).tier, "poor");
  assert.equal(classifyAccuracy(350).allowed, false);
});

test("acquireReliableLocation resolves immediately on first excellent fix (<=100m)", async () => {
  clearLocationCache();
  let watchCount = 0;
  let clearCount = 0;
  const restore = mockGeolocation({
    watchPosition(success) {
      watchCount += 1;
      queueMicrotask(() => {
        success({
          coords: { latitude: 17.445, longitude: 78.348, accuracy: 24 },
          timestamp: Date.now(),
        });
      });
      return 1;
    },
    clearWatch() {
      clearCount += 1;
    },
  });

  try {
    const start = Date.now();
    const res = await acquireReliableLocation({ useCache: false });
    const elapsed = Date.now() - start;

    assert.equal(watchCount, 1);
    assert.equal(clearCount, 1);
    assert.equal(res.allowed, true);
    assert.equal(res.tier, "excellent");
    assert.equal(res.accuracy, 24);
    assert.ok(elapsed < 1000, `Expected fast GPS completion, took ${elapsed}ms`);

    // Subsequent call within TTL reuses fresh cached fix without re-watching
    const cached = await acquireReliableLocation({ useCache: true });
    assert.equal(cached.fromCache, true);
    assert.equal(watchCount, 1);
  } finally {
    restore();
    clearLocationCache();
  }
});

test("acquireReliableLocation handles permission denied immediately", async () => {
  clearLocationCache();
  const restore = mockGeolocation({
    watchPosition(_success, error) {
      queueMicrotask(() => {
        error({ code: 1, message: "User denied Geolocation" });
      });
      return 2;
    },
    clearWatch() {},
  });

  try {
    await assert.rejects(
      () => acquireReliableLocation({ useCache: false }),
      (err) => err?.code === 1 && /Location permission/i.test(getGeolocationErrorMessage(err))
    );
  } finally {
    restore();
    clearLocationCache();
  }
});
