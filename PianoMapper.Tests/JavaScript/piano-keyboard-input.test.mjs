import assert from "node:assert/strict";
import test from "node:test";

import {
    attach,
    dispose,
    pulseNotes,
    updateNotes,
} from "../../PianoMapper.Web/wwwroot/js/piano-keyboard-input.js";
import { darkPitchClassColors, lightPitchClassColors } from "../../PianoMapper.Web/wwwroot/js/pitch-class-colors.js";
import { withAudioClock } from "./fake-audio-clock.mjs";

test("repeated note pulses restart on the same highlighted key without changing its state", () => {
    const animations = [];
    const classes = new Set(["piano-key-active"]);
    const key = {
        dataset: { midi: "60", pitch: "C4" },
        classList: { contains: name => classes.has(name), toggle() { throw Error("pulse must not change highlights"); } },
        animate(frames, options) {
            const animation = { frames, options, cancelled: false, cancel() { this.cancelled = true; } };
            animations.push(animation);
            return animation;
        },
    };
    const container = { querySelectorAll: () => [key] };

    pulseNotes(container, [60, 108]);
    pulseNotes(container, [60]);

    assert.equal(animations.length, 2);
    assert.equal(animations[0].cancelled, true);
    assert.equal(animations[1].options.duration, 180);
    assert.equal(classes.has("piano-key-active"), true);
});

test("keyboard highlights update only changed keys and keep accessible note names in pitch order", () => {
    function key(midi, pitch) {
        const classes = new Set();
        return {
            dataset: { midi: String(midi), pitch },
            changes: [],
            classList: {
                contains(name) { return classes.has(name); },
                toggle(name, enabled) { this.owner.changes.push([name, enabled]); enabled ? classes.add(name) : classes.delete(name); },
            },
            classes,
        };
    }
    const c = key(60, "C4");
    const e = key(64, "E4");
    c.classList.owner = c;
    e.classList.owner = e;
    const container = {
        querySelectorAll: () => [c, e],
        setAttribute(name, value) { this[name] = value; },
    };

    updateNotes(container, [64, 60], [64]);
    assert.equal(c.classes.has("piano-key-active"), true);
    assert.equal(e.classes.has("piano-key-next"), true);
    assert.match(container["aria-label"], /Sounding: C4, E4\. Next to play: E4\./);
    c.changes.length = 0;
    e.changes.length = 0;

    updateNotes(container, [60], []);
    assert.deepEqual(c.changes, []);
    assert.deepEqual(e.changes, [["piano-key-active", false], ["piano-key-next", false]]);
    assert.match(container["aria-label"], /Sounding: C4\./);
});

class FakeKeyElement {
    constructor(pitch) {
        this.dataset = { pitch };
    }

    closest(selector) {
        return selector === "[data-pitch]" ? this : null;
    }
}

class FakeNonKeyElement {
    closest() {
        return null;
    }
}

class FakeContainer {
    listeners = new Map();
    capturedPointerIds = [];

    constructor(keys = []) {
        this.keys = keys;
    }

    querySelectorAll() {
        return this.keys;
    }

    addEventListener(name, listener) {
        this.listeners.set(name, listener);
    }

    removeEventListener(name) {
        this.listeners.delete(name);
    }

    setPointerCapture(pointerId) {
        this.capturedPointerIds.push(pointerId);
    }

    dispatch(name, event) {
        this.listeners.get(name)?.(event);
    }
}

class FakeDotNetReference {
    calls = [];

    invokeMethodAsync(methodName, argument) {
        this.calls.push({ methodName, argument });
        return Promise.resolve();
    }
}

// The main button, a finger or a pen, held down.
function createEvent(overrides) {
    return { pointerId: 1, button: 0, buttons: 1, clientX: 0, clientY: 0, timeStamp: 0, preventDefault() { }, ...overrides };
}

const describeCalls = calls => calls.map(({ methodName, argument }) =>
    methodName === "HandlePointerNoteOnAsync" ? `${argument.pitch} on` : "off");

test("every key gets the color of its pitch's length bar on the staff: white keys the light one, black keys the dark one", () => {
    const createKey = (midi, isBlack) => {
        const properties = new Map();
        return {
            dataset: { midi: String(midi) },
            classList: { contains: name => isBlack && name === "piano-key-black" },
            style: { setProperty: (name, value) => properties.set(name, value) },
            properties,
        };
    };
    const [a0, c4, cSharp4, b4, c5] = [[21, false], [60, false], [61, true], [71, false], [72, false]].map(key => createKey(...key));

    attach(new FakeContainer([a0, c4, cSharp4, b4, c5]), new FakeDotNetReference());

    const colors = [a0, c4, cSharp4, b4, c5].map(key => key.properties.get("--key-color"));
    assert.deepEqual(colors, [
        lightPitchClassColors[9][0],
        lightPitchClassColors[0][0],
        darkPitchClassColors[1][0],
        lightPitchClassColors[11][0],
        lightPitchClassColors[0][0],
    ]);
    dispose();
});

test("pointerdown on a key starts a note at its audio-clock time and captures the pointer", async () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);
    const keyElement = new FakeKeyElement("C4");

    // The audio clock reads 5 s at page time 1000 ms, so page time 100 ms is 4.1 s on it.
    await withAudioClock(
        1000,
        5,
        () => container.dispatch("pointerdown", createEvent({ pointerId: 5, target: keyElement, timeStamp: 100 })));

    assert.deepEqual(container.capturedPointerIds, [5]);
    assert.equal(dotNetReference.calls.length, 1);
    assert.equal(dotNetReference.calls[0].methodName, "HandlePointerNoteOnAsync");
    assert.equal(dotNetReference.calls[0].argument.pointerId, "5");
    assert.equal(dotNetReference.calls[0].argument.pitch, "C4");
    assert.equal(dotNetReference.calls[0].argument.eventAudioTimeSeconds, 4.1);
    dispose();
});

test("pointerdown outside any key does nothing", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);

    container.dispatch("pointerdown", createEvent({ target: new FakeNonKeyElement() }));

    assert.equal(dotNetReference.calls.length, 0);
    assert.deepEqual(container.capturedPointerIds, []);
    dispose();
});

test("pointerup releases a started note exactly once, at its audio-clock time", async () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);
    container.dispatch("pointerdown", createEvent({ pointerId: 1, target: new FakeKeyElement("C4") }));

    await withAudioClock(
        1000,
        5,
        () => container.dispatch("pointerup", createEvent({ pointerId: 1, timeStamp: 200 })));

    assert.equal(dotNetReference.calls.length, 2);
    assert.equal(dotNetReference.calls[1].methodName, "HandlePointerNoteOffAsync");
    assert.equal(dotNetReference.calls[1].argument.pointerId, "1");
    assert.equal(dotNetReference.calls[1].argument.eventAudioTimeSeconds, 4.2);
    dispose();
});

test("pointercancel and lostpointercapture also release a started note", () => {
    for (const endEventName of ["pointercancel", "lostpointercapture"]) {
        const container = new FakeContainer();
        const dotNetReference = new FakeDotNetReference();
        attach(container, dotNetReference);
        container.dispatch("pointerdown", createEvent({ pointerId: 1, target: new FakeKeyElement("C4") }));

        container.dispatch(endEventName, createEvent({ pointerId: 1 }));

        assert.equal(
            dotNetReference.calls.filter(call => call.methodName === "HandlePointerNoteOffAsync").length,
            1,
            `${endEventName} should release the held note`);
        dispose();
    }
});

test("releasing an untracked pointer does nothing", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);

    container.dispatch("pointerup", createEvent({ pointerId: 99 }));

    assert.equal(dotNetReference.calls.length, 0);
    dispose();
});

test("gliding to a different key while pressed releases the old note and starts the new one", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    const firstKey = new FakeKeyElement("C4");
    const secondKey = new FakeKeyElement("D4");
    const originalDocument = globalThis.document;
    globalThis.document = { elementFromPoint: () => secondKey };
    attach(container, dotNetReference);
    container.dispatch("pointerdown", createEvent({ pointerId: 1, target: firstKey, timeStamp: 0 }));

    container.dispatch("pointermove", createEvent({ pointerId: 1, clientX: 10, clientY: 0, timeStamp: 50 }));

    assert.equal(dotNetReference.calls.length, 3);
    assert.equal(dotNetReference.calls[1].methodName, "HandlePointerNoteOffAsync");
    assert.equal(dotNetReference.calls[2].methodName, "HandlePointerNoteOnAsync");
    assert.equal(dotNetReference.calls[2].argument.pitch, "D4");
    dispose();
    if (originalDocument === undefined) {
        delete globalThis.document;
    } else {
        globalThis.document = originalDocument;
    }
});

test("moving within the same key does not retrigger the note", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    const keyElement = new FakeKeyElement("C4");
    const originalDocument = globalThis.document;
    globalThis.document = { elementFromPoint: () => keyElement };
    attach(container, dotNetReference);
    container.dispatch("pointerdown", createEvent({ pointerId: 1, target: keyElement }));

    container.dispatch("pointermove", createEvent({ pointerId: 1, clientX: 1, clientY: 1 }));

    assert.equal(dotNetReference.calls.length, 1);
    dispose();
    if (originalDocument === undefined) {
        delete globalThis.document;
    } else {
        globalThis.document = originalDocument;
    }
});

test("two different pointers can hold two different pitches simultaneously", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);

    container.dispatch("pointerdown", createEvent({ pointerId: 1, target: new FakeKeyElement("C4") }));
    container.dispatch("pointerdown", createEvent({ pointerId: 2, target: new FakeKeyElement("E4") }));

    assert.equal(dotNetReference.calls.length, 2);
    assert.equal(dotNetReference.calls[0].argument.pointerId, "1");
    assert.equal(dotNetReference.calls[1].argument.pointerId, "2");

    container.dispatch("pointerup", createEvent({ pointerId: 1 }));

    assert.equal(dotNetReference.calls.length, 3);
    assert.equal(dotNetReference.calls[2].argument.pointerId, "1");
    dispose();
});

test("the right mouse button plays nothing, as its context menu can swallow the release", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);

    container.dispatch("pointerdown", createEvent({ button: 2, buttons: 2, target: new FakeKeyElement("C4") }));

    assert.equal(dotNetReference.calls.length, 0);
    assert.deepEqual(container.capturedPointerIds, []);
    dispose();
});

test("a mouse that comes back without its button ends the note it held and plays no other key", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    const originalDocument = globalThis.document;
    globalThis.document = { elementFromPoint: () => new FakeKeyElement("D4") };
    try {
        attach(container, dotNetReference);
        container.dispatch("pointerdown", createEvent({ target: new FakeKeyElement("C4") }));

        container.dispatch("pointermove", createEvent({ button: -1, buttons: 0 }));
        container.dispatch("pointermove", createEvent({ button: -1, buttons: 0 }));

        assert.deepEqual(describeCalls(dotNetReference.calls), ["C4 on", "off"]);
    } finally {
        dispose();
        globalThis.document = originalDocument;
    }
});

test("a fast slide plays every key the browser saw the finger on, also those it put in one event", () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    const keys = ["C4", "D4", "E4", "F4"].map(pitch => new FakeKeyElement(pitch));
    const originalDocument = globalThis.document;
    globalThis.document = { elementFromPoint: x => keys[Math.floor(x / 10)] };
    try {
        attach(container, dotNetReference);
        container.dispatch("pointerdown", createEvent({ target: keys[0] }));

        container.dispatch("pointermove", createEvent({
            clientX: 35,
            getCoalescedEvents: () => [5, 15, 25, 35].map(clientX => createEvent({ clientX })),
        }));

        assert.deepEqual(
            describeCalls(dotNetReference.calls),
            ["C4 on", "off", "D4 on", "off", "E4 on", "off", "F4 on"]);
    } finally {
        dispose();
        globalThis.document = originalDocument;
    }
});

test("dispose removes the listeners and ends the notes still held, so hiding the piano leaves none sounding", async () => {
    const container = new FakeContainer();
    const dotNetReference = new FakeDotNetReference();
    attach(container, dotNetReference);
    container.dispatch("pointerdown", createEvent({ pointerId: 1, target: new FakeKeyElement("C4") }));
    container.dispatch("pointerdown", createEvent({ pointerId: 2, target: new FakeKeyElement("E4") }));

    dispose();
    container.dispatch("pointerup", createEvent({ pointerId: 1 }));

    assert.equal(container.listeners.size, 0);
    assert.deepEqual(describeCalls(dotNetReference.calls), ["C4 on", "E4 on", "off", "off"]);
    assert.deepEqual(dotNetReference.calls.slice(2).map(call => call.argument.pointerId), ["1", "2"]);
});
