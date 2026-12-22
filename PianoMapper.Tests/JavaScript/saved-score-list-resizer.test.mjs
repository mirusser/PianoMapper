import assert from "node:assert/strict";
import test from "node:test";

import { install, limitHeight } from "../../PianoMapper.Web/wwwroot/js/saved-score-list-resizer.js";

const storageKey = "pianomapper-saved-score-list-height-v1";

// A page whose list holds 1000px of scores and is 288px tall until the module sets another height.
function createPage(stored = {}) {
    const listeners = {};
    const properties = {};
    const limit = () => parseFloat(properties["--saved-score-list-height"] ?? "288");
    const list = {
        scrollHeight: 1000,
        get offsetHeight() { return Math.min(limit(), 1000); },
        get clientHeight() { return this.offsetHeight; },
    };
    const attributes = {};
    const grip = {
        previousElementSibling: list,
        isConnected: true,
        closest: () => grip,
        setPointerCapture() {},
        setAttribute: (name, value) => { attributes[name] = value; },
    };
    const storage = {
        getItem: key => stored[key] ?? null,
        setItem: (key, value) => { stored[key] = value; },
    };
    const page = {
        documentElement: { style: { setProperty: (name, value) => { properties[name] = value; } } },
        addEventListener: (type, listener) => { listeners[type] = listener; },
    };
    const view = { innerHeight: 1000, getComputedStyle: () => ({ maxHeight: `${limit()}px` }) };
    const fire = (type, event) => listeners[type]({
        target: grip, pointerId: 1, button: 0, preventDefault() { this.defaultPrevented = true; }, ...event,
    });
    return { page, view, storage, stored, properties, attributes, fire };
}

test("dragging the grip resizes the list and remembers the height when it is let go", () => {
    const { page, view, storage, stored, properties, attributes, fire } = createPage();
    install(page, view, () => storage);

    fire("pointerdown", { clientY: 500 });
    fire("pointermove", { clientY: 600 });
    assert.equal(properties["--saved-score-list-height"], "388px");
    assert.equal(stored[storageKey], undefined);

    fire("pointerup", {});
    assert.equal(stored[storageKey], "388");
    assert.equal(attributes["aria-valuenow"], "388");

    fire("pointermove", { clientY: 700 });
    assert.equal(properties["--saved-score-list-height"], "388px");
});

test("the arrow keys resize the list and remember the height", () => {
    const { page, view, storage, stored, fire } = createPage();
    install(page, view, () => storage);

    fire("keydown", { key: "ArrowDown" });
    assert.equal(stored[storageKey], "328");
    fire("keydown", { key: "ArrowUp" });
    assert.equal(stored[storageKey], "288");
});

test("a remembered height is set at once, and an unreadable one is ignored", () => {
    for (const [value, expected] of [["420", "420px"], ["tall", undefined], ["3", undefined]]) {
        const { page, view, storage, properties } = createPage({ [storageKey]: value });
        install(page, view, () => storage);
        assert.equal(properties["--saved-score-list-height"], expected, value);
    }
});

test("blocked storage still lets the list be resized", () => {
    const { page, view, properties, fire } = createPage();
    install(page, view, () => { throw new Error("blocked"); });

    fire("keydown", { key: "ArrowDown" });
    assert.equal(properties["--saved-score-list-height"], "328px");
});

test("the height stays between the minimum and most of the window", () => {
    assert.equal(limitHeight(10, 1000, 288, 1000), 96);
    assert.equal(limitHeight(5000, 9000, 288, 1000), 800);
});

test("dragging a list that already shows every score does not lower its limit", () => {
    assert.equal(limitHeight(170, 120, 288, 1000), 288);
    assert.equal(limitHeight(100, 120, 288, 1000), 100);
});
