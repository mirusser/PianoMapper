import assert from "node:assert/strict";
import { createRequire } from "node:module";

// Where the staff and its title stand, where the page stands after a run starts or a score opens, and which keys the 88-key piano
// shows while it is wider than its card.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true };
const windows = [[360, 780, touch], [360, 660, touch], [764, 340, touch], [1400, 900], [1400, 1300]];
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });

// Not by the message, which a page that is still loading can replace.
const enableAudio = async page => {
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    await page.locator(".sound-source-picker button:enabled").first().waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
};
// The .NET tools in a debug build ask for this file, which only `dotnet watch` has.
const isMissingToolFile = message => message.location().url.endsWith("/_framework/dotnet-browser-tools/hot-reload-settings.json");
const open = async ([width, height, options], { panels = {}, reducedMotion } = {}) => {
    const context = await browser.newContext({ ...options, reducedMotion, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(panels => {
        localStorage.setItem("pianomapper-panel-visibility-v1", panels);
    }, JSON.stringify({ Progress: true, ...panels }));
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", error => page.errors.push(error.message));
    page.on("console", message => message.type() === "error" && !isMissingToolFile(message) && page.errors.push(message.text()));
    await page.goto(url);
    await enableAudio(page);
    return page;
};
const close = async page => {
    assert.deepEqual(page.errors, []);
    await page.context().close();
};

// The page's parts in the window, once it stands still.
const place = page => page.evaluate(async () => {
    for (let last = -1, still = 0; still < 10; still = scrollY === last ? still + 1 : 0) {
        last = scrollY;
        await new Promise(requestAnimationFrame);
    }
    const box = selector => {
        const element = document.querySelector(selector);
        const { top, bottom } = element?.checkVisibility() ? element.getBoundingClientRect() : {};
        return { top, bottom };
    };
    return {
        scrollY, windowHeight: innerHeight, panel: box(".visualization-panel"), rows: box(".piano-canvas-stack"),
        firstRow: box(".score-canvas-layer"), keys: box(".full-piano-keyboard"),
        arrows: box(".full-piano-keyboard-scroll + .piano-key-navigation"),
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
});
const isInView = ({ top, bottom }, windowHeight) => top >= -0.5 && bottom <= windowHeight + 0.5;
const fits = (top, bottom, windowHeight) => bottom - top <= windowHeight;
const assertAtStaff = (seen, at, isWithoutKeys) => {
    const { windowHeight, panel, rows, firstRow, keys, arrows, overflow } = seen;
    const details = `${at}: ${JSON.stringify(seen)}`;
    if (fits(rows.top, firstRow.bottom, windowHeight)) {
        assert.ok(isInView(firstRow, windowHeight), `The first row is in view ${details}`);
    } else {
        assert.ok(Math.abs(rows.top) <= 1, `The first row with its label is higher than the window, which shows its top ${details}`);
    }
    if (!isWithoutKeys && keys.bottom !== undefined && fits(firstRow.top, keys.bottom, windowHeight)) {
        assert.ok(isInView({ top: firstRow.top, bottom: keys.bottom }, windowHeight), `Both rows and the keys are in view ${details}`);
        if (arrows.bottom !== undefined && fits(firstRow.top, arrows.bottom, windowHeight) && !fits(panel.top, keys.bottom, windowHeight)) {
            assert.ok(isInView(arrows, windowHeight), `The arrows under the keys are in view too ${details}`);
        }
    } else if (fits(panel.top, panel.bottom, windowHeight)) {
        assert.ok(isInView(rows, windowHeight), `Both rows are in view ${details}`);
    }
    assert.ok(overflow <= 0, `The page is not wider than the window ${details}`);
};

const keysInView = page => page.locator(".piano-key-range").filter({ visible: true }).innerText();
const pianoLeft = page => page.locator(".full-piano-keyboard-scroll").evaluate(scroller => scroller.scrollLeft);
// Whether the whole width of every key is in the card.
const areKeysInView = (page, pitches) => page.evaluate(pitches => {
    const card = document.querySelector(".full-piano-keyboard-scroll").getBoundingClientRect();
    return pitches.every(pitch => {
        const key = document.querySelector(`.full-piano-keyboard [data-pitch="${pitch}"]`).getBoundingClientRect();
        return key.left >= card.left - 1 && key.right <= card.right + 1;
    });
}, pitches);
const pianoStandsStill = page => page.evaluate(async () => {
    const scroller = document.querySelector(".full-piano-keyboard-scroll");
    for (let last = -1, still = 0; still < 10; still = scroller.scrollLeft === last ? still + 1 : 0) {
        last = scroller.scrollLeft;
        await new Promise(requestAnimationFrame);
    }
});
const choose = async (page, list, option) => {
    const picker = page.locator(".practice-card").getByRole("radiogroup", { name: list, exact: true });
    if (await picker.count()) {
        await picker.getByRole("radio", { name: option }).first().locator("..").click();
        return;
    }
    await page.locator(".practice-card").getByRole("combobox", { name: list, exact: true }).click();
    await page.getByRole("option", { name: option }).first().click();
};
const activity = (page, name) => page.getByRole("radiogroup", { name: "Practice activity" }).getByText(name, { exact: true }).click();
const startButton = page => page.locator(".practice-setup .button-primary");
const press = (page, pitch) => page.evaluate(async pitch => {
    const key = document.querySelector(pitch ? `.full-piano-keyboard [data-pitch="${pitch}"]` : ".piano-key-next");
    const pointer = { bubbles: true, cancelable: true, pointerId: 1, isPrimary: true, button: 0, buttons: 1 };
    key?.dispatchEvent(new PointerEvent("pointerdown", pointer));
    await new Promise(resolve => setTimeout(resolve, 40));
    key?.dispatchEvent(new PointerEvent("pointerup", { ...pointer, buttons: 0 }));
}, pitch);
const playToTheEnd = async page => {
    for (let count = 0; count < 30 && !await page.getByText("Complete:").count(); count++) {
        await press(page);
        await page.waitForTimeout(80);
    }
    await page.getByText("Complete:").first().waitFor({ timeout: 5000 });
};
const pianoOptions = page => page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true });
const showNextKeys = async page => {
    await pianoOptions(page).click();
    await page.getByRole("checkbox", { name: "Highlight next keys", exact: true }).check();
    await pianoOptions(page).click();
};
// A reading run on record in which G4 went wrong, for the drill of weak notes.
const recordWeakNote = page => page.evaluate(async () => {
    const pitch = { letter: "g", alter: 0, octave: 4 };
    const library = await import("/js/local-library.js");
    await library.appendSession(JSON.stringify({
        schemaVersion: 3, sessionId: crypto.randomUUID(), completedAt: "2026-12-01T10:00:00.0000000+00:00", presetId: "FiveNote",
        staff: "treble", mode: "pitchAndOrder", promptCount: 16, elapsedTime: "00:00:41.5000000", firstTryCorrectCount: 8,
        wrongAttemptCount: 8, pitchAttempts: [{ pitch, correctFirstTryCount: 3, attemptCount: 10 }], rhythmPreset: "Fixed",
        isGrandStaff: false, motion: "Random", pitchFirstTryCorrectCount: 8, timingMistakeCount: 0,
        noteAttempts: [{ pitch, staff: "treble", attemptCount: 10, pitchFirstTryCorrectCount: 3, responseSampleCount: 0 }], confusions: [],
    }));
});

// The staff stands at one height in free play, during an exercise and with a score, however long the title above it is.
const checkStaffKeepsItsPlace = async size => {
    const [width, height] = size;
    const page = await open(size);
    const heading = page.locator(".piece-heading");
    const command = page.locator(".run-bar-command");
    const at = `at ${width} x ${height}`;
    const measure = () => page.evaluate(() => {
        const top = selector => document.querySelector(selector).getBoundingClientRect().top + scrollY;
        return [top(".visualization-panel"), top(".score-sheet")];
    });
    assert.equal(await heading.innerHTML(), "", `Free play has an empty space above the staff ${at}`);
    const freePlay = await measure();
    // By script, because Playwright scrolls to a button that is a pixel out of view.
    await command.evaluate(button => button.click());
    await page.locator(".exercise-progress").waitFor();
    assert.deepEqual((await heading.innerText()).split(/\n+/), ["Five notes · Treble", "Pitch only · Melodic"]);
    assert.deepEqual(await measure(), freePlay, `An exercise leaves the staff where it was ${at}`);
    await command.evaluate(button => button.click());
    await page.locator(".exercise-progress").waitFor({ state: "detached" });
    assert.equal(await heading.innerHTML(), "", `The name goes with the exercise ${at}`);

    await page.locator(".saved-score-row", { hasText: "Arabesque" }).click();
    await heading.getByRole("heading", { name: "Burgmüller Arabesque (medium)" }).waitFor();
    assert.equal(await heading.locator("p").innerText(), "Op. 100 No. 2 · 33 measures · A minor");
    assert.deepEqual(await measure(), freePlay, `A score leaves the staff where it was ${at}`);
    await command.evaluate(button => button.click());
    await page.locator(".run-bar-progress", { hasText: /Count-in/ }).waitFor();
    assert.deepEqual(await measure(), freePlay, `Practice leaves the staff where it was ${at}`);
    await heading.locator("h2").evaluate(title => { title.textContent = "A very long title ".repeat(30); });
    assert.deepEqual(await measure(), freePlay, `A long title is cut off ${at}`);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `The page is not wider than the window ${at}`);
    await close(page);
};

// Every button that starts a run brings the staff back, from wherever on the page it is.
const checkStarts = async size => {
    const [width, height] = size;
    const page = await open(size);
    await recordWeakNote(page);
    await page.reload();
    await enableAudio(page);
    const progress = page.locator(".progress-card");
    const start = async (name, button) => {
        // The staff is above the button, so it is out of view now.
        await button.evaluate(button => button.scrollIntoView({ behavior: "instant", block: "start" }));
        const before = await place(page);
        await button.click();
        await page.locator(".exercise-progress").waitFor();
        await page.waitForTimeout(100);
        const after = await place(page);
        const at = `after ${name} at ${width} x ${height}`;
        assert.ok(before.rows.top < 0 && after.scrollY < before.scrollY, `The page moved up ${at}`);
        assertAtStaff(after, at);
    };
    await showNextKeys(page);
    await choose(page, "Length", "8 notes");
    await start("Start", startButton(page));
    await start("Retry same notes", page.getByRole("button", { name: "Retry same notes" }));
    await press(page, "C8");
    await playToTheEnd(page);
    await start("Retry missed notes", page.getByRole("button", { name: "Retry missed notes" }));
    await playToTheEnd(page);
    await activity(page, "Scales");
    await start("Next exercise", page.locator(".exercise-progress .button-primary"));
    await start("Start of a scale", startButton(page));
    await activity(page, "Chords");
    await start("Start of chords", startButton(page));
    await activity(page, "Note reading");
    await start("Start recommended", page.locator(".note-reading-start-actions button").nth(1));
    await start("Drill my weak notes", page.locator(".note-reading-start-actions").getByRole("button", { name: "Drill my weak notes" }));
    await start("Progress's start", progress.locator(".button-row .button-primary"));
    await start("Progress's drill", progress.getByRole("button", { name: "Drill my weak notes" }));

    // The staff header's own button, with the staff in view.
    await page.locator(".exercise-progress").getByRole("button", { name: "End exercise" }).click();
    await page.evaluate(() => {
        const { top } = document.querySelector(".score-canvas-layer").getBoundingClientRect();
        scrollBy({ top: top - 20, behavior: "instant" });
    });
    await place(page);
    // Not by comparing places, because the first exercise replaces two rows with one.
    await page.evaluate(() => {
        window.scrolls = [];
        const scroll = window.scrollTo;
        window.scrollTo = options => { window.scrolls.push(options); scroll.call(window, options); };
    });
    await page.locator(".run-bar-command").evaluate(button => button.click());
    await page.locator(".exercise-progress").waitFor();
    await page.waitForTimeout(100);
    assert.deepEqual(await page.evaluate(() => window.scrolls), [], `A start with the staff in view does not scroll at ${width} x ${height}`);
    assertAtStaff(await place(page), `after a start in view at ${width} x ${height}`, true);
    await close(page);
};

// From the top of the page the staff is in view and the keys are cut off. A touch screen moves on to them, no further than
// needed, and stays there for the next start. With a mouse the page stays where it is.
const checkStartsFromTheTop = async size => {
    const [width, height, isTouchScreen] = size;
    const page = await open(size);
    const command = page.locator(".run-bar-command");
    const progress = page.locator(".exercise-progress");
    const assertPlace = (seen, at) => {
        const { scrollY, windowHeight, rows, firstRow, keys, arrows } = seen;
        const details = `${at} at ${width} x ${height}: ${JSON.stringify(seen)}`;
        assert.ok(isInView({ top: firstRow.top, bottom: rows.bottom }, windowHeight), `The staff is in view ${details}`);
        if (isTouchScreen) {
            const piano = { top: keys.top, bottom: arrows.bottom };
            assert.ok(isInView(piano, windowHeight) && piano.bottom > windowHeight - 10, `The keys and their arrows just came into view ${details}`);
        } else {
            assert.ok(scrollY === 0 && keys.bottom > windowHeight, `The page stays although the keys are cut off ${details}`);
        }
    };
    let first;
    for (const at of ["after a start from the top", "after a second start"]) {
        // By script, because Playwright scrolls to a button that is a pixel out of view.
        await command.evaluate(button => button.click());
        await progress.waitFor();
        await page.waitForTimeout(100);
        const seen = await place(page);
        assertPlace(seen, at);
        first ??= seen;
        assert.ok(Math.abs(seen.keys.bottom - first.keys.bottom) < 1, `The second start leaves the page alone at ${width} x ${height}`);
        await progress.getByRole("button", { name: "End exercise" }).evaluate(button => button.click());
        await progress.waitFor({ state: "detached" });
    }

    // One measure of a score, which stands in a single row, counts in through the scroll.
    await loadScore(page);
    await page.getByRole("combobox", { name: "To measure" }).click();
    await page.getByRole("option", { name: "1", exact: true }).click();
    await page.evaluate(() => scrollTo({ top: 0, behavior: "instant" }));
    await place(page);
    await command.focus();
    await page.keyboard.press("Enter");
    const countIn = page.locator(".run-bar-progress", { hasText: /Count-in/ });
    await countIn.waitFor();
    assertPlace(await place(page), "after Enter from the top");
    assert.equal(await countIn.count(), 1, "The count-in goes on.");
    assert.ok(await command.evaluate(button => button === document.activeElement), "The scroll leaves the focus alone.");
    await close(page);
};

// A score picked from the list takes the page to the staff. One that stays closed does not, nor does one from a file, whose
// result is where the file was chosen.
const checkOpenedScores = async size => {
    const [width, height] = size;
    const page = await open(size);
    const rows = page.locator(".saved-score-row");
    const dialog = page.locator("#confirm-dialog[open]");
    // Brings a score to the middle of the window, clicks it and tells where the page was. By script, because Playwright
    // scrolls the page when it tries a click again.
    const pick = async row => {
        await row.evaluate(row => row.scrollIntoView({ behavior: "instant", block: "center" }));
        const { scrollY } = await place(page);
        await row.evaluate(row => row.click());
        return scrollY;
    };
    const loadedTitle = page.locator("#loaded-score-heading + span");
    for (const [name, row] of [["the first score", rows.first()], ["the last score", rows.last()]]) {
        const title = await row.locator("strong").innerText();
        const from = await pick(row);
        await loadedTitle.filter({ hasText: title }).waitFor();
        await page.waitForTimeout(1000);
        const seen = await place(page);
        assert.ok(seen.scrollY < from, `The page moved up to ${name} at ${width} x ${height}`);
        assertAtStaff(seen, `after opening ${name} at ${width} x ${height}`);
    }

    await startButton(page).click();
    await page.locator(".exercise-progress").waitFor();
    await place(page);
    await press(page, "C8");
    const from = await pick(rows.first());
    await dialog.getByRole("button", { name: "Keep playing" }).evaluate(button => button.click());
    await dialog.waitFor({ state: "hidden" });
    await page.waitForTimeout(300);
    assert.equal((await place(page)).scrollY, from, `The page stays when the exercise goes on at ${width} x ${height}`);
    await page.locator(".exercise-progress").getByRole("button", { name: "End exercise" }).click();

    await page.locator('[aria-controls="score-options"]').click();
    await page.locator("#score-file").evaluate(input => input.closest("section, div").scrollIntoView({ behavior: "instant", block: "center" }));
    await page.locator("#score-file").setInputFiles(new URL("../Fixtures/grand-staff-demo.musicxml", import.meta.url).pathname);
    await page.locator(".unsaved-import strong").waitFor();
    await page.waitForTimeout(300);
    const afterFile = await place(page);
    assert.ok(afterFile.firstRow.bottom < 0, `A score from a file leaves the page down at the Scores panel at ${width} x ${height}: ${JSON.stringify(afterFile)}`);
    await close(page);
};

const loadScore = async page => {
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
};

// Timed practice of a loaded score, by button and by key. The count-in would stop if the scroll took the focus away.
const checkLoadedScore = async size => {
    const [width, height] = size;
    const page = await open(size);
    await loadScore(page);
    const running = page.locator(".run-bar-progress", { hasText: /Count-in/ });
    const starts = [
        ["Start", async button => button.click()],
        ["Enter", async button => { await button.focus(); await page.keyboard.press("Enter"); }],
    ];
    for (const [name, start] of starts) {
        await page.evaluate(() => scrollTo({ top: document.documentElement.scrollHeight, behavior: "instant" }));
        const button = page.locator(".grand-staff-header .run-bar-command");
        await start(button);
        await running.waitFor();
        assertAtStaff(await place(page), `after ${name} of a loaded score at ${width} x ${height}`);
        assert.equal(await running.count(), 1, "The count-in goes on.");
        assert.ok(await button.evaluate(button => button === document.activeElement), "The scroll leaves the focus alone.");
        await button.evaluate(button => button.click());
        await running.waitFor({ state: "detached" });
    }
    await close(page);
};

// The next exercise, or the same one again, starts by itself after ten seconds, and a run that plays along counts in through
// the scroll.
const checkUnattended = async () => {
    const page = await open([360, 780, touch]);
    await showNextKeys(page);
    await choose(page, "Length", "8 notes");
    await startButton(page).click();
    await playToTheEnd(page);
    await page.locator(".page-footer").scrollIntoViewIfNeeded();
    const { scrollY } = await place(page);
    await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of 8" }).waitFor({ timeout: 15000 });
    const { scrollY: afterNext } = await place(page);
    assert.ok(Math.abs(afterNext - scrollY) < 200 && afterNext > 1500, `The next exercise leaves the page where it is: ${scrollY}, ${afterNext}`);

    // A scale, because the next one would be in another key.
    await activity(page, "Scales");
    await page.getByText("Practice feedback", { exact: true }).click();
    await page.getByLabel("Restart the current exercise").check();
    assert.equal(await page.getByLabel("Start the next exercise").isChecked(), false, "Only one of the two can be ticked.");
    await startButton(page).click();
    await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of 15" }).waitFor();
    await playToTheEnd(page);
    await page.locator(".score-auto-next-countdown", { hasText: "Restart in" }).waitFor();
    await page.locator(".page-footer").scrollIntoViewIfNeeded();
    const { scrollY: beforeRestart } = await place(page);
    await page.locator(".exercise-progress-summary", { hasText: "Progress: 0 of 15" }).waitFor({ timeout: 15000 });
    const { scrollY: afterRestart } = await place(page);
    assert.ok(Math.abs(afterRestart - beforeRestart) < 200, `The restart leaves the page where it is: ${beforeRestart}, ${afterRestart}`);
    await page.locator('.piano-key-next[data-pitch="C4"]').waitFor();
    await activity(page, "Note reading");

    await choose(page, "Mode", /rhythm/i);
    await choose(page, "Pacing", /play along/i);
    await startButton(page).click();
    await page.waitForTimeout(100);
    assertAtStaff(await place(page), "after the start of a run that plays along");
    // Entrances pass by only while the run goes on.
    await page.locator(".exercise-progress-summary", { hasText: /Progress: [1-9] of 8/ }).waitFor({ timeout: 15000 });
    await close(page);
};

const checkPiano = async size => {
    const [width] = size;
    const page = await open(size);
    const scroller = page.locator(".full-piano-keyboard-scroll");
    const lower = page.getByRole("button", { name: "Lower keys" });
    const higher = page.getByRole("button", { name: "Higher keys" });
    const middleOf = pitch => page.evaluate(pitch => {
        const card = document.querySelector(".full-piano-keyboard-scroll").getBoundingClientRect();
        const key = document.querySelector(`.full-piano-keyboard [data-pitch="${pitch}"]`).getBoundingClientRect();
        return (key.left + key.right) / 2 - (card.left + card.right) / 2;
    }, pitch);
    assert.ok(Math.abs(await middleOf("C4")) < 2, `A first visit has middle C in the middle at ${width} px.`);
    assert.deepEqual([await lower.isVisible(), await lower.getAttribute("title"), await higher.getAttribute("title")], [true, "Lower keys", "Higher keys"]);

    // The range decides, not the notes: every exercise with these settings has the piano at the same place.
    await showNextKeys(page);
    await choose(page, "Length", "8 notes");
    const places = new Set();
    for (let count = 0; count < 4; count++) {
        await startButton(page).click();
        await page.locator(".exercise-progress").waitFor();
        await place(page);
        places.add(await pianoLeft(page));
    }
    assert.equal(places.size, 1, `The first note does not move the piano: ${[...places]}`);
    assert.ok(await areKeysInView(page, ["C4", "G4"]), "The five notes are in view.");
    for (let count = 0; count < 8; count++) {
        await press(page);
        assert.ok(places.has(await pianoLeft(page)), "The piano stands still during a run.");
    }

    // Both hands on ledger lines: C2 to C6, which is more than a phone shows upright.
    await choose(page, "Range", /Ledger/);
    await choose(page, "Staff", "Both");
    await startButton(page).click();
    await pianoStandsStill(page);
    const cdp = await page.context().newCDPSession(page);
    await page.evaluate(() => {
        window.played = [];
        new MutationObserver(changes => changes.forEach(({ target, oldValue }) => {
            if (target.classList.contains("piano-key-active") && !oldValue.includes("piano-key-active")) {
                window.played.push(target.dataset.pitch);
            }
        })).observe(document.querySelector(".full-piano-keyboard"), { subtree: true, attributeFilter: ["class"], attributeOldValue: true });
    });
    const played = async () => {
        await page.waitForTimeout(150);
        return page.evaluate(() => window.played.splice(0));
    };
    const finger = (pitch, id) => page.evaluate(([pitch, id]) => {
        const { left, right, bottom } = document.querySelector(`.full-piano-keyboard [data-pitch="${pitch}"]`).getBoundingClientRect();
        return { x: (left + right) / 2, y: bottom - 12, id };
    }, [pitch, id]);
    const touchPiano = (type, ...touchPoints) => cdp.send("Input.dispatchTouchEvent", { type, touchPoints });
    await scroller.scrollIntoViewIfNeeded();
    for (const [pitch, arrow] of [["C2", lower], ["C6", higher]]) {
        for (let count = 0; count < 8 && !await areKeysInView(page, [pitch]); count++) {
            await arrow.tap();
            await pianoStandsStill(page);
        }
        await touchPiano("touchStart", await finger(pitch, 0));
        await touchPiano("touchEnd");
        assert.deepEqual(await played(), [pitch], `${pitch} can be reached and played at ${width} px.`);
    }

    // Several fingers, and a finger that slides over the keys, play as before and do not move the piano.
    const [first] = (await keysInView(page)).split("–");
    const octave = Number(first.at(-1)) + 1;
    const before = await pianoLeft(page);
    const [c, e, g] = [await finger(`C${octave}`, 0), await finger(`E${octave}`, 1), await finger(`G${octave}`, 2)];
    await touchPiano("touchStart", c, e, g);
    assert.deepEqual((await played()).sort(), [`C${octave}`, `E${octave}`, `G${octave}`]);
    await touchPiano("touchEnd");
    await touchPiano("touchStart", c);
    for (let step = 1; step <= 12; step++) {
        await touchPiano("touchMove", { ...c, x: c.x + (g.x - c.x) * step / 12 });
    }
    await touchPiano("touchEnd");
    assert.deepEqual(await played(), ["C", "D", "E", "F", "G"].map(letter => letter + octave), "A sliding finger plays each key.");
    assert.equal(await pianoLeft(page), before);

    // The learner's place holds when the exercise ends. A loaded score brings its own notes into view.
    await page.locator(".exercise-progress").getByRole("button", { name: "End exercise" }).click();
    await page.locator(".exercise-progress").waitFor({ state: "detached" });
    await pianoStandsStill(page);
    assert.ok(Math.abs(await pianoLeft(page) - before) <= 1, "The end of the exercise leaves the piano alone.");
    await loadScore(page);
    await pianoStandsStill(page);
    assert.ok(await areKeysInView(page, ["E4"]), "The score's notes are in view.");
    for (let count = 0; count < 8 && await higher.isEnabled(); count++) {
        await higher.tap();
        await pianoStandsStill(page);
    }
    assert.match(await keysInView(page), /–C8$/);
    assert.equal(await higher.getAttribute("aria-disabled"), "true");
    assert.ok(await page.evaluate(() => document.activeElement?.title === "Higher keys"), "The arrow keeps the focus at the end.");
    await close(page);
};

// The piano as it was wherever it fits, and the arrows once the key names make it wider than the window.
const checkPianoOnComputer = async () => {
    const page = await open([1400, 900]);
    const lower = page.getByRole("button", { name: "Lower keys" });
    assert.equal(await lower.isVisible(), false, "No arrows while the whole piano is in view.");
    assert.equal(await keysInView(page), "A0–C8");
    await pianoOptions(page).click();
    const keyOptions = () => pianoOptions(page).evaluate(button => button.getBoundingClientRect().left);
    const left = await keyOptions();
    await page.getByRole("combobox", { name: "Show note names" }).click();
    await page.getByRole("option", { name: "All notes with octaves" }).click();
    await lower.waitFor();
    assert.equal(await keyOptions(), left, "The piano's Options button stays where it is.");
    assert.ok(await areKeysInView(page, ["C4"]));
    await page.locator(".full-piano-keyboard-scroll").hover();
    await page.mouse.wheel(-100, 0);
    await pianoStandsStill(page);
    const seen = await keysInView(page);
    await lower.click();
    await pianoStandsStill(page);
    assert.notEqual(await keysInView(page), seen, "The arrow goes on from where the mouse left the piano.");
    await close(page);
};

// Without the piano, and with less motion.
const checkOtherPages = async () => {
    const page = await open([360, 780, touch], { panels: { PianoKeyboard: false }, reducedMotion: "reduce" });
    await startButton(page).click();
    await page.locator(".exercise-progress").waitFor();
    await page.waitForFunction(() => document.querySelector(".visualization-panel").getBoundingClientRect().top >= 0);
    const seen = await place(page);
    assert.ok(isInView(seen.panel, seen.windowHeight), `The staff panel is in view without the piano: ${JSON.stringify(seen)}`);
    assert.equal(await page.title(), "PianoER");
    await close(page);
};

try {
    // One page at a time: when several load at once, some never get past "Loading Pianoer…".
    for (const size of [[320, 640, touch], [540, 800, touch], ...windows, [1100, 900], [1920, 1080]]) {
        await checkStaffKeepsItsPlace(size);
    }
    for (const size of windows) {
        await checkStarts(size);
        await checkLoadedScore(size);
        await checkOpenedScores(size);
    }
    for (const size of [[360, 660, touch], [360, 780, touch], [1400, 800]]) {
        await checkStartsFromTheTop(size);
    }
    await checkUnattended();
    await checkPiano([360, 780, touch]);
    await checkPiano([764, 340, touch]);
    await checkPianoOnComputer();
    await checkOtherPages();
    console.log("The staff keeps its place under its title. Every start and every score from the list brings the staff into view, with the keys where both fit, and the piano shows the keys in use.");
} finally {
    await browser.close();
}
