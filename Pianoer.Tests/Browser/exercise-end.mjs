import assert from "node:assert/strict";
import { createRequire } from "node:module";

// Where the timing gauge stands once an exercise has ended, how long the countdown to the next one or the same one lasts, and
// that Stay here stops it and leaves the result in the header.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");

const phone = { hasTouch: true, isMobile: true, deviceScaleFactor: 3 };
const windows = [
    { viewport: { width: 1400, height: 1000 } }, { viewport: { width: 900, height: 900 } }, { viewport: { width: 680, height: 900 } },
    { ...phone, viewport: { width: 764, height: 360 } }, { ...phone, viewport: { width: 360, height: 780 } },
];
const [nextField, restartField] = ["Seconds before the next exercise starts", "Seconds before the current exercise restarts"];
const scale = [60, 62, 64, 65, 67, 69, 71, 72, 71, 69, 67, 65, 64, 62, 60];

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const errors = [];
const open = async context => {
    const page = await context.newPage();
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.waitForTimeout(1500);
    const practice = page.locator(".practice-card");
    if (!await practice.evaluate(details => details.open)) {
        await practice.locator(":scope > summary").click();
    }
    await practice.locator(".practice-feedback summary").click();
    return page;
};
const seconds = (page, name) => page.locator(".practice-card").getByRole("spinbutton", { name });
const setSeconds = async (page, name, value) => {
    await seconds(page, name).fill(String(value));
    // Enter leaves the focus in the field: a focus that leaves the page's play surface stops the countdown.
    await seconds(page, name).press("Enter");
};
const countdown = page => page.locator(".score-auto-next-countdown");
const readCountdown = async page => {
    await countdown(page).waitFor();
    return Number((await countdown(page).textContent()).match(/in (\d+) s/)[1]);
};
const start = async page => {
    await page.locator(".practice-card .practice-setup .button-primary").click();
    await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of" }).waitFor();
    await page.waitForTimeout(300);
};
const play = async (page, notes) => {
    for (const note of notes) {
        await page.evaluate(note => window.sendKey(true, note), note);
        await page.waitForTimeout(300);
        await page.evaluate(note => window.sendKey(false, note), note);
        await page.waitForTimeout(300);
    }
};
// From the sheet of paper, for a finished exercise can change what stands above it.
const place = (page, selector) => page.evaluate(selector => {
    const sheet = document.querySelector(".score-sheet").getBoundingClientRect();
    const { left, right, top, bottom } = document.querySelector(selector).getBoundingClientRect();
    return { left: left - sheet.left, right: right - sheet.left, top: top - sheet.top, bottom: bottom - sheet.top };
}, selector);

const check = async options => {
    const at = `at ${options.viewport.width} px`;
    const context = await browser.newContext({ ...options, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        // A MIDI piano whose keys the script presses, connected in an earlier visit.
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        window.sendKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
    });
    let page = await open(context);
    const practice = page.locator(".practice-card");
    await practice.locator(".practice-picker label", { hasText: "Scales" }).click();
    await practice.getByRole("combobox", { name: "Mode" }).click();
    await page.locator(".dropdown-select-option", { has: page.locator('span:text-is("Pitch + rhythm")') }).click();
    await setSeconds(page, nextField, 25);
    await setSeconds(page, restartField, 4);

    for (const isRestart of [false, true]) {
        if (isRestart) {
            await practice.getByRole("checkbox", { name: "Restart the current exercise" }).check();
        }
        const name = `${isRestart ? "Restarting" : "The next exercise"} ${at}`;
        await start(page);
        const waiting = await place(page, ".timing-gauge");
        await play(page, scale.slice(0, 8));
        const playing = await place(page, ".timing-gauge");
        await play(page, scale.slice(8));
        const left = await readCountdown(page);
        assert.ok(isRestart ? left > 0 && left <= 4 : left > 20 && left <= 25, `${name}: the countdown shows ${left} s.`);
        const [gauge, pill] = [await place(page, ".timing-gauge"), await place(page, ".score-auto-next-countdown")];
        for (const [when, box] of [["at the first note", playing], ["at the end", gauge]]) {
            assert.ok(["left", "right", "top"].every(side => Math.abs(box[side] - waiting[side]) < 0.6),
                `${name}: the gauge stays where it was ${when}: ${JSON.stringify([waiting, box])}`);
        }
        assert.ok(pill.left >= gauge.right || pill.right <= gauge.left || pill.bottom <= gauge.top || pill.top >= gauge.bottom,
            `${name}: the countdown leaves the gauge free: ${JSON.stringify([gauge, pill])}`);

        if (isRestart) {
            await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of 15" }).waitFor({ timeout: 6000 });
            await practice.getByRole("button", { name: "End exercise" }).click();
        } else {
            // Other seconds count from then on. The ones of the option that is not ticked change nothing.
            await setSeconds(page, nextField, 60);
            assert.ok(await readCountdown(page) > 55, `${name}: a new number starts the countdown again.`);
            await setSeconds(page, restartField, 5);
            assert.ok(await readCountdown(page) > 50, `${name}: the other number leaves it alone.`);
            await setSeconds(page, restartField, 4);
            await setSeconds(page, nextField, 25);
            await countdown(page).click();
            await countdown(page).waitFor({ state: "detached" });
            assert.match(await page.locator(".run-bar-progress").innerText(), /^\d+\sof\s15\sright$/,
                `${name}: the header has the result, also after Stay here.`);
            await practice.getByRole("button", { name: "End exercise" }).click();
        }
    }

    const { overflow, rows } = await page.evaluate(() => ({
        overflow: document.documentElement.scrollWidth - innerWidth,
        rows: [...document.querySelectorAll(".automatic-start")].map(row => row.scrollWidth - row.clientWidth),
    }));
    assert.ok(overflow <= 0 && rows.every(row => row <= 0), `The seconds fit ${at}: ${overflow}, ${rows}`);
    await page.close();
    page = await open(context);
    assert.deepEqual([await seconds(page, nextField).inputValue(), await seconds(page, restartField).inputValue()], ["25", "4"],
        `A reload keeps the seconds ${at}.`);
    await context.close();
};

try {
    await Promise.all(windows.map(check));
    assert.deepEqual(errors, []);
    console.log("Exercise end: the gauge stays in its place, and the countdown takes the chosen seconds.");
} finally {
    await browser.close();
}
