import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer.");
const history = await readFile(new URL("../Fixtures/sight-reading-history-v3.json", import.meta.url), "utf8");

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, hasTouch: true });
    await context.addInitScript(history => {
        localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({
            Notation: true, Progress: true, LoadedScore: true, TimingAndMetronome: true,
        }));
        localStorage.setItem("pianomapper-sight-reading-history-v1", history);
        Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" });
    }, history);
    const page = await context.newPage();
    await page.goto(url);
    const score = page.locator(".saved-score-row", { hasText: "Czerny" });
    await score.first().click({ timeout: 60000 });
    await page.locator(".loaded-score-card").waitFor();
    await page.locator("details.control-card:not([hidden])").evaluateAll(cards => cards.forEach(card => { card.open = true; }));

    const practice = page.locator(".practice-card");
    const choose = async (group, option) => {
        const radio = group.getByRole("radio", { name: option, exact: true });
        await radio.locator("..").click();
        await page.waitForFunction(input => input.checked, await radio.elementHandle());
    };
    const mode = async option => {
        await practice.getByRole("combobox", { name: "Mode" }).click();
        await page.getByRole("option", { name: option }).first().click();
    };

    // The combined staff choice keeps the last single staff behind Both, also when Rhythm only temporarily ignores Both.
    const staff = practice.getByRole("radiogroup", { name: "Staff", exact: true });
    await choose(staff, "Bass");
    await choose(staff, "Both");
    await mode(/Rhythm only/);
    assert.ok(await staff.getByRole("radio", { name: "Both" }).isDisabled());
    assert.ok(await staff.getByRole("radio", { name: "Bass" }).isChecked());
    await choose(staff, "Treble");
    await mode(/^Pitch \+ rhythm/);
    assert.ok(await staff.getByRole("radio", { name: "Both" }).isChecked());
    await choose(staff, "Treble");

    const pacing = practice.getByRole("radiogroup", { name: "Pacing" });
    const waiting = pacing.getByRole("radio", { name: "Wait for me" });
    await waiting.focus();
    await waiting.press("ArrowRight");
    await page.waitForFunction(input => input.checked, await pacing.getByRole("radio", { name: "Play along", exact: true }).elementHandle());

    const fingering = page.locator(".fingering-tools-card");
    await fingering.getByText("Edit fingering", { exact: true }).click();
    await fingering.getByRole("combobox", { name: "Note", exact: true }).click();
    await page.getByRole("option").nth(1).click();
    await fingering.getByRole("button", { name: "3", exact: true }).click();
    assert.equal(await fingering.getByRole("button", { name: "3", exact: true }).getAttribute("aria-pressed"), "true");

    const progress = page.locator(".progress-card");
    await progress.getByRole("heading", { level: 3 }).first().waitFor();
    await progress.getByText("Charts", { exact: true }).click();
    await choose(progress.getByRole("radiogroup", { name: "Kind of practice" }), "Scales");
    await progress.locator("summary", { hasText: "Guided path" }).click();

    // A segmented field follows the same label, colour and height conventions as the existing input fields.
    const inspect = async at => {
        const problems = await page.evaluate(() => {
            const referenceField = document.querySelector(".practice-card .timing-field:has(.dropdown-select-control)");
            const reference = referenceField.querySelector(".dropdown-select-control");
            const referenceLabel = referenceField.querySelector(":scope > span");
            const inputHeight = reference.getBoundingClientRect().height;
            const inputStyle = getComputedStyle(reference);
            const labelStyle = getComputedStyle(referenceLabel);
            return [...document.querySelectorAll(".labelled-picker")]
                .filter(picker => picker.checkVisibility())
                .flatMap(picker => {
                    const frame = picker.querySelector(".segmented-picker-options");
                    const box = frame.getBoundingClientRect();
                    const caption = picker.querySelector(".segmented-picker-caption");
                    const captionBox = caption?.getBoundingClientRect();
                    const captionStyle = caption && getComputedStyle(caption);
                    const frameStyle = getComputedStyle(frame);
                    const options = [...frame.children].filter(option => option.checkVisibility());
                    const rows = new Set(options.map(option => Math.round(option.getBoundingClientRect().top))).size;
                    const issues = [];
                    if (captionBox?.bottom >= box.top || Math.abs(captionBox?.left - box.left) > 1 ||
                        getComputedStyle(picker).borderTopWidth !== "0px" || getComputedStyle(picker).backgroundColor !== "rgba(0, 0, 0, 0)") {
                        issues.push("caption is inside or beside the control");
                    }
                    if (caption && (captionStyle.color !== labelStyle.color || captionStyle.fontSize !== labelStyle.fontSize ||
                        captionStyle.fontWeight !== labelStyle.fontWeight)) {
                        issues.push("caption differs from field labels");
                    }
                    if (!caption && Math.abs(box.top - picker.getBoundingClientRect().top) > 0.5) {
                        issues.push("space is left for a caption that is not there");
                    }
                    if (frameStyle.backgroundColor !== inputStyle.backgroundColor ||
                        frameStyle.borderTopColor !== inputStyle.borderTopColor ||
                        frameStyle.borderTopLeftRadius !== inputStyle.borderTopLeftRadius) {
                        issues.push("frame differs from input styling");
                    }
                    if (rows === 1 && Math.abs(box.height - inputHeight) > 1 || rows > 1 && box.height > inputHeight * rows + 1) {
                        issues.push(`frame is ${box.height}px high in ${rows} row(s), input is ${inputHeight}px`);
                    }
                    if (box.left < -1 || box.right > innerWidth + 1 || frame.scrollWidth > frame.clientWidth + 1) {
                        issues.push("frame overflow");
                    }
                    for (const option of options) {
                        const bounds = option.getBoundingClientRect();
                        if (bounds.width < 43.5 || bounds.height < 32 || bounds.left < box.left || bounds.right > box.right + 1 ||
                            option.scrollWidth > option.clientWidth + 1 || option.scrollHeight > option.clientHeight + 1) {
                            issues.push(option.textContent.trim());
                        }
                        if (option.matches("label:has(input:checked), button[aria-pressed=true]") &&
                            getComputedStyle(option).borderTopColor !== "rgb(255, 123, 213)") {
                            issues.push("selected option lacks the magenta outline");
                        }
                    }
                    return issues.length ? [{ name: picker.getAttribute("aria-label") ?? caption.textContent.trim(), issues }] : [];
                });
        });
        assert.deepEqual(problems, [], at);
    };

    for (const [width, height] of [[1440, 900], [768, 900], [390, 844], [320, 568], [844, 390]]) {
        await page.setViewportSize({ width, height });
        await page.getByRole("button", { name: "Audio", exact: true }).click();
        const sound = page.getByRole("group", { name: "Sound source" });
        assert.ok(await sound.getByRole("button", { name: "MIDI piano" }).isDisabled());
        await inspect(`${width} × ${height} with audio options and note reading`);
        await page.keyboard.press("Escape");
        // Next step names its switch between the paths. The section's switch stands under a title that does.
        const paths = progress.getByRole("radiogroup", { name: "Guided path", exact: true }).filter({ visible: true });
        assert.deepEqual(await paths.locator(".segmented-picker-caption").allTextContents(), ["Guided path"]);
        assert.equal(await paths.count(), width > 896 ? 1 : 2);

        for (const activity of ["Scales", "Chords", "Note reading"]) {
            await practice.getByRole("radiogroup", { name: "Practice activity" }).getByText(activity, { exact: true }).click();
            await inspect(`${width} × ${height} ${activity}`);
        }
    }

    console.log("The segmented fields match input styling and caption placement, fit desktop and mobile, and preserve keyboard and pointer behavior.");
} finally {
    await browser.close();
}
