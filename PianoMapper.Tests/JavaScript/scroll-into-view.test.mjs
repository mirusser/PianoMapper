import assert from "node:assert/strict";
import test from "node:test";

import { scrollToStaff, scrollToTop } from "../../PianoMapper.Web/wwwroot/js/scroll-into-view.js";

// Uses the button on a page where it has the keyboard focus or not, and tells what the page did.
function useButton({ hasFocus, reducesMotion }) {
    const button = {};
    const done = { focused: [], scrolled: [] };
    const page = {
        document: {
            activeElement: hasFocus ? button : {},
            querySelector: selector => ({ focus: options => done.focused.push([selector, options]) }),
        },
        matchMedia: query => ({ matches: reducesMotion && query === "(prefers-reduced-motion: reduce)" }),
        scrollTo: options => done.scrolled.push(options),
    };
    const originals = Object.fromEntries(Object.keys(page).map(name => [name, globalThis[name]]));
    Object.assign(globalThis, page);
    try {
        scrollToTop(button);
        return done;
    } finally {
        Object.assign(globalThis, originals);
    }
}

test("Back to top scrolls smoothly, and jumps for people who asked for less motion", () => {
    assert.deepEqual(useButton({ hasFocus: false, reducesMotion: false }).scrolled, [{ top: 0, behavior: "smooth" }]);
    assert.deepEqual(useButton({ hasFocus: false, reducesMotion: true }).scrolled, [{ top: 0, behavior: "instant" }]);
});

test("Back to top takes the keyboard focus along to the page's first control", () => {
    // Without preventScroll the focus itself would jump to the top.
    assert.deepEqual(useButton({ hasFocus: true, reducesMotion: false }).focused, [[".page-header button", { preventScroll: true }]]);
});

test("Back to top leaves the focus alone when it was clicked, because losing it stops a timed run", () => {
    assert.deepEqual(useButton({ hasFocus: false, reducesMotion: false }).focused, []);
});

// A page where the staff panel starts at top, in the sizes measured at 360 px: 168 px of header, the first row's label and
// row, the second row, and the piano's keys. What is played has its title 52 px above the panel, and a phone has a row with
// the arrows under the keys. Tells where the page scrolled to, or null when it stayed.
function startRun({
    top, windowHeight, keysAreShown = true, arrowsAreUnderKeys = false, rowHeight = 240, reducesMotion = false, isTouchScreen = false,
}) {
    const box = (start, height) => ({ getBoundingClientRect: () => ({ top: top + start, bottom: top + start + height, height }) });
    const first = 218;
    const second = first + rowHeight + 38;
    const panel = box(0, second + rowHeight + 10);
    const parts = {
        ".piano-canvas-stack": box(188, second + rowHeight - 188),
        ".score-canvas-layer": box(first, rowHeight),
    };
    const keys = { ...box(second + rowHeight + 121, 128), checkVisibility: () => keysAreShown };
    const arrows = { ...box(second + rowHeight + 254, 44), checkVisibility: () => keysAreShown && arrowsAreUnderKeys };
    const pianoParts = { ".full-piano-keyboard": keys, ".full-piano-keyboard-scroll + .piano-key-navigation": arrows };
    Object.assign(panel, {
        querySelector: selector => parts[selector],
        parentElement: { querySelector: selector => pianoParts[selector] },
    });
    const scrolled = [];
    const page = {
        document: { documentElement: { clientHeight: windowHeight }, querySelector: selector => ({ ".piece-heading": box(-52, 43) })[selector] },
        matchMedia: query => ({ matches: query === "(pointer: coarse)" ? isTouchScreen : reducesMotion }),
        scrollY: 2000,
        scrollTo: options => scrolled.push(options),
    };
    const originals = Object.fromEntries(Object.keys(page).map(name => [name, globalThis[name]]));
    Object.assign(globalThis, page);
    try {
        scrollToStaff(panel);
        assert.ok(scrolled.length < 2);
        return scrolled.length === 0 ? null : { panelTop: top - (scrolled[0].top - 2000), behavior: scrolled[0].behavior };
    } finally {
        Object.assign(globalThis, originals);
    }
}

test("a start shows the title, the whole staff panel and the piano's keys in a window that holds them", () => {
    assert.deepEqual(startRun({ top: -1200, windowHeight: 1200 }), { panelTop: 52 + 8, behavior: "smooth" });
});

test("a start leaves out the title first", () => {
    // The panel and the keys take 985 px.
    assert.equal(startRun({ top: -1200, windowHeight: 1030 }).panelTop, 8);
    assert.equal(startRun({ top: -1200, windowHeight: 810, keysAreShown: false }).panelTop, 52 + 6, "Without the keys");
});

test("a start brings the arrows under the keys along where they fit", () => {
    const start = { top: -1200, arrowsAreUnderKeys: true };
    assert.equal(startRun({ ...start, windowHeight: 1040 }).panelTop, 3, "The panel with everything under it takes 1034 px.");
    assert.equal(startRun({ ...start, windowHeight: 1000 }).panelTop, 7.5, "The panel with the keys");
    assert.equal(startRun({ ...start, windowHeight: 820 }).panelTop, -218 + 2, "Both rows, the keys and the arrows");
    assert.equal(startRun({ ...start, windowHeight: 780 }).panelTop, -218 + 6.5, "Both rows and the keys");
});

test("a start leaves out the staff's header when only the rows fit together with the keys", () => {
    // Rows and keys take 767 of the 780 px, and what is left is shared above and below.
    assert.equal(startRun({ top: -1200, windowHeight: 780 }).panelTop, -218 + 6.5);
});

test("a start puts the staff first when it does not fit together with the keys", () => {
    assert.equal(startRun({ top: -1200, windowHeight: 760 }).panelTop, 7);
    assert.equal(startRun({ top: -1200, windowHeight: 640 }).panelTop, 8, "The header and the first row");
    assert.equal(startRun({ top: -1200, windowHeight: 340 }).panelTop, -188 + 8, "The first row alone");
    assert.equal(startRun({ top: -1200, windowHeight: 200 }).panelTop, -188, "The top of the first row");
});

test("a start without the piano on the page shows the staff panel", () => {
    assert.equal(startRun({ top: -1200, windowHeight: 780, keysAreShown: false }).panelTop, 8);
});

test("a start leaves the page alone while the rows are in view, or the first one where they do not fit", () => {
    assert.equal(startRun({ top: -100, windowHeight: 780 }), null);
    assert.equal(startRun({ top: -218 + 6.5, windowHeight: 780 }), null, "Where an earlier start left it");
    assert.equal(startRun({ top: -150, windowHeight: 340 }), null);
    assert.notEqual(startRun({ top: 100, windowHeight: 780 }), null, "The second row is cut off.");
    assert.notEqual(startRun({ top: -300, windowHeight: 780 }), null, "The first row is cut off.");
});

test("a start on a touch screen moves on to the piano's keys while the rows are in view, no further than needed", () => {
    // The keys end 885 px below the window's top, and the second row 636 px below it.
    assert.deepEqual(startRun({ top: -100, windowHeight: 860, isTouchScreen: true }), { panelTop: 860 - 8 - 985, behavior: "smooth" });
    assert.equal(startRun({ top: -100, windowHeight: 780, isTouchScreen: true }).panelTop, -218 + 6.5, "The rows stay in view.");
    assert.equal(startRun({ top: -100, windowHeight: 860, isTouchScreen: true, reducesMotion: true }).behavior, "instant");
    assert.equal(
        startRun({ top: -100, windowHeight: 860, isTouchScreen: true, arrowsAreUnderKeys: true }).panelTop,
        860 - 8 - 1034, "The arrows end 49 px below the keys.");
    assert.equal(startRun({ top: -100, windowHeight: 860 }), null, "With a mouse the page stays.");
});

test("a start on a touch screen leaves the page alone when the keys are in view, hidden or do not fit with the rows", () => {
    assert.equal(startRun({ top: -100, windowHeight: 885, isTouchScreen: true }), null, "In view");
    assert.equal(startRun({ top: -100, windowHeight: 860, isTouchScreen: true, keysAreShown: false }), null, "Hidden");
    assert.equal(startRun({ top: -100, windowHeight: 760, isTouchScreen: true }), null, "Too high");
    assert.equal(startRun({ top: -150, windowHeight: 340, isTouchScreen: true }), null, "A phone on its side");
});

test("a second start on a touch screen leaves the page where the first one put it", () => {
    // In 767.2 px the rows and the keys have 0.1 px to spare above and below, which is less than the browser rounds by.
    for (const windowHeight of [860, 780, 767.2]) {
        const { panelTop } = startRun({ top: -100, windowHeight, isTouchScreen: true });
        for (const rounding of [-0.5, 0, 0.5]) {
            assert.equal(startRun({ top: panelTop + rounding, windowHeight, isTouchScreen: true }), null, `${rounding} px off in ${windowHeight} px`);
        }
    }
});

test("a start jumps to the staff for people who asked for less motion", () => {
    assert.equal(startRun({ top: -1200, windowHeight: 780, reducesMotion: true }).behavior, "instant");
});
