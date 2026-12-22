import assert from "node:assert/strict";
import test from "node:test";

import { install, placeTooltip } from "../../PianoMapper.Web/wwwroot/js/button-tooltip.js";

// A page with an icon button named "Rename", and a clock that only moves when a test says so.
function createPage() {
    const listeners = {};
    const timers = new Map();
    let now = 0;
    let nextTimer = 1;
    const tooltip = { hidden: false, textContent: "", style: {}, offsetWidth: 60, offsetHeight: 24, setAttribute() {} };
    const createButton = (name, focusVisible = false) => ({
        dataset: { tooltip: name },
        isConnected: true,
        closest() { return this; },
        matches: () => focusVisible,
        getBoundingClientRect: () => ({ left: 200, top: 300, width: 36, bottom: 336 }),
    });
    const page = {
        documentElement: { clientWidth: 390 },
        body: { append() {} },
        createElement: () => tooltip,
        addEventListener: (type, listener) => { listeners[type] = listener; },
    };
    const view = {
        setTimeout: (action, delay) => { timers.set(nextTimer, { action, at: now + delay }); return nextTimer++; },
        clearTimeout: id => timers.delete(id),
    };
    const wait = duration => {
        now += duration;
        for (const [id, timer] of timers) {
            if (timer.at <= now) {
                timers.delete(id);
                timer.action();
            }
        }
    };
    const fire = (type, target, event = {}) => {
        const fired = {
            target, pointerType: "mouse", prevented: false, stopped: false,
            preventDefault() { this.prevented = true; },
            stopPropagation() { this.stopped = true; },
            ...event,
        };
        listeners[type](fired);
        return fired;
    };
    install(page, view);
    const shown = () => tooltip.hidden ? null : tooltip.textContent;
    return { button: createButton("Rename"), createButton, elsewhere: { closest: () => null }, fire, wait, shown };
}

const touch = { pointerType: "touch" };

test("resting the mouse on a button names it until the mouse leaves", () => {
    const { button, elsewhere, fire, wait, shown } = createPage();

    fire("pointerover", button);
    assert.equal(shown(), null);
    wait(1000);
    assert.equal(shown(), "Rename");

    fire("pointerover", elsewhere);
    assert.equal(shown(), null);
});

test("the mouse crossing a button does not name it", () => {
    const { button, elsewhere, fire, wait, shown } = createPage();

    fire("pointerover", button);
    fire("pointerover", elsewhere);
    wait(1000);
    assert.equal(shown(), null);
});

test("a long press names the button and does not press it", () => {
    const { button, fire, wait, shown } = createPage();

    fire("pointerdown", button, touch);
    wait(1000);
    assert.equal(shown(), "Rename");

    fire("pointerup", button, touch);
    const click = fire("click", button);
    assert.ok(click.prevented && click.stopped);
    assert.equal(shown(), "Rename");

    wait(5000);
    assert.equal(shown(), null);
});

test("a tap presses the button and does not name it", () => {
    const { button, fire, wait, shown } = createPage();

    fire("pointerover", button, touch);
    fire("pointerdown", button, touch);
    wait(100);
    fire("pointerup", button, touch);
    assert.equal(fire("click", button).stopped, false);
    wait(5000);
    assert.equal(shown(), null);
});

test("the button can be tapped after a long press", () => {
    const { button, fire, wait } = createPage();
    fire("pointerdown", button, touch);
    wait(1000);
    fire("pointerup", button, touch);

    fire("pointerdown", button, touch);
    fire("pointerup", button, touch);
    assert.equal(fire("click", button).stopped, false);
});

test("scrolling with a finger on a button does not name it", () => {
    const { button, fire, wait, shown } = createPage();

    fire("pointerdown", button, touch);
    fire("pointercancel", button, touch);
    wait(5000);
    assert.equal(shown(), null);
});

test("keyboard focus names the button, even when it scrolls into view, and Escape or leaving it hides the name", () => {
    const { createButton, button, elsewhere, fire, wait, shown } = createPage();
    const focused = createButton("Delete", true);

    fire("focusin", focused);
    fire("scroll", elsewhere);
    wait(1000);
    assert.equal(shown(), "Delete");
    fire("keydown", focused, { key: "Escape" });
    assert.equal(shown(), null);

    fire("focusin", focused);
    wait(1000);
    fire("focusout", focused);
    assert.equal(shown(), null);

    fire("focusin", button);
    wait(1000);
    assert.equal(shown(), null);
});

test("pressing the button hides its name", () => {
    const { button, fire, wait, shown } = createPage();
    fire("pointerover", button);
    wait(1000);

    assert.equal(fire("click", button).stopped, false);
    assert.equal(shown(), null);
});

test("scrolling the list hides the name, which would no longer be at its button", () => {
    const { button, elsewhere, fire, wait, shown } = createPage();
    fire("pointerover", button);
    wait(1000);

    fire("scroll", elsewhere);
    assert.equal(shown(), null);
});

test("the name stands centred above its button, inside the window", () => {
    const size = { width: 60, height: 24 };
    assert.deepEqual(placeTooltip({ left: 200, top: 300, width: 36, bottom: 336 }, size, 390), { left: 188, top: 268 });
    assert.deepEqual(placeTooltip({ left: 350, top: 300, width: 36, bottom: 336 }, size, 390), { left: 326, top: 268 });
    assert.deepEqual(placeTooltip({ left: 200, top: 10, width: 36, bottom: 46 }, size, 390), { left: 188, top: 54 });
});
