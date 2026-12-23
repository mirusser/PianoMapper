import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const portrait = [[320, 640], [360, 700], [390, 760], [412, 840]];
const landscape = [[667, 340], [740, 340], [764, 340], [844, 390], [915, 412]];
const desktop = [[700, 900], [1000, 900], [1090, 900], [1280, 900], [1920, 1000]];
// The texts a run shows in turn, with the longest count and the longest grade.
const texts = [["Count-in 1 of 4", null], ["9 of 120", "Missed"], ["10 of 120", "Too short"], ["100 of 120", "Wrong pitch"], ["Accuracy 88.8%", "Wrong pitch"]];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });

// Where the staff header's parts stand in their panel, optionally with other texts in the run bar.
const measure = (page, text) => page.evaluate(text => {
    const panel = document.querySelector(".visualization-panel").getBoundingClientRect();
    const box = element => {
        const { left, top, width, height } = element.getBoundingClientRect();
        return [left - panel.left, top - panel.top, width, height].map(Math.round);
    };
    const header = document.querySelector(".grand-staff-header");
    const count = header.querySelector(".run-bar-progress");
    const grade = header.querySelector(".run-bar-grade");
    // Blazor keeps writing to its own text nodes, so they are changed in place and put back.
    const textNode = element => [...element?.childNodes ?? []].findLast(node => node.nodeType === Node.TEXT_NODE && node.data.trim());
    const written = [textNode(count), textNode(grade)].filter(Boolean).map(node => [node, node.data]);
    if (text) {
        written[0][0].data = text[0];
        written[1][0].data = text[1] ?? "";
        grade.style.display = text[1] === null ? "none" : "";
    }

    const buttons = [...header.querySelectorAll("button:not(.run-bar-command)")].map(box);
    const [left, , width] = box(header);
    const result = {
        still: {
            header: box(header),
            staff: box(document.querySelector(".score-canvas-layer")).slice(0, 2),
            heading: box(header.querySelector("h2")).slice(0, 2),
            run: box(header.querySelector(".run-bar-command")),
            grade: grade && getComputedStyle(header).display !== "grid" && !/^[CA]/.test(text?.[0])
                ? box(grade)[0] : undefined,
            buttons,
        },
        rightEdge: left + width,
        buttonsEnd: buttons.at(-1)[0] + buttons.at(-1)[2],
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
    for (const [node, original] of written) {
        node.data = original;
    }
    grade?.style.removeProperty("display");
    return result;
}, text);

const run = async (sizes, options, check) => {
    const context = await browser.newContext({ ...options, viewport: { width: 1000, height: 700 }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" }));
    const page = await context.newPage();
    const resize = async ([width, height]) => {
        await page.setViewportSize({ width, height });
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    };
    await page.goto(url);
    await page.getByRole("button", { name: "Enable audio" }).click({ timeout: 60000 });
    await page.getByText("Sound plays on this device.").waitFor({ timeout: 60000 });
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();

    const idle = new Map();
    for (const size of sizes) {
        await resize(size);
        idle.set(size, await measure(page));
        await check(page, size);
    }

    await page.getByRole("button", { name: "Start practice" }).click();
    await page.locator(".run-bar-progress", { hasText: "Count-in" }).waitFor();
    assert.deepEqual((await measure(page)).still, idle.get(sizes.at(-1)).still, "Count-in moves nothing.");
    // Nothing is played, so the first note is missed.
    await page.locator(".run-bar-grade").waitFor({ timeout: 20000 });
    for (const size of sizes) {
        await resize(size);
        const grades = new Set();
        for (const text of [undefined, ...texts]) {
            const { still: { grade, ...still }, rightEdge, buttonsEnd, overflow } = await measure(page, text);
            const { grade: _, ...before } = idle.get(size).still;
            const at = `${size[0]} px, ${text ?? "the run's own texts"}`;
            assert.deepEqual(still, before, `The staff header stands still at ${at}.`);
            assert.equal(buttonsEnd, rightEdge, `The staff buttons end at the right edge at ${at}.`);
            assert.ok(overflow <= 0, `The page is not wider than the window at ${at}.`);
            if (grade !== undefined) {
                grades.add(grade);
            }
        }
        assert.ok(grades.size <= 1, `The grade does not move as the count grows at ${size[0]} px: ${[...grades]}.`);
    }

    await page.getByRole("button", { name: "End practice" }).click();
    await page.getByRole("button", { name: "Start practice" }).waitFor();
    assert.deepEqual((await measure(page)).still, idle.get(sizes.at(-1)).still, "Ending the run moves nothing.");
    await context.close();
};

const navigation = page => page.evaluate(() => {
    const panel = document.querySelector(".grand-staff-header").getBoundingClientRect();
    const buttons = [...document.querySelectorAll(".score-page-navigation button")].map(button => {
        const { left, right, top, width, height } = button.getBoundingClientRect();
        const label = document.createRange();
        label.selectNodeContents(button);
        const lines = new Set([...label.getClientRects()].map(line => Math.round(line.top))).size;
        return { left: left - panel.left, right: panel.right - right, top, width, height, lines };
    });
    return { buttons, keys: [...document.querySelectorAll(".score-page-navigation kbd")].map(key => key.checkVisibility()) };
});

try {
    await run([...portrait, ...landscape], { isMobile: true, hasTouch: true }, async (page, [width]) => {
        const { buttons: [previous, next], keys } = await navigation(page);
        assert.ok(Math.abs(previous.top - next.top) < 0.5, `The measure buttons share a row at ${width} px.`);
        assert.ok(Math.abs(previous.width - next.width) < 0.5, `The measure buttons are equally wide at ${width} px.`);
        assert.ok(Math.abs(previous.left) < 0.5 && Math.abs(next.right) < 0.5, `The measure buttons fill the panel at ${width} px.`);
        assert.deepEqual([previous.lines, next.lines], [1, 1], `The measure buttons' labels take one line at ${width} px.`);
        assert.ok(previous.height >= 44, `The measure buttons are tall enough for a finger at ${width} px.`);
        assert.deepEqual(keys, [false, false], "A touch screen shows no keyboard keys.");
    });
    await run(desktop, {}, async (page, [width]) => {
        const { buttons: [previous, next], keys } = await navigation(page);
        assert.ok(previous.left > 100 && Math.abs(next.right) < 0.5, `The measure buttons stand at the right at ${width} px.`);
        assert.deepEqual(keys, [true, true], "A computer shows the keyboard keys.");
    });

    console.log("The staff header stands still through a run and the measure buttons fill a phone's panel.");
} finally {
    await browser.close();
}
