import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const choicesKey = "pianomapper-panel-visibility-v1";
const cards = {
    "Device storage": ".storage-card",
    "Free play": ":is(details, section):has(> summary #play-controls-heading)",
    "Fingering tools": ".fingering-tools-card",
    "Notation & sound help": ".visualization-help",
};
const names = Object.keys(cards);
const every = isShown => Object.fromEntries(names.map(name => [name, isShown]));
const onlyStorage = { ...every(false), "Device storage": true };

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const open = async (options, script, argument) => {
    const context = await browser.newContext(options);
    if (script) {
        await context.addInitScript(script, argument);
    }
    const page = await context.newPage();
    await page.goto(url);
    return page;
};
const shown = async page => Object.fromEntries(await Promise.all(
    names.map(async name => [name, await page.locator(cards[name]).isVisible()])));
const withMenu = async (page, act) => {
    await page.getByRole("button", { name: "Panels" }).click();
    const result = await act(name => page.locator("#panel-menu").getByRole("checkbox", { name, exact: true }));
    await page.keyboard.press("Escape");
    return result;
};
const scoresListed = page => page.locator(".saved-score-row").first().waitFor({ timeout: 20000 });

// The first visit hides the four panels, and the choices made in the menu last.
const checkFirstVisit = async options => {
    const page = await open(options);
    await scoresListed(page);
    assert.deepEqual(await shown(page), every(false), "A first visit hides the four panels.");
    await withMenu(page, async item => {
        for (const name of names) {
            assert.equal(await item(name).isChecked(), false, name);
            await item(name).check();
        }
    });
    assert.deepEqual(await shown(page), every(true));
    await page.waitForFunction(key => JSON.parse(localStorage.getItem(key))?.NotationHelp, choicesKey);
    await page.reload();
    await scoresListed(page);
    assert.deepEqual(await shown(page), every(true), "The choices last.");
    assert.equal(await page.locator(".storage-card").evaluate(card => card.open), false, "Working storage leaves the card folded.");
};

// The page reads the saved choices after its first drawing, when the menu already works. A choice made meanwhile stays.
const checkChoiceWhileLoading = async options => {
    const page = await open(options, () => {
        const get = IDBObjectStore.prototype.get;
        IDBObjectStore.prototype.get = function (key) {
            const request = get.call(this, key);
            const item = [...document.querySelectorAll("#panel-menu label")].find(label => label.textContent.trim() === "Device storage");
            if (this.name === "preferences" && key === "panels" && item && !window.hasChosen) {
                window.hasChosen = true;
                item.querySelector("input").click();
            }
            return request;
        };
    });
    await page.waitForFunction(() => window.hasChosen, null, { timeout: 20000 });
    await page.waitForFunction(key => JSON.parse(localStorage.getItem(key))?.DeviceStorage, choicesKey);
    await page.waitForTimeout(2500);
    assert.deepEqual(await shown(page), onlyStorage, "A panel chosen while the page loads stays.");
    assert.equal(await withMenu(page, item => item("Device storage").isChecked()), true, "The menu agrees.");
};

// The staff comes first, under the title of what is on it, and the piano right under it. The other panels follow in the menu's order, on screen as in the
// document, which the Tab key and screen readers go by, and all as far apart.
const checkOrder = async options => {
    const at = `at ${options.viewport.width} px`;
    const page = await open(options);
    await scoresListed(page);
    await page.locator(".saved-score-row").first().click();
    await page.locator(".loaded-score-card").waitFor();
    const readPanels = () => page.evaluate(() => {
        const box = panel => {
            const { top, bottom } = panel.getBoundingClientRect();
            const name = panel.matches(".piece-heading") ? "Title" : panel.querySelector("h2")?.textContent ?? "Notation & sound help";
            return { name: name.trim(), top, bottom };
        };
        const panels = document.querySelectorAll(".play-surface :is(.piece-heading, .visualization-panel, .control-card, .score-card, .visualization-help)");
        return [document.querySelector(".page-header"), ...panels].filter(panel => panel.checkVisibility()).map(box);
    });
    const assertDistances = ([header, title, staff, ...others], shown) => {
        assert.ok(Math.abs(title.top - header.bottom - 11.2) < 0.1, `The title is right under the header ${at}: ${title.top - header.bottom}`);
        const underTitle = options.viewport.width > 512 ? 8.8 : 7.2;
        assert.ok(Math.abs(staff.top - title.bottom - underTitle) < 0.1, `The staff is right under its title ${at}: ${staff.top - title.bottom}`);
        let above = staff;
        for (const panel of others) {
            // On a computer the two sound views stand side by side.
            if (panel.top !== above.top) {
                assert.ok(Math.abs(panel.top - above.bottom - 10.4) < 0.1, `${panel.name} keeps its distance ${at} with ${shown}: ${panel.top - above.bottom}`);
            }
            above = panel;
        }
    };

    const items = page.locator("#panel-menu label");
    const inMenu = await withMenu(page, async () => {
        const groups = page.locator("#panel-menu > .panel-menu-items > [role='group']");
        assert.deepEqual(await groups.evaluateAll(elements => elements.map(group => ({
            name: group.getAttribute("aria-label"),
            panels: [...group.querySelectorAll("label")].map(label => label.textContent.trim()),
        }))), [
            { name: "Play & scores", panels: ["88-key piano", "Scores", "Loaded score", "Free play"] },
            { name: "Practice tools", panels: ["Fingering tools", "Timing & metronome", "Practice", "Progress"] },
            { name: "Analysis & help", panels: ["Waveform", "Frequency spectrum", "Notation & sound help", "Device storage"] },
        ]);
        const menu = page.locator("#panel-menu");
        const bounds = await menu.boundingBox();
        assert.ok(bounds.y + bounds.height <= options.viewport.height, `The menu fits the viewport ${at}.`);
        for (const item of await items.all()) {
            await item.getByRole("checkbox").check();
        }
        return (await items.allTextContents()).map(name => name.trim());
    });
    const [header, ...panels] = await readPanels();
    assert.deepEqual(inMenu, [
        "88-key piano", "Scores", "Loaded score", "Free play", "Fingering tools", "Timing & metronome",
        "Practice", "Progress", "Waveform", "Frequency spectrum", "Notation & sound help", "Device storage",
    ]);
    assert.deepEqual(panels.map(({ name }) => name), ["Title", "Grand staff", ...inMenu]);
    assert.ok(panels.every(({ top }, index) => index === 0 || top >= panels[index - 1].top), `The panels stand in that order ${at}.`);
    assertDistances([header, ...panels], "every panel");

    // Hidden panels leave no gap behind.
    await withMenu(page, async item => {
        for (const name of ["Device storage", "Scores", "Loaded score", "Free play", "Fingering tools"]) {
            await item(name).uncheck();
        }
    });
    assertDistances(await readPanels(), "five panels hidden");
    await page.context().close();
};

// Storage that fails shows its panel and the warning in it, also to someone who had hidden the panel.
const checkStorageFailure = async (options, choices) => {
    const page = await open(options, ({ choicesKey, choices }) => {
        if (choices && !localStorage.getItem(choicesKey)) {
            localStorage.setItem(choicesKey, choices);
        }
        const openDatabase = IDBFactory.prototype.open;
        IDBFactory.prototype.open = function (...args) {
            if (!sessionStorage.getItem("storage-works")) {
                throw new DOMException("The operation is insecure.", "SecurityError");
            }
            return openDatabase.apply(this, args);
        };
    }, { choicesKey, choices });
    const warning = page.locator(".storage-card").getByRole("alert");
    await warning.waitFor({ timeout: 20000 });
    assert.match(await warning.textContent(), /Storage is unavailable\. Work may be lost/);
    // The page reads the saved choices once more after its first drawing, which must not hide the panel again.
    await page.waitForTimeout(2500);
    assert.equal(await warning.isVisible(), true, "The warning stays.");
    assert.deepEqual(await shown(page), onlyStorage, "Only the panel with the warning is added.");
    assert.equal(await withMenu(page, item => item("Device storage").isChecked()), true, "The menu agrees.");

    await page.locator(".storage-card").getByRole("button", { name: "Hide Device storage" }).click();
    assert.deepEqual(await shown(page), every(false), "Hide still works.");
    await withMenu(page, item => item("Device storage").check());

    await page.evaluate(() => sessionStorage.setItem("storage-works", "true"));
    await page.getByRole("button", { name: "Retry storage" }).click();
    await warning.waitFor({ state: "detached" });
    assert.equal(await page.getByRole("button", { name: "Export backup" }).isVisible(), true, "A retry that works leaves the card open.");
    await page.reload();
    await scoresListed(page);
    assert.deepEqual(await shown(page), every(false), "Showing the warning is not remembered as a choice.");
};

const phone = { viewport: { width: 360, height: 700 }, isMobile: true, hasTouch: true };
const desktop = { viewport: { width: 1280, height: 900 } };
try {
    await Promise.all([
        checkFirstVisit(phone),
        checkFirstVisit(desktop),
        checkChoiceWhileLoading(desktop),
        checkStorageFailure(phone),
        checkStorageFailure(desktop, '{"DeviceStorage":false,"FreePlay":false}'),
    ]);
    await Promise.all([phone, { ...phone, viewport: { width: 764, height: 360 } }, desktop].map(checkOrder));
    console.log("A first visit hides four panels, choices last, also one made while the page loads, failing storage shows its panel with the warning, and the panels follow the staff and the piano in the menu's order.");
} finally {
    await browser.close();
}
