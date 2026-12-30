import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const portrait = [[320, 640], [360, 700], [390, 760], [412, 840]];
const landscape = [[640, 360], [667, 340], [740, 340], [764, 340], [844, 390], [915, 412]];
const desktop = [[560, 900], [700, 900], [900, 900], [1000, 900], [1090, 900], [1232, 900], [1240, 900], [1280, 900], [1920, 1000]];
// Every text of the run button on a phone, and of the playback button beside it, where "score" follows in its own element.
const commands = ["Start exercise", "End exercise", "Start practice", "End practice", "Practice again"];
const playbacks = ["Play ", "Pause ", "Resume "];
// The grade a run shows, and the text beside it: only a count-in and a finished run have one.
const texts = [[null, "Count-in 1 of 4"], ["Missed", null], ["Too short", null], ["Wrong pitch", null], ["Wrong pitch", "Accuracy 88.8%"]];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });

// Where the staff header's parts stand in their panel, optionally with other texts in the run bar.
const measure = (page, text) => page.evaluate(text => {
    const panel = document.querySelector(".visualization-panel").getBoundingClientRect();
    const box = element => {
        const { left, top, width, height } = element.getBoundingClientRect();
        return [left - panel.left, top - panel.top, width, height].map(Math.round);
    };
    const header = document.querySelector(".grand-staff-header");
    const grade = header.querySelector(".run-bar-grade");
    // Blazor keeps writing to its own text node, so it is changed in place and put back.
    const gradeText = [...grade?.childNodes ?? []].findLast(node => node.nodeType === Node.TEXT_NODE && node.data.trim());
    const written = gradeText?.data;
    const progress = document.createElement("span");
    if (text) {
        gradeText.data = text[0] ?? "";
        grade.style.display = text[0] === null ? "none" : "";
        if (text[1] !== null) {
            progress.className = "run-bar-progress";
            progress.textContent = text[1];
            grade.after(progress);
        }
    }

    // The tempo's buttons are hidden here on a phone.
    const buttons = [...header.querySelectorAll("button:not(.run-bar-command)")].filter(button => button.checkVisibility()).map(box);
    const staffButtons = [...header.querySelectorAll(":scope > .controls > .controls button")].map(box);
    const [left, , width] = box(header);
    // What the header shows, by its place in the window. Of a text that is the text itself, which can stand out of its box.
    const parts = [...header.querySelectorAll("button, .panel-context, .run-bar-grade, .run-bar-progress")]
        .filter(part => part.checkVisibility()).map(part => {
            const content = document.createRange();
            content.selectNodeContents(part);
            return [part.getAttribute("aria-label") ?? part.innerText.trim(), (part.matches("button") ? part : content).getBoundingClientRect()];
        });
    const covered = parts.flatMap(([name, box], index) => parts.slice(index + 1)
        .filter(([, other]) => box.left < other.right - 1 && other.left < box.right - 1 && box.top < other.bottom - 1 && other.top < box.bottom - 1)
        .map(([other]) => `${name} and ${other}`));
    const result = {
        still: {
            header: box(header),
            staff: box(document.querySelector(".score-canvas-layer")).slice(0, 2),
            context: box(header.querySelector(".panel-context")).slice(0, 2),
            run: box(header.querySelector(".run-bar-command")),
            grade: grade && innerWidth > 512 && !text?.[1] ? box(grade)[0] : undefined,
            buttons,
        },
        covered,
        leftEdge: left,
        rightEdge: left + width,
        buttonsEnd: staffButtons.at(-1)[0] + staffButtons.at(-1)[2],
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
    if (text) {
        gradeText.data = written;
        grade.style.removeProperty("display");
        progress.remove();
    }
    return result;
}, text);

const run = async (sizes, options, check) => {
    const context = await browser.newContext({ ...options, viewport: { width: 1000, height: 700 }, ignoreHTTPSErrors: true });
    await context.addInitScript(`window.measureRows = ${measureRows}`);
    const page = await context.newPage();
    const resize = async ([width, height]) => {
        await page.setViewportSize({ width, height });
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    };
    await page.goto(url);
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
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
    assert.equal(await page.locator(".run-bar-progress").count(), 0, "A run does not count its notes on the staff.");
    for (const size of sizes) {
        await resize(size);
        const grades = new Set();
        for (const text of [undefined, ...texts]) {
            const { still: { grade, ...still }, covered, leftEdge, rightEdge, buttonsEnd, overflow } = await measure(page, text);
            const { grade: _, ...before } = idle.get(size).still;
            const at = `${size[0]} px, ${text ?? "the run's own texts"}`;
            assert.deepEqual(still, before, `The staff header stands still at ${at}.`);
            assert.equal(still.run[0], leftEdge, `The run button stands at the left edge at ${at}.`);
            assert.equal(buttonsEnd, rightEdge, `The staff buttons end at the right edge at ${at}.`);
            assert.deepEqual(covered, [], `Nothing in the staff header stands on something else at ${at}.`);
            assert.ok(overflow <= 0, `The page is not wider than the window at ${at}.`);
            if (grade !== undefined) {
                grades.add(grade);
            }
        }
        assert.ok(grades.size <= 1, `Every grade starts at the same place at ${size[0]} px: ${[...grades]}.`);
    }

    await page.getByRole("button", { name: "End practice" }).click();
    await page.getByRole("button", { name: "Start practice" }).waitFor();
    assert.deepEqual((await measure(page)).still, idle.get(sizes.at(-1)).still, "Ending the run moves nothing.");
    await context.close();
};

const checkStaffHeaderTools = async (page, hasScore) => {
    const tools = page.locator(".grand-staff-header .staff-header-tools");
    assert.equal(await tools.count(), 1, "The staff actions form a single toolbar.");
    const staffView = tools.getByRole("button", { name: "Staff view", exact: true });
    const colorKey = tools.getByRole("button", { name: "Color key", exact: true });
    const reset = tools.getByRole("button", { name: "Reset highlights", exact: true });
    assert.equal(await reset.count(), hasScore ? 1 : 0, "Reset is available only in the score view.");
    for (const [button, panelId] of [[staffView, "grand-staff-view-options"], [colorKey, "grand-staff-color-key"]]) {
        assert.equal(await button.locator("svg.action-icon").count(), 1, "Each disclosure has a leading icon.");
        assert.equal(await button.getAttribute("aria-controls"), panelId);
        assert.equal(await button.getAttribute("aria-expanded"), "false");
        await button.click();
        await page.locator(`#${panelId}`).waitFor();
        assert.equal(await button.getAttribute("aria-expanded"), "true");
    }
    await staffView.click();
    await page.locator("#grand-staff-view-options").waitFor({ state: "detached" });
    assert.equal(await colorKey.getAttribute("aria-expanded"), "true", "The disclosures open independently.");
    await colorKey.click();
    await page.locator("#grand-staff-color-key").waitFor({ state: "detached" });
    if (hasScore) {
        assert.equal(await reset.getAttribute("title"), "Reset highlights");
        assert.equal((await reset.innerText()).trim(), "", "Reset has an icon and a descriptive hover label.");
        assert.equal(await reset.locator("svg.action-icon").count(), 1);
        await reset.click();
        await page.locator(".run-bar-grade").waitFor({ state: "detached" });
        assert.equal(await page.locator(".status-chip").count(), 0, "Resetting highlights is quiet.");
    }
};

const checkStaffToolsLayout = async (page, width, touch) => {
    const result = await page.locator(".grand-staff-header .staff-header-tools").evaluate(tools => {
        const header = tools.closest(".grand-staff-header").getBoundingClientRect();
        const group = tools.getBoundingClientRect();
        const buttons = [...tools.querySelectorAll("button")].map(button => ({
            width: button.offsetWidth, height: button.offsetHeight, top: button.getBoundingClientRect().top,
            cut: button.scrollWidth > button.clientWidth || button.scrollHeight > button.clientHeight,
        }));
        return { buttons, left: group.left - header.left, right: header.right - group.right };
    });
    assert.ok(result.buttons.every(button => !button.cut), `Staff tools fit at ${width} px.`);
    assert.ok(result.buttons.every(button => Math.abs(button.top - result.buttons[0].top) < 1), `Staff tools share a row at ${width} px.`);
    assert.ok(Math.abs(result.right) < 1, `Staff tools meet the right edge at ${width} px.`);
    if (width <= 512) {
        assert.ok(Math.abs(result.left) < 1, `The toolbar fills the phone width at ${width} px.`);
    }
    if (touch) {
        assert.ok(result.buttons.every(button => button.width >= 44 && button.height >= 44), `The toolbar has finger-sized targets at ${width} px.`);
    }
};

// On a phone on its side the run button, the playback buttons and the staff's own ones share one row, and no text is cut.
const checkHeaderOnItsSide = async (page, width) => {
    const { buttons, cut, overlap } = await page.evaluate(([commands, playbacks]) => {
        const header = document.querySelector(".grand-staff-header");
        const shown = [...header.querySelectorAll("button:not(.staff-metronome)")].filter(button => button.checkVisibility());
        const boxes = shown.map(button => button.getBoundingClientRect());
        // Blazor keeps writing to its own text nodes, so they are changed in place and put back.
        const cut = [[".run-bar-command", commands], [".staff-transport-play", playbacks]].flatMap(([selector, texts]) => {
            const button = header.querySelector(selector);
            const label = [...button.querySelectorAll("span")].find(span => span.checkVisibility());
            const node = [...label.childNodes].find(node => node.nodeType === Node.TEXT_NODE && node.data.trim());
            const written = node.data;
            const height = button.offsetHeight;
            const cut = texts.filter(text => {
                node.data = text;
                return button.scrollWidth > button.clientWidth || button.offsetHeight !== height;
            });
            node.data = written;
            return cut;
        });
        return {
            cut,
            buttons: boxes.map(({ top, height }) => [top - header.getBoundingClientRect().top, height].map(Math.round)),
            overlap: boxes.some((box, index) => index > 0 && box.left < boxes[index - 1].right - 1),
        };
    }, [commands, playbacks]);
    assert.ok(buttons.length >= 5 && buttons.every(button => button.join() === buttons[0].join()),
        `The staff header's buttons share one row and one height at ${width} px: ${JSON.stringify(buttons)}`);
    assert.ok(buttons[0][1] >= 44, `They are tall enough for a finger at ${width} px.`);
    assert.equal(overlap, false, `They stand side by side at ${width} px.`);
    assert.deepEqual(cut, [], `Every text of the run and playback buttons fits at ${width} px.`);
};

const navigation = page => page.evaluate(() => {
    const panel = document.querySelector(".grand-staff-header").getBoundingClientRect();
    return [...document.querySelectorAll(".score-page-navigation button, .full-screen-button")].map(button => {
        const { left, right, top, width, height } = button.getBoundingClientRect();
        return { left: left - panel.left, right: panel.right - right, top, width, height, text: button.innerText.trim() };
    });
});

const checkMeasureNavigation = async page => {
    const pager = page.locator(".score-page-navigation");
    const previous = pager.getByRole("button", { name: "Previous measure", exact: true });
    const next = pager.getByRole("button", { name: "Next measure", exact: true });
    assert.deepEqual([await previous.count(), await next.count()], [1, 1], "The navigation has two named arrow buttons.");
    for (const [button, name] of [[previous, "Previous measure"], [next, "Next measure"]]) {
        assert.equal(await button.getAttribute("title"), name, "The hover label names the direction.");
        assert.equal((await button.innerText()).trim(), "", "Each navigation action is icon-only.");
        assert.equal(await button.locator("svg.action-icon").count(), 1);
    }
    assert.equal(await pager.locator("kbd").count(), 0, "The arrows have no visible keycaps.");
    assert.equal(await previous.isDisabled(), true, "The first page cannot go back.");
    await next.click();
    await page.waitForFunction(() => !document.querySelector('.score-page-navigation button:first-child').disabled);
    await previous.focus();
    await page.keyboard.press("[");
    await page.waitForFunction(() => document.querySelector('.score-page-navigation button:first-child').disabled);
    await next.focus();
    await page.keyboard.press("]");
    await page.waitForFunction(() => !document.querySelector('.score-page-navigation button:first-child').disabled);
    await previous.click();
    await page.waitForFunction(() => document.querySelector('.score-page-navigation button:first-child').disabled);
};

// The rows that the parts of a container stand on, for the page to call: their names, how far a row ends from both edges of
// what the container holds, the space between its parts, their widths and heights, and the parts whose label takes a second
// line or is cut off.
const measureRows = (parts, container) => {
    const edges = container.getBoundingClientRect();
    const style = getComputedStyle(container);
    const left = edges.left + parseFloat(style.borderLeftWidth) + parseFloat(style.paddingLeft);
    const right = edges.right - parseFloat(style.borderRightWidth) - parseFloat(style.paddingRight);
    const measured = parts.map(part => {
        const texts = [...(part.querySelector(":scope > span") ?? part).childNodes].filter(node => node.nodeType === Node.TEXT_NODE && node.data.trim());
        const lines = new Set(texts.flatMap(text => {
            const label = document.createRange();
            label.selectNodeContents(text);
            return [...label.getClientRects()].map(line => Math.round(line.top));
        })).size;
        return {
            name: part.getAttribute("aria-label") ?? part.innerText.trim(), lines,
            isCut: part.scrollWidth > part.clientWidth || part.scrollHeight > part.clientHeight,
            box: part.getBoundingClientRect(),
        };
    });
    // Parts of one row can differ in height, so a row starts where a part is wholly under the one before it.
    const starts = measured.flatMap((part, index) => index === 0 || part.box.top >= measured[index - 1].box.bottom ? [index] : []);
    return starts.map((start, row) => measured.slice(start, starts[row + 1])).map(row => ({
        texts: row.map(part => part.name),
        gaps: [row[0].box.left - left, right - row.at(-1).box.right],
        spaces: row.slice(1).map((part, index) => part.box.left - row[index].box.right),
        widths: row.map(part => part.box.width),
        heights: row.map(part => part.box.height),
        wrapped: row.filter(part => part.lines > 1).map(part => part.name),
        cut: row.filter(part => part.isCut).map(part => part.name),
        top: row[0].box.top,
        bottom: row[0].box.bottom,
    }));
};

// The rows of the Loaded score card, with Pause's button also as Resume.
const loadedScore = page => page.evaluate(() => {
    const card = document.querySelector(".loaded-score-card");
    const measure = selector => [...card.querySelectorAll(selector)].filter(controls => controls.checkVisibility())
        .flatMap(controls => measureRows([...controls.children].filter(part => part.checkVisibility()), controls));
    const unload = [...card.querySelectorAll(".loaded-score-unload-heading, .loaded-score-bottom button")]
        .filter(button => button.checkVisibility());
    return {
        buttons: unload.flatMap(button => measureRows([button], button.parentElement)),
        fields: measure(".control-grid"),
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
});

const checkLoadedScoreOnPhone = async (page, width) => {
    const { buttons, fields, overflow } = await loadedScore(page);
    const at = `at ${width} px`;
    assert.deepEqual(buttons.map(row => row.texts), [["Unload score"]], `Loaded score keeps only its unload action ${at}.`);
    for (const row of [...buttons, ...fields]) {
        assert.ok(row.gaps.every(gap => Math.abs(gap) < 1), `Loaded score's rows fill the card ${at}: ${JSON.stringify(row)}`);
    }
    assert.deepEqual(buttons.flatMap(row => row.wrapped), [], `Unload score takes one line ${at}.`);
    assert.ok(overflow <= 0, `Loaded score does not widen the page ${at}.`);
};

// Selecting one staff reveals the accompaniment controls while the repeat and accompaniment tiles keep whole rows.
const checkLoadedScorePracticeFields = async (page, width) => {
    const card = page.locator(".loaded-score-card");
    const staff = card.getByRole("radiogroup", { name: "Practice staff" });
    const accompaniment = card.getByRole("checkbox", { name: "Play other staff in timed practice" });
    const volume = card.getByRole("radiogroup", { name: "Other staff volume" });
    assert.equal(await accompaniment.count(), 0, `Both staves do not need accompaniment at ${width} px.`);
    assert.equal(await volume.count(), 0);
    await staff.getByRole("radio", { name: "Treble", exact: true }).locator("..").click();
    await accompaniment.waitFor();
    assert.equal(await volume.count(), 0, "The volume appears when accompaniment is enabled.");
    const checkRows = async () => {
        const { fields } = await loadedScore(page);
        for (const text of ["Repeat passage when correct", "Play other staff in timed practice"]) {
            const row = fields.find(row => row.texts.includes(text));
            assert.deepEqual(row?.texts, [text], `${text} takes its own row at ${width} px.`);
            assert.ok(row.gaps.every(gap => Math.abs(gap) < 1), `${text} fills its row at ${width} px.`);
        }
    };
    await checkRows();
    await accompaniment.check();
    await volume.waitFor();
    await checkRows();
    await accompaniment.uncheck();
    await volume.waitFor({ state: "detached" });
    await staff.getByRole("radio", { name: "Both staves", exact: true }).locator("..").click();
    await accompaniment.waitFor({ state: "detached" });
};

// The buttons under the saved scores and the list's pages.
const savedScoreBar = page => page.evaluate(() => {
    const bar = document.querySelector(".saved-score-bar");
    const parts = [...bar.querySelectorAll("button, .saved-score-pagination > span")];
    parts.sort((a, b) => {
        const first = a.getBoundingClientRect();
        const second = b.getBoundingClientRect();
        return first.bottom <= second.top || second.bottom <= first.top ? first.top - second.top : first.left - second.left;
    });
    return {
        rows: measureRows(parts, bar),
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
});

// The import and AI choice share the options under the heading, ahead of the key settings and the saved scores.
const checkScoreOptions = async page => {
    const card = page.locator(".score-card");
    const toggle = card.getByRole("button", { name: "Import", exact: true });
    const content = card.locator("#score-options");
    const file = content.locator("#score-file");
    const originalInput = await file.elementHandle();
    assert.equal(await toggle.locator("svg.action-icon").count(), 1);
    for (const isOpen of [false, true]) {
        assert.equal(await toggle.getAttribute("aria-expanded"), String(isOpen));
        assert.equal(await content.isVisible(), isOpen);
        assert.equal(await content.locator(".score-drop-zone").isVisible(), isOpen);
        assert.equal(await content.locator(".ai-import-choice").isVisible(), isOpen);
        for (const [width, height] of [...portrait, [500, 800], ...landscape, [1280, 900], [1920, 1080]]) {
            await page.setViewportSize({ width, height });
            const at = `with the options ${isOpen ? "open" : "closed"} at ${width} px`;
            const { heading, options, hide, title, box, search, zone, choice, key, field, remember, submit, borders, isCut, overflow } = await card.evaluate(element => {
                const box = selector => element.querySelector(selector)?.getBoundingClientRect().toJSON();
                const parts = [...element.querySelectorAll(":scope > summary :is(h2, button)")];
                const style = getComputedStyle(element.querySelector("#score-options"));
                return {
                    heading: box("summary"), title: box("h2"), options: box("summary [aria-controls='score-options']"),
                    hide: box(".panel-hide-button"), box: box("#score-options"), search: box(".saved-score-search"),
                    zone: box(".score-drop-zone"), choice: box(".ai-import-choice"),
                    key: box(".ai-key") ?? box("#score-options > .control-note"),
                    field: box(".ai-key label.ai-key-field"), remember: box(".ai-key .control-checkbox"), submit: box(".ai-key button[type='submit']"),
                    borders: [style.borderTopWidth, style.borderRightWidth, style.borderBottomWidth, style.borderLeftWidth],
                    isCut: parts.some(part => part.scrollWidth > part.clientWidth), overflow: document.documentElement.scrollWidth - innerWidth,
                };
            });
            const middle = part => part.top + part.height / 2;
            assert.ok([title, hide].every(part => Math.abs(middle(part) - middle(options)) < 1), `The heading is one line ${at}.`);
            assert.ok(title.right < options.left && options.right <= hide.left && !isCut && overflow <= 0, `The heading fits ${at}.`);
            assert.ok(options.height >= (width < 1280 ? 44 : 32), `Import is easy to hit ${at}.`);
            if (isOpen) {
                assert.ok(Math.abs(choice.left - zone.left) < 1 && Math.abs(choice.right - zone.right) < 1 && choice.top > zone.bottom,
                    `The AI choice stands under the box, as wide as it ${at}.`);
                assert.ok(key && key.top > choice.bottom, `The key settings follow the import controls ${at}.`);
                assert.ok(box.top >= heading.bottom - 1 && box.bottom < search.top, `The options stand between the heading and the search ${at}.`);
                assert.ok(choice.height >= 44, `The AI choice is easy to tap ${at}.`);
                if (width <= 960) {
                    assert.deepEqual(borders, ["0px", "0px", "1px", "0px"], `A divider follows the import controls ${at}.`);
                    assert.ok(Math.abs(zone.left - search.left) < 1 && Math.abs(zone.right - search.right) < 1,
                        `The import and search share the card's full width ${at}.`);
                } else {
                    assert.deepEqual(borders, ["1px", "1px", "1px", "1px"], `The desktop import box keeps its border ${at}.`);
                }
                if (field && remember && submit) {
                    if (width <= 672) {
                        assert.ok(Math.abs(field.width - key.width) < 1 && remember.top > field.bottom, `The key field fills its own row ${at}.`);
                        if (width <= 352) {
                            assert.ok(submit.top > remember.bottom && Math.abs(remember.width - submit.width) < 1, `The key actions fill two rows ${at}.`);
                        } else {
                            assert.ok(Math.abs(remember.top - submit.top) < 1 && Math.abs(remember.left - key.left) < 1 &&
                                Math.abs(submit.right - key.right) < 1, `The key actions fill one row ${at}.`);
                        }
                    } else {
                        assert.ok([remember, submit].every(part => Math.abs(part.top - field.top) < 1), `The key controls share one row ${at}.`);
                    }
                }
            }
        }
        await toggle.click();
        assert.ok(await card.evaluate(element => element.open), "Import does not fold the card.");
    }
    await content.waitFor({ state: "hidden" });
    assert.ok(await file.evaluate((current, original) => current === original, originalInput),
        "Closing Import keeps the same file input mounted.");
    await originalInput.dispose();
};

// The text about a graph opens from the icon left of Hide, between the heading and the graph, by mouse, finger and keyboard.
const checkGraphInfo = async (page, sizes) => {
    for (const [name, text] of [["Waveform", "not pitch."], ["Frequency spectrum", "piano-like tone."]]) {
        const card = page.locator(".analysis-card", { has: page.getByRole("heading", { name, exact: true }) });
        await card.evaluate(element => { element.open = true; });
        const toggle = card.getByRole("button", { name: `${name} info`, exact: true });
        const content = card.getByRole("group", { name: `${name} info`, exact: true });
        assert.equal(await card.getByText(text).count(), 0, "The text waits behind the button.");
        for (const isOpen of [false, true]) {
            assert.equal(await toggle.getAttribute("aria-expanded"), String(isOpen));
            assert.equal(await content.count(), isOpen ? 1 : 0);
            for (const [width, height] of sizes) {
                await page.setViewportSize({ width, height });
                const { title, info, hide, heading, box, graph, isCut, overflow } = await card.evaluate(element => {
                    const box = selector => element.querySelector(selector)?.getBoundingClientRect().toJSON();
                    const parts = [...element.querySelectorAll(":scope > summary :is(h2, button)")];
                    return {
                        title: box("h2"), info: box("summary .disclosure-toggle"), hide: box(".panel-hide-button"),
                        heading: box("summary"), box: box(".view-options"), graph: box("canvas"),
                        isCut: parts.some(part => part.scrollWidth > part.clientWidth), overflow: document.documentElement.scrollWidth - innerWidth,
                    };
                });
                const at = `with ${name}'s info ${isOpen ? "open" : "closed"} at ${width} px`;
                const middle = part => part.top + part.height / 2;
                assert.ok([title, hide].every(part => Math.abs(middle(part) - middle(info)) < 1), `The heading is one line ${at}.`);
                assert.ok(title.right < info.left && info.right <= hide.left && !isCut && overflow <= 0, `The heading fits ${at}.`);
                assert.ok(info.width >= 44 && info.height >= (width < 1280 ? 44 : 32), `The info is easy to hit ${at}.`);
                assert.ok(!box || (box.top >= heading.bottom - 1 && box.bottom < graph.top), `The text stands between the heading and the graph ${at}.`);
            }
            await toggle.click();
            assert.ok(await card.evaluate(element => element.open), "The info does not fold the card.");
        }
        await content.waitFor({ state: "detached" });
        await toggle.press("Enter");
        await content.getByText(text).waitFor();
        await toggle.press("Space");
        await content.waitFor({ state: "detached" });
        assert.ok(await toggle.evaluate(button => button === document.activeElement), "The button keeps the focus.");
        assert.ok(await card.evaluate(element => element.open), "The keyboard does not fold the card either.");
    }
};

const checkSavedScores = async page => {
    const checkBar = async (state, save, pages) => {
        for (const [width, height] of [...portrait, ...landscape]) {
            await page.setViewportSize({ width, height });
            const { rows, overflow } = await savedScoreBar(page);
            const at = `with ${state} at ${width} px: ${JSON.stringify(rows)}`;
            const [saving, paging] = [[save], pages ? ["Previous page", pages, "Next page"] : []];
            assert.deepEqual(rows.map(row => row.texts), width > 512 || !pages ? [[...saving, ...paging]] : [paging, saving],
                `The saved scores' buttons keep their rows ${at}`);
            assert.ok(rows.every(row => row.gaps.every(gap => Math.abs(gap) < 1)), `The saved scores' buttons fill the card ${at}`);
            assert.ok(rows.find(row => row.texts.includes(save)).spaces.every(space => space < 9), `No part of the save row is left empty ${at}`);
            assert.deepEqual(rows.flatMap(row => [...row.wrapped, ...row.cut]), [], `No label is cut off or takes a second line ${at}`);
            assert.ok(overflow <= 0, `Scores does not widen the page ${at}`);
        }
    };
    const [previous, next] = ["Previous page", "Next page"].map(name => page.getByRole("button", { name, exact: true }));
    const checkArrows = async (hasPrevious, hasNext) => {
        // The arrows are off while a page is read.
        await page.waitForFunction(() => !document.querySelector(".saved-score-row").disabled);
        assert.deepEqual([await previous.isEnabled(), await next.isEnabled()], [hasPrevious, hasNext], "An arrow is off where there is no page.");
        for (const arrow of [previous, next]) {
            const { title, text, width, height } = await arrow.evaluate(button => ({
                title: button.title, text: button.innerText.trim(), width: button.offsetWidth, height: button.offsetHeight,
            }));
            assert.equal(text, "", "The page buttons are icons.");
            assert.equal(title, await arrow.getAttribute("aria-label"));
            assert.ok(width >= 40 && height >= 40, "The page buttons are easy to hit.");
        }
    };

    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    const row = page.locator(".saved-score-list li").first();
    const actions = row.getByRole("button", { name: /^Score actions for / });
    const menu = row.locator(".saved-score-actions-popover");
    for (const [width, height] of [[320, 640], [390, 844], [764, 340], [1280, 900]]) {
        await page.setViewportSize({ width, height });
        assert.equal(await row.getByRole("button").count(), 2, `Each score has its load button and one actions button at ${width} px.`);
        assert.ok(await actions.evaluate(button => button.offsetWidth >= 44 && button.offsetHeight >= 44), "The ellipsis is easy to tap.");
        await actions.evaluate(button => button.scrollIntoView({ block: "center", behavior: "instant" }));
        await actions.click();
        await menu.waitFor();
        assert.deepEqual(await menu.getByRole("button").allTextContents().then(labels => labels.map(label => label.trim())), ["Download .mxl", "Rename", "Delete"]);
        const bounds = await menu.boundingBox();
        assert.ok(bounds.x >= 0 && bounds.y >= 0 && bounds.x + bounds.width <= width + 1 && bounds.y + bounds.height <= height + 1, `The menu fits the viewport at ${width} px.`);
        await page.keyboard.press("Escape");
        await menu.waitFor({ state: "hidden" });
    }
    await actions.click();
    const download = page.waitForEvent("download");
    await menu.getByRole("button", { name: /^Download / }).click();
    assert.ok((await download).suggestedFilename().endsWith(".mxl"), "The menu downloads the score.");
    await menu.waitFor({ state: "hidden" });
    await actions.click();
    page.once("dialog", dialog => dialog.dismiss());
    await menu.getByRole("button", { name: /^Rename / }).click();
    await menu.waitFor({ state: "hidden" });
    await actions.click();
    page.once("dialog", dialog => dialog.dismiss());
    await menu.getByRole("button", { name: /^Delete / }).click();
    await menu.waitFor({ state: "hidden" });
    const zone = page.locator(".score-drop-zone");
    assert.equal(await zone.getByText("Import your score", { exact: true }).count(), 1);
    assert.equal(await zone.getByText("MusicXML, image or PDF, up to 10 MiB", { exact: true }).count(), 1);
    await checkScoreOptions(page);
    await checkBar("nothing loaded", "Save score", "Page 1 of 1");
    await checkArrows(false, false);
    const search = page.getByRole("searchbox", { name: "Search by title", exact: true });
    // The magnifying glass stands before the text, halfway up the field, and a press on it lands in the field.
    for (const [width, height] of [...portrait, ...landscape]) {
        await page.setViewportSize({ width, height });
        await search.scrollIntoViewIfNeeded();
        const icon = await page.locator(".saved-score-search .action-icon").boundingBox();
        const field = await search.boundingBox();
        const textStart = await search.evaluate(input => parseFloat(getComputedStyle(input).paddingLeft) + input.clientLeft);
        const at = `at ${width} px`;
        assert.ok(icon.x > field.x && icon.x + icon.width + 5 < field.x + textStart, `The search field's icon is clear of its text ${at}.`);
        assert.ok(Math.abs(icon.y + icon.height / 2 - field.y - field.height / 2) < 0.6, `The search field's icon is halfway up ${at}.`);
        await search.blur();
        await page.mouse.click(icon.x + icon.width / 2, icon.y + icon.height / 2);
        assert.ok(await search.evaluate(input => input === document.activeElement), `A press on the icon focuses the field ${at}.`);
    }
    await search.fill("no such title");
    await page.getByText("No scores match that title.").waitFor();
    await checkBar("no scores found", "Save score", null);
    await search.fill("");
    await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const record = await library.findScore((await library.listScores(1, 1, "")).scores[0].id);
        for (let index = 0; index < 20; index++) {
            await library.saveScore({ ...record, id: crypto.randomUUID(), title: `Paged copy ${index}` }, 0, null);
        }
    });
    await page.reload();
    await page.getByText("Page 1 of 3").waitFor();
    await checkArrows(false, true);
    await next.click();
    await page.getByText("Page 2 of 3").waitFor();
    await checkArrows(true, true);
    await next.click();
    await page.getByText("Page 3 of 3").waitFor();
    await checkArrows(true, false);
    await page.locator(".saved-score-row").first().click();
    await page.getByRole("button", { name: "Save changes" }).waitFor();
    await checkArrows(true, false);
    await checkBar("a saved score loaded", "Save changes", "Page 3 of 3");

    const saveChanges = page.getByRole("button", { name: "Save changes", exact: true });
    for (const [width, height] of [[390, 760], [764, 340]]) {
        await page.setViewportSize({ width, height });
        await page.locator(".saved-score-resizer").focus();
        for (const button of width < 512 ? [previous, saveChanges] : [saveChanges, previous]) {
            await page.keyboard.press("Tab");
            assert.ok(await button.evaluate(element => element === document.activeElement), `Focus follows the controls at ${width} px.`);
        }
    }
};

// The compact editor keeps its five fingers and both hands in complete rows.
const fingeringTools = page => page.evaluate(() => {
    const card = document.querySelector(".fingering-tools-card");
    const editor = card.querySelector(".fingering-editor");
    const groupOf = heading => card.querySelector(`[aria-labelledby="${heading}"] .segmented-picker-options`);
    const measure = (container, parts) => container ? measureRows([...container.querySelectorAll(parts)].filter(part => part.checkVisibility()), container) : [];
    return {
        actions: measure(card.querySelector(".fingering-actions"), ":scope > .control-checkbox, :scope > .fingering-regenerate-toggle, :scope > .fingering-alternatives"),
        reach: measure(card.querySelector(".fingering-reach-fields"), ".timing-field"),
        alternatives: measure(groupOf("fingering-alternatives-heading"), "button"),
        note: measure(editor?.querySelector(".fingering-note-picker"), ".dropdown-select-control"),
        fingers: measure(groupOf("fingering-number-heading"), "button"),
        hands: measure(groupOf("fingering-hand-heading"), "button"),
        edits: measure(editor?.querySelector(".fingering-edit-actions"), "button"),
        overflow: document.documentElement.scrollWidth - innerWidth,
    };
});

const checkFingeringTools = async page => {
    let alternativeNames;
    const checkCard = async (state, lock, regenerate = "Regenerate") => {
        for (const [width, height] of [...phoneSizes, [1440, 900]]) {
            await page.setViewportSize({ width, height });
            const { overflow, actions, reach, alternatives, note, fingers, hands, edits } = await fingeringTools(page);
            const at = `with ${state} at ${width} px`;
            assert.deepEqual(actions[0].texts.slice(0, 2), ["Edit fingering", regenerate], `The main commands share a row ${at}.`);
            assert.deepEqual(fingers.map(row => row.texts), [["1", "2", "3", "4", "5"]], `The five fingers share a row ${at}.`);
            assert.deepEqual(hands.map(row => row.texts), [["Right", "Left"]]);
            assert.deepEqual(edits.map(row => row.texts), [[lock, "Remove fingering"]]);
            assert.equal(note.length, 1);
            assert.equal(reach.flatMap(row => row.texts).length, 4);
            assert.deepEqual(alternatives.map(row => row.texts), alternativeNames ? [alternativeNames] : [], `The alternatives share a row ${at}.`);
            for (const row of [...actions, ...note, ...fingers, ...hands, ...alternatives, ...edits]) {
                assert.ok(row.gaps.every(gap => Math.abs(gap) < 1), `Fingering tools fill their column ${at}: ${JSON.stringify(row)}`);
                assert.deepEqual(row.cut, [], `Nothing is cut off ${at}.`);
            }
            for (const row of [...fingers, ...hands, ...alternatives, ...edits]) {
                assert.ok(Math.max(...row.widths) - Math.min(...row.widths) < 1, `Buttons have equal widths ${at}.`);
            }
            assert.ok(overflow <= 0, `Fingering tools does not widen the page ${at}.`);
        }
    };

    page.on("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Panels" }).click();
    await page.locator("#panel-menu").getByRole("checkbox", { name: "Fingering tools", exact: true }).check();
    await page.keyboard.press("Escape");
    await page.locator("#fingering-tools-heading").click();
    await page.getByText("Reach profile", { exact: true }).click();
    const reach = page.getByRole("combobox", { name: "Right hand comfortable 1–5 span" });
    const acceptedReach = await reach.innerText();
    const setReach = async label => {
        await reach.click();
        await page.getByRole("listbox", { name: "Right hand comfortable 1–5 span" })
            .getByRole("option", { name: label }).click();
    };
    await setReach(/^13th/);
    await page.locator(".status-chip", { hasText: "A comfortable reach cannot be wider" }).waitFor();
    assert.equal(await reach.innerText(), acceptedReach);
    await setReach(/^6th/);
    await page.getByText("Updated the fingering reach profile.", { exact: true }).waitFor();
    await page.locator(".status-chip").waitFor({ state: "detached" });
    await page.getByLabel("Edit fingering").check();
    await checkCard("no note chosen", "Lock fingering");
    const regenerate = page.locator(".fingering-regenerate-toggle");
    await regenerate.evaluate(button => {
        window.fingeringSpinnerPainted = false;
        const observer = new MutationObserver(() => {
            if (button.getAttribute("aria-busy") !== "true") return;
            requestAnimationFrame(() => {
                const spinner = button.querySelector(".score-loading-spinner");
                window.fingeringSpinnerPainted = button.disabled && !!spinner?.checkVisibility();
                observer.disconnect();
            });
        });
        observer.observe(button, { attributes: true, childList: true });
    });
    await regenerate.click();
    assert.ok(await page.getByRole("button", { name: "Unlocked only" }).isDisabled());
    await page.getByRole("button", { name: "All fingerings", exact: true }).click();
    await page.getByRole("button", { name: "Option 3" }).waitFor({ timeout: 30000 });
    assert.ok(await page.evaluate(() => window.fingeringSpinnerPainted), "The generation spinner reaches a visible frame while the button is busy.");
    assert.equal(await regenerate.locator(".score-loading-spinner").count(), 0, "The spinner is removed when generation finishes.");
    assert.equal(await page.locator("#fingering-regenerate-menu:popover-open").count(), 0, "The regeneration menu closes after selection.");
    assert.equal(await page.locator(".status-chip").count(), 0, "Fingering generation reports its result in the panel.");
    alternativeNames = ["Preferred", "Option 2", "Option 3"];
    await checkCard("three alternatives", "Lock fingering");
    const setAlternative3 = display => page.getByRole("button", { name: "Option 3", includeHidden: true })
        .evaluate((button, display) => { button.style.display = display; }, display);
    await setAlternative3("none");
    const { alternatives: [two] } = await fingeringTools(page);
    assert.ok(two.gaps.every(gap => Math.abs(gap) < 1) && Math.abs(two.widths[0] - two.widths[1]) < 1);
    await setAlternative3("");
    const setRegenerate = text => regenerate.evaluate((button, text) => {
        button.querySelector("span").firstChild.data = text;
        button.disabled = text !== "Regenerate";
    }, text);
    await setRegenerate("Generating…");
    await checkCard("fingerings on their way", "Lock fingering", "Generating…");
    await setRegenerate("Regenerate");
    await page.getByRole("combobox", { name: "Note", exact: true }).click();
    await page.getByRole("option").nth(1).click();
    await page.getByRole("button", { name: "3", exact: true }).click();
    await page.getByRole("button", { name: "Option 3" }).waitFor({ state: "detached" });
    alternativeNames = undefined;
    await checkCard("a note chosen", "Lock fingering");
    await page.getByRole("button", { name: "Lock fingering", exact: true }).click();
    await page.getByRole("button", { name: "Unlock fingering" }).waitFor();
    await page.getByText("Locked for this session", { exact: true }).waitFor();
    await checkCard("a locked fingering", "Unlock fingering");
    await regenerate.click();
    assert.ok(await page.getByRole("button", { name: "Unlocked only" }).isEnabled());
    await page.keyboard.press("Escape");
};

// The rows of every container that the selector finds, with only the parts that are seen.
const rowsIn = (page, container, parts = ":scope > *") => page.evaluate(([container, parts]) => ({
    rows: [...document.querySelectorAll(container)].flatMap(element => measureRows(
        [...element.querySelectorAll(parts)].filter(part => part.checkVisibility({ visibilityProperty: true })), element)),
    overflow: document.documentElement.scrollWidth - innerWidth,
}), [container, parts]);

const assertRowsFill = ({ rows, overflow }, at) => {
    for (const row of rows) {
        assert.ok(row.gaps.every(gap => Math.abs(gap) < 1), `A row ends at both edges ${at}: ${JSON.stringify(row)}`);
        assert.ok(row.spaces.every(space => space < 17), `No part of a row is left empty ${at}: ${JSON.stringify(row)}`);
    }
    assert.ok(overflow <= 0, `The page is not wider than the window ${at}.`);
};

const phoneSizes = [...portrait, [568, 320], ...landscape];

const checkPianoHeader = async (page, width, touch) => {
    const card = page.locator('details[aria-labelledby="full-piano-keyboard-heading"]');
    const heading = card.locator(":scope > summary");
    const options = heading.getByRole("button", { name: "Options", exact: true });
    assert.equal(await options.count(), 1, "The piano's options open from its heading.");
    assert.equal(await options.locator("svg.action-icon").count(), 1);
    assert.equal(await card.locator(".panel-description").count(), 0, "The piano has no separate options row.");
    const boxes = await heading.evaluate(header => {
        const box = element => element.getBoundingClientRect().toJSON();
        const buttons = [...header.querySelectorAll("button")].filter(button => button.checkVisibility());
        const card = header.parentElement;
        return {
            heading: box(header), options: box(header.querySelector('[aria-controls="piano-key-options"]')),
            hide: box(header.querySelector(".panel-hide-button")),
            title: box(header.querySelector("h2")),
            keys: box(card.querySelector(".full-piano-keyboard-scroll")),
            navigations: [...card.querySelectorAll(".piano-key-navigation")].filter(row => row.checkVisibility()).map(row => ({
                isInHeading: header.contains(row), range: box(row.querySelector(".piano-key-range")),
                arrows: [...row.querySelectorAll("button")].filter(button => button.checkVisibility()).map(box),
            })),
            cut: [...buttons, header.querySelector("h2")].some(element => element.scrollWidth > element.clientWidth || element.scrollHeight > element.clientHeight),
            overflow: document.documentElement.scrollWidth - innerWidth,
        };
    });
    const { options: button, hide, heading: frame, title, keys, navigations } = boxes;
    const middle = box => box.top + box.height / 2;
    assert.ok(Math.abs(middle(button) - middle(hide)) < 1, `Options shares the Hide row at ${width} px.`);
    assert.ok(button.left >= frame.left && hide.right <= frame.right + 1 && !boxes.cut && boxes.overflow <= 0, `The keyboard header fits at ${width} px.`);
    // One of the two rows that name the keys in view: under the keys on a phone, else in the heading.
    assert.deepEqual(navigations.map(row => row.isInHeading), [!touch], `The range and its arrows are there once at ${width} px.`);
    const [{ range, arrows }] = navigations;
    if (touch) {
        assert.ok(button.height >= 44, `Options is easy to tap at ${width} px.`);
        assert.ok(title.height < 30 && frame.height <= 45, `The heading keeps to one line at ${width} px.`);
        const at = `at ${width} px: ${JSON.stringify({ keys, range, arrows })}`;
        assert.equal(arrows.length, 2, `Both arrows are there ${at}`);
        assert.ok(arrows.every(arrow => arrow.top >= keys.bottom && arrow.height >= 44 && Math.abs(middle(arrow) - middle(range)) < 1),
            `The range and its arrows share a row under the keys ${at}`);
        assert.ok(Math.abs(range.left - keys.left) < 1 && Math.abs(arrows[1].right - keys.right) < 1, `The row is as wide as the keys ${at}`);
    } else {
        assert.ok([range, ...arrows].every(part => Math.abs(middle(part) - middle(button)) < 1), `The range and its arrows are in line with Options at ${width} px.`);
    }
};

const checkPiano = async page => {
    const card = page.locator('details[aria-labelledby="full-piano-keyboard-heading"]');
    const toggle = card.getByRole("button", { name: "Options", exact: true });
    await toggle.waitFor({ timeout: 60000 });
    await checkPianoHeader(page, 360, true);
    await toggle.click();
    assert.equal(await card.evaluate(element => element.open), true, "Opening Options leaves the keyboard panel open.");
    assert.equal(await card.getByRole("checkbox", { name: "Sustain", exact: true }).count(), 1);
    for (const names of ["Off", "All notes", "All notes with octaves", "C notes with octaves"]) {
        await page.getByRole("combobox", { name: "Show note names" }).click();
        await page.getByRole("option", { name: names, exact: true }).click();
        for (const [width, height] of phoneSizes) {
            await page.setViewportSize({ width, height });
            const at = `with note names "${names}" at ${width} px`;
            await checkPianoHeader(page, width, true);
            const options = await rowsIn(page, "#piano-key-options .view-option-controls");
            assertRowsFill(options, at);
            assert.deepEqual(options.rows.map(row => row.texts.length), [1, 1, 1, 1, 1], `Every option has its own row, as in Staff view ${at}.`);
            assert.equal(await page.locator("#piano-key-options .dropdown-select-label").evaluate(label => label.scrollWidth > label.clientWidth),
                false, `The chosen note names are not cut off ${at}.`);
        }
    }
    await toggle.click();
    await page.locator("#piano-key-options").waitFor({ state: "detached" });
    assert.equal(await card.evaluate(element => element.open), true, "Closing options leaves the keyboard panel open.");
    await toggle.click();
    await page.locator("#piano-key-options").waitFor();
};

// Plays the exercise on the 88 keys by its own hints.
const playToTheEnd = async page => {
    for (let count = 0; count < 60 && !await page.getByText("Complete:").count(); count++) {
        await page.evaluate(async () => {
            const key = document.querySelector(".piano-key-next");
            const press = { bubbles: true, cancelable: true, pointerId: 1, isPrimary: true, button: 0, buttons: 1 };
            key?.dispatchEvent(new PointerEvent("pointerdown", press));
            await new Promise(resolve => setTimeout(resolve, 40));
            key?.dispatchEvent(new PointerEvent("pointerup", { ...press, buttons: 0 }));
        });
        await page.waitForTimeout(80);
        assert.equal(await page.locator(".status-chip").count(), 0, "Ordinary note grades stay on the staff.");
    }
    await page.getByText("Complete:").first().waitFor({ timeout: 5000 });
    assert.equal(await page.locator(".status-chip").count(), 0, "The exercise reports completion in its own controls.");
};

const startExercise = async page => {
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
    await page.getByRole("combobox", { name: "Length", exact: true }).click();
    await page.getByRole("option", { name: "8 notes" }).first().click();
    await page.locator(".note-reading-start-actions .button-primary").click();
    await page.locator(".exercise-progress").waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Starting a pitch-only exercise is quiet.");
};

const runButtons = page => rowsIn(page, ".exercise-progress > .controls");

const checkRunButtons = async page => {
    const retries = ["Retry same notes", "Retry missed notes"];
    const places = new Map();
    const checkButtons = async (state, next, isCountingDown) => {
        for (const [width, height] of phoneSizes) {
            await page.setViewportSize({ width, height });
            const measured = await runButtons(page);
            const { rows } = measured;
            const at = `with ${state} at ${width} px: ${JSON.stringify(rows)}`;
            const upright = [retries, ...next ? [[next]] : [], ["End exercise"]];
            const onItsSide = next ? [retries, [next, "End exercise"]] : [[...retries, "End exercise"]];
            assert.deepEqual(rows.map(row => row.texts), [...width > 512 ? onItsSide : upright, ...isCountingDown ? [["Stay here"]] : []],
                `No button of a run is left over ${at}`);
            assertRowsFill(measured, at);
            assert.ok(rows.every(row => Math.max(...row.widths) - Math.min(...row.widths) < 1), `The buttons of a row are equally wide ${at}`);
            assert.deepEqual(rows.flatMap(row => row.cut), [], `No label is cut off ${at}`);
            // Half of 320 px is too narrow for the two longest labels.
            assert.deepEqual(width > 320 ? rows.flatMap(row => row.wrapped) : [], [], `The labels take one line ${at}`);
            // Stay here comes and goes by itself, when a finger may be on its way to another button.
            const others = JSON.stringify(rows.filter(row => row.texts[0] !== "Stay here")
                .map(row => [row.texts, row.widths, row.heights, row.top - rows[0].top].flat().map(value => value.toFixed?.(1) ?? value)));
            assert.equal(others, places.get(`${width} ${next}`) ?? others, `Stay here moves no other button ${at}`);
            places.set(`${width} ${next}`, others);
        }
    };

    const keyOptions = page.getByRole("group", { name: "88-key piano options", exact: true });
    const keyHint = keyOptions.getByRole("checkbox", { name: "Highlight next keys", exact: true });
    const nextKeys = page.locator(".piano-key-next");
    const checkKeyHint = async expected => {
        assert.equal(await keyOptions.getByRole("checkbox", { name: /next keys/ }).count(), 1);
        assert.equal(await keyHint.isChecked(), expected);
        assert.equal(await keyHint.isEnabled(), true);
    };
    await checkKeyHint(false);
    await keyHint.check();
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    const staffOptions = page.getByRole("group", { name: "Staff view", exact: true });
    const hints = ["Note names", "Fingering", "Note lengths"].map(name => staffOptions.getByRole("checkbox", { name, exact: true }));
    const checkHints = async expected => {
        assert.equal(await staffOptions.getByText("Exercise hints", { exact: true }).count(), 0);
        for (let index = 0; index < hints.length; index++) {
            assert.equal(await hints[index].count(), 1);
            assert.equal(await hints[index].isChecked(), expected[index]);
            assert.equal(await hints[index].isEnabled(), true);
        }
    };
    const toggleHints = async () => {
        for (const hint of hints) {
            const before = await page.locator(".score-sheet canvas").first().evaluate(canvas => canvas.toDataURL());
            await hint.setChecked(!await hint.isChecked());
            await page.waitForFunction(image => document.querySelector(".score-sheet canvas").toDataURL() !== image, before);
        }
    };
    // Simple names need the names, and keep their choice while the names are off.
    const simpleNames = staffOptions.getByRole("checkbox", { name: "Simple note names", exact: true });
    const toggleSimpleNames = async () => {
        const before = await page.locator(".score-sheet canvas").first().evaluate(canvas => canvas.toDataURL());
        await simpleNames.setChecked(!await simpleNames.isChecked());
        await page.waitForFunction(image => document.querySelector(".score-sheet canvas").toDataURL() !== image, before);
    };
    await checkHints([false, false, false]);
    await hints[0].check();
    await simpleNames.check();
    await hints[0].uncheck();
    assert.deepEqual([await simpleNames.isEnabled(), await simpleNames.isChecked()], [false, true]);
    await hints[0].check();
    assert.equal(await simpleNames.isEnabled(), true);
    await simpleNames.uncheck();
    const simpleFingering = staffOptions.getByRole("checkbox", { name: "Simple fingering", exact: true });
    await hints[1].check();
    await simpleFingering.check();
    await hints[1].uncheck();
    assert.deepEqual([await simpleFingering.isEnabled(), await simpleFingering.isChecked()], [false, true]);
    await hints[1].check();
    await simpleFingering.uncheck();
    await hints[0].uncheck();
    await hints[1].uncheck();
    await hints[2].check();
    await checkHints([false, false, true]);
    await startExercise(page);
    await checkKeyHint(true);
    await nextKeys.first().waitFor();
    await keyHint.uncheck();
    await nextKeys.first().waitFor({ state: "detached" });
    await keyHint.check();
    await nextKeys.first().waitFor();
    await checkHints([false, false, true]);
    await toggleHints();
    await checkHints([true, true, false]);
    const beforeFingering = await page.locator(".score-sheet canvas").first().evaluate(canvas => canvas.toDataURL());
    await simpleFingering.check();
    await page.waitForFunction(image => document.querySelector(".score-sheet canvas").toDataURL() !== image, beforeFingering);
    await simpleFingering.uncheck();
    await toggleSimpleNames();
    assert.ok(await page.getByText("Progress: 0 of 8").count(), "Changing a staff option leaves the exercise running.");
    await checkButtons("a run in progress", null, false);
    await playToTheEnd(page);
    await checkButtons("the next exercise counting down", null, true);
    await page.getByRole("button", { name: "Stay here" }).click();
    await checkKeyHint(true);
    await nextKeys.first().waitFor({ state: "detached" });
    await keyHint.uncheck();
    await checkHints([true, true, false]);
    assert.equal(await simpleNames.isChecked(), true, "Review keeps the simple names.");
    await toggleSimpleNames();
    await toggleHints();
    await checkHints([false, false, true]);
    await hints[1].check();
    await checkHints([false, true, true]);
    await checkButtons("a finished run", null, false);
    await page.getByRole("button", { name: "Retry same notes" }).click();
    await page.getByText("Progress: 0 of 8").waitFor();
    await checkKeyHint(false);
    assert.equal(await nextKeys.count(), 0, "Retry keeps the choice made in review.");
    await keyHint.check();
    await nextKeys.first().waitFor();
    await checkHints([false, true, true]);
    await page.locator(".practice-picker label", { hasText: "scales" }).click();
    await playToTheEnd(page);
    await checkButtons("another exercise chosen, counting down", "Next exercise", true);
    await page.getByRole("button", { name: "Stay here" }).click();
    await checkButtons("another exercise chosen", "Next exercise", false);
    // Blazor keeps its nodes, so the longest label is written in place and put back.
    const setNext = text => page.locator(".exercise-progress .button-primary > span").evaluate((label, text) => { label.firstChild.data = text; }, text);
    await setNext("Next scale: F♯ harmonic minor");
    await checkButtons("a long scale name", "Next scale: F♯ harmonic minor", false);
    await setNext("Next exercise");
    await keyHint.uncheck();
    await page.getByRole("button", { name: "End exercise", exact: true }).last().click();
    await checkKeyHint(false);
    await checkHints([false, true, true]);
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
};

const checkDeviceStorage = async page => {
    const sizes = [...phoneSizes, [1280, 900], [1920, 1000]];
    const checkCard = async (state, container, parts, expectedRows) => {
        for (const [width, height] of sizes) {
            await page.setViewportSize({ width, height });
            const at = `with ${state} at ${width} px`;
            const measured = await rowsIn(page, container, parts);
            assert.deepEqual(measured.rows.map(row => row.texts), expectedRows, `Device storage's buttons keep their rows ${at}.`);
            assertRowsFill(measured, at);
            assert.deepEqual(measured.rows.flatMap(row => row.cut), [], `Device storage's labels fit ${at}.`);
        }
    };

    await page.getByRole("button", { name: "Panels" }).click();
    await page.locator("#panel-menu").getByRole("checkbox", { name: "Device storage", exact: true }).check();
    await page.keyboard.press("Escape");
    await page.locator("#device-storage-heading").click();
    // offline-status.js shows this one when the offline download fails. It sets the button again every 3 seconds, so its
    // changes are ignored while the rows are measured.
    const offlineRetry = page.locator("#offline-retry");
    await offlineRetry.evaluate(button => {
        button.hidden = false;
        Object.defineProperty(button, "hidden", { configurable: true, get: () => false, set: () => {} });
    });
    await checkCard("nothing chosen", ".storage-backup-actions", ":scope > *", [["Export backup", "Restore"]]);
    for (const [width, height] of portrait) {
        await page.setViewportSize({ width, height });
        const buttons = await rowsIn(page, ".storage-row", ":scope > button");
        assertRowsFill(buttons, `storage buttons at ${width} px`);
        assert.deepEqual(buttons.rows.map(row => row.texts), [["Retry offline setup"], ["Request persistence"]]);
    }
    await offlineRetry.evaluate(button => {
        delete button.hidden;
        button.hidden = true;
    });

    const [download] = await Promise.all([page.waitForEvent("download"), page.getByRole("button", { name: "Export backup" }).click()]);
    // A score changed since then makes the preview offer both of its choices.
    await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const record = await library.findScore((await library.listScores(1, 1, "")).scores[0].id);
        await library.saveScore({ ...record, title: `${record.title} (changed)` }, record.revision, null);
    });
    await page.locator(".storage-card input[type=file]").setInputFiles(await download.path());
    await page.getByRole("button", { name: "Confirm restore" }).waitFor({ timeout: 30000 });
    for (const [width, height] of phoneSizes) {
        await page.setViewportSize({ width, height });
        const choices = await rowsIn(page, ".restore-options");
        assertRowsFill(choices, `with a restore to confirm at ${width} px`);
        assert.equal(choices.rows.flatMap(row => row.texts).length, 2);
    }
    const buttons = ".storage-restore-actions";
    await checkCard("a restore to confirm", buttons, ":scope > *", [["Confirm restore", "Cancel"]]);
    for (const [width, height] of sizes) {
        await page.setViewportSize({ width, height });
        const bounds = await page.locator(".storage-card").evaluate(card => {
            const backup = [...card.querySelector(".storage-backup-actions").children].map(button => button.getBoundingClientRect());
            const restore = [...card.querySelector(".storage-restore-actions").children].map(button => button.getBoundingClientRect());
            return backup.every((button, index) => Math.abs(button.left - restore[index].left) < 1 && Math.abs(button.width - restore[index].width) < 1);
        });
        assert.ok(bounds, `Restore and backup buttons share their width and right alignment at ${width}px.`);
    }

    // A write that does not finish keeps the restore waiting.
    await page.evaluate(() => new Promise(resolve => {
        indexedDB.open("pianomapper-library").onsuccess = ({ target: { result: database } }) => {
            const store = database.transaction("migrations", "readwrite").objectStore("migrations");
            const hold = () => {
                if (window.isRestoreHeld) {
                    store.get("none").onsuccess = hold;
                } else {
                    database.close();
                }
            };
            window.isRestoreHeld = true;
            hold();
            resolve();
        };
    }));
    const height = await page.locator(".restore-preview").evaluate(preview => preview.offsetHeight);
    await page.getByRole("button", { name: "Confirm restore" }).click();
    await page.getByText("Restoring backup…").waitFor();
    assert.equal(await page.locator(".restore-preview").evaluate(preview => preview.offsetHeight), height, "The restore's progress moves nothing.");
    await checkCard("a restore on its way", buttons, ":scope > *", [["Confirm restore", "Restoring backup…"]]);
    await page.evaluate(() => { window.isRestoreHeld = false; });
    await page.getByText("Restore complete.").waitFor();
};

// In every card's heading the chevron stands in the right corner and Hide right before it, in line down the page. Hide is
// an icon that says its name to a screen reader, and to everyone else in its tooltip.
const checkCardCorners = async (page, sizes) => {
    await page.getByRole("button", { name: "Panels" }).click({ timeout: 60000 });
    for (const panel of await page.locator("#panel-menu").getByRole("checkbox").all()) {
        await panel.check();
    }
    await page.keyboard.press("Escape");
    for (const isOpen of [true, false]) {
        for (const [width, height] of sizes) {
            await page.setViewportSize({ width, height });
            const { cards, overflow } = await page.evaluate(isOpen => ({
                cards: [...document.querySelectorAll("details:has(> summary > .panel-hide-button)")].map(card => {
                    card.open = isOpen;
                    const heading = card.firstElementChild;
                    const button = heading.querySelector(".panel-hide-button");
                    const hide = button.getBoundingClientRect();
                    const inLine = [...heading.children].filter(part => part.checkVisibility())
                        .map(part => part.getBoundingClientRect())
                        .filter(part => part.width > 0 && part.top < hide.bottom && part.bottom > hide.top);
                    return {
                        name: heading.innerText.split("\n")[0],
                        hide: [button.getAttribute("aria-label"), button.dataset.tooltip, button.innerText.trim(), button.querySelectorAll("svg").length],
                        isHideTappable: hide.width >= 44 && hide.height >= 28,
                        corner: Math.round(card.getBoundingClientRect().right - hide.right),
                        isLast: inLine.every(part => part.right <= hide.right),
                        isUncut: heading.scrollWidth <= heading.clientWidth + 1,
                    };
                }),
                overflow: document.documentElement.scrollWidth - innerWidth,
            }), isOpen);
            const at = `at ${width} px: ${JSON.stringify(cards)}`;
            assert.equal(cards.length, 10, `Every card can be hidden ${at}`);
            assert.ok(cards.every(({ hide: [name, tooltip, text, icons] }) => /^Hide \S/.test(name) && tooltip === "Hide" && text === "" && icons === 1),
                `Hide is an icon with a name ${at}`);
            assert.equal(new Set(cards.map(card => card.hide[0])).size, cards.length, `Every card's Hide says which card ${at}`);
            assert.ok(cards.every(card => card.isHideTappable), `Hide is easy to hit ${at}`);
            assert.ok(cards.every(card => card.isLast && card.isUncut && card.corner >= 24), `The chevron has the corner after Hide ${at}`);
            assert.ok(Math.max(...cards.map(card => card.corner)) - Math.min(...cards.map(card => card.corner)) <= 1, `The Hide buttons are in line ${at}`);
            assert.ok(overflow <= 0, `The headings do not widen the page ${at}`);
        }
    }

    // For a finger the card's whole corner folds it, not only the few pixels of the chevron.
    const timing = page.locator(".timing-metronome-card");
    const isTouch = await page.evaluate(() => matchMedia("(pointer: coarse)").matches);
    for (const [isOpen, fromEdge] of [[true, 0.5], [false, isTouch ? 0.1 : 0.5]]) {
        await timing.locator(":scope > summary").scrollIntoViewIfNeeded();
        const [card, hide] = [await timing.boundingBox(), await timing.locator(".panel-hide-button").boundingBox()];
        const [hideEnd, cardEnd] = [hide.x + hide.width, card.x + card.width];
        await page.mouse.click(cardEnd - (cardEnd - hideEnd) * fromEdge, hide.y + hide.height / 2);
        assert.equal(await timing.evaluate(element => element.open), isOpen, "The chevron folds and unfolds its card.");
    }
};

// Each note value has its note beside it, on paper as wide as the others', and the list stays inside the window.
const checkBeatNotes = async page => {
    const timing = page.locator(".timing-metronome-card");
    await timing.evaluate(card => { card.open = true; });
    const beat = timing.getByRole("combobox", { name: "One beat is a" });
    // In the middle, where a phone on its side has the least room above and below.
    await beat.evaluate(control => control.scrollIntoView({ block: "center", behavior: "instant" }));
    await beat.click();
    await timing.getByRole("option").first().waitFor();
    const { options, isInside } = await timing.locator('[role="listbox"]:popover-open').evaluate(list => {
        const frame = list.getBoundingClientRect();
        return {
            options: [...list.querySelectorAll("[role=option]")].map(option => {
                const [text, picture] = [...option.children].map(part => part.getBoundingClientRect());
                return {
                    width: picture.width,
                    height: picture.height,
                    isBeside: picture.left > text.right && picture.right <= option.getBoundingClientRect().right,
                    isOnOneLine: text.height < 24,
                };
            }),
            isInside: frame.left >= 0 && frame.right <= innerWidth && frame.top >= 0 && frame.bottom <= innerHeight &&
                list.scrollWidth <= list.clientWidth,
        };
    });
    const at = `at ${page.viewportSize().width} px: ${JSON.stringify(options)}`;
    assert.equal(options.length, 5);
    assert.ok(isInside, `The note values fit the window ${at}`);
    assert.ok(options.every(option => option.isBeside && option.isOnOneLine && option.width === options[0].width && option.height > 24),
        `Every note value has its note ${at}`);
    await page.keyboard.press("Escape");
};

const inOnePage = async (options, ...checks) => {
    const context = await browser.newContext({ ...options, ignoreHTTPSErrors: true });
    await context.addInitScript(`window.measureRows = ${measureRows}`);
    const page = await context.newPage();
    await page.goto(url);
    for (const check of checks) {
        await check(page);
    }
    await context.close();
};
const phone = { viewport: { width: 360, height: 780 }, isMobile: true, hasTouch: true };

// A computer keeps the buttons of these cards as wide as their texts.
const checkCardsOnComputer = async page => {
    const toggle = page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true });
    const keyOptions = () => toggle.evaluate(button => {
        const { left, width, height } = button.getBoundingClientRect();
        return { left, width, height };
    });
    await toggle.click({ timeout: 60000 });
    await page.getByRole("checkbox", { name: "Highlight next keys", exact: true }).check();
    await checkPianoHeader(page, 1280, false);
    const before = await keyOptions();
    await startExercise(page);
    await page.locator(".piano-key-next").first().waitFor();
    const { rows } = await runButtons(page);
    assert.deepEqual(rows.map(row => row.texts), [["Retry same notes", "Retry missed notes", "End exercise"]]);
    assert.ok(rows[0].gaps[1] > 300, "The buttons of a run are as wide as their texts on a computer.");
    await checkPianoHeader(page, 1280, false);
    assert.deepEqual(await keyOptions(), before, "Next keys that light up change nothing in the keyboard header.");

    const playKey = selector => page.evaluate(async selector => {
        const key = document.querySelector(selector);
        const press = { bubbles: true, cancelable: true, pointerId: 1, isPrimary: true, button: 0, buttons: 1 };
        key.dispatchEvent(new PointerEvent("pointerdown", press));
        await new Promise(resolve => setTimeout(resolve, 40));
        key.dispatchEvent(new PointerEvent("pointerup", { ...press, buttons: 0 }));
    }, selector);
    await playKey(".piano-key:not(.piano-key-next)");
    await page.locator(".run-bar-grade", { hasText: "Wrong pitch" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "A routine wrong pitch is graded without a notice.");
    await page.getByText("Practice feedback", { exact: true }).click();
    await page.getByRole("checkbox", { name: "Coach hints" }).check();
    await playKey(".piano-key:not(.piano-key-next)");
    await page.locator(".status-chip").waitFor();
    await playKey(".piano-key-next");
    await page.locator(".status-chip").waitFor({ state: "detached" });
    await page.locator(".run-bar-grade", { hasText: "Correct" }).waitFor();
};

const checkStaffViewOnComputer = async page => {
    await page.getByRole("button", { name: "Staff view", exact: true }).click({ timeout: 60000 });
    const check = async ([width, height]) => {
        await page.setViewportSize({ width, height });
        assert.equal(await page.getByRole("group", { name: "Staff theme", exact: true }).count(), 0, "A computer keeps the compact theme button.");
        const sizes = await page.locator("#grand-staff-view-options").evaluate(panel => {
            const height = selector => panel.querySelector(selector)?.getBoundingClientRect().height;
            const theme = panel.querySelector(".staff-theme-toggle").getBoundingClientRect();
            const arrows = [...panel.querySelectorAll(".octave-stepper button")].map(button => {
                const style = getComputedStyle(button);
                return button.getBoundingClientRect().height - parseFloat(style.borderTopWidth) - parseFloat(style.borderBottomWidth);
            });
            const checkboxes = [...panel.querySelectorAll(".control-checkbox")].filter(tile => tile.checkVisibility()).map(tile => tile.textContent.trim());
            return { theme: theme.height, themeWidth: theme.width, tile: height(".control-checkbox"),
                octave: height(".octave-stepper"), arrows, checkboxes };
        });
        const labels = ["Note names", "Simple note names", "Beat lines", "Fingering", "Simple fingering", "Note lengths", "Metronome"];
        if (sizes.octave !== undefined) {
            labels.push("Fixed staff height");
        }
        assert.deepEqual(sizes.checkboxes, labels);
        assert.ok(Math.abs(sizes.theme - sizes.tile) < 0.5 && Math.abs(sizes.themeWidth - sizes.tile) < 0.5,
            `The theme button matches the checkbox height at ${width} px: ${JSON.stringify(sizes)}.`);
        if (sizes.octave !== undefined) {
            assert.ok(Math.abs(sizes.octave - sizes.tile) < 0.5, `The octave field matches the checkbox height at ${width} px.`);
            assert.ok(sizes.arrows.length === 2 && sizes.arrows.every(arrow => sizes.octave - arrow <= 4),
                `The octave arrows fill the height of the field at ${width} px: ${JSON.stringify(sizes)}.`);
        }
    };
    for (const size of desktop) {
        await check(size);
    }
    const theme = page.getByRole("button", { name: "Light mode", exact: true });
    const pressed = await theme.getAttribute("aria-pressed");
    await theme.click();
    await page.locator(`.staff-theme-toggle[aria-pressed="${pressed === "true" ? "false" : "true"}"]`).waitFor();
    await check(desktop.at(-1));
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    for (const size of desktop.filter(([width]) => width > 768)) {
        await check(size);
    }
};

// Staff view on a phone: every switch and field has a row of its own, whatever the panel shows. The tempo is one of
// them there, and not beside the playback buttons.
const checkStaffView = async state => {
    const context = await browser.newContext({ viewport: { width: 360, height: 780 }, isMobile: true, hasTouch: true, ignoreHTTPSErrors: true });
    const page = await context.newPage();
    await page.goto(url);
    await page.getByRole("button", { name: "Staff view", exact: true }).click({ timeout: 60000 });
    assert.equal(await page.getByText("Exercise hints", { exact: true }).count(), 0);
    if (state === "loaded score") {
        await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
        await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    }

    const options = page.locator("#grand-staff-view-options");
    await options.waitFor();
    const theme = options.getByRole("group", { name: "Staff theme", exact: true });
    assert.equal(await theme.count(), 1, "A phone has a labelled theme picker.");
    const light = theme.getByRole("button", { name: "Light mode", exact: true });
    const dark = theme.getByRole("button", { name: "Dark mode", exact: true });
    await dark.click();
    await page.locator(".score-sheet:not(.score-sheet-light)").waitFor();
    assert.equal(await dark.getAttribute("aria-pressed"), "true");
    assert.equal(await light.getAttribute("aria-pressed"), "false");

    // Both presentations use the same theme and beat-line choices when the viewport changes.
    const beatLines = options.getByRole("checkbox", { name: "Beat lines", exact: true });
    const showedBeatLines = await beatLines.isChecked();
    await beatLines.setChecked(!showedBeatLines);
    await page.setViewportSize({ width: 1000, height: 900 });
    assert.equal(await options.getByRole("button", { name: "Light mode", exact: true }).getAttribute("aria-pressed"), "false");
    assert.equal(await beatLines.isChecked(), !showedBeatLines);
    await page.setViewportSize({ width: 360, height: 780 });
    assert.equal(await dark.getAttribute("aria-pressed"), "true");
    await beatLines.setChecked(showedBeatLines);

    await light.click();
    await page.locator(".score-sheet-light").waitFor();
    assert.equal(await light.getAttribute("aria-pressed"), "true");
    assert.equal(await dark.getAttribute("aria-pressed"), "false");

    const names = options.getByRole("checkbox", { name: "Note names", exact: true });
    const simpleNames = options.getByRole("checkbox", { name: "Simple note names", exact: true });
    await names.uncheck();
    assert.ok(await simpleNames.isDisabled(), "Simple note names depend on Note names.");
    await names.check();
    assert.ok(await simpleNames.isEnabled());

    const tempo = options.getByRole("spinbutton", { name: "Tempo (BPM)" });
    const written = Number(await tempo.inputValue());
    for (const [step, expected] of [["Increase tempo", written + 1], ["Decrease tempo", written]]) {
        await page.locator("#grand-staff-view-options").getByRole("button", { name: step }).click();
        // The staff header, Staff view and the timing card show the same tempo.
        await page.waitForFunction(value => {
            const inputs = [...document.querySelectorAll(".staff-transport-tempo input, .timing-grid-section input[min='30']")];
            return inputs.length === 3 && inputs.every(input => input.value === value);
        }, String(expected));
    }
    for (const [width, height] of [...portrait, ...landscape]) {
        await page.setViewportSize({ width, height });
        const at = `with a ${state} at ${width} px`;
        assert.equal(await page.locator(".grand-staff-header .staff-transport-tempo").isVisible(), false, `The staff header has no tempo ${at}.`);
        assert.equal(await page.getByRole("spinbutton", { name: "Tempo (BPM)" }).and(page.locator(".visualization-panel input")).count(), 1,
            `A screen reader finds one tempo on the staff ${at}.`);
        const steps = await page.locator(".staff-view-tempo button").evaluateAll(buttons => buttons.map(button => [button.offsetWidth, button.offsetHeight]));
        assert.ok(steps.length === 2 && steps.flat().every(size => size >= 44), `The tempo's buttons are easy to hit ${at}: ${steps}.`);
        if (width >= 640) {
            await checkHeaderOnItsSide(page, width);
        }
    }

    for (const [width, height] of [...portrait, ...landscape]) {
        await page.setViewportSize({ width, height });
        const { rows, switches, themeButtons, buttons, fields, overflow } = await page.evaluate(() => {
            const panel = document.querySelector("#grand-staff-view-options").getBoundingClientRect();
            const parts = [...document.querySelector(".staff-view-options").children].filter(part => part.checkVisibility());
            const rows = parts.map(part => {
                const { left, right, top, bottom } = part.getBoundingClientRect();
                return { left: left - panel.left, right: panel.right - right, top, bottom };
            });
            const switches = parts.filter(part => part.classList.contains("control-checkbox")).map(part => {
                const box = part.getBoundingClientRect();
                const input = part.querySelector("input").getBoundingClientRect();
                return { text: part.textContent.trim(), height: box.height, switchWidth: input.width, right: box.right - input.right };
            });
            const themeButtons = [...document.querySelectorAll(".staff-theme-field button")].map(button => [button.offsetWidth, button.offsetHeight]);
            const buttons = [...document.querySelectorAll(".octave-controls button")].map(button => {
                const { left, width, height } = button.getBoundingClientRect();
                return { left, width, height, name: button.getAttribute("aria-label"), title: button.title, text: button.innerText.trim() };
            });
            const fields = parts.filter(part => !part.classList.contains("control-checkbox")).map(part => {
                const { left, right, height } = part.lastElementChild.getBoundingClientRect();
                return [left, right, height].map(Math.round).join();
            });
            return { rows, switches, themeButtons, buttons, fields, overflow: document.documentElement.scrollWidth - innerWidth };
        });
        const at = `with a ${state} at ${width} px`;
        await checkStaffToolsLayout(page, width, true);
        assert.equal(rows.length, state === "free staff" ? 12 : 11, `Every Staff view setting has its own row ${at}.`);
        assert.ok(rows.every((row, i) => Math.abs(row.left) < 1 && Math.abs(row.right) < 1 &&
            (i === 0 || row.top >= rows[i - 1].bottom - 0.5)), `Staff view's rows fill the panel ${at}: ${JSON.stringify(rows)}`);
        const labels = ["Note names", "Simple note names", "Fingering", "Simple fingering", "Note lengths", "Beat lines", "Metronome"];
        if (state === "free staff") {
            labels.push("Fixed staff height");
        }
        assert.deepEqual(switches.map(item => item.text), labels);
        assert.ok(switches.every(item => item.height >= 44 && item.height < 50 && item.switchWidth >= 36 && item.right < 10),
            `Every switch is at the right of a touch-sized row ${at}: ${JSON.stringify(switches)}`);
        assert.ok(themeButtons.length === 2 && themeButtons.flat().every(size => size >= 44), `The theme choices are easy to hit ${at}.`);
        // Staff theme, Staff size, Tempo, and Octave or Measures per page.
        assert.deepEqual(fields, Array(4).fill(fields[0]), `The fields have one size and place ${at}.`);
        assert.ok(overflow <= 0, `Staff view does not widen the page ${at}.`);
        if (state === "free staff") {
            assert.deepEqual(buttons.map(({ name, title, text }) => [name, title, text]),
                [["Octave down", "Octave down", ""], ["Octave up", "Octave up", ""]], `The octave buttons are icons with names ${at}.`);
            assert.ok(buttons.every(button => button.width >= 44 && button.height >= 44), `The octave buttons are easy to hit ${at}.`);
            const [down, up] = buttons;
            assert.ok(up.left - (down.left + down.width) < 260, `The octave's two arrows stay close together ${at}: ${JSON.stringify(buttons)}`);
        }
    }

    if (state === "free staff") {
        const [down, up] = [page.getByRole("button", { name: "Octave down" }), page.getByRole("button", { name: "Octave up" })];
        const staves = () => page.evaluate(async () => {
            await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            return [...document.querySelectorAll("canvas.piano-canvas")].map(canvas => canvas.toDataURL());
        });
        const emptyStaves = await staves();
        const showsOctave = async octave => {
            await page.waitForFunction(range => document.querySelector(".octave-range").textContent === range &&
                document.querySelector(".grand-staff-header .panel-context").textContent.endsWith(range), `C${octave}–C${octave + 1}`);
            // The picture also holds the canvas's height, which would push down everything below the staff.
            assert.deepEqual(await staves(), emptyStaves, `The empty staves stay where they are at octave ${octave}.`);
        };
        await showsOctave(4);
        for (let octave = 4; octave > 1; octave--) {
            await down.click();
            await showsOctave(octave - 1);
        }
        assert.deepEqual([await down.isDisabled(), await up.isDisabled()], [true, false], "Octave 1 is the lowest.");
        for (let octave = 1; octave < 8; octave++) {
            await up.click();
            await showsOctave(octave + 1);
        }
        assert.deepEqual([await down.isDisabled(), await up.isDisabled()], [false, true], "Octave 8 is the highest.");
    }

    await context.close();
};

const checkGrandStaffTransport = async () => {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const page = await context.newPage();
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    const transport = page.locator(".grand-staff-transport");
    assert.equal(await transport.count(), 1, "The grand staff offers a transport beside Start practice.");
    const play = transport.locator(".staff-transport-play");
    const stop = transport.getByRole("button", { name: "Stop score" });
    assert.equal(await transport.getByRole("button", { name: "Click", exact: true }).count(), 0, "The metronome has its own panel.");
    assert.equal(await transport.getByText("Tempo", { exact: true }).count(), 0, "BPM identifies the numeric field.");
    const tempo = transport.getByRole("spinbutton", { name: "Tempo (BPM)" });
    assert.equal(await play.isDisabled(), true, "Saved scores in the library alone do not enable playback.");
    assert.equal(await stop.isDisabled(), true);
    await page.getByRole("button", { name: "Audio", exact: true }).click();
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.keyboard.press("Escape");
    assert.equal(await play.isDisabled(), true, "Free play has no loaded saved score.");
    await checkStaffHeaderTools(page, false);
    await transport.getByRole("button", { name: "Increase tempo" }).click();
    await page.waitForFunction(() => document.querySelector(".grand-staff-transport input").value === "91");
    assert.equal(await page.locator(".timing-grid-section").getByLabel("Tempo (BPM)").inputValue(), "91");
    await transport.getByRole("button", { name: "Decrease tempo" }).click();
    await page.waitForFunction(() => document.querySelector(".grand-staff-transport input").value === "90");
    for (const [typed, expected] of [["300", "300"], ["500", "300"], ["30", "30"], ["10", "30"]]) {
        await tempo.fill(typed);
        await tempo.press("Tab");
        await page.waitForFunction(value => document.querySelector(".grand-staff-transport input").value === value, expected);
        assert.equal(await page.locator(".timing-grid-section").getByLabel("Tempo (BPM)").inputValue(), expected);
    }
    await tempo.focus();
    const focus = await tempo.evaluate(input => getComputedStyle(input).outlineColor);
    assert.equal(focus, "rgb(255, 123, 213)", "The focused BPM input uses the magenta accent.");
    await tempo.fill("143");
    await tempo.press("Tab");
    await page.waitForFunction(() => document.querySelector('.timing-grid-section input[min="30"]').value === "143");
    assert.equal(await page.locator(".timing-grid-section").getByLabel("Tempo (BPM)").inputValue(), "143");
    const timing = page.locator(".timing-metronome-card");
    if (!await timing.evaluate(card => card.open)) {
        await timing.locator(":scope > summary").click();
    }
    await timing.getByRole("button", { name: "Start metronome" }).click();
    await page.locator(".staff-metronome[data-beat]").waitFor();
    await timing.getByRole("button", { name: "Stop metronome" }).click();
    await timing.getByRole("button", { name: "Start metronome" }).waitFor();
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    assert.equal(await play.isEnabled(), true, "A loaded saved score enables playback.");
    await checkMeasureNavigation(page);
    await checkStaffHeaderTools(page, true);
    const card = page.locator(".loaded-score-card");
    assert.equal(await card.locator(".controls:not(.card-options-toolbar)").count(), 0, "Playback and practice commands live in the staff header.");
    const info = card.getByRole("button", { name: "Loaded score info" });
    await info.click();
    assert.ok(await card.locator("#loaded-score-help").isVisible());
    await info.click();
    assert.equal(await card.locator("#loaded-score-help").count(), 0);
    const practice = page.locator(".grand-staff-header .run-bar-command");
    const background = button => button.evaluate(element => getComputedStyle(element).backgroundColor);
    assert.notEqual(await background(practice), await background(play), "Practice and playback have distinct visual emphasis.");
    await play.click();
    await transport.getByRole("button", { name: "Pause score" }).waitFor({ timeout: 30000 });
    assert.equal(await page.getByRole("button", { name: "Reset highlights", exact: true }).isDisabled(), true, "The reset is disabled while playback is active.");
    await play.click();
    await transport.getByRole("button", { name: "Resume score" }).waitFor();
    assert.equal(await stop.isEnabled(), true);
    await play.click();
    await transport.getByRole("button", { name: "Pause score" }).waitFor();
    await stop.click();
    await transport.getByRole("button", { name: "Play score" }).waitFor();
    assert.equal(await stop.isDisabled(), true);
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    for (const [width, height] of [...portrait, ...landscape, ...desktop]) {
        await page.setViewportSize({ width, height });
        const bounds = await transport.evaluate(element => {
            const panel = element.closest(".grand-staff-header").getBoundingClientRect();
            const parts = [...element.querySelectorAll("button,input")].filter(part => part.checkVisibility()).map(part => part.getBoundingClientRect());
            return { fits: parts.every(part => part.left >= panel.left - 1 && part.right <= panel.right + 1), overflow: document.documentElement.scrollWidth - innerWidth };
        });
        assert.ok(bounds.fits && bounds.overflow <= 0, `The transport fits at ${width} px.`);
        // A mouse and a window wider than an upright phone: a computer.
        assert.equal(await tempo.isVisible(), width > 512, `The tempo stands beside the playback buttons of a computer, at ${width} px.`);
        assert.equal(await page.locator(".staff-view-tempo").isVisible(), width <= 512, `Staff view has the tempo only on a phone, at ${width} px.`);
    }
    await page.getByRole("button", { name: "Unload score" }).click();
    await page.waitForFunction(() => document.querySelector(".staff-transport-play").disabled);
    await page.locator('[aria-controls="score-options"]').click();
    await page.locator("#score-file").setInputFiles(new URL("../Fixtures/grand-staff-demo.musicxml", import.meta.url).pathname);
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    const save = page.getByRole("button", { name: "Save score", exact: true });
    await save.waitFor();
    assert.equal(await play.isDisabled(), true, "An unsaved import does not enable the quick playback button.");
    await save.click();
    await page.waitForFunction(() => !document.querySelector(".staff-transport-play").disabled);
    await context.close();
};

try {
    await inOnePage({ viewport: { width: 1280, height: 900 } }, checkStaffViewOnComputer);
    await checkGrandStaffTransport();
    await checkStaffView("free staff");
    await checkStaffView("loaded score");
    await inOnePage(phone, checkSavedScores, checkFingeringTools);
    await inOnePage(phone, checkPiano, checkRunButtons, checkDeviceStorage);
    await inOnePage({ viewport: { width: 1280, height: 900 } }, checkCardsOnComputer);
    await inOnePage(phone, page => checkCardCorners(page, phoneSizes), page => checkGraphInfo(page, phoneSizes));
    await inOnePage({ viewport: { width: 1280, height: 900 } }, page => checkCardCorners(page, desktop),
        page => checkGraphInfo(page, [[1280, 900], [1920, 1000]]), checkBeatNotes);
    for (const [width, height] of [[360, 780], [764, 360]]) {
        await inOnePage({ ...phone, viewport: { width, height } }, page => checkCardCorners(page, [[width, height]]), checkBeatNotes);
    }
    await run([...portrait, ...landscape], { isMobile: true, hasTouch: true }, async (page, [width]) => {
        const [previous, next, fullScreen] = await navigation(page);
        assert.ok(Math.abs(previous.top - next.top) < 0.5, `The measure buttons share a row at ${width} px.`);
        assert.ok(Math.abs(fullScreen.top - next.top) < 0.5, `The full screen button ends that row at ${width} px.`);
        assert.ok(Math.abs(previous.width - next.width) < 0.5, `The measure buttons are equally wide at ${width} px.`);
        // The icon stands in line with the panel's edge, so its button reaches 8 px over it.
        const isFull = Math.abs(previous.left) < 0.5 && Math.abs(next.right - fullScreen.width + 4) < 0.5 && Math.abs(fullScreen.right + 8) < 0.5;
        assert.ok(isFull, `The measure buttons and the full screen button fill the panel at ${width} px: ${JSON.stringify([next, fullScreen])}`);
        assert.deepEqual([previous.text, next.text], ["", ""], `The measure buttons show only arrows at ${width} px.`);
        assert.ok(previous.height >= 44 && next.height >= 44, `The measure buttons are tall enough for a finger at ${width} px.`);
        await checkStaffToolsLayout(page, width, true);
        await checkLoadedScoreOnPhone(page, width);
        await checkLoadedScorePracticeFields(page, width);
    });
    await run(desktop, {}, async (page, [width]) => {
        const [previous, next, fullScreen] = await navigation(page);
        assert.ok(previous.left > 100 && next.right < fullScreen.width && Math.abs(fullScreen.right + 8) < 0.5,
            `The measure buttons and the full screen button stand at the right at ${width} px.`);
        assert.deepEqual([previous.text, next.text], ["", ""], "A computer shows only the arrows.");
        assert.ok(previous.width <= 48 && Math.abs(previous.width - next.width) < 0.5, `The measure buttons are compact and equally wide at ${width} px.`);
        await checkStaffToolsLayout(page, width, false);
        const { buttons } = await loadedScore(page);
        assert.deepEqual(buttons.map(row => row.texts), [["Unload score"]], `Loaded score keeps just the unload action at ${width} px.`);
        await checkLoadedScorePracticeFields(page, width);
        const { rows: [bar, ...more] } = await savedScoreBar(page);
        assert.deepEqual(bar.texts, ["Save changes", "Previous page", "Page 1 of 1", "Next page"]);
        assert.equal(more.length, 0, `The saved scores' buttons share a row at ${width} px.`);
        assert.ok(bar.widths[0] < 160 && bar.spaces[0] > 100, `Save is as wide as its text at ${width} px.`);
        assert.ok(Math.abs(bar.gaps[1]) < 1, `The list's pages stand at the right at ${width} px.`);
    });

    console.log("The staff header stands still through a run and the measure buttons, Staff view, Loaded score, Scores, Fingering tools, a run's buttons, Device storage and the piano's options fill a phone's panel. A phone has the tempo in Staff view, and the graphs' text opens from their headings.");
} finally {
    await browser.close();
}
