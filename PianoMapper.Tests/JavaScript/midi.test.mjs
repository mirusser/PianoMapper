import assert from "node:assert/strict";
import test from "node:test";

import {
    clearMidiOutput,
    connect,
    connectIfPermitted,
    dispose,
    parseNoteMessage,
    sendMidiNoteOff,
    sendMidiNoteOn,
} from "../../PianoMapper.Web/wwwroot/js/midi.js";
import { withAudioClock } from "./fake-audio-clock.mjs";

test("parseNoteMessage note on preserves piano pitch velocity channel and timestamp", () => {
    const message = parseNoteMessage("roland", new Uint8Array([0x92, 60, 103]), 4.125);

    assert.deepEqual(message, {
        noteId: "midi:roland:2:60",
        midiNumber: 60,
        velocity: 103,
        isNoteOn: true,
        eventAudioTimeSeconds: 4.125,
    });
});

test("parseNoteMessage note off and zero-velocity note on both release notes", () => {
    const explicitNoteOff = parseNoteMessage("roland", new Uint8Array([0x80, 21, 64]), 10);
    const zeroVelocityNoteOn = parseNoteMessage("roland", new Uint8Array([0x90, 108, 0]), 20);

    assert.equal(explicitNoteOff.isNoteOn, false);
    assert.equal(zeroVelocityNoteOn.isNoteOn, false);
});

test("parseNoteMessage ignores non-note MIDI messages", () => {
    assert.equal(parseNoteMessage("roland", new Uint8Array([0xb0, 64, 127]), 10), null);
    assert.equal(parseNoteMessage("roland", new Uint8Array([0xf8]), 10), null);
});

test("connect attaches the Roland input and reports later disconnection", async () => {
    const input = {
        id: "roland",
        manufacturer: "Roland",
        name: "Roland Digital Piano",
        state: "connected",
        onmidimessage: null,
        close: () => Promise.resolve(),
    };
    const access = {
        inputs: new Map([[input.id, input]]),
        outputs: new Map(),
        onstatechange: null,
    };
    const calls = [];
    const reference = {
        invokeMethodAsync(methodName, argument) {
            calls.push({ methodName, argument });
            return Promise.resolve();
        },
    };
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(access) },
    });

    try {
        const status = await connect(reference);

        assert.deepEqual(status, {
            isSupported: true,
            isPermissionRequired: false,
            inputNames: ["Roland Digital Piano"],
            outputName: null,
        });
        // The audio clock reads 5 s at page time 1000 ms, so page time 250 ms is 4.25 s on it.
        await withAudioClock(
            1000,
            5,
            () => input.onmidimessage({ data: new Uint8Array([0x90, 69, 88]), timeStamp: 250 }));
        assert.equal(calls[0].methodName, "HandleMidiMessageAsync");
        assert.equal(calls[0].argument.midiNumber, 69);
        assert.equal(calls[0].argument.eventAudioTimeSeconds, 4.25);

        input.state = "disconnected";
        access.onstatechange();
        assert.deepEqual(calls[1], {
            methodName: "HandleMidiConnectionChangedAsync",
            argument: {
                isSupported: true,
                isPermissionRequired: false,
                inputNames: [],
                outputName: null,
            },
        });
        assert.equal(input.onmidimessage, null);
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connect reports browsers without Web MIDI support", async () => {
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: {},
    });

    try {
        const status = await connect({ invokeMethodAsync: () => Promise.resolve() });

        assert.deepEqual(status, {
            isSupported: false,
            isPermissionRequired: false,
            inputNames: [],
            outputName: null,
        });
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connectIfPermitted does not trigger the browser prompt before permission is granted", async () => {
    let requestCount = 0;
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: {
            requestMIDIAccess() {
                requestCount += 1;
                return Promise.reject(new Error("must not be called"));
            },
            permissions: {
                query: () => Promise.resolve({ state: "prompt" }),
            },
        },
    });

    try {
        const status = await connectIfPermitted({ invokeMethodAsync: () => Promise.resolve() });

        assert.equal(requestCount, 0);
        assert.deepEqual(status, {
            isSupported: true,
            isPermissionRequired: true,
            inputNames: [],
            outputName: null,
        });
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connectIfPermitted reconnects an already-authorized Roland input", async () => {
    const input = {
        id: "roland",
        name: "Roland Digital Piano",
        state: "connected",
        onmidimessage: null,
        close: () => Promise.resolve(),
    };
    const access = {
        inputs: new Map([[input.id, input]]),
        outputs: new Map(),
        onstatechange: null,
    };
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: {
            requestMIDIAccess: () => Promise.resolve(access),
            permissions: {
                query: () => Promise.resolve({ state: "granted" }),
            },
        },
    });

    try {
        const status = await connectIfPermitted({ invokeMethodAsync: () => Promise.resolve() });

        assert.deepEqual(status, {
            isSupported: true,
            isPermissionRequired: false,
            inputNames: ["Roland Digital Piano"],
            outputName: null,
        });
        assert.equal(typeof input.onmidimessage, "function");
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connected Roland output receives notes on the selected-tone MIDI channel", async () => {
    const sent = [];
    const connectionChanges = [];
    let clearCount = 0;
    const throughOutput = createOutput("through", "Midi Through Port-0", "", sent);
    const rolandOutput = createOutput("roland", "Roland Digital Piano MIDI 1", "Roland", sent);
    rolandOutput.clear = () => {
        clearCount += 1;
    };
    const access = {
        inputs: new Map(),
        outputs: new Map([
            [throughOutput.id, throughOutput],
            [rolandOutput.id, rolandOutput],
        ]),
        onstatechange: null,
    };
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(access) },
    });

    try {
        const status = await connect({
            invokeMethodAsync(methodName, argument) {
                connectionChanges.push({ methodName, argument });
                return Promise.resolve();
            },
        });

        assert.equal(status.outputName, "Roland Digital Piano MIDI 1");
        sendMidiNoteOn(60, 103, 250.5);
        sendMidiNoteOff(60, 275.5);
        clearMidiOutput();

        assert.deepEqual(sent, [
            { outputId: "roland", data: [0x93, 60, 103], timestamp: 250.5 },
            { outputId: "roland", data: [0x83, 60, 0], timestamp: 275.5 },
            { outputId: "roland", data: [0xb3, 123, 0], timestamp: undefined },
        ]);
        assert.equal(clearCount, 1);

        rolandOutput.state = "disconnected";
        access.onstatechange();
        assert.deepEqual(connectionChanges, [{
            methodName: "HandleMidiConnectionChangedAsync",
            argument: {
                isSupported: true,
                isPermissionRequired: false,
                inputNames: [],
                outputName: null,
            },
        }]);
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connect ignores the virtual MIDI Through ports when the FP-10 is absent", async () => {
    const throughInput = {
        id: "through-input",
        name: "Midi Through Port-0",
        state: "connected",
        onmidimessage: null,
        close: () => Promise.resolve(),
    };
    const throughOutput = createOutput("through-output", "Midi Through Port-0", "", []);
    const access = {
        inputs: new Map([[throughInput.id, throughInput]]),
        outputs: new Map([[throughOutput.id, throughOutput]]),
        onstatechange: null,
    };
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(access) },
    });

    try {
        const status = await connect({ invokeMethodAsync: () => Promise.resolve() });

        assert.deepEqual(status, {
            isSupported: true,
            isPermissionRequired: false,
            inputNames: [],
            outputName: null,
        });
        assert.equal(throughInput.onmidimessage, null);
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
});

test("connect leaves out Firefox's own output, which it lists as an input that returns every note sent", async () => {
    const calls = [];
    const piano = createInput("piano", "Roland Digital Piano:Roland Digital Piano MIDI 1 24:0");
    const ownOutput = createInput("own-output", "WebMIDI output:Output connection 130:0");
    await withMidiAccess([createAccess([piano, ownOutput], [])], async () => {
        const status = await connect({
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        });

        assert.deepEqual(status.inputNames, ["Roland Digital Piano:Roland Digital Piano MIDI 1 24:0"]);
        assert.equal(ownOutput.onmidimessage, null);
        // A key of the piano on the metronome's note is still played.
        piano.onmidimessage({ data: new Uint8Array([0x90, 88, 64]), timeStamp: 250 });
        assert.equal(calls.length, 1);
        assert.equal(calls[0].argument.midiNumber, 88);
    });
});

test("the piano's output is opened before the first note, and its ports are closed before it is connected again", async () => {
    const log = [];
    const createPorts = visit => [
        createAccess(
            [createInput("input", "Roland Digital Piano", log, `${visit} input`)],
            [createOutput("output", "Roland Digital Piano", "Roland", [], log, `${visit} output`)]),
    ];
    await withMidiAccess([...createPorts("first"), ...createPorts("second")], async () => {
        const reference = { invokeMethodAsync: () => Promise.resolve() };
        await connect(reference);
        assert.deepEqual(log, ["first output opened"]);
        sendMidiNoteOn(60, 103, 250);
        sendMidiNoteOff(60, 275);

        await connect(reference);

        assert.deepEqual(log, [
            "first output opened",
            "first input closed",
            "first output closed",
            "second output opened",
        ]);
    });
});

test("a sent note that the piano returns is no key, while the learner's own press of it still is", async () => {
    const calls = [];
    const piano = createInput("piano", "Roland Digital Piano");
    const output = createOutput("output", "Roland Digital Piano", "Roland", []);
    await withMidiAccess([createAccess([piano], [output])], async () => {
        await connect({
            invokeMethodAsync(methodName, argument) {
                calls.push(`${argument.isNoteOn ? "on" : "off"} ${argument.midiNumber}`);
                return Promise.resolve();
            },
        });
        const now = performance.now();
        const receive = (data, timeStamp) => piano.onmidimessage({ data: new Uint8Array(data), timeStamp });
        sendMidiNoteOn(88, 64, now + 100);
        sendMidiNoteOff(88, now + 140);

        // The key goes down on the click, on the piano's own channel and as loud as the click.
        receive([0x90, 88, 64], now + 100);
        receive([0x93, 88, 64], now + 103);
        receive([0x83, 88, 0], now + 143);
        receive([0x80, 88, 0], now + 300);
        assert.deepEqual(calls, ["on 88", "off 88"]);

        // Every sent note comes back once. A piano set to channel 4 is heard as well.
        receive([0x93, 88, 64], now + 160);
        assert.deepEqual(calls, ["on 88", "off 88", "on 88"]);
    });
});

test("on the channel of the sent notes, another key, touch or time is still the learner's", async () => {
    const velocities = [];
    const piano = createInput("piano", "Roland Digital Piano");
    const output = createOutput("output", "Roland Digital Piano", "Roland", []);
    await withMidiAccess([createAccess([piano], [output])], async () => {
        await connect({
            invokeMethodAsync(methodName, argument) {
                velocities.push([argument.midiNumber, argument.velocity]);
                return Promise.resolve();
            },
        });
        const now = performance.now();
        sendMidiNoteOn(93, 100, now + 100);

        piano.onmidimessage({ data: new Uint8Array([0x93, 88, 100]), timeStamp: now + 100 });
        piano.onmidimessage({ data: new Uint8Array([0x93, 93, 71]), timeStamp: now + 100 });
        piano.onmidimessage({ data: new Uint8Array([0x93, 93, 100]), timeStamp: now + 1100 });

        assert.deepEqual(velocities, [[88, 100], [93, 71], [93, 100]]);
    });
});

test("the sustain pedal reports going down and coming up once each, however many positions it sends between", async () => {
    await withConnectedPiano(async ({ calls, receive }) => {
        // The audio clock reads 5 s at page time 1000 ms.
        await withAudioClock(1000, 5, () => {
            for (const [value, timeStamp] of [[10, 100], [63, 110], [64, 120], [127, 130], [90, 140], [40, 1000], [0, 1010]]) {
                receive([0xb0, 64, value], timeStamp);
            }
        });

        // The first message always goes out: the page may think otherwise after a reconnect.
        assert.deepEqual(calls, [
            ["HandleSustainPedalAsync", { isDown: false, eventAudioTimeSeconds: 4.1 }],
            ["HandleSustainPedalAsync", { isDown: true, eventAudioTimeSeconds: 4.12 }],
            ["HandleSustainPedalAsync", { isDown: false, eventAudioTimeSeconds: 5 }],
        ]);
    });
});

test("a pedal on two channels is down until it is up on both", async () => {
    await withConnectedPiano(async ({ calls, receive }) => {
        receive([0xb0, 64, 127]);
        receive([0xb1, 64, 127]);
        receive([0xb0, 64, 0]);
        assert.deepEqual(calls.map(([, { isDown }]) => isDown), [true]);

        receive([0xb1, 64, 0]);

        assert.deepEqual(calls.map(([, { isDown }]) => isDown), [true, false]);
    });
});

test("after a change of the connection, the pedal is reported again whatever it was before", async () => {
    await withConnectedPiano(async ({ calls, receive, access }) => {
        receive([0xb0, 64, 127]);
        access.onstatechange();
        calls.length = 0;

        // The page has let go of the pedal, and the foot can be on it still.
        receive([0xb0, 64, 127]);
        receive([0xb0, 64, 0]);

        assert.deepEqual(calls.map(([method, { isDown }]) => [method, isDown]), [
            ["HandleSustainPedalAsync", true],
            ["HandleSustainPedalAsync", false],
        ]);
    });
});

for (const [name, controller] of [["all sound off", 120], ["reset all controllers", 121]]) {
    test(`${name} lets go of the pedal`, async () => {
        await withConnectedPiano(async ({ calls, receive }) => {
            receive([0xb0, 64, 127]);

            receive([0xb0, controller, 0]);

            assert.equal(calls.at(-1)[0], "HandleSustainPedalAsync");
            assert.equal(calls.at(-1)[1].isDown, false);
        });
    });
}

for (const [name, controller] of [["all sound off", 120], ["all notes off", 123], ["poly mode, which ends all notes too,", 127]]) {
    test(`${name} releases the keys held on its channel`, async () => {
        await withConnectedPiano(async ({ calls, receive }) => {
            receive([0x90, 60, 80]);
            receive([0x90, 64, 80]);
            receive([0x80, 64, 0]);
            receive([0x91, 67, 80]);
            calls.length = 0;

            receive([0xb0, controller, 0]);

            assert.deepEqual(
                calls.filter(([method]) => method === "HandleMidiMessageAsync").map(([, { noteId, isNoteOn }]) => [noteId, isNoteOn]),
                [["midi:piano:0:60", false]]);
        });
    });
}

test("all notes off leaves the pedal down, as it is only about the keys", async () => {
    await withConnectedPiano(async ({ calls, receive }) => {
        receive([0xb0, 64, 127]);

        receive([0xb0, 123, 0]);

        assert.deepEqual(calls.map(([method, { isDown }]) => [method, isDown]), [["HandleSustainPedalAsync", true]]);
    });
});

test("other controllers and messages of the piano do nothing", async () => {
    await withConnectedPiano(async ({ calls, receive }) => {
        // Volume, soft pedal, program change, a clock tick.
        for (const data of [[0xb0, 7, 100], [0xb0, 67, 127], [0xc0, 1], [0xf8]]) {
            receive(data);
        }

        assert.deepEqual(calls, []);
    });
});

test("the page's own all notes off, returned by the piano, releases no key", async () => {
    await withConnectedPiano(async ({ calls, receive }) => {
        receive([0x93, 60, 80]);
        calls.length = 0;

        clearMidiOutput();
        receive([0xb3, 123, 0]);

        assert.deepEqual(calls, []);
    });
});

// Hands out one access after the other, as the browser does each time the page asks for one.
async function withMidiAccess(accesses, run) {
    const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, "navigator");
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: { requestMIDIAccess: () => Promise.resolve(accesses.shift()) },
    });

    try {
        await run();
    } finally {
        dispose();
        restoreProperty("navigator", originalNavigator);
    }
}

// Connects a Roland piano and hands `run` the calls the page gets and a way to send as the piano.
async function withConnectedPiano(run) {
    const calls = [];
    const piano = createInput("piano", "Roland Digital Piano");
    const access = createAccess([piano], [createOutput("output", "Roland Digital Piano", "Roland", [])]);
    await withMidiAccess([access], async () => {
        await connect({
            invokeMethodAsync(methodName, argument) {
                calls.push([methodName, argument]);
                return Promise.resolve();
            },
        });
        const receive = (data, timeStamp = performance.now()) =>
            piano.onmidimessage({ data: new Uint8Array(data), timeStamp });
        await run({ calls, receive, access });
    });
}

function createAccess(inputs, outputs) {
    return {
        inputs: new Map(inputs.map(input => [input.id, input])),
        outputs: new Map(outputs.map(output => [output.id, output])),
        onstatechange: null,
    };
}

function createInput(id, name, log = [], label = id) {
    return { id, name, state: "connected", onmidimessage: null, ...createConnection(log, label) };
}

function createConnection(log, label) {
    return {
        open() {
            log.push(`${label} opened`);
            return Promise.resolve();
        },
        close() {
            log.push(`${label} closed`);
            return Promise.resolve();
        },
    };
}

function createOutput(id, name, manufacturer, sent, log = [], label = id) {
    return {
        id,
        manufacturer,
        name,
        state: "connected",
        ...createConnection(log, label),
        send(data, timestamp) {
            sent.push({ outputId: id, data: [...data], timestamp });
        },
        clear() {},
    };
}

function restoreProperty(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
