import assert from "node:assert/strict";
import { createRequire } from "node:module";

// Staff size in Staff view: the rows it makes on the page and in full screen, notes that a finger still hits, and playback and
// practice that go on while it changes.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const sizes = [50, 75, 100, 125, 150];
const touch = { isMobile: true, hasTouch: true, deviceScaleFactor: 3 };
const phone = [360, 780, touch], phoneOnItsSide = [764, 360, touch], computer = [1440, 900];
// The heights that a row is laid out for (canvas.js).
const [lowestRow, highestRow] = [216, 304];
const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});

const open = async ([width, height, options]) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        window.pressMidiKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    });
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", error => page.errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    return page;
};
const close = async page => {
    assert.deepEqual(page.errors, []);
    await page.context().close();
};
const settle = page => page.evaluate(() => new Promise(resolve => setTimeout(resolve, 200)));
const openScore = async (page, index = 1) => {
    await page.locator(".saved-score-row").nth(index).click();
    await page.locator(".score-row-label").first().waitFor();
    await page.waitForTimeout(600);
};
const toggleStaffView = async page => {
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await settle(page);
};
const readSize = page => page.locator(".staff-size-value").innerText();
// With Staff view open.
const choose = async (page, size) => {
    for (;;) {
        const difference = sizes.indexOf(size) - sizes.indexOf(Number.parseInt(await readSize(page), 10));
        if (difference === 0) {
            await settle(page);
            return;
        }
        await page.getByRole("button", { name: difference < 0 ? "Smaller staff" : "Larger staff" }).click();
    }
};
const switchFullScreen = async page => {
    await page.locator(".full-screen-button").click();
    await settle(page);
};

const measure = page => page.evaluate(() => {
    const sheet = document.querySelector(".score-sheet");
    const stack = document.querySelector(".piano-canvas-stack");
    return {
        rows: [...document.querySelectorAll(".score-canvas-layer canvas")]
            .filter(canvas => canvas.checkVisibility({ visibilityProperty: true })).map(canvas => {
                const { width, height, bottom } = canvas.getBoundingClientRect();
                return { width, height, bottom, pixels: [canvas.width, canvas.height] };
            }),
        sheetBottom: sheet.getBoundingClientRect().bottom,
        sideways: stack.scrollWidth - stack.clientWidth,
    };
});
const checkSharp = ({ rows }, pixelRatio, where) => {
    for (const { width, height, pixels } of rows) {
        // A whole number of pixels, but for a width of the page that is not one itself.
        assert.equal(height, Math.floor(height), `${where}: ${height} px high`);
        assert.deepEqual(pixels, [Math.round(width * pixelRatio), Math.round(height * pixelRatio)], `${where}: sharp`);
    }
};

const checkRows = async screen => {
    const [width, height, options] = screen;
    const page = await open(screen);
    const pixelRatio = options?.deviceScaleFactor ?? 1;
    await toggleStaffView(page);
    assert.equal(await readSize(page), "100%", "A new page has the staff's own size.");
    for (const state of ["free play", "a score"]) {
        if (state === "a score") {
            await openScore(page);
        }
        await choose(page, 100);
        const own = (await measure(page)).rows[0].height;
        for (const size of sizes) {
            const where = `${width}x${height}, ${state} at ${size}%`;
            await choose(page, size);
            assert.equal(await page.getByRole("button", { name: "Smaller staff" }).isDisabled(), size === sizes[0]);
            assert.equal(await page.getByRole("button", { name: "Larger staff" }).isDisabled(), size === sizes.at(-1));
            const measured = await measure(page);
            assert.deepEqual(measured.rows.map(row => row.height), Array(2).fill(Math.floor(own * size / 100)), where);
            checkSharp(measured, pixelRatio, where);
            // An upright phone at half the size shows whole rows; larger ones move sideways, as the staff's own size does.
            assert.equal(measured.sideways > 1, width < 512 && size > 50, `${where}: ${measured.sideways} px beside the screen`);
        }

        for (const size of sizes) {
            const where = `${width}x${height}, ${state} at ${size}% in full screen`;
            await choose(page, size);
            await toggleStaffView(page);
            await switchFullScreen(page);
            const measured = await measure(page);
            checkSharp(measured, pixelRatio, where);
            assert.ok(measured.rows.every(row => row.bottom <= measured.sheetBottom + 0.5), `${where}: the rows are on the screen.`);
            // A phone on its side has room for both rows only at half the size, elsewhere up to the staff's own size.
            assert.equal(measured.rows.length, size === 50 || (height > 576 && size <= 100) ? 2 : 1, where);
            await switchFullScreen(page);
            await toggleStaffView(page);
        }
    }

    // The next visit has the size, also before Staff view is opened.
    await choose(page, 75);
    const chosen = await measure(page);
    await page.reload();
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await openScore(page);
    assert.deepEqual((await measure(page)).rows.map(row => row.pixels), chosen.rows.map(row => row.pixels), `${width}x${height}: remembered`);
    await toggleStaffView(page);
    assert.equal(await readSize(page), "75%");
    await close(page);
    console.log(`${width}x${height}: rows done`);
};

// Where the cursor is on the notation, whose margins are zoomed as well: 0 at the left end and 1 at the right end.
const readCursor = page => page.evaluate(([lowest, highest]) => {
    const cursor = [...document.querySelectorAll(".score-playback-cursor")].find(element => element.checkVisibility());
    if (!cursor) {
        return null;
    }
    const canvas = cursor.parentElement.querySelector("canvas").getBoundingClientRect();
    const zoom = canvas.height / Math.min(Math.max(canvas.height, lowest), highest);
    const box = cursor.getBoundingClientRect();
    return {
        x: (box.left + 1 - canvas.left - (18 * zoom)) / (canvas.width - (36 * zoom)),
        middle: (box.top + box.height / 2 - canvas.top) / canvas.height,
        pixel: 1 / canvas.width,
    };
}, [lowestRow, highestRow]);

const checkPlaybackAndPractice = async (screen, isFullScreen) => {
    const [width, height] = screen;
    const page = await open(screen);
    const where = `${width}x${height}${isFullScreen ? " in full screen" : ""}`;
    await openScore(page);
    if (isFullScreen) {
        await switchFullScreen(page);
    }
    await toggleStaffView(page);
    await choose(page, 50);
    await page.getByRole("button", { name: "Play score" }).click();
    await page.waitForTimeout(700);
    let last = await readCursor(page);
    for (const size of sizes.slice(1)) {
        await choose(page, size);
        const cursor = await readCursor(page);
        assert.ok(cursor.x > last.x, `${where}: the cursor goes on at ${size}%, from ${last.x} to ${cursor.x}.`);
        last = cursor;
    }
    assert.ok(await page.getByRole("button", { name: "Pause score" }).isVisible(), `${where}: playback goes on.`);

    // Paused, the cursor stays at its note at every size.
    await page.getByRole("button", { name: "Pause score" }).click();
    await page.getByRole("button", { name: "Resume score" }).waitFor();
    await settle(page);
    const paused = await readCursor(page);
    for (const size of sizes) {
        await choose(page, size);
        const cursor = await readCursor(page);
        assert.ok(Math.abs(cursor.x - paused.x) < cursor.pixel && Math.abs(cursor.middle - paused.middle) < 0.01,
            `${where}: the cursor stays in its place at ${size}%, ${JSON.stringify([paused, cursor])}`);
    }
    await page.getByRole("button", { name: "Stop score" }).click();

    await page.getByRole("button", { name: "Play along", exact: true }).first().click();
    await page.waitForFunction(() => /Count-in/.test(document.querySelector(".run-bar-readout").textContent));
    await page.waitForFunction(() => !/Count-in/.test(document.querySelector(".run-bar-readout").textContent));
    for (const size of [50, 100, 150]) {
        await choose(page, size);
        await page.evaluate(() => window.pressMidiKey(true, 61));
        await page.waitForTimeout(150);
        await page.evaluate(() => window.pressMidiKey(false, 61));
        assert.ok(await page.getByRole("button", { name: "End practice" }).first().isVisible(), `${where}: practice goes on at ${size}%.`);
    }
    assert.match(await page.locator(".run-bar-readout").innerText(), /Wrong\s+pitch/);
    await close(page);
    console.log(`${where}: playback and practice done`);
};

// The place of the ring round the chosen note, from what it changes in the picture.
const findNote = async (page, chooseNote) => {
    const read = () => page.locator(".score-canvas-layer canvas").first().evaluate(canvas => {
        window.pictures ??= [];
        window.pictures.push(canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height));
    });
    await read();
    await chooseNote();
    await settle(page);
    await read();
    return page.evaluate(() => {
        const [before, after] = window.pictures.splice(0);
        let [left, top, right, bottom] = [Infinity, Infinity, 0, 0];
        for (let index = 0; index < after.data.length; index += 4) {
            if (before.data[index] !== after.data[index] || before.data[index + 1] !== after.data[index + 1]) {
                const [x, y] = [(index / 4) % after.width, Math.floor(index / 4 / after.width)];
                [left, top, right, bottom] = [Math.min(left, x), Math.min(top, y), Math.max(right, x), Math.max(bottom, y)];
            }
        }
        return { x: (left + right) / 2 / devicePixelRatio, y: (top + bottom) / 2 / devicePixelRatio };
    });
};
const checkTaps = async () => {
    const page = await open(phone);
    page.on("dialog", dialog => dialog.accept());
    await openScore(page);
    await page.getByRole("button", { name: "Panels" }).click();
    await page.locator("#panel-menu").getByRole("checkbox", { name: "Fingering tools", exact: true }).check();
    await page.keyboard.press("Escape");
    await page.locator("#fingering-tools-heading").click();
    await page.getByLabel("Edit fingering").check();
    const picker = page.getByRole("combobox", { name: "Note", exact: true });
    const pick = async index => {
        await picker.click();
        await page.getByRole("option").nth(index).click();
        await settle(page);
    };
    await toggleStaffView(page);
    for (const size of sizes) {
        await choose(page, size);
        // No note is chosen, so only the ring of the third note changes the picture.
        await pick(0);
        const { x, y } = await findNote(page, () => pick(3));
        const wanted = await picker.innerText();
        const canvas = page.locator(".score-canvas-layer canvas").first();
        for (const offsetY of [0, 9]) {
            await pick(1);
            assert.notEqual(await picker.innerText(), wanted);
            await canvas.scrollIntoViewIfNeeded();
            const place = await canvas.boundingBox();
            await page.touchscreen.tap(place.x + x, place.y + y + offsetY);
            await settle(page);
            assert.equal(await picker.innerText(), wanted, `A tap ${offsetY} px under the note finds it at ${size}%.`);
        }
    }
    await close(page);
    console.log("taps done");
};

// "Fixed staff height" keeps the room for very high notes at every size.
const checkFixedHeight = async () => {
    const page = await open(computer);
    await toggleStaffView(page);
    const heights = {};
    for (const isFixed of [false, true]) {
        await page.getByRole("checkbox", { name: "Fixed staff height" }).setChecked(isFixed);
        for (const size of [50, 100]) {
            await choose(page, size);
            heights[`${isFixed} ${size}`] = (await measure(page)).rows[0].height;
        }
    }
    assert.ok(heights["true 100"] > heights["false 100"] && heights["true 50"] > heights["false 50"], JSON.stringify(heights));
    await page.evaluate(() => window.pressMidiKey(true, 106));
    await page.waitForTimeout(300);
    await page.evaluate(() => window.pressMidiKey(false, 106));
    await settle(page);
    assert.equal((await measure(page)).rows[0].height, heights["true 100"], "A very high note leaves the height as it is.");
    await close(page);
};

for (const screen of [phone, phoneOnItsSide, computer]) {
    await checkRows(screen);
}
await checkPlaybackAndPractice(phone, false);
await checkPlaybackAndPractice(phoneOnItsSide, false);
await checkPlaybackAndPractice(computer, false);
await checkPlaybackAndPractice([1440, 900], true);
await checkTaps();
await checkFixedHeight();
await browser.close();
console.log("The staff keeps its notes, cursor and runs at every size.");
