import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const panelsKey = "pianomapper-panel-visibility-v1";
const optionsKey = "pianomapper-options-v1";
const cards = ["Staff", "Piano", "Loaded score", "Free play", "Timing", "Practice"];
const rhythm = "Note reading Practice: Rhythm";
// The measures belong to the score, and the grand staff shows quarter notes instead of the chosen rhythm.
const notCompared = ["Loaded score: From measure", "Loaded score: To measure", rhythm];
// A score with one "Ped." and no other pedal sign has an option of its own.
const lonePedal = "lone-pedal";
const lonePedalScore = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
<part id="P1"><measure number="1"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
<direction><direction-type><pedal type="start"/></direction-type></direction>
<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure></part></score-partwise>`;

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const context = await browser.newContext({ viewport: { width: 1400, height: 1000 }, ignoreHTTPSErrors: true });
await context.addInitScript(key => {
    localStorage.setItem(key, JSON.stringify({ FreePlay: true, DeviceStorage: true }));
}, panelsKey);
const page = await context.newPage();

const card = name => page.locator({
    Staff: "#grand-staff-view-options", Piano: ".piano-keyboard-card", "Loaded score": ".loaded-score-card",
    "Free play": ".play-tools-card", Timing: ".timing-metronome-card", Practice: ".practice-card",
}[name]);
const scoreRow = title => page.locator(".saved-score-row", { hasText: title });
const settled = () => page.evaluate(() => new Promise(resolve => setTimeout(resolve, 250)));

// Every choice the cards show now, by card and label. A group of radio buttons counts as one choice.
const readShown = async names => {
    const choices = {};
    for (const name of names) {
        if (await card(name).count() === 0) {
            continue;
        }
        Object.assign(choices, await card(name).evaluate((root, name) => Object.fromEntries(
            // Staff view holds the tempo as well, which is Timing's and shows only on a phone.
            // Sustain is a live pedal control, and its momentary state does not belong to saved page options.
            [...root.querySelectorAll("input:not(.staff-view-tempo input, #piano-sustain), [role=combobox], button[aria-pressed], .octave-range, .staff-size-value")]
                .filter(element => element.type !== "radio" || element.checked)
                .map(element => {
                    const text = node => node?.textContent.trim().replace(/\s+/g, " ");
                    const label = element.getAttribute("aria-label") ?? element.closest(".octave-controls, .staff-size-controls")?.getAttribute("aria-label") ??
                        text(element.closest("label")?.querySelector("span") ?? element.closest("label"));
                    return element.type === "radio" ? [`${name}: ${element.closest(".labelled-picker")?.getAttribute("aria-label") ?? element.name}`, text(element.closest("label"))]
                        : [`${name}: ${label}`, element.type === "checkbox" ? element.checked
                            : element.getAttribute("aria-pressed") ?? element.value ?? text(element)];
                })), name));
    }
    return choices;
};
const tabs = ["Note reading", "Scales", "Chords"];
const openTab = async name => {
    await card("Practice").locator(".practice-picker label", { hasText: name }).first().click();
    await settled();
};
// The chosen kind of practice first, then what each kind has.
const readAll = async () => {
    const choices = await readShown(cards.slice(0, 5));
    const kinds = await readShown(["Practice"]);
    const chosen = kinds["Practice: practice-activity"];
    choices["Practice"] = chosen;
    for (const tab of tabs) {
        await openTab(tab);
        for (const [label, value] of Object.entries(await readShown(["Practice"]))) {
            if (label !== "Practice: practice-activity") {
                choices[`${tab} ${label}`] = value;
            }
        }
    }
    await openTab(chosen);
    return choices;
};

const open = async () => {
    await page.goto(url);
    await scoreRow("Ode to Joy").waitFor({ timeout: 60000 });
    await page.getByRole("button", { name: "Audio", exact: true }).click();
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await card("Piano").getByRole("button", { name: "Options", exact: true }).click();
    await page.locator("details:not([open])").evaluateAll(all => all.forEach(details => { details.open = true; }));
    await settled();
};
const openScore = async () => {
    await scoreRow("Czerny").click(); // It has repeats.
    await card("Loaded score").waitFor();
    await settled();
};
const tick = async (name, label) => {
    const box = card(name).locator("label.control-checkbox", { hasText: label }).first();
    const wasChecked = await box.locator("input").isChecked();
    await box.click();
    await settled();
    assert.equal(await box.locator("input").isChecked(), !wasChecked, label);
};
const choose = async (name, label, option) => {
    const picker = card(name).getByRole("radiogroup", { name: label, exact: true });
    if (await picker.count()) {
        const radio = picker.getByRole("radio", { name: option }).first();
        await radio.locator("..").click();
        await settled();
        assert.equal(await radio.isChecked(), true, label);
        return;
    }
    const list = card(name).getByRole("combobox", { name: label, exact: true });
    await list.click();
    // The name alone, without the hint that some options have.
    await card(name).getByRole("option").filter({ has: page.locator("span:first-child", { hasText: option }) }).first().click();
    await settled();
    assert.match((await list.innerText()).trim(), option, label);
};
const type = async (name, label, value) => {
    const field = card(name).getByRole("spinbutton", { name: label });
    await field.fill(String(value));
    await field.press("Tab");
    await settled();
    assert.equal(await field.inputValue(), String(value), label);
};
const pick = async (name, label, index = 0) => {
    await card(name).locator("label:has(input[type=radio])").filter({ hasText: label }).nth(index).click();
    await settled();
};
const assertEveryChoiceChanged = (first, changed) => {
    for (const [label, value] of Object.entries(changed)) {
        if (label in first && !notCompared.includes(label)) {
            assert.notEqual(value, first[label], `This script does not change ${label}: a new option needs a line here.`);
        }
    }
};
const saved = async () => {
    await settled();
    return page.evaluate(key => localStorage.getItem(key), optionsKey);
};

try {
    // Without a score: the live staff, the piano, the computer keyboard, the timing and the three kinds of practice.
    await open();
    assert.equal(await saved(), null, "A first visit stores no options until one is changed.");
    const first = await readAll();
    assert.deepEqual(Object.keys(first).filter(label => label.startsWith("Staff: ") && first[label] === true), ["Staff: Metronome"],
        "Of Staff view's switches only the metronome starts on.");
    assert.deepEqual([first["Staff: Keyboard octave"], first["Timing: Tempo (BPM)"]], ["C4–C5", "90"]);
    await openScore();
    const firstWithScore = await readShown(["Staff", "Loaded score"]);
    await page.getByRole("button", { name: "Unload score" }).click();
    await settled();

    await card("Staff").getByRole("button", { name: "Light mode" }).click();
    // The simple names and fingering are choices about what is shown, so they go last here.
    for (const label of ["Note names", "Simple note names", "Beat lines", "Fingering", "Simple fingering", "Note lengths", "Fixed staff height"]) {
        await tick("Staff", label);
    }
    await card("Staff").getByRole("button", { name: "Octave up" }).click({ clickCount: 2, delay: 50 });
    await card("Staff").getByRole("button", { name: "Smaller staff" }).click();
    await settled();
    await choose("Piano", "Show note names", /^C notes with octaves/);
    await choose("Piano", "Key width", /^2×$/);
    await tick("Piano", /^\s*Highlight next keys\s*$/);
    await tick("Piano", /^\s*Color keys by note\s*$/);
    await tick("Free play", "Play notes with the keyboard");
    await type("Timing", "Beats per measure", 7);
    await choose("Timing", "One beat is a", /^Eighth note/);
    await type("Timing", "Tempo (BPM)", 84);
    await choose("Timing", "On-time tolerance", /^Relaxed/);
    await choose("Timing", "Click volume", /^Medium/);
    await choose("Timing", "Click timbre", /^Bright/);
    await choose("Timing", "Beat grouping", /^3 \+ 2 \+ 2/);

    await tick("Practice", "Coach hints");
    await tick("Practice", "Restart the current exercise");
    await type("Practice", "Seconds before the next exercise starts", 25);
    await type("Practice", "Seconds before the current exercise restarts", 4);
    await choose("Practice", "Staff", /^Bass/);
    await choose("Practice", "Range", /^One octave/);
    await choose("Practice", "Pattern", /interval/i);
    await choose("Practice", "Interval", /./);
    await choose("Practice", "Length", /^16 notes/);
    await choose("Practice", "Mode", /^Pitch \+ rhythm/);
    await choose("Practice", "Pacing", /^Play along/);
    await choose("Practice", "Rhythm", /3\/4/);
    await type("Practice", "Tempo", 75);
    await choose("Practice", "Metronome", /^Count-in only/);
    await choose("Practice", "Staff", /^Both$/);
    await tick("Practice", "Hands together");
    await openTab("Scales");
    await pick("Practice", /^\s*Harmonic minor/);
    await pick("Practice", /^\s*B♭|B♭ harmonic minor/);
    await pick("Practice", /^\s*Both hands\s*$/);
    await pick("Practice", /^\s*2 octaves\s*$/, 0);
    await pick("Practice", /^\s*2 octaves\s*$/, 1);
    await choose("Practice", "Mode", /^Pitch \+ hold \+ rhythm/);
    await choose("Practice", "Pacing", /^Play along/);
    await type("Practice", "Tempo", 90);
    await choose("Practice", "Metronome", /^Off/);
    await openTab("Chords");
    await choose("Practice", "Chord pattern", /^Pop progression/);
    await choose("Practice", "Chord hands", /^Left hand/);
    await choose("Practice", "Play as", /^Arpeggios/);
    await pick("Practice", /^\s*E♭/);
    await choose("Practice", "Mode", /^Pitch \+ rhythm/);
    await choose("Practice", "Pacing", /^Play along/);
    await type("Practice", "Tempo", 50);
    // Last, for while it is off no other choice about the metronome can be changed.
    await tick("Staff", "Metronome");

    const changed = await readAll();
    assertEveryChoiceChanged(first, changed);
    await saved();
    await open();
    assert.deepEqual(await readAll(), changed, "A reload keeps every choice.");
    assert.equal(await page.locator(".score-sheet-light").count(), 0);
    assert.equal(await card("Piano").locator(".piano-key-label").count(), 8);
    await openTab("Note reading");
    await choose("Practice", "Staff", /^Bass$/);
    assert.equal((await readShown(["Practice"]))["Practice: Rhythm"], "3/4 time", "The rhythm behind the grand staff is kept.");
    await choose("Practice", "Staff", /^Both$/);
    await openTab("Chords");

    // Hiding the piano does not forget them either.
    await card("Piano").getByRole("button", { name: "Hide" }).click();
    await page.getByRole("button", { name: "Panels" }).click();
    await page.locator("#panel-menu").getByRole("checkbox", { name: "88-key piano" }).check();
    await page.keyboard.press("Escape");
    assert.equal(await card("Piano").locator(".piano-key-label").count(), 8);
    await card("Piano").getByRole("button", { name: "Options", exact: true }).click();
    const keyHint = card("Piano").getByRole("checkbox", { name: "Highlight next keys", exact: true });
    assert.equal(await keyHint.isChecked(), true, "Hiding and showing the piano keeps next-key highlighting.");

    // A score adds the choices of its card. Its meter and tempo are its own and replace only what is shown.
    await openScore();
    const shared = await readShown(["Staff"]);
    assert.equal(shared["Staff: Fixed staff height"], undefined, "Fixed height is a free-play option.");
    for (const label of ["Note names", "Simple note names", "Beat lines", "Fingering", "Simple fingering", "Note lengths", "Metronome"]) {
        assert.equal(shared[`Staff: ${label}`], changed[`Staff: ${label}`], `${label} keeps its free-play choice in a loaded score.`);
    }
    assert.equal(shared["Staff: Staff size"], "75%", "The staff size is for free play and scores.");
    assert.equal(await keyHint.isChecked(), true, "Next-key highlighting keeps its free-play choice in a loaded score.");
    const nextKeys = card("Piano").locator(".piano-key-next");
    await nextKeys.first().waitFor();
    await keyHint.uncheck();
    await nextKeys.first().waitFor({ state: "detached" });
    await keyHint.check();
    await nextKeys.first().waitFor();
    await type("Staff", "Measures per page", 3);
    await choose("Loaded score", "Playback staff", /^Treble/);
    await tick("Staff", "Metronome");
    await tick("Loaded score", "Play with click");
    await tick("Staff", "Metronome");
    await tick("Loaded score", "Follow repeats and jumps");
    await choose("Loaded score", "Note checking", /^Pitch \+ hold with cursor/);
    await choose("Loaded score", "Practice staff", /^Bass/);
    await tick("Loaded score", "Play other staff");
    await choose("Loaded score", "Other staff volume", /^Quiet/);
    await tick("Loaded score", "Repeat passage when correct");
    await type("Timing", "Tempo (BPM)", 61);
    const changedWithScore = await readShown(["Staff", "Loaded score"]);
    assertEveryChoiceChanged(firstWithScore, changedWithScore);
    const pedalThroughout = card("Loaded score").getByRole("checkbox", { name: "Pedal the whole piece", exact: true });
    assert.equal(await pedalThroughout.count(), 0, "Czerny has no pedal sign.");
    await page.locator('[aria-controls="score-options"]').click();
    await page.locator("#score-file").setInputFiles({
        name: `${lonePedal}.musicxml`, mimeType: "application/xml", buffer: Buffer.from(lonePedalScore),
    });
    await pedalThroughout.waitFor();
    assert.equal(await pedalThroughout.isChecked(), true);
    await tick("Loaded score", "Pedal the whole piece");
    await page.getByRole("button", { name: "Save score", exact: true }).click();
    await scoreRow(lonePedal).waitFor();
    await saved();
    await open();
    assert.deepEqual(await readAll(), changed, "A score's own tempo does not become the tempo of free play.");
    await openScore();
    assert.deepEqual(await readShown(["Staff", "Loaded score"]), changedWithScore, "A reload keeps the score card's choices.");
    await scoreRow(lonePedal).click();
    await pedalThroughout.waitFor();
    assert.equal(await pedalThroughout.isChecked(), false, "Also the choice that only some scores have.");

    // The page starts with the stored choices, so it never shows the white staff first.
    await page.addInitScript(() => {
        window.sheets = new Set();
        new MutationObserver(() => {
            const sheet = document.querySelector(".score-sheet");
            if (sheet) {
                window.sheets.add(sheet.className.trim());
            }
        }).observe(document, { subtree: true, childList: true, attributes: true, attributeFilter: ["class"] });
    });
    await open();
    assert.deepEqual(await page.evaluate(() => [...window.sheets]), ["score-sheet"]);

    // Neither a reload nor a choice that is taken back writes over the rest.
    const stored = await saved();
    await tick("Staff", "Beat lines");
    assert.notEqual(await saved(), stored);
    await tick("Staff", "Beat lines");
    assert.equal(await saved(), stored);

    const download = page.waitForEvent("download");
    await page.getByRole("button", { name: "Export backup" }).click();
    const backup = await (await download).path();

    // An unreadable value starts the page with the defaults.
    await page.evaluate(async () => (await import("/js/local-library.js")).writePreference("options", "{\"IsLightMode\":5,\"Octave\":99}"));
    await open();
    assert.deepEqual(await readAll(), first);

    // Restoring a backup puts its choices on the open page.
    await page.locator(".storage-card input[type=file]").setInputFiles({
        name: "options.pmb", mimeType: "application/octet-stream", buffer: await readFile(backup),
    });
    await page.getByRole("checkbox", { name: "Apply backed-up preferences" }).check();
    await page.getByRole("button", { name: "Confirm restore" }).click();
    await page.getByText("Restore complete.").waitFor();
    assert.deepEqual(await readAll(), changed, "A backup brings the choices back.");
    assert.equal(await saved(), stored);
    console.log("Page option checks passed.");
} finally {
    await browser.close();
}
