import assert from "node:assert/strict";
import test from "node:test";

import {
    attach,
    dispose,
} from "../../Pianoer.Web/wwwroot/js/keyboard.js";
import { withAudioClock } from "./fake-audio-clock.mjs";

class FakeElement {
    listeners = new Map();

    addEventListener(name, listener) {
        this.listeners.set(name, listener);
    }

    removeEventListener(name) {
        this.listeners.delete(name);
    }

    contains() {
        return false;
    }
}

class FakeInputElement {
    constructor(type) {
        this.type = type;
    }
}

test("Space sustains only while computer-key playing is enabled and keeps native button activation", async () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };
    try {
        const surface = new FakeElement();
        const calls = [];
        const reference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        const send = (name, target = {}, repeat = false) => {
            let prevented = false;
            surface.listeners.get(name)({
                target, code: "Space", repeat, timeStamp: 1000,
                preventDefault() { prevented = true; },
            });
            return prevented;
        };
        await withAudioClock(1000, 5, () => {
            attach(surface, reference, [], undefined, false);
            assert.equal(send("keydown"), false);
            assert.equal(send("keyup"), false);
            attach(surface, reference, [], undefined, true);
            const button = { closest: selector => selector.includes("button") ? {} : null };
            assert.equal(send("keydown", button), false);
            assert.equal(send("keyup", button), false);
            assert.equal(send("keydown"), true);
            assert.equal(send("keydown", {}, true), true);
            // Focus can move to a button or input between the two events.
            assert.equal(send("keyup", button), true);
        });
        assert.deepEqual(calls.map(({ methodName, argument }) => [methodName, argument.code, argument.eventAudioTimeSeconds]), [
            ["HandleKeyDownAsync", "Space", 5],
            ["HandleKeyUpAsync", "Space", 5],
        ]);
    } finally {
        dispose();
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("handled shortcuts from non-editable inputs reach the play surface", () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };

    try {
        for (const inputType of ["checkbox", "file", "radio"]) {
            const playSurface = new FakeElement();
            const calls = [];
            const dotNetReference = {
                invokeMethodAsync(methodName, argument) {
                    calls.push({ methodName, argument });
                    return Promise.resolve();
                },
            };
            attach(playSurface, dotNetReference, ["KeyC"]);
            let wasPrevented = false;

            playSurface.listeners.get("keydown")({
                target: new FakeInputElement(inputType),
                code: "KeyC",
                repeat: false,
                timeStamp: 125,
                preventDefault() {
                    wasPrevented = true;
                },
            });

            assert.equal(calls.length, 1, `${inputType} input should not swallow shortcuts`);
            assert.equal(calls[0].methodName, "HandleKeyDownAsync");
            assert.equal(calls[0].argument.code, "KeyC");
            assert.equal(wasPrevented, true);
            dispose();
        }
    } finally {
        dispose();
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("a focused list control keeps its keys, so typing searches its list instead of playing notes", () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };
    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyC"]);
        const listControl = { getAttribute: name => name === "role" ? "combobox" : null };
        let wasPrevented = false;
        const event = {
            target: listControl,
            code: "KeyC",
            repeat: false,
            timeStamp: 125,
            preventDefault() {
                wasPrevented = true;
            },
        };

        playSurface.listeners.get("keydown")(event);
        playSurface.listeners.get("keyup")(event);

        assert.equal(calls.length, 0);
        assert.equal(wasPrevented, false);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("a key pressed in an open confirmation plays no note, so its buttons keep Space and Enter", () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };
    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyC", "Space"]);
        // A button inside the open <dialog>: closest() finds the dialog, as the browser's would.
        const dialogButton = {
            getAttribute: () => null,
            closest: selector => selector === "dialog[open]" ? {} : null,
        };
        let wasPrevented = false;
        const event = {
            target: dialogButton,
            code: "KeyC",
            repeat: false,
            timeStamp: 125,
            preventDefault() {
                wasPrevented = true;
            },
        };

        playSurface.listeners.get("keydown")(event);
        playSurface.listeners.get("keyup")(event);

        assert.equal(calls.length, 0);
        assert.equal(wasPrevented, false);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("keyup for a handled code invokes HandleKeyUpAsync at its audio-clock time and prevents default", async () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };
    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyZ"]);
        let wasPrevented = false;

        // The audio clock reads 5 s at page time 1000 ms, so page time 250 ms is 4.25 s on it.
        await withAudioClock(1000, 5, () => playSurface.listeners.get("keyup")({
            target: {},
            code: "KeyZ",
            timeStamp: 250,
            preventDefault() {
                wasPrevented = true;
            },
        }));

        assert.equal(calls.length, 1);
        assert.equal(calls[0].methodName, "HandleKeyUpAsync");
        assert.equal(calls[0].argument.code, "KeyZ");
        assert.equal(calls[0].argument.eventAudioTimeSeconds, 4.25);
        assert.equal(wasPrevented, true);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("losing focus releases keys at the audio-clock time it happened", async () => {
    const originalDocument = globalThis.document;
    globalThis.document = new FakeElement();
    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyZ"]);

        await withAudioClock(1000, 5, () => playSurface.listeners.get("focusout")({ relatedTarget: null }));
        await Promise.resolve();

        assert.deepEqual(calls, [{ methodName: "HandleFocusLostAsync", argument: 5 }]);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
    }
});

test("a button that a run disables gives its focus to the play surface, so the run goes on", async () => {
    const originalDocument = globalThis.document;
    globalThis.document = new FakeElement();
    try {
        const playSurface = new FakeElement();
        const calls = [];
        attach(playSurface, { invokeMethodAsync: (...call) => calls.push(call) }, []);
        const focused = [];
        playSurface.focus = options => focused.push(options);

        await withAudioClock(1000, 5, () => playSurface.listeners.get("focusout")({
            relatedTarget: null,
            target: { disabled: true },
            currentTarget: playSurface,
        }));
        await Promise.resolve();

        assert.deepEqual(focused, [{ preventScroll: true }]);
        assert.deepEqual(calls, []);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
    }
});

test("header audio controls share the play surface's keyboard scope and release keys when focus leaves it", async () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };

    try {
        const playSurface = new FakeElement();
        const audioControls = new FakeElement();
        const audioButton = {};
        audioControls.contains = target => target === audioButton;
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyZ"], audioControls);
        await withAudioClock(1000, 5, () => playSurface.listeners.get("focusout")({ relatedTarget: audioButton }));
        await Promise.resolve();
        assert.deepEqual(calls, [], "Moving into header audio must keep the practice scope.");

        audioControls.listeners.get("keydown")({ target: audioButton, code: "KeyZ", timeStamp: 1000, preventDefault() { } });
        assert.equal(calls[0].methodName, "HandleKeyDownAsync");
        calls.length = 0;
        await withAudioClock(1000, 5, () => audioControls.listeners.get("focusout")({ relatedTarget: null }));
        await Promise.resolve();
        assert.deepEqual(calls, [{ methodName: "HandleFocusLostAsync", argument: 5 }]);
        dispose();
        assert.equal(playSurface.listeners.size, 0);
        assert.equal(audioControls.listeners.size, 0);
    } finally {
        dispose();
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("keyup for an unhandled code is ignored", () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };
    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyZ"]);

        playSurface.listeners.get("keyup")({ target: {}, code: "KeyQ", timeStamp: 0, preventDefault() { } });

        assert.equal(calls.length, 0);
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

test("keyup from an editable text target is ignored, but checkbox/file targets still reach the page", () => {
    const originalDocument = globalThis.document;
    const originalInputElement = globalThis.HTMLInputElement;
    const originalTextAreaElement = globalThis.HTMLTextAreaElement;
    const originalSelectElement = globalThis.HTMLSelectElement;
    globalThis.document = new FakeElement();
    globalThis.HTMLInputElement = FakeInputElement;
    globalThis.HTMLTextAreaElement = class { };
    globalThis.HTMLSelectElement = class { };

    try {
        const playSurface = new FakeElement();
        const calls = [];
        const dotNetReference = {
            invokeMethodAsync(methodName, argument) {
                calls.push({ methodName, argument });
                return Promise.resolve();
            },
        };
        attach(playSurface, dotNetReference, ["KeyZ"]);

        playSurface.listeners.get("keyup")({
            target: new FakeInputElement("text"),
            code: "KeyZ",
            timeStamp: 0,
            preventDefault() { },
        });
        assert.equal(calls.length, 0, "a text input should swallow the piano key-up");

        playSurface.listeners.get("keyup")({
            target: new FakeInputElement("checkbox"),
            code: "KeyZ",
            timeStamp: 0,
            preventDefault() { },
        });
        assert.equal(calls.length, 1, "a checkbox target should still allow the piano key-up through");
        dispose();
    } finally {
        restoreGlobal("document", originalDocument);
        restoreGlobal("HTMLInputElement", originalInputElement);
        restoreGlobal("HTMLTextAreaElement", originalTextAreaElement);
        restoreGlobal("HTMLSelectElement", originalSelectElement);
    }
});

function restoreGlobal(name, value) {
    if (value === undefined) {
        delete globalThis[name];
        return;
    }

    globalThis[name] = value;
}
