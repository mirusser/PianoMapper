import assert from "node:assert/strict";
import test from "node:test";

import { scrollToTop } from "../../PianoMapper.Web/wwwroot/js/scroll-into-view.js";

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
