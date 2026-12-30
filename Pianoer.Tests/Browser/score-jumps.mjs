import assert from "node:assert/strict";
import { createRequire } from "node:module";

// A score with a repeat, two endings and a D.S. al Coda, played, paused, practiced and checked note by note in a real page.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");

// Every measure has a key of its own, so the keys that light up tell the order.
const keys = [60, 62, 64, 65, 67, 69, 71, 72, 74];
const playedOrder = [1, 2, 3, 4, 3, 5, 6, 7, 2, 3, 5, 8, 9];
const writtenOrder = keys.map((_, index) => index + 1);
const title = "score-jumps";
const beat = 250;
const beatsPerMeasure = 4;
const above = (mark, sound) => `<direction placement="above"><direction-type>${mark}</direction-type><sound ${sound}/></direction>`;
const words = (text, sound) => above(`<words>${text}</words>`, sound);
const measures = [
    {}, { start: above("<segno/>", `segno="s1"`) },
    { left: `<repeat direction="forward"/>` },
    { left: `<ending number="1" type="start"/>`, right: `<ending number="1" type="stop"/><repeat direction="backward"/>` },
    { left: `<ending number="2" type="start"/>`, right: `<ending number="2" type="discontinue"/>`, end: words("To Coda", `tocoda="c1"`) },
    {}, { end: words("D.S. al Coda", `dalsegno="s1"`) },
    { start: above("<coda/>", `coda="c1"`) }, { right: "<bar-style>light-heavy</bar-style>" },
];
const note = midi => `<note><pitch><step>${"CCDDEFFGGAAB"[midi % 12]}</step><octave>${Math.floor(midi / 12) - 1}</octave></pitch>
<duration>1</duration><type>quarter</type></note>`;
const barline = (side, content) => content ? `<barline location="${side}">${content}</barline>` : "";
const attributes = `<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>${beatsPerMeasure}</beats><beat-type>4</beat-type></time>
<clef><sign>G</sign><line>2</line></clef></attributes><sound tempo="${60000 / beat}"/>`;
const score = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list><part id="P1">
${measures.map(({ left, start = "", end = "", right }, index) => `<measure number="${index + 1}">${barline("left", left)}${index ? "" : attributes}
${start}${note(keys[index]).repeat(beatsPerMeasure)}${end}${barline("right", right)}</measure>`).join("\n")}
</part></score-partwise>`;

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
    window.press = (note, length) => {
        const send = isDown =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        send(true);
        setTimeout(() => send(false), length);
    };
    // The keys that light up and the rows that turn current, each once in a row.
    window.lit = [];
    window.rows = [];
    const add = (list, value) => value !== undefined && list.at(-1) !== value && list.push(value);
    document.addEventListener("DOMContentLoaded", () => new MutationObserver(() => {
        add(window.lit, document.querySelector(".piano-key-active")?.dataset.midi);
        add(window.rows, document.querySelector(".score-row-label-current")?.textContent.match(/\d+/)?.[0]);
    }).observe(document.body, { subtree: true, attributes: true, childList: true, characterData: true }));
});
const page = await context.newPage();
const errors = [];
page.on("pageerror", error => errors.push(error.message));
const transport = page.locator(".staff-transport-play");
const setting = page.getByRole("checkbox", { name: "Follow repeats and jumps" });
const open = async () => {
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
};
const canPlay = () => page.waitForFunction(() => !document.querySelector(".staff-transport-play").disabled, null, { timeout: 30000 });
const forget = () => page.evaluate(() => { window.lit.length = window.rows.length = 0; });
const heardOrder = async () => (await page.evaluate(() => window.lit)).map(midi => keys.indexOf(Number(midi)) + 1);
const pause = milliseconds => page.waitForTimeout(milliseconds);
const isDone = () => page.waitForFunction(() =>
    document.querySelector(".staff-transport-play").textContent.includes("Play score"), null, { timeout: 40000 });

try {
    await open();
    await page.locator("input[type=file]").first().setInputFiles({
        name: `${title}.musicxml`, mimeType: "application/xml", buffer: Buffer.from(score),
    });
    await setting.waitFor({ timeout: 30000 });
    assert.equal(await page.getByText("Simplified on import").count(), 0, "Nothing of the jumps is left out.");
    await page.getByRole("button", { name: "Save score", exact: true }).click();
    await canPlay();

    await forget();
    await transport.click();
    await pause(1000);
    await isDone();
    assert.deepEqual(await heardOrder(), playedOrder);
    // Five measures in a row: 1-5 and 6-9. Back at the segno and on at the coda, the row with the music is the current one.
    // The end shows the first row again.
    assert.deepEqual(await page.evaluate(() => window.rows), ["1", "6", "1", "6", "1"]);

    // The jumps are part of what is saved. Paused shortly before the segno and resumed, the score still goes on there.
    await open();
    await page.locator(".saved-score-row", { hasText: title }).click();
    await setting.waitFor();
    await canPlay();
    await pause(500);
    await forget();
    await transport.click();
    await page.waitForFunction(key => window.lit.at(-1) === key, String(keys[6]), { timeout: 30000 });
    await pause(1.5 * beat);
    await transport.click();
    await pause(1500);
    assert.deepEqual(await heardOrder(), playedOrder.slice(0, 8), "Nothing sounds while the score is paused.");
    await transport.click();
    await isDone();
    assert.deepEqual(await heardOrder(), playedOrder);

    // A timed run on the played notes, with a key for each of them.
    await page.getByRole("button", { name: /^Start practice/ }).first().click();
    const started = page.waitForFunction(() =>
        document.querySelector(".loaded-score-results > summary > span")?.textContent.trim() === "Live practice results",
    null, { polling: "raf", timeout: 30000 });
    await started;
    await page.evaluate(([notes, beat]) => {
        notes.forEach((midi, index) => setTimeout(() => window.press(midi, beat / 2), index * beat));
    }, [playedOrder.flatMap(measure => Array(beatsPerMeasure).fill(keys[measure - 1])), beat]);
    await page.waitForFunction(() =>
        document.querySelector(".loaded-score-results > summary > span")?.textContent.trim() === "Practice results",
    null, { timeout: 40000 });
    const tally = await page.evaluate(() => Object.fromEntries([...document.querySelectorAll(".practice-tally > div")]
        .map(entry => [entry.querySelector("dt").textContent.trim(), entry.querySelector("dd").textContent.trim()])));
    assert.deepEqual(
        [tally.Accuracy, tally.Correct, tally.Missed, tally.Extra],
        ["100.0%", String(playedOrder.length * beatsPerMeasure), "0", "0"],
        "The run is graded on the jumps' order.");

    // Note checking without a run: the highlighted next key leads through the jumps.
    await page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true }).click();
    await page.getByRole("checkbox", { name: "Highlight next keys", exact: true }).check();
    await setting.uncheck();
    await setting.check();
    const hinted = [];
    for (const measure of playedOrder) {
        for (let index = 0; index < beatsPerMeasure; index++) {
            const next = page.locator(".piano-key-next");
            await next.first().waitFor({ timeout: 5000 });
            const midi = Number(await next.first().getAttribute("data-midi"));
            if (index === 0) {
                hinted.push(keys.indexOf(midi) + 1);
            }

            assert.equal(midi, keys[measure - 1], `The next key after ${hinted}`);
            await page.evaluate(key => window.press(key, 40), midi);
            await pause(120);
        }
    }
    assert.deepEqual(hinted, playedOrder);

    // Without the setting the score is played as written.
    await setting.uncheck();
    await forget();
    await transport.click();
    await pause(1000);
    await isDone();
    assert.deepEqual(await heardOrder(), writtenOrder);
    assert.deepEqual(errors, []);
    console.log(`Score jumps: played ${playedOrder.join(" ")}, also after a pause, a reload, in practice and in note checking.`);
} finally {
    await browser.close();
}
