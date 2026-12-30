import assert from "node:assert/strict";
import test from "node:test";

import { attach, showKeys } from "../../Pianoer.Web/wwwroot/js/piano-keyboard-view.js";

const whiteKeyWidth = 20;
const pianoWidth = 52 * whiteKeyWidth;
const whitePitchClasses = [0, 2, 4, 5, 7, 9, 11];
const letters = ["C", "D", "E", "F", "G", "A", "B"];

// A piano of 52 white keys, 20 px each, in a card of the given width, with what the browser does left to the test.
function createPiano(cardWidth, { reducesMotion = false } = {}) {
    let held = false;
    const listeners = new Map();
    const on = target => (type, listener, options) => listeners.set(`${target} ${type}`, { listener, options });
    const keys = [];
    for (let midi = 21; midi <= 108; midi++) {
        const step = whitePitchClasses.indexOf(midi % 12);
        if (step >= 0) {
            keys.push({
                dataset: { midi: String(midi), pitch: `${letters[step]}${Math.floor(midi / 12) - 1}` },
                offsetLeft: keys.length * whiteKeyWidth,
                offsetWidth: whiteKeyWidth,
            });
        }
    }
    const moves = [];
    const scroller = {
        clientWidth: cardWidth,
        scrollWidth: Math.max(cardWidth, pianoWidth),
        scrollLeft: 0,
        addEventListener: on("scroller"),
        scrollTo({ left, behavior }) {
            moves.push(behavior);
            this.scrollLeft = left;
        },
    };
    const container = {
        parentElement: scroller,
        clientLeft: 0,
        offsetWidth: Math.max(cardWidth, pianoWidth),
        querySelectorAll: () => keys,
        querySelector: selector => keys.find(key => selector === `[data-midi="${key.dataset.midi}"]`),
        addEventListener: on("piano"),
    };
    const button = name => ({
        attributes: {},
        addEventListener: on(name),
        setAttribute(attribute, value) { this.attributes[attribute] = value; },
    });
    const arrows = { hidden: true, children: [button("lower"), button("higher")] };
    const label = { textContent: "A0–C8" };
    // The same row once more, for a phone under the keys.
    const under = { arrows: { hidden: true, children: [button("lower under"), button("higher under")] }, label: { textContent: "A0–C8" } };
    let resized;
    globalThis.ResizeObserver = class {
        constructor(callback) { resized = callback; }
        observe() {}
        disconnect() { resized = undefined; }
    };
    globalThis.matchMedia = () => ({ matches: reducesMotion });
    const detach = attach(container, [{ arrows, label }, under], () => held);
    return {
        container, scroller, arrows, label, under, moves, detach,
        hold(isHeld) {
            held = isHeld;
            listeners.get("piano lostpointercapture")?.listener();
        },
        press: name => listeners.get(`${name} click`).listener(),
        scrollByHand(left) {
            scroller.scrollLeft = left;
            listeners.get("scroller scroll").listener();
            listeners.get("scroller scrollend").listener();
        },
        resize(width, pianoIsAtLeast = pianoWidth) {
            scroller.clientWidth = width;
            container.offsetWidth = Math.max(width, pianoIsAtLeast);
            scroller.scrollWidth = container.offsetWidth;
            const factor = container.offsetWidth / pianoWidth;
            keys.forEach((key, index) => Object.assign(key, { offsetLeft: index * whiteKeyWidth * factor, offsetWidth: whiteKeyWidth * factor }));
            resized();
        },
        inView: () => {
            listeners.get("scroller scroll").listener();
            return label.textContent;
        },
    };
}

test("free play has middle C in the middle", () => {
    const piano = createPiano(340);

    showKeys(piano.container, 60, 60, true);

    assert.equal(piano.scroller.scrollLeft, 23.5 * whiteKeyWidth - 170);
    assert.equal(piano.inView(), "B2–D5");
    assert.deepEqual(piano.moves, ["instant"]);
});

test("an exercise or score has the middle of its range in the middle, within the piano's ends", () => {
    const piano = createPiano(340);

    showKeys(piano.container, 60, 84, false);
    assert.equal(piano.inView(), "B3–D6");

    showKeys(piano.container, 21, 31, false);
    assert.equal(piano.scroller.scrollLeft, 0);

    showKeys(piano.container, 103, 108, false);
    assert.equal(piano.inView(), "A5–C8");
});

test("the arrows are there while the piano is wider than its card, and say which keys are in view", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    piano.resize(340);
    assert.equal(piano.arrows.hidden, false);

    piano.resize(1400);
    assert.equal(piano.arrows.hidden, true);
    assert.equal(piano.label.textContent, "A0–C8");
});

test("an arrow moves the piano by an octave, and stops at the ends", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    const [lower, higher] = piano.arrows.children;

    piano.press("higher");
    assert.equal(piano.inView(), "B3–D6");
    assert.equal(piano.moves.at(-1), "smooth");
    assert.deepEqual([lower.attributes["aria-disabled"], higher.attributes["aria-disabled"]], ["false", "false"]);

    piano.press("higher");
    piano.press("higher");
    assert.equal(piano.inView(), "A5–C8");
    // Not the disabled attribute: a button that loses the focus that way stops a timed run.
    assert.equal(higher.attributes["aria-disabled"], "true");

    piano.press("lower");
    assert.equal(piano.inView(), "A4–C7");
    assert.equal(higher.attributes["aria-disabled"], "false");
});

test("an arrow skips no key when the card is narrower than an octave of wide keys", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    // Three and a half keys are in view.
    piano.resize(350, 52 * 100);
    const start = piano.scroller.scrollLeft;

    piano.press("higher");
    assert.equal(piano.scroller.scrollLeft, start + 3 * 100);
    piano.press("lower");
    piano.press("lower");
    assert.equal(piano.scroller.scrollLeft, start - 3 * 100);

    piano.resize(60, 52 * 100);
    piano.press("higher");
    assert.equal(piano.moves.at(-1), "smooth", "Even a card narrower than a key moves on.");
    assert.ok(piano.scroller.scrollLeft > start - 3 * 100);
});

test("wider keys keep the key in the middle where it is", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);

    piano.resize(340, 2.5 * pianoWidth);
    assert.equal(piano.inView(), "G3–F4", "Middle C stays in the middle.");
    piano.resize(340);
    assert.equal(piano.inView(), "B2–D5");
});

test("the row under the keys names the same keys as the one in the heading, and its arrows work too", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    piano.resize(340);

    piano.press("higher under");

    assert.equal(piano.inView(), "B3–D6");
    assert.equal(piano.under.label.textContent, "B3–D6");
    assert.equal(piano.under.arrows.hidden, false);
    piano.press("higher under");
    piano.press("higher under");
    piano.inView();
    assert.equal(piano.under.arrows.children[1].attributes["aria-disabled"], "true");
    assert.equal(piano.arrows.children[1].attributes["aria-disabled"], "true");
});

test("quick presses add up while the piano is still moving", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    const start = piano.scroller.scrollLeft;
    piano.scroller.scrollTo = function ({ left }) { this.target = left; };

    piano.press("lower");
    piano.press("lower");

    assert.equal(piano.scroller.target, start - 14 * whiteKeyWidth);
});

test("an arrow jumps for people who asked for less motion", () => {
    const piano = createPiano(340, { reducesMotion: true });
    showKeys(piano.container, 60, 60, true);

    piano.press("lower");

    assert.equal(piano.moves.at(-1), "instant");
});

test("a place the learner chose stays, when the card changes too, until the next exercise or score", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 67, false);

    piano.press("lower");
    const middle = () => (piano.scroller.scrollLeft + piano.scroller.clientWidth / 2) / piano.container.offsetWidth;
    const chosen = middle();
    piano.resize(740);
    assert.ok(Math.abs(middle() - chosen) < 0.001, "The phone was turned.");
    piano.resize(340, 1820);
    assert.ok(Math.abs(middle() - chosen) < 0.001, "The key names made the piano wider.");
    piano.resize(340);
    showKeys(piano.container, 60, 60, true);
    assert.ok(Math.abs(middle() - chosen) < 0.001, "The exercise ended.");

    showKeys(piano.container, 60, 67, false);
    assert.equal(piano.inView(), "D3–F5");
});

test("a scroll by hand is a place the learner chose too", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);

    piano.scrollByHand(100);
    piano.resize(340);
    assert.equal(piano.scroller.scrollLeft, 100);
    piano.press("higher");
    assert.equal(piano.scroller.scrollLeft, 100 + 7 * whiteKeyWidth);
});

test("a wider card that shows the whole piano does not forget the range", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 67, false);
    const left = piano.scroller.scrollLeft;

    piano.resize(1400);
    // The browser itself moves a piano that fits now.
    piano.scroller.scrollLeft = 0;
    piano.resize(340);

    assert.equal(piano.scroller.scrollLeft, left);
});

test("the piano never moves under a finger: it waits until the last key is released", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);
    const left = piano.scroller.scrollLeft;

    piano.hold(true);
    showKeys(piano.container, 36, 43, false);
    piano.resize(330);
    assert.equal(piano.scroller.scrollLeft, left);
    // One of two fingers is lifted.
    piano.hold(true);
    assert.equal(piano.scroller.scrollLeft, left);

    piano.hold(false);
    assert.notEqual(piano.scroller.scrollLeft, left);
});

test("an arrow pressed while another finger holds a key waits for that finger", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 60, true);

    piano.hold(true);
    piano.press("higher");
    assert.equal(piano.inView(), "B2–D5");
    piano.hold(false);

    assert.equal(piano.inView(), "B3–D6");
});

test("a closed card, which has no width, changes nothing", () => {
    const piano = createPiano(340);
    showKeys(piano.container, 60, 67, false);
    const left = piano.scroller.scrollLeft;

    piano.resize(0, 0);
    piano.scroller.scrollLeft = 0;
    piano.resize(340);

    assert.equal(piano.scroller.scrollLeft, left);
    assert.equal(piano.arrows.hidden, false);
});
