import assert from "node:assert/strict";
import { createRequire } from "node:module";

// Stop above the staff in free play: there once something is played, it empties the staff, silences keys, pedals and the
// metronome on both sounds, and leaves the next key to start again. For a score it still only ends the playback.
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
const phone = { isMobile: true, hasTouch: true, deviceScaleFactor: 3 };
const sizes = [[1440, 900, {}], [360, 740, phone], [764, 360, phone]];
const [c4, e4, g4] = [60, 64, 67];

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});

const open = async ([width, height, options]) => {
    const context = await browser.newContext({ ...options, viewport: { width, height }, ignoreHTTPSErrors: true });
    await context.addInitScript(() => {
        localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ FreePlay: true }));
        // A Roland piano whose keys and pedal the script moves, and the notes it is sent.
        const createPort = (id, type) => ({
            id, type, name: "Roland Digital Piano", manufacturer: "Roland", state: "connected", open: async () => { }, close: async () => { },
        });
        const input = createPort("piano", "input");
        let sent = [];
        const output = { ...createPort("piano-output", "output"), send: data => sent.push([...data]) };
        navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map([[output.id, output]]) });
        const query = navigator.permissions.query.bind(navigator.permissions);
        navigator.permissions.query = permission =>
            permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
        const send = (...data) => input.onmidimessage({ data: new Uint8Array(data), timeStamp: performance.now() });
        window.moveKey = (isDown, note) => send(isDown ? 0x90 : 0x80, note, 80);
        window.movePedal = isDown => send(0xb0, 64, isDown ? 127 : 0);
        window.takeSentNotes = () => {
            const notes = sent.filter(([status]) => status === 0x93 || status === 0x83).map(([status, note]) => [status === 0x93, note]);
            sent = [];
            return notes;
        };

        // The samples this device plays and has not been told to stop.
        const sounding = new Set();
        const { start, stop } = AudioBufferSourceNode.prototype;
        AudioBufferSourceNode.prototype.start = function (...args) {
            sounding.add(this);
            return start.apply(this, args);
        };
        AudioBufferSourceNode.prototype.stop = function (...args) {
            sounding.delete(this);
            return stop.apply(this, args);
        };
        window.countSounding = () => sounding.size;

        window.pressedKeys = [];
        window.addEventListener("keydown", event => window.pressedKeys.push([event.key, event.defaultPrevented]));
    });
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", error => page.errors.push(error.message));
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    await page.locator(".sound-source-option:enabled").nth(1).waitFor({ state: "attached", timeout: 60000 });
    return page;
};

const chooseSound = async (page, name) => {
    const sound = page.getByRole("button", { name, exact: true, includeHidden: true });
    await sound.evaluate(button => button.click());
    await page.waitForFunction(button => button.getAttribute("aria-pressed") === "true", await sound.elementHandle());
};
const tapKey = async (page, name) => {
    const key = page.locator(`[data-pitch="${name}"]`);
    await key.scrollIntoViewIfNeeded();
    const { x, y, width, height } = await key.boundingBox();
    const place = [x + width / 2, y + height * 0.9];
    await (page.viewportSize().width < 1000 ? page.touchscreen.tap(...place) : page.mouse.click(...place, { delay: 60 }));
};
const waitForSounding = async (page, count, message) => {
    await page.waitForFunction(expected => window.countSounding() === expected, count, { timeout: 5000 }).catch(() => { });
    assert.equal(await page.evaluate(() => window.countSounding()), count, message);
};
// The pixels of both rows without the red line, which is not on their canvases, and where that line stands.
const readStaff = page => page.evaluate(() => ({
    rows: [...document.querySelectorAll(".score-canvas-layer canvas")].map(canvas => canvas.toDataURL()),
    line: new DOMMatrix(getComputedStyle(document.querySelector(".score-playback-cursor")).transform).e,
}));
const stopButton = page => page.locator(".staff-transport-stop");
const checkStop = async (page, name, isEnabled, message) => {
    await page.waitForFunction(([name, isEnabled]) => {
        const button = document.querySelector(".staff-transport-stop");
        return button.title === name && button.disabled === !isEnabled;
    }, [name, isEnabled], { timeout: 5000 }).catch(() => { });
    assert.deepEqual(await stopButton(page).evaluate(button => [button.title, button.ariaLabel, button.disabled]),
        [name, name, !isEnabled], message);
};
const checkEmpty = async (page, empty, message) => {
    await checkStop(page, "Stop score", false, `${message}: nothing to stop`);
    await page.waitForTimeout(400);
    assert.deepEqual(await readStaff(page), empty, `${message}: the staff is as it was before the first key`);
    assert.equal(await page.locator(".piano-key-active").count(), 0, `${message}: no key is lit`);
};

// No letter is a shortcut: the staff keeps its page, nothing starts or stops, and the browser gets the key.
const checkLetters = async (page, where) => {
    const letters = ["a", "z", "v", "c", "p", "t", "m", "[", "]"];
    const read = () => page.evaluate(() => ({
        sounding: window.countSounding(),
        labels: [...document.querySelectorAll(".run-bar-command, .staff-transport-play, .score-row-label")].map(label => label.textContent),
        enabled: [...document.querySelectorAll(".staff-transport-stop, .score-page-navigation button")].map(button => !button.disabled),
    }));
    assert.equal(await page.evaluate(() => document.activeElement.className), "play-surface", `the staff has the focus ${where}`);
    const before = await read();
    for (const letter of letters) {
        await page.keyboard.press(letter);
        await page.waitForTimeout(200);
        assert.deepEqual(await read(), before, `${letter} does nothing ${where}`);
    }
    assert.deepEqual(await page.evaluate(() => window.pressedKeys.splice(0)), letters.map(letter => [letter, false]), `no letter is swallowed ${where}`);
};

const checkSize = async size => {
    const at = `at ${size[0]} px`;
    const page = await open(size);
    const move = (...moves) => page.evaluate(moves => moves.forEach(([what, ...args]) => window[what](...args)), moves);
    await chooseSound(page, "This device");
    await page.waitForTimeout(500);
    const empty = await readStaff(page);
    assert.equal(empty.rows.length, 2);
    await checkEmpty(page, empty, `before the first key ${at}`);

    // A foot on the pedal, one key let go, one tapped on the page and one still down.
    await move(["movePedal", true], ["moveKey", true, c4]);
    await checkStop(page, "Stop free play", true, `the first key makes Stop available ${at}`);
    await move(["moveKey", false, c4], ["moveKey", true, e4]);
    await tapKey(page, "G4");
    await waitForSounding(page, 3, `the pedal and a key hold three notes ${at}`);
    const played = await readStaff(page);
    assert.ok(played.rows[0] !== empty.rows[0] && played.line > empty.line, `the notes stand on the staff and the line runs ${at}`);
    await stopButton(page).click();
    await waitForSounding(page, 0, `Stop silences the keys and the pedal ${at}`);
    await checkEmpty(page, empty, `after Stop ${at}`);

    // Hand and foot come up late: nothing comes back.
    await move(["moveKey", false, e4], ["movePedal", false]);
    await waitForSounding(page, 0, `a key that comes up after Stop stays silent ${at}`);
    await checkEmpty(page, empty, `after the late key-up ${at}`);

    // The next key starts free play again, from the start of the staff and without a pedal.
    await move(["moveKey", true, c4]);
    await checkStop(page, "Stop free play", true, `a key after Stop starts again ${at}`);
    await waitForSounding(page, 1, `and sounds ${at}`);
    const again = await readStaff(page);
    assert.ok(again.rows[0] !== empty.rows[0] && again.line > empty.line && again.line < played.line,
        `the line sets off from the start again ${at}: ${[empty.line, again.line, played.line]}`);
    await move(["moveKey", false, c4]);
    await waitForSounding(page, 0, `the pedal is up ${at}`);
    await stopButton(page).click();
    await checkEmpty(page, empty, `after the second Stop ${at}`);

    // The page's own pedal stays on, and what it holds is stopped, on both sounds.
    const options = page.locator(".piano-keyboard-card").getByRole("button", { name: "Options", exact: true });
    await options.click();
    await page.locator("#piano-sustain").check();
    await tapKey(page, "C4");
    await waitForSounding(page, 1, `the page's pedal holds a note ${at}`);
    await stopButton(page).click();
    await waitForSounding(page, 0, `Stop silences it ${at}`);
    await checkEmpty(page, empty, `after Stop under the page's pedal ${at}`);
    assert.equal(await page.locator("#piano-sustain").isChecked(), true, `Sustain stays as it was set ${at}`);
    await chooseSound(page, "MIDI piano");
    await tapKey(page, "G4");
    await page.waitForTimeout(400);
    assert.deepEqual(await page.evaluate(() => window.takeSentNotes()), [[true, g4]], `the piano holds the note ${at}`);
    await stopButton(page).click();
    await page.waitForTimeout(400);
    assert.deepEqual(await page.evaluate(() => window.takeSentNotes()), [[false, g4]], `Stop ends it on the piano ${at}`);
    await checkEmpty(page, empty, `after Stop with the piano's sound ${at}`);
    await chooseSound(page, "This device");
    await page.locator("#piano-sustain").uncheck();
    await options.click();

    // A random measure and the test note need no key, and a random measure ends by itself.
    const tools = page.locator(".play-tools-card");
    if (!await tools.evaluate(card => card.open)) {
        await tools.locator(":scope > summary").click();
    }
    await tools.getByRole("button", { name: /Random measure/ }).click();
    await checkStop(page, "Stop free play", true, `a random measure can be stopped ${at}`);
    await stopButton(page).click();
    await waitForSounding(page, 0, `and is silent then ${at}`);
    await tools.getByRole("button", { name: /Random measure/ }).click();
    await checkStop(page, "Stop free play", true, `another random measure ${at}`);
    await page.waitForFunction(() => document.querySelector(".staff-transport-stop").disabled, null, { timeout: 15000 });
    await tools.getByRole("button", { name: "Play test note" }).click();
    await checkStop(page, "Stop free play", true, `the test note can be stopped ${at}`);
    await stopButton(page).click();
    await waitForSounding(page, 0, `and is silent then ${at}`);
    assert.equal(await tools.getByRole("button", { name: "Play test note" }).isEnabled(), true);

    // The click stops too. It has its own button, so alone it does not make Stop available.
    const metronome = page.locator(".staff-metronome");
    await metronome.click();
    await page.locator(".staff-metronome[data-beat]").waitFor();
    await checkStop(page, "Stop score", false, `the metronome alone has its own button ${at}`);
    await move(["moveKey", true, c4], ["moveKey", false, c4]);
    await checkStop(page, "Stop free play", true, `a key over the click ${at}`);
    await stopButton(page).click();
    await page.getByRole("button", { name: "Start metronome" }).first().waitFor({ timeout: 5000 });
    await checkEmpty(page, empty, `after Stop with the metronome on ${at}`);

    // Stop is disabled under the focus, which goes to the staff. Letters do nothing there, and Clear notes empties it too.
    await move(["moveKey", true, c4], ["moveKey", false, c4]);
    await checkStop(page, "Stop free play", true, `a key after the click ${at}`);
    await checkLetters(page, `on a free play staff with notes ${at}`);
    await tools.getByRole("button", { name: "Clear notes" }).click();
    await checkEmpty(page, empty, `after Clear notes ${at}`);

    // With a score on the staff Stop is about its playback only, and the score stays.
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    const context = page.locator(".grand-staff-header .panel-context", { hasText: "Loaded score" });
    await context.waitFor();
    await page.locator(".play-surface").evaluate(surface => surface.focus({ preventScroll: true }));
    assert.equal(await page.locator(".score-page-navigation button").last().isEnabled(), true, "the score has a next page");
    await checkLetters(page, `on a score's first page ${at}`);
    await move(["moveKey", true, c4], ["moveKey", false, c4]);
    await page.waitForTimeout(300);
    await checkStop(page, "Stop score", false, `keys over a score leave Stop alone ${at}`);
    await page.getByRole("button", { name: "Play score" }).click();
    await checkStop(page, "Stop score", true, `a playing score can be stopped ${at}`);
    await stopButton(page).click();
    await checkStop(page, "Stop score", false, `the score is stopped ${at}`);
    await waitForSounding(page, 0, `and silent ${at}`);
    assert.equal(await context.count(), 1, `the score stays loaded ${at}`);
    assert.deepEqual(page.errors, []);
    await page.context().close();
};

try {
    for (const size of sizes) {
        await checkSize(size);
    }
    console.log("Free play stop: it empties the staff, silences keys and pedals on both sounds, and the next key starts again.");
} finally {
    await browser.close();
}
