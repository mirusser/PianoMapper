import assert from "node:assert/strict";
import test from "node:test";

import {
    dispose as disposeMidi,
    connect,
} from "../../PianoMapper.Web/wwwroot/js/midi.js";
import {
    clear,
    dispose as disposeAudio,
    getSoundSource,
    initialize,
    noteOff,
    noteOn,
    scheduleScore,
    setMetronomeSound,
    setSoundSource,
    startMetronome,
    stopMetronome,
    stopScore,
} from "../../PianoMapper.Web/wwwroot/js/audio.js";

test("audio initialization falls back to PC piano when the saved FP-10 output is unavailable", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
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
        assert.match(document.cookie, /^pianomapper-sound-source=piano;/);
        await assert.rejects(
            setSoundSource("external-midi"),
            /Connect the FP-10 MIDI output/);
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
        send(data, timestamp) {
            sent.push({ data: [...data], timestamp });
        },
        clear() {},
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

test("stopping a score cancels FP-10 notes not handed over yet and ends a handed-over one right after it starts", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        await scheduleScore([
            { noteId: "score-0", frequency: 261.625565, velocity: 84, startTimeSeconds: 2.05, durationSeconds: 0.5 },
            { noteId: "score-1", frequency: 293.664768, velocity: 84, startTimeSeconds: 3, durationSeconds: 0.5 },
        ]);
        const noteOnTimestamp = sent[0].timestamp;

        stopScore();
        timers.runAll();

        // Firefox cannot take back a message once it is on the port (MIDIOutput.clear() drops nothing), so the C4 already
        // handed over is ended 1 ms after it starts, and D4 is never sent.
        assert.deepEqual(sent.map(message => message.data), [
            [0x93, 60, 84],
            [0x83, 60, 0],
            [0xb3, 123, 0],
        ]);
        assert.equal(sent[1].timestamp, noteOnTimestamp + 1);
    });
});

test("metronome pulse marks every beat indicator on the page and clears them together", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    const indicators = [createFakeIndicator(), createFakeIndicator()];
    const beatLabels = [{ textContent: "Beat —" }, { textContent: "Beat —" }];
    const beatCurrent = [{ textContent: "—" }, { textContent: "—" }];
    const beatTotal = [{ textContent: "—" }, { textContent: "—" }];
    const timers = [];
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            cookie: "",
            querySelector: () => null,
            querySelectorAll: selector => selector === "[data-metronome-pulse]"
                ? indicators
                : selector === "[data-metronome-beat]"
                    ? beatLabels
                    : selector === "[data-metronome-beat-current]"
                        ? beatCurrent
                        : selector === "[data-metronome-beat-total]"
                            ? beatTotal
                            : [],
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
            clearTimeout() {},
            setInterval() {
                return 1;
            },
            setTimeout(callback) {
                timers.push(callback);
                return timers.length;
            },
        },
    });

    try {
        await initialize();
        startMetronome(2, 0.5, 4);

        assert.ok(timers.length > 0);
        timers[0]();

        for (const indicator of indicators) {
            assert.ok(indicator.classes.has("metronome-pulse-active"));
            assert.ok(indicator.classes.has("metronome-pulse-downbeat"));
        }
        assert.deepEqual(beatLabels.map(label => label.textContent), ["Beat 1 of 4", "Beat 1 of 4"]);
        assert.deepEqual(beatCurrent.map(label => label.textContent), [1, 1]);
        assert.deepEqual(beatTotal.map(label => label.textContent), [4, 4]);
        assert.ok(indicators.every(indicator => indicator.styles.get("--metronome-beat-progress") === "0.25"));

        stopMetronome();

        for (const indicator of indicators) {
            assert.equal(indicator.classes.size, 0);
        }
    } finally {
        stopMetronome();
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("compound metronome counts felt beats separately from subdivisions and emphasizes both pulses", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    const indicator = createFakeIndicator();
    const label = { textContent: "" };
    const current = { textContent: "" };
    const total = { textContent: "" };
    const timers = [];
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: {
            cookie: "",
            querySelectorAll: selector => ({
                "[data-metronome-pulse]": [indicator],
                "[data-metronome-beat]": [label],
                "[data-metronome-beat-current]": [current],
                "[data-metronome-beat-total]": [total],
            })[selector] ?? [],
        },
    });
    Object.defineProperty(globalThis, "fetch", {
        configurable: true,
        value: () => Promise.resolve({ ok: true, arrayBuffer: () => Promise.resolve(new ArrayBuffer(8)) }),
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: {
            AudioContext: FakeAudioContext,
            clearInterval() {},
            clearTimeout() {},
            setInterval: () => 1,
            setTimeout(callback) {
                timers.push(callback);
                return timers.length;
            },
        },
    });

    try {
        await initialize();
        for (const beatsPerMeasure of [6, 9, 12]) {
            timers.length = 0;
            const groupStarts = Array.from({ length: beatsPerMeasure / 3 }, (_, index) => index * 3);
            startMetronome(2, 0.005, beatsPerMeasure, groupStarts);
            const pulseTimers = timers.slice(0, beatsPerMeasure * 2);
            assert.equal(pulseTimers.length, beatsPerMeasure * 2);
            for (const [index, pulse] of pulseTimers.entries()) {
                pulse();
                const eighth = index % beatsPerMeasure;
                const beat = Math.floor(eighth / 3) + 1;
                assert.equal(label.textContent,
                    `Beat ${beat} of ${beatsPerMeasure / 3} · subdivision ${eighth % 3 + 1} of 3`);
                assert.equal(current.textContent, beat);
                assert.equal(total.textContent, beatsPerMeasure / 3);
                assert.equal(indicator.classes.has("metronome-pulse-downbeat"), eighth === 0);
                assert.equal(indicator.classes.has("metronome-pulse-group"), eighth > 0 && eighth % 3 === 0);
                assert.equal(indicator.styles.get("--metronome-beat-progress"), `${beat / (beatsPerMeasure / 3)}`);
            }
            stopMetronome();
            assert.equal(indicator.classes.size, 0);
        }

        timers.length = 0;
        startMetronome(2, 0.01, 5, [0, 2]);
        const irregularLabels = timers.slice(0, 5).map(pulse => {
            pulse();
            return label.textContent;
        });
        assert.deepEqual(irregularLabels, ["Beat 1 of 2", "Beat 2 of 2", "Beat 1 of 3", "Beat 2 of 3", "Beat 3 of 3"]);
    } finally {
        stopMetronome();
        await disposeAudio();
        restoreProperty("document", originalDocument);
        restoreProperty("fetch", originalFetch);
        restoreProperty("window", originalWindow);
    }
});

test("metronome accents the downbeat strongest and each beat group start in 6/8 only", async () => {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, "document");
    const originalFetch = Object.getOwnPropertyDescriptor(globalThis, "fetch");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "document", {
        configurable: true,
        value: { cookie: "", querySelector: () => null, querySelectorAll: () => [] },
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
        value: { cookie: "", querySelector: () => null, querySelectorAll: () => [] },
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

test("stopping the metronome cancels FP-10 clicks that have not been sent yet", async () => {
    await withExternalMidiMetronome(async ({ sent, timers }) => {
        startMetronome(2, 0.5, 4);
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
        send(data, timestamp) {
            sent.push({ data: [...data], timestamp });
        },
        clear() {},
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
            setInterval() {
                return 1;
            },
            setTimeout: timers.set,
        },
    });

    try {
        await connect({ invokeMethodAsync: () => Promise.resolve() });
        await initialize();
        await run({ sent, output, timers });
    } finally {
        stopMetronome();
        await disposeAudio();
        disposeMidi();
        restoreProperty("document", originalDocument);
        restoreProperty("navigator", originalNavigator);
        restoreProperty("window", originalWindow);
    }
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
        runAll() {
            for (const [id, callback] of [...pending]) {
                pending.delete(id);
                callback();
            }
        },
    };
}

function createFakeIndicator() {
    const classes = new Set();
    const styles = new Map();
    return {
        classes,
        styles,
        classList: {
            add: (...names) => names.forEach(name => classes.add(name)),
            remove: (...names) => names.forEach(name => classes.delete(name)),
            toggle: (name, force) => (force ? classes.add(name) : classes.delete(name)),
        },
        style: {
            setProperty: (name, value) => styles.set(name, value),
        },
    };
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
        const click = { frequency: undefined, type: undefined, peakGain: undefined };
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
            start() {},
            stop() {},
        };
    }

    close() {
        this.state = "closed";
        return Promise.resolve();
    }

    decodeAudioData() {
        return Promise.resolve({});
    }
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
