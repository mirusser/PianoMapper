import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const root = new URL("../../PianoMapper.Web/wwwroot/", import.meta.url);
const url = "http://pianoer.test/";
const files = {
    "/": ["index.html", "text/html"],
    "/css/app.css": ["css/app.css", "text/css"],
    "/js/start.js": ["js/start.js", "text/javascript"],
};

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const open = async (options = {}) => {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, ...options });
    await context.route(url + "**", async route => {
        const path = new URL(route.request().url()).pathname;
        const file = files[path];
        if (file) {
            await route.fulfill({ path: fileURLToPath(new URL(file[0], root)), contentType: file[1] });
        } else {
            // Hold the real startup HTML in place while exercising start.js and its timeout.
            const body = path === "/_framework/blazor.webassembly.js"
                ? "window.startCalls = 0; window.Blazor = { start: () => { window.startCalls++; } };"
                : "";
            await route.fulfill({ contentType: "text/javascript", body });
        }
    });
    const page = await context.newPage();
    if (options.javaScriptEnabled !== false) {
        await page.clock.install();
    }
    await page.goto(url);
    return page;
};

try {
    const page = await open();
    const startup = page.locator("#app-startup");
    const status = startup.getByRole("status");
    const note = startup.locator(".startup-note");
    assert.equal(await startup.count(), 1);
    assert.equal(await status.textContent(), "Loading…");
    assert.equal(await startup.locator(".startup-brand").textContent(), "PianoER");
    assert.equal(await startup.locator(".startup-staff > i").count(), 5);

    for (const [width, height] of [[1440, 900], [390, 844], [320, 568], [844, 390]]) {
        await page.setViewportSize({ width, height });
        const fits = await startup.evaluate(element => {
            const brand = element.querySelector(".startup-brand").getBoundingClientRect();
            const staff = element.querySelector(".startup-staff").getBoundingClientRect();
            const status = element.querySelector(".startup-status").getBoundingClientRect();
            return [brand, staff, status].every(box => box.left >= 0 && box.right <= innerWidth &&
                box.top >= 0 && box.bottom <= innerHeight && Math.abs((box.left + box.right) / 2 - innerWidth / 2) < 2) &&
                document.documentElement.scrollWidth <= innerWidth && document.documentElement.scrollHeight <= innerHeight;
        });
        assert.ok(fits, `The startup screen fits and centers its content at ${width} × ${height}.`);
    }

    const moves = await note.evaluate(element => {
        const animation = element.getAnimations()[0];
        animation.pause();
        animation.currentTime = 0;
        const start = element.getBoundingClientRect();
        animation.currentTime = 1500;
        const end = element.getBoundingClientRect();
        animation.play();
        return end.left > start.left && end.top === start.top;
    });
    assert.ok(moves, "The note travels horizontally across the staff.");
    await page.emulateMedia({ reducedMotion: "reduce" });
    assert.equal(await note.evaluate(element => getComputedStyle(element).animationName), "none");
    await page.emulateMedia({ reducedMotion: "no-preference" });

    // The fallback still starts the app only once, then gives a failed startup its recovery message.
    await page.setViewportSize({ width: 320, height: 568 });
    await page.clock.fastForward(500);
    assert.equal(await page.evaluate(() => window.startCalls), 1);
    await page.clock.fastForward(15000);
    assert.match(await status.textContent(), /PianoER could not start.*reload this page/);
    assert.equal(await note.evaluate(element => getComputedStyle(element).animationName), "none");
    const failure = await status.boundingBox();
    assert.ok(failure.x >= 0 && failure.x + failure.width <= 320 && failure.y + failure.height <= 568);
    await page.context().close();

    const loaded = await open();
    await loaded.clock.fastForward(500);
    await loaded.locator("#app").evaluate(element => { element.textContent = "Practice is ready"; });
    await loaded.clock.fastForward(15000);
    assert.equal(await loaded.locator("#app").textContent(), "Practice is ready");
    await loaded.context().close();

    const withoutScript = await open({ javaScriptEnabled: false, viewport: { width: 320, height: 568 } });
    const explanation = withoutScript.locator(".startup-noscript");
    assert.ok(await explanation.isVisible());
    assert.equal(await explanation.textContent(), "PianoER requires JavaScript and WebAssembly in this browser.");
    assert.equal(await withoutScript.locator("#app-startup .startup-status").first().isVisible(), false);
    assert.equal(await withoutScript.locator(".startup-note").evaluate(element => getComputedStyle(element).animationName), "none");
    await withoutScript.context().close();

    console.log("The startup staff fits desktop and mobile, animates, honors reduced motion, and handles successful, failed and disabled startups.");
} finally {
    await browser.close();
}
