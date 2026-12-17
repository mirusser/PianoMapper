import assert from "node:assert/strict";
import test from "node:test";

import { attach, detach, show } from "../../PianoMapper.Web/wwwroot/js/dropdown-select.js";

class FakeEventTarget {
    listeners = new Map();

    addEventListener(name, listener) {
        this.listeners.set(name, listener);
    }

    removeEventListener(name, listener) {
        if (this.listeners.get(name) === listener) {
            this.listeners.delete(name);
        }
    }
}

class FakeControl extends FakeEventTarget {
    attributes = new Map([["aria-expanded", "false"]]);

    getAttribute(name) {
        return this.attributes.get(name) ?? null;
    }

    contains(target) {
        return target === this;
    }
}

class FakeListbox extends FakeEventTarget {
    isOpen = false;
    scrollTop = 0;
    clientHeight = 100;
    options = new Map();

    matches(selector) {
        return selector === ":popover-open" && this.isOpen;
    }

    showPopover() {
        this.isOpen = true;
    }

    hidePopover() {
        this.isOpen = false;
    }

    contains(target) {
        return target === this || [...this.options.values()].includes(target);
    }
}

function withDocument(run) {
    const originalDocument = globalThis.document;
    const fakeDocument = new FakeEventTarget();
    globalThis.document = fakeDocument;
    try {
        return run(fakeDocument);
    } finally {
        if (originalDocument === undefined) {
            delete globalThis.document;
        } else {
            globalThis.document = originalDocument;
        }
    }
}

function keyDown(control, key, modifiers = {}) {
    let wasPrevented = false;
    control.listeners.get("keydown")({
        key,
        ctrlKey: false,
        altKey: false,
        metaKey: false,
        ...modifiers,
        preventDefault() {
            wasPrevented = true;
        },
    });
    return wasPrevented;
}

function createDotNet() {
    const calls = [];
    return {
        calls,
        invokeMethodAsync(methodName) {
            calls.push(methodName);
            return Promise.resolve();
        },
    };
}

test("the keys the list handles do not also scroll the page or move focus", () => withDocument(() => {
    const control = new FakeControl();
    attach(control, new FakeListbox(), createDotNet());

    for (const key of ["ArrowDown", "ArrowUp", "Home", "End", "Enter", " ", "p", "2"]) {
        assert.equal(keyDown(control, key), true, `${key} should not reach the page`);
    }

    assert.equal(keyDown(control, "Tab"), false, "Tab moves focus on");
    assert.equal(keyDown(control, "Shift"), false);
    assert.equal(keyDown(control, "l", { ctrlKey: true }), false, "browser shortcuts stay the browser's");
    detach(control);
}));

test("Escape is kept from the page only while the list is open", () => withDocument(() => {
    const control = new FakeControl();
    attach(control, new FakeListbox(), createDotNet());

    const whileClosed = keyDown(control, "Escape");
    control.attributes.set("aria-expanded", "true");
    const whileOpen = keyDown(control, "Escape");

    assert.deepEqual([whileClosed, whileOpen], [false, true]);
    detach(control);
}));

test("an open list closes on a press outside it and its control, and only then", () => withDocument(fakeDocument => {
    const control = new FakeControl();
    const listbox = new FakeListbox();
    const option = {};
    listbox.options.set("option-0", option);
    const dotNet = createDotNet();
    attach(control, listbox, dotNet);

    show(control, true);
    const pointerDown = fakeDocument.listeners.get("pointerdown");
    pointerDown({ target: control });
    pointerDown({ target: option });
    pointerDown({ target: {} });

    assert.equal(listbox.isOpen, true);
    assert.deepEqual(dotNet.calls, ["CloseFromOutside"]);
    detach(control);
}));

test("closing hides the list and stops listening for presses outside it", () => withDocument(fakeDocument => {
    const control = new FakeControl();
    const listbox = new FakeListbox();
    attach(control, listbox, createDotNet());

    show(control, true);
    show(control, false);

    assert.equal(listbox.isOpen, false);
    assert.equal(fakeDocument.listeners.has("pointerdown"), false);
    detach(control);
}));

test("the option the keys are on is scrolled into the list's view", () => withDocument(fakeDocument => {
    const control = new FakeControl();
    const listbox = new FakeListbox();
    const below = { offsetTop: 150, offsetHeight: 30 };
    const above = { offsetTop: 20, offsetHeight: 30 };
    fakeDocument.getElementById = id => ({ below, above })[id] ?? null;
    attach(control, listbox, createDotNet());

    control.attributes.set("aria-activedescendant", "below");
    show(control, true);
    const afterBelow = listbox.scrollTop;
    control.attributes.set("aria-activedescendant", "above");
    show(control, true);

    assert.deepEqual([afterBelow, listbox.scrollTop], [80, 20]);
    detach(control);
}));

test("detach removes the key listener", () => withDocument(() => {
    const control = new FakeControl();
    attach(control, new FakeListbox(), createDotNet());

    detach(control);

    assert.equal(control.listeners.has("keydown"), false);
}));
