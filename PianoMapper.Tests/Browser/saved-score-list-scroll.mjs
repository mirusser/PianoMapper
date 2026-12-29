import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const heightKey = "pianomapper-saved-score-list-height-v1";
const phone = { isMobile: true, hasTouch: true };
const windows = [[360, 780, phone], [764, 340, phone], [1400, 900]];
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });

// Two turns of the page's frames, so that a scroll or a new height is drawn.
const settle = page => page.evaluate(() => new Promise(resolve => {
    setTimeout(() => requestAnimationFrame(() => requestAnimationFrame(resolve)), 300);
}));

// The page with this many scores of its own in the library instead of the starter scores.
const open = async ([width, height, options], count) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    const page = await context.newPage();
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.evaluate(async count => {
        const library = await import("/js/local-library.js");
        for (const score of (await library.listScores(1, 100, "")).scores) {
            await library.deleteScore(score.id, score.revision);
        }
        for (let number = 1; number <= count; number++) {
            const savedAt = new Date(Date.UTC(2026, 0, 1, 0, number)).toISOString();
            await library.saveScore({ id: crypto.randomUUID(), title: `Scroll score ${number}`, measureCount: 8,
                createdAt: savedAt, updatedAt: savedAt, documentVersion: 1, document: "{}" }, 0, null);
        }
    }, count);
    await page.reload();
    await page.locator(".saved-score-row", { hasText: "Scroll score" }).first().waitFor({ timeout: 60000 });
    await settle(page);
    return { context, page, touch: options ? await context.newCDPSession(page) : null };
};

const read = page => page.evaluate(() => {
    const list = document.querySelector(".saved-score-list");
    return {
        page: scrollY, list: list.scrollTop, height: list.offsetHeight,
        hidden: list.scrollHeight - list.clientHeight, last: list.lastElementChild.getBoundingClientRect().bottom,
        end: list.getBoundingClientRect().bottom,
    };
});

// Puts an element in the middle of the window and the list at its top (0), middle (0.5) or bottom (1).
const place = async (page, selector, share) => {
    const box = await page.evaluate(([selector, share]) => {
        const list = document.querySelector(".saved-score-list");
        const element = document.querySelector(selector);
        const { top, height } = element.getBoundingClientRect();
        scrollTo({ top: scrollY + top + height / 2 - innerHeight / 2, behavior: "instant" });
        list.scrollTop = share * (list.scrollHeight - list.clientHeight);
        const box = element.getBoundingClientRect();
        return { left: box.left, width: box.width, top: box.top, height: box.height };
    }, [selector, share]);
    await settle(page);
    return box;
};

// A finger that moves this far and rests before it leaves, so nothing glides on.
const swipe = async ({ page, touch }, x, y, distance) => {
    await touch.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x, y }] });
    for (let step = 1; step <= 10; step++) {
        await touch.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: [{ x, y: y + distance * step / 10 }] });
        await page.waitForTimeout(16);
    }
    await page.waitForTimeout(120);
    await touch.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
    await settle(page);
};

const turnWheel = async ({ page }, x, y, distance) => {
    await page.mouse.move(x, y);
    await page.mouse.wheel(0, distance);
    await settle(page);
};

// Scrolls over the list, down (1) or up (-1), until the list stands still, and says how far the page and the list moved
// each time.
const scrollOver = async (opened, act, share, direction) => {
    const box = await place(opened.page, ".saved-score-list", share);
    const distance = Math.min(100, box.height * 0.6);
    // A finger moves against the page, so it starts at the end that it moves away from.
    const y = box.top + box.height / 2 + (act === swipe ? direction * distance / 2 : 0);
    const passes = [];
    let last = await read(opened.page);
    do {
        await act(opened, box.left + box.width / 3, y, distance * (act === swipe ? -direction : direction));
        const now = await read(opened.page);
        passes.push({ page: Math.round(now.page - last.page) * direction, list: Math.round(now.list - last.list) * direction });
        last = now;
    } while (passes.at(-1).list > 0 && passes.length < 10);
    return passes;
};

const checkScrolling = async size => {
    const [width, height, options] = size;
    for (const count of [24, 2]) {
        const opened = await open(size, count);
        const { hidden } = await read(opened.page);
        assert.equal(hidden > 0, count === 24, `${count} scores at ${width} x ${height}: ${hidden} px of the list are out of sight.`);
        const starts = [[0, -1], [1, 1], ...(hidden > 0 ? [[0, 1], [0.5, 1], [0.5, -1], [1, -1]] : [])];
        for (const act of options ? [swipe, turnWheel] : [turnWheel]) {
            for (const [share, direction] of starts) {
                const passes = await scrollOver(opened, act, share, direction);
                const at = `${act.name} ${direction > 0 ? "down" : "up"} from ${share * 100}% of ${count} scores at ${width} x ${height}: ` +
                    JSON.stringify(passes);
                const isAtEnd = hidden === 0 || share === (direction > 0 ? 1 : 0);
                assert.equal(passes.length === 1, isAtEnd, `The list scrolls as long as it can, ${at}`);
                assert.ok(passes.at(-1).page > 20, `The page moves as soon as the list cannot, ${at}`);
            }
        }
        await opened.context.close();
    }
};

// The grip still resizes the list by finger, mouse and keyboard, and beside it a finger scrolls the page.
const checkGrip = async size => {
    const [width, height, options] = size;
    const at = `at ${width} x ${height}`;
    const opened = await open(size, 24);
    const { page } = opened;
    const drag = async (x, y, distance) => {
        if (options) {
            await swipe(opened, x, y, distance);
            return;
        }
        await page.mouse.move(x, y);
        await page.mouse.down();
        await page.mouse.move(x, y + distance, { steps: 5 });
        await page.mouse.up();
        await settle(page);
    };
    let box = await place(page, ".saved-score-resizer", 1);
    let before = await read(page);
    await drag(box.left + box.width / 2, box.top + box.height / 2, 40);
    let after = await read(page);
    assert.equal(after.height, before.height + 40, `The grip makes the list taller ${at}.`);
    assert.equal(after.page, before.page, `The page stays while the grip is dragged ${at}.`);
    await page.locator(".saved-score-resizer").focus();
    await page.keyboard.press("ArrowUp");
    await settle(page);
    assert.equal((await read(page)).height, before.height, `The up arrow makes the list shorter ${at}.`);
    await page.keyboard.press("ArrowDown");
    assert.equal(await page.evaluate(key => localStorage.getItem(key), heightKey), String(before.height + 40));
    await page.reload();
    await page.locator(".saved-score-resizer").waitFor({ timeout: 60000 });
    await settle(page);
    assert.equal((await read(page)).height, before.height + 40, `The height is remembered ${at}.`);

    if (options) {
        for (const share of [0.1, 0.9]) {
            const list = await page.locator(".saved-score-list").boundingBox();
            box = await place(page, ".saved-score-resizer", 1);
            before = await read(page);
            await swipe(opened, list.x + list.width * share, box.top + box.height / 2, -80);
            after = await read(page);
            assert.equal(after.height, before.height, `A swipe beside the grip does not resize the list ${at}.`);
            assert.ok(after.page - before.page > 20, `A swipe beside the grip scrolls the page ${at}.`);
        }
    }
    await opened.context.close();
};

// Search and paging keep working, and a page of few scores leaves no empty space in the list.
const checkList = async size => {
    const { context, page } = await open(size, 24);
    // The page's number changes before its scores are there.
    const show = async text => {
        await page.getByText(text).waitFor();
        await page.waitForFunction(() => !document.querySelector(".saved-score-row").disabled);
    };
    const names = () => page.locator(".saved-score-row strong").allInnerTexts();
    const first = await names();
    assert.equal(first.length, 10);
    await page.getByRole("button", { name: "Next page" }).click();
    await show("Page 2 of 3");
    assert.equal(new Set([...first, ...await names()]).size, 20, "The second page has other scores.");
    await page.getByRole("button", { name: "Next page" }).click();
    await show("Page 3 of 3");
    assert.equal((await names()).length, 4);
    await page.getByRole("searchbox", { name: "Search by title" }).fill("score 24");
    await show("Page 1 of 1");
    assert.deepEqual(await names(), ["Scroll score 24"]);
    const { hidden, last, end } = await read(page);
    assert.equal(hidden, 0);
    assert.ok(end - last < 10, `One score leaves no empty space at ${size[0]} px: ${end - last}`);
    await context.close();
};

try {
    await Promise.all(windows.map(async size => {
        await checkScrolling(size);
        await checkGrip(size);
        await checkList(size);
        console.log(`The saved-score list scrolls, resizes and searches at ${size[0]} x ${size[1]}.`);
    }));
} finally {
    await browser.close();
}
