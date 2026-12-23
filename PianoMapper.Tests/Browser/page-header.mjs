import assert from "node:assert/strict";
import { createRequire } from "node:module";

// The staff under the wordmark: its place, the space between it and the ☰ button, and that it stays out of the way.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true };
const phone = [360, 780, touch];
const desktop = [1400, 900];
const windows = [[320, 568, touch], phone, [640, 360, touch], [641, 360, touch], [764, 340, touch], [768, 700], [769, 700], desktop, [2560, 1300]];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const open = async ([width, height, options]) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" }));
    const page = await context.newPage();
    await page.goto(url);
    await page.locator(".status-chip").waitFor({ timeout: 60000 });
    await page.locator(".saved-score-row").first().waitFor();
    return page;
};
const boxes = page => page.evaluate(() => {
    const box = element => {
        const { left, right, top, bottom, height } = element.getBoundingClientRect();
        return { left, right, top, bottom, height };
    };
    const drawings = [...document.querySelectorAll(".header-staff svg")].filter(drawing => drawing.checkVisibility());
    return {
        toggle: box(document.querySelector(".panel-menu-toggle")), row: box(document.querySelector(".header-staff")),
        drawings: drawings.map(box), notes: Math.max(...[...drawings[0].children].slice(2).map(ink => ink.getBoundingClientRect().right)),
        card: box(document.querySelector(".control-card")), overflow: document.documentElement.scrollWidth - innerWidth,
    };
});

// What the staff changes in the window's corner, as [distance from the button's rounded outline, strength] of every pixel.
const readInk = async page => {
    const clip = { x: 0, y: 0, width: 110, height: 105 };
    const shoot = async visibility => {
        await page.evaluate(visibility => document.querySelector(".header-staff").style.visibility = visibility, visibility);
        return (await page.screenshot({ clip })).toString("base64");
    };
    const images = [await shoot("hidden"), await shoot("")];
    return page.evaluate(async images => {
        const [before, after] = await Promise.all(images.map(async image => {
            const picture = await createImageBitmap(await (await fetch(`data:image/png;base64,${image}`)).blob());
            const canvas = new OffscreenCanvas(picture.width, picture.height).getContext("2d");
            canvas.drawImage(picture, 0, 0);
            return canvas.getImageData(0, 0, picture.width, picture.height);
        }));
        const button = document.querySelector(".panel-menu-toggle");
        const { left, top, right, bottom } = button.getBoundingClientRect();
        const radius = parseFloat(getComputedStyle(button).borderRadius);
        const ink = [];
        for (let index = 0; index < after.data.length; index += 4) {
            const strength = Math.max(...[0, 1, 2].map(color => Math.abs(after.data[index + color] - before.data[index + color])));
            const [x, y] = [index / 4 % after.width + 0.5, Math.floor(index / 4 / after.width) + 0.5];
            const across = Math.max(left + radius - x, 0, x - right + radius);
            const down = Math.max(top + radius - y, 0, y - bottom + radius);
            ink.push([Math.hypot(across, down) - radius, strength]);
        }
        return ink;
    }, images);
};

const checkPlace = async size => {
    const [width, height] = size;
    const at = `at ${width} x ${height}`;
    const page = await open(size);
    await page.locator(".status-chip-close").click();
    // Away from the button, whose look under the pointer would count as a change.
    await page.mouse.move(width - 5, height - 5);
    const { toggle, row, drawings, notes, card, overflow } = await boxes(page);
    assert.equal(drawings.length, 1, `One drawing shows ${at}.`);
    const [staff] = drawings;
    assert.ok(row.height <= 55, `The staff adds no more than 55 px ${at}: ${row.height}`);
    assert.ok(row.top >= toggle.bottom && staff.bottom <= card.top - 4, `The staff stands between the button and the first card ${at}.`);
    assert.ok(staff.right <= width && overflow <= 0, `The staff does not widen the page ${at}.`);
    assert.ok(notes < staff.right, `The notes end before the staff ${at}.`);
    if (width > 1100) {
        assert.ok(Math.abs(staff.right / width - 0.66) < 0.01, `The staff ends at two thirds of a wide window ${at}: ${staff.right}`);
    }

    const ink = await readInk(page);
    const strongest = Math.max(...ink.map(([, strength]) => strength));
    const nearest = least => Math.min(...ink.filter(([, strength]) => strength >= least).map(([distance]) => distance));
    assert.ok(strongest > 60, `The staff is drawn ${at}: ${strongest}`);
    assert.ok(nearest(3) >= 10, `Nothing of the staff is near the button ${at}: ${nearest(3)} px`);
    assert.ok(nearest(strongest / 4) > nearest(3) + 1, `The lines come in from nothing ${at}: ${nearest(strongest / 4)} px`);
    await page.context().close();
};

// The button keeps its whole face, and the message and the menu lie over the staff.
const checkOverStaff = async size => {
    const page = await open(size);
    const at = `at ${size[0]} px`;
    const { toggle } = await boxes(page);
    const isOnTop = (selector, x, y) => page.evaluate(([selector, x, y]) => document.elementFromPoint(x, y)?.closest(selector) !== null, [selector, x, y]);
    assert.ok(await isOnTop(".panel-menu-toggle", toggle.right - 8, toggle.bottom - 1), `The button's lower edge takes a press ${at}.`);
    const message = await page.locator(".status-chip").boundingBox();
    assert.ok(await isOnTop(".status-chip", message.x + message.width / 2, message.y + message.height / 2), `The message is on top ${at}.`);

    await page.locator(".panel-menu-toggle").click();
    const menu = await page.locator(".panel-menu").boundingBox();
    const [clef] = await page.locator(".header-staff svg:visible > path:nth-child(2)").all();
    const { x, y, height } = await clef.boundingBox();
    assert.ok(menu.y < y + height && menu.x < x, `The menu opens over the staff ${at}.`);
    assert.ok(await isOnTop(".panel-menu", x + 5, y + height / 2), `The menu is on top ${at}.`);
    await page.context().close();
};

// A press on the staff while a timed run plays: the run goes on, because the play surface keeps the focus.
const checkRunGoesOn = async size => {
    const page = await open(size);
    const at = `at ${size[0]} px`;
    await page.getByRole("button", { name: "Enable audio" }).click();
    await page.getByText("Sound plays on this device.").waitFor({ timeout: 60000 });
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    await page.getByRole("button", { name: "Start practice" }).click();
    await page.locator(".run-bar-progress", { hasText: "Count-in" }).waitFor();
    const focus = await page.evaluateHandle(() => document.activeElement);
    assert.equal(await page.evaluate(focus => document.querySelector(".play-surface").contains(focus), focus), true);
    await page.evaluate(() => scrollTo({ top: 0, behavior: "instant" }));
    const { row } = await boxes(page);
    // On the notes, in the bend, and to the right of the staff.
    for (const share of [0.3, 0.05, 0.98]) {
        const [x, y] = [row.left + (row.right - row.left) * share, row.top + row.height / 2];
        await (size[2] ? page.touchscreen.tap(x, y) : page.mouse.click(x, y));
        // The abort of a run takes a moment to show.
        await page.waitForTimeout(400);
        assert.equal(await page.evaluate(focus => document.activeElement === focus, focus), true, `A press on the staff does not move the focus ${at}.`);
        assert.equal(await page.getByRole("button", { name: "End practice" }).count(), 1, `A press on the staff does not stop the run ${at}.`);
    }
    await page.context().close();
};

try {
    for (const size of windows) {
        await checkPlace(size);
    }
    for (const size of [phone, desktop]) {
        await checkOverStaff(size);
        await checkRunGoesOn(size);
    }
    console.log("The header's staff comes in from nothing clear of the menu button, ends within the page, and leaves the button, the menu, the message and a timed run alone.");
} finally {
    await browser.close();
}
