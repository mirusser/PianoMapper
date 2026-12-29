import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const refusal = "Click or tap anywhere for audio.";
const sizes = [
    [1440, 900, {}],
    [360, 740, { isMobile: true, hasTouch: true, deviceScaleFactor: 3 }],
    [764, 360, { isMobile: true, hasTouch: true, deviceScaleFactor: 3 }],
];

// Playwright's evaluate, locators and screenshots count as user gestures, which let audio start. What this script reads from
// the page goes around them, so that only its clicks, taps and keys are gestures.
const open = async (autoplayPolicy, [width, height, options]) => {
    const browser = await chromium.launch({
        executablePath: process.env.CHROMIUM_EXECUTABLE,
        args: [`--autoplay-policy=${autoplayPolicy}`],
    });
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ FreePlay: true }));
        // A MIDI piano whose keys the script presses, connected in an earlier visit.
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        window.pressMidiKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        // The second resume attempt follows the autoplay timeout, even if the context stays suspended.
        window.audioResumeAttempts = 0;
        const resume = AudioContext.prototype.resume;
        AudioContext.prototype.resume = function () {
            window.audioResumeAttempts++;
            return resume.call(this);
        };
        window.shownNotices = [];
        new MutationObserver(() => {
            const text = document.querySelector(".status-chip [role=status]")?.textContent;
            if (text && text !== window.shownNotices.at(-1)) {
                window.shownNotices.push(text);
            }
        }).observe(document, { childList: true, subtree: true, characterData: true });
    });
    const page = await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    const devTools = await context.newCDPSession(page);
    const read = async (script, ...args) => {
        const { result, exceptionDetails } = await devTools.send("Runtime.evaluate", {
            expression: `(${script})(...${JSON.stringify(args)})`, awaitPromise: true, returnByValue: true, userGesture: false,
        });
        assert.equal(exceptionDetails, undefined, exceptionDetails?.exception?.description);
        return result.value;
    };
    const waitUntil = async (script, what) => {
        for (const end = Date.now() + 60000; Date.now() < end; await page.waitForTimeout(50)) {
            if (await read(script)) {
                return;
            }
        }
        assert.fail(`Timed out: ${what}`);
    };
    const press = async (selector, holdMilliseconds = 100) => {
        const [x, y] = await read(selector => {
            const element = document.querySelector(selector);
            element.closest("details:not([open])")?.setAttribute("open", "");
            element.scrollIntoView({ behavior: "instant", block: "center", inline: "center" });
            const { left, top, width, height } = element.getBoundingClientRect();
            return [left + width / 2, top + height * 0.8];
        }, selector);
        if (options.hasTouch) {
            await devTools.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x, y }] });
            await page.waitForTimeout(holdMilliseconds);
            await devTools.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
        } else {
            await page.mouse.click(x, y, { delay: holdMilliseconds });
        }
    };
    const pressMidiKey = async note => {
        await read(note => window.pressMidiKey(true, note), note);
        await page.waitForTimeout(100);
        await read(note => window.pressMidiKey(false, note), note);
    };
    await page.goto(url);
    return { browser, page, errors, read, waitUntil, press, pressMidiKey };
};

const isAudioOn = () => document.querySelector("#audio-controls-popover .button-primary")?.disabled === true;
const hasNotice = () => Boolean(document.querySelector(".status-chip [role=status]")?.textContent);
// Where the moving line stands across the upper row, in CSS pixels, and whether a key still looks pressed.
const readLine = () => {
    const [upper] = document.querySelectorAll(".score-playback-cursor");
    return upper.style.display === "block" ? new DOMMatrix(getComputedStyle(upper).transform).e : null;
};
const isKeyDown = () => document.querySelector(".piano-key-active") !== null;

// Sample a column in each row's clef area, away from the played notes. The pixels include the actual staff
// lines, so this catches a vertical translation as well as a canvas resize (including movement of the second row).
const readStaffGeometry = () => {
    const canvases = [...document.querySelectorAll(".score-canvas-layer canvas")];
    const top = canvases[0].getBoundingClientRect().top;
    return canvases.map(canvas => {
        const bounds = canvas.getBoundingClientRect();
        const column = canvas.getContext("2d").getImageData(Math.floor(canvas.width * 0.09), 0, 1, canvas.height).data;
        // Compare ink positions, allowing the anti-aliasing shades to differ after a canvas resize.
        const inkRows = [];
        for (let pixel = 0; pixel < canvas.height; pixel++) {
            if (column[pixel * 4] < 245) {
                inkRows.push(pixel);
            }
        }
        return { height: bounds.height, top: bounds.top - top, inkRows };
    });
};

const checkLineWaits = async ({ page, read }, start, when) => {
    for (let look = 0; look < 4; look++) {
        assert.equal(await read(readLine), start, `The line stands at the first beat ${when}.`);
        await page.waitForTimeout(250);
    }
};
// The line has just left the first beat: the time before the key does not count.
const checkLineRuns = async ({ page, read }, start, when) => {
    const early = await read(readLine);
    const staffWidth = await read(() => document.querySelector(".score-canvas-layer canvas").clientWidth);
    assert.ok(early > start && early < start + staffWidth * 0.2, `The line sets off from the first beat ${when}: ${early}.`);
    await page.waitForTimeout(500);
    assert.ok(await read(readLine) > early, `The line runs on ${when}.`);
};

for (const size of sizes) {
    const at = `at ${size[0]} px`;

    const allowed = await open("no-user-gesture-required", size);
    try {
        await allowed.waitUntil(isAudioOn, `audio starts by itself ${at}`);
        await allowed.page.waitForTimeout(1000);
        const start = await allowed.read(readLine);
        const initialGeometry = await allowed.read(readStaffGeometry);
        assert.equal(initialGeometry.length, 2);
        assert.ok(start > 0, `The line is on the staff ${at}.`);
        await checkLineWaits(allowed, start, `before the first key ${at}`);
        assert.deepEqual(await allowed.read(() => window.shownNotices), [], `Nothing to tell when audio starts by itself ${at}.`);

        await allowed.pressMidiKey(60);
        await checkLineRuns(allowed, start, `after a MIDI key ${at}`);

        await allowed.pressMidiKey(21);
        await allowed.pressMidiKey(122);
        await allowed.page.waitForTimeout(200);
        assert.ok((await allowed.read(readStaffGeometry))[0].height > initialGeometry[0].height,
            `The default staff grows for extreme notes ${at}.`);

        const staffView = allowed.page.getByRole("button", { name: "Staff view", exact: true });
        await staffView.click();
        const fixedHeight = allowed.page.getByRole("checkbox", { name: "Fixed staff height", exact: true });
        assert.equal(await fixedHeight.isChecked(), false, `Fixed staff height starts off ${at}.`);
        await fixedHeight.check();
        await staffView.click();
        await allowed.page.waitForTimeout(200);
        const fixedGeometry = await allowed.read(readStaffGeometry);
        assert.ok(fixedGeometry[0].height > initialGeometry[0].height, `The fixed staff reserves extra height ${at}.`);

        for (const note of [21, 108, 122]) {
            await allowed.pressMidiKey(note);
            await allowed.page.waitForTimeout(200);
            assert.deepEqual(await allowed.read(readStaffGeometry), fixedGeometry,
                `Both staff rows keep their height and line positions after MIDI note ${note} ${at}.`);
        }

        await allowed.press(".play-tools-card .button-row button");
        await allowed.page.waitForTimeout(300);
        await checkLineWaits(allowed, start, `after Clear notes ${at}`);
        assert.deepEqual(await allowed.read(readStaffGeometry), fixedGeometry, `Clearing notes keeps the reserved staff geometry ${at}.`);
        await staffView.click();
        await fixedHeight.uncheck();
        await staffView.click();
        await allowed.page.waitForTimeout(200);
        assert.deepEqual(await allowed.read(readStaffGeometry), initialGeometry, `Turning off fixed height restores the compact staff ${at}.`);
        await allowed.press("[data-pitch=E4]");
        await checkLineRuns(allowed, start, `after an on-screen key ${at}`);
        assert.deepEqual(allowed.errors, []);
    } finally {
        await allowed.browser.close();
    }

    const refused = await open("document-user-activation-required", size);
    try {
        await refused.waitUntil(() => window.audioResumeAttempts >= 2, `the browser refuses autoplay ${at}`);
        await refused.page.waitForTimeout(500);
        assert.equal(await refused.read(isAudioOn), false, `Audio waits for a gesture ${at}.`);
        assert.deepEqual(await refused.read(() => window.shownNotices), [], `Startup stays quiet ${at}.`);

        if (!size[2].hasTouch) {
            // A physical MIDI key cannot unlock the browser: only then is the hint needed.
            await refused.pressMidiKey(60);
            await refused.waitUntil(hasNotice, `a MIDI key prompts the learner to unlock audio ${at}`);
            assert.equal(await refused.read(isAudioOn), false, `A MIDI key does not start audio ${at}.`);
            assert.deepEqual(await refused.read(() => window.shownNotices), [refusal]);
        }

        await refused.press("[data-pitch=C4]");
        await refused.waitUntil(isAudioOn, `the first press on the piano starts audio ${at}`);
        await refused.page.waitForTimeout(400);
        assert.equal(await refused.read(hasNotice), false, `The notice goes once audio is on ${at}.`);
        assert.deepEqual(await refused.read(() => window.shownNotices), size[2].hasTouch ? [] : [refusal], `Only MIDI needs a hint ${at}.`);
        assert.ok(await refused.read(readLine) > 0, `The key that starts audio is played too ${at}.`);
        assert.equal(await refused.read(isKeyDown), false, `That key is released ${at}.`);
        assert.deepEqual(refused.errors, []);
    } finally {
        await refused.browser.close();
    }
}

console.log("Audio starts by itself or with the first press, and the free-play line waits for the first key, at every size.");
