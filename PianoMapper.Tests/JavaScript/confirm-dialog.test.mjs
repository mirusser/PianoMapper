import assert from "node:assert/strict";
import test from "node:test";

import { close, open } from "../../PianoMapper.Web/wwwroot/js/confirm-dialog.js";

class FakeDialog {
    open = false;
    returnValue = "";
    listeners = new Map();

    addEventListener(type, listener) {
        this.listeners.set(type, listener);
    }

    removeEventListener(type) {
        this.listeners.delete(type);
    }

    showModal() {
        this.open = true;
    }

    // As the browser does for a form button (method "dialog") or Escape: close, then fire "close".
    close(returnValue) {
        if (returnValue !== undefined) {
            this.returnValue = returnValue;
        }

        this.open = false;
        this.listeners.get("close")?.();
    }
}

function withActiveElement(activeElement, action) {
    const originalDocument = globalThis.document;
    globalThis.document = { activeElement };
    try {
        return action();
    } finally {
        globalThis.document = originalDocument;
    }
}

function createReference() {
    const answers = [];
    return {
        answers,
        invokeMethodAsync(methodName, answer) {
            answers.push({ methodName, answer });
            return Promise.resolve();
        },
    };
}

test("a confirmation answers yes from its confirm button and gives focus back to the button that opened it", () => {
    let focusCount = 0;
    const startButton = { isConnected: true, focus: () => focusCount++ };
    const dialog = new FakeDialog();
    const reference = createReference();

    withActiveElement(startButton, () => open(dialog, reference));
    assert.equal(dialog.open, true);
    dialog.close("confirm");

    assert.deepEqual(reference.answers, [{ methodName: "HandleClosed", answer: true }]);
    assert.equal(focusCount, 1);
});

test("Escape (a close without a button) answers no", () => {
    const dialog = new FakeDialog();
    const reference = createReference();

    withActiveElement(undefined, () => open(dialog, reference));
    dialog.close();

    assert.deepEqual(reference.answers, [{ methodName: "HandleClosed", answer: false }]);
});

test("a stale answer from an earlier opening never leaks into the next one", () => {
    const dialog = new FakeDialog();
    const reference = createReference();
    withActiveElement(undefined, () => open(dialog, reference));
    dialog.close("confirm");

    withActiveElement(undefined, () => open(dialog, reference));
    close(dialog);

    assert.deepEqual(reference.answers.map(answer => answer.answer), [true, false]);
});
