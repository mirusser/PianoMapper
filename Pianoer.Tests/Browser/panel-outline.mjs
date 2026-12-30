import assert from "node:assert/strict";
import { createRequire } from "node:module";

// The fine line over every panel, the strings in the lower corners of an open one, the font of the panels' titles, and the one of
// the title above the staff.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true };
const titleFont = "PianoER Title";
const pieceFont = "PianoER Piece";
// Letters of the languages that titles come in, and the signs of the exercises' names.
const letters = "jazz, Żal, ŻÓŁĆ źdźbło, Święta noc, Dvořák, Příběh, Für Elise, Straße, Œuvre à l'été, Año, Ő, Ș – “Nº 5” · F♯ B♭ E♮";
const panels = ["ImportedScore", "LoadedScore", "FreePlay", "Notation", "TimingAndMetronome", "PianoKeyboard",
    "NoteReadingExercise", "Progress", "Waveform", "FrequencySpectrum", "DeviceStorage"];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
// Every panel is on the page and folded open, with a score on the staff.
const open = async ([width, height, options], isShown = true) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(choices => {
        localStorage.setItem("pianomapper-panel-visibility-v1", choices);
        // Opening a score scrolls to the staff. The page has to stand still for the pictures: while it moves, Chromium can show
        // the page's own colour where the next part is not drawn yet.
        window.scrollTo = () => {};
    }, JSON.stringify(Object.fromEntries(panels.map(panel => [panel, isShown]))));
    const page = await context.newPage();
    await page.goto(url);
    if (isShown) {
        await page.locator(".saved-score-row").first().click({ timeout: 60000 });
        await page.locator(".loaded-score-card").waitFor();
        await foldAll(page, true);
    }
    return page;
};
const foldAll = (page, isOpen) => page.locator(".settings-card").evaluateAll(async (cards, isOpen) => {
    cards.forEach(card => { card.open = isOpen; });
    // The outline takes a moment to its new length.
    await new Promise(resolve => setTimeout(resolve, 300));
}, isOpen);

// How far the outermost string can be seen from the corner, in px: along the panel's bottom edge and up its side. The page is
// black and the panel empty meanwhile, so that whatever is not black is the panel's own.
const readCorners = async page => {
    const style = await page.addStyleTag({ content: `
        body { background: #000 !important; }
        :is(.settings-card, .visualization-panel) > * { visibility: hidden; }
        :is(.settings-card, .visualization-panel)::before, .settings-card::after { display: none; }` });
    const corners = {};
    for (const panel of await page.locator(".settings-card, .visualization-panel").all()) {
        await panel.evaluate(element => element.scrollIntoView({ block: "end", behavior: "instant" }));
        const name = await panel.locator("h2").first().textContent();
        const { x, y, width, height } = await panel.boundingBox();
        const size = { width: 150, height: Math.min(120, Math.floor(height)) };
        const top = Math.round(y + height) - size.height;
        const images = [];
        for (const left of [x, x + width - size.width]) {
            images.push((await page.screenshot({ clip: { x: Math.round(left), y: top, ...size } })).toString("base64"));
        }
        corners[name] = await page.evaluate(async images => {
            const [left, right] = await Promise.all(images.map(async (image, isRight) => {
                const picture = new Image();
                picture.src = `data:image/png;base64,${image}`;
                await picture.decode();
                const { width, height } = picture;
                const canvas = new OffscreenCanvas(width, height).getContext("2d");
                canvas.drawImage(picture, 0, 0);
                const isLit = (x, y) => {
                    const [red, green, blue] = canvas.getImageData(isRight ? width - 1 - x : x, height - 1 - y, 1, 1).data;
                    return Math.max(red, green, blue) > 5;
                };
                const last = (length, isLit) => Array.from({ length }, (_, at) => at).findLast(isLit) ?? 0;
                return { bottom: last(width, x => isLit(x, 0)), side: last(height, y => isLit(0, y)) };
            }));
            return { left, right };
        }, images);
    }
    await style.evaluate(element => element.remove());
    return corners;
};
const isWithin = (value, least, most) => value >= least && value <= most;

// The strings lie along the bottom on the left and stand up the side on the right, a little longer on a computer.
const checkStrings = async (size, { left, right }) => {
    const at = `at ${size[0]} px`;
    const page = await open(size);
    const { "Grand staff": staff, ...cards } = await readCorners(page);
    assert.deepEqual(staff, { left: { bottom: 0, side: 0 }, right: { bottom: 0, side: 0 } }, `The grand staff has no strings ${at}.`);
    assert.equal(Object.keys(cards).length, 11, `Every other panel is a card ${at}.`);
    for (const [name, corner] of Object.entries(cards)) {
        for (const [measured, expected, which] of [[corner.left, left, "left"], [corner.right, right, "right"]]) {
            for (const arm of ["bottom", "side"]) {
                // The end of a string fades out, so the last of it cannot be seen.
                assert.ok(isWithin(measured[arm], expected[arm] * 0.8, expected[arm]),
                    `${name}: the ${which} strings' ${arm} ${at} is ${measured[arm]} of ${expected[arm]} px.`);
            }
        }
    }

    // Nothing that a panel holds stands on its strings. What is in a scroll box, such as the saved scores or the piano's keys,
    // counts only as far as the box shows it: the rest has a place on the page too, but cannot be seen there.
    const covered = await page.locator(".settings-card").evaluateAll((cards, heights) => cards.flatMap(card => {
        const edge = card.getBoundingClientRect();
        return [...card.querySelectorAll("*")].filter(element => element.checkVisibility()).filter(element => {
            let { left, right, bottom, width } = element.getBoundingClientRect();
            for (let box = element.parentElement; box !== card; box = box.parentElement) {
                if (/auto|scroll/.test(getComputedStyle(box).overflow)) {
                    const shown = box.getBoundingClientRect();
                    left = Math.max(left, shown.left);
                    right = Math.min(right, shown.right);
                    bottom = Math.min(bottom, shown.bottom);
                }
            }
            return width > 0 && (left < edge.left + 7 && bottom > edge.bottom - heights.left ||
                right > edge.right - 7 && bottom > edge.bottom - heights.right || bottom > edge.bottom - 7);
        }).map(element => `${card.querySelector("h2").textContent}: ${element.className || element.tagName}`);
    }), { left: left.side, right: right.side });
    assert.deepEqual(covered, [], `The strings are clear of what the panels hold ${at}.`);

    await foldAll(page, false);
    for (const [name, corner] of Object.entries(await readCorners(page))) {
        assert.deepEqual(corner, { left: { bottom: 0, side: 0 }, right: { bottom: 0, side: 0 } }, `${name} has no strings when it is folded ${at}.`);
    }
    await page.context().close();
};

const readLine = (page, card) => page.locator(card).evaluate(async element => {
    await new Promise(resolve => setTimeout(resolve, 300));
    const { height, borderTopColor, borderTopWidth, transitionDuration } = getComputedStyle(element, "::before");
    return { height, color: borderTopColor, width: borderTopWidth, transition: transitionDuration };
});

// How far the trace of the line down a panel's left side ends above its bottom edge, in px.
const readTrace = (page, panel) => page.locator(panel).evaluate(element => {
    const { content, top, height, width, opacity } = getComputedStyle(element, "::after");
    const end = Math.round(element.getBoundingClientRect().height - parseFloat(top) - parseFloat(height)) || 0;
    return content === "none" ? null : { width, opacity, end };
});

// The line is there on every panel, reaches further down an open one, and gets lighter under a pointer on the heading.
// Only on a card, a trace of it goes on down the left side: to the strings, or to the bottom of a folded card.
const checkLine = async () => {
    const page = await open([1280, 900]);
    const quiet = "rgb(81, 67, 108)";
    for (const card of [".visualization-panel", ".practice-card"]) {
        const { height, color, width } = await readLine(page, card);
        assert.deepEqual([height, color, width], ["60px", quiet, "1px"], card);
    }
    assert.equal(await readTrace(page, ".visualization-panel"), null, "The grand staff has no line all the way down.");
    assert.deepEqual(await readTrace(page, ".practice-card"), { width: "1px", opacity: "0.5", end: 12 });
    await page.locator(".practice-card h2").hover();
    assert.equal((await readLine(page, ".practice-card")).color, "rgb(141, 121, 173)", "The heading lights the panel's line.");
    await page.locator(".practice-card .practice-picker label").first().hover();
    assert.equal((await readLine(page, ".practice-card")).color, quiet, "What is in the panel does not.");
    await page.locator(".practice-card h2").click();
    assert.equal((await readLine(page, ".practice-card")).height, "32px", "A folded panel's line is shorter.");
    assert.equal((await readTrace(page, ".practice-card")).end, 0, "The left side of a folded card has a line to the bottom.");
    await page.emulateMedia({ reducedMotion: "reduce" });
    assert.equal((await readLine(page, ".practice-card")).transition, "0s", "It changes at once with reduced motion.");
    await page.context().close();
};

// Each title is drawn in the font that comes with the app, letter by letter: what stands behind it in the list changes nothing.
const readTitles = (page, selector = ".settings-card > summary > h2", font = titleFont) => page.locator(selector).evaluateAll((titles, font) =>
    titles.filter(title => title.checkVisibility()).map(title => {
        const { fontFamily, fontStyle, height } = getComputedStyle(title);
        const canvas = document.createElement("canvas").getContext("2d");
        const [serif, monospace] = ["serif", "monospace"].map(fallback => {
            canvas.font = `${fontStyle} 700 100px "${font}", ${fallback}`;
            return canvas.measureText(title.textContent).width;
        });
        return {
            name: title.textContent, height, isOwnFont: fontFamily.startsWith(`"${font}"`) && serif === monospace &&
                [...document.fonts].some(face => face.family.includes(font) && face.status === "loaded"),
        };
    }), font);
// The letters that the box of a title cuts, on its left, upper or lower side.
const measureCutLetters = title => {
    const style = getComputedStyle(title);
    const canvas = document.createElement("canvas").getContext("2d");
    canvas.font = `${style.fontStyle} ${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;
    const [line, left] = [style.lineHeight, style.paddingLeft].map(Number.parseFloat);
    return [...title.textContent].filter(letter => {
        const ink = canvas.measureText(letter);
        const baseline = (line + ink.fontBoundingBoxAscent - ink.fontBoundingBoxDescent) / 2;
        const over = style.overflowY === "visible" ? [] : [ink.actualBoundingBoxAscent - baseline, ink.actualBoundingBoxDescent - (line - baseline)];
        return Math.max(ink.actualBoundingBoxLeft - left, ...over) > 0.5;
    });
};
// The title above the staff, with an exercise on the staff. Its space is as high as it was without one, in any font, and so
// the staff keeps its place.
const checkPieceTitle = async (page, isOwnFont, at) => {
    const measure = () => page.evaluate(() => [".piece-heading", ".visualization-panel"].map(selector => {
        const { top, height } = document.querySelector(selector).getBoundingClientRect();
        return selector === ".piece-heading" ? height : top + scrollY;
    }));
    const before = await measure();
    await page.locator(".run-bar-command").evaluate(button => button.click());
    const title = page.locator(".piece-heading > h2");
    await title.waitFor();
    assert.equal(await title.evaluate(title => getComputedStyle(title).fontStyle), "italic");
    await title.evaluate((title, letters) => { title.textContent = letters; }, letters);
    const [read] = await readTitles(page, ".piece-heading > h2", pieceFont);
    assert.equal(read.isOwnFont, isOwnFont, `The title above the staff ${isOwnFont ? "has every letter in its own font" : "goes without its font"} ${at}.`);
    assert.deepEqual(await measure(), before, `The title above the staff moves nothing ${at}.`);
    assert.deepEqual(await title.evaluate(measureCutLetters), [], `The title above the staff shows its letters whole ${at}.`);
};
const checkTitles = async () => {
    // Without a service worker, as on a phone behind the development server's certificate warning, and with every card hidden.
    const page = await open([360, 780, { ...touch, serviceWorkers: "block" }], false);
    await page.locator(".visualization-panel").waitFor({ timeout: 60000 });
    await page.waitForLoadState("networkidle");
    await page.context().setOffline(true);
    await page.getByRole("button", { name: "Panels" }).click();
    for (const panel of await page.locator("#panel-menu").getByRole("checkbox").all()) {
        await panel.check();
    }
    await page.keyboard.press("Escape");
    const titles = await readTitles(page);
    assert.equal(titles.length, 10, "Every card but Loaded score, which needs a score.");
    assert.deepEqual(titles.filter(title => !title.isOwnFont), [], "Every title is in the app's font, offline too.");
    assert.deepEqual(titles.map(title => title.height), Array(10).fill("22px"), "The titles' rows keep their height.");
    await checkPieceTitle(page, true, "on a phone, offline");
    await page.context().close();
};

// A title keeps its row when the font does not arrive.
const checkMissingFont = async () => {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 }, ignoreHTTPSErrors: true });
    const page = await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    await page.route("**/*.woff2", route => route.abort());
    await page.goto(url);
    await page.locator(".practice-card").waitFor({ timeout: 60000 });
    assert.deepEqual(errors, []);
    const titles = await readTitles(page);
    assert.ok(titles.every(title => !title.isOwnFont));
    assert.deepEqual([...new Set(titles.map(title => title.height))], ["22px"]);
    await checkPieceTitle(page, false, "when the font does not arrive");
    await context.close();
};

const checkWidth = async width => {
    const page = await open([width, 780, touch]);
    await page.locator("details").evaluateAll(folds => folds.forEach(fold => { fold.open = true; }));
    await page.locator(".disclosure-toggle[aria-expanded='false']").evaluateAll(toggles => toggles.forEach(toggle => toggle.click()));
    await page.waitForFunction(() => !document.querySelector(".disclosure-toggle[aria-expanded='false']"));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
    assert.ok(overflow <= 0, `The page is ${overflow} px too wide at ${width} px.`);
    await page.context().close();
};

const onPhone = { left: { bottom: 84, side: 22 }, right: { bottom: 44, side: 60 } };
const onComputer = { left: { bottom: 112, side: 22 }, right: { bottom: 44, side: 80 } };
try {
    await Promise.all([
        checkStrings([1280, 900], onComputer),
        checkStrings([769, 900], onComputer),
        checkStrings([768, 900], onPhone),
        checkStrings([764, 360, touch], onPhone),
    ]);
    await Promise.all([
        checkStrings([360, 780, touch], onPhone),
        checkLine(),
        checkTitles(),
        checkMissingFont(),
        checkWidth(320),
        checkWidth(360),
    ]);
    console.log("Every panel has its line, only open cards have strings, longer on a computer, and the titles have their own font.");
} finally {
    await browser.close();
}
