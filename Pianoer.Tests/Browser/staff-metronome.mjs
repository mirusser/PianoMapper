import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer.");

const desktop = { viewport: { width: 1280, height: 800 } };
const phone = { hasTouch: true, isMobile: true, deviceScaleFactor: 3 };
const upright = { ...phone, viewport: { width: 360, height: 780 } };
const onItsSide = { ...phone, viewport: { width: 764, height: 360 } };

// Keeps the time of every click and note the page schedules, when each click ends, and what the metronome looks like in every
// frame. The keys of its MIDI piano are pressed with sendKey.
const record = () => {
    const input = { id: "piano", name: "Test piano", manufacturer: "Test", state: "connected", type: "input" };
    navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map() });
    const query = navigator.permissions.query.bind(navigator.permissions);
    navigator.permissions.query = permission =>
        permission.name === "midi" ? Promise.resolve({ state: "granted" }) : query(permission);
    window.sendKey = (isDown, note) =>
        input.onmidimessage({ data: new Uint8Array([isDown ? 0x90 : 0x80, note, 80]), timeStamp: performance.now() });
    const kinds = { 1760: "downbeat", 1540: "group", 1320: "beat" };
    const { setValueAtTime } = AudioParam.prototype;
    AudioParam.prototype.setValueAtTime = function (value, time) {
        this.lastValue = value;
        return setValueAtTime.call(this, value, time);
    };
    const { start, stop } = OscillatorNode.prototype;
    window.clicks = [];
    window.notes = [];
    OscillatorNode.prototype.stop = function (time) {
        if (this.click) {
            this.click.end = time;
        }
        return stop.call(this, time);
    };
    OscillatorNode.prototype.start = function (time) {
        if (kinds[this.frequency.lastValue]) {
            window.audio = this.context;
            this.click = { time, kind: kinds[this.frequency.lastValue] };
            window.clicks.push(this.click);
        } else {
            window.notes.push(time);
        }
        return start.call(this, time);
    };
    const { start: startSample } = AudioBufferSourceNode.prototype;
    AudioBufferSourceNode.prototype.start = function (time, ...rest) {
        window.notes.push(time);
        return startSample.call(this, time, ...rest);
    };
    window.frames = [];
    // This callback comes before the page's own in a frame, so it finds what the frame before has drawn.
    let drawnAt;
    const keepFrame = timestamp => {
        const metronome = document.getElementById("staff-metronome");
        if (metronome && drawnAt) {
            const arm = new DOMMatrix(getComputedStyle(metronome.querySelector(".staff-metronome-arm")).transform);
            window.frames.push({
                timestamp: drawnAt,
                angle: Math.atan2(arm.b, arm.a) * 180 / Math.PI,
                beat: metronome.dataset.beat,
                flash: Number(metronome.style.getPropertyValue("--metronome-flash")),
                fill: getComputedStyle(metronome.querySelector(".staff-metronome-weight")).fill,
                gap: window.audio ? performance.now() - (window.audio.currentTime * 1000) : undefined,
            });
        }
        drawnAt = timestamp;
        requestAnimationFrame(keepFrame);
    };
    requestAnimationFrame(keepFrame);
};

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
const errors = [];
const open = async options => {
    const context = await browser.newContext({ ...options, ignoreHTTPSErrors: true });
    await context.addInitScript(record);
    const page = await context.newPage();
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(url);
    await page.locator("#staff-metronome:enabled").waitFor({ timeout: 60000 });
    return page;
};
const press = page => page.locator("#staff-metronome").evaluate(() => navigator.maxTouchPoints > 0).then(isTouch =>
    isTouch ? page.locator("#staff-metronome").tap() : page.locator("#staff-metronome").click());
const card = (page, name) => page.locator(`.${name}`);
const openCard = async (page, name) => {
    if (!await card(page, name).evaluate(details => details.open)) {
        await card(page, name).locator(":scope > summary").click();
    }
};
const setTiming = async (page, beats, beatNote, tempo) => {
    const timing = card(page, "timing-metronome-card");
    await openCard(page, "timing-metronome-card");
    await timing.getByRole("combobox", { name: "One beat is a" }).click();
    await timing.getByRole("option", { name: beatNote }).click();
    for (const [label, value] of [["Beats per measure", beats], ["Tempo (BPM)", tempo]]) {
        await timing.getByRole("spinbutton", { name: label }).fill(String(value));
        await timing.getByRole("spinbutton", { name: label }).press("Tab");
    }
    await timing.getByText(new RegExp(`^${beats}/\\d · ${tempo} `)).waitFor();
};

// When the click of Play along sounds.
const chooseRunClick = (page, name) => card(page, "loaded-score-card").getByRole("radiogroup", { name: "Metronome" })
    .getByText(name, { exact: true }).click();

// Compares what the frames showed with the clicks that sounded meanwhile. The arm passes the middle halfway between two
// beats, and a click lights the weight up in the colour of its beat. In 6/8 a swing takes three clicks.
const checkSwing = async (page, name, clicksPerSwing = 1) => {
    const { clicks, frames } = await page.evaluate(() => ({ clicks: window.clicks, frames: window.frames }));
    // The smallest gap between the page's clock and the audio's is from the reading that saw the audio's fresh.
    const gap = Math.min(...frames.slice(-120).map(frame => frame.gap));
    const shown = frames.filter(frame => frame.beat !== undefined);
    const heard = clicks.map(click => ({ ...click, time: (click.time * 1000) + gap }))
        .filter(click => click.time > shown[0].timestamp - 20 && click.time < shown.at(-1).timestamp - 50);
    const swings = heard.filter((click, index) => clicksPerSwing === 1 || click.kind !== "beat");
    assert.ok(swings.length >= 3, `${name}: ${swings.length} swings are enough to measure.`);
    const errorsOfMiddle = swings.slice(1).map((click, index) => {
        const middle = (swings[index].time + click.time) / 2;
        const after = shown.findIndex(frame => frame.timestamp > swings[index].time + 20 &&
            Math.sign(frame.angle) !== Math.sign(shown.findLast(other => other.timestamp <= swings[index].time + 20)?.angle ?? 1));
        const [before, next] = [shown[after - 1], shown[after]];
        const crossing = before.timestamp + ((next.timestamp - before.timestamp) * before.angle / (before.angle - next.angle));
        return crossing - middle;
    });
    const delays = heard.map(click => {
        const frame = shown.find((frame, index) => frame.timestamp >= click.time - 10 && frame.flash > (shown[index - 1]?.flash ?? 0));
        const expected = clicksPerSwing > 1 && click.kind === "beat" ? "subdivision" : click.kind;
        assert.equal(frame.beat, expected, `${name}: a click shows its beat.`);
        return frame.timestamp - click.time;
    });
    const worst = values => Math.max(...values.map(Math.abs)).toFixed(1);
    console.log(`${name}: ${heard.length} clicks; the arm is at most ${worst(errorsOfMiddle)} ms off its beats, ` +
        `and a click lights up within ${worst(delays)} ms.`);
    assert.ok(Number(worst(errorsOfMiddle)) < 15, `${name}: the arm swings with the clicks: ${errorsOfMiddle.map(Math.round)}`);
    // Headless Chromium can take a while over a frame.
    assert.ok(Number(worst(delays)) < 60, `${name}: the light comes with the click: ${delays.map(Math.round)}`);
    const farthest = Math.max(...shown.map(frame => Math.abs(frame.angle)));
    assert.ok(farthest > 15 && farthest < 26.1, `${name}: the arm swings to both sides, up to ${farthest} degrees.`);
};
const forget = page => page.evaluate(() => {
    window.clicks.length = 0;
    window.notes.length = 0;
    window.frames.length = 0;
});
const staffMetronomeOption = page =>
    page.locator("#grand-staff-view-options").getByRole("checkbox", { name: "Metronome", exact: true });
// Whatever clicked before, nothing sounds from now on: a click already on its way has been cut off.
const checkSilence = async (page, name, milliseconds = 1200) => {
    const from = await page.evaluate(() => window.audio?.currentTime ?? 0);
    await page.waitForTimeout(milliseconds);
    const heard = await page.evaluate(from => window.clicks.filter(({ time, end }) => end > time && end > from), from);
    assert.deepEqual(heard, [], `${name}: nothing clicks.`);
};
const waitForClicks = (page, count) => page.waitForFunction(count => window.clicks
    .filter(click => click.time < window.audio.currentTime - 0.1).length >= count, count, { timeout: 60000 });

const checkManualClick = async () => {
    const page = await open(desktop);
    const metronome = page.locator("#staff-metronome");
    const timing = card(page, "timing-metronome-card");
    for (const [beats, beatNote, tempo, count, clicksPerSwing] of [
        [4, /^Quarter/, 60, 6, 1], [3, /^Quarter/, 132, 9, 1], [6, /^Eighth/, 120, 14, 3],
    ]) {
        await setTiming(page, beats, beatNote, tempo);
        await forget(page);
        await press(page);
        await timing.getByRole("button", { name: "Stop metronome" }).waitFor();
        assert.equal(await metronome.getAttribute("aria-label"), "Stop metronome", "The metronome names what a press does.");
        await waitForClicks(page, count);
        await checkSwing(page, `${beats}/${clicksPerSwing === 1 ? 4 : 8} at ${tempo}`, clicksPerSwing);
        assert.equal(await timing.getByText(/Beat \d/).count(), 0, "The panel shows no beat.");
        await press(page);
        await timing.getByRole("button", { name: "Start metronome" }).waitFor();
        await page.waitForFunction(() => window.frames.at(-1).beat === undefined && Math.round(window.frames.at(-1).angle) === 26);
    }

    // The panel's button moves the same metronome, which keeps going while its tempo changes.
    await setTiming(page, 4, /^Quarter/, 100);
    await timing.getByRole("button", { name: "Start metronome" }).click();
    await waitForClicks(page, 2);
    await page.locator(".grand-staff-header").getByRole("button", { name: "Increase tempo" }).click();
    await timing.getByText("4/4 · 101 BPM").waitFor();
    await forget(page);
    await waitForClicks(page, 5);
    await checkSwing(page, "After a tempo change");

    // Turned off in Staff view it stops, and it cannot be started below. Turned on again it waits for a press.
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    const option = staffMetronomeOption(page);
    await option.uncheck();
    await metronome.waitFor({ state: "detached" });
    await checkSilence(page, "Turned off");
    assert.equal(await timing.getByRole("button", { name: "Start metronome" }).isDisabled(), true);
    await timing.getByText("Metronome is off in Staff view.").waitFor();
    await option.check();
    await checkSilence(page, "Turned on again");
    await forget(page);
    await timing.getByRole("button", { name: "Start metronome" }).click();
    await waitForClicks(page, 5);
    await checkSwing(page, "Started after that");
    await page.locator("#staff-metronome[data-beat]").waitFor();
    await timing.getByRole("button", { name: "Stop metronome" }).click();
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    await page.context().close();
};

const checkOtherClicks = async () => {
    const page = await open(desktop);
    const metronome = page.locator("#staff-metronome");
    const practice = card(page, "practice-card");
    const choose = async (list, option) => {
        await practice.getByRole("combobox", { name: list, exact: true }).click();
        await page.getByRole("option", { name: option }).first().click();
    };
    // An exercise shortens the button before the tempo, so the metronome's place is measured from the tempo.
    const box = () => metronome.evaluate(button => {
        const { left, top, width, height } = button.getBoundingClientRect();
        const header = button.closest(".grand-staff-header");
        const tempo = header.querySelector(".staff-transport-stepper").getBoundingClientRect();
        const { top: headerTop, height: headerHeight } = header.getBoundingClientRect();
        return [left - tempo.right, top - headerTop, width, height, headerHeight].map(Math.round);
    });
    const still = await box();

    // An exercise without timing leaves the metronome to the learner, and a press does not end the run.
    await openCard(page, "practice-card");
    const start = practice.locator(".practice-setup .button-primary");
    await start.click();
    await page.locator(".exercise-progress-summary").waitFor();
    const focus = await page.evaluateHandle(() => document.activeElement);
    assert.equal(await focus.evaluate(element => element.closest(".play-surface") !== null), true, "A run takes the focus.");
    await press(page);
    await page.locator("#staff-metronome[data-beat]").waitFor();
    assert.equal(await focus.evaluate(element => document.activeElement === element), true, "A press leaves the focus where it is.");
    assert.equal(await page.locator(".exercise-progress-summary").count(), 1, "A press does not end a run.");
    await press(page);
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    await practice.getByRole("button", { name: "End exercise" }).click();

    // One with timing has its own click, which the metronome follows through its count-in and its run.
    await choose("Mode", /^Pitch \+ rhythm/);
    await practice.locator("label", { hasText: "Play along" }).click();
    await forget(page);
    await metronome.focus();
    await start.evaluate(button => button.click());
    await page.locator("#staff-metronome[data-beat]").waitFor();
    assert.deepEqual(await box(), still, "A timed run moves nothing.");
    assert.equal(await page.locator(".timing-gauge").getByText(/Beat/).count(), 0, "The sheet shows no beat.");
    await waitForClicks(page, 7);
    assert.equal(await metronome.evaluate(button => getComputedStyle(button).opacity), "1", "Its beats can be read in a run.");
    await checkSwing(page, "A timed run with its count-in");
    await practice.getByRole("button", { name: "End exercise" }).click();
    await page.locator("#staff-metronome:enabled:not([data-beat])").waitFor();

    // So does Play with click.
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await page.getByRole("checkbox", { name: "Play with click" }).check();
    const withScore = await box();
    await forget(page);
    await page.locator(".staff-transport-play").click();
    await page.locator("#staff-metronome[data-beat]:disabled").waitFor();
    await waitForClicks(page, 7);
    await checkSwing(page, "Play with click");
    assert.deepEqual(await box(), withScore, "Playing moves nothing.");
    await page.getByRole("button", { name: "Stop score" }).click();
    await page.locator("#staff-metronome:enabled:not([data-beat])").waitFor();

    // Play along with a count-in only clicks one measure before the run.
    await chooseRunClick(page, "Count-in only");
    await forget(page);
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await waitForClicks(page, 4);
    await checkSwing(page, "The count-in of Play along");
    assert.deepEqual(await box(), withScore, "A count-in moves nothing.");
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    await checkSilence(page, "The run after its count-in", 2500);
    await page.context().close();
};

const scale = [60, 62, 64, 65, 67, 69, 71, 72, 71, 69, 67, 65, 64, 62, 60];
// Presses the scale's keys, the first of them at a time of the page's audio, and gives what the gauge says after each.
const playScale = (page, notes, start, beat) => page.evaluate(async ([notes, start, beat]) => {
    // Enough frames for a reading that saw the audio's fresh.
    while (window.frames.length < 30) {
        await new Promise(requestAnimationFrame);
    }
    const gap = Math.min(...window.frames.slice(-60).map(frame => frame.gap));
    const wait = until => new Promise(resolve => setTimeout(resolve, until - performance.now()));
    const said = [];
    for (const [index, note] of notes.entries()) {
        await wait(((start + (index * beat)) * 1000) + gap);
        window.sendKey(true, note);
        await wait(((start + ((index + 0.5) * beat)) * 1000) + gap);
        window.sendKey(false, note);
        said.push(document.querySelector(".timing-gauge-readout")?.textContent.trim());
    }
    return said;
}, [notes, start, beat]);
const getHeardClicks = page => page.evaluate(() => window.clicks.filter(({ time, end }) => end > time));
const getNow = page => page.evaluate(() => window.audio.currentTime);
const checkSteady = (clicks, beat, name) => {
    const errors = clicks.slice(1).map((click, index) => (click.time - clicks[index].time - beat) * 1000);
    assert.ok(errors.length >= 3 && errors.every(error => Math.abs(error) < 1),
        `${name}: it clicks every ${beat} s, ${errors.map(Math.round)} ms off.`);
};

// The tempo and the metronome above the staff in an exercise.
const checkExercise = async () => {
    const page = await open(desktop);
    const practice = card(page, "practice-card");
    const header = page.locator(".grand-staff-header");
    const tempo = header.getByRole("spinbutton", { name: "Tempo (BPM)" });
    const practiceTempo = practice.getByRole("spinbutton", { name: /^Tempo/ });
    const increase = header.getByRole("button", { name: "Increase tempo" });
    const progress = page.locator(".exercise-progress-summary");
    const start = practice.locator(".practice-setup .button-primary");
    const metronomeChoice = practice.getByRole("radiogroup", { name: "Metronome" });
    const chooseMode = async option => {
        await practice.getByRole("combobox", { name: "Mode", exact: true }).click();
        await page.getByRole("option", { name: option }).first().click();
    };
    const setTempo = async value => {
        await tempo.fill(String(value));
        await tempo.press("Enter");
    };
    const increaseThreeTimes = async () => {
        for (let count = 0; count < 3; count++) {
            await increase.click();
            await page.waitForTimeout(150);
        }
    };
    const checkTempo = async (expected, name) =>
        assert.deepEqual([await tempo.inputValue(), await practiceTempo.inputValue()], [expected, expected], `${name}: one tempo.`);
    await openCard(page, "practice-card");
    await practice.locator("label", { hasText: "Scales" }).first().click();
    await page.locator("details", { hasText: "Start the next exercise" }).last().evaluate(details => { details.open = true; });
    await practice.getByRole("checkbox", { name: "Start the next exercise" }).uncheck();

    // Without timing both of them only move the metronome.
    await start.click();
    await progress.waitFor();
    await press(page);
    await waitForClicks(page, 2);
    await playScale(page, scale.slice(0, 2), await getNow(page) + 0.2, 0.3);
    await progress.filter({ hasText: "Progress: 2" }).waitFor();
    await setTempo(120);
    await forget(page);
    await waitForClicks(page, 6);
    checkSteady((await getHeardClicks(page)).slice(-5), 0.5, "Pitch only at another tempo");
    assert.match(await progress.innerText(), /Progress: 2/, "The run goes on at another tempo.");
    await practice.getByRole("button", { name: "End exercise" }).click();

    // Pitch + hold clicks from the first right key on, and only times how long the keys are held.
    let holdBeat = 0.5;
    const checkOnRun = (clicks, first, name) => {
        const missed = clicks.map(click => (click.time - first) / holdBeat)
            .map(beats => Math.abs(beats - Math.round(beats)) * holdBeat);
        assert.ok(missed.every(seconds => seconds < 0.06), `${name}: it clicks the beats of the first key, ${missed} s off.`);
    };
    await chooseMode(/^Pitch \+ hold/);
    await practiceTempo.fill("120");
    await practiceTempo.press("Enter");
    await forget(page);
    await start.click();
    await progress.waitFor();
    await checkSilence(page, "Pitch + hold before the first key", 2000);
    await playScale(page, [61], await getNow(page) + 0.2, 0.3);
    await progress.filter({ hasText: /\b1 mistake/ }).waitFor();
    await checkSilence(page, "A wrong first key");
    await forget(page);
    let firstKey = await getNow(page) + 1;
    const gauges = await playScale(page, scale.slice(0, 3), firstKey, holdBeat * 1.4);
    await waitForClicks(page, 5);
    const holdClicks = await getHeardClicks(page);
    assert.ok(holdClicks[0].kind === "downbeat" && holdClicks[0].time > firstKey - 0.06, "The first right key is beat 1.");
    checkOnRun(holdClicks, firstKey, "Pitch + hold");
    checkSteady(holdClicks.slice(1), holdBeat, "Pitch + hold");
    assert.ok(gauges.every(gauge => !gauge), "Pitch + hold has no timing gauge.");
    assert.match(await progress.innerText(), /Progress: 3[^]*\b1 mistake/, "Keys off the beat are no mistakes.");

    // Another tempo starts it again, in silence. A metronome started before the first key goes on through it.
    await setTempo(80);
    holdBeat = 0.75;
    await progress.filter({ hasText: "Progress: 0" }).waitFor();
    await checkSilence(page, "Pitch + hold that starts again");
    await forget(page);
    await press(page);
    await waitForClicks(page, 3);
    const joined = (await getHeardClicks(page))[0].time + (6 * holdBeat);
    await playScale(page, scale.slice(0, 2), joined + 0.25, holdBeat * 1.4);
    await waitForClicks(page, 11);
    const joinedClicks = await getHeardClicks(page);
    checkSteady(joinedClicks, holdBeat, "Pitch + hold with the metronome on");
    assert.deepEqual(joinedClicks.slice(8, 11).map(click => click.kind), ["beat", "beat", "downbeat"], "Its measures start with that key.");
    await practice.getByRole("button", { name: "End exercise" }).click();

    // Off in Practice stays silent, and turned on in the run it clicks the run's beats.
    await metronomeChoice.getByText("Off", { exact: true }).click();
    await start.click();
    await progress.waitFor();
    await forget(page);
    firstKey = await getNow(page) + 0.5;
    await playScale(page, scale.slice(0, 2), firstKey, holdBeat * 1.4);
    await checkSilence(page, "Pitch + hold without its metronome");
    await press(page);
    await waitForClicks(page, 4);
    checkOnRun(await getHeardClicks(page), firstKey, "Turned on in the run");
    await practice.getByRole("button", { name: "End exercise" }).click();

    // Waiting for the first key: the tempo is the run's, and a press lets the learner hear it.
    await chooseMode(/^Pitch \+ rhythm/);
    await practiceTempo.fill("60");
    await practiceTempo.press("Enter");
    await forget(page);
    await start.click();
    await progress.waitFor();
    await checkTempo("60", "At the start");
    await increaseThreeTimes();
    await checkTempo("63", "Pressed");
    await setTempo(80);
    await checkTempo("80", "Typed");
    await checkSilence(page, "Before the first key");
    await press(page);
    await waitForClicks(page, 3);

    // The first key comes a quarter of a second after a click. That click is beat 1, and it goes on as it was.
    const beat = 0.75;
    const beforeRun = await getHeardClicks(page);
    const first = beforeRun[0].time + (6 * beat);
    const said = playScale(page, scale.slice(0, 5), first + 0.25, beat);
    await waitForClicks(page, 11);
    const [late] = await said;
    assert.ok(Number(late.match(/\+(\d+) ms late/)?.[1]) > 200, `The first key is late for the click it follows: ${late}`);
    const clicks = await getHeardClicks(page);
    checkSteady(clicks, beat, "The first key");
    assert.deepEqual(clicks.slice(8, 11).map(click => click.kind), ["beat", "beat", "downbeat"], "The run's measures start with that key.");

    // In the run a press only silences it.
    await press(page);
    await metronomeChoice.getByRole("radio", { name: "Off" }).and(page.locator(":checked")).waitFor();
    await checkSilence(page, "Silenced in a run", 1600);
    await forget(page);
    await press(page);
    await waitForClicks(page, 4);
    const back = await getHeardClicks(page);
    const offBeat = ((back[0].time - first) / beat) % 1;
    assert.ok(Math.min(offBeat, 1 - offBeat) * beat < 0.002, `Its clicks come back on the run's beats: ${offBeat}`);
    assert.match(await progress.innerText(), /Progress: 5/, "The run goes on.");
    await checkSwing(page, "A run that gets its click back");

    // Another tempo in the run starts it again, once.
    await increaseThreeTimes();
    await progress.filter({ hasText: "Progress: 0" }).waitFor();
    await checkTempo("83", "Changed in a run");
    await checkSilence(page, "A run that starts again waits for its first key");
    await forget(page);
    const again = await getNow(page) + 1;
    assert.equal((await playScale(page, scale.slice(0, 3), again, 60 / 83)).at(-1), "On time", "It is graded at the new tempo.");
    await waitForClicks(page, 5);
    // The first click answers the key, a few milliseconds after its beat.
    checkSteady((await getHeardClicks(page)).slice(1), 60 / 83, "A run at another tempo");
    await practice.getByRole("button", { name: "End exercise" }).click();

    // Play along counts in once at the new tempo, after the last press.
    await practice.locator("label", { hasText: "Play along" }).click();
    await forget(page);
    await start.click();
    await waitForClicks(page, 2);
    await increaseThreeTimes();
    const lastPress = await getNow(page);
    await checkTempo("86", "Changed in a count-in");
    await waitForClicks(page, 10);
    const countIn = (await getHeardClicks(page)).filter(click => click.time > lastPress);
    assert.ok(countIn[0].time - lastPress > 0.4, "Nothing clicks until the learner is done.");
    assert.deepEqual(countIn.slice(0, 6).map(click => click.kind), ["downbeat", "beat", "beat", "beat", "downbeat", "beat"]);
    checkSteady(countIn, 60 / 86, "Counted in again");
    await press(page);
    await checkSilence(page, "Silenced in Play along", 1600);
    await forget(page);
    await press(page);
    await waitForClicks(page, 4);
    const missed = (((await getHeardClicks(page))[0].time - countIn[0].time) * 86 / 60) % 1;
    assert.ok(Math.min(missed, 1 - missed) < 0.003, `Its clicks come back on the beats of Play along: ${missed}`);

    // Another one in review is for the next run.
    await progress.filter({ hasText: "Complete" }).waitFor({ timeout: 30000 });
    await setTempo(120);
    await checkTempo("120", "Changed in review");
    await checkSilence(page, "In review");
    await forget(page);
    await practice.getByRole("button", { name: "Retry same notes" }).click();
    await waitForClicks(page, 5);
    checkSteady(await getHeardClicks(page), 0.5, "The run after a review");

    // The last step disables the button that has the focus, which must not end the run.
    await setTempo(199);
    await increase.click();
    await forget(page);
    await waitForClicks(page, 6);
    checkSteady(await getHeardClicks(page), 0.3, "The run at the highest tempo");
    assert.equal(await page.evaluate(() => document.activeElement.className), "play-surface", "The staff takes the focus over.");
    await page.context().close();
};

// A score in quarter notes: a pickup of a beat, so that it is counted in for a measure and the three beats before the pickup, two measures of 4/4, two of 3/4 and eight of 6/8, at 120 quarter notes a minute.
const beatSeconds = 0.5;
const measures = [[1, 4, 4], ...Array(2).fill([4, 4, 4]), ...Array(2).fill([3, 3, 4]), ...Array(8).fill([3, 6, 8])];
const loadScoreInMeters = async page => {
    const score = `<?xml version="1.0" encoding="UTF-8"?><score-partwise version="4.0"><part-list><score-part id="P1">` +
        `<part-name>Piano</part-name></score-part></part-list><part id="P1">${measures.map(([quarters, beats, type], index) =>
            `<measure number="${index}"${index === 0 ? ' implicit="yes"' : ""}><attributes><divisions>1</divisions>` +
            `<time><beats>${beats}</beats><beat-type>${type}</beat-type></time></attributes>` +
            (index === 0 ? '<direction><sound tempo="120"/></direction>' : "") +
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>".repeat(quarters) +
            "</measure>").join("")}</part></score-partwise>`;
    await page.locator("input[type=file]").first()
        .setInputFiles({ name: "run.musicxml", mimeType: "application/xml", buffer: Buffer.from(score) });
    await page.locator(".loaded-score-card").waitFor();
};
// The beats of that score as it is written, from the time its pickup starts.
const getWrittenBeats = start => {
    const beats = [];
    for (const [quarters, count, type] of measures) {
        const clicks = quarters * type / 4;
        for (let click = 0; click < clicks; click++) {
            const beat = count - clicks + click;
            beats.push({
                time: start + (click * quarters * beatSeconds / clicks),
                kind: beat === 0 ? "downbeat" : type === 8 && beat === 3 ? "group" : "beat",
            });
        }
        start += quarters * beatSeconds;
    }
    return beats;
};
const countInKinds = ["downbeat", "beat", "beat", "beat", "downbeat", "beat", "beat"];
const getRunBeats = async page =>
    getWrittenBeats(await page.evaluate(() => window.clicks[0].time) + (countInKinds.length * beatSeconds));
// Every click belongs to a beat, and none is left out.
const checkOnBeats = (clicks, beats, name) => {
    const first = beats.findIndex(beat => Math.abs(beat.time - clicks[0].time) < 0.1);
    const offsets = clicks.map((click, index) => (click.time - beats[first + index].time) * 1000);
    assert.ok(offsets.every(offset => Math.abs(offset) < 1), `${name}: it clicks the beats, ${offsets.map(Math.round)} ms off`);
    assert.deepEqual(clicks.map(click => click.kind), beats.slice(first, first + clicks.length).map(beat => beat.kind),
        `${name}: it accents the measures as they are written.`);
};

// The metronome pressed during Play along, in the count-in or in the run, clicks the run's beats.
const checkRunClick = async () => {
    const page = await open(desktop);
    const timing = card(page, "timing-metronome-card");
    await openCard(page, "timing-metronome-card");
    await loadScoreInMeters(page);
    await forget(page);
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await page.waitForFunction(() => window.clicks.length === 4);

    // The count-in tells where the run's beats are.
    const beats = await getRunBeats(page);

    // It stops the count-in and goes on with the run, is stopped and started again in the middle of a beat of 6/8, and once
    // more by the panel's button.
    const button = name => timing.getByRole("button", { name });
    const compound = beats.find(beat => beat.kind === "group").time;
    await press(page);
    await button("Start metronome").waitFor();
    for (const [name, startsAt, start, count, clicksPerSwing] of [
        ["count-in", 0, press, 14, 1],
        ["run", compound + 0.1, press, 11, 3],
        ["panel", 0, () => button("Start metronome").click(), 11, 3],
    ]) {
        await page.waitForFunction(time => window.audio.currentTime > time, startsAt);
        await forget(page);
        await start(page);
        await waitForClicks(page, count);
        const clicks = await page.evaluate(() => window.clicks);
        checkOnBeats(clicks.filter(click => click.time > beats[0].time - 0.1), beats, `Started in the ${name}`);
        await checkSwing(page, `Started in the ${name}`, clicksPerSwing);
        await press(page);
        await button("Start metronome").waitFor();
    }
    await page.context().close();
};

// Left alone, the click goes on from the count-in to the end of the run, and stops there. A passage that repeats stays on
// the beat from one pass to the next.
const checkWholeRunClick = async () => {
    const page = await open(desktop);
    await loadScoreInMeters(page);
    await forget(page);
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await waitForClicks(page, 18);
    await checkSwing(page, "A run with its click");
    await waitForClicks(page, 28);
    const clicks = await page.evaluate(() => window.clicks);
    assert.deepEqual(clicks.slice(0, countInKinds.length).map(click => click.kind), countInKinds, "The count-in leads to the pickup.");
    checkOnBeats(clicks.slice(countInKinds.length), await getRunBeats(page), "A run with its click");
    await page.getByRole("button", { name: "Practice again" }).waitFor({ timeout: 30000 });
    await checkSilence(page, "After the run");

    const score = card(page, "loaded-score-card");
    for (const list of ["To measure", "From measure"]) {
        await score.getByRole("combobox", { name: list }).click();
        await page.getByRole("option", { name: "2", exact: true }).click();
    }
    await score.getByRole("checkbox", { name: "Repeat passage", exact: true }).check();
    await forget(page);
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await waitForClicks(page, 22);
    const passes = await page.evaluate(() => window.clicks);
    const gaps = passes.slice(1).map((click, index) => ((click.time - passes[index].time) - beatSeconds) * 1000);
    assert.ok(gaps.every(gap => Math.abs(gap) < 1), `Every pass starts on the beat, ${gaps.map(Math.round)} ms off.`);
    await page.locator(".score-sheet-pill").waitFor({ state: "detached" });
    await page.getByRole("button", { name: "End practice" }).click();
    await checkSilence(page, "After a passage that repeats");
    await page.context().close();
};

// So does Play with click, from the start and when it goes on after a pause in the middle of a beat of 6/8.
const checkPlayClick = async () => {
    const page = await open(desktop);
    await loadScoreInMeters(page);
    await page.getByRole("checkbox", { name: "Play with click" }).check();
    const play = page.locator(".staff-transport-play");
    let played = 0;
    for (const [name, count, clicksPerSwing] of [["Played", 14, 1], ["Played on after a pause", 11, 3]]) {
        await forget(page);
        await play.click();
        await waitForClicks(page, count);
        const { clicks, notes } = await page.evaluate(() => ({ clicks: window.clicks, notes: window.notes }));
        // It plays on with what is left of the quarter note that sounded at the pause.
        const [first, next] = [...new Set(notes)].sort((one, other) => one - other);
        const heard = beatSeconds - (next - first);
        const start = first - heard - (Math.round((played - heard) / beatSeconds) * beatSeconds);
        const beats = getWrittenBeats(start);
        checkOnBeats(clicks, beats, name);
        await checkSwing(page, name, clicksPerSwing);
        if (played === 0) {
            assert.ok(Math.abs(clicks[0].time - first) < 0.001, "It clicks with the first note.");
            const compound = beats.find(beat => beat.kind === "group").time;
            await page.waitForFunction(time => window.audio.currentTime > time, compound + 0.1);
            await play.click();
            await page.locator("#staff-metronome:not([data-beat])").waitFor();
            played = await page.evaluate(() => window.audio.currentTime) - start;
        }
    }
    await page.context().close();
};

// Turned off in Staff view, nothing clicks, whatever starts it, and everything else goes on. A run's click is back on its
// beats when the metronome is turned on again.
const checkTurnedOff = async () => {
    const page = await open(desktop);
    const practice = card(page, "practice-card");
    const summary = page.locator(".exercise-progress-summary");
    const start = practice.locator(".practice-setup .button-primary");
    const end = () => practice.getByRole("button", { name: "End exercise" }).click();
    const chooseMetronome = name => practice.getByRole("radiogroup", { name: "Metronome" }).getByText(name, { exact: true }).click();
    const chooseMode = async option => {
        await practice.getByRole("combobox", { name: "Mode", exact: true }).click();
        await page.getByRole("option", { name: option }).first().click();
    };
    await openCard(page, "practice-card");
    await practice.locator("label", { hasText: "Scales" }).first().click();
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    const withClick = page.getByRole("checkbox", { name: "Play with click" });
    await withClick.check();
    await chooseMode(/^Pitch \+ hold/);
    await page.getByRole("button", { name: "Staff view", exact: true }).click();
    const option = staffMetronomeOption(page);
    await option.uncheck();
    assert.equal(await withClick.isDisabled(), true, "Playing with a click has to wait.");
    assert.equal(await practice.getByRole("radiogroup", { name: "Metronome" }).getByRole("radio", { disabled: true }).count(), 2);
    assert.equal(await page.getByText("Metronome is off in Staff view.").count(), 4, "Each of them says why.");

    await start.click();
    await summary.waitFor();
    await page.evaluate(() => window.sendKey(true, 60));
    await checkSilence(page, "An exercise after its first key", 2500);
    await page.evaluate(() => window.sendKey(false, 60));
    await end();
    await practice.locator("label", { hasText: "Play along" }).waitFor();
    await chooseMode(/^Pitch \+ rhythm/);
    await practice.locator("label", { hasText: "Play along" }).click();
    await start.click();
    await checkSilence(page, "A timed run with its count-in", 6500);
    await summary.filter({ hasText: /Progress: [1-9]/ }).waitFor();

    // In the middle of the run.
    await forget(page);
    await option.check();
    await waitForClicks(page, 5);
    await checkSwing(page, "Turned on in a run");
    await option.uncheck();
    await checkSilence(page, "Turned off in a run", 2500);
    await end();

    // The exercise's own choice, which can change in a run too.
    await option.check();
    await chooseMetronome("Off");
    await forget(page);
    await start.click();
    await summary.waitFor();
    await checkSilence(page, "An exercise without its metronome", 5500);
    assert.equal(await page.locator("#staff-metronome[data-beat]").count(), 0, "The metronome above the staff stands still.");
    await forget(page);
    await chooseMetronome("On");
    await waitForClicks(page, 4);
    await checkSwing(page, "An exercise that gets its metronome back");
    await end();
    await chooseMetronome("Count-in only");
    await forget(page);
    await start.click();
    await waitForClicks(page, 4);
    await summary.filter({ hasText: /Progress: [1-9]/ }).waitFor();
    await checkSilence(page, "The run after a count-in", 2500);
    await end();

    // Playing a score with a click, and Play along.
    await page.locator(".saved-score-row", { hasText: "Ode to Joy" }).click();
    await option.uncheck();
    await forget(page);
    const play = page.locator(".staff-transport-play");
    await play.click();
    await page.waitForFunction(() => window.notes.length > 0);
    await checkSilence(page, "Play with click", 2500);
    await option.check();
    await waitForClicks(page, 5);
    await checkSwing(page, "Turned on while a score plays");
    await option.uncheck();
    await checkSilence(page, "Turned off while a score plays");
    await page.getByRole("button", { name: "Stop score" }).click();
    await forget(page);
    await page.getByRole("button", { name: "Play along", exact: true }).click();
    await page.locator(".run-bar-progress", { hasText: "Count-in" }).waitFor();
    await checkSilence(page, "The count-in of Play along", 3500);
    await page.getByRole("button", { name: "End practice" }).waitFor();
    await page.context().close();
};

const checkLayout = async (options, isPhone) => {
    const page = await open(options);
    const at = `at ${options.viewport.width} px`;
    const metronome = page.locator("#staff-metronome");
    const layout = () => page.evaluate(async () => {
        // A press moves the button down by a pixel, like every other one, and Chrome keeps it pressed for a moment after a tap.
        const pressed = document.getElementById("staff-metronome");
        while (pressed.matches(":active") || pressed.getAnimations().length > 0) {
            await new Promise(requestAnimationFrame);
        }

        const header = document.querySelector(".grand-staff-header");
        const { top: headerTop } = header.getBoundingClientRect();
        const box = element => {
            const { left, right, top, bottom, height } = element.getBoundingClientRect();
            return { left, right, top: top - headerTop, bottom: bottom - headerTop, height };
        };
        const metronome = document.getElementById("staff-metronome");
        const { fontWeight, fontSize, fontFamily } = getComputedStyle(metronome);
        const text = document.createElement("canvas").getContext("2d");
        text.font = `${fontWeight} ${fontSize} ${fontFamily}`;
        const visible = selector => [...header.querySelectorAll(selector)].filter(element => element.checkVisibility());
        return {
            header: box(header), picture: box(metronome.querySelector("svg")), button: box(metronome),
            capitals: text.measureText("H").actualBoundingBoxAscent,
            tempo: box(header.querySelector(".staff-transport-stepper")),
            context: box(header.querySelector(".panel-context")),
            buttons: visible("button:not(.staff-metronome)").map(box),
            overflow: document.documentElement.scrollWidth - innerWidth,
        };
    });
    const rested = await layout();
    const { header, picture, button, capitals, tempo, context, buttons, overflow } = rested;
    assert.ok(overflow <= 0, `The metronome does not widen the page ${at}.`);
    if (isPhone) {
        assert.ok(picture.height <= capitals && picture.height > capitals * 0.9,
            `The metronome is as tall as the capitals of a panel's title ${at}: ${picture.height} and ${capitals} px`);
        assert.ok(Math.abs(picture.right - header.right) < 1 && picture.top >= header.top,
            `It stands in the header's top right corner ${at}.`);
        assert.ok(Math.abs(context.left - header.left) < 1 && context.right <= picture.left - 8 &&
            Math.abs((context.top + context.bottom) - (picture.top + picture.bottom)) < 3,
            `The staff's state is on its line, at the left ${at}: ${JSON.stringify([context, picture])}`);
        // A finger hits it on 44 x 44 px, and hits every other button where it did before.
        const missed = await page.evaluate(() => {
            const metronome = document.getElementById("staff-metronome");
            metronome.scrollIntoView({ block: "center" });
            const { left, top } = metronome.getBoundingClientRect();
            const area = getComputedStyle(metronome, "::after");
            const [x, y] = [left + parseFloat(area.left), top + parseFloat(area.top)];
            const missed = [[1, 1], [43, 1], [1, 43], [43, 43]].filter(([right, down]) =>
                document.elementFromPoint(x + right, y + down) !== metronome);
            const others = [...document.querySelectorAll("button:not(.staff-metronome)")].filter(button => button.checkVisibility());
            return missed.concat(others.filter(button => {
                const box = button.getBoundingClientRect();
                return box.left < x + 44 && box.right > x && box.top < y + 44 && box.bottom > y;
            }).map(button => button.textContent.trim()));
        });
        assert.deepEqual(missed, [], `It takes a fingertip and leaves the other buttons theirs ${at}.`);
    } else {
        assert.ok(picture.left - tempo.right > 24 && picture.left - tempo.right < 48,
            `It stands clearly apart from the tempo ${at}: ${picture.left - tempo.right} px`);
        assert.ok(Math.abs(button.top - tempo.top) < 1 && button.height <= tempo.height + 1, `It is in the tempo's row ${at}.`);
    }

    const box = ({ header, picture, button, context, buttons }) => ({ header, picture, button, context, buttons });
    await press(page);
    await page.locator("#staff-metronome[data-beat]").waitFor();
    const running = await layout();
    assert.deepEqual(box(running), box(rested), `Starting it moves nothing ${at}.`);
    await press(page);
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    await page.waitForFunction(() => window.frames.length > 0 && Math.round(window.frames.at(-1).angle) === 26);
    assert.deepEqual(box(await layout()), box(rested), `Stopping it moves nothing ${at}.`);

    // From the keyboard, with a focus ring. Enter starts it once.
    await metronome.focus();
    await page.keyboard.press("Shift+Tab");
    await page.keyboard.press("Tab");
    const ring = await metronome.evaluate(button => [document.activeElement === button, getComputedStyle(button).outline]);
    assert.deepEqual(ring, [true, "rgb(251, 200, 109) solid 3px"], `The keyboard reaches it ${at}.`);
    await page.keyboard.press("Enter");
    await page.locator("#staff-metronome[data-beat]").waitFor();
    await page.keyboard.press("Space");
    await page.locator("#staff-metronome:not([data-beat])").waitFor();
    await page.context().close();
};

const checkReducedMotion = async () => {
    const page = await open({ ...desktop, reducedMotion: "reduce" });
    await press(page);
    await waitForClicks(page, 4);
    const { angles, fills } = await page.evaluate(() => {
        const shown = window.frames.filter(frame => frame.beat);
        return { angles: [...new Set(shown.map(frame => Math.round(frame.angle)))], fills: new Set(shown.map(frame => frame.fill)).size };
    });
    assert.deepEqual(angles, [26], "With reduced motion the arm stands still.");
    assert.ok(fills > 4, "Its weight still lights up on the beats.");
    await page.context().close();
};

try {
    await checkManualClick();
    await checkOtherClicks();
    await checkExercise();
    await checkRunClick();
    await checkWholeRunClick();
    await checkPlayClick();
    await checkTurnedOff();
    await checkLayout(desktop, false);
    await checkLayout(upright, true);
    await checkLayout(onItsSide, true);
    await checkReducedMotion();
    assert.deepEqual(errors, []);
    console.log("Staff metronome browser checks passed.");
} finally {
    await browser.close();
}
