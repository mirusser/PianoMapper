import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const context = await browser.newContext({ viewport: { width: 1400, height: 1000 }, ignoreHTTPSErrors: true });
await context.addInitScript(() => {
    // A MIDI piano whose keys the script presses, connected in an earlier visit.
    const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
    navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
    const query = navigator.permissions.query.bind(navigator.permissions);
    navigator.permissions.query = permission =>
        permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    window.sendKey = (isDown, note) =>
        input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });

    // Every text a screen reader is told by itself, and every message of the header, since takeMessages was last called.
    const texts = { header: ".status-chip [role=status]", announced: ".practice-card .exercise-progress [role=status], .score-sheet [role=status]" };
    const last = {};
    let messages = { header: [], announced: [] };
    const read = () => {
        for (const [name, selector] of Object.entries(texts)) {
            const text = [...document.querySelectorAll(selector)]
                .map(element => element.textContent.trim().replace(/\s+/g, " ")).filter(Boolean).join(" | ");
            if (text !== (last[name] ?? "") && (last[name] = text)) {
                messages[name].push(text);
            }
        }
    };
    window.takeMessages = () => {
        read();
        const taken = messages;
        messages = { header: [], announced: [] };
        return taken;
    };
    addEventListener("DOMContentLoaded", () =>
        new MutationObserver(read).observe(document.body, { childList: true, subtree: true, characterData: true }));
});
const page = await context.newPage();
const errors = [];
page.on("pageerror", error => errors.push(error.message));

const practice = page.locator(".practice-card");
const press = async (...notes) => {
    for (const note of notes) {
        await page.evaluate(note => window.sendKey(true, note), note);
        await page.waitForTimeout(40);
    }
};
const release = async (...notes) => {
    for (const note of notes) {
        await page.evaluate(note => window.sendKey(false, note), note);
        await page.waitForTimeout(40);
    }
};
const messages = () => page.evaluate(() => window.takeMessages());
const setUp = async (activity, mode) => {
    await practice.locator(".practice-picker label", { hasText: activity }).click();
    await practice.getByRole("combobox", { name: "Mode" }).click();
    await page.locator(".dropdown-select-option", { has: page.locator(`span:text-is("${mode}")`) }).click();
};
const start = async name => {
    await practice.locator(".practice-setup").getByRole("button", { name }).click();
    await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of" }).waitFor();
    await page.waitForTimeout(300);
};
const [c4, d4, e4, f4, g4, a4, b4, c5, d5] = [60, 62, 64, 65, 67, 69, 71, 72, 74];

try {
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.waitForTimeout(1500);

    // The staff, its grade and the panel follow a chord exercise, so right keys bring no message.
    await setUp("Chords", "Pitch only");
    await messages();
    await start("Start chords");
    for (const chord of [[c4, e4, g4], [f4, a4, c5]]) {
        await press(...chord);
        await release(...chord);
    }
    assert.deepEqual(await messages(), { header: [], announced: [] }, "Right keys bring no message.");

    // A chord played one key at a time doesn't count, and brings no message either.
    for (const key of [g4, b4, d5]) {
        await press(key);
        await release(key);
    }
    assert.match(await page.locator(".exercise-progress-summary").textContent(), /Progress: 2 of 4/);
    assert.deepEqual(await messages(), { header: [], announced: [] }, "Keys let go too early bring no message.");
    await press(g4, b4, d5);
    await release(g4, b4, d5);

    // The result is told once, and so is the exercise that starts by itself.
    await press(c4, e4, g4);
    await release(c4, e4, g4);
    await page.locator(".score-auto-next-countdown", { hasText: "Next exercise in 7 s" }).waitFor();
    const finished = await messages();
    assert.deepEqual(finished.header, []);
    assert.ok(finished.announced.length <= 2, JSON.stringify(finished.announced));
    assert.match(finished.announced.at(-1), /^Next exercise in 10 seconds \| Complete: 4 of 4 first-try correct/);
    await practice.getByRole("button", { name: "End exercise" }).click();

    // The timing gauge on the staff waits for the first key, and tells a beat that is missed.
    await setUp("Scales", "Pitch + rhythm");
    await messages();
    await start("Start scale");
    const gauge = page.locator(".timing-gauge-readout");
    assert.match(await gauge.textContent(), /Waiting for your first note/);
    await press(c4);
    await release(c4);
    await page.waitForTimeout(2900);
    await press(d4);
    await release(d4);
    assert.match(await gauge.textContent(), /beats? late/);
    assert.deepEqual(await messages(), { header: [], announced: [] }, "The gauge alone tells the timing.");
    await practice.getByRole("button", { name: "End exercise" }).click();

    // Coach hints say what the red mark on the staff does not.
    await setUp("Scales", "Pitch only");
    await practice.locator(".practice-feedback summary").click();
    await practice.getByRole("checkbox", { name: "Coach hints" }).check();
    await start("Start scale");
    await messages();
    for (let attempt = 0; attempt < 2; attempt++) {
        await press(d4);
        await release(d4);
    }
    assert.deepEqual((await messages()).header, ["The note is a step lower than D4."], "The second wrong key brings a hint.");
    await press(c4);
    await page.locator(".status-chip").waitFor({ state: "detached" });
    assert.deepEqual(errors, []);
    console.log("Practice messages: only what the staff, its gauge and the panel don't show.");
} finally {
    await browser.close();
}
