import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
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
    const options = pianoOptions(page);
    await options.tap();
    const sustain = page.getByRole("checkbox", { name: "Sustain", exact: true });
    await sustain.locator("..").tap();
    await page.waitForFunction(() => document.querySelector("#piano-sustain")?.getAttribute("aria-description") === "Pedal down");
    await page.locator('[data-pitch="C4"]').scrollIntoViewIfNeeded();
    await touch("touchStart", await at(page, "C4"));
    await touch("touchEnd");
    await checkLook(page, "C4", "plainWhite", "while it sounds under the virtual pedal");
    assert.equal(await page.evaluate(async () => (await import("/js/audio.js")).getActiveNoteCount()), 1);
    await sustain.locator("..").tap();
    await checkNothingSounds(page, "after lifting the virtual pedal");
    await options.click();
    await page.locator('[data-pitch="C4"]').scrollIntoViewIfNeeded();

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

    await options.click();
    await sustain.check();
    await page.waitForFunction(() => document.querySelector("#piano-sustain")?.getAttribute("aria-description") === "Pedal down");
    await options.click();
    await page.locator('[data-pitch="C4"]').scrollIntoViewIfNeeded();
    await touch("touchStart", await at(page, "C4"));
    await checkLook(page, "C4", "pressed", "before the piano is hidden");
    await page.locator(".piano-keyboard-card .panel-hide-button").evaluate(button => button.click());
    await page.locator(".piano-keyboard-card").waitFor({ state: "detached" });
    await checkNothingSounds(page, "once the piano is hidden while a finger holds a key");
    await touch("touchEnd");
};

const pianoOptions = page => page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true });

const checkKeyColors = async page => {
    const options = pianoOptions(page);
    const readTints = () => page.evaluate(async () => {
        const { pianoPitchClassColors } = await import("/js/pitch-class-colors.js");
        const paint = document.createElement("canvas").getContext("2d", { willReadFrequently: true });
        const toRgb = color => {
            paint.fillStyle = color;
            paint.clearRect(0, 0, 1, 1);
            paint.fillRect(0, 0, 1, 1);
            return [...paint.getImageData(0, 0, 1, 1).data];
        };
        const luminance = rgb => {
            const [r, g, b] = rgb.slice(0, 3).map(channel => {
                const value = channel / 255;
                return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
            });
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        };
        return [...document.querySelectorAll(".piano-key")].map(key => {
            const isBlack = key.classList.contains("piano-key-black");
            const [fill, expectedLabel] = pianoPitchClassColors[key.dataset.midi % 12];
            const background = getComputedStyle(key).backgroundImage;
            const tint = toRgb(background.match(/^linear-gradient\((.+?\)) 0px/)[1]);
            const label = toRgb(getComputedStyle(key.querySelector(".piano-key-label")).color);
            const foreground = luminance(label);
            // Check contrast at every stop of the key's underlying side gradient, after compositing the tint.
            const stops = background.split("linear-gradient(90deg, ")[1].match(/rgb\([^)]+\)/g);
            const contrast = Math.min(...stops.map(stop => {
                const alpha = tint[3] / 255;
                const blended = toRgb(stop).map((channel, i) => tint[i] * alpha + channel * (1 - alpha));
                const light = luminance(blended);
                return (Math.max(foreground, light) + 0.05) / (Math.min(foreground, light) + 0.05);
            }));
            return { pitch: key.dataset.pitch, isBlack, tint, fill: toRgb(fill), label, expectedLabel: toRgb(expectedLabel), contrast };
        });
    });
    const checkPlainColors = async () => {
        for (const { pitch, isBlack, tint, label } of await readTints()) {
            assert.equal(tint[3], 0, `${pitch} is plain without the color option.`);
            assert.deepEqual(label, isBlack ? [255, 255, 255, 255] : [32, 23, 45, 255], `${pitch} has its plain label.`);
        }
    };
    const labelOf = pitch => page.locator(`[data-pitch="${pitch}"] .piano-key-label`).evaluate(label => getComputedStyle(label).color);

    await options.click();
    await page.getByRole("combobox", { name: "Show note names" }).click();
    await page.getByRole("option", { name: "All notes", exact: true }).click();
    await options.click();
    await checkPlainColors();

    await options.click();
    await page.getByRole("checkbox", { name: "Color keys by note", exact: true }).check();
    await options.click();
    const tints = await readTints();
    assert.equal(tints.length, 88);
    for (const { pitch, tint, fill, label, expectedLabel, contrast } of tints) {
        assert.ok(tint[3] >= 249 && tint[3] < 255, `${pitch} has its saturated 98% tint: ${tint}.`);
        assert.ok(tint.slice(0, 3).every((channel, index) => Math.abs(channel - fill[index]) <= 2),
            `${pitch} has its high-contrast pitch-class color: ${tint} for ${fill}.`);
        assert.deepEqual(label, expectedLabel, `${pitch} has its complementary label color.`);
        assert.ok(contrast >= 4.5, `${pitch} label contrast is ${contrast.toFixed(2)}:1.`);
    }

    // The other looks stay as they are without the colors.
    await page.evaluate(() => [60, 61].forEach(note => window.pressMidiKey(true, note)));
    await checkLook(page, "C4", "pressed", "with the colors on");
    await checkLook(page, "C#4", "pressed", "with the colors on");
    assert.equal(await labelOf("C4"), "rgb(255, 255, 255)");
    await page.evaluate(() => [60, 61].forEach(note => window.pressMidiKey(false, note)));
    await page.locator(".piano-key").evaluateAll(keys => keys
        .filter(key => ["C4", "C#4"].includes(key.dataset.pitch))
        .forEach(key => key.classList.add("piano-key-next")));
    await checkLook(page, "C4", "nextWhite", "with the colors on");
    await checkLook(page, "C#4", "nextBlack", "with the colors on");
    assert.equal(await labelOf("C4"), "rgb(32, 23, 45)", "A next-key hint takes its usual dark label even on red C.");
    await page.evaluate(() => [60, 61].forEach(note => window.pressMidiKey(true, note)));
    await checkLook(page, "C4", "pressed", "as the next key");
    await checkLook(page, "C#4", "pressed", "as the next key");
    await page.evaluate(() => [60, 61].forEach(note => window.pressMidiKey(false, note)));
    await page.locator(".piano-key-next").evaluateAll(keys => keys.forEach(key => key.classList.remove("piano-key-next")));
    if (await page.evaluate(() => matchMedia("(hover: hover)").matches)) {
        await moveTo(page, "F4");
        await checkLook(page, "F4", "hovered", "with the colors on");
        assert.equal(await labelOf("F4"), "rgb(255, 255, 255)", "Hover takes its usual light label.");
    }
    await options.click();
    await page.getByRole("checkbox", { name: "Color keys by note", exact: true }).uncheck();
    await options.click();
    await checkPlainColors();
};

// Wider keys are as high as before and keep the look of the piano. A finger still gets to every one of them.
const checkKeyWidth = async (page, devTools) => {
    const chooseWidth = async name => {
        await page.getByRole("radiogroup", { name: "Key width" }).getByRole("radio", { name, exact: true }).locator("..").click();
        await page.waitForTimeout(200);
    };
    const measure = () => page.evaluate(() => {
        const box = pitch => document.querySelector(`[data-pitch="${pitch}"]`).getBoundingClientRect();
        const [c, cSharp, d] = ["C4", "C#4", "D4"].map(box);
        const card = document.querySelector(".full-piano-keyboard-scroll").getBoundingClientRect();
        return {
            white: c.width, height: c.height, black: cSharp.width / c.width, blackHeight: cSharp.height,
            // Where the black key stands on the line between the two white ones, in white keys.
            offset: ((cSharp.left + cSharp.right) / 2 - (c.right + d.left) / 2) / c.width,
            // The place of middle C in the card, in px from the card's middle.
            middle: (c.left + c.right) / 2 - (card.left + card.right) / 2,
            overflow: document.documentElement.scrollWidth - innerWidth,
        };
    });
    const isClose = (first, second, most) => Math.abs(first - second) <= most;
    const card = page.locator(".full-piano-keyboard-scroll");
    const arrow = name => page.getByRole("button", { name, exact: true });
    const settled = () => page.waitForTimeout(700);

    const isTouch = await page.evaluate(() => matchMedia("(pointer: coarse)").matches);
    await pianoOptions(page).click();
    assert.equal(await page.getByRole("radio", { name: "1×", exact: true }).isChecked(), true, "The keys start at the width they always had.");
    const normal = await measure();
    for (const [name, factor] of [["1.5×", 1.5], ["2×", 2], ["2.5×", 2.5]]) {
        await chooseWidth(name);
        const wide = await measure();
        const at = `at ${name}: ${JSON.stringify({ normal, wide })}`;
        assert.ok(isClose(wide.white / normal.white, factor, 0.02), `The keys are ${factor} times as wide ${at}`);
        assert.ok(wide.height === normal.height && wide.blackHeight === normal.blackHeight, `The keys are as high as before ${at}`);
        assert.ok(isClose(wide.black, normal.black, 0.02) && isClose(wide.offset, normal.offset, 0.02), `The black keys stand where they did ${at}`);
        assert.ok(isClose(wide.middle, 0, wide.white / 2), `Middle C stays in the middle ${at}`);
        assert.ok(wide.overflow <= 0, `The page is not wider than the window ${at}`);
    }
    if (isTouch) {
        assert.ok((await measure()).white >= 44, "The widest keys are full touch targets.");
    }

    // The arrows go from end to end, and each key is whole in the card at one of the stops.
    const whole = new Set();
    const readWhole = async () => (await card.evaluate(card => {
        const { left, right } = card.getBoundingClientRect();
        return [...card.querySelectorAll(".piano-key")].filter(key => {
            const box = key.getBoundingClientRect();
            return box.left >= left - 1 && box.right <= right + 1;
        }).map(key => key.dataset.pitch);
    })).forEach(pitch => whole.add(pitch));
    const press = async name => {
        await (isTouch ? arrow(name).tap() : arrow(name).click());
        await settled();
    };
    for (let count = 0; count < 20 && await arrow("Lower keys").getAttribute("aria-disabled") !== "true"; count++) {
        await press("Lower keys");
    }
    await readWhole();
    for (let count = 0; count < 20 && await arrow("Higher keys").getAttribute("aria-disabled") !== "true"; count++) {
        await press("Higher keys");
        await readWhole();
    }
    assert.equal(whole.size, 88, `The arrows bring every key into view: ${[...whole]}`);

    // A place at the end holds through narrower keys and back.
    const last = page.locator(".piano-key-range").filter({ visible: true });
    const end = await last.innerText();
    assert.match(end, /–C8$/);
    await chooseWidth("1×");
    await settled();
    await chooseWidth("2.5×");
    await settled();
    assert.equal(await last.innerText(), end, "The piano comes back to where the learner had it.");

    // Every key plays at its new place.
    const key = page.locator('[data-pitch="B7"]');
    if (isTouch) {
        // On its side a phone shows the options or the keys, not both.
        await card.evaluate(keys => keys.scrollIntoView({ behavior: "instant", block: "center" }));
        const { x, y, width, height } = await key.boundingBox();
        await devTools.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x: x + 4, y: y + height - 8 }] });
        await checkLook(page, "B7", "pressed", "near the left edge of a wide key");
        await devTools.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: [{ x: x + width - 4, y: y + height - 8 }] });
        await checkLook(page, "B7", "pressed", "near the right edge of a wide key");
        await devTools.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
        await checkNothingSounds(page, "after the wide key");
    }

    // The width goes with the piano, also with the options closed, folded, hidden and after a reload.
    const { white } = await measure();
    await pianoOptions(page).click();
    assert.equal((await measure()).white, white, "The keys stay wide once the options are closed.");
    const pianoCard = page.locator(".piano-keyboard-card");
    for (const isOpen of [false, true]) {
        await pianoCard.evaluate((element, isOpen) => { element.open = isOpen; }, isOpen);
        await settled();
    }
    assert.equal((await measure()).white, white, "The keys stay wide once the panel was folded.");
    assert.equal(await last.innerText(), end, "Folding the panel does not move the piano.");
    await page.reload();
    await page.waitForFunction(
        () => document.querySelector("#audio-controls-popover .button-primary")?.disabled === true, null, { timeout: 90000 });
    await card.waitFor();
    await page.waitForTimeout(300);
    const reloaded = await measure();
    assert.equal(reloaded.white, white, "The next visit has the same width.");
    assert.ok(isClose(reloaded.middle, 0, white / 2), `The next visit starts around middle C: ${JSON.stringify(reloaded)}`);
};

try {
    await inPage({ viewport: { width: 1400, height: 900 } }, checkMouse);
    await inPage({ viewport: { width: 764, height: 360 }, ...touchScreen }, checkTouch);
    await inPage({ viewport: { width: 1400, height: 900 } }, checkKeyColors);
    await inPage({ viewport: { width: 360, height: 740 }, ...touchScreen }, checkKeyColors);
    await inPage({ viewport: { width: 1400, height: 900 } }, checkKeyWidth);
    await inPage({ viewport: { width: 360, height: 740 }, ...touchScreen }, checkKeyWidth);
    await inPage({ viewport: { width: 764, height: 360 }, ...touchScreen }, checkKeyWidth);
    console.log("88-key piano checks passed.");
} finally {
    await browser.close();
}
