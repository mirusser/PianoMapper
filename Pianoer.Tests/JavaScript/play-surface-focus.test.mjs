import assert from "node:assert/strict";
import test from "node:test";

import {
    attach,
    dispose,
} from "../../Pianoer.Web/wwwroot/js/play-surface-focus.js";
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

test("losing focus and hiding the page are reported at the audio-clock time they happened", async () => {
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
        attach(playSurface, dotNetReference);

        await withAudioClock(1000, 5, () => playSurface.listeners.get("focusout")({ relatedTarget: null }));
        await Promise.resolve();
        assert.deepEqual(calls, [{ methodName: "HandleFocusLostAsync", argument: 5 }]);

        document.hidden = true;
        await withAudioClock(1000, 7, () => document.listeners.get("visibilitychange")());
        await Promise.resolve();
        assert.deepEqual(calls[1], { methodName: "HandleFocusLostAsync", argument: 7 });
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
        attach(playSurface, { invokeMethodAsync: (...call) => calls.push(call) });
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

test("focus can move between the play surface and the header audio controls, and is reported when it leaves both", async () => {
    const originalDocument = globalThis.document;
    globalThis.document = new FakeElement();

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
        attach(playSurface, dotNetReference, audioControls);
        await withAudioClock(1000, 5, () => playSurface.listeners.get("focusout")({ relatedTarget: audioButton }));
        await Promise.resolve();
        assert.deepEqual(calls, [], "Moving into header audio must keep the practice scope.");

        await withAudioClock(1000, 5, () => audioControls.listeners.get("focusout")({ relatedTarget: null }));
        await Promise.resolve();
        assert.deepEqual(calls, [{ methodName: "HandleFocusLostAsync", argument: 5 }]);
        dispose();
        assert.equal(playSurface.listeners.size, 0);
        assert.equal(audioControls.listeners.size, 0);
    } finally {
        dispose();
        restoreGlobal("document", originalDocument);
    }
});

function restoreGlobal(name, value) {
    if (value === undefined) {
        delete globalThis[name];
        return;
    }

    globalThis[name] = value;
}
