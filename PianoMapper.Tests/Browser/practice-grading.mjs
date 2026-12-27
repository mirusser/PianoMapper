import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");

// One measure at 120 quarters a minute: C4, D4 after a grace note E4, a staccato E4 and C4 again.
const quarter = (step, extra = "") =>
    `<note><pitch><step>${step}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>${extra}</note>`;
const score = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
<part id="P1"><measure number="1"><attributes><divisions>1</divisions><key><fifths>0</fifths></key>
<time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>
<direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>120</per-minute></metronome>
</direction-type><sound tempo="120"/></direction>
${quarter("C")}<note><grace slash="yes"/><pitch><step>E</step><octave>4</octave></pitch><type>eighth</type></note>
${quarter("D")}${quarter("E", "<notations><articulations><staccato/></articulations></notations>")}${quarter("C")}
</measure></part></score-partwise>`;
const beat = 500;
const [c4, d4, e4] = [60, 62, 64];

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
    const send = (isDown, note) =>
        input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
    const status = () => document.querySelector(".loaded-score-results > summary > span")?.textContent.trim();
    // Plays [note, start, length] keys and presses the metronome, in milliseconds after beat 1, and gathers the grades meanwhile.
    window.playRun = async ([keys, metronomePresses]) => {
        await new Promise(resolve => {
            const observer = new MutationObserver(() => {
                if (status() === "Live practice results") {
                    observer.disconnect();
                    resolve();
                }
            });
            observer.observe(document.querySelector(".loaded-score-card"), { childList: true, subtree: true, characterData: true });
        });
        for (const [note, start, length] of keys) {
            setTimeout(() => send(true, note), start);
            setTimeout(() => send(false, note), start + length);
        }
        for (const time of metronomePresses) {
            setTimeout(() => document.getElementById("staff-metronome").click(), time);
        }

        const seen = new Set();
        while (status() !== "Practice results") {
            await new Promise(resolve => setTimeout(resolve, 20));
            for (const [name, value] of Object.entries(window.readTally())) {
                if (value !== "–" && value !== "0" && value !== "0.0%") {
                    seen.add(name);
                }
            }
        }

        return { tally: window.readTally(), seen: [...seen].sort() };
    };
    window.readTally = () => Object.fromEntries([...document.querySelectorAll(".practice-tally > div")]
        .map(entry => [entry.querySelector("dt").textContent.trim(), entry.querySelector("dd").textContent.trim()]));
});
const page = await context.newPage();
const errors = [];
page.on("pageerror", error => errors.push(error.message));

const run = async (mode, keys, metronomePresses = []) => {
    await page.getByRole("combobox", { name: "Note checking" }).click();
    await page.locator(".dropdown-select-option", { has: page.locator(`span:text-is("${mode}")`) }).click();
    await page.waitForTimeout(200);
    await page.getByRole("button", { name: /^(Start practice|Practice again)/ }).first().click();
    const grades = await page.evaluate(played => window.playRun(played), [keys, metronomePresses]);
    const results = page.locator(".loaded-score-results");
    if (await results.getAttribute("open") === null) {
        await results.locator("summary").click();
    }
    assert.ok(await results.locator(".practice-tally").isVisible());
    return grades;
};

try {
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.locator("input[type=file]").first().setInputFiles({
        name: "practice-grading.musicxml", mimeType: "application/xml", buffer: Buffer.from(score),
    });
    await page.getByRole("combobox", { name: "Note checking" }).waitFor({ timeout: 30000 });
    await page.waitForTimeout(1500);

    // Every key a quarter to a third of a second late and let go at once.
    const lateTaps = [c4, d4, e4, c4].map((note, index) => [note, index * beat + 250, 80]);
    const none = "–";

    const pitchOnly = await run("Pitch only", lateTaps);
    assert.deepEqual(pitchOnly.tally, {
        Accuracy: "100.0%", Correct: "4", Early: none, Late: none, "Too short": none, "Too long": none, "Wrong pitch": "0", Missed: "0", Extra: "0",
    });

    const pitchAndHold = await run("Pitch + hold", lateTaps);
    assert.deepEqual(pitchAndHold.tally, {
        Accuracy: "25.0%", Correct: "1", Early: none, Late: none, "Too short": "3", "Too long": "0", "Wrong pitch": "0", Missed: "0", Extra: "0",
    }, "with Pitch + hold a tap is too short, but not on the staccato note");

    const everything = await run("Pitch + hold + rhythm", lateTaps);
    assert.deepEqual([everything.tally.Late, everything.tally.Missed, everything.tally.Extra], ["4", "0", "0"]);

    const withClick = await run("Pitch + hold + rhythm", lateTaps, [650, 1150, 1400, 1900]);
    assert.deepEqual(withClick.tally, everything.tally, "The metronome started and stopped in a run changes no grade");

    const off = await run("Off", lateTaps);
    assert.deepEqual(off.tally, everything.tally, "Off grades all of it, as before");

    // The grace note's key is no mistake, and a right key that is held shows no other grade than the one it ends with.
    const held = await run("Pitch + hold", [[c4, 20, 420], [e4, 440, 40], [d4, 500, 450], [e4, 1000, 200], [c4, 1500, 450]]);
    assert.deepEqual([held.tally.Accuracy, held.tally.Correct, held.tally.Extra], ["100.0%", "4", "0"]);
    assert.deepEqual(held.seen, ["Accuracy", "Correct"]);
    assert.deepEqual(errors, []);
    console.log("Practice grading: Start practice grades what Note checking is set to, and grace notes are optional.");
} finally {
    await browser.close();
}
