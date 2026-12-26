import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const pianoScript = "**/js/piano-keyboard-view.js";
const windows = [[360, 740], [764, 344], [1280, 720]];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    const context = await browser.newContext({
        viewport: { width: 360, height: 740 }, isMobile: true, hasTouch: true, ignoreHTTPSErrors: true, serviceWorkers: "block",
    });
    const page = await context.newPage();
    const bar = page.locator("#blazor-error-ui");
    // Without its functions the 88-key piano's script makes the component that calls it throw, and nothing catches that.
    await page.route(pianoScript, route => route.fulfill({ contentType: "text/javascript", body: "export {};" }));
    await page.goto(url, { waitUntil: "domcontentloaded" });
    assert.equal(await bar.isVisible(), false, "The bar stays away while the app loads.");

    await bar.waitFor({ timeout: 60000 });
    assert.equal(await bar.getAttribute("role"), "alert", "A screen reader announces the bar.");
    assert.equal((await bar.innerText()).replace(/\s+/g, " ").trim(), "Something went wrong. Reload");
    assert.equal(await bar.locator("svg:not([aria-hidden='true'])").count(), 0, "The drawings are hidden from screen readers.");
    for (const [width, height] of windows) {
        await page.setViewportSize({ width, height });
        const { sideways, outside, small } = await bar.evaluate((element, [width, height]) => {
            const boxes = [...element.querySelectorAll("div, span, button")].map(part => part.getBoundingClientRect());
            return {
                sideways: document.documentElement.scrollWidth - width,
                outside: boxes.filter(box => box.left < 0 || box.right > width || box.top < 0 || box.bottom > height).length,
                small: width < 768 && [...element.querySelectorAll("button")].some(button => button.offsetHeight < 44),
            };
        }, [width, height]);
        assert.deepEqual({ sideways, outside, small }, { sideways: 0, outside: 0, small: false }, `The bar fits at ${width} x ${height}.`);
    }

    const animatedParts = () => bar.evaluate(element =>
        [...element.querySelectorAll("*")].filter(part => getComputedStyle(part).animationName !== "none").length);
    assert.equal(await animatedParts(), 2, "The bar comes in and its note falls.");
    await page.emulateMedia({ reducedMotion: "reduce" });
    assert.equal(await animatedParts(), 0, "The bar stands still for people who asked for less motion.");

    await bar.getByRole("button", { name: "Close message" }).click();
    assert.equal(await bar.isVisible(), false, "× hides the bar.");

    // The same crash again, and this time the reload finds the script whole.
    await page.reload();
    await bar.waitFor({ timeout: 60000 });
    await page.unroute(pianoScript);
    await Promise.all([page.waitForEvent("load"), bar.getByRole("button", { name: "Reload" }).click()]);
    await page.locator("[data-midi='60']").waitFor({ timeout: 60000 });
    assert.equal(await bar.isVisible(), false, "Reload starts the app again, without the bar.");

    console.log("The crash bar shows only after a crash, fits phones and wide windows, closes and reloads the page.");
} finally {
    await browser.close();
}
