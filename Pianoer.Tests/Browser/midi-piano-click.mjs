import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const context = await browser.newContext({ viewport: { width: 1400, height: 1000 }, ignoreHTTPSErrors: true });
await context.addInitScript(() => {
    // A Roland piano that returns every note it is sent. Firefox on Linux does the same: once the page has sent something, it
    // also lists its own connection to the piano as an input.
    const createPort = (id, type, name) => ({
        id, type, name, manufacturer: "", state: "connected", open: async () => { }, close: async () => { },
    });
    const piano = createPort("piano", "input", "Roland Digital Piano:Roland Digital Piano MIDI 1 24:0");
    const ownOutput = createPort("own-output", "input", "WebMIDI output:Output connection 130:0");
    const deliver = (input, data, timeStamp = performance.now()) =>
        input.onmidimessage?.({ data: new Uint8Array(data), timeStamp });
    let sentNotes = [];
    const output = {
        ...createPort("piano-output", "output", piano.name),
        send(data, timestamp = performance.now()) {
            if (data[0] >> 4 === 9) {
                sentNotes.push({ note: data[1], channel: (data[0] & 0x0f) + 1 });
            }
            // The browser notes when a message comes in, however busy the page is by then.
            const returned = Math.max(timestamp, performance.now());
            setTimeout(() => [piano, ownOutput].forEach(input => deliver(input, data, returned)), returned - performance.now());
        },
    };
    const toMap = ports => new Map(ports.map(port => [port.id, port]));
    navigator.requestMIDIAccess = async () => ({ inputs: toMap([piano, ownOutput]), outputs: toMap([output]) });
    const query = navigator.permissions.query.bind(navigator.permissions);
    navigator.permissions.query = permission =>
        permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    window.sendKey = (isDown, note) => deliver(piano, [isDown ? 0x90 : 0x80, note, 64]);

    // The click of this device is an oscillator.
    let deviceClicks = 0;
    const start = OscillatorNode.prototype.start;
    OscillatorNode.prototype.start = function (...when) {
        deviceClicks++;
        return start.apply(this, when);
    };
    window.takeClicks = () => {
        const taken = { piano: sentNotes, device: deviceClicks };
        sentNotes = [];
        deviceClicks = 0;
        return taken;
    };
});
const page = await context.newPage();
const errors = [];
page.on("pageerror", error => errors.push(error.message));

const practice = page.locator(".practice-card");
const summary = page.locator(".exercise-progress-summary");
const takeClicks = () => page.evaluate(() => window.takeClicks());
const press = (isDown, ...notes) =>
    page.evaluate(({ isDown, notes }) => notes.forEach(note => window.sendKey(isDown, note)), { isDown, notes });
const chooseSound = async name => {
    const sound = page.getByRole("button", { name, exact: true, includeHidden: true });
    await sound.evaluate(button => button.click());
    await page.waitForFunction(button => button.getAttribute("aria-pressed") === "true", await sound.elementHandle());
};
const [c3, c4, e4, g4, e6] = [48, 60, 64, 67, 88];

try {
    await page.goto(url);
    await page.locator(".sound-source-option:enabled").nth(1).waitFor({ state: "attached", timeout: 60000 });
    await chooseSound("MIDI piano");
    await practice.locator(".practice-picker label", { hasText: "Chords" }).click();
    await practice.locator(".practice-setup").getByText("Both hands", { exact: true }).click();
    await practice.getByRole("combobox", { name: "Mode" }).click();
    await page.locator(".dropdown-select-option", { has: page.locator('span:text-is("Pitch + hold")') }).click();
    await takeClicks();

    // Pitch + hold clicks from the first right key on. The clicks go to the piano, and none comes back as a key.
    await practice.getByRole("button", { name: "Start chords" }).click();
    await summary.filter({ hasText: "Progress: 0 of 4" }).waitFor();
    await page.waitForTimeout(1200);
    assert.deepEqual(await takeClicks(), { piano: [], device: 0 }, "Nothing clicks before the first key.");
    await press(true, c3);
    await page.waitForTimeout(3950);
    await press(false, c3);
    const clicks = await takeClicks();
    assert.ok(clicks.piano.length >= 2, "The piano gets the click.");
    assert.deepEqual([...new Set(clicks.piano.map(({ note, channel }) => `${note} on ${channel}`))], ["93 on 4", "88 on 4"]);
    assert.equal(clicks.device, 0, "This device stays quiet.");
    assert.match(await summary.textContent(), /\b0 mistake/, "The click is no key.");

    // A key on the note of the click is one, though.
    await press(true, e6);
    await press(false, e6);
    await summary.filter({ hasText: /\b1 mistake/ }).waitFor();

    // The click goes on when the sound changes during the exercise.
    await chooseSound("This device");
    await page.waitForTimeout(400);
    await takeClicks();
    await page.waitForTimeout(2200);
    const deviceClicks = await takeClicks();
    assert.ok(deviceClicks.device >= 2, "This device clicks.");
    assert.deepEqual(deviceClicks.piano, []);
    await chooseSound("MIDI piano");
    await page.waitForTimeout(400);
    await takeClicks();
    await page.waitForTimeout(2200);
    const pianoClicks = await takeClicks();
    assert.ok(pianoClicks.piano.length >= 2, "The piano clicks again.");
    assert.equal(pianoClicks.device, 0);

    // Turned off in Staff view, the metronome sends the piano nothing more, and the exercise goes on.
    await page.locator(".grand-staff-header").getByRole("button", { name: "Staff view" }).click();
    await page.locator("#grand-staff-view-options").getByRole("checkbox", { name: "Metronome", exact: true }).uncheck();
    await page.waitForTimeout(400);
    await takeClicks();
    await page.waitForTimeout(2200);
    assert.deepEqual(await takeClicks(), { piano: [], device: 0 }, "Nothing clicks.");

    // The chord still counts.
    await press(true, c3, c4, e4, g4);
    await page.waitForTimeout(3950);
    await press(false, c3, c4, e4, g4);
    await summary.filter({ hasText: "Progress: 1 of 4" }).waitFor();
    assert.match(await summary.textContent(), /\b1 mistake/);
    assert.deepEqual(errors, []);
    console.log("MIDI piano: it gets the click, which is never graded, goes on when the sound changes and stops with the metronome.");
} finally {
    await browser.close();
}
