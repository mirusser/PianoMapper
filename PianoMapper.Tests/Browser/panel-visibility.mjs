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

    await page.locator(".storage-card").getByRole("button", { name: "Hide", exact: true }).click();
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
        checkStorageFailure(phone),
        checkStorageFailure(desktop, '{"DeviceStorage":false,"FreePlay":false}'),
    ]);
    console.log("A first visit hides four panels, choices last, and failing storage shows its panel with the warning.");
} finally {
    await browser.close();
}
