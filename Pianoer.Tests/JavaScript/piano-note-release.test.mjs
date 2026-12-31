import assert from "node:assert/strict";
import test from "node:test";

import {
    clear,
    dispose as disposeAudio,
    getActiveNoteCount,
    initialize,
    isAudioActive,
    liftPedal,
    noteOff,
    noteOn,
    scheduleScore,
    scheduleScoreAhead,
    stopScore,
} from "../../Pianoer.Web/wwwroot/js/audio.js";
import { createFakeAudioBuffer } from "./fake-audio-buffer.mjs";

// Velocity 100 maps to piano sample layer 15 and velocity 20 to layer 1; initialize() preloads the default layer (10).
const slowVelocity = 100;
const slowLayerSuffix = "v15.mp3";
const fastVelocity = 20;
const releaseSeconds = 0.08;

test("a key skips the near silence that its recording starts with, so it is not heard that much late", async () => {
    await withPianoAudio(async ({ gains, sources }) => {
        await noteOn("key", 440, 2, false);

        // From 2 ms before the tone, faded in by the time it is there.
        assert.deepEqual(sources[0].startTimes, [2]);
        assertCloseTo(sources[0].offsets[0], 0.028);
        assertCloseTo(gains.at(-1).ramps[0][1], 2.003);
    }, { quietMilliseconds: 30 });
});

test("a recording that is loud from its first sample is played from there", async () => {
    await withPianoAudio(async ({ sources }) => {
        await noteOn("key", 440, 2, false);

        assert.deepEqual(sources[0].offsets, [0]);
    });
});

test("a tap released while its piano samples are still loading sounds as a short note and is released", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const pending = noteOn("tap", 440, 2, false, slowVelocity);
        noteOff("tap", 2.1);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.equal(sources.length, 1);
        assert.deepEqual(sources[0].startTimes, [2.4]);
        assert.equal(sources[0].stopTimes.length, 1);
        // Late start plus the held 0.1 s plus the normal release.
        assertCloseTo(sources[0].stopTimes[0], 2.4 + 0.1 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a note released at the same instant it started while loading is still released", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const pending = noteOn("tap", 440, 2, false, slowVelocity);
        noteOff("tap", 2);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.equal(sources[0].stopTimes.length, 1);
        assertCloseTo(sources[0].stopTimes[0], 2.4 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a note that is still held when its piano samples finish loading keeps sounding until released", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const pending = noteOn("held", 440, 2, false, slowVelocity);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.equal(sources[0].stopTimes.length, 0);
        assert.equal(getActiveNoteCount(), 1);

        noteOff("held", 3);

        assert.equal(sources[0].stopTimes.length, 1);
        assertCloseTo(sources[0].stopTimes[0], 3 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a note released while another pitch is loading does not release the loading pitch", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const pending = noteOn("a", 440, 2, false, slowVelocity);
        noteOff("b", 2.1);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.equal(sources[0].stopTimes.length, 0);
        assert.equal(getActiveNoteCount(), 1);
    });
});

test("note on, note off, then note on again while loading releases only the first note", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const first = noteOn("key", 440, 2, false, slowVelocity);
        noteOff("key", 2.03);
        const second = noteOn("key", 440, 2.06, false, slowVelocity);
        context.currentTime = 2.3;
        layer.open();
        await Promise.all([first, second]);

        assert.equal(sources.length, 2);
        assert.equal(sources[0].stopTimes.length, 1);
        assertCloseTo(sources[0].stopTimes[0], 2.3 + 0.03 + releaseSeconds);
        assert.equal(sources[1].stopTimes.length, 0);
        assert.equal(getActiveNoteCount(), 1);

        noteOff("key", 2.8);

        assert.equal(sources[1].stopTimes.length, 1);
        assertCloseTo(sources[1].stopTimes[0], 2.8 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("retriggering a pitch that is still loading releases the first note at the retrigger", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const first = noteOn("key", 440, 2, false, slowVelocity);
        const second = noteOn("key", 440, 2.05, false, slowVelocity);
        context.currentTime = 2.3;
        layer.open();
        await Promise.all([first, second]);

        assert.equal(sources.length, 2);
        assert.equal(sources[0].stopTimes.length, 1);
        assertCloseTo(sources[0].stopTimes[0], 2.3 + 0.05 + releaseSeconds);
        assert.equal(sources[1].stopTimes.length, 0);
        assert.equal(getActiveNoteCount(), 1);

        noteOff("key", 2.8);

        assert.equal(sources[1].stopTimes.length, 1);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a released note that finishes loading after a newer note of the same pitch does not release the newer note", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const slowLayer = holdLayer(slowLayerSuffix);

        const first = noteOn("key", 440, 2, false, slowVelocity);
        noteOff("key", 2.03);
        context.currentTime = 2.1;
        await noteOn("key", 440, 2.06, false, fastVelocity);
        assert.equal(sources.length, 1);
        assert.equal(getActiveNoteCount(), 1);

        context.currentTime = 2.5;
        slowLayer.open();
        await first;

        assert.equal(sources.length, 2);
        assert.equal(sources[0].stopTimes.length, 0, "the newer note must keep sounding");
        assert.equal(sources[1].stopTimes.length, 1, "the late first note is released by its own note off");
        assertCloseTo(sources[1].stopTimes[0], 2.5 + 0.03 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 1);

        noteOff("key", 3);

        assert.equal(sources[0].stopTimes.length, 1);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("clearing while a note is loading releases it when it is created", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);

        const pending = noteOn("key", 440, 2, false, slowVelocity);
        clear(2.2);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.equal(sources.length, 1);
        assert.equal(sources[0].stopTimes.length, 1);
        assertCloseTo(sources[0].stopTimes[0], 2.4 + 0.2 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a failed sample load does not swallow a later note off for an earlier note of the same pitch", async () => {
    await withPianoAudio(async ({ sources, holdLayer }) => {
        await noteOn("key", 440, 2, false);
        assert.equal(getActiveNoteCount(), 1);

        const layer = holdLayer(slowLayerSuffix);
        const failing = noteOn("key", 440, 2.5, false, slowVelocity);
        layer.fail(new Error("offline"));
        await assert.rejects(failing, /offline/);

        noteOff("key", 3);

        assert.equal(sources.length, 1);
        assert.equal(sources[0].stopTimes.length, 1);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a note let go while the pedal is down sounds on until the pedal comes up", async () => {
    for (const hasCancelAndHold of [false, true]) {
        await withPianoAudio(async ({ context, sources, gains }) => {
            await noteOn("key", 440, 2, false);
            noteOff("key", 2.5, true);
            context.currentTime = 6;

            assert.deepEqual(sources[0].stopTimes, []);
            assert.equal(getActiveNoteCount(), 1);

            liftPedal(6.1);

            assertCloseTo(sources[0].stopTimes[0], 6.1 + releaseSeconds);
            assert.deepEqual(gains.at(-1).values.at(-1), [1, 6.1]);
            assert.equal(getActiveNoteCount(), 0);
        }, { hasCancelAndHold });
    }
});

test("the pedal coming up leaves the keys that are still down alone", async () => {
    await withPianoAudio(async ({ sources }) => {
        await noteOn("held", 440, 2, false);

        liftPedal(3);

        assert.deepEqual(sources[0].stopTimes, []);
        assert.equal(getActiveNoteCount(), 1);
    });
});

test("a key struck again under the pedal ends its earlier note, whatever plays it, and no other one", async () => {
    await withPianoAudio(async ({ context, sources }) => {
        // One pointer after the other has the same id, here on another key.
        await noteOn("pointer:1", 440, 2, false);
        noteOff("pointer:1", 2.1, true);
        await noteOn("pointer:1", 660, 2.2, false);
        noteOff("pointer:1", 2.3, true);
        assert.deepEqual(sources.map(source => source.stopTimes.length), [0, 0]);
        context.currentTime = 3;

        await noteOn("midi:piano:0:69", 440, 3, false);

        assertCloseTo(sources[0].stopTimes[0], 3 + releaseSeconds);
        assert.deepEqual(sources[1].stopTimes, []);
        assert.deepEqual(sources[2].stopTimes, []);
        assert.equal(getActiveNoteCount(), 2);
    });
});

test("a tap under the pedal whose samples are still loading sounds until the pedal comes up", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);
        const pending = noteOn("tap", 440, 2, false, slowVelocity);
        noteOff("tap", 2.1, true);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assert.deepEqual(sources[0].stopTimes, []);
        assert.equal(getActiveNoteCount(), 1);

        liftPedal(4);

        assertCloseTo(sources[0].stopTimes[0], 4 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a tap under the pedal lasts until the pedal came up, also when its samples were loaded after that", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);
        const pending = noteOn("tap", 440, 2, false, slowVelocity);
        noteOff("tap", 2.1, true);
        liftPedal(2.3);
        context.currentTime = 2.4;
        layer.open();
        await pending;

        assertCloseTo(sources[0].stopTimes[0], 2.4 + 0.3 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a key struck again under the pedal while its first samples load is left with one note", async () => {
    await withPianoAudio(async ({ context, sources, holdLayer }) => {
        const layer = holdLayer(slowLayerSuffix);
        const first = noteOn("key", 440, 2, false, slowVelocity);
        noteOff("key", 2.1, true);
        const second = noteOn("key", 440, 2.2, false, slowVelocity);
        context.currentTime = 2.4;
        layer.open();
        await Promise.all([first, second]);

        assert.deepEqual(sources.map(source => source.stopTimes.length), [1, 0]);
        assert.equal(getActiveNoteCount(), 1);
    });
});

test("clearing ends what the pedal holds, so nothing sounds on into a run", async () => {
    await withPianoAudio(async ({ sources }) => {
        await noteOn("key", 440, 2, false);
        noteOff("key", 2.1, true);

        clear(3);

        assertCloseTo(sources[0].stopTimes[0], 3 + releaseSeconds);
        assert.equal(getActiveNoteCount(), 0);
        liftPedal(4);
        assert.equal(sources[0].stopTimes.length, 1);
    });
});

test("a score scheduled ahead is anchored once the audio clock is fresh and handed over in a task of its own", async () => {
    await withPianoAudio(async ({ context, sources, elapse }) => {
        const originalSetTimeout = globalThis.setTimeout;
        const tasks = [];
        globalThis.setTimeout = callback => tasks.push(callback);
        try {
            let anchor;
            const scheduling = scheduleScoreAhead(
                packScoreEvents([[440, 0, 0.2], [660, 0.25, 0.2]]),
                0.05,
                slowVelocity).then(value => {
                    anchor = value;
                });

            // The page was busy for 300 ms, as it is right after loading a long score. In the first task after that Firefox
            // still reads the audio clock from before it (measured), and only in the second where it is, up to a block
            // behind: notes anchored on the old clock were due before the audio thread got them.
            elapse(300);
            await settleMicrotasks();
            assert.equal(sources.length, 0);
            assert.equal(tasks.length, 1);
            context.currentTime = 2.01;
            tasks.shift()();
            await settleMicrotasks();
            assert.equal(sources.length, 0);
            assert.equal(tasks.length, 1);

            context.currentTime = 2.29;
            tasks.shift()();
            await settleMicrotasks();

            // Firefox hands an audio thread the nodes a task created only when that task ends: end it right away.
            assert.equal(sources.length, 2);
            assertCloseTo(sources[0].startTimes[0], 2.35);
            assertCloseTo(sources[0].stopTimes[0], 2.35 + 0.2 + releaseSeconds);
            assertCloseTo(sources[1].startTimes[0], 2.6);
            assert.equal(anchor, undefined);
            assert.equal(tasks.length, 1);

            tasks.shift()();
            await scheduling;

            assertCloseTo(anchor, 2.35);
        } finally {
            globalThis.setTimeout = originalSetTimeout;
        }

        // The packed events sound as the same frequencies and velocity would through noteOn.
        await noteOn("reference-0", 440, 5, false, slowVelocity);
        await noteOn("reference-1", 660, 5, false, slowVelocity);
        assert.deepEqual(sources[0].rates, sources[2].rates);
        assert.deepEqual(sources[1].rates, sources[3].rates);
    });
});

test("stopping a score cancels the cleanup timers its notes were given when they were scheduled", async () => {
    await withPianoAudio(async ({ pendingTimers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 440, startTimeSeconds: 3, durationSeconds: 100 },
            { noteId: "score-1", frequency: 660, startTimeSeconds: 4, durationSeconds: 100 },
        ]);
        assert.equal(pendingTimers.size, 2);

        stopScore();

        // Each note keeps one timer, now for its release, instead of also holding its nodes until the old end time.
        assert.equal(pendingTimers.size, 2);
        assert.ok([...pendingTimers.values()].every(delayMilliseconds => delayMilliseconds < 1000));
        assert.equal(getActiveNoteCount(), 0);
    });
});

test("a long score's notes enter the audio graph shortly before they are due, so a phone can render it in time", async () => {
    await withPianoAudio(async ({ context, sources, runIntervals }) => {
        const noteCount = 200;
        const firstNoteSeconds = 2.05;
        const noteSpacingSeconds = 0.5;
        await scheduleScore(Array.from({ length: noteCount }, (_, index) => ({
            noteId: `score-${index}`,
            frequency: 440,
            startTimeSeconds: firstNoteSeconds + (index * noteSpacingSeconds),
            durationSeconds: 0.4,
        })));

        // Chromium renders every started node all the time, also one that is due minutes later.
        assert.ok(sources.length > 0 && sources.length < 20, `${sources.length} of ${noteCount} notes in the graph`);

        // A hidden tab's timers run once a second, and a busy page's no sooner than it is free.
        while (sources.length < noteCount && context.currentTime < 200) {
            const createdCount = sources.length;
            context.currentTime += 1;
            runIntervals();
            for (const source of sources.slice(createdCount)) {
                assert.ok(source.startTimes[0] > context.currentTime, "every note is created before it is due");
            }
        }

        assert.equal(sources.length, noteCount);
        sources.forEach((source, index) =>
            assertCloseTo(source.startTimes[0], firstNoteSeconds + (index * noteSpacingSeconds)));
    });
});

test("a score is still playing in a rest longer than its look-ahead, and stopping it there drops the rest of it", async () => {
    await withPianoAudio(async ({ context, sources, runIntervals }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 440, startTimeSeconds: 50, durationSeconds: 1 },
            { noteId: "score-1", frequency: 660, startTimeSeconds: 51, durationSeconds: 1 },
        ]);
        assert.equal(sources.length, 0);
        assert.equal(isAudioActive(), true);
        assert.equal(getActiveNoteCount(), 2);

        stopScore();
        assert.equal(isAudioActive(), false);
        assert.equal(getActiveNoteCount(), 0);

        context.currentTime = 49;
        runIntervals();
        assert.equal(sources.length, 0);
    });
});

test("score notes that ended while the page stood still are left out, not sounded late all at once", async () => {
    await withPianoAudio(async ({ context, sources, runIntervals }) => {
        await scheduleScore(Array.from({ length: 40 }, (_, index) => ({
            noteId: `score-${index}`,
            frequency: 440,
            startTimeSeconds: 10 + index,
            durationSeconds: 0.9,
        })));

        // The audio plays on while the page cannot run its timers.
        context.currentTime = 30.5;
        runIntervals();

        assert.deepEqual(sources.map(source => source.startTimes[0]), [30.5, 31, 32, 33]);
        assert.equal(getActiveNoteCount(), 4 + 16);
    });
});

test("a quieter score note rises only to its volume and is released from there", async () => {
    await withPianoAudio(async ({ context, gains }) => {
        const gainCount = gains.length;
        await scheduleScore([
            { noteId: "score-0", frequency: 440, volume: 0.3, startTimeSeconds: 3, durationSeconds: 1 },
        ]);
        const envelope = gains[gainCount];

        // The attack, then the release its end was scheduled with.
        assert.equal(gains.length, gainCount + 1);
        assertCloseTo(envelope.ramps[0][0], 0.3);

        context.currentTime = 3.5;
        stopScore();

        // Like Firefox, the fake has no cancelAndHoldAtTime: the release holds the gain the note has reached, not full.
        const [releaseGain, releaseTime] = envelope.values.at(-1);
        assertCloseTo(releaseGain, 0.3);
        assertCloseTo(releaseTime, 3.5);
    });
});

test("a score note holds its gain until its end where the browser has cancelAndHoldAtTime, as Chromium does", async () => {
    await withPianoAudio(async ({ gains }) => {
        const gainCount = gains.length;
        await scheduleScore([
            { noteId: "score-0", frequency: 440, volume: 0.3, startTimeSeconds: 3, durationSeconds: 1 },
        ]);
        const envelope = gains[gainCount];

        // Without a value at the note's end, the release ramp runs from the end of the attack: the note fades all along.
        const [heldGain, heldUntil] = envelope.values.at(-1);
        assertCloseTo(heldGain, 0.3);
        assertCloseTo(heldUntil, 4);
        assertCloseTo(envelope.ramps.at(-1)[1], 4 + releaseSeconds);
    }, { hasCancelAndHold: true });
});

test("a score note on this device sounds until its key is struck again", async () => {
    await withPianoAudio(async ({ sources }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 440, startTimeSeconds: 3, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: 440, startTimeSeconds: 3.5, durationSeconds: 0.5 },
        ]);

        // Only the MIDI piano needs a gap between the two.
        assertCloseTo(sources[0].stopTimes[0], 3.5 + releaseSeconds);
    });
});

test("stopping a score leaves a note that is already fading out to its fade", async () => {
    await withPianoAudio(async ({ context, gains, sources }) => {
        const gainCount = gains.length;
        await scheduleScore([
            { noteId: "score-0", frequency: 440, startTimeSeconds: 3, durationSeconds: 1 },
        ]);
        const envelope = gains[gainCount];
        const scheduledValues = [...envelope.values];

        context.currentTime = 4.04;
        stopScore();

        // Releasing it again would start a second fade from its full gain.
        assert.deepEqual(envelope.values, scheduledValues);
        assert.equal(sources[0].stopTimes.length, 1);
        assert.equal(getActiveNoteCount(), 0);
    });
});

function packScoreEvents(events) {
    return new Uint8Array(new Float64Array(events.flat()).buffer);
}

function settleMicrotasks() {
    return new Promise(resolve => setImmediate(resolve));
}

function assertCloseTo(actual, expected) {
    assert.ok(Math.abs(actual - expected) < 1e-9, `expected ${actual} to equal ${expected}`);
}

// Runs the test body against a Web Audio fake that records every buffer source's start and stop times and every gain's
// scheduled values, with a piano sample fetch that a test can hold back per velocity layer to model a layer that is not
// loaded yet.
async function withPianoAudio(body, { hasCancelAndHold = false, quietMilliseconds = 0 } = {}) {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalPerformance = Object.getOwnPropertyDescriptor(globalThis, "performance");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    const sources = [];
    const gains = [];
    const gates = new Map();
    const pendingTimers = new Map();
    const intervals = new Map();
    let pageTime = 5000;
    let nextTimerId = 1;
    let context;

    class FakeAudioContext {
        constructor() {
            this.currentTime = 2;
            this.destination = {};
            this.state = "running";
            context = this;
        }

        createAnalyser() {
            return { connect() {} };
        }

        createGain() {
            const gain = {
                value: 0,
                ramps: [],
                values: [],
                cancelScheduledValues() {},
                exponentialRampToValueAtTime(value, time) {
                    gain.ramps.push([value, time]);
                },
                setValueAtTime(value, time) {
                    gain.values.push([value, time]);
                },
            };
            if (hasCancelAndHold) {
                // It only shortens a ramp that is still running: after the attack it adds nothing to hold the gain.
                gain.cancelAndHoldAtTime = () => {};
            }

            gains.push(gain);
            return { connect() {}, disconnect() {}, gain };
        }

        createBufferSource() {
            const source = {
                startTimes: [],
                offsets: [],
                stopTimes: [],
                rates: [],
                playbackRate: { setValueAtTime(value) { source.rates.push(value); } },
                connect() {},
                disconnect() {},
                start(when, offset) {
                    this.startTimes.push(when);
                    this.offsets.push(offset);
                },
                stop(when) {
                    this.stopTimes.push(when);
                },
            };
            sources.push(source);
            return source;
        }

        close() {
            this.state = "closed";
            return Promise.resolve();
        }

        decodeAudioData() {
            return Promise.resolve(createFakeAudioBuffer(quietMilliseconds));
        }
    }

    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: { addEventListener() { }, cookie: "", querySelector: () => null, querySelectorAll: () => [] },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: async url => {
            const gate = [...gates].find(([suffix]) => String(url).endsWith(suffix))?.[1];
            await gate?.promise;
            return { ok: true, arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)) };
        },
    });
    Object.defineProperty(globalThis, "performance", {
        configurable: true,
        value: { now: () => pageTime },
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval: id => intervals.delete(id),
            clearTimeout: id => pendingTimers.delete(id),
            setInterval: callback => {
                const id = nextTimerId++;
                intervals.set(id, callback);
                return id;
            },
            setTimeout: (callback, delayMilliseconds) => {
                const id = nextTimerId++;
                pendingTimers.set(id, delayMilliseconds);
                return id;
            },
        },
    });

    try {
        await initialize();
        await body({
            get context() {
                return context;
            },
            sources,
            gains,
            pendingTimers,
            runIntervals: () => [...intervals.values()].forEach(callback => callback()),
            elapse(milliseconds) {
                pageTime += milliseconds;
            },
            holdLayer(suffix) {
                const gate = {};
                gate.promise = new Promise((resolve, reject) => {
                    gate.resolve = resolve;
                    gate.reject = reject;
                });
                gates.set(suffix, gate);
                return {
                    open() {
                        gates.delete(suffix);
                        gate.resolve();
                    },
                    fail(error) {
                        gates.delete(suffix);
                        gate.reject(error);
                    },
                };
            },
        });
    } finally {
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("performance", originalPerformance);
        restoreProperty("window", originalWindow);
    }
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
