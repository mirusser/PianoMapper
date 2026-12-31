import assert from "node:assert/strict";
import { createRequire } from "node:module";

// The staff under the wordmark: its place, the space between it and the ☰ button, and that it stays out of the way.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true };
const phone = [360, 780, touch];
const desktop = [1400, 900];
const windows = [[320, 568, touch], phone, [640, 360, touch], [641, 360, touch], [764, 340, touch], [768, 700], [769, 700], desktop, [2560, 1300]];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const open = async ([width, height, options], midiPermission) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => {
        window.testAutoplayChecked = true;
        return "disallowed";
    } }));
    if (midiPermission) {
        await context.addInitScript(permission => {
            const query = navigator.permissions.query.bind(navigator.permissions);
            navigator.permissions.query = descriptor => descriptor.name === "midi" ? Promise.resolve({ state: permission }) : query(descriptor);
            const input = { id: "input", name: "Test MIDI input", state: "connected" };
            const output = { id: "output", name: "Roland Test Piano", state: "connected", open: async () => { }, send() {} };
            const access = { inputs: new Map([[input.id, input]]), outputs: new Map([[output.id, output]]) };
            window.testMidiAccess = access;
            Object.defineProperty(navigator, "requestMIDIAccess", { value: () => window.testMidiDenied
                ? Promise.reject(new Error("MIDI access denied for test"))
                : Promise.resolve(access) });
        }, midiPermission);
    }
    const page = await context.newPage();
    await page.goto(url);
    await page.waitForFunction(() => window.testAutoplayChecked, undefined, { timeout: 60000 });
    await page.locator(".saved-score-row").first().waitFor();
    return page;
};

const showMidiAudioHint = async page => {
    await page.evaluate(() => {
        const [input] = window.testMidiAccess.inputs.values();
        input.onmidimessage({ data: new Uint8Array([0x90, 60, 80]), timeStamp: performance.now() });
    });
    await page.locator(".status-chip", { hasText: "Click or tap anywhere for audio." }).waitFor();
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
        panel: box(document.querySelector(".visualization-panel")),
        brand: box(document.querySelector(".page-header-brand")),
        midi: box(document.querySelector(".header-midi-button")),
        audio: box(document.querySelector(".audio-menu-toggle")),
        overflow: document.documentElement.scrollWidth - innerWidth,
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
            const picture = new Image();
            picture.src = `data:image/png;base64,${image}`;
            await picture.decode();
            const canvas = new OffscreenCanvas(picture.naturalWidth, picture.naturalHeight).getContext("2d");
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

const checkNoticeLayout = async (page, width) => {
    const notice = page.locator(".status-chip");
    const { x, y, width: noticeWidth, height } = await notice.boundingBox();
    const close = await notice.locator(".status-chip-close").boundingBox();
    const menu = await page.locator(".panel-menu-toggle").boundingBox();
    const audio = await page.locator(".audio-menu-toggle").boundingBox();
    const header = await page.locator(".page-header").boundingBox();
    const panel = await page.locator(".visualization-panel").boundingBox();
    const at = `at ${width} px`;
    assert.ok(y >= audio.y + audio.height, `The notice stays below Audio ${at}.`);
    if (width <= 768) {
        assert.ok(y - Math.max(menu.y + menu.height, audio.y + audio.height) >= 8,
            `The notice has at least 8 px of space below the header controls ${at}.`);
        assert.ok(Math.abs(x - header.x) < 1 && Math.abs(noticeWidth - header.width) < 1,
            `The notice fills the header ${at}.`);
        assert.equal(await page.locator(".header-staff").evaluate(element => getComputedStyle(element).visibility), "hidden");
    } else {
        assert.ok(noticeWidth <= 416, `The desktop notice is at most 26rem wide ${at}.`);
        assert.equal(await page.locator(".header-staff").evaluate(element => getComputedStyle(element).visibility), "visible");
    }
    assert.ok(close.width >= 44 && close.height >= 44, `The close button has a 44 px touch target ${at}.`);
    assert.equal(await notice.locator(":scope > .action-icon").count(), 1, `The notice has a leading icon ${at}.`);
    assert.ok(y + height <= panel.y, `The notice stays clear of the grand staff controls ${at}.`);
};

const checkPlace = async size => {
    const [width, height] = size;
    const at = `at ${width} x ${height}`;
    const page = await open(size, "granted");
    await showMidiAudioHint(page);
    await checkNoticeLayout(page, width);
    const withMessage = await page.locator(".visualization-panel").boundingBox();
    await page.locator(".status-chip-close").click();
    // Away from the button, whose look under the pointer would count as a change.
    await page.mouse.move(width - 5, height - 5);
    const { toggle, row, drawings, notes, panel, brand, midi, audio, overflow } = await boxes(page);
    assert.equal(withMessage.y, panel.top, `The message does not move the grand staff, which comes first on the page ${at}.`);
    assert.ok(midi.left >= brand.right && audio.left >= midi.right, `The audio controls follow the brand without overlapping ${at}.`);
    assert.ok(Math.abs(midi.top - toggle.top) < 1 && Math.abs(audio.top - toggle.top) < 1, `Both audio controls share the header row ${at}.`);
    assert.ok(audio.right <= width && midi.height >= 40 && audio.height >= 40, `The header controls fit and are easy to tap ${at}.`);
    assert.equal(drawings.length, 1, `One drawing shows ${at}.`);
    const [staff] = drawings;
    assert.ok(row.height <= 55, `The staff adds no more than 55 px ${at}: ${row.height}`);
    assert.ok(row.top >= toggle.bottom && staff.bottom <= panel.top - 4, `The staff stands between the button and the first panel ${at}.`);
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
    const page = await open(size, "granted");
    await showMidiAudioHint(page);
    const at = `at ${size[0]} px`;
    const toggle = await page.locator(".panel-menu-toggle").boundingBox();
    const isOnTop = (selector, x, y) => page.evaluate(([selector, x, y]) => document.elementFromPoint(x, y)?.closest(selector) !== null, [selector, x, y]);
    assert.ok(await isOnTop(".panel-menu-toggle", toggle.x + toggle.width - 8, toggle.y + toggle.height - 1), `The button's lower edge takes a press ${at}.`);
    const message = await page.locator(".status-chip").boundingBox();
    assert.ok(await isOnTop(".status-chip", message.x + message.width / 2, message.y + message.height / 2), `The message is on top ${at}.`);
    const audio = await page.locator(".audio-menu-toggle").boundingBox();
    assert.ok(message.y >= audio.y + audio.height, `The message stays below the Audio button ${at}.`);

    await page.locator(".status-chip-close").click();
    await page.locator(".panel-menu-toggle").click();
    const menu = await page.locator(".panel-menu").boundingBox();
    const [clef] = await page.locator(".header-staff svg:visible > path:nth-child(2)").all();
    const { x, y, height } = await clef.boundingBox();
    assert.ok(menu.y < y + height && menu.x < x, `The menu opens over the staff ${at}.`);
    assert.ok(await isOnTop(".panel-menu", x + 5, y + height / 2), `The menu is on top ${at}.`);
    await page.context().close();
};

// The compact header keeps connection, device details and source selection available on every screen.
const checkAudioMenu = async size => {
    const page = await open(size, "prompt");
    const at = `at ${size[0]} px`;
    const audio = page.getByRole("button", { name: "Audio", exact: true });
    const popover = page.locator("#audio-controls-popover");
    const disconnected = page.getByRole("button", { name: /MIDI not connected.*Connect MIDI piano/ });
    const connected = page.getByRole("button", { name: /MIDI connected.*Reconnect MIDI piano/ });
    assert.equal(await popover.isVisible(), false, `Audio settings start collapsed ${at}.`);
    assert.equal(await page.locator(".play-surface .header-midi-button").count(), 0, `MIDI is in the header ${at}.`);
    // The first click lets audio start, which fails here.
    await page.evaluate(() => {
        window.testAudioContext = window.AudioContext;
        window.AudioContext = class { constructor() { throw new Error("Audio start failed for test"); } };
    });
    await disconnected.click();
    await connected.waitFor();
    await page.locator(".status-chip-warning", { hasText: "Audio could not start. Open Audio and select Enable audio to try again." }).waitFor();
    await audio.click();
    await popover.waitFor();
    const bounds = await popover.boundingBox();
    const button = await audio.boundingBox();
    assert.ok(bounds.x >= 0 && bounds.x + bounds.width <= size[0] && bounds.y >= button.y + button.height, `The Audio menu fits below the header ${at}.`);
    const details = popover.locator(".midi-connection-summary");
    assert.match(await details.textContent(), /Test MIDI input[\s\S]*Roland Test Piano/);
    const enableAudio = popover.getByRole("button", { name: "Enable audio" });
    const device = popover.getByRole("button", { name: "This device", exact: true });
    const midi = popover.getByRole("button", { name: "MIDI piano", exact: true });
    assert.equal(await midi.isEnabled(), false);
    const audioError = popover.getByText("Audio could not start. Select Enable audio to try again.", { exact: true });
    await audioError.waitFor();
    await page.evaluate(() => { window.AudioContext = window.testAudioContext; });
    await enableAudio.click();
    await popover.locator("button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.locator(".status-chip").waitFor({ state: "detached" });
    assert.equal(await audioError.isVisible(), false, `A successful retry clears the error ${at}.`);
    await midi.click();
    await popover.locator(".sound-source-option[aria-pressed=true]:enabled", { hasText: "MIDI piano" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Switching sound is quiet.");
    assert.equal(await midi.getAttribute("aria-pressed"), "true");
    await page.evaluate(() => {
        const access = window.testMidiAccess;
        for (const port of [...access.inputs.values(), ...access.outputs.values()]) port.state = "disconnected";
        access.onstatechange();
    });
    await disconnected.waitFor();
    await page.getByText("MIDI piano disconnected. Reconnect it or select This device.").waitFor();
    assert.equal(await page.locator(".status-chip.status-chip-warning > .action-icon").count(), 1,
        "A MIDI disconnection uses the warning icon.");
    assert.equal(await midi.isEnabled(), false);
    await device.click();
    await popover.locator(".sound-source-option[aria-pressed=true]:enabled", { hasText: "This device" }).waitFor({ timeout: 60000 });
    await page.locator(".status-chip").waitFor({ state: "detached" });
    await page.keyboard.press("Escape");
    assert.equal(await popover.isVisible(), false, `Escape dismisses Audio ${at}.`);
    await page.evaluate(() => { window.testMidiDenied = true; });
    await disconnected.click();
    await page.locator(".status-chip", { hasText: "MIDI could not connect" }).waitFor();
    await page.evaluate(() => {
        window.testMidiDenied = false;
        const access = window.testMidiAccess;
        for (const port of [...access.inputs.values(), ...access.outputs.values()]) port.state = "connected";
    });
    await disconnected.click();
    await connected.waitFor();
    await page.locator(".status-chip").waitFor({ state: "detached" });
    await audio.click();
    await page.locator(".panel-menu-toggle").click();
    assert.equal(await popover.isVisible(), false, `Opening Panels dismisses Audio ${at}.`);
    await page.context().close();
};

// A press on the message's × or on the staff while a timed run plays: the run goes on, because the play surface keeps the focus.
const checkRunGoesOn = async size => {
    const page = await open(size, "prompt");
    const at = `at ${size[0]} px`;
    await page.getByRole("button", { name: /MIDI not connected.*Connect MIDI piano/ }).click();
    await page.getByRole("button", { name: /MIDI connected.*Reconnect MIDI piano/ }).waitFor();
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 60000 });
    await page.getByRole("button", { name: "MIDI piano", exact: true }).click();
    await page.locator(".sound-source-option[aria-pressed=true]:enabled", { hasText: "MIDI piano" }).waitFor();
    await page.locator(".status-chip").waitFor({ state: "detached" });
    await page.keyboard.press("Escape");
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "Loading a score is quiet.");
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await page.locator(".run-bar-progress", { hasText: "Count-in" }).waitFor();
    assert.equal(await page.locator(".status-chip").count(), 0, "The count-in is shown in the run bar only.");

    await page.evaluate(() => {
        const access = window.testMidiAccess;
        for (const port of [...access.inputs.values(), ...access.outputs.values()]) port.state = "disconnected";
        access.onstatechange();
    });
    await page.locator(".status-chip", { hasText: "MIDI piano disconnected" }).waitFor();
    const focus = await page.evaluateHandle(() => document.activeElement);
    assert.equal(await page.evaluate(focus => document.querySelector(".play-surface").contains(focus), focus), true);
    await page.evaluate(() => scrollTo({ top: 0, behavior: "instant" }));
    await checkNoticeLayout(page, size[0]);
    const warning = await page.locator(".status-chip").boundingBox();
    const title = await page.locator(".piece-heading > h2").boundingBox();
    assert.ok(warning.y + warning.height <= title.y, `The disconnect warning stays clear of the piece title ${at}.`);
    await page.locator(".status-chip-close").click();
    assert.equal(await page.evaluate(focus => document.activeElement === focus, focus), true, `Closing the message does not move the focus ${at}.`);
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

// The title loads the page again. It is a link that looks like the text it was: only a keyboard shows where it is.
const checkTitle = async size => {
    const page = await open(size);
    const at = `at ${size[0]} px`;
    const title = page.getByRole("link", { name: "PianoER", exact: true });
    const read = () => title.evaluate(link => {
        const [own, text] = [getComputedStyle(link), getComputedStyle(link.parentElement)];
        const looks = ["fontFamily", "fontSize", "fontWeight", "letterSpacing", "lineHeight", "textTransform", "color"];
        const [box, line] = [link.getBoundingClientRect(), link.parentElement.getBoundingClientRect()];
        return {
            differs: looks.filter(look => own[look] !== text[look]), underline: own.textDecorationLine, background: own.backgroundColor,
            border: own.borderStyle, padding: own.padding, outline: own.outlineStyle, gradient: text.backgroundImage !== "none",
            isOnLine: Math.abs(box.left - line.left) < 1 && box.right <= line.right + 1,
        };
    });
    const plain = {
        differs: [], underline: "none", background: "rgba(0, 0, 0, 0)", border: "none", padding: "0px", outline: "none", gradient: true, isOnLine: true,
    };
    assert.deepEqual(await read(), plain, `The title looks like plain text ${at}.`);
    const { x, y, width, height } = await title.boundingBox();
    // A finger may land above or below the letters. The menu button beside it keeps its own room.
    const hits = await page.evaluate(points => points.map(([x, y]) => document.elementFromPoint(x, y)?.closest("a, button")?.className ?? "none"),
        [[x + width / 2, y + height / 2 - 20], [x + width / 2, y + height / 2 + 20], [x - 14, y + height / 2]]);
    assert.deepEqual(hits.slice(0, 2), ["", ""], `The title is 44 px high for a finger ${at}.`);
    assert.match(hits[2], /panel-menu-toggle/, `The menu button is still beside it ${at}.`);

    const loadsAgain = async (act, how) => {
        await page.evaluate(() => { window.isOldPage = true; });
        await Promise.all([page.waitForEvent("load"), act()]);
        await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
        assert.equal(await page.evaluate(() => window.isOldPage), undefined, `${how} loads the page again ${at}.`);
        assert.equal(page.url(), new URL("./", url).href);
    };
    if (size[2]) {
        await loadsAgain(() => title.tap(), "A tap on the title");
    } else {
        await title.hover();
        assert.deepEqual(await read(), plain, `The title does not change under the mouse ${at}.`);
        await loadsAgain(() => title.click(), "A click on the title");
    }
    for (let count = 0; count < 5 && !await title.evaluate(link => link === document.activeElement); count++) {
        await page.keyboard.press("Tab");
    }
    assert.equal((await read()).outline, "solid", `The keyboard shows that the title has the focus ${at}.`);
    await loadsAgain(() => page.keyboard.press("Enter"), "Enter on the title");
    await page.context().close();
};

try {
    for (const size of windows) {
        await checkPlace(size);
    }
    for (const size of [phone, desktop]) {
        await checkTitle(size);
        await checkOverStaff(size);
        await checkAudioMenu(size);
    }
    for (const size of [windows[0], phone, windows[2], desktop]) {
        await checkRunGoesOn(size);
    }
    console.log("Header staff, responsive MIDI and Audio controls, MIDI connection and source switching, popovers, messages and timed practice passed.");
} finally {
    await browser.close();
}
