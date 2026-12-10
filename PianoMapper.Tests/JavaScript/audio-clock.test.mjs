import assert from "node:assert/strict";
import test from "node:test";

import {
    attachAudioClock,
    detachAudioClock,
    toAudioTime,
    toPageTime,
} from "../../PianoMapper.Web/wwwroot/js/audio-clock.js";

test("the audio clock and the page clock convert both ways", () => {
    withClock(({ context, page }) => {
        page.now = 5000;
        context.currentTime = 2;
        attachAudioClock(context);

        assertClose(toPageTime(2.5), 5500);
        assertClose(toAudioTime(5500), 2.5);
    });
});

test("a reading that lags the audio, as Firefox's does while the page is busy, does not move the conversion", () => {
    withClock(({ context, page }) => {
        page.now = 5000;
        context.currentTime = 2;
        attachAudioClock(context);

        page.now = 5030;

        assertClose(toPageTime(2.05), 5050);
    });
});

test("a fresher reading corrects one that lagged", () => {
    withClock(({ context, page }) => {
        page.now = 5000;
        context.currentTime = 1.99;
        attachAudioClock(context);

        page.now = 5010;
        context.currentTime = 2.01;

        assertClose(toPageTime(2.05), 5050);
        page.now = 5020;
        assertClose(toPageTime(2.05), 5050);
    });
});

test("readings older than a second are forgotten, so a clock that drifts slowly is followed", () => {
    withClock(({ context, page }) => {
        page.now = 5000;
        context.currentTime = 2;
        attachAudioClock(context);

        page.now = 6100;
        context.currentTime = 3.095;

        assertClose(toPageTime(3.1), 6105);
    });
});

test("an audio clock that fell back further than a reading can lag is followed at once", () => {
    withClock(({ context, page }) => {
        page.now = 5000;
        context.currentTime = 2;
        attachAudioClock(context);

        page.now = 5100;
        context.currentTime = 1.95;

        assertClose(toPageTime(2), 5150);
    });
});

test("there is no audio time before audio starts or after it is closed", () => {
    withClock(({ context, page }) => {
        assert.equal(toAudioTime(100), null);

        page.now = 5000;
        context.currentTime = 2;
        attachAudioClock(context);
        detachAudioClock();

        assert.equal(toAudioTime(100), null);
    });
});

function withClock(body) {
    const originalPerformance = Object.getOwnPropertyDescriptor(globalThis, "performance");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    const page = { now: 0 };
    Object.defineProperty(globalThis, "performance", { configurable: true, value: { now: () => page.now } });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: { setInterval: () => 1, clearInterval() {} },
    });

    try {
        body({ context: { currentTime: 0 }, page });
    } finally {
        detachAudioClock();
        restoreProperty("performance", originalPerformance);
        restoreProperty("window", originalWindow);
    }
}

function assertClose(actual, expected) {
    assert.ok(Math.abs(actual - expected) < 1e-6, `expected ${actual} to equal ${expected}`);
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
