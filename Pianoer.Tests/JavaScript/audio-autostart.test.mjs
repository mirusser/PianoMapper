import assert from "node:assert/strict";
import test from "node:test";

import { dispose, initialize, startWithoutUserGesture } from "../../Pianoer.Web/wwwroot/js/audio.js";
import { createFakeAudioBuffer } from "./fake-audio-buffer.mjs";

test("audio starts with the page where the browser allows it, and nobody is told to click", async () => {
    await withBrowser({ isAllowed: true }, async ({ contexts, page, press }) => {
        assert.equal(await startWithoutUserGesture(page), true);
        assert.equal(contexts.length, 1);
        assert.equal(contexts[0].state, "running");

        press("pointerdown");
        await settle();
        assert.deepEqual(page.calls, []);
    });
});

test("a browser that refuses leaves resume() pending, so the start gives up after a second", async () => {
    await withBrowser({ isAllowed: false }, async ({ contexts, page, timers }) => {
        const start = startWithoutUserGesture(page);
        let isDecided = false;
        void start.then(() => isDecided = true);
        await settle();
        assert.equal(isDecided, false);
        assert.deepEqual(timers.map(timer => timer.delay), [1000]);

        timers[0].run();
        assert.equal(await start, false);
        assert.equal(contexts[0].state, "suspended");
        assert.deepEqual(page.calls, []);
    });
});

test("Firefox says beforehand that it refuses, so no audio context is made and nothing waits", async () => {
    const policies = [];
    const getAutoplayPolicy = type => {
        policies.push(type);
        return "disallowed";
    };
    await withBrowser({ isAllowed: false, navigator: { getAutoplayPolicy } }, async ({ contexts, page, timers }) => {
        assert.equal(await startWithoutUserGesture(page), false);
        assert.deepEqual(policies, ["audiocontext"]);
        assert.equal(contexts.length, 0);
        assert.equal(timers.length, 0);
    });
});

test("Firefox with the site allowed to autoplay starts audio with the page", async () => {
    await withBrowser({ isAllowed: true, navigator: { getAutoplayPolicy: () => "allowed" } }, async ({ page }) => {
        assert.equal(await startWithoutUserGesture(page), true);
    });
});

for (const type of ["pointerdown", "pointerup", "keydown", "click"]) {
    test(`after a refusal, the first ${type} that counts as a user gesture tells the page once`, async () => {
        await withBrowser({ isAllowed: false }, async ({ navigator, page, press, timers }) => {
            const start = startWithoutUserGesture(page);
            await settle();
            timers[0].run();
            await start;

            // Firefox and Chromium do not count a finger that goes down (it may scroll) or the Escape key.
            navigator.userActivation.isActive = false;
            press(type);
            assert.deepEqual(page.calls, []);

            navigator.userActivation.isActive = true;
            press(type);
            press(type);
            assert.deepEqual(page.calls, ["HandleAudioAllowedAsync"]);
        });
    });
}

test("a click while the start is still undecided starts audio, and the start succeeds", async () => {
    await withBrowser({ isAllowed: false }, async ({ contexts, page, press }) => {
        const start = startWithoutUserGesture(page);
        await settle();

        press("pointerdown");
        assert.deepEqual(page.calls, ["HandleAudioAllowedAsync"]);
        contexts[0].allow();

        assert.equal(await start, true);
    });
});

test("after a refusal, the piano's samples are decoded before the first tap, which then sounds at once", async () => {
    await withBrowser({ isAllowed: false }, async ({ contexts, page, timers }) => {
        const start = startWithoutUserGesture(page);
        await settle();
        assert.equal(contexts[0].decodedSampleCount, 0);

        timers[0].run();
        await start;
        await settle();
        assert.equal(contexts[0].decodedSampleCount, 30);
    });
});

test("audio that starts after the page gave up waiting tells the page, so its notice can go", async () => {
    await withBrowser({ isAllowed: false }, async ({ contexts, page, timers }) => {
        const start = startWithoutUserGesture(page);
        await settle();
        timers[0].run();
        assert.equal(await start, false);

        contexts[0].allow();
        await settle();

        assert.deepEqual(page.calls, ["HandleAudioAllowedAsync"]);
    });
});

test("enabling audio fails instead of waiting forever when the context never runs", async () => {
    await withBrowser({ isAllowed: false }, async ({ timers }) => {
        const enabled = initialize();
        await settle();
        timers[0].run();

        await assert.rejects(enabled, /Web Audio is suspended/);
    });
});

// Safari on iOS puts the context in the state "interrupted" when the phone is locked or the page is left, and leaves it there.
for (const type of ["visibilitychange", "pointerdown", "pointerup", "keydown", "click"]) {
    test(`audio that the phone interrupted goes on at the next ${type}`, async () => {
        await withBrowser({ isAllowed: true }, async ({ contexts, press }) => {
            await initialize();
            contexts[0].state = "interrupted";

            press(type);

            assert.equal(contexts[0].state, "running");
        });
    });
}

test("audio interrupted before the page used it still starts", async () => {
    await withBrowser({ isAllowed: true }, async ({ contexts, page }) => {
        await startWithoutUserGesture(page);
        contexts[0].state = "interrupted";

        await initialize();

        assert.equal(contexts[0].state, "running");
    });
});

test("a page in the background, audio that runs and a closed page resume nothing", async () => {
    await withBrowser({ isAllowed: true }, async ({ contexts, press }) => {
        await initialize();
        await initialize();
        const [context] = contexts;
        let resumeCount = 0;
        context.resume = () => {
            resumeCount++;
            return Promise.reject(new Error("not now"));
        };

        press("click");
        context.state = "interrupted";
        document.hidden = true;
        press("visibilitychange");
        assert.equal(resumeCount, 0);

        document.hidden = false;
        press("visibilitychange");
        await settle();
        assert.equal(resumeCount, 1, "one listener, and a refusal is no error");

        await dispose();
        context.state = "interrupted";
        press("click");
        assert.equal(resumeCount, 1);
    });
});

test("the start fails where the browser has no Web Audio", async () => {
    await withBrowser({ isAllowed: true, hasWebAudio: false }, async ({ page }) => {
        await assert.rejects(startWithoutUserGesture(page), /Web Audio is not supported/);
    });
});

function settle() {
    return new Promise(resolve => setImmediate(resolve));
}

// A browser that starts an audio context right away, or keeps it suspended with resume() pending until allow().
async function withBrowser({ isAllowed, hasWebAudio = true, navigator = {} }, body) {
    const names = ["document", "fetch", "navigator", "window"];
    const originals = names.map(name => Object.getOwnPropertyDescriptor(globalThis, name));
    const contexts = [];
    const timers = [];

    class FakeAudioContext {
        #resumed = [];

        constructor() {
            this.state = "suspended";
            this.currentTime = 0;
            this.decodedSampleCount = 0;
            contexts.push(this);
        }

        resume() {
            return new Promise(resolve => {
                this.#resumed.push(resolve);
                if (isAllowed) {
                    this.allow();
                }
            });
        }

        createAnalyser() {
            return { connect() { } };
        }

        createGain() {
            return { connect() { }, gain: {} };
        }

        decodeAudioData() {
            this.decodedSampleCount++;
            return Promise.resolve(createFakeAudioBuffer());
        }

        allow() {
            this.state = "running";
            this.#resumed.splice(0).forEach(resolve => resolve());
        }

        close() {
            this.state = "closed";
            return Promise.resolve();
        }
    }

    const document = Object.assign(new EventTarget(), { cookie: "", querySelectorAll: () => [] });
    const fakeNavigator = { userActivation: { isActive: true }, ...navigator };
    const values = {
        document,
        fetch: () => Promise.resolve({ ok: true, arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)) }),
        navigator: fakeNavigator,
        window: {
            AudioContext: hasWebAudio ? FakeAudioContext : undefined,
            clearInterval() { },
            clearTimeout() { },
            setInterval() { },
            setTimeout: (run, delay) => timers.push({ run, delay }),
        },
    };
    for (const name of names) {
        Object.defineProperty(globalThis, name, { configurable: true, value: values[name] });
    }

    const calls = [];
    const page = {
        calls,
        invokeMethodAsync(method) {
            calls.push(method);
            return Promise.resolve();
        },
    };
    try {
        await body({
            contexts,
            navigator: fakeNavigator,
            page,
            press: type => document.dispatchEvent(new Event(type)),
            timers,
        });
    } finally {
        await dispose();
        names.forEach((name, index) => restoreProperty(name, originals[index]));
    }
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
