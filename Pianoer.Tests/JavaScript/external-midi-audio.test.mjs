import assert from "node:assert/strict";
import test from "node:test";

import {
    dispose as disposeMidi,
    connect,
} from "../../Pianoer.Web/wwwroot/js/midi.js";
import {
    clear,
    dispose as disposeAudio,
    getSoundSource,
    initialize,
    isMidiSoundWaiting,
    liftPedal,
    moveMetronomeDownbeat,
    noteOff,
    noteOn,
    scheduleScore,
    scheduleScoreAhead,
    setMetronomeSound,
    setSoundSource,
    startMetronome,
    startMetronomeAhead,
    startMetronomeAlong,
    startMetronomeRun,
    stopMetronome,
    stopScore,
} from "../../Pianoer.Web/wwwroot/js/audio.js";
import { createFakeAudioBuffer } from "./fake-audio-buffer.mjs";

// The metronome on the page is drawn only in the frames a test asks for.
let drawFrame;
globalThis.requestAnimationFrame = callback => {
    drawFrame = callback;
    return 1;
};

test("audio initialization uses this device while the MIDI piano the learner chose is not connected, and keeps the choice", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            addEventListener() { },
            cookie: "pianomapper-sound-source=external-midi",
            querySelector: () => null,
            querySelectorAll: () => [],
        },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: () => Promise.resolve({
            ok: true,
            arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)),
        }),
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            setInterval: () => 1,
            setTimeout() {
                return 1;
            },
        },
    });

    try {
        await initialize();

        assert.equal(getSoundSource(), "piano");
        assert.equal(document.cookie, "pianomapper-sound-source=external-midi");
        assert.equal(isMidiSoundWaiting(), true);
        await assert.rejects(
            setSoundSource("external-midi"),
            /Connect a Roland piano before selecting MIDI piano/);
        assert.equal(isMidiSoundWaiting(), true);
    } finally {
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("the MIDI piano's sound no longer waits once it is used", async () => {
    const output = { id: "roland", manufacturer: "Roland", name: "Roland", state: "connected", open: () => Promise.resolve(), close: () => Promise.resolve(), send() {} };
    const access = { inputs: new Map(), outputs: new Map([[output.id, output]]), onstatechange: null };
    const values = {
        document: { addEventListener() { }, cookie: "pianomapper-sound-source=external-midi", querySelector: () => null, querySelectorAll: () => [] },
        fetch: () => Promise.resolve({ ok: true, arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)) }),
        navigator: { requestMIDIAccess: () => Promise.resolve(access) },
        window: { AudioContext: FakeAudioContext, clearInterval() {}, clearTimeout() {}, setInterval: () => 1, setTimeout: () => 1 },
    };
    const originals = Object.keys(values).map(name => [name, Object.getOwnPropertyDescriptor(globalThis, name)]);
    for (const [name, value] of Object.entries(values)) {
        Object.defineProperty(globalThis, name, { configurable: true, value });
    }

    try {
        await initialize();
        assert.equal(isMidiSoundWaiting(), true);

        await connect({ invokeMethodAsync: () => Promise.resolve() });
        await setSoundSource("external-midi");

        assert.equal(getSoundSource(), "external-midi");
        assert.equal(isMidiSoundWaiting(), false);
    } finally {
        await disposeAudio();
        await disposeMidi();
        for (const [name, descriptor] of originals) {
            restoreProperty(name, descriptor);
        }
    }
});

test("audio initialization replaces a saved synth choice, which is no longer offered, with this device", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            addEventListener() { },
            cookie: "pianomapper-sound-source=synth",
            querySelector: () => null,
            querySelectorAll: () => [],
        },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: () => Promise.resolve({
            ok: true,
            arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)),
        }),
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            setInterval: () => 1,
            setTimeout() {
                return 1;
            },
        },
    });

    try {
        await initialize();

        assert.equal(getSoundSource(), "piano");
        assert.match(document.cookie, /^pianomapper-sound-source=piano;/);
        assert.equal(isMidiSoundWaiting(), false);
    } finally {
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("external MIDI sound sends generated notes to Roland without echoing its input", async () => {
    const sent = [];
    const output = {
        id: "roland-output",
        manufacturer: "Roland",
        name: "Roland Digital Piano MIDI 1",
        state: "connected",
        open: () => Promise.resolve(),
        close: () => Promise.resolve(),
        send(data, timestamp) {
            sent.push({ data: [...data], timestamp });
        },
    };
    const access = {
        inputs: new Map(),
        outputs: new Map([[output.id, output]]),
        onstatechange: null,
    };
    const timers = createFakeTimers();
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            addEventListener() { },
            cookie: "pianomapper-sound-source=external-midi",
            querySelector: () => null,
            querySelectorAll: () => [],
        },
    });
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(access) },
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            clearTimeout: timers.clear,
            setInterval: () => 1,
            setTimeout: timers.set,
        },
    });

    try {
        await connect({ invokeMethodAsync: () => Promise.resolve() });
        await initialize();

        await noteOn("midi:roland-input:0:69", 440, 2, true, 76);
        noteOff("midi:roland-input:0:69", 2.1);
        timers.runAll();
        assert.deepEqual(sent, []);

        await noteOn("test-note", 440, 2.2, false, 96);
        noteOff("test-note", 2.5);
        timers.runAll();

        assert.deepEqual(sent.map(message => message.data), [
            [0x93, 69, 96],
            [0x83, 69, 0],
        ]);
        assert.ok(sent.every(message => Number.isFinite(message.timestamp)));

        sent.length = 0;
        await scheduleScore([
            {
                noteId: "score-0",
                frequency: 261.625565,
                velocity: 84,
                startTimeSeconds: 2.25,
                durationSeconds: 0.5,
            },
        ]);
        await clear(2.1);
        timers.runAll();

        assert.deepEqual(sent.map(message => message.data), [
            [0x93, 60, 84],
            [0x83, 60, 0],
        ]);
    } finally {
        await disposeAudio();
        disposeMidi();
        restoreProperty("document", originalDocument);
        restoreProperty("navigator", originalNavigator);
        restoreProperty("window", originalWindow);
    }
});

test("a score is handed to the FP-10 note by note shortly before each is due, not in full", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 261.625565, velocity: 84, startTimeSeconds: 2.05, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: 293.664768, velocity: 84, startTimeSeconds: 3, durationSeconds: 0.5 },
        ]);

        // Only the note due within the lead is on the port; the rest waits for its timer.
        assert.deepEqual(sent.map(message => message.data), [[0x93, 60, 84]]);

        timers.runAll();

        assert.deepEqual(sent.map(message => message.data).sort(), [
            [0x83, 60, 0],
            [0x83, 62, 0],
            [0x93, 60, 84],
            [0x93, 62, 84],
        ].sort());
        stopScore();
    });
});

test("FP-10 score notes keep their spacing when the audio clock reads differently by the time they are handed over", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 261.625565, velocity: 84, startTimeSeconds: 2.05, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: 293.664768, velocity: 84, startTimeSeconds: 3, durationSeconds: 0.5 },
        ]);

        // Firefox steps currentTime by whole audio blocks; a note timed when it is handed over would move with it.
        lastCreatedAudioContext.currentTime = 2.937;
        timers.runAll();

        const noteOns = sent.filter(message => message.data[0] === 0x93);
        assert.ok(Math.abs(noteOns[1].timestamp - noteOns[0].timestamp - 950) < 1);
        stopScore();
    });
});

test("a note ends on the MIDI piano before its key is struck again, as a browser may swap two messages for one moment", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        await scheduleScore([
            { noteId: "other-key", frequency: graceNoteD, startTimeSeconds: 3, durationSeconds: 0.5 },
            { noteId: "first", frequency: middleC, startTimeSeconds: 3, durationSeconds: 0.5 },
            // The other hand holds the same key, also when it is struck a second time, up to the third.
            { noteId: "held", frequency: middleC, startTimeSeconds: 3, durationSeconds: 1 },
            { noteId: "second", frequency: middleC, startTimeSeconds: 3.5, durationSeconds: 0.5 },
            // Both hands strike it together, for less than the gap.
            { noteId: "short", frequency: middleC, startTimeSeconds: 4, durationSeconds: 0.018 },
            { noteId: "short-too", frequency: middleC, startTimeSeconds: 4, durationSeconds: 0.018 },
            { noteId: "last", frequency: middleC, startTimeSeconds: 4.018, durationSeconds: 0.5 },
        ]);
        const scoreStart = 5000 + 1000;
        timers.runAll();

        const getTimes = (status, key) => sent
            .filter(message => message.data[0] === status && message.data[1] === key)
            .map(message => Math.round(message.timestamp - scoreStart))
            .sort((left, right) => left - right);
        assert.deepEqual(getTimes(0x93, 60), [0, 500, 1000, 1018]);
        // 20 ms, but never more than half of the note, so a short one still sounds.
        assert.deepEqual(getTimes(0x83, 60), [480, 980, 1009, 1518]);
        assert.deepEqual(getTimes(0x83, 62), [500]);
        stopScore();
    });
});

test("two notes on one key are one strike on the MIDI piano, or two if they start apart, and it sounds until the longer one ends", async () => {
    for (const [name, notes, strikes, releases] of [
        ["struck together", [[0, 0.5], [0, 2]], [0], [2000]],
        ["struck together, a rounding apart", [[0, 2], [0.0000001, 0.5]], [0], [2000]],
        ["struck again while it is held, for less than that", [[0, 2], [0.5, 0.5]], [0, 500], [480, 2000]],
        ["struck again while it is held, for longer", [[0, 1], [0.5, 1]], [0, 500], [480, 1500]],
        ["struck again twice while it is held", [[0, 2], [0.5, 0.25], [1, 0.25]], [0, 500, 1000], [480, 980, 2000]],
        ["struck again after both ended", [[0, 0.5], [0, 1], [1.5, 0.5]], [0, 1500], [1000, 2000]],
    ]) {
        await withExternalMidiMetronome(async ({ sent, timers }) => {
            await scheduleScore(notes.map(([start, durationSeconds], index) => (
                { noteId: `score-${index}`, frequency: middleC, startTimeSeconds: 3 + start, durationSeconds })));
            timers.runAll();

            const scoreStart = 5000 + 1000;
            const getTimes = status => sent.filter(message => message.data[0] === status)
                .map(message => Math.round(message.timestamp - scoreStart)).sort((left, right) => left - right);
            assert.deepEqual({ strikes: getTimes(0x93), releases: getTimes(0x83) }, { strikes, releases }, name);
            stopScore();
        });
    }
});

test("stopping a score cancels FP-10 notes not handed over yet and ends a handed-over one right after it starts", async () => {
    // The C4 is due at 5050. It is stopped before that, and just after, when a busy browser may not have sent it yet.
    for (const [stopTime, releaseTime] of [[5000, 5070], [5050.5, 5070.5]]) {
        await withExternalMidiMetronome(async ({ sent, timers, elapse }) => {
            await scheduleScore([
                { noteId: "score-0", frequency: 261.625565, velocity: 84, startTimeSeconds: 2.05, durationSeconds: 0.5 },
                { noteId: "score-1", frequency: 293.664768, velocity: 84, startTimeSeconds: 3, durationSeconds: 0.5 },
            ]);

            elapse(stopTime - 5000);
            stopScore();
            timers.runAll();

            // No browser can take back a message once it is on the port (Chromium has no MIDIOutput.clear(), and Firefox's drops
            // nothing), so the C4 already handed over is ended after it starts, and D4 is never sent. A release for a time
            // that is past goes out at once, and could overtake a strike that is late.
            assert.deepEqual(sent.map(message => message.data), [
                [0x93, 60, 84],
                [0x83, 60, 0],
                [0xb3, 123, 0],
            ]);
            assert.equal(Math.round(sent[1].timestamp * 10) / 10, releaseTime);
        });
    }
});

test("the metronome on the page lights up with the clicks that are handed over, until it is stopped", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        const metronome = showMetronome();
        startMetronome(2.05, 0.5, 4);
        timers.runAll();
        const firstClick = sent[0].timestamp;

        drawFrame(firstClick);
        assert.equal(metronome.dataset.beat, "downbeat");
        assert.equal(metronome.styles.get("--metronome-flash"), 1);
        drawFrame(firstClick + 500);
        assert.equal(metronome.dataset.beat, "beat");
        assert.equal(metronome.styles.get("--metronome-angle"), "-26deg");

        stopMetronome();
        drawFrame(firstClick + 510);
        assert.equal(metronome.dataset.beat, undefined);
    });
});

test("the metronome on the page does not light up for a beat that a resumed score leaves out", async () => {
    await withExternalMidiMetronome(async () => {
        const metronome = showMetronome();
        // Paused 20 ms after the second beat, the score plays on in 50 ms: that beat would be 30 ms from now.
        await scheduleScoreAhead(packScoreEvents([[middleC, 0, 0.5]]), 0.05, 80, { ...scoreClick, scorePositionSeconds: 0.52 });

        const flashes = [5000, 5040, 5531].map(time => {
            drawFrame(time);
            return Math.round(metronome.styles.get("--metronome-flash"));
        });
        assert.deepEqual(flashes, [0, 0, 1]);
        stopScore();
    });
});

test("metronome accents the downbeat strongest and each beat group start in 6/8 only", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: { addEventListener() { }, cookie: "", querySelector: () => null, querySelectorAll: () => [] },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: () => Promise.resolve({
            ok: true,
            arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)),
        }),
    });
    const intervalCallbacks = [];
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            clearTimeout() {},
            setInterval(callback) {
                intervalCallbacks.push(callback);
                return intervalCallbacks.length;
            },
            setTimeout() {
                return 1;
            },
        },
    });

    try {
        await initialize();

        createdClicks.length = 0;
        startMetronome(2, 0.01, 6, [0, 3]);
        const compound = createdClicks.slice(0, 12).map(click => click.frequency);
        stopMetronome();

        createdClicks.length = 0;
        startMetronome(2, 0.01, 4, [0]);
        const simple = createdClicks.slice(0, 8).map(click => click.frequency);
        stopMetronome();

        const [downbeat, groupStart, ordinary] = [1760, 1540, 1320];
        assert.deepEqual(compound, [
            downbeat, ordinary, ordinary, groupStart, ordinary, ordinary,
            downbeat, ordinary, ordinary, groupStart, ordinary, ordinary,
        ]);
        assert.deepEqual(simple, [
            downbeat, ordinary, ordinary, ordinary,
            downbeat, ordinary, ordinary, ordinary,
        ]);

        createdClicks.length = 0;
        startMetronome(2, 0.01, 5, [0, 2], 0.6, "triangle");
        const irregular = createdClicks.slice(0, 10);
        stopMetronome();

        assert.deepEqual(irregular.map(click => click.frequency), [
            downbeat, ordinary, groupStart, ordinary, ordinary,
            downbeat, ordinary, groupStart, ordinary, ordinary,
        ]);
        assert.ok(irregular.every(click => click.type === "triangle"));
        assert.equal(irregular[0].peakGain, 0.33);

        createdClicks.length = 0;
        startMetronome(2.5, 0.5, 4);
        setMetronomeSound(0.3, "triangle");
        lastCreatedAudioContext.currentTime = 2.31;
        intervalCallbacks.at(-1)();
        assert.equal(createdClicks.length, 1);
        const [liveSoundClick] = createdClicks;
        stopMetronome();

        assert.equal(liveSoundClick.type, "triangle");
        assert.equal(liveSoundClick.peakGain, 0.165);
    } finally {
        stopMetronome();
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("metronome started a few milliseconds after its anchor still sounds the anchor beat, but skips one long past", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: { addEventListener() { }, cookie: "", querySelector: () => null, querySelectorAll: () => [] },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: () => Promise.resolve({
            ok: true,
            arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)),
        }),
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            clearTimeout() {},
            setInterval: () => 1,
            setTimeout: () => 1,
        },
    });

    try {
        await initialize();

        // The exercise click starts on the learner's first key, which is already a few milliseconds in the past
        // by the time the click is requested: the downbeat still has to sound with that key.
        createdClicks.length = 0;
        startMetronome(1.99, 0.5, 4);
        const justMissedDownbeat = createdClicks.map(click => click.frequency);
        stopMetronome();

        createdClicks.length = 0;
        startMetronome(1.9, 0.5, 4);
        const longMissedDownbeat = createdClicks.map(click => click.frequency);
        stopMetronome();

        assert.deepEqual(justMissedDownbeat, [1760]);
        assert.deepEqual(longMissedDownbeat, []);
    } finally {
        stopMetronome();
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("a metronome started ahead is anchored once the audio clock is fresh and its first click handed over in a task of its own", async () => {
    await withExternalMidiMetronome(async ({ output, holdTasks, elapse }) => {
        output.state = "disconnected";
        const tasks = holdTasks();
        createdClicks.length = 0;
        let anchor;
        const starting = startMetronomeAhead(0.05, 0.5, 4, [0], 1, "sine", 4).then(value => {
            anchor = value;
        });

        // The work before the start took 120 ms. In the first task after it Firefox still reads the audio clock a block on
        // from where it stood (measured), and only in the second where it really is, up to a block behind: a click anchored
        // on the old clock was over before the audio thread got it.
        elapse(120);
        await settleMicrotasks();
        assert.equal(createdClicks.length, 0);
        assert.equal(tasks.length, 1);
        lastCreatedAudioContext.currentTime = 2.01;
        tasks.shift()();
        await settleMicrotasks();
        assert.equal(createdClicks.length, 0);
        assert.equal(tasks.length, 1);
        lastCreatedAudioContext.currentTime = 2.11;
        tasks.shift()();
        await settleMicrotasks();

        // Firefox hands the audio thread the click only when the task that created it ends: the page's own work after the
        // start has to wait for a later one.
        assert.equal(createdClicks[0].frequency, 1760);
        assert.ok(Math.abs(createdClicks[0].startTime - 2.17) < 1e-9, `first click at ${createdClicks[0].startTime}`);
        assert.equal(anchor, undefined);
        assert.equal(tasks.length, 1);
        tasks.shift()();
        await starting;

        assert.equal(anchor, createdClicks[0].startTime);
    });
});

test("a metronome started along a run clicks the run's next beats, none of them late or too close to sound", async () => {
    await withExternalMidiMetronome(async ({ holdTasks }) => {
        await setSoundSource("synth");
        const metronome = showMetronome();
        const tasks = holdTasks();
        createdClicks.length = 0;
        // It is 2 s. The run is in 4/4, goes on in 3/4 with a pickup of one beat, and then in 6/8.
        const starting = startMetronomeAlong(0.05, [
            { startSeconds: 1, anchorSeconds: 1, secondsPerBeat: 0.02, beatsPerMeasure: 4, groupStartBeatIndices: [0] },
            { startSeconds: 2.1, anchorSeconds: 2.06, secondsPerBeat: 0.02, beatsPerMeasure: 3, groupStartBeatIndices: [0] },
            { startSeconds: 2.18, anchorSeconds: 2.18, secondsPerBeat: 0.012, beatsPerMeasure: 6, groupStartBeatIndices: [0, 3] },
        ], 0.6, "triangle");
        for (let task = 0; task < 3; task++) {
            await settleMicrotasks();
            tasks.shift()();
        }

        await starting;

        assert.deepEqual(createdClicks.map(click => [Number(click.startTime.toFixed(6)), click.frequency]), [
            [2.06, 1320], [2.08, 1320],
            [2.1, 1320], [2.12, 1760], [2.14, 1320], [2.16, 1320],
            [2.18, 1760], [2.192, 1320],
        ]);
        assert.ok(createdClicks.every(click => click.type === "triangle"));

        // The metronome on the page swings with the run at once, and lights up from the first click that sounds.
        const shown = [5040, 5060, 5120].map(time => {
            drawFrame(time);
            return [metronome.dataset.beat, Math.round(metronome.styles.get("--metronome-flash"))];
        });
        assert.deepEqual(shown, [["downbeat", 0], ["beat", 1], ["downbeat", 1]]);
    });
});

test("a repeated passage is counted in on the next pulse of the click that is still going", async () => {
    await withExternalMidiMetronome(async ({ holdTasks, elapse }) => {
        await setSoundSource("synth");
        const tasks = holdTasks();
        const start = async (beatsPerMeasure, groupStartBeatIndices) => {
            createdClicks.length = 0;
            const starting = startMetronomeRun(0.05, [
                { startSeconds: 0, anchorSeconds: 0, secondsPerBeat: 0.1, beatsPerMeasure, groupStartBeatIndices },
            ], 1, "sine");
            for (let task = 0; task < 3; task++) {
                await settleMicrotasks();
                tasks.shift()();
            }

            return Number((await starting).toFixed(6));
        };
        const clicks = () => createdClicks.map(click => [Number(click.startTime.toFixed(6)), click.frequency]);

        // It is 2 s, and nothing clicks yet.
        assert.equal(await start(4, [0]), 2.05);
        assert.deepEqual(clicks(), [[2.05, 1760], [2.15, 1320]]);

        // A click as close as the FP-10's lead may be on the port already, so the next pass starts one later.
        assert.equal(await start(6, [0, 3]), 2.15);
        assert.deepEqual(clicks(), [[2.15, 1760]]);

        // In 6/8 it starts on a dotted quarter.
        elapse(20);
        lastCreatedAudioContext.currentTime = 2.02;
        assert.equal(await start(6, [0, 3]), 2.45);
        stopMetronome();
        assert.equal(await start(4, [0]), 2.07);
        stopMetronome();
    });
});

test("a score's click starts with its first notes, on their anchor, once the audio clock is fresh", async () => {
    await withExternalMidiMetronome(async ({ holdTasks, elapse }) => {
        await setSoundSource("synth");
        const tasks = holdTasks();
        createdClicks.length = 0;
        let anchor;
        const scheduling = scheduleScoreAhead(packScoreEvents([[middleC, 0, 0.5]]), 0.05, 80, scoreClick).then(value => {
            anchor = value;
        });

        // As for a metronome started ahead: in the first task after 120 ms of work Firefox still reads the old clock.
        elapse(120);
        await settleMicrotasks();
        lastCreatedAudioContext.currentTime = 2.01;
        tasks.shift()();
        await settleMicrotasks();
        assert.equal(createdClicks.length, 0);
        lastCreatedAudioContext.currentTime = 2.11;
        tasks.shift()();
        await settleMicrotasks();

        // Started by the page once it knew the notes' anchor, the click was over before the audio thread got it.
        const note = createdClicks.find(oscillator => oscillator.frequency === middleC);
        const click = createdClicks.find(oscillator => oscillator.frequency === 1760);
        assert.ok(Math.abs(note.startTime - 2.17) < 1e-9, `first note at ${note.startTime}`);
        assert.equal(click?.startTime, note.startTime);
        assert.equal(anchor, undefined);
        assert.equal(tasks.length, 1);
        tasks.shift()();
        await scheduling;

        assert.equal(anchor, note.startTime);
        stopScore();
    });
});

test("a grace note before the first beat sounds ahead of the anchor, and the click stays on it", async () => {
    await withExternalMidiMetronome(async () => {
        await setSoundSource("synth");
        createdClicks.length = 0;
        const anchor = await scheduleScoreAhead(
            packScoreEvents([[graceNoteD, -0.1, 0.1], [middleC, 0, 0.5]]), 0.15, 80, scoreClick);

        const startTimeOf = frequency => createdClicks.find(oscillator => oscillator.frequency === frequency)?.startTime;
        assert.ok(Math.abs(startTimeOf(graceNoteD) - (anchor - 0.1)) < 1e-9, `grace note at ${startTimeOf(graceNoteD)}`);
        assert.equal(startTimeOf(middleC), anchor);
        assert.equal(startTimeOf(1760), anchor);
        stopScore();
    });
});

test("a score's click goes to the FP-10 before its notes, which take longer than the lead to hand over, for the same moment", async () => {
    await withExternalMidiMetronome(async ({ sent }) => {
        const events = packScoreEvents([[middleC, 0, 0.5], [middleC, 1, 0.5]]);
        await scheduleScoreAhead(events, 0.05, 80, scoreClick);
        sent.length = 0;

        // Played again: ending the old notes sends "all notes off", which must not reach the new click.
        await scheduleScoreAhead(events, 0.05, 80, scoreClick);

        assert.deepEqual(sent.map(message => message.data), [
            [0x83, 60, 0],
            [0xb3, 123, 0],
            [0x93, 93, 100],
            [0x83, 93, 0],
            [0x93, 60, 80],
        ]);
        assert.deepEqual([sent[2].timestamp, sent[4].timestamp], [5050, 5050]);
        stopScore();
    });
});

test("a score resumed between two beats clicks from its next beat on, not the beat before the pause again", async () => {
    await withExternalMidiMetronome(async ({ holdTasks }) => {
        await setSoundSource("synth");
        createdClicks.length = 0;
        const tasks = holdTasks();
        // Beats of 0.1 s, paused 20 ms after the third.
        const scheduling = scheduleScoreAhead(
            packScoreEvents([[middleC, 0, 0.5]]), 0.05, 80, {
                ...scoreClick,
                sections: [{ ...scoreClick.sections[0], secondsPerBeat: 0.1 }],
                scorePositionSeconds: 0.22,
            });
        for (let task = 0; task < 3; task++) {
            await settleMicrotasks();
            tasks.shift()();
        }

        const anchor = await scheduling;

        // The fourth is due 80 ms after the score plays on.
        const clicks = createdClicks.filter(oscillator => [1760, 1320].includes(oscillator.frequency));
        assert.ok(Math.abs(clicks[0].startTime - anchor - 0.08) < 1e-9, `first click ${clicks[0].startTime - anchor} s after`);
        assert.equal(clicks[0].frequency, 1320);
        stopScore();
    });
});

test("a score's click accents its pickup and its meters as they are written, from the start and after a pause", async () => {
    await withExternalMidiMetronome(async () => {
        await setSoundSource("synth");
        // A pickup of one beat, a measure of 3/4 and then 6/8.
        const click = {
            ...scoreClick,
            sections: [
                { startSeconds: 0, anchorSeconds: -0.04, secondsPerBeat: 0.02, beatsPerMeasure: 3, groupStartBeatIndices: [0] },
                { startSeconds: 0.08, anchorSeconds: 0.08, secondsPerBeat: 0.01, beatsPerMeasure: 6, groupStartBeatIndices: [0, 3] },
            ],
        };
        const play = async scorePositionSeconds => {
            createdClicks.length = 0;
            const anchor = await scheduleScoreAhead(
                packScoreEvents([[middleC, 0, 0.5]]), 0.05, 80, { ...click, scorePositionSeconds });
            stopScore();
            return createdClicks.filter(({ frequency }) => frequency !== middleC)
                .map(({ startTime, frequency }) => [Number((startTime - anchor + scorePositionSeconds).toFixed(6)), frequency]);
        };

        assert.deepEqual((await play(0)).slice(0, 8), [
            [0, 1320],
            [0.02, 1760], [0.04, 1320], [0.06, 1320],
            [0.08, 1760], [0.09, 1320], [0.1, 1320], [0.11, 1540],
        ]);
        assert.deepEqual((await play(0.095)).slice(0, 5), [
            [0.1, 1320], [0.11, 1540], [0.12, 1320], [0.13, 1320], [0.14, 1760],
        ]);
    });
});

test("stopping a score on the FP-10 leaves none of its timers behind, which held up the first notes of the next start", async () => {
    await withExternalMidiMetronome(async ({ timers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: middleC, startTimeSeconds: 2.05, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: middleC, startTimeSeconds: 100, durationSeconds: 0.5 },
        ]);
        assert.notEqual(timers.getCount(), 0);

        stopScore();

        // With a long score's timers left behind by every pause, Firefox took longer each time to hand over the rest of it
        // (0.07 s at first, 0.37 s after twelve), and a note soon after the first was sent too late.
        assert.equal(timers.getCount(), 0);
    });
});

test("metronome clicks play on the FP-10 as short notes, not through the PC speakers, while FP-10 sound is selected", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        createdClicks.length = 0;
        startMetronome(2, 0.01, 6, [0, 3]);
        timers.runAll();

        // The same accents as the PC click (1760, 1320 and 1540 Hz are A6, E6 and G6), one short note per beat.
        const noteOns = sent.filter(message => message.data[0] === 0x93);
        assert.deepEqual(
            noteOns.slice(0, 6).map(message => message.data.slice(1)),
            [[93, 100], [88, 64], [88, 64], [91, 82], [88, 64], [88, 64]]);
        assert.equal(createdClicks.length, 0);
        assert.deepEqual(
            sent.slice(0, 2).map(message => message.data),
            [[0x93, 93, 100], [0x83, 93, 0]]);
        assert.ok(sent.every(message => Number.isFinite(message.timestamp)));
        assert.ok(sent[1].timestamp > sent[0].timestamp);

        stopMetronome();
    });
});

test("the pedal holds the page's keys on the FP-10, which sustains its own", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        const getSent = () => sent.map(message => message.data);
        await noteOn("midi:roland-input:0:60", 261.625565, 2, false, 80);
        noteOff("midi:roland-input:0:60", 2.1, true);
        await noteOn("pointer:1", 440, 2, false, 80);
        noteOff("pointer:1", 2.1, true);
        timers.runAll();
        assert.deepEqual(getSent(), [[0x93, 69, 80]]);

        // Struck again, the key comes up first.
        await noteOn("pointer:2", 440, 2.2, false, 90);
        noteOff("pointer:2", 2.3, true);
        timers.runAll();
        assert.deepEqual(getSent().slice(1), [[0x83, 69, 0], [0x93, 69, 90]]);

        liftPedal(3);
        timers.runAll();
        assert.deepEqual(getSent().slice(3), [[0x83, 69, 0]]);
    });
});

test("a quieter score plays on the FP-10 with its velocity scaled by its volume, never below 1", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 261.625565, velocity: 80, volume: 0.3, startTimeSeconds: 2.05, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: 293.664768, velocity: 2, volume: 0.1, startTimeSeconds: 2.06, durationSeconds: 0.5 },
        ]);
        timers.runAll();

        assert.deepEqual(sent.filter(message => message.data[0] === 0x93).map(message => message.data), [
            [0x93, 60, 24],
            [0x93, 62, 1],
        ]);
        stopScore();
    });
});

test("a metronome started ahead hands its first click to the FP-10 right away, before the page's work can hold a timer up", async () => {
    await withExternalMidiMetronome(async ({ sent, holdTasks }) => {
        const tasks = holdTasks();
        const starting = startMetronomeAhead(0.05, 0.5, 4, [0], 1, "sine", 4);
        for (let task = 0; task < 2; task++) {
            await settleMicrotasks();
            tasks.shift()();
        }

        await settleMicrotasks();

        // Sent late, its note-on and note-off were both past and reached the FP-10 together: a note of no length.
        assert.deepEqual(sent, [
            { data: [0x93, 93, 100], timestamp: 5050 },
            { data: [0x83, 93, 0], timestamp: 5090 },
        ]);
        tasks.shift()();
        await starting;
    });
});

test("FP-10 metronome click velocity follows the metronome volume and volume zero stays silent", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        startMetronome(2, 0.5, 4, [0], 0.5);
        timers.runAll();
        stopMetronome();

        assert.deepEqual(sent.map(message => message.data), [[0x93, 93, 50], [0x83, 93, 0]]);

        sent.length = 0;
        startMetronome(2, 0.5, 4, [0], 0);
        timers.runAll();
        stopMetronome();

        assert.deepEqual(sent, []);
    });
});

test("a silenced metronome drops the clicks it has scheduled, and sounds again on its next beat", async () => {
    await withExternalMidiMetronome(async ({ output, elapse }) => {
        output.state = "disconnected";
        const metronome = showMetronome();
        createdClicks.length = 0;
        startMetronome(2.1, 0.1, 4);
        assert.deepEqual(createdClicks.map(click => click.startTime.toFixed(2)), ["2.10", "2.20"]);

        setMetronomeSound(0, "sine");
        assert.ok(createdClicks.every(click => click.stopTime === 2));
        createdClicks.length = 0;
        elapse(350);
        lastCreatedAudioContext.currentTime = 2.35;
        drawFrame(5350);
        assert.equal(metronome.dataset.beat, undefined);

        // Beat 1 of the second measure: the beats went on.
        setMetronomeSound(0.6, "triangle");
        assert.deepEqual(
            createdClicks.map(click => [click.startTime.toFixed(2), click.frequency, click.type]),
            [["2.50", 1760, "triangle"]]);
        drawFrame(5510);
        assert.equal(metronome.dataset.beat, "downbeat");
    });
});

test("a practice run counts the running metronome from another beat without moving, repeating or dropping a click", async () => {
    await withExternalMidiMetronome(async ({ output, elapse, runIntervals }) => {
        output.state = "disconnected";
        const metronome = showMetronome();
        const goTo = seconds => {
            elapse((seconds - lastCreatedAudioContext.currentTime) * 1000);
            lastCreatedAudioContext.currentTime = seconds;
            runIntervals();
        };
        createdClicks.length = 0;
        startMetronome(2.05, 0.5, 4);
        goTo(2.4);
        goTo(2.9);

        // The third click, at 3.05 s, is on its way as the learner plays the first note.
        moveMetronomeDownbeat(-2);
        [3.4, 3.9, 4.4, 4.9].forEach(goTo);

        assert.deepEqual(
            createdClicks.map(click => [click.startTime.toFixed(2), click.frequency]),
            [["2.05", 1760], ["2.55", 1320], ["3.05", 1320], ["3.55", 1320], ["4.05", 1320], ["4.55", 1320], ["5.05", 1760]]);
        drawFrame(8051);
        assert.equal(metronome.dataset.beat, "downbeat");
    });
});

test("a metronome started silent makes no sound until it is given a volume, and only for the beats it has left", async () => {
    await withExternalMidiMetronome(async ({ output }) => {
        output.state = "disconnected";
        createdClicks.length = 0;
        startMetronome(2.05, 0.5, 4, [0], 0, "sine", 4);
        assert.equal(createdClicks.length, 0);

        lastCreatedAudioContext.currentTime = 2.7;
        setMetronomeSound(1, "sine");

        assert.deepEqual(createdClicks.map(click => click.startTime.toFixed(2)), ["3.05", "3.55"]);
    });
});

test("a silenced metronome sends the FP-10 none of the clicks it has not handed over yet", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        startMetronome(2.15, 0.5, 4);
        setMetronomeSound(0, "sine");
        timers.runAll();

        assert.deepEqual(sent, []);
    });
});

test("a stopped metronome stays stopped when its sound changes", async () => {
    await withExternalMidiMetronome(async ({ output }) => {
        output.state = "disconnected";
        startMetronome(2.1, 0.1, 4);
        setMetronomeSound(0, "sine");
        stopMetronome();
        createdClicks.length = 0;

        setMetronomeSound(1, "sine");

        assert.equal(createdClicks.length, 0);
    });
});

test("FP-10 clicks keep their beat when the audio clock reads behind by the time they are handed over", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        const scheduledAt = performance.now();
        startMetronome(2.05, 0.05, 4, [0], 1, "sine", 4);

        // Firefox refreshes currentTime only between tasks and in 10-21 ms steps: right after a busy restart the first
        // click's timer saw it 30-40 ms behind, which put that click as far behind the rest of the count-in.
        lastCreatedAudioContext.currentTime = 1.97;
        timers.runAll();

        const noteOns = sent.filter(message => message.data[0] === 0x93);
        assert.equal(noteOns.length, 4);
        noteOns.forEach((message, beat) => {
            const expected = scheduledAt + 50 + (beat * 50);
            assert.ok(
                Math.abs(message.timestamp - expected) < 10,
                `click ${beat + 1} at ${message.timestamp - scheduledAt} ms, expected ${expected - scheduledAt} ms`);
        });
    });
});

test("a metronome given a beat count clicks only those beats, so a count-in sends nothing on beat 1 of the run", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        startMetronome(2, 0.01, 4, [0], 1, "sine", 4);
        timers.runAll();

        assert.deepEqual(
            sent.filter(message => message.data[0] === 0x93).map(message => message.data[1]),
            [93, 88, 88, 88]);
        stopMetronome();
    });
});

test("a metronome given a beat count has all its clicks from the start, so a busy page cannot drop one of a count-in", async () => {
    await withExternalMidiMetronome(async ({ output }) => {
        output.state = "disconnected";
        createdClicks.length = 0;

        startMetronome(2.05, 0.75, 4, [0], 1, "sine", 4);

        assert.deepEqual(createdClicks.map(click => [click.frequency, click.startTime]), [
            [1760, 2.05],
            [1320, 2.8],
            [1320, 3.55],
            [1320, 4.3],
        ]);
    });
});

test("stopping the metronome cancels FP-10 clicks that have not been sent yet", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        startMetronome(2.15, 0.5, 4);
        stopMetronome();
        timers.runAll();

        assert.deepEqual(sent, []);
    });
});

test("metronome falls back to the PC click when the FP-10 output goes away", async () => {
    await withExternalMidiMetronome(async ({ sent, output, timers }) => {
        output.state = "disconnected";
        createdClicks.length = 0;
        startMetronome(2, 0.5, 4);
        timers.runAll();
        stopMetronome();

        assert.deepEqual(sent, []);
        assert.equal(createdClicks.length, 1);
    });
});

async function withExternalMidiMetronome(run) {
    const sent = [];
    const output = {
        id: "roland-output",
        manufacturer: "Roland",
        name: "Roland Digital Piano MIDI 1",
        state: "connected",
        open: () => Promise.resolve(),
        close: () => Promise.resolve(),
        send(data, timestamp) {
            sent.push({ data: [...data], timestamp });
        },
    };
    const access = {
        inputs: new Map(),
        outputs: new Map([[output.id, output]]),
        onstatechange: null,
    };
    const timers = createFakeTimers();
    let interval;
    let pageTime = 5000;
    const originalSetTimeout = globalThis.setTimeout;
    const originalPerformance = Object.getOwnPropertyDescriptor(globalThis, "performance");
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            addEventListener() { },
            cookie: "pianomapper-sound-source=external-midi",
            querySelector: () => null,
            querySelectorAll: () => [],
        },
    });
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(access) },
    });
    Object.defineProperty(globalThis, "performance", {
        configurable: true,
        value: { now: () => pageTime },
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            clearTimeout: timers.clear,
            setInterval(callback) {
                interval = callback;
                return 1;
            },
            setTimeout: timers.set,
        },
    });

    try {
        await connect({ invokeMethodAsync: () => Promise.resolve() });
        await initialize();
        await run({
            sent,
            output,
            timers,
            elapse(milliseconds) {
                pageTime += milliseconds;
            },
            runIntervals: () => interval(),
            // Holds back the page's next tasks, for the test to run one at a time.
            holdTasks() {
                const tasks = [];
                globalThis.setTimeout = callback => tasks.push(callback);
                return tasks;
            },
        });
    } finally {
        globalThis.setTimeout = originalSetTimeout;
        stopMetronome();
        await disposeAudio();
        disposeMidi();
        restoreProperty("document", originalDocument);
        restoreProperty("navigator", originalNavigator);
        restoreProperty("performance", originalPerformance);
        restoreProperty("window", originalWindow);
    }
}

function settleMicrotasks() {
    return new Promise(resolve => setImmediate(resolve));
}

function createFakeTimers() {
    const pending = new Map();
    let nextId = 1;
    return {
        set(callback) {
            pending.set(nextId, callback);
            return nextId++;
        },
        clear(id) {
            pending.delete(id);
        },
        getCount: () => pending.size,
        runAll() {
            for (const [id, callback] of [...pending]) {
                pending.delete(id);
                callback();
            }
        },
    };
}

// Puts the metronome's button on the page, for the frames that drawFrame draws.
function showMetronome() {
    const styles = new Map();
    const style = { setProperty: (name, value) => styles.set(name, value), removeProperty: name => styles.delete(name) };
    const metronome = { dataset: {}, style, styles };
    document.getElementById = id => id === "staff-metronome" ? metronome : null;
    return metronome;
}

// Four quarter notes a measure at 120 beats per minute.
const scoreClick = {
    scorePositionSeconds: 0,
    sections: [{ startSeconds: 0, anchorSeconds: 0, secondsPerBeat: 0.5, beatsPerMeasure: 4, groupStartBeatIndices: [0] }],
    volume: 1,
    timbre: "sine",
};
const middleC = 261.625565;
const graceNoteD = 293.664768;

function packScoreEvents(events) {
    return new Uint8Array(new Float64Array(events.flat()).buffer);
}

const createdClicks = [];
let lastCreatedAudioContext;

class FakeAudioContext {
    constructor() {
        this.currentTime = 2;
        this.destination = {};
        this.state = "running";
        lastCreatedAudioContext = this;
    }

    createAnalyser() {
        return {
            connect() {},
        };
    }

    createGain() {
        const click = createdClicks.at(-1);
        return {
            connect() {},
            disconnect() {},
            gain: {
                value: 0,
                cancelScheduledValues() {},
                exponentialRampToValueAtTime(value) {
                    if (click && value > 0.001) {
                        click.peakGain = value;
                    }
                },
                setValueAtTime() {},
            },
        };
    }

    createOscillator() {
        const click = { frequency: undefined, type: undefined, peakGain: undefined, startTime: undefined, stopTime: undefined };
        createdClicks.push(click);
        return {
            connect() {},
            disconnect() {},
            frequency: {
                setValueAtTime(value) {
                    click.frequency = value;
                },
            },
            set type(value) {
                click.type = value;
            },
            start(when) {
                click.startTime = when;
            },
            stop(when) {
                click.stopTime = when;
            },
        };
    }

    close() {
        this.state = "closed";
        return Promise.resolve();
    }

    decodeAudioData() {
        return Promise.resolve(createFakeAudioBuffer());
    }
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
