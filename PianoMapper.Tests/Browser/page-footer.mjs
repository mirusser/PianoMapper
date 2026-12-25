import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true };
const windows = [[360, 780, touch], [764, 340, touch], [1400, 900], [2560, 1300]];
const panels = ["ImportedScore", "LoadedScore", "FreePlay", "Notation", "TimingAndMetronome", "PianoKeyboard",
    "NoteReadingExercise", "Progress", "Waveform", "FrequencySpectrum", "NotationHelp", "DeviceStorage"];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const open = async ([width, height, options], isShown, more) => {
    const context = await browser.newContext({ ...options, ...more, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(choices => {
        Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" });
        localStorage.setItem("pianomapper-panel-visibility-v1", choices);
    }, JSON.stringify(Object.fromEntries(panels.map(panel => [panel, isShown]))));
    const page = await context.newPage();
    await page.goto(url);
    await page.locator(".page-footer").waitFor({ timeout: 60000 });
    if (isShown) {
        // These two fill up after the page is drawn, which makes it longer.
        await page.locator(".saved-score-row").first().waitFor();
        await page.locator("h3.progress-title").waitFor();
    }
    return page;
};
const scrollToEnd = page => page.evaluate(() => scrollTo({ top: document.documentElement.scrollHeight, behavior: "instant" }));
const backToTop = page => page.getByRole("contentinfo").getByRole("button", { name: "Back to top" });
// Every place that the page passes from the next click on.
const watchScroll = page => page.evaluate(() => {
    addEventListener("click", () => {
        window.passed = [];
        addEventListener("scroll", () => window.passed.push(scrollY));
    }, { capture: true, once: true });
});
const atTop = page => page.waitForFunction(() => scrollY === 0, undefined, { timeout: 5000 });

// The footer's place, with every panel shown and with only Audio and the grand staff.
const checkPlace = async (size, isShown) => {
    const [width, height] = size;
    const at = `at ${width} x ${height} with ${isShown ? "every panel" : "only Audio and the staff"}`;
    const page = await open(size, isShown);
    await scrollToEnd(page);
    const { footer, button, staff, last, style, overflow } = await page.evaluate(() => {
        const box = element => {
            const { left, right, top, bottom, height } = element.getBoundingClientRect();
            return { left, right, top, bottom, height };
        };
        const footer = document.querySelector(".page-footer");
        const { borderWidth, borderRadius, boxShadow } = getComputedStyle(footer);
        const cards = [...document.querySelectorAll("details.control-card, .visualization-panel, .visualization-help")]
            .filter(card => card.checkVisibility()).map(box);
        return {
            footer: box(footer), button: box(footer.querySelector("button")), staff: box(footer.querySelector(".footer-staff")),
            last: cards.reduce((lowest, card) => card.bottom > lowest.bottom ? card : lowest),
            style: { borderWidth, borderRadius, boxShadow },
            overflow: document.documentElement.scrollWidth - innerWidth,
        };
    });
    assert.ok(Math.abs(footer.height - height * 0.75) < 1, `The footer is 75% of the window ${at}: ${footer.height}`);
    assert.ok(Math.abs(footer.bottom - height) < 1, `The page ends with the footer ${at}: ${footer.bottom}`);
    assert.deepEqual([footer.left, footer.right], [0, width], `The footer is as wide as the page ${at}.`);
    assert.deepEqual(style, { borderWidth: "0px", borderRadius: "0px", boxShadow: "none" }, "The footer is not a card.");
    assert.ok(Math.abs((button.left + button.right) / 2 - width / 2) < 0.5, `Back to top is centred ${at}: ${button.left} to ${button.right}`);
    assert.ok(button.height >= 44, `Back to top is tall enough for a finger ${at}.`);
    assert.ok(staff.top >= footer.top && staff.bottom < button.top && staff.left === 0, `The staff stands above Back to top ${at}.`);
    assert.ok(overflow <= 0, `The footer does not widen the page ${at}.`);
    assert.ok(last.bottom <= height / 4 + 1, `The last panel ends in the window's top quarter at the page's end ${at}: ${last.bottom}`);
    if (isShown) {
        const off = await page.evaluate(({ middle }) => {
            const before = scrollY;
            const target = middle - innerHeight / 2;
            scrollBy({ top: target, behavior: "instant" });
            return target - (scrollY - before);
        }, { middle: (last.top + last.bottom) / 2 });
        assert.ok(Math.abs(off) <= 1, `The last panel can stand in the middle of the window ${at}: ${off} px off.`);
    }
    await page.context().close();
};

// The mouse, a finger or the keyboard on Back to top.
const checkScroll = async () => {
    const page = await open([1400, 900], true);
    await scrollToEnd(page);
    await watchScroll(page);
    await backToTop(page).click();
    await atTop(page);
    assert.ok(await page.evaluate(() => window.passed.length) > 5, "Back to top scrolls smoothly.");
    assert.equal(await page.evaluate(() => document.activeElement === document.body), true, "A click leaves the focus where it was.");

    // The last control before the footer, then Tab.
    await scrollToEnd(page);
    await backToTop(page).focus();
    await page.keyboard.press("Shift+Tab");
    await page.keyboard.press("Tab");
    const ring = await backToTop(page).evaluate(button => {
        const { outlineStyle, outlineWidth, outlineColor } = getComputedStyle(button);
        return [document.activeElement === button, outlineStyle, outlineWidth, outlineColor];
    });
    assert.deepEqual(ring, [true, "solid", "3px", "rgb(251, 200, 109)"], "The keyboard reaches Back to top, with the amber ring.");
    await page.keyboard.press("Enter");
    await atTop(page);
    const focused = await page.evaluate(() => {
        const { top, bottom } = document.activeElement.getBoundingClientRect();
        return { name: document.activeElement.getAttribute("aria-label"), isInView: top >= 0 && bottom <= innerHeight, ring: document.activeElement.matches(":focus-visible") };
    });
    assert.deepEqual(focused, { name: "Panels", isInView: true, ring: true }, "The keyboard focus goes to the top with the page.");
    await page.context().close();

    const still = await open([1400, 900], true, { reducedMotion: "reduce" });
    await scrollToEnd(still);
    await watchScroll(still);
    await backToTop(still).click();
    await atTop(still);
    assert.deepEqual(await still.evaluate(() => window.passed), [0], "Back to top jumps for people who asked for less motion.");
    await still.context().close();
};

// A press on the footer while a timed run plays: the run goes on, because the play surface keeps the focus.
const checkRunGoesOn = async size => {
    const page = await open(size, true);
    const at = `at ${size[0]} px`;
    const press = (x, y) => size[2] ? page.touchscreen.tap(x, y) : page.mouse.click(x, y);
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    await page.getByRole("button", { name: "Enable audio" }).click();
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    await page.getByRole("button", { name: "Start practice" }).click();
    await page.locator(".run-bar-progress", { hasText: "Count-in" }).waitFor();
    await page.evaluate(() => {
        window.focusedBefore = document.activeElement;
        window.focusLosses = 0;
        document.querySelector(".play-surface").addEventListener("focusout", () => window.focusLosses++);
    });
    assert.equal(await page.evaluate(() => document.querySelector(".play-surface").contains(document.activeElement)), true);

    const checkRun = async what => {
        // The abort of a run takes a moment to show.
        await page.waitForTimeout(400);
        assert.deepEqual(await page.evaluate(() => [document.activeElement === window.focusedBefore, window.focusLosses]), [true, 0],
            `${what} does not move the focus ${at}.`);
        assert.equal(await page.getByRole("button", { name: "End practice" }).count(), 1, `${what} does not stop the run ${at}.`);
    };
    await scrollToEnd(page);
    await press(size[0] / 2, size[1] / 2);
    await checkRun("A press on the empty footer");
    const staff = await page.locator(".footer-staff").boundingBox();
    await press(staff.x + staff.width * 0.8, staff.y + staff.height / 2);
    await checkRun("A press on the footer's staff");
    const button = await backToTop(page).boundingBox();
    await press(button.x + button.width / 2, button.y + button.height / 2);
    await atTop(page);
    await checkRun("Back to top");
    await page.context().close();
};

try {
    for (const size of windows) {
        await checkPlace(size, true);
        await checkPlace(size, false);
    }
    await checkScroll();
    await checkRunGoesOn(windows[0]);
    await checkRunGoesOn(windows[2]);
    console.log("The page's end is 75% of the window, brings the last panel to its middle, scrolls back to the top and leaves a timed run alone.");
} finally {
    await browser.close();
}
