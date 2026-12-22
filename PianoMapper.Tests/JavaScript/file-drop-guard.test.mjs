import assert from "node:assert/strict";
import test from "node:test";

import { install, refuseStrayFileDrop } from "../../PianoMapper.Web/wwwroot/js/file-drop-guard.js";

// A drag event as the browser gives it: what is dragged, where it is, and whether the page took over its default.
const dragEvent = (types, target) => ({
    dataTransfer: { types, dropEffect: "copy" },
    target,
    defaultPrevented: false,
    preventDefault() {
        this.defaultPrevented = true;
    },
});

const fileInput = (disabled = false) => ({ tagName: "INPUT", type: "file", disabled });
const card = { tagName: "DETAILS" };

test("a file dropped beside the drop zone is refused, so the browser does not open it in place of the app", () => {
    for (const type of ["dragover", "drop"]) {
        const event = dragEvent(["Files"], card);

        refuseStrayFileDrop(event);

        assert.equal(event.defaultPrevented, true, type);
        assert.equal(event.dataTransfer.dropEffect, "none", type);
    }
});

test("a file dropped on an enabled file input is left to the input", () => {
    const event = dragEvent(["Files"], fileInput());

    refuseStrayFileDrop(event);

    assert.equal(event.defaultPrevented, false);
    assert.equal(event.dataTransfer.dropEffect, "copy");
});

test("a file dropped on a file input that is busy loading is refused too", () => {
    const event = dragEvent(["Files"], fileInput(true));

    refuseStrayFileDrop(event);

    assert.equal(event.defaultPrevented, true);
});

test("dragged text keeps the browser's own behaviour, so it can still be dropped in a text field", () => {
    const event = dragEvent(["text/plain"], card);

    refuseStrayFileDrop(event);

    assert.equal(event.defaultPrevented, false);
});

test("a file drag whose types are a list object rather than an array is still recognised", () => {
    const types = { length: 1, 0: "Files" };
    const event = dragEvent(types, card);

    refuseStrayFileDrop(event);

    assert.equal(event.defaultPrevented, true);
});

test("installing watches drags over and drops on the whole page", () => {
    const listened = [];

    install({ addEventListener: (type, listener) => listened.push([type, listener]) });

    assert.deepEqual(listened, [["dragover", refuseStrayFileDrop], ["drop", refuseStrayFileDrop]]);
});
