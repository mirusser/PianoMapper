import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper.");

// A field for a whole number from 1 up: typing and pasting anything else changes nothing, and what is left is clamped.
const checkPositiveInteger = async (page, field, label, value, minimum, maximum) => {
    await field.fill(value);
    await field.press("Tab");
    await field.focus();
    await field.press("End");
    for (const key of ["e", ".", "-", "+"]) {
        await field.press(key);
        assert.equal(await field.inputValue(), value, `${label} rejects ${key}`);
    }
    for (const invalid of ["2.5", "-8", "1e2", "abc"]) {
        await field.selectText();
        await page.evaluate(text => navigator.clipboard.writeText(text), invalid);
        await field.press("Control+V");
        assert.equal(await field.inputValue(), value, `${label} rejects pasted ${invalid}`);
    }
    const outline = await field.evaluate(input => getComputedStyle(input).outlineColor);
    assert.equal(outline, "rgb(255, 123, 213)", `${label} uses the magenta focus outline`);
    for (const [typed, expected] of [["0", minimum], ["0", minimum], ["999", maximum], ["", maximum], [value, value]]) {
        await field.fill(typed);
        await field.press("Tab");
        await page.waitForFunction(([input, expected]) => input.value === expected, [await field.elementHandle(), expected]);
        assert.equal(await field.inputValue(), expected, `${label} commits ${expected}`);
    }
    await field.focus();
    await field.press("ArrowUp");
    assert.equal(await field.inputValue(), String(Number(value) + 1), `${label} retains native stepping`);
    await field.selectText();
    await page.evaluate(text => navigator.clipboard.writeText(text), value);
    await field.press("Control+V");
    await field.press("Tab");
    assert.equal(await field.inputValue(), value, `${label} accepts pasted digits`);
};

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    const context = await browser.newContext({
        viewport: { width: 1440, height: 900 },
        permissions: ["clipboard-read", "clipboard-write"],
        ignoreHTTPSErrors: true,
    });
    const page = await context.newPage();
    page.on("pageerror", error => console.error(error.message));
    await page.goto(url);
    const timing = page.locator(".timing-metronome-card");
    await timing.locator(":scope > summary").click({ timeout: 60000 });

    for (const [label, value, minimum, maximum] of [
        ["Beats per measure", "4", "1", "12"],
        ["Tempo (BPM)", "120", "30", "300"],
    ]) {
        const field = timing.getByRole("spinbutton", { name: label });
        await checkPositiveInteger(page, field, label, value, minimum, maximum);
    }

    assert.equal(await timing.getByText("Tap four steady beats to set the tempo.").count(), 0);
    assert.equal(await timing.getByText("Understand the timing controls").count(), 0);

    const timeGrid = timing.getByRole("region", { name: "Time grid" });
    const manual = timing.getByRole("region", { name: "Manual metronome" });
    assert.equal(await timeGrid.getByRole("button", { name: /Tap tempo/ }).count(), 1, "Tap tempo belongs to the time grid.");
    assert.equal(await manual.getByRole("button", { name: "Start metronome" }).count(), 1);

    const assertCompactLayout = async () => {
        for (const button of ["button.metronome-toggle", ".metronome-actions button"]) {
            const fills = await timing.locator(button).evaluate(element => {
                const parent = element.parentElement;
                const style = getComputedStyle(parent);
                const width = parent.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
                return Math.abs(element.getBoundingClientRect().width - width) <= 1;
            });
            assert.ok(fills, `${button} fills its row at ${page.viewportSize().width}px`);
        }

        const layout = await timing.evaluate(card => {
            const box = selector => card.querySelector(selector).getBoundingClientRect();
            const tap = box(".metronome-actions button");
            const toggle = box(".metronome-toggle");
            const metronome = card.querySelector(".metronome-controls");
            const style = getComputedStyle(metronome);
            const fields = [...card.querySelectorAll(".timing-grid-section .timing-field")].map(field => field.getBoundingClientRect());
            const firstRowCount = fields.filter(field => field.top === fields[0].top).length;
            const options = card.querySelector(".manual-metronome-section .timing-controls");
            const grouping = options.children[2]?.getBoundingClientRect();
            return {
                tapAfterFields: tap.top >= box(".timing-grid-section .timing-controls").bottom,
                toggleAfterFields: toggle.top >= box(".manual-metronome-section .timing-controls").bottom,
                buttonsAligned: Math.abs(tap.top - toggle.top) <= 1,
                hasInnerFrame: parseFloat(style.borderTopWidth) > 0 || parseFloat(style.paddingTop) > 0,
                timeGridBalanced: [1, 2, 4].includes(firstRowCount),
                groupingFillsIfWrapped: !grouping || grouping.top === options.firstElementChild.getBoundingClientRect().top ||
                    Math.abs(grouping.width - options.getBoundingClientRect().width) <= 1,
                overflow: card.scrollWidth - card.clientWidth,
            };
        });
        const at = `at ${page.viewportSize().width}px`;
        assert.ok(layout.tapAfterFields && layout.toggleAfterFields, `Actions follow their settings ${at}.`);
        assert.equal(layout.hasInnerFrame, false, `The metronome action has no extra frame ${at}.`);
        assert.ok(layout.timeGridBalanced, `Time grid fields use complete rows ${at}.`);
        assert.ok(layout.groupingFillsIfWrapped, `Beat grouping fills a row when it wraps ${at}.`);
        assert.ok(layout.overflow <= 1, `The timing panel fits ${at}.`);
        if (page.viewportSize().width > 896) {
            assert.ok(layout.buttonsAligned, `The two actions share a row ${at}.`);
        }
    };

    for (const width of [1440, 1920, 1280, 1000, 768, 390, 320]) {
        await page.setViewportSize({ width, height: 900 });
        await assertCompactLayout();
    }

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByRole("button", { name: "Audio", exact: true }).click();
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
    await timing.getByRole("button", { name: "Start metronome" }).click();
    await timing.getByRole("button", { name: "Stop metronome" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Starting the metronome is quiet.");
    await assertCompactLayout();
    await timing.getByRole("button", { name: "Stop metronome" }).click();
    await timing.getByRole("button", { name: "Start metronome" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Stopping the metronome is quiet.");
    await timing.getByRole("button", { name: "Tap tempo (0/4)" }).click();
    await timing.getByRole("button", { name: "Tap tempo (1/4)" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Tap progress appears on the button only.");

    for (const [label, value] of [["Beats per measure", "7"], ["Tempo (BPM)", "84"]]) {
        const field = timing.getByRole("spinbutton", { name: label });
        await field.fill(value);
        await field.press("Tab");
        assert.equal(await field.inputValue(), value, `${label} accepts a new positive integer`);
    }
    await timeGrid.getByRole("combobox", { name: "One beat is a" }).click();
    await timeGrid.getByRole("option", { name: /Eighth note/ }).click();
    await manual.getByRole("radiogroup", { name: "Beat grouping" }).waitFor();
    for (const width of [1440, 1000, 390]) {
        await page.setViewportSize({ width, height: 900 });
        await assertCompactLayout();
    }
    await page.setViewportSize({ width: 1440, height: 900 });
    await timing.getByText("7/8 · 84 BPM").waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Ordinary timing changes are quiet.");
    await page.waitForFunction(() => {
        const options = JSON.parse(localStorage.getItem("pianomapper-options-v1") ?? "{}");
        return options.BeatsPerMeasure === 7 && options.BeatNote === 8 && options.Tempo === 84;
    });
    await page.close();
    const reopened = await context.newPage();
    reopened.on("pageerror", error => console.error(error.message));
    await reopened.goto(url);
    const restoredTiming = reopened.locator(".timing-metronome-card");
    await restoredTiming.locator(":scope > summary").click({ timeout: 60000 });
    await restoredTiming.getByText("7/8 · 84 BPM").waitFor();
    assert.equal(await restoredTiming.getByRole("spinbutton", { name: "Beats per measure" }).inputValue(), "7");
    assert.equal(await restoredTiming.getByRole("spinbutton", { name: "Tempo (BPM)" }).inputValue(), "84");
    await restoredTiming.getByRole("radiogroup", { name: "Beat grouping" }).waitFor();

    // Staff view's field follows the same rules with a score on the staff.
    await reopened.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await reopened.getByRole("button", { name: "Staff view", exact: true }).click();
    const measuresPerPage = reopened.getByRole("spinbutton", { name: "Measures per page" });
    await checkPositiveInteger(reopened, measuresPerPage, "Measures per page", "5", "1", "12");

    // So does the tempo on the staff, which a phone shows in Staff view, and the one of an exercise.
    const headerTempo = reopened.locator(".grand-staff-header").getByRole("spinbutton", { name: "Tempo (BPM)" });
    await checkPositiveInteger(reopened, headerTempo, "The staff header's tempo", "96", "30", "300");
    const practice = reopened.locator(".practice-card");
    await practice.getByRole("combobox", { name: "Mode", exact: true }).click();
    await practice.getByRole("option", { name: /^Pitch \+ rhythm/ }).click();
    const exerciseTempo = practice.getByRole("spinbutton", { name: /^Tempo/ });
    await checkPositiveInteger(reopened, exerciseTempo, "The exercise's tempo", "72", "30", "200");
    await practice.getByText("Practice feedback", { exact: true }).click();
    for (const label of ["Seconds before the next exercise starts", "Seconds before the current exercise restarts"]) {
        await checkPositiveInteger(reopened, practice.getByRole("spinbutton", { name: label }), label, "10", "1", "600");
    }
    await reopened.setViewportSize({ width: 360, height: 780 });
    const staffViewTempo = reopened.locator(".staff-view-tempo").getByRole("spinbutton", { name: "Tempo (BPM)" });
    await checkPositiveInteger(reopened, staffViewTempo, "Staff view's tempo", "96", "30", "300");
    await checkPositiveInteger(reopened, exerciseTempo, "The exercise's tempo on a phone", "72", "30", "200");

    // Starting the metronome, here or above the staff, playing to it and stopping it again keep the panel's size and move
    // nothing in it, below it or on the screen.
    for (const [width, height] of [[1280, 800], [764, 360], [360, 780]]) {
        const isPhone = width < 1000;
        const played = await browser.newContext({
            viewport: { width, height }, isMobile: isPhone, hasTouch: isPhone, ignoreHTTPSErrors: true,
        });
        await played.addInitScript(() => {
            localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ TimingAndMetronome: true }));
            // A MIDI piano whose keys the script presses, connected in an earlier visit.
            const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
            window.pressMidiKey = (isDown, note) =>
                input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
            navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
            const query = navigator.permissions.query.bind(navigator.permissions);
            navigator.permissions.query = permission =>
                permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        });
        const page = await played.newPage();
        page.on("pageerror", error => console.error(error.message));
        await page.goto(url);
        const staffMetronome = page.locator("#staff-metronome:enabled");
        await staffMetronome.waitFor({ timeout: 60000 });
        const timing = page.locator(".timing-metronome-card");
        await timing.locator(":scope > summary").click();
        const start = timing.getByRole("button", { name: "Start metronome" });
        const stop = timing.getByRole("button", { name: "Stop metronome" });
        await start.scrollIntoViewIfNeeded();
        const measure = () => timing.evaluate(card => {
            const next = [...document.querySelectorAll("details")]
                .find(other => other.compareDocumentPosition(card) === Node.DOCUMENT_POSITION_PRECEDING && other.checkVisibility());
            const controls = card.querySelectorAll("button, input, legend, .segmented-picker-options, dt");
            return [scrollY, document.documentElement.scrollHeight, ...[card, next, ...controls].flatMap(element => {
                const { left, top, width, height } = element.getBoundingClientRect();
                return [left, top + scrollY, width, height].map(Math.round);
            })];
        });
        const feedback = timing.locator(".tempo-feedback");
        const rested = await measure();
        for (const [name, press] of [["Its button", start], ["The metronome above the staff", staffMetronome]]) {
            // The latter is out of view, and Playwright would scroll to it.
            await press.dispatchEvent("click");
            await stop.waitFor();
            assert.deepEqual(await measure(), rested, `${name} starts it and moves nothing at ${width}px.`);
            for (let key = 1; key <= 3; key++) {
                await page.evaluate(() => window.pressMidiKey(true, 60));
                await page.evaluate(() => window.pressMidiKey(false, 60));
                await feedback.getByText(new RegExp(`^\\d/${key}$`)).waitFor();
                assert.deepEqual(await measure(), rested, `Key ${key} moves nothing at ${width}px.`);
            }
            await stop.dispatchEvent("click");
            await start.waitFor();
            assert.deepEqual(await measure(), rested, `Stopping it moves nothing at ${width}px.`);
        }
        await played.close();
    }
    console.log("Timing & metronome browser checks passed.");
} finally {
    await browser.close();
}
