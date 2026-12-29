import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper.");
const reportOnly = process.env.PIANOMAPPER_PERFORMANCE_REPORT_ONLY === "1";
// 60 Hz allows 16.7 ms per frame. Leave a small margin for timing jitter,
// while making a missed-frame plateau at 33 ms fail the benchmark.
const frameBudgetMs = 20;
const maximumLongFrameShare = 0.01;

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});

try {
    // The streams cross barlines and turn staff rows at 120 BPM, with every hint that free play can draw.
    const options = JSON.stringify({ ShowNoteNames: true, ShowBeatLines: true, Tempo: 120 });
    for (const rate of [25, 50, 100]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
        const errors = [];
        page.on("pageerror", error => errors.push(error.message));
        try {
            await page.addInitScript(() => {
                localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ FreePlay: true, PianoKeyboard: true }));
                const input = { id: "test", name: "Test piano", state: "connected", type: "input" };
                const output = { id: "test-output", name: "FP-10", state: "connected", type: "output", open: async () => { }, send() {} };
                window.pressMidi = (down, note, timeStamp) => input.onmidimessage({
                    data: new Uint8Array([down ? 0x90 : 0x80, note, 80]), timeStamp,
                });
                navigator.requestMIDIAccess = async () => ({ inputs: new Map([[input.id, input]]), outputs: new Map([[output.id, output]]) });
                const query = navigator.permissions.query.bind(navigator.permissions);
                navigator.permissions.query = permission => permission.name === "midi"
                    ? Promise.resolve({ state: "granted" }) : query(permission);
            });
            await page.goto(url);
            await page.evaluate(async options => (await import("/js/local-library.js")).writePreference("options", options), options);
            await page.reload();
            await page.waitForFunction(() => document.querySelector("#audio-controls-popover .button-primary")?.disabled === true,
                undefined, { timeout: 60000 });
            await page.evaluate(async () => {
                const audio = await import("/js/audio.js");
                // Isolate live input and engraving from cold sample decoding, using the connected piano's sound path.
                await audio.setSoundSource("external-midi");
            });
            await page.waitForTimeout(500);

            const result = await page.evaluate(async rate => {
                const gaps = [];
                const steadyGaps = [];
                const cursorGaps = [];
                const dispatchDelays = [];
                let lastFrame;
                let lastCursor;
                let lastCursorFrame;
                const cursors = [...document.querySelectorAll(".score-playback-cursor")];
                let sampling = true;
                const frame = timestamp => {
                    if (lastFrame !== undefined) {
                        gaps.push(timestamp - lastFrame);
                        if (timestamp >= start + 20000) {
                            steadyGaps.push(timestamp - lastFrame);
                        }
                    }
                    lastFrame = timestamp;
                    const cursor = cursors.findIndex(element => element.style.display === "block");
                    const position = cursor >= 0 ? `${cursor}:${cursors[cursor].style.transform}` : undefined;
                    if (position && position !== lastCursor) {
                        if (lastCursorFrame !== undefined) {
                            cursorGaps.push(timestamp - lastCursorFrame);
                        }
                        lastCursorFrame = timestamp;
                        lastCursor = position;
                    }
                    if (sampling) {
                        requestAnimationFrame(frame);
                    }
                };
                requestAnimationFrame(frame);
                const start = performance.now() + 50;
                const durationSeconds = rate === 100 ? 30 : 12;
                const count = rate * durationSeconds;
                const events = [];
                for (let index = 0; index < count; index++) {
                    const pitch = 36 + (index * 7 % 48);
                    const time = start + index * 1000 / rate;
                    events.push({ time, pitch, down: true }, { time: time + 70, pitch, down: false });
                }
                events.sort((first, second) => first.time - second.time);
                for (const event of events) {
                    const delay = event.time - performance.now();
                    if (delay > 0) {
                        await new Promise(resolve => setTimeout(resolve, delay));
                    }
                    if (event.down) {
                        dispatchDelays.push(performance.now() - event.time);
                    }
                    // Keep the intended input timestamp even when a main-thread drawing delays event delivery.
                    window.pressMidi(event.down, event.pitch, event.time);
                }
                await new Promise(resolve => setTimeout(resolve, 500));
                sampling = false;
                const audio = await import("/js/audio.js");
                const p95 = values => values.sort((first, second) => first - second)[Math.ceil(values.length * 0.95) - 1];
                return {
                    count, rate, durationSeconds, frames: gaps.length, p95FrameMs: p95(gaps), maxFrameMs: Math.max(...gaps),
                    p95SteadyFrameMs: steadyGaps.length ? p95(steadyGaps) : null,
                    p95CursorFrameMs: p95(cursorGaps), cursorUpdates: cursorGaps.length,
                    framesOver50Ms: gaps.filter(gap => gap > 50).length, p95DispatchDelayMs: p95(dispatchDelays),
                    scheduling: audio.getSchedulingLatency(), activeNotes: audio.getActiveNoteCount(),
                    activeKeys: document.querySelectorAll(".piano-key-active").length,
                };
            }, rate);

            assert.equal(result.scheduling.sampleCount, Math.min(500, result.count), "The scheduling latency history receives the input stream.");
            assert.equal(result.scheduling.totalSampleCount, result.count, "Every individual note-on is processed, including those outside the rolling latency history.");
            assert.ok(result.cursorUpdates > 0, "The live cursor advances throughout the input stream.");
            assert.equal(result.activeNotes, 0, "Every key is released.");
            assert.equal(result.activeKeys, 0, "The keyboard has no stuck highlights.");
            assert.deepEqual(errors, []);
            console.log(JSON.stringify(result));
            if (!reportOnly) {
                const workload = `${rate} notes/s at 120 BPM`;
                assert.ok(result.p95FrameMs <= frameBudgetMs, `${workload}: frame P95 ${result.p95FrameMs.toFixed(1)} ms exceeded ${frameBudgetMs} ms.`);
                assert.ok(result.p95CursorFrameMs <= frameBudgetMs, `${workload}: cursor P95 ${result.p95CursorFrameMs.toFixed(1)} ms exceeded ${frameBudgetMs} ms.`);
                if (rate === 100) {
                    assert.ok(result.p95SteadyFrameMs !== null && result.p95SteadyFrameMs <= frameBudgetMs,
                        `${workload}: frame P95 after both rows fill was ${result.p95SteadyFrameMs} ms.`);
                }
                assert.ok(result.framesOver50Ms / result.frames <= maximumLongFrameShare,
                    `${workload}: ${result.framesOver50Ms} of ${result.frames} frames exceeded 50 ms.`);
            }
        } finally {
            await page.close();
        }
    }

    // Compare a partially repainted row with a fresh render of exactly the same notation.
    // This catches stale pixels around crowded labels, ledger lines, chord shifts and ties.
    for (const [width, height, deviceScaleFactor] of [[1440, 304, 1], [360, 240, 3], [764, 240, 1.5]]) {
        const page = await browser.newPage({ viewport: { width, height: 900 }, deviceScaleFactor });
        try {
            await page.goto(url);
            const differences = await page.evaluate(async ({ width, height }) => {
                const canvasModule = await import("/js/canvas.js");
                const makeCanvas = () => {
                    const canvas = document.createElement("canvas");
                    Object.assign(canvas.style, { position: "fixed", left: "-2000px", top: "0", width: `${width}px`, height: `${height}px` });
                    document.body.append(canvas);
                    canvasModule.initializeScoreCanvas(canvas);
                    return canvas;
                };
                const incremental = makeCanvas();
                const fresh = makeCanvas();
                const barX = index => -0.74 + index * 0.34;
                const line = (x0, y0, x1, y1, kind) => ({ x0, y0, x1, y1, kind });
                const staffY = [0.46, 0.38, 0.30, 0.22, 0.14, -0.20, -0.28, -0.36, -0.44, -0.52];
                const base = {
                    kind: 0, shouldClipNotesAtClefs: true, verticalFitScale: 1,
                    lines: [...staffY.map(y => line(-0.95, y, 0.96, y, 0)),
                        ...Array.from({ length: 6 }, (_, index) => line(barX(index), 0.46, barX(index), -0.52, 2))],
                    glyphs: [{ kind: 0, text: "𝄞", x: -0.9, y: 0.22 }, { kind: 0, text: "𝄢", x: -0.9, y: -0.28 }],
                    notes: [], beams: [], bands: [],
                    ties: [{ x0: barX(2) - 0.024, y0: 0.14, x1: barX(2) + 0.02, y1: 0.14,
                        curveDirection: 0, isActive: false, tipOffsetInStaffSpaces: 0.7,
                        startInsetInStaffSpaces: 0.2, endInsetInStaffSpaces: 0.2 }],
                };
                const note = (x, y, label, extra = {}) => ({
                    x, y, label, labelY: y > 0 ? -0.02 : -0.66,
                    isFilled: true, hasStem: true, stemDirection: 0, flagCount: 2, ...extra,
                });
                const measures = Array.from({ length: 5 }, (_, index) => {
                    const first = barX(index) + 0.026;
                    const last = barX(index + 1) - 0.026;
                    const middle = (first + last) / 2;
                    return {
                        notes: [note(first, 0.14, "C#4"), note(first + 0.016, 0.18, "D4", { hasStem: false, hasDot: true }),
                            note(middle, -0.56, "G#2"), note(last, 0.14, "C4")],
                        glyphs: [{ kind: 1, text: "♯", x: first - 0.03, y: 0.14, noteX: first, anchorX: first },
                            { kind: 1, text: "♯", x: middle - 0.03, y: -0.56, noteX: middle, anchorX: middle }],
                        lines: [line(middle - 0.065, -0.56, middle + 0.065, -0.56, 1)],
                        headShifts: [{ x: first + 0.016, columnX: first, distanceInStaffSpaces: 1.15,
                            limitX: middle, columnLimitX: barX(index) }],
                    };
                });
                const differences = [];
                const compare = (patch, light) => {
                    canvasModule.render(incremental, { liveBase: base, liveMeasures: patch }, false, false, null, light);
                    canvasModule.initializeScoreCanvas(fresh);
                    canvasModule.render(fresh, { liveBase: base, liveMeasures: measures }, false, false, null, light);
                    const pixels = canvas => canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height).data;
                    const actual = pixels(incremental);
                    const expected = pixels(fresh);
                    differences.push(actual.length === expected.length && actual.every((value, index) => value === expected[index]));
                };
                compare(measures, true);
                measures[2] = { ...measures[2], notes: [...measures[2].notes, note(barX(3) - 0.021, 0.18, "D#4")] };
                compare([null, null, measures[2], null, null], true);
                measures[0] = { ...measures[0], notes: measures[0].notes.slice(0, 2) };
                compare([measures[0], null, null, null, null], true);
                compare([null, null, null, null, null], false);
                incremental.style.width = fresh.style.width = `${width + 42}px`;
                compare([null, null, null, null, null], false);
                canvasModule.dispose(incremental);
                canvasModule.dispose(fresh);
                incremental.remove();
                fresh.remove();
                return differences;
            }, { width, height });
            assert.ok(differences.every(Boolean), `Incremental pixels match a fresh row at ${width}px, DPR ${deviceScaleFactor}.`);
        } finally {
            await page.close();
        }
    }
    console.log("Incremental measure pixels match fresh renders at desktop and mobile sizes.");
} finally {
    await browser.close();
}
