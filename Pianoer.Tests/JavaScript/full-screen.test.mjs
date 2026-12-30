import assert from "node:assert/strict";
import test from "node:test";

import { attach, detach } from "../../Pianoer.Web/wwwroot/js/full-screen.js";

// A page with the staff 120 px down the window, in a browser that takes the screen, refuses it or has no full screen for
// pages, as Safari on an iPhone.
async function withPage(browser, action) {
    const page = Object.assign(new EventTarget(), { fullscreenElement: null });
    const classes = new Set();
    const window = { panelTop: 120, scrolled: [] };
    const root = {
        classList: {
            toggle(name, isOn) {
                classes[isOn ? "add" : "delete"](name);
                // The panel leaves the page's flow, and coming back it can stand somewhere else.
                window.panelTop = isOn ? 0 : 900;
            },
        },
    };
    page.documentElement = root;
    const change = element => {
        page.fullscreenElement = element;
        page.dispatchEvent(new Event("fullscreenchange"));
    };
    if (browser !== "without full screen") {
        root.requestFullscreen = async () => {
            if (browser === "refusing") {
                throw new TypeError("Permissions check failed");
            }
            change(root);
        };
        page.exitFullscreen = async () => change(null);
    }

    // The learner last pressed something in another panel of the play surface, whose focus stops a run when it is lost.
    const attributes = new Set();
    const playSurface = Object.assign(new EventTarget(), {
        focus(options) {
            assert.deepEqual(options, { preventScroll: true });
            assert.equal(classes.size, 0, "The focus moves before its button is hidden.");
            page.activeElement = playSurface;
        },
        hasAttribute: name => attributes.has(name),
        toggleAttribute: (name, isOn) => attributes[isOn ? "add" : "delete"](name),
    });
    const isRingHidden = () => attributes.has("data-quiet-focus");
    page.activeElement = {};
    const button = new EventTarget();
    button.closest = () => ({
        closest: () => playSurface,
        contains: element => element === button,
        getBoundingClientRect: () => ({ top: window.panelTop }),
    });
    const reported = [];
    const reference = {
        invokeMethodAsync: async (name, isOn) => reported.push([name, isOn]),
    };
    const settle = () => new Promise(resolve => setImmediate(resolve));
    const press = async () => {
        button.dispatchEvent(new Event("click"));
        await settle();
    };
    const pressEscape = async ({ isUsed = false, isInDialog = false } = {}) => {
        const event = Object.assign(new Event("keydown", { cancelable: true }), { key: "Escape" });
        Object.defineProperty(event, "target", { value: { closest: () => (isInDialog ? {} : null) } });
        if (isUsed) {
            event.preventDefault();
        }
        page.dispatchEvent(event);
        await settle();
    };

    const originals = { document: globalThis.document, scrollBy: globalThis.scrollBy };
    Object.assign(globalThis, { document: page, scrollBy: options => window.scrolled.push(options) });
    try {
        attach(button, reference);
        await action({
            page, root, button, playSurface, isRingHidden, classes, window, reported, press, pressEscape,
            leaveByBrowser: () => change(null),
        });
    } finally {
        detach();
        Object.assign(globalThis, originals);
    }
}

for (const browser of ["taking the screen", "refusing", "without full screen"]) {
    test(`the button fills the screen or the window with the staff and gives it back, in a browser ${browser}`, () =>
        withPage(browser, async ({ page, root, classes, window, reported, press }) => {
            await press();
            assert.deepEqual([...classes], ["staff-full-screen"]);
            assert.equal(page.fullscreenElement, browser === "taking the screen" ? root : null);
            assert.deepEqual(window.scrolled, []);

            await press();
            assert.deepEqual([...classes], []);
            assert.equal(page.fullscreenElement, null);
            assert.deepEqual(window.scrolled, [{ top: 900 - 120, behavior: "instant" }], "The staff is back where it was.");
            assert.deepEqual(reported, [["HandleChanged", true], ["HandleChanged", false]]);
        }));
}

test("the play surface takes the focus from a panel that full screen hides, and leaves it on the button", async () => {
    await withPage("taking the screen", async ({ page, playSurface, press }) => {
        await press();
        assert.equal(page.activeElement, playSurface);
        await press();
        assert.equal(page.activeElement, playSurface);
    });
    await withPage("without full screen", async ({ page, button, press }) => {
        page.activeElement = button;
        await press();
        assert.equal(page.activeElement, button);
    });
});

// Browser/full-screen.mjs looks at the ring itself.
test("the play surface has no focus ring after full screen, whichever way out, until the focus leaves it", async () => {
    const waysOut = [
        ["taking the screen", page => page.press()],
        ["taking the screen", page => page.leaveByBrowser()],
        ["without full screen", page => page.press()],
        ["without full screen", page => page.pressEscape()],
    ];
    for (const [browser, leave] of waysOut) {
        await withPage(browser, async page => {
            await page.press();
            await leave(page);
            assert.equal(page.isRingHidden(), true);

            // The learner turns to another window and back.
            page.playSurface.dispatchEvent(new Event("blur"));
            assert.equal(page.isRingHidden(), true);

            page.page.activeElement = {};
            page.playSurface.dispatchEvent(new Event("blur"));
            assert.equal(page.isRingHidden(), false, "Tab brings the ring back.");
        });
    }

    await withPage("taking the screen", async ({ page, button, isRingHidden, press }) => {
        page.activeElement = button;
        await press();
        await press();
        assert.equal(isRingHidden(), false, "The focus is not on the play surface.");
    });
});

test("leaving full screen by the browser's own way gives the page back too", () =>
    withPage("taking the screen", async ({ classes, reported, press, leaveByBrowser }) => {
        await press();
        leaveByBrowser();

        assert.deepEqual([...classes], []);
        assert.deepEqual(reported, [["HandleChanged", true], ["HandleChanged", false]]);
    }));

test("Escape gives the page back where the staff fills only the window, unless something open takes it", () =>
    withPage("without full screen", async ({ classes, press, pressEscape }) => {
        await press();
        await pressEscape({ isInDialog: true });
        await pressEscape({ isUsed: true });
        assert.equal(classes.size, 1);

        await pressEscape();
        assert.equal(classes.size, 0);
    }));

test("a detached button leaves the page as it was", () =>
    withPage("without full screen", async ({ classes, press }) => {
        await press();
        detach();
        assert.deepEqual([...classes], []);

        await press();
        assert.equal(classes.size, 0);
    }));
