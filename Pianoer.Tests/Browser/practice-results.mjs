import assert from "node:assert/strict";
import { createRequire } from "node:module";

// What the staff keeps of a run of a score that was never saved: the count-in before a pickup, the grades after a run that ended
// or was ended early, the button that practices the measures that went wrong, and Repeat passage after a mistake.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");

// In 3/4 at 120 quarters a minute: a pickup G4 and four full measures.
const measures = [["G4"], ["C5", "D5", "E5"], ["F5", "E5", "D5"], ["C5", "B4", "A4"], ["G4", "A4", "B4"]];
const midi = name => 12 * (Number(name[1]) + 1) + { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 }[name[0]];
const quarter = name => `<note><pitch><step>${name[0]}</step><octave>${name[1]}</octave></pitch><duration>1</duration><type>quarter</type></note>`;
const attributes = `<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>3</beats><beat-type>4</beat-type></time>
<clef><sign>G</sign><line>2</line></clef></attributes><direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit>
<per-minute>120</per-minute></metronome></direction-type><sound tempo="120"/></direction>`;
const score = `<?xml version="1.0" encoding="UTF-8"?><score-partwise version="4.0"><part-list><score-part id="P1">
<part-name>Piano</part-name></score-part></part-list><part id="P1">${measures.map((notes, index) =>
    `<measure number="${index}"${index === 0 ? ' implicit="yes"' : ""}>${index === 0 ? attributes : ""}${notes.map(quarter).join("")}</measure>`)
    .join("")}</part></score-partwise>`;
const beat = 500;
const phone = { hasTouch: true, isMobile: true, deviceScaleFactor: 3 };
const windows = [
    { viewport: { width: 1400, height: 1000 } }, { ...phone, viewport: { width: 764, height: 360 } }, { ...phone, viewport: { width: 360, height: 780 } },
];

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const check = async options => {
    const at = `at ${options.viewport.width} px`;
    const context = await browser.newContext({ ...options, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        // A MIDI piano whose keys the script presses, connected in an earlier visit, and the times of the metronome's clicks.
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        window.sendKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        window.clicks = [];
        const startOscillator = OscillatorNode.prototype.start;
        OscillatorNode.prototype.start = function (when = 0) {
            window.clicks.push(performance.now() + (when - this.context.currentTime) * 1000);
            return startOscillator.call(this, when);
        };
    });
    const page = await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.locator("input[type=file]").first().setInputFiles({
        name: "practice-results.musicxml", mimeType: "application/xml", buffer: Buffer.from(score),
    });
    const button = name => page.getByRole("button", { name, exact: true });
    const pill = page.locator(".score-sheet-pill");
    const accuracy = page.locator(".run-bar-progress", { hasText: "Accuracy" });
    // Starts a run with its count-in of `countIn` beats and plays the notes, but for those in `skipped`, from its first beat.
    const play = async (start, countIn, notes, skipped = []) => {
        const before = await page.evaluate(() => window.clicks.length);
        await start();
        await page.waitForFunction(count => window.clicks.length > count, before);
        await page.evaluate(([before, countIn, keys, beat]) => {
            const first = window.clicks[before] + countIn * beat - performance.now();
            for (const [index, note] of keys) {
                setTimeout(() => window.sendKey(true, note), first + index * beat);
                setTimeout(() => window.sendKey(false, note), first + index * beat + beat * 0.9);
            }
        }, [before, countIn, notes.map((name, index) => [index, midi(name)]).filter(([index]) => !skipped.includes(index)), beat]);
    };

    await button("Play score").click();
    await button("Stop score").click();

    // 1-2-3-1-2 and the pickup. The third measure, D5, and the fourth, C5 and B4, go wrong.
    await play(() => button("Play along").click(), 5, measures.flat(), [6, 7, 8]);
    await accuracy.waitFor({ timeout: 20000 });
    assert.equal(await accuracy.innerText(), "Accuracy 76.9%", `A run is graded from the pickup on ${at}`);

    // The grades stay, and the button takes the measures and starts the next run.
    await play(() => pill.filter({ hasText: "Practice measures 3–4" }).click(), 3, [...measures[2], ...measures[3]].slice(0, 2));
    // Half a beat after the fourth note counts as missed, and as long before the fifth does.
    await page.waitForTimeout((3 + 4.5) * beat);
    await button("End practice").click();
    await accuracy.waitFor();
    assert.equal(await accuracy.innerText(), "Accuracy 50%", `A run ended early keeps its grades ${at}`);

    // A mistake doesn't end the loop, and the click goes on through it.
    await page.getByRole("checkbox", { name: "Repeat passage" }).check();
    await play(() => button("Play along").click(), 3, [...measures[2], ...measures[3]], [4]);
    await pill.filter({ hasText: "Practice measure 4" }).waitFor({ timeout: 10000 });
    assert.ok(await button("End practice").isVisible(), `The passage is counted in again ${at}`);
    await page.waitForTimeout(6 * beat);
    const clicks = (await page.evaluate(() => window.clicks)).slice(-15);
    assert.ok(clicks.slice(1).every((time, index) => Math.abs(time - clicks[index] - beat) < 25),
        `The click stays on the beat from one pass to the next ${at}: ${clicks.map(Math.round)}`);
    await button("End practice").click();
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `Nothing widens the page ${at}`);
    assert.deepEqual(errors, []);
    await context.close();
};

try {
    for (const options of windows) {
        await check(options);
    }
    console.log("Practice results: an unsaved score plays, a pickup is counted in, and the measures that went wrong can be practiced.");
} finally {
    await browser.close();
}
