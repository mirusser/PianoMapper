import assert from "node:assert/strict";
import { createRequire } from "node:module";

// The grand staff in full screen: what shows there, how it is drawn, and that a run, the focus and the page survive the switch.
// A headless browser does not end its own full screen on Escape, so the script ends it as the browser would.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const touch = { isMobile: true, hasTouch: true, deviceScaleFactor: 3 };
const windows = [[360, 780, touch], [764, 340, touch], [764, 360, touch], [768, 1024, touch], [1366, 640], [1366, 768], [1440, 900], [2560, 1300],
    [600, 800, touch]];
// Below this height one row shows at a time (app.css).
const lowWindowHeight = 576;
// Up to this width, an upright phone, the buttons have two lines (app.css).
const twoLinesWidth = 624;
const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});

const open = async ([width, height, options], hasFullScreen = true) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(hasApi => {
        if (!hasApi) {
            // As in Safari on an iPhone.
            delete Element.prototype.requestFullscreen;
        }
        const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
        window.pressMidiKey = (isDown, note) =>
            input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    }, hasFullScreen);
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", error => page.errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    // Only once audio runs does the page hear its keys and take the focus from a score that is opened.
    await page.locator(".sound-source-option:enabled").first().waitFor({ state: "attached", timeout: 60000 });
    page.windowHeight = height;
    return page;
};
const close = async page => {
    assert.deepEqual(page.errors, []);
    await page.context().close();
};

const button = page => page.locator(".full-screen-button");
const press = async (page, name) => {
    await page.getByRole("button", { name, exact: true }).click();
    await page.locator(`.full-screen-button[title="${name === "Full screen" ? "Exit full screen" : "Full screen"}"]`).waitFor();
    await page.waitForTimeout(150);
};
const enter = page => press(page, "Full screen");
const leave = page => press(page, "Exit full screen");
const openScore = async (page, index) => {
    await page.locator(".saved-score-row").nth(index).click();
    await page.locator(".score-row-label").first().waitFor();
    await page.waitForTimeout(600);
};

const measure = page => page.evaluate(() => {
    const isShown = element => element.checkVisibility({ visibilityProperty: true });
    const toBox = element => {
        const { left, top, right, bottom, width, height } = element.getBoundingClientRect();
        return { left, top, right, bottom, width, height };
    };
    const panel = document.querySelector(".grand-staff-panel");
    const box = selector => toBox(panel.querySelector(selector));
    return {
        window: { left: 0, top: 0, right: document.documentElement.clientWidth, bottom: innerHeight },
        fills: Boolean(document.fullscreenElement),
        panel: toBox(panel),
        sheet: box(".score-sheet"),
        stack: box(".piano-canvas-stack"),
        button: box(".full-screen-button"),
        controls: [...panel.querySelectorAll(".grand-staff-header :is(button, input), .grand-staff-footer button")].filter(isShown)
            .map(control => ({
                name: control.ariaLabel ?? control.textContent.trim(), isButton: control.matches("button"),
                isCut: control.scrollWidth > control.clientWidth, ...toBox(control),
            })),
        readout: toBox(panel.querySelector(".run-bar-readout")),
        rows: [...panel.querySelectorAll(".score-canvas-layer")].filter(isShown).map(layer => {
            const canvas = layer.querySelector("canvas");
            return { room: toBox(layer), ...toBox(canvas), pixels: [canvas.width, canvas.height] };
        }),
        labels: [...panel.querySelectorAll(".score-row-label > span:first-child")].filter(isShown).map(label => label.textContent),
        pixelRatio: devicePixelRatio,
        // What Tab could reach under the staff.
        reachable: [...document.querySelectorAll("button, a, input, summary, [role=combobox], [tabindex='0']")]
            .filter(element => isShown(element) && !panel.contains(element) && !element.contains(panel)).length,
    };
});
const isInside = (inner, outer) => inner.left >= outer.left - 0.5 && inner.right <= outer.right + 0.5 &&
    inner.top >= outer.top - 0.5 && inner.bottom <= outer.bottom + 0.5;
const overlaps = (a, b) =>
    a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5;

const checkPlace = ({ button: corner, sheet, stack, panel }, where) => {
    assert.ok(corner.top >= sheet.bottom, `${where}: the button covers nothing of the staff.`);
    assert.ok(corner.bottom <= panel.bottom + 0.5, `${where}: the button is in the panel.`);
    assert.ok(Math.abs(corner.right - stack.right) <= 10, `${where}: the button is in the right corner.`);
};

const checkFullScreen = (state, where) => {
    assert.deepEqual({ ...state.panel, width: 0, height: 0 }, { ...state.window, width: 0, height: 0 }, where);
    checkPlace(state, where);
    assert.equal(state.reachable, 0, `${where}: nothing under the staff can take the focus.`);
    for (const control of state.controls) {
        assert.ok(isInside(control, state.window), `${where}: ${control.name} is on the screen.`);
        assert.ok(!overlaps(control, state.sheet), `${where}: ${control.name} is clear of the staff.`);
        const other = state.controls.find(candidate => candidate !== control && overlaps(candidate, control));
        assert.equal(other?.name, undefined, `${where}: ${control.name} is clear of other buttons.`);
    }

    assert.ok(state.sheet.top >= 0 && state.sheet.bottom <= state.window.bottom, `${where}: the staff is on the screen.`);
    const middles = state.controls.filter(control => control.isButton).map(({ top, bottom }) => (top + bottom) / 2);
    const lines = new Set(middles.map(middle => middles.findIndex(other => Math.abs(other - middle) < 2)));
    assert.equal(lines.size, state.window.right <= twoLinesWidth ? 2 : 1, `${where}: the buttons' lines`);
    assert.ok(state.button.right <= state.sheet.right + 0.5, `${where}: the way out ends with the staff, off the screen's edge.`);

    const used = state.rows.reduce((height, row) => height + row.room.height, 0);
    const free = Math.min(...state.controls.map(control => control.top));
    // An upright screen has more height than rows of its width can use (canvas.js).
    const highest = state.rows.length * Math.max(0.475 * state.window.right, 304);
    assert.ok(used >= Math.min(free - 90, highest - 2), `${where}: the staff has ${used} px of ${free} px.`);
    for (const row of state.rows) {
        assert.ok(isInside(row, row.room), `${where}: the picture is in its row.`);
        assert.ok(Math.abs(row.room.height - state.rows[0].room.height) < 0.5, `${where}: the rows have equal room.`);
    }
    checkSharpness(state, where);
};
// Full screen shows both rows at once. The page scrolls, so its rows may be higher than all of a low screen.
const checkIsLarger = (full, page, where) => {
    const [fullHeight, pageHeight] = [full, page].map(({ rows }) => rows.reduce((height, row) => height + row.height, 0));
    if (pageHeight < full.window.bottom - 120) {
        assert.ok(fullHeight > pageHeight, `${where}: the rows have ${fullHeight} px, and ${pageHeight} px on the page.`);
    }
};
const checkSharpness = (state, where) => {
    for (const { width, height, pixels } of state.rows) {
        assert.deepEqual(pixels, [Math.round(width * state.pixelRatio), Math.round(height * state.pixelRatio)], `${where}: sharp`);
    }
};

// From the left edge of the first to the right edge of the last of the controls that a name fits.
const getSpan = ({ controls }, name, count, where) => {
    const boxes = controls.filter(control => name.test(control.name));
    assert.equal(boxes.length, count, `${where}: ${name} is on the screen.`);
    return [Math.min(...boxes.map(({ left }) => left)), Math.max(...boxes.map(({ right }) => right))].map(Math.round);
};
const playbackButtons = /^(Play|Pause|Resume|Stop) score$/;

// The buttons of an upright phone take two lines in every state and stay where they are, with the figures between them. In an
// exercise its tempo has the place of Play score and Stop.
const checkButtonLines = async size => {
    const page = await open(size);
    const [width, height] = size;
    const places = [];
    let playback;
    const check = async (state, readout) => {
        const where = `${width}x${height}, ${state}`;
        const measured = await measure(page);
        checkFullScreen(measured, where);
        const [names, count] = state === "exercise" ? [/tempo/i, 3] : [playbackButtons, 2];
        playback ??= getSpan(measured, names, count, where);
        assert.deepEqual(getSpan(measured, names, count, where), playback, `${where}: ${names} has the same place as before.`);
        for (const { name, isButton, isCut, ...box } of measured.controls) {
            assert.ok(!isCut, `${where}: ${name} fits its button.`);
            if (state === "exercise" && names.test(name)) {
                assert.ok(!isButton || (box.height >= 44 && box.width >= 44), `${where}: ${name} has room for a finger.`);
                continue;
            }
            assert.ok(box.height >= 44 && box.width >= (name === "Stop score" ? 40 : 44), `${where}: ${name} has room for a finger.`);
            const known = places.find(place => overlaps(place, box));
            assert.deepEqual([box.left, box.right].map(Math.round), [(known ?? box).left, (known ?? box).right].map(Math.round),
                `${where}: ${name} stands where a button stood before.`);
            places.push(box);
        }
        const text = page.locator(".run-bar-readout");
        if (readout && width >= 360) {
            assert.match(await text.innerText(), readout, where);
            assert.ok(!measured.controls.some(control => overlaps(control, measured.readout)), `${where}: the figures cover no button.`);
            assert.ok(await text.evaluate(element => element.scrollWidth <= element.clientWidth), `${where}: the figures fit.`);
        }
    };
    const play = async notes => {
        for (const note of notes) {
            await page.evaluate(value => window.pressMidiKey(true, value), note);
            await page.waitForTimeout(150);
            await page.evaluate(value => window.pressMidiKey(false, value), note);
            await page.waitForTimeout(150);
        }
    };

    await enter(page);
    await check("free play");
    await page.getByRole("button", { name: "Start exercise" }).click();
    await page.getByRole("button", { name: "End exercise" }).first().waitFor();
    await play([21]);
    await check("exercise", /Wrong pitch/);
    await page.getByRole("button", { name: "End exercise" }).first().click();
    await leave(page);
    await openScore(page, 1);
    await enter(page);
    await check("score");
    await play([61]);
    await check("note checking", /Wrong pitch/);
    await page.getByRole("button", { name: "Play score" }).click();
    await page.waitForTimeout(700);
    await check("playback");
    await page.getByRole("button", { name: "Pause score" }).click();
    await page.getByRole("button", { name: "Resume score" }).waitFor();
    await check("paused playback");
    await page.getByRole("button", { name: "Stop score" }).click();
    await page.getByRole("button", { name: "Play along", exact: true }).first().click();
    await page.getByText(/^Count-in 2/).first().waitFor({ state: "attached" });
    await check("count-in", /^Count-in\n?\s?2\s?of\s?4$/);
    await page.waitForFunction(() => !/Count-in/.test(document.querySelector(".run-bar-readout").textContent));
    await play([61]);
    await check("practice", /Wrong pitch/);
    await close(page);
};

// The tempo and the metronome of an exercise can be changed without leaving full screen or opening Staff view.
const checkExercise = async size => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} exercise`;
    const press = locator => size[2] ? locator.tap() : locator.click();
    const header = page.locator(".grand-staff-header");
    const tempo = header.getByRole("spinbutton", { name: "Tempo (BPM)" });
    const isPhone = !(await tempo.isVisible());
    await enter(page);
    const before = await measure(page);
    await press(header.locator(".run-bar-command"));
    await header.getByRole("button", { name: "End exercise" }).waitFor();
    await page.waitForTimeout(300);
    const state = await measure(page);
    checkFullScreen(state, where);
    if (isPhone) {
        for (const [name, count, other] of [[/tempo/i, 3, playbackButtons], [/metronome/, 1], [/Staff view/, 1], [/full screen/, 1]]) {
            assert.deepEqual(getSpan(state, name, count, where), getSpan(before, other ?? name, other ? 2 : 1, where),
                `${where}: ${name} is where ${other ?? "it"} was before the exercise.`);
        }
    } else {
        getSpan(state, /tempo/i, 3, where);
    }

    const bpm = Number(await tempo.inputValue());
    await press(header.getByRole("button", { name: "Increase tempo" }));
    await press(header.getByRole("button", { name: "Increase tempo" }));
    assert.equal(Number(await tempo.inputValue()), bpm + 2, `${where}: the tempo can be changed.`);
    await press(page.locator("#staff-metronome"));
    await page.locator("#staff-metronome[data-beat]").waitFor();
    await press(page.locator("#staff-metronome"));
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    const places = ({ controls }) => controls.map(({ left, top, width }) => [left, top, width].map(Math.round));
    assert.deepEqual(places(await measure(page)), places(state), `${where}: nothing moves.`);
    assert.equal(await page.locator(".staff-view-tempo").count(), 0, `${where}: Staff view stays closed.`);
    if (isPhone) {
        // It would be there twice.
        await press(page.getByRole("button", { name: "Staff view", exact: true }));
        assert.equal(await page.locator(".staff-view-tempo").isVisible(), false, `${where}: one tempo is enough.`);
        await press(page.getByRole("button", { name: "Staff view", exact: true }));
        await leave(page);
        assert.equal(await tempo.isVisible(), false, `${where}: outside full screen it is in Staff view.`);
        await press(page.getByRole("button", { name: "Staff view", exact: true }));
        assert.equal(await page.locator(".staff-view-tempo input").inputValue(), String(bpm + 2));
        await press(page.locator(".staff-view-tempo").getByRole("button", { name: "Decrease tempo" }));
        assert.equal(await page.locator(".staff-view-tempo input").inputValue(), String(bpm + 1), `${where}: it works there too.`);
    }
    await close(page);
};

// On a phone on its side the playback button keeps its place and holds each of its texts, also where its row is tightest.
const checkPlaybackButton = async widths => {
    const page = await open([widths[0], 340, touch], false);
    await openScore(page, 1);
    await enter(page);
    const playback = page.locator(".staff-transport-play");
    const places = new Map();
    for (const name of ["Play score", "Pause score", "Resume score"]) {
        await page.getByRole("button", { name, exact: true }).waitFor();
        for (const width of widths) {
            await page.setViewportSize({ width, height: 340 });
            await page.waitForTimeout(100);
            const { room, padding, place } = await playback.evaluate(element => {
                const [box, icon, label] = [element, element.querySelector("svg"), element.querySelector(":scope > span")]
                    .map(part => part.getBoundingClientRect());
                return {
                    room: Math.min(icon.left - box.left, box.right - label.right),
                    padding: parseFloat(getComputedStyle(element).paddingLeft),
                    place: [box.left, box.right].map(Math.round),
                };
            });
            assert.ok(room >= padding, `${width}x340: ${name} has ${room} px to the button's edges.`);
            assert.deepEqual(place, places.get(width) ?? place, `${width}x340: the button keeps its place as ${name}.`);
            places.set(width, place);
        }
        await playback.click();
    }
    await close(page);
};

// The color key scrolls where it has no room, which must not cut the white rims its marks have on a light staff.
const checkColorKey = async size => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} color key`;
    await openScore(page, 1);
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await page.locator(".staff-theme-choices > button", { hasText: "Light" }).click();
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    await enter(page);
    await page.getByRole("button", { name: "Color key", exact: true }).click();
    const { rims, isCut, spaces } = await page.locator("#grand-staff-color-key").evaluate(key => {
        const edges = key.getBoundingClientRect();
        const marks = [...key.querySelectorAll(".legend-mark")].map(mark => ({
            rim: parseFloat(getComputedStyle(mark).boxShadow.match(/([\d.]+)px$/)?.[1]), box: mark.getBoundingClientRect(),
        }));
        const rows = [...key.querySelectorAll(".legend > span")].map(row => row.getBoundingClientRect());
        return {
            rims: marks.map(({ rim }) => rim),
            isCut: marks.some(({ rim, box }) => box.left - rim < edges.left || box.right + rim > edges.right ||
                box.top - rim < edges.top || box.bottom + rim > edges.bottom),
            spaces: {
                row: rows[1].top - rows[0].bottom,
                buttons: document.querySelector(".run-bar-command").getBoundingClientRect().top - rows.at(-1).bottom,
            },
        };
    });
    assert.deepEqual(rims, [2, 2, 2], `${where}: every mark has its rim.`);
    assert.equal(isCut, false, `${where}: no rim is cut off.`);
    assert.ok(spaces.buttons > spaces.row, `${where}: its last row is nearer to its own rows than to the buttons, ${JSON.stringify(spaces)}`);
    await close(page);
};

// A finger that has left the screen leaves no button lit.
const checkTap = async size => {
    const page = await open(size);
    await openScore(page, 1);
    const look = locator => locator.evaluate(element => {
        const { backgroundColor, borderBottomColor, color } = getComputedStyle(element);
        return [backgroundColor, borderBottomColor, color].join();
    });
    const tap = async locator => {
        await locator.scrollIntoViewIfNeeded();
        const box = await locator.boundingBox();
        await page.touchscreen.tap(box.x + box.width / 2, box.y + box.height / 2);
        await page.waitForTimeout(500);
    };
    const before = await look(button(page));
    await tap(button(page));
    assert.equal(await look(button(page)), before, "The way out does not look pressed.");
    const next = page.getByRole("button", { name: "Next measure" });
    const lookOfNext = await look(next);
    await tap(next);
    await page.getByRole("button", { name: "Previous measure" }).and(page.locator(":enabled")).waitFor();
    assert.equal(await look(next), lookOfNext);

    // Nor a row of Staff view, once its switch is as it was.
    await tap(page.getByRole("button", { name: "Staff view", exact: true }));
    const row = page.locator(".staff-view-options > .control-checkbox", { hasText: "Note lengths" });
    const lookOfRow = await look(row);
    await tap(row);
    await tap(row);
    assert.equal(await look(row), lookOfRow);
    await close(page);
};

// The staff gets the focus when it takes the screen, which must not leave a ring round it, whichever way out.
const checkFocusRing = async size => {
    const getRing = page => page.locator(".play-surface").evaluate(surface => {
        const { outlineStyle, outlineWidth, outlineColor } = getComputedStyle(surface);
        return { isFocused: surface === document.activeElement, ring: outlineStyle === "none" ? null : `${outlineWidth} ${outlineColor}` };
    });
    const tap = async page => {
        await button(page).scrollIntoViewIfNeeded();
        const { x, y, width, height } = await button(page).boundingBox();
        await (size[2] ? page.touchscreen.tap(x + width / 2, y + height / 2) : page.mouse.click(x + width / 2, y + height / 2));
    };
    const befores = {
        "a new page": async () => {},
        "an opened score": page => openScore(page, 1),
        "a computer key": async page => {
            await page.locator(".play-surface").evaluate(surface => surface.focus());
            await page.keyboard.press("a");
        },
    };
    const waysOut = {
        "its button": tap,
        // The headless browser stays in full screen on Escape.
        Escape: async page => {
            await page.keyboard.press("Escape");
            await page.evaluate(() => document.fullscreenElement && document.exitFullscreen());
        },
        "the browser": page => page.evaluate(() => document.exitFullscreen()),
    };
    for (const [before, prepare] of Object.entries(befores)) {
        for (const [wayOut, goOut] of Object.entries(waysOut)) {
            const page = await open(size);
            await prepare(page);
            await tap(page);
            await page.locator('.full-screen-button[title="Exit full screen"]').waitFor();
            assert.equal((await getRing(page)).ring, null, `full screen after ${before}`);
            await goOut(page);
            await page.locator('.full-screen-button[title="Full screen"]').waitFor();
            await page.waitForTimeout(200);
            assert.deepEqual(await getRing(page), { isFocused: true, ring: null }, `${before}, back with ${wayOut}`);

            // Tab passes the staff by. A ring shows only when it is given the focus of a button that a keyboard user pressed.
            await page.evaluate(() => document.activeElement.blur());
            const first = page.locator(".play-surface :is(button:enabled, [tabindex='0'], summary)").first();
            await first.focus();
            await page.keyboard.press("Shift+Tab");
            assert.equal(await page.evaluate(() => document.querySelector(".play-surface").contains(document.activeElement)), false, "Tab passes the staff by");
            await page.locator(".play-surface").evaluate(surface => surface.focus());
            assert.deepEqual(await getRing(page), { isFocused: true, ring: "3px rgb(255, 123, 213)" }, "given the focus of a keyboard user");
            await close(page);
        }
    }
};

// Where the cursor is in its row, as parts of the picture.
const readCursor = page => page.evaluate(() => {
    const cursor = [...document.querySelectorAll(".score-playback-cursor")].find(element => element.checkVisibility());
    if (!cursor) {
        return null;
    }
    const canvas = cursor.parentElement.querySelector("canvas").getBoundingClientRect();
    const box = cursor.getBoundingClientRect();
    return {
        isShown: cursor.checkVisibility({ visibilityProperty: true }),
        x: (box.left - canvas.left) / canvas.width,
        middle: (box.top + box.height / 2 - canvas.top) / canvas.height,
        height: box.height / canvas.height,
    };
});

const countInk = page => page.locator(".score-canvas-layer canvas").first().evaluate(canvas => {
    const { data } = canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height);
    let ink = 0;
    for (let index = 0; index < data.length; index += 4) {
        ink += data[index] < 128 ? 1 : 0;
    }
    return ink / (canvas.width * canvas.height);
});

const getStaffTop = page => page.locator(".score-sheet").evaluate(sheet => sheet.getBoundingClientRect().top);

const checkFreePlay = async size => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} free play`;
    await button(page).scrollIntoViewIfNeeded();
    const before = await measure(page);
    checkPlace(before, where);
    checkSharpness(before, where);
    assert.equal(before.button.height, size[2] ? 44 : 36);

    await enter(page);
    const full = await measure(page);
    assert.equal(full.fills, true);
    checkFullScreen(full, `${where}, full screen`);
    checkIsLarger(full, before, where);
    assert.equal(full.rows.length, size[1] < lowWindowHeight ? 1 : 2);

    // A MIDI key writes its note on the new, larger staff.
    const empty = await countInk(page);
    await page.evaluate(() => window.pressMidiKey(true, 76));
    await page.waitForTimeout(400);
    await page.evaluate(() => window.pressMidiKey(false, 76));
    assert.ok(await countInk(page) > empty, `${where}: a played note is on the staff.`);

    await page.evaluate(() => document.exitFullscreen());
    await page.locator('.full-screen-button[title="Full screen"]').waitFor();
    await page.waitForTimeout(200);
    const after = await measure(page);
    assert.ok(Math.abs(after.sheet.top - before.sheet.top) < 1, `${where}: the page is where it was.`);
    assert.deepEqual(after.rows.map(row => row.pixels), before.rows.map(row => row.pixels), where);
    await close(page);
};

const checkScore = async (size, index) => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} score ${index}`;
    await openScore(page, index);
    // Or the press would scroll the page to the button.
    await button(page).scrollIntoViewIfNeeded();
    const before = await measure(page);
    checkPlace(before, where);
    await enter(page);
    const full = await measure(page);
    checkFullScreen(full, `${where}, full screen`);
    checkIsLarger(full, before, where);
    assert.equal(full.labels.length, full.rows.length);

    if (await page.getByRole("button", { name: "Next measure" }).isEnabled()) {
        await page.getByRole("button", { name: "Next measure" }).click();
        await page.waitForTimeout(300);
        const next = await measure(page);
        checkFullScreen(next, `${where}, next page`);
        if (size[1] < lowWindowHeight) {
            assert.notDeepEqual(next.labels, full.labels, `${where}: the second row takes the place of the first.`);
            assert.deepEqual(next.rows[0].room, full.rows[0].room, where);
        }
        await page.getByRole("button", { name: "Previous measure" }).click();
        await page.waitForTimeout(300);
    }

    // Options open over the page or beside the staff, and give the room back.
    for (const name of ["Staff view", "Color key"]) {
        await page.getByRole("button", { name, exact: true }).click();
    }
    await page.waitForTimeout(200);
    const options = await page.evaluate(() => ["#grand-staff-view-options", "#grand-staff-color-key"].map(selector => {
        const box = document.querySelector(selector).getBoundingClientRect();
        const middle = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
        return { height: box.height, bottom: box.bottom, isOnTop: Boolean(middle?.closest(selector)) };
    }));
    for (const box of options) {
        assert.ok(box.isOnTop && box.height > 40 && box.bottom < size[1], `${where}: options ${JSON.stringify(options)}`);
    }
    for (const name of ["Staff view", "Color key"]) {
        await page.getByRole("button", { name, exact: true }).click();
    }
    await page.waitForTimeout(200);
    checkFullScreen(await measure(page), `${where}, options closed`);

    await leave(page);
    const after = await measure(page);
    assert.ok(Math.abs(after.sheet.top - before.sheet.top) < 1, `${where}: the page is where it was.`);
    assert.deepEqual(after.rows.map(row => row.pixels), before.rows.map(row => row.pixels), where);
    await close(page);
};

const checkPlayback = async size => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} playback`;
    await openScore(page, 1);
    await page.getByRole("button", { name: "Play score" }).click();
    await page.waitForTimeout(1200);
    const before = await readCursor(page);
    await enter(page);
    const full = await readCursor(page);
    assert.ok(full.x > before.x, `${where}: the cursor goes on from ${before.x} to ${full.x}.`);
    assert.ok(Math.abs(full.middle - before.middle) < 0.03 && Math.abs(full.height - before.height) < 0.06,
        `${where}: the cursor spans the staves, ${JSON.stringify([before, full])}`);
    await page.waitForTimeout(500);
    assert.ok((await readCursor(page)).x > full.x, `${where}: the cursor moves in full screen.`);

    // The cursor goes on to the second row, which a low window then shows.
    await page.locator(".score-row .score-canvas-layer-played").waitFor({ state: "attached", timeout: 30000 });
    await page.waitForTimeout(300);
    assert.equal((await readCursor(page)).isShown, true, `${where}: the row with the cursor shows.`);
    checkFullScreen(await measure(page), `${where}, second row`);

    // Another tempo ends the playback, with a message. A phone has the tempo in Staff view, which a low window shows in place
    // of the staff, and the staff has the new state when it is back.
    const staffView = page.getByRole("button", { name: "Staff view", exact: true });
    const tempo = page.locator(".grand-staff-panel").getByRole("button", { name: "Increase tempo" });
    if (size[2]) {
        await staffView.click();
        await tempo.last().click();
        await staffView.click();
    } else {
        await tempo.first().click();
    }
    await page.waitForTimeout(300);
    assert.equal((await readCursor(page)), null, `${where}: the cursor is gone.`);
    const notice = page.locator(".status-chip");
    await notice.waitFor();
    assert.ok(await notice.evaluate(chip => {
        const box = chip.getBoundingClientRect();
        const middle = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
        return box.left >= 0 && box.top >= 0 && box.right <= innerWidth && box.bottom <= innerHeight && middle.closest(".status-chip") === chip;
    }), `${where}: a message shows.`);
    const [corner, message] = [await button(page).boundingBox(), await notice.boundingBox()];
    assert.ok(message.x + message.width <= corner.x || message.y + message.height <= corner.y, `${where}: the way out stays free.`);
    await notice.getByRole("button").click();
    await notice.waitFor({ state: "detached" });
    await leave(page);
    await close(page);
};

// A run ends when the focus leaves the play surface, as it would with a card that full screen hides.
const checkRunAndFocus = async size => {
    const page = await open(size);
    const where = `${size[0]}x${size[1]} run`;
    await openScore(page, 0);
    await page.waitForFunction(() => document.activeElement.matches(".play-surface"));
    await page.getByRole("button", { name: "Play along", exact: true }).first().click();
    await page.getByRole("button", { name: "End practice" }).first().waitFor();
    const isInCard = () => page.evaluate(() => document.activeElement.matches(".saved-score-row"));
    await page.locator(".saved-score-row").first().focus();
    assert.equal(await isInCard(), true, `${where}: a button in a card has the focus.`);
    await enter(page);
    assert.equal(await isInCard(), false, `${where}: the focus leaves the card before it is hidden.`);
    await page.waitForTimeout(4500);
    assert.ok(await page.getByRole("button", { name: "End practice" }).first().isVisible(), `${where}: practice goes on.`);
    const during = await measure(page);
    checkFullScreen(during, where);
    assert.ok(await page.evaluate(() => document.activeElement.closest(".play-surface") !== null));
    await page.getByRole("button", { name: "End practice" }).first().click();
    await page.getByRole("button", { name: "Play along", exact: true }).first().waitFor();
    const places = ({ controls }) => controls.map(({ left, top, width }) => [left, top, width].map(Math.round));
    assert.deepEqual(places(await measure(page)), places(during), `${where}: the buttons stand still when the run and its grades end.`);
    // A question before something is lost stands over the staff.
    assert.ok(await page.evaluate(() => {
        const dialog = document.querySelector(".play-surface > .confirm-dialog");
        dialog.showModal();
        const box = dialog.getBoundingClientRect();
        const isOnTop = document.elementFromPoint(box.left + box.width / 2, box.top + 5) === dialog;
        dialog.close();
        return isOnTop;
    }), `${where}: a dialog shows.`);
    await close(page);
};

const checkKeyboardWithoutFullScreen = async size => {
    const page = await open(size, false);
    const where = `${size[0]}x${size[1]} without the browser's full screen`;
    await button(page).focus();
    const top = await getStaffTop(page);
    await page.keyboard.press("Enter");
    await page.locator('.full-screen-button[title="Exit full screen"]').waitFor();
    await page.waitForTimeout(200);
    const full = await measure(page);
    assert.equal(full.fills, false);
    checkFullScreen(full, where);
    assert.ok(await button(page).evaluate(element => element === document.activeElement && element.matches(":focus-visible")));

    await page.keyboard.press("Escape");
    await page.locator('.full-screen-button[title="Full screen"]').waitFor();
    await page.waitForTimeout(200);
    assert.ok(Math.abs(await getStaffTop(page) - top) < 1, `${where}: the page is where it was.`);
    assert.ok(await button(page).evaluate(element => element === document.activeElement), `${where}: the button keeps the focus.`);
    await close(page);
};

for (const size of [[320, 640, touch], [360, 500, touch], windows[0], [412, 915, touch]]) {
    await checkButtonLines(size);
}
for (const size of [windows[0], windows[2], windows[3], windows[5], windows[8]]) {
    await checkExercise(size);
}
await checkPlaybackButton([640, 667, 740, 750, 764, 780, 800, 844, 915, 960]);
for (const size of [windows[0], windows[1], windows[3], [844, 390, touch]]) {
    await checkColorKey(size);
}
await checkTap(windows[0]);
await checkFocusRing(windows[0]);
await checkFocusRing(windows[5]);
console.log("buttons and focus done");
for (const size of windows) {
    await checkFreePlay(size);
    for (const index of [1, 4]) {
        await checkScore(size, index);
    }
    console.log(`${size[0]}x${size[1]} done`);
}
for (const size of [windows[0], windows[2], windows[5]]) {
    await checkPlayback(size);
    await checkRunAndFocus(size);
    await checkKeyboardWithoutFullScreen(size);
}
await browser.close();
console.log("The grand staff fills the screen and goes back.");
