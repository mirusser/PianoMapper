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
    const noteMotion = startup.locator(".startup-note-motion");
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

        const motion = await note.evaluate(element => {
            const animation = element.parentElement.getAnimations()[0];
            animation.pause();
            const staff = element.closest(".startup-staff").getBoundingClientRect();
            const frame = time => {
                animation.currentTime = time;
                const box = element.getBoundingClientRect();
                return {
                    left: element.offsetLeft,
                    x: (box.left + box.right) / 2,
                    y: (box.top + box.bottom) / 2,
                    fits: document.documentElement.scrollWidth <= innerWidth && document.documentElement.scrollHeight <= innerHeight,
                };
            };
            const [start, middle, end, returnToStart] = [0, 750, 1500, 3000].map(frame);
            animation.play();
            return { staffLeft: staff.left, staffWidth: staff.width, start, middle, end, returnToStart,
                keyframes: animation.effect.getKeyframes() };
        });
        assert.ok(Math.abs(motion.start.x - (motion.staffLeft + 0.32 * motion.staffWidth)) < 1);
        assert.ok(Math.abs(motion.middle.x - (motion.staffLeft + 0.5 * motion.staffWidth)) < 1);
        assert.ok(Math.abs(motion.end.x - (motion.staffLeft + 0.68 * motion.staffWidth)) < 1);
        assert.ok(Math.abs(motion.returnToStart.x - motion.start.x) < 1);
        assert.ok([motion.start, motion.middle, motion.end, motion.returnToStart].every(frame => frame.fits),
            `The startup motion fits the viewport at ${width} × ${height}.`);
        assert.ok([motion.middle, motion.end, motion.returnToStart].every(frame => frame.y === motion.start.y));
        assert.ok([motion.middle, motion.end, motion.returnToStart].every(frame => frame.left === motion.start.left),
            `The startup animation never moves the note's layout box at ${width} × ${height}.`);
        assert.ok(motion.keyframes.every(keyframe => "transform" in keyframe && !("left" in keyframe)),
            "The startup animation can run on the compositor while Blazor initializes.");
    }
    await page.emulateMedia({ reducedMotion: "reduce" });
    assert.equal(await noteMotion.evaluate(element => getComputedStyle(element).animationName), "none");
    const centered = await note.evaluate(element => {
        const box = element.getBoundingClientRect();
        const staff = element.closest(".startup-staff").getBoundingClientRect();
        return Math.abs((box.left + box.right) / 2 - (staff.left + staff.right) / 2) < 1;
    });
    assert.ok(centered, "Reduced motion leaves the note centered on its staff.");
    await page.emulateMedia({ reducedMotion: "no-preference" });

    // The fallback still starts the app only once, then gives a failed startup its recovery message.
    await page.setViewportSize({ width: 320, height: 568 });
    await page.clock.fastForward(500);
    assert.equal(await page.evaluate(() => window.startCalls), 1);
    await page.clock.fastForward(15000);
    assert.match(await status.textContent(), /PianoER could not start.*reload this page/);
    assert.equal(await noteMotion.evaluate(element => getComputedStyle(element).animationName), "none");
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
    assert.equal(await withoutScript.locator(".startup-note-motion").evaluate(element => getComputedStyle(element).animationName), "none");
    await withoutScript.context().close();

    console.log("The startup staff fits desktop and mobile, animates without moving its layout box, honors reduced motion, and handles successful, failed and disabled startups.");
} finally {
    await browser.close();
}
