import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const touchScreen = { isMobile: true, hasTouch: true, deviceScaleFactor: 3 };
const looks = {
    hovered: "rgb(70, 50, 100)",
    pressed: "rgb(139, 92, 246)",
    nextWhite: "rgb(251, 200, 109)",
    nextBlack: "rgb(217, 119, 6)",
    plainWhite: "rgb(222, 209, 235)",
    plainBlack: "rgb(37, 28, 66)",
};

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const inPage = async (options, check) => {
    const context = await browser.newContext({ ...options, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        window.pressMidiKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        window.startedNotes = 0;
        const start = AudioBufferSourceNode.prototype.start;
        AudioBufferSourceNode.prototype.start = function (...args) {
            window.startedNotes++;
            return start.apply(this, args);
        };
    });
    const page = await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(url);
    await page.waitForFunction(
        () => document.querySelector("#audio-controls-popover .button-primary")?.disabled === true, null, { timeout: 90000 });
    await page.locator(".full-piano-keyboard").evaluate(keys => keys.scrollIntoView({ behavior: "instant", block: "center" }));
    await page.waitForTimeout(300);
    try {
        await check(page, await context.newCDPSession(page));
        assert.deepEqual(errors, []);
    } finally {
        await context.close();
    }
};

const at = async (page, pitch) => {
    const { x, y, width, height } = await page.locator(`[data-pitch="${pitch}"]`).boundingBox();
    return { x: x + width / 2, y: y + height * 0.85 };
};
const moveTo = async (page, pitch, right = 0) => {
    const { x, y } = await at(page, pitch);
    await page.mouse.move(x + right, y);
};
const checkLook = async (page, pitch, look, when) => {
    await page.waitForTimeout(150);
    const drawn = await page.locator(`[data-pitch="${pitch}"]`).evaluate(key => {
        const { backgroundImage, backgroundColor } = getComputedStyle(key);
        return `${backgroundImage} ${backgroundColor}`;
    });
    assert.ok(drawn.includes(looks[look]), `${pitch} is ${look} ${when}: ${drawn}`);
};
const checkNothingSounds = async (page, when) => {
    await page.waitForTimeout(150);
    assert.equal(await page.evaluate(async () => (await import("/js/audio.js")).getActiveNoteCount()), 0, `Nothing sounds ${when}.`);
    assert.equal(await page.locator(".piano-key-active").count(), 0, `No key is pressed ${when}.`);
};

const checkMouse = async page => {
    for (const [first, second, plain] of [["C4", "D4", "plainWhite"], ["C#4", "D#4", "plainBlack"]]) {
        await moveTo(page, first);
        await checkLook(page, first, "hovered", "under the mouse");
        await page.mouse.down();
        await checkLook(page, first, "pressed", "as soon as it is pressed");
        await moveTo(page, first, 2);
        await checkLook(page, first, "pressed", "while the mouse moves on it");
        await moveTo(page, second);
        await checkLook(page, first, plain, "once the mouse has slid off it");
        await checkLook(page, second, "pressed", "once the mouse has slid onto it");
        await page.mouse.up();
        await checkLook(page, second, "hovered", "after its release");
    }

    await moveTo(page, "E4");
    await page.evaluate(() => window.pressMidiKey(true, 64));
    await checkLook(page, "E4", "pressed", "played on a MIDI piano, also under the mouse");
    await page.evaluate(() => window.pressMidiKey(false, 64));
    await checkNothingSounds(page, "after the MIDI key");

    await page.mouse.down({ button: "right" });
    await checkNothingSounds(page, "with the right button down");
    await page.mouse.up({ button: "right" });

    // The page never hears of this release.
    await page.evaluate(() => {
        for (const name of ["pointerup", "lostpointercapture"]) {
            window.addEventListener(name, event => event.stopImmediatePropagation(), { capture: true, once: true });
        }
    });
    await page.mouse.down();
    await page.mouse.up();
    await moveTo(page, "G4");
    await checkNothingSounds(page, "once the mouse comes back without its button");
};

const checkTouch = async (page, devTools) => {
    const touch = (type, ...touchPoints) => devTools.send("Input.dispatchTouchEvent", { type, touchPoints });
    const c4 = await at(page, "C4");
    for (let tap = 0; tap < 2; tap++) {
        await touch("touchStart", c4);
        await checkLook(page, "C4", "pressed", "under a finger");
        await touch("touchEnd");
        await checkLook(page, "C4", "plainWhite", "after a tap");
    }

    // Faster than the browser hands out moves: a fifth of a second for two octaves, a move every 8 ms.
    const [from, to] = [await at(page, "C3"), await at(page, "C5")];
    await page.evaluate(() => { window.startedNotes = 0; });
    await touch("touchStart", from);
    const moves = [];
    for (let move = 1; move <= 24; move++) {
        moves.push(touch("touchMove", { x: from.x + (to.x - from.x) * move / 24, y: from.y }));
        await page.waitForTimeout(8);
    }
    await Promise.all(moves);
    await touch("touchEnd");
    await checkNothingSounds(page, "after a slide");
    assert.equal(await page.evaluate(() => window.startedNotes), 15, "A fast slide plays every white key on its way.");

    await touch("touchStart", c4);
    await checkLook(page, "C4", "pressed", "before the piano is hidden");
    await page.locator(".piano-keyboard-card .panel-hide-button").evaluate(button => button.click());
    await page.locator(".piano-keyboard-card").waitFor({ state: "detached" });
    await checkNothingSounds(page, "once the piano is hidden while a finger holds a key");
    await touch("touchEnd");
};

const checkKeyColors = async page => {
    const options = page.locator(".piano-keyboard-card").getByRole("button", { name: "Key options" });
    const readTints = () => page.evaluate(async () => {
        const { darkPitchClassColors, lightPitchClassColors } = await import("/js/pitch-class-colors.js");
        const paint = document.createElement("canvas").getContext("2d", { willReadFrequently: true });
        const toRgb = color => {
            paint.fillStyle = color;
            paint.clearRect(0, 0, 1, 1);
            paint.fillRect(0, 0, 1, 1);
            return [...paint.getImageData(0, 0, 1, 1).data];
        };
        return [...document.querySelectorAll(".piano-key")].map(key => {
            const isBlack = key.classList.contains("piano-key-black");
            const [fill] = (isBlack ? darkPitchClassColors : lightPitchClassColors)[key.dataset.midi % 12];
            const tint = getComputedStyle(key).backgroundImage.match(/^linear-gradient\((.+?\)) 0px/)[1];
            return { pitch: key.dataset.pitch, tint: toRgb(tint), fill: toRgb(fill) };
        });
    });
    assert.ok((await readTints()).every(({ tint }) => tint[3] === 0), "The keys are plain until the learner turns their colors on.");

    await options.click();
    await page.getByRole("checkbox", { name: "Color keys by note", exact: true }).check();
    await options.click();
    const tints = await readTints();
    assert.equal(tints.length, 88);
    for (const { pitch, tint, fill } of tints) {
        assert.ok(tint[3] > 100 && tint[3] < 160, `${pitch} is tinted, not painted over: ${tint}.`);
        assert.ok(tint.slice(0, 3).every((channel, index) => Math.abs(channel - fill[index]) <= 2),
            `${pitch} has the color of its note length bar on the staff: ${tint} for ${fill}.`);
    }

    // The other looks stay as they are without the colors.
    await page.evaluate(() => [62, 63].forEach(note => window.pressMidiKey(true, note)));
    await checkLook(page, "D4", "pressed", "with the colors on");
    await checkLook(page, "D#4", "pressed", "with the colors on");
    await page.evaluate(() => [62, 63].forEach(note => window.pressMidiKey(false, note)));
    await page.locator(".piano-key").evaluateAll(keys => keys
        .filter(key => ["D4", "D#4"].includes(key.dataset.pitch))
        .forEach(key => key.classList.add("piano-key-next")));
    await checkLook(page, "D4", "nextWhite", "with the colors on");
    await checkLook(page, "D#4", "nextBlack", "with the colors on");
    await page.evaluate(() => [62, 63].forEach(note => window.pressMidiKey(true, note)));
    await checkLook(page, "D4", "pressed", "as the next key");
    await checkLook(page, "D#4", "pressed", "as the next key");
    await page.evaluate(() => [62, 63].forEach(note => window.pressMidiKey(false, note)));
    if (await page.evaluate(() => matchMedia("(hover: hover)").matches)) {
        await moveTo(page, "F4");
        await checkLook(page, "F4", "hovered", "with the colors on");
    }
};

try {
    await inPage({ viewport: { width: 1400, height: 900 } }, checkMouse);
    await inPage({ viewport: { width: 764, height: 360 }, ...touchScreen }, checkTouch);
    await inPage({ viewport: { width: 1400, height: 900 } }, checkKeyColors);
    await inPage({ viewport: { width: 360, height: 740 }, ...touchScreen }, checkKeyColors);
    console.log("88-key piano checks passed.");
} finally {
    await browser.close();
}
