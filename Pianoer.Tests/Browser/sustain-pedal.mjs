import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");

// Two measures at 120 quarters a minute. In the first the pedal goes down at C4, is changed before E4 and comes up at the
// barline; the second has none.
const quarter = step =>
    `<note><pitch><step>${step}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>`;
const pedal = type =>
    `<direction placement="below"><direction-type><pedal type="${type}" sign="yes"/></direction-type></direction>`;
const score = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
<part id="P1"><measure number="1"><attributes><divisions>1</divisions><key><fifths>0</fifths></key>
<time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>
<direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>120</per-minute></metronome>
</direction-type><sound tempo="120"/></direction>
${pedal("start")}${quarter("C")}${quarter("D")}${pedal("change")}${quarter("E")}${quarter("F")}${pedal("stop")}</measure>
<measure number="2">${quarter("G")}${quarter("G")}${quarter("G")}${quarter("G")}</measure></part></score-partwise>`;
// One "Ped." and no other sign, over the chords C and F in the first measure and G in the second. The right hand plays quarters.
const note = (name, type, duration, staff, isChord = false) =>
    `<note>${isChord ? "<chord/>" : ""}<pitch><step>${name[0]}</step><octave>${name[1]}</octave></pitch>` +
    `<duration>${duration}</duration><voice>${staff}</voice><type>${type}</type><staff>${staff}</staff></note>`;
const chord = (names, type, duration) => names.map((name, index) => note(name, type, duration, 2, index > 0)).join("");
const treble = names => names.map(name => note(name, "quarter", 1, 1)).join("") + "<backup><duration>4</duration></backup>";
const lonePedalScore = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
<part id="P1"><measure number="1"><attributes><divisions>1</divisions><key><fifths>0</fifths></key>
<time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>
<clef number="1"><sign>G</sign><line>2</line></clef><clef number="2"><sign>F</sign><line>4</line></clef></attributes>
<direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>120</per-minute></metronome>
</direction-type><sound tempo="120"/></direction>
${pedal("start")}${treble(["E5", "G5", "A5", "F5"])}${chord(["C3", "E3", "G3"], "half", 2)}${chord(["F3", "A3", "C4"], "half", 2)}</measure>
<measure number="2">${treble(["G5", "B4", "D5", "F5"])}${chord(["G2", "B2", "D3"], "whole", 4)}</measure></part></score-partwise>`;
const beat = 500;
const [c4, d4, e4, f4, g4] = [60, 62, 64, 65, 67];
// The held length of each note in beats: under the pedal a note sounds until the pedal comes up.
const pedaledBeats = [2, 1, 2, 1, 1, 1, 1, 1];
// The right hand over the lone "Ped.": pedalled anew at each chord to the end, or held to the end of its measure alone.
const pedalledThroughoutBeats = [2, 1, 2, 1, 4, 3, 2, 1];
const lonePedalBeats = [4, 3, 2, 1, 1, 1, 1, 1];

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const context = await browser.newContext({ viewport: { width: 1400, height: 1000 }, ignoreHTTPSErrors: true });
await context.addInitScript(() => {
    localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ FreePlay: true }));
    // A Roland piano whose keys and pedal the script moves, and what it is sent.
    const createPort = (id, type) => ({
        id, type, name: "Roland Digital Piano", manufacturer: "Roland", state: "connected", open: async () => { }, close: async () => { },
    });
    const input = createPort("piano", "input");
    const sent = [];
    const output = {
        ...createPort("piano-output", "output"),
        send: (data, time = performance.now()) => sent.push({ data: [...data], time }),
    };
    const access = { inputs: new Map([[input.id, input]]), outputs: new Map([[output.id, output]]), onstatechange: null };
    navigator.requestMIDIAccess = async () => access;
    const query = navigator.permissions.query.bind(navigator.permissions);
    navigator.permissions.query = permission =>
        permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    const send = (...data) => input.onmidimessage({ data: new Uint8Array(data), timeStamp: performance.now() });
    window.sendKey = (isDown, note) => send(isDown ? 0x90 : 0x80, note, 80);
    window.sendPedal = isDown => send(0xb0, 64, isDown ? 127 : 0);
    window.changeConnection = () => access.onstatechange();
    window.takeSentNotes = () => {
        const notes = sent.filter(({ data }) => data[0] === 0x93 || data[0] === 0x83).map(({ data, time }) =>
            ({ isOn: data[0] === 0x93, note: data[1], time }));
        sent.length = 0;
        return notes;
    };

    // Every sample this device plays, and when it was told to stop.
    let sources = [];
    const { start, stop } = AudioBufferSourceNode.prototype;
    AudioBufferSourceNode.prototype.start = function (when, ...rest) {
        sources.push({ source: this, start: when, stop: null });
        return start.call(this, when, ...rest);
    };
    AudioBufferSourceNode.prototype.stop = function (when) {
        const entry = sources.find(({ source }) => source === this);
        if (entry) {
            entry.stop = when;
        }

        return stop.call(this, when);
    };
    window.countSounding = () => sources.filter(({ stop }) => stop === null).length;
    window.takeSounds = () => {
        const taken = sources.map(({ start, stop }) => ({ start, stop }));
        sources = [];
        return taken;
    };

    const status = () => document.querySelector(".loaded-score-results > summary > span")?.textContent.trim();
    // Plays [note, start, length] keys and [isDown, time] pedal moves, in milliseconds after beat 1, and returns the grades.
    window.playRun = async ([keys, pedals]) => {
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
            setTimeout(() => window.sendKey(true, note), start);
            setTimeout(() => window.sendKey(false, note), start + length);
        }
        for (const [isDown, time] of pedals) {
            setTimeout(() => window.sendPedal(isDown), time);
        }
        while (status() !== "Practice results") {
            await new Promise(resolve => setTimeout(resolve, 20));
        }

        return Object.fromEntries([...document.querySelectorAll(".practice-tally > div")]
            .map(entry => [entry.querySelector("dt").textContent.trim(), entry.querySelector("dd").textContent.trim()]));
    };
});
const page = await context.newPage();
const errors = [];
page.on("pageerror", error => errors.push(error.message));

const press = (isDown, ...notes) =>
    page.evaluate(({ isDown, notes }) => notes.forEach(note => window.sendKey(isDown, note)), { isDown, notes });
const movePedal = isDown => page.evaluate(down => window.sendPedal(down), isDown);
const clickG4 = async () => {
    const key = page.locator('[data-pitch="G4"]');
    await key.scrollIntoViewIfNeeded();
    const { x, y, width, height } = await key.boundingBox();
    await page.mouse.click(x + (width / 2), y + (height * 0.9), { delay: 150 });
};
const waitForSounding = async (count, message) => {
    await page.waitForFunction(expected => window.countSounding() === expected, count, { timeout: 5000 }).catch(() => { });
    assert.equal(await page.evaluate(() => window.countSounding()), count, message);
};
const chooseSound = async name => {
    const sound = page.getByRole("button", { name, exact: true, includeHidden: true });
    await sound.evaluate(button => button.click());
    await page.waitForFunction(button => button.getAttribute("aria-pressed") === "true", await sound.elementHandle());
};
const chooseOption = async (scope, name, option) => {
    await scope.getByRole("combobox", { name }).click();
    await page.locator(".dropdown-select-option", { has: page.locator(`span:text-is("${option}")`) }).click();
    await page.waitForTimeout(200);
};
const assertBeats = (milliseconds, expectedBeats, message) => {
    const actual = milliseconds.map(length => Math.round(length / beat * 10) / 10);
    assert.deepEqual(actual, expectedBeats, message);
};

try {
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.locator(".sound-source-option:enabled").nth(1).waitFor({ state: "attached", timeout: 60000 });
    await chooseSound("This device");

    const options = page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true });
    const sustain = page.locator("#piano-key-options").getByRole("checkbox", { name: "Sustain", exact: true });
    assert.equal(await sustain.count(), 0, "Sustain belongs to the piano options");
    await options.click();
    const waitForPedal = async (isLatched, isDown) => {
        await page.waitForFunction(([latched, down]) => {
            const checkbox = document.querySelector("#piano-sustain");
            return checkbox?.checked === latched && checkbox.getAttribute("aria-description") === (down ? "Pedal down" : "Pedal up");
        }, [isLatched, isDown]);
    };
    const checkLocalFocus = async () => assert.equal(
        await page.locator(".play-surface").evaluate(surface => getComputedStyle(surface).outlineStyle),
        "none", "Changing sustain does not outline the play surface");

    await sustain.check();
    await waitForPedal(true, true);
    await checkLocalFocus();
    await options.click();
    await sustain.waitFor({ state: "detached" });
    await clickG4();
    await waitForSounding(1, "the virtual pedal holds a clicked key");
    assert.equal(await page.locator(".piano-key-active").count(), 0, "the released on-screen key is no longer lit");
    await options.click();
    await waitForPedal(true, true);
    await movePedal(true);
    await sustain.uncheck();
    await waitForPedal(false, true);
    await checkLocalFocus();
    await waitForSounding(1, "the physical pedal is still down after the virtual pedal is released");
    await movePedal(false);
    await waitForPedal(false, false);
    await waitForSounding(0, "the last pedal release ends the note");

    await page.locator(".play-tools-card > summary").click();
    const computerPiano = page.getByRole("checkbox", { name: "Play notes with the keyboard" });
    await computerPiano.check();
    await page.locator(".play-surface").focus();
    await page.keyboard.down("Space");
    await waitForPedal(false, true);
    await page.keyboard.press("z");
    await waitForSounding(1, "holding Space sustains a computer-key note");
    await page.keyboard.up("Space");
    await waitForPedal(false, false);
    await waitForSounding(0, "releasing Space ends the sustained note");
    await sustain.focus();
    await page.keyboard.press("Space");
    await waitForPedal(true, true);
    await checkLocalFocus();
    await page.keyboard.press("Space");
    await waitForPedal(false, false);
    await computerPiano.uncheck();
    await page.locator(".play-tools-card > summary").click();

    // Free play: the pedal holds keys that were let go, of the piano and of the page, and not those of a new pedal.
    await press(true, c4, e4);
    await waitForSounding(2, "two keys sound");
    await movePedal(true);
    await press(false, c4, e4);
    await page.waitForTimeout(400);
    await waitForSounding(2, "the pedal holds the two keys");
    await clickG4();
    await page.waitForTimeout(400);
    await waitForSounding(3, "the pedal holds the key of the page too");
    assert.equal(await page.locator(".piano-key-active").count(), 0, "a key that is up is not lit");
    await press(true, c4);
    await page.waitForTimeout(300);
    await waitForSounding(3, "a key struck again sounds once");
    await movePedal(false);
    await waitForSounding(1, "the key that is down sounds on");
    await press(false, c4);
    await waitForSounding(0, "and stops with its key");

    // Neither an unplugged piano nor a page that is left behind keeps a note of the pedal sounding. After the first, the pedal
    // is up until it is heard of again; the second still hears it.
    for (const [name, leave, isPedalKept] of [
        ["connection", () => window.changeConnection(), false],
        ["focus", () => document.querySelector(".play-surface").dispatchEvent(new FocusEvent("focusout")), true],
    ]) {
        const tap = async () => {
            await press(true, c4);
            await press(false, c4);
            await page.waitForTimeout(300);
        };
        await movePedal(true);
        await tap();
        await waitForSounding(1, `the pedal holds the note before the ${name} is lost`);
        await page.evaluate(leave);
        await waitForSounding(0, `nothing sounds once the ${name} is lost`);
        await tap();
        await waitForSounding(isPedalKept ? 1 : 0, `the pedal after the ${name} was lost`);
        await movePedal(false);
        await waitForSounding(0, "nothing sounds with the pedal up");
    }

    // On the sound of the MIDI piano, which sustains its own keys, only the key of the page is held for it.
    await chooseSound("MIDI piano");
    await page.evaluate(() => window.takeSentNotes());
    await movePedal(true);
    await press(true, c4);
    await press(false, c4);
    await clickG4();
    await page.waitForTimeout(400);
    assert.deepEqual(
        await page.evaluate(() => window.takeSentNotes().map(({ isOn, note }) => [isOn, note])), [[true, g4]],
        "the piano gets the key of the page alone, and no release yet");
    await movePedal(false);
    await page.waitForTimeout(300);
    assert.deepEqual(await page.evaluate(() => window.takeSentNotes().map(({ isOn, note }) => [isOn, note])), [[false, g4]]);

    await sustain.check();
    await waitForPedal(true, true);
    await clickG4();
    await page.waitForTimeout(300);
    assert.deepEqual(await page.evaluate(() => window.takeSentNotes().map(({ isOn, note }) => [isOn, note])), [[true, g4]]);
    await sustain.uncheck();
    await waitForPedal(false, false);
    await page.waitForTimeout(300);
    assert.deepEqual(await page.evaluate(() => window.takeSentNotes().map(({ isOn, note }) => [isOn, note])), [[false, g4]]);

    // A written pedal: every note under it lasts until it comes up, on both sounds.
    const card = page.locator(".loaded-score-card");
    const openScore = async (name, xml) => {
        await page.locator("input[type=file]").first().setInputFiles({
            name: `${name}.musicxml`, mimeType: "application/xml", buffer: Buffer.from(xml),
        });
        await card.locator("summary", { hasText: name }).first().waitFor({ timeout: 30000 });
        await page.getByRole("button", { name: "Save score", exact: true }).click();
    };
    const playScore = async () => {
        await page.getByRole("button", { name: "Play score" }).first().click();
        await page.waitForTimeout(9 * beat);
    };
    const takeSentLengths = async () => {
        const sent = await page.evaluate(() => window.takeSentNotes());
        return sent.filter(({ isOn }) => isOn).map(({ note, time }) =>
            sent.find(other => !other.isOn && other.note === note && other.time > time).time - time);
    };
    // A stopped note fades for 80 ms.
    const takeSoundLengths = async () => (await page.evaluate(() => window.takeSounds()))
        .map(({ start, stop }) => (stop - start) * 1000 - 80);
    const pedalThroughout = card.getByRole("checkbox", { name: "Pedal the whole piece", exact: true });
    await openScore("sustain-pedal", score);
    assert.equal(await pedalThroughout.count(), 0, "signs that say it all leave nothing to choose");
    await playScore();
    assertBeats(await takeSentLengths(), pedaledBeats, "the notes sent to the piano");
    await chooseSound("This device");
    await takeSoundLengths();
    await playScore();
    assertBeats(await takeSoundLengths(), pedaledBeats, "the notes this device plays");

    // A timed run: taps are too short, unless the pedal holds them for long enough.
    await chooseOption(card, "Note checking", "Pitch + hold");
    const taps = [c4, d4, e4, f4, g4, g4, g4, g4].map((note, index) => [note, index * beat + 30, 80]);
    const run = async (keys, pedals) => {
        await page.getByRole("button", { name: /^(Start practice|Practice again)/ }).first().click();
        return await page.evaluate(played => window.playRun(played), [keys, pedals]);
    };
    const dry = await run(taps, []);
    assert.deepEqual([dry.Correct, dry["Too short"], dry["Too long"]], ["0", "8", "0"], "without the pedal every tap is too short");
    const pedaled = await run(taps, [[true, 10], [false, 3 * beat - 20], [true, 3 * beat], [false, 4 * beat - 20]]);
    assert.deepEqual(
        [pedaled.Correct, pedaled["Too short"], pedaled["Too long"]], ["4", "4", "0"],
        "the four notes under the pedal lasted, and none of them too long");

    // A "Ped." alone: pedalled to the end, anew at each measure and left-hand chord, also where only the right hand plays.
    const pickStaff = (group, staff) => card.getByRole("radiogroup", { name: group }).locator("label", { hasText: staff }).click();
    await openScore("lone-pedal", lonePedalScore);
    await pickStaff("Playback staff", "Treble");
    assert.equal(await pedalThroughout.isChecked(), true, "on until it is turned off");
    for (const [isThroughout, expectedBeats] of [[true, pedalledThroughoutBeats], [false, lonePedalBeats]]) {
        await pedalThroughout.setChecked(isThroughout);
        await chooseSound("MIDI piano");
        await takeSentLengths();
        await playScore();
        assertBeats(await takeSentLengths(), expectedBeats, `sent to the piano, pedalled throughout: ${isThroughout}`);
        await chooseSound("This device");
        await takeSoundLengths();
        await playScore();
        assertBeats(await takeSoundLengths(), expectedBeats, `played by this device, pedalled throughout: ${isThroughout}`);
    }

    // Like the staff and the click, it can't change what already plays, nor what a paused score goes on with.
    for (const sound of ["MIDI piano", "This device"]) {
        await chooseSound(sound);
        await page.getByRole("button", { name: "Play score" }).first().click();
        await page.getByRole("button", { name: "Pause score" }).first().click();
        await page.getByRole("button", { name: "Resume score" }).first().waitFor();
        assert.equal(await pedalThroughout.isDisabled(), true);
        await page.getByRole("button", { name: "Resume score" }).first().click();
        await page.getByRole("button", { name: "Pause score" }).first().waitFor();
        await page.getByRole("button", { name: "Stop score" }).first().click();
        await page.getByRole("button", { name: "Play score" }).first().waitFor();
        await page.waitForFunction(input => !input.disabled, await pedalThroughout.elementHandle());
    }

    // The other staff of a timed run sounds the same, and the run is graded without it.
    await pickStaff("Practice staff", "Bass");
    await card.getByRole("checkbox", { name: "Play other staff in timed practice" }).check();
    for (const [isThroughout, expectedBeats] of [[true, pedalledThroughoutBeats], [false, lonePedalBeats]]) {
        await pedalThroughout.setChecked(isThroughout);
        await takeSoundLengths();
        const grades = await run([], []);
        assertBeats(await takeSoundLengths(), expectedBeats, `the other staff, pedalled throughout: ${isThroughout}`);
        assert.equal(grades.Missed, "9", "every key of the left hand");
    }

    // An exercise: a chord let go under the pedal is graded when the pedal comes up.
    const practice = page.locator(".practice-card");
    const summary = page.locator(".exercise-progress-summary");
    await practice.locator(".practice-picker label", { hasText: "Chords" }).click();
    await practice.locator(".practice-setup").getByText("Both hands", { exact: true }).click();
    await chooseOption(practice, "Mode", "Pitch + hold");
    await practice.getByRole("button", { name: "Start chords" }).click();
    await summary.filter({ hasText: "Progress: 0 of 4" }).waitFor();
    const cMajor = [48, c4, e4, g4];
    await movePedal(true);
    await press(true, ...cMajor);
    await page.waitForTimeout(300);
    await press(false, ...cMajor);
    await page.waitForTimeout(3500);
    await movePedal(false);
    await summary.filter({ hasText: "Progress: 1 of 4" }).waitFor();
    assert.match(await summary.textContent(), /\b0 mistake/, "the pedal held the chord for its length");
    assert.deepEqual(errors, []);
    console.log("Sustain pedal: it holds played and written notes, a note it holds is not too short, and a lone \"Ped.\" is renewed.");
} finally {
    await browser.close();
}
