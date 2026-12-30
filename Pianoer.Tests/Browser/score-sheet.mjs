import assert from "node:assert/strict";
import { createRequire } from "node:module";

// The sheet of paper that the staff's rows stand on: one piece without seams, and a label row that keeps its height.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const windows = [[360, 760, touch], [764, 360, touch], [1011, 900], [1886, 1000]];
const labelHeight = 24;
const lineHeight = 1;
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });

const open = async ([width, height, options]) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", error => page.errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    return page;
};
const close = async page => {
    assert.deepEqual(page.errors, []);
    await page.context().close();
};

// Places in the scroller of the rows, which stands still while the sheet moves in it.
const measure = page => page.evaluate(() => {
    const scroller = document.querySelector(".piano-canvas-stack");
    const { left, top } = scroller.getBoundingClientRect();
    const boxes = selector => [...document.querySelectorAll(selector)].filter(element => element.checkVisibility()).map(element => {
        const box = element.getBoundingClientRect();
        return { left: box.left - left, right: box.right - left, top: box.top - top, bottom: box.bottom - top, height: box.height };
    });
    return {
        width: scroller.clientWidth, sheets: boxes(".score-sheet"), labels: boxes(".score-row-label"), canvases: boxes(".score-canvas-layer"),
        statuses: [...document.querySelectorAll(".score-row-label-current .score-row-status")].map(status => status.textContent),
    };
});

// The colors down a column of the screen left of the brace, each once in a row. The places are on the sheet.
const readColumn = async (page, top, bottom) => {
    const sheet = await page.locator(".score-sheet").boundingBox();
    const image = await page.screenshot({ clip: { x: sheet.x + 20, y: sheet.y + top, width: 2, height: bottom - top } });
    return page.evaluate(async data => {
        const picture = new Image();
        picture.src = `data:image/png;base64,${data}`;
        await picture.decode();
        const canvas = document.createElement("canvas");
        [canvas.width, canvas.height] = [picture.width, picture.height];
        const context = canvas.getContext("2d");
        context.drawImage(picture, 0, 0);
        const { data: pixels } = context.getImageData(1, 0, 1, canvas.height);
        const colors = [];
        for (let index = 0; index < pixels.length; index += 4) {
            const color = [...pixels.slice(index, index + 3)];
            // Blending rounds a channel by up to two levels, which nobody sees.
            if (!colors.at(-1)?.every((channel, place) => Math.abs(channel - color[place]) <= 2)) {
                colors.push(color);
            }
        }
        return colors.map(color => color.join());
    }, image.toString("base64"));
};

const modes = [["light", "255,255,255"], ["dark", "3,7,18"]];
const toMode = async (page, mode) => {
    const disclosure = page.getByRole("button", { name: "Staff view", exact: true });
    await disclosure.click();
    const options = page.locator("#grand-staff-view-options");
    await options.waitFor();
    const picker = options.getByRole("group", { name: "Staff theme", exact: true });
    if (await picker.isVisible()) {
        const name = mode === "light" ? "Light mode" : "Dark mode";
        const choice = picker.getByRole("button", { name, exact: true });
        for (const button of await picker.getByRole("button").all()) {
            const { width, height } = await button.boundingBox();
            assert.ok(width >= 44 && height >= 44, "Both theme choices have touch-sized targets.");
            assert.equal(await button.locator("svg").count(), 1);
        }
        await choice.click();
        await options.locator(`.staff-theme-field button[aria-label="${name}"][aria-pressed="true"]`).waitFor();
        assert.equal(await picker.locator('button[aria-pressed="true"]').count(), 1);
    } else {
        const toggle = options.getByRole("button", { name: "Light mode", exact: true });
        await toggle.waitFor({ timeout: 5000 });
        assert.equal((await toggle.innerText()).trim(), "", "The desktop theme switch shows only an icon.");
        assert.equal(await toggle.locator("svg").count(), 1);
        const { width, height } = await toggle.boundingBox();
        assert.ok(width >= 40 && Math.abs(width - height) < 0.5, "The desktop theme switch is a square control.");
        const pressed = String(mode === "light");
        if (await toggle.getAttribute("aria-pressed") !== pressed) {
            const icon = await toggle.locator("svg").innerHTML();
            await toggle.click();
            await options.locator(`.staff-theme-toggle[aria-pressed="${pressed}"]`).waitFor();
            assert.notEqual(await toggle.locator("svg").innerHTML(), icon, "The icon changes with the theme.");
        }
        assert.equal(await toggle.getAttribute("title"), mode === "light" ? "Switch to dark mode" : "Switch to light mode");
    }
    assert.equal(await page.locator(".score-sheet-light").count(), mode === "light" ? 1 : 0);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), "The staff view fits the window.");
    await disclosure.click();
    await page.locator(".score-sheet").evaluate(sheet => scrollBy({ top: sheet.getBoundingClientRect().top, behavior: "instant" }));
    await page.waitForTimeout(200);
};

// Free play has the same sheet, with nothing but the line between its rows.
const checkFreePlay = async size => {
    const at = `in free play at ${size[0]} x ${size[1]}`;
    const page = await open(size);
    const { sheets, labels, canvases } = await measure(page);
    assert.deepEqual([sheets.length, labels.length, canvases.length], [1, 0, 2], `One sheet with two rows and no labels ${at}`);
    const [sheet] = sheets;
    assert.ok(Math.abs(canvases[1].top - canvases[0].bottom - lineHeight) < 0.1, `Only a line is between the rows ${at}`);
    for (const { left, right } of canvases) {
        assert.ok(
            Math.abs(left - sheet.left - lineHeight) < 0.1 && Math.abs(sheet.right - right - lineHeight) < 0.1,
            `The rows fill the sheet inside its edge ${at}`);
    }
    for (const [mode, paper] of modes) {
        await toMode(page, mode);
        const [first, line, ...rest] = await readColumn(page, canvases[0].top + 1, canvases[1].bottom - 1);
        assert.deepEqual([first, ...rest], [paper, paper], `Only the line shows on the paper ${at} in ${mode} mode: ${line}`);
    }
    await toMode(page, "light");
    await close(page);
};

const checkSheet = async size => {
    const [width, height] = size;
    const at = `at ${width} x ${height}`;
    const page = await open(size);
    await page.locator(".saved-score-row", { hasText: "Arabesque" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    // Its note names make the canvases taller by parts of a pixel.
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await page.getByRole("checkbox", { name: "Note names", exact: true }).check();
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await page.waitForTimeout(500);

    const { width: shown, sheets, labels, canvases, statuses } = await measure(page);
    assert.equal(sheets.length, 1, `One sheet ${at}`);
    const [sheet] = sheets;
    const gap = canvases[1].top - canvases[0].bottom;
    assert.ok(Math.abs(gap - labelHeight - lineHeight) < 0.1, `Only the label and a line are between the rows ${at}: ${gap}`);
    for (const { left, right } of canvases) {
        assert.ok(
            Math.abs(left - sheet.left - lineHeight) < 0.1 && Math.abs(sheet.right - right - lineHeight) < 0.1,
            `The rows fill the sheet inside its edge ${at}`);
    }
    assert.deepEqual(labels.map(label => label.height), [labelHeight, labelHeight]);
    assert.deepEqual(statuses, ["Current"]);
    assert.deepEqual(
        await page.locator(".score-row-label > span:first-child").evaluateAll(ranges => ranges.map(range => {
            const word = range.querySelector(".score-row-label-spoken");
            return [range.textContent, range.lastChild.textContent, getComputedStyle(word).clipPath];
        })),
        [["Measures 1–5", "1–5", "inset(50%)"], ["Measures 6–10", "6–10", "inset(50%)"]],
        `The numbers show and only a screen reader gets the word ${at}`);

    // The whole sheet scrolls in one piece, up to its other edge.
    assert.equal(sheet.left, 0);
    await page.locator(".piano-canvas-stack").evaluate(scroller => { scroller.scrollLeft = scroller.scrollWidth; });
    const [scrolled] = (await measure(page)).sheets;
    assert.ok(Math.abs(scrolled.right - shown) < 1, `The sheet's right edge comes into view ${at}: ${scrolled.right} of ${shown}`);
    await page.locator(".piano-canvas-stack").evaluate(scroller => { scroller.scrollLeft = 0; });

    for (const [mode, paper] of modes) {
        await toMode(page, mode);
        // Up to the second label's text, and from under it to the sheet's edge.
        const line = await readColumn(page, canvases[0].top + 1, canvases[0].bottom + lineHeight + 4);
        assert.equal(line.length, 3, `Only the line shows on the paper between the rows ${at} in ${mode} mode: ${line.join(" / ")}`);
        assert.deepEqual([line[0], line[2]], [paper, paper], `The labels and the canvases have one paper ${at} in ${mode} mode`);
        assert.deepEqual(
            await readColumn(page, canvases[1].top - 1, sheet.bottom - lineHeight), [paper], `No seam at the end of the sheet ${at} in ${mode} mode`);
    }
    await close(page);
};

// The timing gauge joins the first label when a run starts, and later the lower row is the current one.
const checkRun = async size => {
    const [width, height] = size;
    const at = `at ${width} x ${height}`;
    const page = await open(size);
    const choose = async (list, option) => {
        await page.locator(".practice-card").getByRole("combobox", { name: list, exact: true }).click();
        await page.getByRole("option", { name: option }).first().click();
    };
    const press = () => page.evaluate(async () => {
        const key = document.querySelector('.full-piano-keyboard [data-pitch="B4"]');
        const pointer = { bubbles: true, cancelable: true, pointerId: 1, isPrimary: true, button: 0, buttons: 1 };
        key.dispatchEvent(new PointerEvent("pointerdown", pointer));
        await new Promise(resolve => setTimeout(resolve, 40));
        key.dispatchEvent(new PointerEvent("pointerup", { ...pointer, buttons: 0 }));
    });
    const start = page.locator(".practice-setup .button-primary");
    await choose("Length", "32 notes");
    await start.click();
    await page.locator(".exercise-progress").waitFor();
    const { labels: without, canvases: before } = await measure(page);
    await page.locator(".exercise-progress").getByRole("button", { name: "End exercise" }).click();
    await choose("Mode", /rhythm/i);
    await start.click();
    await page.locator(".timing-gauge").waitFor();
    for (const pressCount of [0, 1, 19]) {
        for (let count = 0; count < pressCount; count++) {
            await press();
            await page.waitForTimeout(80);
        }
        const { labels, canvases } = await measure(page);
        assert.deepEqual(labels, without, `The labels keep their place and height ${at}`);
        assert.equal(canvases[0].top, before[0].top, `The staff stays where it is ${at}`);
    }
    assert.deepEqual(
        await page.locator(".score-row-label").evaluateAll(labels => labels.map(label => label.classList.contains("score-row-label-current"))),
        [false, true],
        `The mark is on the lower row ${at}`);
    await close(page);
};

try {
    await Promise.all(windows.slice(0, 2).map(checkSheet));
    await Promise.all(windows.slice(2).map(checkSheet));
    await Promise.all(windows.slice(0, 2).map(checkFreePlay));
    await Promise.all(windows.slice(2).map(checkFreePlay));
    await Promise.all([windows[0], windows[3]].map(checkRun));
    console.log("The rows of a score and of free play stand on one sheet without seams that scrolls in one piece, and a score's labels keep their height through a run.");
} finally {
    await browser.close();
}
