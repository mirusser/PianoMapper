import assert from "node:assert/strict";
import test from "node:test";

import {
    accidentalGlyphKind,
    barlineKind,
    directionKinds,
    beatLineKind,
    braceLineKind,
    cursorLineKind,
    dispose,
    finalBarlineKind,
    fitRows,
    setStaffScale,
    getGradeMark,
    glissandoLineKind,
    hitTestScoreNote,
    initialize,
    initializeScoreCanvas,
    ledgerLineKind,
    mapAbsoluteBeatToScoreX,
    mapScoreNotationBeatToX,
    nextLiveFrameTime,
    octaveShiftLineKind,
    octaveShiftNumeralGlyphKind,
    prepareScorePage,
    prepareScorePages,
    render,
    repeatBackwardLineKind,
    repeatBothLineKind,
    repeatForwardLineKind,
    restGlyphKind,
    setGrandStaffVerticalFitScale,
    staffLineKind,
    stemDirectionUp,
    startLiveGrandStaffCursor,
    startScoreCursor,
    stopLiveGrandStaffCursor,
    stopScoreCursor,
    unpackLiveScene,
    updateScoreOverlay,
    verdictColors,
    verdictMarks,
} from "../../Pianoer.Web/wwwroot/js/canvas.js";
import {
    dispose as disposeAudio,
    initialize as initializeAudio,
} from "../../Pianoer.Web/wwwroot/js/audio.js";
import { grandStaffBraceAspect } from "../../Pianoer.Web/wwwroot/js/grand-staff-brace.js";
import { dynamicLetters, grandStaffMarks } from "../../Pianoer.Web/wwwroot/js/grand-staff-marks.js";
import { grandStaffSigns } from "../../Pianoer.Web/wwwroot/js/grand-staff-signs.js";

test("score cursor mapping fits five measures across the score width", () => {
    const fifthMeasureBoundary = mapAbsoluteBeatToScoreX(20, 4, 0);

    assert.ok(Math.abs(fifthMeasureBoundary - 0.96) < 1e-9);
});

test("score cursor fallback follows the axis through a plain barline", () => {
    const onsets = [6, 6.5, 7].map(beat => mapScoreNotationBeatToX(beat, 3, 0));

    assert.equal(onsets[0], mapAbsoluteBeatToScoreX(6, 3, 0));
    assert.ok(Math.abs((onsets[1] - onsets[0]) - (onsets[2] - onsets[1])) < 1e-9);
});

test("score cursor fallback caps an extended measure at one measure width", () => {
    const starts = [0, 1, 17, 21];
    const [opening, pickupEnd, extendedMiddle, extendedEnd] =
        [0, 1, 9, 17].map(beat => mapScoreNotationBeatToX(beat, 4, 0, 3, starts));

    assertClose(extendedMiddle - pickupEnd, (pickupEnd - opening) * 2, "extended half measure");
    assertClose(extendedEnd - pickupEnd, (pickupEnd - opening) * 4, "extended full measure");
});

test("vertical fit expands a live canvas without reducing its drawable staff space", () => {
    const canvas = {
        style: {
            height: "240px",
            removeProperty(property) {
                this[property] = "";
            },
        },
        getBoundingClientRect() {
            return { height: 240 };
        },
    };

    setGrandStaffVerticalFitScale(canvas, 0.5);

    assert.equal(canvas.style.height, "444px");
    setGrandStaffVerticalFitScale(canvas, 1);
    assert.equal(canvas.style.height, "");
});

test("the upper row reserves playback space while individual score canvases keep their fitted heights", () => {
    const canvas = new FakeCanvas();
    canvas.parentElement = { style: {} };

    setGrandStaffVerticalFitScale(canvas, 0.8, 0.5);
    assert.equal(canvas.style.height, "291px");
    assert.equal(canvas.parentElement.style.minHeight, "444px");

    setGrandStaffVerticalFitScale(canvas, 1, 0.5);
    assert.equal(canvas.style.height, "");
    assert.equal(canvas.parentElement.style.minHeight, "444px");

    setGrandStaffVerticalFitScale(canvas, 1);
    assert.equal(canvas.parentElement.style.minHeight, "");
});

class FakeCanvasContext {
    strokeCalls = 0;
    drawImageCalls = 0;
    drawImageArgs = [];
    ellipseCalls = [];
    ellipseStyles = [];
    arcCalls = [];
    curveCalls = [];
    filledPathCalls = [];
    filledPolygonCalls = [];
    fillCalls = [];
    fillRects = [];
    strokedPathCalls = [];
    strokedLines = [];
    fillTextCalls = [];
    lineSegments = [];
    measureTextCalls = 0;
    measuredTexts = [];
    clipCalls = 0;
    operations = [];
    rectCalls = [];
    roundRectCalls = [];
    lineDashCalls = [];
    scaleCalls = [];
    translateCalls = [];
    pathStart = undefined;
    currentPath = undefined;
    // Real Canvas2D measureText returns different bounding boxes per character/font — a "flat"
    // glyph (a dash, centered near the baseline) measures a much smaller actualBoundingBoxAscent+
    // Descent than a letter-like one. Default to the previous fixed stub (a normal, letter-like
    // box) for every text, and let a test override specific strings via metricsByText to
    // reproduce that real-world variation (see the "flat glyph" regression test below).
    metricsByText = {};

    setTransform() { }
    clearRect() { }
    fillRect(...args) {
        const rectangle = { args, fillStyle: this.fillStyle };
        this.fillRects.push(rectangle);
        this.operations.push({ kind: "fillRect", rectangle });
    }
    strokeRect() { }
    setLineDash(pattern) {
        this.lineDashCalls.push([...pattern]);
    }
    fillText(...args) {
        this.fillTextCalls.push({
            args, font: this.font, fillStyle: this.fillStyle, textAlign: this.textAlign, textBaseline: this.textBaseline,
        });
    }
    strokeText() { }
    measureText(text) {
        this.measureTextCalls++;
        this.measuredTexts.push({ text, textBaseline: this.textBaseline });
        const metrics = this.metricsByText[text];
        const size = Number.parseFloat(/([\d.]+)px/.exec(this.font)?.[1]) || 16;
        return (typeof metrics === "function" ? metrics(this.textBaseline) : metrics) ?? (this.font?.startsWith("600") ? {
            // A fingering's digits, which only its middle places.
            actualBoundingBoxAscent: 0.36 * size, actualBoundingBoxDescent: 0.36 * size, width: size * text.length * 0.5,
        } : undefined) ?? {
            // The ink of capitals and digits starts a little under the top of their line and ends a little over its bottom.
            actualBoundingBoxAscent: this.textBaseline === "top" ? -0.15 * size : 80,
            actualBoundingBoxDescent: this.textBaseline === "top" ? 0.9 * size : 20,
            actualBoundingBoxRight: 50,
            // A proportional text model (half the font size per character) so label-fitting is deterministic here.
            width: size * text.length * 0.5,
        };
    }
    save() { }
    translate(...args) {
        this.translateCalls.push(args);
    }
    rotate() { }
    scale(...args) {
        this.scaleCalls.push(args);
    }
    restore() { }
    beginPath() {
        this.pathStart = undefined;
        this.lastRoundRect = undefined;
        this.currentPath = { bezierCurves: [], contours: [], isClosed: false, rects: [] };
    }
    moveTo(x, y) {
        this.pathStart = { x, y };
        if (this.currentPath) {
            this.currentPath.start = { x, y };
            this.currentPath.contours.push([{ x, y }]);
        }
    }
    lineTo(x, y) {
        this.currentPath?.contours.at(-1)?.push({ x, y });
        if (this.pathStart) {
            const segment = {
                ...this.pathStart,
                x1: x,
                y1: y,
                strokeStyle: this.strokeStyle,
                lineWidth: this.lineWidth,
            };
            this.lineSegments.push(segment);
            this.operations.push({ kind: "line", segment });
        }
    }
    rect(...args) {
        this.rectCalls.push(args);
        this.currentPath?.rects.push(args);
    }
    roundRect(x, y, width, height, radius) {
        const call = {
            x,
            y,
            width,
            height,
            radius,
            strokeStyle: this.strokeStyle,
            lineWidth: this.lineWidth,
            lineDash: [...(this.lineDashCalls.at(-1) ?? [])],
            stroked: false,
        };
        this.lastRoundRect = call;
        this.roundRectCalls.push(call);
        this.operations.push({ kind: "roundRect", call });
    }
    clip() {
        this.clipCalls++;
    }
    arc(...args) {
        this.arcCalls.push(args);
    }
    quadraticCurveTo(controlX, controlY, x, y) {
        const curve = {
            ...this.pathStart,
            controlX,
            controlY,
            x1: x,
            y1: y,
            strokeStyle: this.strokeStyle,
            lineWidth: this.lineWidth,
            clipCalls: this.clipCalls,
        };
        this.curveCalls.push(curve);
        this.operations.push({ kind: "curve", curve });
        this.pathStart = { x, y };
    }
    bezierCurveTo(controlX1, controlY1, controlX2, controlY2, x, y) {
        const curve = {
            ...this.pathStart,
            controlX1,
            controlY1,
            controlX2,
            controlY2,
            x1: x,
            y1: y,
        };
        this.currentPath?.bezierCurves.push(curve);
        this.pathStart = { x, y };
    }
    closePath() {
        if (this.currentPath) {
            this.currentPath.isClosed = true;
        }
    }
    fill(fillRule) {
        this.fillCalls.push({
            fillStyle: this.fillStyle,
            fillRule,
            compositeOperation: this.globalCompositeOperation,
            rects: this.currentPath?.rects ?? [],
        });
        if (this.currentPath?.bezierCurves.length > 0) {
            const filledPath = {
                ...this.currentPath,
                fillStyle: this.fillStyle,
                clipCalls: this.clipCalls,
            };
            this.filledPathCalls.push(filledPath);
            this.operations.push({ kind: "filledPath", filledPath });
        } else if (this.currentPath?.contours.length > 0) {
            this.filledPolygonCalls.push({ contours: this.currentPath.contours, fillStyle: this.fillStyle });
            this.lastFilledPath = this.currentPath;
        }
    }

    ellipse(...args) {
        this.ellipseCalls.push(args);
        this.ellipseStyles.push(this.fillStyle);
        this.operations.push({ kind: "ellipse", args });
    }

    stroke() {
        this.strokeCalls++;
        if (this.lastRoundRect) {
            this.lastRoundRect.stroked = true;
        }

        if (this.currentPath?.bezierCurves.length > 0) {
            const strokedPath = {
                ...this.currentPath,
                strokeStyle: this.strokeStyle,
                lineWidth: this.lineWidth,
            };
            this.strokedPathCalls.push(strokedPath);
            this.operations.push({ kind: "strokedPath", strokedPath });
        } else if (this.currentPath === this.lastFilledPath && this.currentPath?.contours.length > 0) {
            this.filledPolygonCalls.at(-1).outlineWidth = this.lineWidth;
        } else {
            this.strokedLines.push(...(this.currentPath?.contours ?? []).filter(contour => contour.length === 2)
                .map(([from, to]) => ({ ...from, x1: to.x, y1: to.y, strokeStyle: this.strokeStyle, lineWidth: this.lineWidth })));
        }
    }

    drawImage(source, ...args) {
        this.drawImageCalls++;
        this.drawImageArgs.push(args);
        this.lastDrawImageSource = source;
    }
}

class FakeCanvas {
    width = 0;
    height = 0;
    clientWidth = 640;
    clientHeight = 240;
    style = {
        height: "",
        removeProperty(property) {
            this[property] = "";
        },
    };
    context = new FakeCanvasContext();
    // The <details> card a sound view sits in.
    card = Object.assign(new EventTarget(), { open: true });
    isFullScreen = false;
    sheet = createSheet({ height: 480 });

    getBoundingClientRect() {
        return { width: this.clientWidth, height: this.clientHeight };
    }

    closest(selector) {
        return selector === ".staff-full-screen" && !this.isFullScreen ? null : selector === ".score-sheet" ? this.sheet : this.card;
    }

    getContext() {
        return this.context;
    }
}

// The sheet that the rows of the staff fill in full screen.
function createSheet({ height, labelHeight = 0 }) {
    return {
        clientHeight: height,
        labelHeight,
        attributes: new Set(),
        toggleAttribute(name, isOn) {
            this.attributes[isOn ? "add" : "delete"](name);
        },
        querySelector(selector) {
            return selector === ".score-row-label" && this.labelHeight > 0 ? { offsetHeight: this.labelHeight } : null;
        },
    };
}

// A row of the staff in full screen, as tall as canvas.js makes it. A row that does not show has no width.
function fillScreen(canvas, sheet, isShown = true) {
    canvas.isFullScreen = true;
    canvas.sheet = sheet;
    const names = new Set();
    const classList = { names, toggle: (name, isOn) => names[isOn ? "add" : "delete"](name) };
    canvas.parentElement = { style: { minHeight: "" }, classList, getBoundingClientRect: () => ({ width: isShown ? 640 : 0 }) };
    const { getBoundingClientRect } = canvas;
    canvas.getBoundingClientRect = () => ({
        ...getBoundingClientRect.call(canvas), height: Number.parseFloat(canvas.style.height) || sheet.clientHeight,
    });
}

// The window whose size full screen goes by, 36rem or lower where it is low.
async function withWindow({ width = 640, isLow = false }, action) {
    const originals = { innerWidth: globalThis.innerWidth, matchMedia: globalThis.matchMedia };
    Object.assign(globalThis, {
        innerWidth: width,
        matchMedia: query => {
            assert.equal(query, "(height < 36rem)");
            return { matches: isLow };
        },
    });
    try {
        await action();
    } finally {
        setStaffScale(1);
        Object.assign(globalThis, originals);
    }
}

async function createScoreCursorHarness(currentTime) {
    const originalWindow = globalThis.window;
    const originalDocument = globalThis.document;
    const originalResizeObserver = globalThis.ResizeObserver;
    const originalRequestAnimationFrame = globalThis.requestAnimationFrame;
    const originalCancelAnimationFrame = globalThis.cancelAnimationFrame;
    const originalPerformance = Object.getOwnPropertyDescriptor(globalThis, "performance");
    // Audio starts a minute before the tests' frames, whose fake audio clock stands still between them: each frame is
    // placed by the readings taken at frames.
    const pageClock = { now: -60_000 };
    const animationFrames = [];
    const cancelledFrames = [];
    const scoreLayers = [];
    let nextAnimationFrame = 1;

    class FakeAudioContext {
        state = "running";
        destination = {};
        currentTime = currentTime;

        constructor() {
            globalThis.window.AudioContextInstance = this;
        }

        createGain() {
            return { gain: { value: 0 }, connect() { } };
        }

        createAnalyser() {
            return { fftSize: 4, getByteTimeDomainData() { }, connect() { } };
        }

        async close() {
            this.state = "closed";
        }
    }

    globalThis.window = {
        devicePixelRatio: 1,
        AudioContext: FakeAudioContext,
        setInterval: () => 1,
        clearInterval() { },
    };
    // A frame's time is on the page clock, as a browser's is.
    Object.defineProperty(globalThis, "performance", { configurable: true, value: { now: () => pageClock.now } });
    globalThis.document = {
        addEventListener() { },
        cookie: "pianomapper-sound-source=synth",
        createElement() {
            const canvas = new FakeCanvas();
            scoreLayers.push(canvas);
            return canvas;
        },
        querySelector() {
            return null;
        },
        querySelectorAll() {
            return [];
        },
    };
    globalThis.ResizeObserver = class {
        observe() { }
        disconnect() { }
    };
    globalThis.requestAnimationFrame = callback => {
        const id = nextAnimationFrame++;
        animationFrames.push({
            id,
            callback: frameTimestamp => {
                pageClock.now = frameTimestamp ?? pageClock.now;
                callback(frameTimestamp);
            },
        });
        return id;
    };
    globalThis.cancelAnimationFrame = id => cancelledFrames.push(id);

    await initializeAudio();
    const audioContext = window.AudioContextInstance;
    const canvases = [];

    return {
        animationFrames,
        cancelledFrames,
        scoreLayers,
        audioContext,
        createCanvas(scoreCursorElement = undefined, waveformCanvas = new FakeCanvas()) {
            const canvas = new FakeCanvas();
            initialize(
                canvas,
                waveformCanvas,
                new FakeCanvas(),
                { spectrumVisibleBinCount: 32 },
                scoreCursorElement);
            canvases.push(canvas);
            return canvas;
        },
        async dispose() {
            for (const canvas of canvases) {
                dispose(canvas);
            }
            await disposeAudio();
            globalThis.window = originalWindow;
            globalThis.document = originalDocument;
            globalThis.ResizeObserver = originalResizeObserver;
            globalThis.requestAnimationFrame = originalRequestAnimationFrame;
            globalThis.cancelAnimationFrame = originalCancelAnimationFrame;
            Object.defineProperty(globalThis, "performance", originalPerformance);
        },
    };
}

function createEditableScoreScene(notes) {
    return {
        kind: 0,
        lines: [
            { x0: -1, y0: 0.5, x1: 1, y1: 0.5, kind: 0 },
            { x0: -1, y0: 0.4, x1: 1, y1: 0.4, kind: 0 },
        ],
        glyphs: [],
        notes,
        beams: [],
        ties: [],
        bands: [],
    };
}

test("packed live geometry restores changed measures, optional coordinates and Unicode notation", () => {
    const nan = NaN;
    const text = value => [value.length, ...Array.from({ length: value.length }, (_, index) => value.charCodeAt(index))];
    const packet = new Uint8Array(new Float64Array([
        1, 2,
        // Base: vertical fit, line, glyph, note, shift, tie and band counts.
        0.9, 1, 1, 0, 0, 1, 1,
        -1, 0.5, 1, 0.5, staffLineKind, 0,
        ...text("𝄞"), -0.9, 0.5, 0, nan, 0, nan, 0, nan, nan, nan, nan,
        -0.4, 0.2, -0.38, 0.2, 0, 1, 0.7, 0.2, 0.2,
        -1, 0, 1, 0.1,
        // First measure is retained, second is replaced.
        0, 1, 0.9, 0, 1, 1, 1, 0, 0,
        ...text("♯"), -0.1, 0.3, accidentalGlyphKind, 0.2, 1, nan, 0, 0, 0, nan, nan,
        ...text("C#4"), 0, 0.3, 0.1, 1 | 2 | 4 | 8, 0, 2, nan, 0.5, -0.1, 1, 0.3, nan, nan, 1, nan,
        0.016, 0, 1.15, 0.3, -0.2,
    ]).buffer);
    const decoded = unpackLiveScene(packet);
    assert.equal(decoded.liveBase.glyphs[0].text, "𝄞");
    assert.equal(decoded.liveBase.ties[0].isActive, true);
    assert.equal(decoded.liveMeasures[0], null);
    const measure = decoded.liveMeasures[1];
    assert.equal(measure.glyphs[0].anchorX, 0);
    assert.equal(measure.notes[0].label, "C#4");
    assert.equal(measure.notes[0].durationGrowthLimitX, 0.3);
    assert.equal(measure.notes[0].hasDot, true);
    assert.equal(measure.notes[0].durationEndX, null);
    assert.equal(measure.headShifts[0].columnLimitX, -0.2);
});

test("a live measure update redraws only the notation in its affected tile", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const base = { ...createEditableScoreScene([]), shouldClipNotesAtClefs: true, verticalFitScale: 1 };
    const note = x => ({ x, y: 0.2, isFilled: true, isActive: false });
    const measures = [-0.57, -0.23, 0.11, 0.45, 0.79].map(x => ({ lines: [], glyphs: [], notes: [note(x)] }));
    try {
        render(canvas, { liveBase: base, liveMeasures: measures });
        const layer = harness.scoreLayers.at(-1).context;
        const headsBefore = layer.ellipseCalls.length;
        render(canvas, { liveBase: base, liveMeasures: [null, null, null, null,
            { ...measures[4], notes: [...measures[4].notes, note(0.82)] }] });
        assert.equal(layer.ellipseCalls.length - headsBefore, 2, "the four unchanged measures keep their pixels");
        canvas.clientWidth = 720;
        const beforeResize = layer.ellipseCalls.length;
        render(canvas, { liveBase: base, liveMeasures: [null, null, null, null, null] });
        assert.equal(layer.ellipseCalls.length - beforeResize, 6, "all measures redraw at the new size");
    } finally {
        await harness.dispose();
    }
});

test("the first replacement reuses its prepared bitmap on either score row", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const scene = { ...createEditableScoreScene([]), verticalFitScale: 1 };
    try {
        prepareScorePage(upperCanvas, lowerCanvas, 0, scene);
        prepareScorePages(upperCanvas, lowerCanvas, 1, [0], true);
        const preparedLayer = harness.scoreLayers.at(-1);
        const strokes = preparedLayer.context.strokeCalls;

        render(upperCanvas, 0, false, false, null, true);
        render(lowerCanvas, 0, false, false, null, true);
        assert.equal(upperCanvas.context.lastDrawImageSource, preparedLayer);
        assert.equal(lowerCanvas.context.lastDrawImageSource, preparedLayer);
        assert.equal(preparedLayer.context.strokeCalls, strokes);

        // A different theme or viewport must paint with the current settings.
        render(upperCanvas, 0, false, false, null, false);
        assert.notEqual(upperCanvas.context.lastDrawImageSource, preparedLayer);
        lowerCanvas.clientWidth = 720;
        render(lowerCanvas, 0, false, false, null, true);
        assert.notEqual(lowerCanvas.context.lastDrawImageSource, preparedLayer);
    } finally {
        await harness.dispose();
    }
});

test("a prepared page is reused only while beat lines are shown as they were when it was painted", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const scene = { ...createEditableScoreScene([]), verticalFitScale: 1 };
    try {
        prepareScorePage(upperCanvas, lowerCanvas, 0, scene);
        prepareScorePages(upperCanvas, lowerCanvas, 1, [0], true, true);
        const withLines = harness.scoreLayers.at(-1);
        render(upperCanvas, 0, false, false, null, true, undefined, undefined, false);
        assert.notEqual(upperCanvas.context.lastDrawImageSource, withLines);

        prepareScorePages(upperCanvas, lowerCanvas, 1, [0], true, false);
        const withoutLines = harness.scoreLayers.at(-1);
        render(lowerCanvas, 0, false, false, null, true, undefined, undefined, false);
        assert.equal(lowerCanvas.context.lastDrawImageSource, withoutLines);
    } finally {
        await harness.dispose();
    }
});

test("practice feedback leaves prepared score pages clean for later visits", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const note = { x: 0, y: 0, isFilled: true };
    const scene = { ...createEditableScoreScene([note]), verticalFitScale: 1 };
    try {
        prepareScorePage(upperCanvas, lowerCanvas, 0, scene);
        prepareScorePages(upperCanvas, lowerCanvas, 1, [0], true);
        const preparedLayer = harness.scoreLayers.at(-1);

        render(upperCanvas, 0, false, false, null, true, {
            feedback: [{ noteIndex: 0, isActive: true, verdict: 0 }],
        });
        assert.notEqual(upperCanvas.context.lastDrawImageSource, preparedLayer);
        assert.equal(note.isActive, undefined);
        render(lowerCanvas, 0, false, false, null, true);
        assert.equal(lowerCanvas.context.lastDrawImageSource, preparedLayer);
    } finally {
        await harness.dispose();
    }
});

test("replacing one prepared page keeps the other pages and their painted layers", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const first = { ...createEditableScoreScene([]), verticalFitScale: 1 };
    const second = { ...createEditableScoreScene([]), verticalFitScale: 1 };
    const address = { measureIndex: 5, noteIndex: 0 };
    const replacement = { ...createEditableScoreScene([{ x: 0, y: 0, address }]), verticalFitScale: 1 };
    try {
        prepareScorePage(upperCanvas, lowerCanvas, 0, first);
        prepareScorePage(upperCanvas, lowerCanvas, 1, second);
        prepareScorePages(upperCanvas, lowerCanvas, 2, [0, 1], true);
        const [firstLayer, secondLayer] = harness.scoreLayers.slice(-2);

        prepareScorePage(upperCanvas, lowerCanvas, 1, replacement);
        prepareScorePages(upperCanvas, lowerCanvas, 2, [], true);

        render(upperCanvas, 0, false, false, null, true);
        assert.equal(upperCanvas.context.lastDrawImageSource, firstLayer);
        render(lowerCanvas, 1, false, false, null, true);
        assert.notEqual(lowerCanvas.context.lastDrawImageSource, secondLayer);
        assert.deepEqual(hitTestScoreNote(lowerCanvas, 320, 120), address);
    } finally {
        await harness.dispose();
    }
});

test("light score mode renders static notation black and active notes high contrast", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const scene = createEditableScoreScene([
        { x: 0, y: 0.2, isActive: true, isFilled: true, stemDirection: 0 },
    ]);
    scene.lines.push(
        { x0: -0.5, y0: 0.5, x1: -0.5, y1: -0.5, kind: barlineKind },
        { x0: 0.5, y0: 0.5, x1: 0.5, y1: -0.5, kind: beatLineKind });

    try {
        render(canvas, scene, false, false);

        const scoreLayer = harness.scoreLayers.at(-1);
        assert.equal(scoreLayer.context.lineSegments[2].strokeStyle, "#64748b");
        assert.equal(scoreLayer.context.lineSegments[3].strokeStyle, "#334155");
        const lightRenderStart = scoreLayer.context.lineSegments.length;
        const lightFillStart = scoreLayer.context.fillRects.length;
        render(canvas, scene, false, false, undefined, true);

        assert.equal(scoreLayer.context.fillRects[lightFillStart].fillStyle, "#fff");
        assert.equal(scoreLayer.context.lineSegments[lightRenderStart].strokeStyle, "#111827");
        assert.equal(scoreLayer.context.lineSegments[lightRenderStart + 2].strokeStyle, "#111827");
        assert.equal(scoreLayer.context.lineSegments[lightRenderStart + 3].strokeStyle, "#9ca3af");
        assert.equal(scoreLayer.context.ellipseStyles.at(-1), "#0369a1");
    } finally {
        await harness.dispose();
    }
});

// A fitted canvas ends within a pixel, and what is under the notation shows through there, above the line between the rows.
test("the staff's own paper is under the notation in light and dark mode", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const scene = createEditableScoreScene([{ x: 0, y: 0.2 }]);

    try {
        for (const [isLightMode, paper] of [[true, "#fff"], [false, "#030712"]]) {
            const start = canvas.context.fillRects.length;
            render(canvas, scene, false, false, undefined, isLightMode);

            assert.equal(canvas.context.fillRects[start].fillStyle, paper);
        }
    } finally {
        await harness.dispose();
    }
});

test("the paper covers a fitted canvas's last pixels, so nothing of the picture before shows there", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    canvas.clientHeight = 315.67;
    const start = canvas.context.fillRects.length;

    try {
        render(canvas, createEditableScoreScene([{ x: 0, y: 0.2 }]));

        assert.equal(canvas.height, 316);
        assert.deepEqual(canvas.context.fillRects[start].args, [0, 0, canvas.width, 316]);
    } finally {
        await harness.dispose();
    }
});

test("the columns restored behind a held note's tail have the same paper as the rest of the light staff", async () => {
    const harness = await createScoreCursorHarness(2);
    const canvas = harness.createCanvas({ style: {} });
    try {
        render(canvas, createHeldLiveNoteScene().scene, false, false, undefined, true);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const start = canvas.context.fillRects.length;
        harness.audioContext.currentTime = 2.04;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.fillRects[start].fillStyle, "#fff");
    } finally {
        await harness.dispose();
    }
});

test("score note hit testing selects the closest chord member", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const scene = createEditableScoreScene([
        { x: 0, y: 0.2, address: { measureIndex: 0, noteIndex: 0 } },
        { x: 0, y: -0.2, address: { measureIndex: 0, noteIndex: 1 } },
    ]);

    try {
        render(canvas, scene, false, false);

        assert.deepEqual(hitTestScoreNote(canvas, 320, 96), { measureIndex: 0, noteIndex: 0 });
        assert.deepEqual(hitTestScoreNote(canvas, 320, 144), { measureIndex: 0, noteIndex: 1 });
    } finally {
        await harness.dispose();
    }
});

test("score note hit testing returns null away from noteheads", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();

    try {
        render(
            canvas,
            createEditableScoreScene([
                { x: 0, y: 0, address: { measureIndex: 2, noteIndex: 3 } },
            ]),
            false,
            false);

        assert.equal(hitTestScoreNote(canvas, 40, 40), null);
    } finally {
        await harness.dispose();
    }
});

test("score note hit testing follows responsive canvas size", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    canvas.clientWidth = 320;
    canvas.clientHeight = 120;

    try {
        render(
            canvas,
            createEditableScoreScene([
                { x: 0.5, y: -0.5, address: { measureIndex: 4, noteIndex: 2 } },
            ]),
            false,
            false);

        assert.deepEqual(hitTestScoreNote(canvas, 231, 81), { measureIndex: 4, noteIndex: 2 });
    } finally {
        await harness.dispose();
    }
});

test("in full screen a row fills its room with the same picture, only larger or smaller", async () => {
    const address = { measureIndex: 4, noteIndex: 2 };
    const scene = createEditableScoreScene([{ x: 0.5, y: -0.5, address }]);
    // Rows are laid out for 216 to 304 px, so 456 px show a row of 304 px one and a half times as large.
    for (const [room, width, height] of [[456, 640 / 1.5, 304], [280, 640, 280], [108, 1280, 216]]) {
        const harness = await createScoreCursorHarness(20);
        const cursorElement = { style: {} };
        const canvas = harness.createCanvas(cursorElement);
        fillScreen(canvas, createSheet({ height: room }));
        try {
            await withWindow({ width: 960 }, () => {
                setGrandStaffVerticalFitScale(canvas, 1);
                render(canvas, scene, false, false);

                assert.equal(canvas.style.height, `${room}px`);
                assert.equal(canvas.parentElement.style.minHeight, `${room}px`, "A lower page leaves the row under it in place.");
                assert.deepEqual([canvas.width, canvas.height], [640, room], "Every pixel of the screen is drawn.");
                const [, , drawnWidth, drawnHeight] = canvas.context.drawImageArgs.at(-1);
                assertClose(drawnWidth, width, `width in ${room} px`);
                assertClose(drawnHeight, height, `height in ${room} px`);

                const zoom = room / height;
                const x = zoom * (18 + (0.75 * (width - 36)));
                const y = zoom * (18 + (0.75 * (height - 36)));
                assert.deepEqual(hitTestScoreNote(canvas, x, y), address);

                startScoreCursor(canvas, { ...repeatedCursor, segments: [], pausedBeats: 0, cursorY0: 1, cursorY1: -1 });
                const [, left, top] = cursorElement.style.transform.match(/^translate3d\(([\d.]+)px, ([\d.]+)px, 0\)$/).map(Number);
                const beatX = 18 + ((mapAbsoluteBeatToScoreX(0, 4, 0) + 1) / 2 * (width - 36));
                assertClose(left, (zoom * beatX) - 1, `cursor in ${room} px`);
                assertClose(top + (Number.parseFloat(cursorElement.style.height) / 2), room / 2, `cursor's middle in ${room} px`);
            });
        } finally {
            await harness.dispose();
        }
    }
});

// The height of the rows' pictures at a staff size, and whether the screen shows one row at a time.
async function fitTwoRows({ height, labelHeight, width, isLow, isSecondShown = true }, scales) {
    const harness = await createScoreCursorHarness(0);
    const canvases = [harness.createCanvas(), harness.createCanvas()];
    const sheet = createSheet({ height, labelHeight });
    fillScreen(canvases[0], sheet);
    fillScreen(canvases[1], sheet, isSecondShown);
    const result = {};
    try {
        await withWindow({ width, isLow }, () => {
            canvases.forEach(canvas => setGrandStaffVerticalFitScale(canvas, 1));
            for (const scale of scales) {
                setStaffScale(scale);
                assert.equal(canvases[0].parentElement.style.minHeight, canvases[0].style.height);
                assert.ok(!isSecondShown || canvases[1].style.height === canvases[0].style.height, "The rows are equally high.");
                result[scale] = [Number.parseFloat(canvases[0].style.height), sheet.attributes.has("data-one-row")];
            }
        });
    } finally {
        await harness.dispose();
    }
    return result;
}

test("in full screen both rows share the sheet, and rows above 100% that are too high for two show one at a time", async () => {
    // Two rows of a computer: 827 px less a line of 1 px and two labels of 24 px.
    assert.deepEqual(await fitTwoRows({ height: 827, labelHeight: 24, width: 1440 }, [0.5, 0.75, 1, 1.25, 1.5]),
        { 0.5: [194, false], 0.75: [291, false], 1: [389, false], 1.25: [486, true], 1.5: [583, true] });
    // Free play has no labels.
    assert.deepEqual(await fitTwoRows({ height: 827, width: 1440 }, [1]), { 1: [413, false] });
    // The width of an upright tablet limits the rows, so both have room to grow.
    assert.deepEqual(await fitTwoRows({ height: 968, labelHeight: 24, width: 768 }, [1, 1.25, 1.5]),
        { 1: [364, false], 1.25: [456, false], 1.5: [547, true] });
});

test("in full screen a low window shows one row, and two at half the size", async () => {
    const phoneOnItsSide = { width: 764, isLow: true };
    assert.deepEqual(await fitTwoRows({ ...phoneOnItsSide, height: 302, labelHeight: 24 }, [0.5, 0.75, 1, 1.5]),
        { 0.5: [126, false], 0.75: [208, true], 1: [278, true], 1.5: [278, true] });
    assert.deepEqual(await fitTwoRows({ ...phoneOnItsSide, height: 302 }, [0.5, 0.75]), { 0.5: [150, false], 0.75: [226, true] });
});

test("in full screen the rows make room for their labels, as when an exercise starts there", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvases = [harness.createCanvas(), harness.createCanvas()];
    const sheet = createSheet({ height: 827 });
    const scene = createEditableScoreScene([]);
    canvases.forEach(canvas => fillScreen(canvas, sheet));
    try {
        await withWindow({ width: 1440 }, () => {
            canvases.forEach(canvas => setGrandStaffVerticalFitScale(canvas, 1));
            for (const [labelHeight, height] of [[0, "413px"], [24, "389px"], [0, "413px"]]) {
                sheet.labelHeight = labelHeight;
                render(canvases[0], scene, false, false);
                assert.deepEqual(canvases.map(canvas => canvas.style.height), [height, height]);
            }
        });
    } finally {
        await harness.dispose();
    }
});

test("in full screen an exercise of one row has the whole sheet", async () => {
    assert.deepEqual(await fitTwoRows({ height: 827, labelHeight: 24, width: 1920, isSecondShown: false }, [0.5, 1, 1.25]),
        { 0.5: [401, false], 1: [803, false], 1.25: [803, false] });
});

test("in full screen every page of a score has one size, so that also its tallest page fits", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const page = verticalFitScale => ({ ...createEditableScoreScene([]), verticalFitScale });
    const sheet = createSheet({ height: 1485 });
    fillScreen(upperCanvas, sheet);
    fillScreen(lowerCanvas, sheet);
    try {
        await withWindow({ width: 2560 }, () => {
            setGrandStaffVerticalFitScale(upperCanvas, 1);
            setGrandStaffVerticalFitScale(lowerCanvas, 1);
            assert.equal(upperCanvas.style.height, "742px");

            // At a fit of 0.8 a row of 304 px grows to 371 px, which fills 742 px at twice its size.
            [1, 0.8, 1].forEach((fit, index) => prepareScorePage(upperCanvas, lowerCanvas, index, page(fit)));
            prepareScorePages(upperCanvas, lowerCanvas, 3, [1, 2], true);
            assert.equal(upperCanvas.style.height, "608px");
            assert.equal(lowerCanvas.style.height, "608px");
            const [tallLayer, nextLayer] = harness.scoreLayers.slice(-2);

            setGrandStaffVerticalFitScale(lowerCanvas, 0.8);
            assert.equal(lowerCanvas.style.height, "742px");
            render(lowerCanvas, 1, false, false, null, true);
            assert.equal(lowerCanvas.context.lastDrawImageSource, tallLayer, "The page is painted ahead at its size on the screen.");
            render(upperCanvas, 2, false, false, null, true);
            assert.equal(upperCanvas.context.lastDrawImageSource, nextLayer);
        });
    } finally {
        await harness.dispose();
    }
});

test("in full screen a note far from the staff makes both rows smaller alike", async () => {
    const harness = await createScoreCursorHarness(0);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const hiddenCanvas = harness.createCanvas();
    const sheet = createSheet({ height: 1485 });
    fillScreen(upperCanvas, sheet);
    fillScreen(lowerCanvas, sheet);
    fillScreen(hiddenCanvas, sheet, false);
    try {
        await withWindow({ width: 2560 }, () => {
            setGrandStaffVerticalFitScale(hiddenCanvas, 0.5);
            setGrandStaffVerticalFitScale(lowerCanvas, 1);
            setGrandStaffVerticalFitScale(upperCanvas, 0.8);
            assert.equal(upperCanvas.style.height, "742px");
            assert.equal(lowerCanvas.style.height, "608px");

            setGrandStaffVerticalFitScale(upperCanvas, 1);
            assert.equal(upperCanvas.style.height, "742px");
            assert.equal(lowerCanvas.style.height, "742px");
        });
    } finally {
        await harness.dispose();
    }
});

// Where two rows have no room, app.css shows only one in full screen: in free play, the one with the cursor.
test("a row tells whether it has the cursor", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas({ style: {} });
    fillScreen(canvas, createSheet({ height: 456 }));
    const { classList } = canvas.parentElement;
    try {
        render(canvas, createEditableScoreScene([]), false, false);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        assert.deepEqual([...classList.names], ["score-canvas-layer-played"]);

        stopLiveGrandStaffCursor(canvas);
        assert.deepEqual([...classList.names], []);
    } finally {
        await harness.dispose();
    }
});

test("a row goes back to its own height after full screen, and keeps its size while it is hidden", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    fillScreen(canvas, createSheet({ height: 456 }));
    try {
        await withWindow({ width: 960 }, () => {
            setGrandStaffVerticalFitScale(canvas, 0.8);
            assert.equal(canvas.style.height, "456px");

            canvas.parentElement.getBoundingClientRect = () => ({ width: 0 });
            setGrandStaffVerticalFitScale(canvas, 0.8);
            assert.equal(canvas.style.height, "456px");

            canvas.isFullScreen = false;
            canvas.getBoundingClientRect = () => ({ width: 640, height: Number.parseFloat(canvas.style.height) || 240 });
            fitRows();
            assert.equal(canvas.style.height, "291px");
            assert.equal(canvas.parentElement.style.minHeight, "", "The room of full screen is gone.");
            render(canvas, createEditableScoreScene([]), false, false);
            assert.deepEqual(canvas.context.drawImageArgs.at(-1).slice(2), [640, 291]);
        });
    } finally {
        await harness.dispose();
    }
});

// A row of the page, as high as its style says, or as app.css makes it.
async function withPageRow(cssHeight, action) {
    const harness = await createScoreCursorHarness(20);
    const cursorElement = { style: {} };
    const canvas = harness.createCanvas(cursorElement);
    canvas.parentElement = { style: { minHeight: "" }, classList: { toggle() { } } };
    canvas.getBoundingClientRect = () => ({ width: 640, height: Number.parseFloat(canvas.style.height) || cssHeight });
    try {
        await action({ harness, canvas, cursorElement });
    } finally {
        setStaffScale(1);
        await harness.dispose();
    }
}

test("the staff size scales a row of the page, its notes, its cursor and what a press hits", async () => {
    const address = { measureIndex: 4, noteIndex: 2 };
    const scene = createEditableScoreScene([{ x: 0.5, y: -0.5, address }]);
    // Half of 240 px is laid out as 216 px, the lowest row of the page, so that names and marks keep their room.
    for (const [scale, height, layoutHeight] of [[0.5, 120, 216], [0.75, 180, 216], [1, 240, 240], [1.25, 300, 300], [1.5, 360, 304]]) {
        await withPageRow(240, ({ canvas, cursorElement }) => {
            setGrandStaffVerticalFitScale(canvas, 1);
            setStaffScale(scale);
            render(canvas, scene, false, false);

            assert.equal(canvas.getBoundingClientRect().height, height, `${scale}`);
            assert.deepEqual([canvas.width, canvas.height], [640, height], "Every pixel of the screen is drawn.");
            const zoom = height / layoutHeight;
            const [, , drawnWidth, drawnHeight] = canvas.context.drawImageArgs.at(-1);
            assertClose(drawnWidth, 640 / zoom, `width at ${scale}`);
            assertClose(drawnHeight, layoutHeight, `height at ${scale}`);

            const [x, y] = [640 / zoom, layoutHeight].map(size => zoom * (18 + (0.75 * (size - 36))));
            assert.deepEqual(hitTestScoreNote(canvas, x, y), address);
            assert.deepEqual(hitTestScoreNote(canvas, x + 11.5, y), address, `A fingertip hits the note at ${scale}.`);

            startScoreCursor(canvas, { ...repeatedCursor, segments: [], pausedBeats: 0, cursorY0: 1, cursorY1: -1 });
            const [, left] = cursorElement.style.transform.match(/^translate3d\(([\d.]+)px/).map(Number);
            const beatX = 18 + ((mapAbsoluteBeatToScoreX(0, 4, 0) + 1) / 2 * ((640 / zoom) - 36));
            assertClose(left, (zoom * beatX) - 1, `cursor at ${scale}`);
        });
    }
});

test("the staff size scales the room for notes far from the staff and for the tallest page alike", async () => {
    await withPageRow(240, ({ canvas }) => {
        setGrandStaffVerticalFitScale(canvas, 0.8, 0.5);
        assert.deepEqual([canvas.style.height, canvas.parentElement.style.minHeight], ["291px", "444px"]);

        // 180 px are laid out as 216 px: (216 - 36) / 0.8 + 36 = 261 px, and 396 px for the tallest page.
        setStaffScale(0.75);
        assert.deepEqual([canvas.style.height, canvas.parentElement.style.minHeight], ["217px", "330px"]);

        setStaffScale(1);
        assert.deepEqual([canvas.style.height, canvas.parentElement.style.minHeight], ["291px", "444px"]);
    });
});

test("a small staff has lines of at least a pixel, or they would fade", async () => {
    const line = { kind: staffLineKind, x0: -1, y0: 0, x1: 1, y1: 0 };
    for (const [scale, devicePixelRatio, expected] of [[1, 1, 1], [0.5, 1, 1], [0.75, 1, 1], [0.5, 3, 3 * 120 / 216]]) {
        await withPageRow(240, ({ harness, canvas }) => {
            window.devicePixelRatio = devicePixelRatio;
            setStaffScale(scale);
            render(canvas, { ...createEditableScoreScene([]), lines: [line] }, false, false);
            const zoom = scale === 1 ? 1 : 240 * scale / 216;
            const { lineWidth } = harness.scoreLayers.at(-1).context.lineSegments[0];
            assertClose(lineWidth * zoom * devicePixelRatio, expected, `${scale} with ${devicePixelRatio} pixels to each`);
        });
    }
});

test("pages are painted ahead at the staff size", async () => {
    await withPageRow(240, ({ harness, canvas }) => {
        const page = verticalFitScale => ({ ...createEditableScoreScene([]), verticalFitScale });
        setGrandStaffVerticalFitScale(canvas, 1);
        setStaffScale(0.75);
        [1, 0.8].forEach((fit, index) => prepareScorePage(canvas, canvas, index, page(fit)));
        prepareScorePages(canvas, canvas, 2, [1], true);
        const layer = harness.scoreLayers.at(-1);

        setGrandStaffVerticalFitScale(canvas, 0.8);
        render(canvas, 1, false, false, null, true);
        assert.equal(canvas.context.lastDrawImageSource, layer);
    });
});

test("a row that does not show keeps a drawable size at every staff size", async () => {
    await withPageRow(0, ({ canvas }) => {
        setGrandStaffVerticalFitScale(canvas, 1);
        setStaffScale(0.5);
        canvas.getBoundingClientRect = () => ({ width: 640, height: 240 });
        render(canvas, createEditableScoreScene([]), false, false);
        assert.deepEqual(canvas.context.drawImageArgs.at(-1).slice(2), [640, 240]);
    });
});

test("selected score note draws an overlay ring", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const address = { measureIndex: 1, noteIndex: 2 };

    try {
        render(
            canvas,
            createEditableScoreScene([
                { x: 0, y: 0, address },
            ]),
            false,
            false,
            address);

        assert.equal(canvas.context.ellipseCalls.length, 1);
    } finally {
        await harness.dispose();
    }
});

test("score cursor exact boundary belongs only to incoming canvas", async () => {
    const harness = await createScoreCursorHarness(20);
    const outgoingCanvas = harness.createCanvas();
    const incomingCanvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        completionSeconds: 40,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 5,
    };

    try {
        startScoreCursor(outgoingCanvas, { ...cursor, firstVisibleMeasure: 0 });
        startScoreCursor(incomingCanvas, { ...cursor, firstVisibleMeasure: 5 });

        assert.equal(outgoingCanvas.context.lineSegments.length, 0);
        assert.equal(incomingCanvas.context.lineSegments.length, 1);
    } finally {
        await harness.dispose();
    }
});

test("a paused score cursor stays at its beat while the audio clock moves on", async () => {
    const harness = await createScoreCursorHarness(20);
    const canvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 10,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 5,
    };

    try {
        // The running cursor would be at beat 20, past this window and its completion time: not drawn.
        startScoreCursor(canvas, cursor);
        assert.equal(canvas.context.lineSegments.length, 0);

        startScoreCursor(canvas, { ...cursor, pausedBeats: 2 });
        assert.equal(canvas.context.lineSegments.length, 1);
        assert.equal(harness.animationFrames.length, 0);
    } finally {
        await harness.dispose();
    }
});

test("score cursor follows an implicit pickup into its following page", async () => {
    const harness = await createScoreCursorHarness(17);
    const canvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 5,
        completionSeconds: 40,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 5,
        measureStartBeats: [0, 1, 5, 9, 13, 17, 21, 25, 29, 33, 37],
    };

    try {
        startScoreCursor(canvas, cursor);

        assert.equal(canvas.context.lineSegments.length, 1);
    } finally {
        await harness.dispose();
    }
});

test("hold practice cursor stops at the next onset and stays visible while waiting", async () => {
    const harness = await createScoreCursorHarness(10);
    const cursorElement = { style: {} };
    const canvas = harness.createCanvas(cursorElement);
    const cursor = {
        ...repeatedCursor,
        segments: [],
        anchorSeconds: 9,
        completionSeconds: 11,
        practiceStartBeats: 1,
        practiceEndBeats: 2,
    };
    try {
        startScoreCursor(canvas, { ...cursor, pausedBeats: 1 });
        const start = cursorElement.style.transform;

        startScoreCursor(canvas, cursor);
        assert.equal(harness.animationFrames.length, 1);
        harness.audioContext.currentTime = 10.5;
        harness.animationFrames.shift().callback(500);
        assert.notEqual(cursorElement.style.transform, start);
        assert.equal(harness.animationFrames.length, 1);

        harness.audioContext.currentTime = 15;
        harness.animationFrames.shift().callback(5000);
        assert.equal(cursorElement.style.display, "block");
        assert.equal(harness.animationFrames.length, 0);
        const waiting = cursorElement.style.transform;

        render(canvas, createEditableScoreScene([]), false, false, undefined, false, undefined, repeatedCursor);
        assert.equal(harness.animationFrames.length, 1, "regular playback can animate after hold practice stops");

        startScoreCursor(canvas, { ...cursor, pausedBeats: 2 });
        assert.equal(cursorElement.style.transform, waiting);
        assert.notEqual(waiting, start);
    } finally {
        await harness.dispose();
    }
});

test("score cursor X reflects a non-default visibleMeasureCount", async () => {
    const harness = await createScoreCursorHarness(2);
    const defaultCanvas = harness.createCanvas();
    const narrowedCanvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 10,
        cursorY0: -0.5,
        cursorY1: 0.5,
    };

    try {
        startScoreCursor(defaultCanvas, { ...cursor, visibleMeasureCount: 5 });
        startScoreCursor(narrowedCanvas, { ...cursor, visibleMeasureCount: 2 });

        const defaultX = defaultCanvas.context.lineSegments.at(-1).x;
        const narrowedX = narrowedCanvas.context.lineSegments.at(-1).x;
        assert.notEqual(narrowedX, defaultX);
    } finally {
        await harness.dispose();
    }
});

test("score cursor follows the cached time axis between repeat sign insets", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 4,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 1,
        measureLayouts: [{
            measureIndex: 0,
            startBeat: 0,
            endBeat: 4,
            noteAreaStartX: -0.8,
            noteAreaEndX: 0.8,
            spacingAnchorBeats: [0, 4],
            spacingAnchorFractions: [0, 1],
        }],
    };

    try {
        startScoreCursor(canvas, cursor);

        assertClose(canvas.context.lineSegments.at(-1).x, mapXForTest(-0.4), "beat two");
    } finally {
        await harness.dispose();
    }
});

// A performance with repeats (ScorePerformance): measures 1-2, 1-2, then 3 and on, four beats each. Beat 8 of what is played
// is beat 0 of the notation again, and beat 16 goes on at beat 8.
const repeatedCursor = {
    anchorSeconds: 0,
    beatsPerMinute: 60,
    beatsPerMeasure: 4,
    firstVisibleMeasure: 0,
    completionSeconds: 40,
    cursorY0: -0.5,
    cursorY1: 0.5,
    visibleMeasureCount: 5,
    segments: [
        { playedStartBeat: 0, writtenStartBeat: 0 },
        { playedStartBeat: 8, writtenStartBeat: 0 },
    ],
};

async function drawScoreCursorXs(cursor, times) {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    try {
        return times.map(time => {
            harness.audioContext.currentTime = time;
            canvas.context.lineSegments.length = 0;
            startScoreCursor(canvas, cursor);
            return canvas.context.lineSegments.at(-1)?.x;
        });
    } finally {
        await harness.dispose();
    }
}

test("score cursor goes back with a repeat on the same page and carries on from there", async () => {
    const { segments, ...linearCursor } = repeatedCursor;
    const played = await drawScoreCursorXs(repeatedCursor, [0, 5.5, 7.75, 8, 9.25, 15.75, 16, 20.5]);
    const written = await drawScoreCursorXs(linearCursor, [0, 5.5, 7.75, 0, 1.25, 7.75, 8, 12.5]);

    // The same X reached through a repeat and directly can differ in the last bit of the float.
    assert.deepEqual(played.map(x => x.toFixed(9)), written.map(x => x.toFixed(9)));
    assert.ok(segments.length > 0 && played.every(Number.isFinite));
});

test("score cursor jumps over a skipped ending", async () => {
    const { segments, ...linearCursor } = repeatedCursor;
    const played = await drawScoreCursorXs({
        ...repeatedCursor,
        segments: [
            { playedStartBeat: 0, writtenStartBeat: 0 },
            { playedStartBeat: 8, writtenStartBeat: 0 },
            { playedStartBeat: 12, writtenStartBeat: 8 },
        ],
    }, [11.5, 12, 13]);

    assert.deepEqual(played, await drawScoreCursorXs(linearCursor, [3.5, 8, 9]));
    assert.ok(segments.length > 0);
});

test("score cursor of a score without repeats ignores an empty list of segments", async () => {
    const { segments, ...linearCursor } = repeatedCursor;
    const times = [-0.5, 0, 3, 8, 19.9, 20];

    assert.deepEqual(
        await drawScoreCursorXs({ ...linearCursor, segments: [] }, times),
        await drawScoreCursorXs(linearCursor, times));
    assert.ok(segments.length > 0);
});

test("score cursor waits at the first beat before playback starts and is gone after it completes", async () => {
    const [before, first, atCompletion, after] = await drawScoreCursorXs(
        { ...repeatedCursor, completionSeconds: 20 },
        [-0.5, 0, 20, 20.01]);

    assert.equal(before, first);
    assert.ok(Number.isFinite(atCompletion));
    assert.equal(after, undefined);
});

test("score cursor leaves the notation when the performance ends before it does", async () => {
    const xs = await drawScoreCursorXs({
        ...repeatedCursor,
        segments: [
            { playedStartBeat: 0, writtenStartBeat: 0 },
            { playedStartBeat: 20, writtenStartBeat: 0 },
            { playedStartBeat: 28, writtenStartBeat: 20 },
        ],
    }, [27.9, 28]);

    assert.ok(Number.isFinite(xs[0]));
    assert.equal(xs[1], undefined);
});

test("a jump back to the other row moves the cursor there and only there", async () => {
    // Measures 1-10 on two rows, then measures 1-5 again.
    const harness = await createScoreCursorHarness(39.9);
    const upperCanvas = harness.createCanvas();
    const lowerCanvas = harness.createCanvas();
    const cursor = {
        ...repeatedCursor,
        completionSeconds: 60,
        segments: [
            { playedStartBeat: 0, writtenStartBeat: 0 },
            { playedStartBeat: 40, writtenStartBeat: 0 },
        ],
    };
    const drawn = () => [upperCanvas, lowerCanvas].map(canvas => canvas.context.lineSegments.length);

    try {
        startScoreCursor(upperCanvas, { ...cursor, firstVisibleMeasure: 0 });
        startScoreCursor(lowerCanvas, { ...cursor, firstVisibleMeasure: 5 });
        assert.deepEqual(drawn(), [0, 1]);

        harness.audioContext.currentTime = 40;
        for (const canvas of [upperCanvas, lowerCanvas]) {
            canvas.context.lineSegments.length = 0;
        }
        startScoreCursor(upperCanvas, { ...cursor, firstVisibleMeasure: 0 });
        startScoreCursor(lowerCanvas, { ...cursor, firstVisibleMeasure: 5 });

        assert.deepEqual(drawn(), [1, 0]);
    } finally {
        await harness.dispose();
    }
});

test("both score rows use the same audio time during a frame at a row handoff", async () => {
    const harness = await createScoreCursorHarness(19.9);
    const upperCursor = { style: {} };
    const lowerCursor = { style: {} };
    const upperCanvas = harness.createCanvas(upperCursor);
    const lowerCanvas = harness.createCanvas(lowerCursor);
    const cursor = {
        ...repeatedCursor,
        completionSeconds: 60,
        segments: [
            { playedStartBeat: 0, writtenStartBeat: 0 },
            { playedStartBeat: 40, writtenStartBeat: 0 },
        ],
    };
    const visible = () => [upperCursor, lowerCursor].map(element => element.style.display === "block");

    try {
        startScoreCursor(upperCanvas, { ...cursor, firstVisibleMeasure: 0 });
        startScoreCursor(lowerCanvas, { ...cursor, firstVisibleMeasure: 5 });

        // The audio thread may advance while the browser is running callbacks for one display frame.
        harness.animationFrames.shift().callback(100);
        harness.audioContext.currentTime = 20;
        harness.animationFrames.shift().callback(100);
        assert.deepEqual(visible(), [true, false]);

        harness.animationFrames.shift().callback(117);
        harness.animationFrames.shift().callback(117);
        assert.deepEqual(visible(), [false, true]);

        harness.audioContext.currentTime = 39.9;
        harness.animationFrames.shift().callback(200);
        harness.audioContext.currentTime = 40;
        harness.animationFrames.shift().callback(200);
        assert.deepEqual(visible(), [false, true]);

        harness.animationFrames.shift().callback(217);
        harness.animationFrames.shift().callback(217);
        assert.deepEqual(visible(), [true, false]);
    } finally {
        await harness.dispose();
    }
});

function getCursorOverlayX(cursorOverlay) {
    return Number(/translate3d\(([-0-9.]+)px/.exec(cursorOverlay.style.transform)[1]);
}

const evenCursor = {
    anchorSeconds: 0,
    beatsPerMinute: 60,
    beatsPerMeasure: 4,
    firstVisibleMeasure: 0,
    completionSeconds: 20,
    cursorY0: -0.5,
    cursorY1: 0.5,
    visibleMeasureCount: 5,
};

test("the score cursor moves evenly while the audio clock advances a block at a time", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const frameMilliseconds = 1000 / 60;
    // Firefox moves currentTime on once per audio block: here every 10 ms, while frames come every 16.7 ms.
    const blockSeconds = 0.01;

    try {
        startScoreCursor(canvas, evenCursor);
        const positions = [];
        let audioSeconds;
        for (let frame = 0; frame < 12; frame++) {
            audioSeconds = 1 + (frame * frameMilliseconds / 1000);
            harness.audioContext.currentTime = Math.floor(audioSeconds / blockSeconds) * blockSeconds;
            harness.animationFrames.shift().callback(5000 + (frame * frameMilliseconds));
            positions.push(getCursorOverlayX(cursorOverlay));
        }

        const steps = positions.slice(1).map((x, index) => x - positions[index]);
        assert.ok(steps.every(step => step > 0));
        assert.ok(Math.max(...steps) - Math.min(...steps) < 0.01, `uneven steps: ${steps.join(", ")}`);

        // The last frame stands where the unrounded clock puts the cursor.
        harness.audioContext.currentTime = audioSeconds;
        startScoreCursor(canvas, { ...evenCursor });
        assert.ok(Math.abs(getCursorOverlayX(cursorOverlay) - positions.at(-1)) < 0.01);
    } finally {
        await harness.dispose();
    }
});

test("the score cursor follows an audio clock that falls behind the frames", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);

    try {
        startScoreCursor(canvas, evenCursor);
        for (let frame = 0; frame < 5; frame++) {
            harness.audioContext.currentTime = 1 + (frame * 0.016);
            harness.animationFrames.shift().callback(9000 + (frame * 16));
        }

        // An audio glitch: the output stalled, so the audio clock is now 0.3 s behind where the frames would put it.
        harness.audioContext.currentTime = 1.08 - 0.3;
        harness.animationFrames.shift().callback(9080);
        const afterGlitch = getCursorOverlayX(cursorOverlay);

        startScoreCursor(canvas, { ...evenCursor });
        assert.ok(Math.abs(getCursorOverlayX(cursorOverlay) - afterGlitch) < 0.01);
    } finally {
        await harness.dispose();
    }
});

test("a replacement score scene draws with its new cursor in the same update", async () => {
    const harness = await createScoreCursorHarness(20);
    const cursorElement = { style: {} };
    const canvas = harness.createCanvas(cursorElement);
    const cursor = {
        ...repeatedCursor,
        firstVisibleMeasure: 5,
        segments: [],
    };

    try {
        startScoreCursor(canvas, { ...cursor, firstVisibleMeasure: 0 });
        assert.equal(cursorElement.style.display, "none");
        const previousDraws = canvas.context.drawImageCalls;

        render(canvas, createEditableScoreScene([]), false, false, null, false, null, cursor);
        assert.equal(canvas.context.drawImageCalls, previousDraws);

        harness.animationFrames.shift().callback();
        assert.equal(cursorElement.style.display, "block");
        assert.equal(canvas.context.drawImageCalls, previousDraws + 1);
    } finally {
        await harness.dispose();
    }
});

test("a paused score cursor stands at its beat of the pass it paused in", async () => {
    const { segments, ...linearCursor } = repeatedCursor;

    assert.deepEqual(
        await drawScoreCursorXs({ ...repeatedCursor, pausedBeats: 9.5 }, [100]),
        await drawScoreCursorXs(linearCursor, [1.5]));
    assert.ok(segments.length > 0);
});

test("the playback highlight follows a repeat back to the notes it plays again", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const highlightedAt = time => {
        harness.audioContext.currentTime = time;
        canvas.context.ellipseCalls.length = 0;
        startScoreCursor(canvas, repeatedCursor);
        return canvas.context.ellipseCalls.length;
    };

    try {
        render(canvas, createEditableScoreScene([
            { x: 0, y: 0, scoreOnsetBeats: 1, scoreEndBeats: 2, isActive: false, isFilled: true },
        ]), false, false);

        assert.deepEqual([1, 2, 8.5, 9, 9.9, 10, 17].map(highlightedAt), [1, 0, 0, 1, 1, 0, 0]);
    } finally {
        await harness.dispose();
    }
});

test("score cursor animates without analysis panels and stops at completion or removal", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 2,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 5,
    };

    try {
        startScoreCursor(canvas, cursor);
        assert.equal(harness.animationFrames.length, 1);

        harness.audioContext.currentTime = 3;
        harness.animationFrames.shift().callback();
        assert.equal(harness.animationFrames.length, 0);

        harness.audioContext.currentTime = 1;
        startScoreCursor(canvas, cursor);
        assert.equal(harness.animationFrames.length, 1);
        const scheduledFrame = harness.animationFrames[0].id;

        stopScoreCursor(canvas);

        assert.deepEqual(harness.cancelledFrames, [scheduledFrame]);
    } finally {
        await harness.dispose();
    }
});

test("score cursor animation moves the overlay without repainting the canvas", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 4,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 1,
    };

    try {
        startScoreCursor(canvas, cursor);
        const drawImageCalls = canvas.context.drawImageCalls;

        harness.audioContext.currentTime = 1.25;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.drawImageCalls, drawImageCalls);
        assert.equal(cursorOverlay.style.display, "block");
        // The staff spans 69 to 171 px; the cursor reaches 8 px past it at both ends.
        assert.equal(cursorOverlay.style.height, "118px");
        assert.match(cursorOverlay.style.transform, /^translate3d\(.*px, 61px, 0\)$/);
        assert.ok(Math.abs(Number.parseFloat(cursorOverlay.style.transform.slice(12)) - 255.9575) < 1e-9);

        stopScoreCursor(canvas);

        assert.equal(cursorOverlay.style.display, "none");
    } finally {
        await harness.dispose();
    }
});

test("a cursor line drawn on the canvas reaches 8 px past the outer staff lines it spans", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [{ x0: 0, y0: -0.5, x1: 0, y1: 0.5, kind: cursorLineKind }],
        glyphs: [],
        notes: [],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    const cursor = context.lineSegments.find(segment => segment.strokeStyle === "#fb7185");
    assert.deepEqual([Math.min(cursor.y, cursor.y1), Math.max(cursor.y, cursor.y1)], [61, 179]);
});

test("live feedback samples the clock on the next frame and never waits on a hidden tab", async () => {
    const harness = await createScoreCursorHarness(1);
    try {
        const pending = nextLiveFrameTime();
        harness.audioContext.currentTime = 1.02;
        harness.animationFrames.shift().callback();
        assert.equal(await pending, 1.02);

        document.hidden = true;
        const hidden = nextLiveFrameTime();
        assert.equal(harness.animationFrames.length, 0);
        assert.equal(await hidden, 1.02);
    } finally {
        await harness.dispose();
    }
});

test("live feedback lets the frame with the pressed piano key be painted before the staff is drawn", async () => {
    const harness = await createScoreCursorHarness(1);
    try {
        let time;
        const pending = nextLiveFrameTime(true).then(value => { time = value; });
        harness.animationFrames.shift().callback();
        await Promise.resolve();
        await Promise.resolve();
        assert.equal(time, undefined, "Work in the frame itself would hold the key's paint back.");

        await pending;
        assert.equal(time, 1);

        document.hidden = true;
        assert.equal(await nextLiveFrameTime(true), 1);
        assert.equal(harness.animationFrames.length, 0);
    } finally {
        await harness.dispose();
    }
});

test("live grand-staff cursor moves the overlay without repainting the canvas", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const cursor = {
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        cursorY0: -0.5,
        cursorY1: 0.5,
        anchorSeconds: 0,
    };

    try {
        render(canvas, createEditableScoreScene([]), false, false);
        startLiveGrandStaffCursor(canvas, cursor);
        const drawImageCalls = canvas.context.drawImageCalls;

        harness.audioContext.currentTime = 1.25;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.drawImageCalls, drawImageCalls);
        assert.equal(cursorOverlay.style.display, "block");
        assert.equal(cursorOverlay.style.height, "118px");
        assert.match(cursorOverlay.style.transform, /^translate3d\(.*px, 61px, 0\)$/);
        assert.ok(Math.abs(Number.parseFloat(cursorOverlay.style.transform.slice(12)) - 127.6075) < 1e-9);

        harness.audioContext.currentTime = 20;
        harness.animationFrames.shift().callback();

        assert.equal(cursorOverlay.style.display, "none");

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("a live cursor stands on the first beat until the first key, then moves from there", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const waiting = { ...liveCursorAtSixtyBpm, anchorSeconds: null };
    const getCursorX = () => Number.parseFloat(cursorOverlay.style.transform.slice(12));
    // The line is 2 px wide, centred on its beat.
    const getBeatX = beat => mapSceneXToPixels(mapAbsoluteBeatToScoreX(beat, 4, 0)) - 1;

    try {
        render(canvas, createEditableScoreScene([]), false, false);
        startLiveGrandStaffCursor(canvas, waiting);
        for (const audioTime of [1.25, 7, 95]) {
            harness.audioContext.currentTime = audioTime;
            harness.animationFrames.shift().callback();
            assert.equal(cursorOverlay.style.display, "block");
            assertClose(getCursorX(), getBeatX(0));
        }

        startLiveGrandStaffCursor(canvas, { ...waiting, anchorSeconds: 95 });
        assertClose(getCursorX(), getBeatX(0));
        harness.audioContext.currentTime = 97.5;
        harness.animationFrames.shift().callback();
        assertClose(getCursorX(), getBeatX(2.5));

        startLiveGrandStaffCursor(canvas, waiting);
        assertClose(getCursorX(), getBeatX(0));
    } finally {
        await harness.dispose();
    }
});

test("the resting live cursor covers the barline it stands on", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);

    try {
        render(canvas, createEditableScoreScene([]), false, false);
        startLiveGrandStaffCursor(canvas, { ...liveCursorAtSixtyBpm, anchorSeconds: null });

        const barlineX = mapSceneXToPixels(mapAbsoluteBeatToScoreX(0, 4, 0));
        assertClose(Number.parseFloat(cursorOverlay.style.transform.slice(12)) + 1, barlineX);
    } finally {
        await harness.dispose();
    }
});

test("starting or repositioning a live cursor does not repaint an unchanged staff", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const cursor = {
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        cursorY0: -0.5,
        cursorY1: 0.5,
    };
    try {
        render(canvas, createEditableScoreScene([]), false, false);
        const draws = canvas.context.drawImageCalls;

        startLiveGrandStaffCursor(canvas, cursor);
        startLiveGrandStaffCursor(canvas, { ...cursor, firstVisibleMeasure: 1 });

        assert.equal(canvas.context.drawImageCalls, draws);
        assert.equal(harness.animationFrames.length, 1);
    } finally {
        await harness.dispose();
    }
});

// A live grand-staff note still being held carries `durationGrowthLimitX` instead of a `durationEndX`: its tail is
// grown here, every frame, from the same audio clock that moves the cursor (see Piano.razor's live render state).
function createHeldLiveNoteScene({ startBeat = 1, y = 0.2, isActive = true } = {}) {
    const x = mapAbsoluteBeatToScoreX(startBeat, 4, 0);
    return {
        x,
        scene: createEditableScoreScene([
            {
                label: "C4",
                x,
                y,
                isActive,
                isFilled: true,
                stemDirection: 0,
                flagCount: 0,
                durationEndX: null,
                // The end of the note's measure (beats 0-4).
                durationGrowthLimitX: mapAbsoluteBeatToScoreX(4, 4, 0),
            },
        ]),
    };
}

const liveCursorAtSixtyBpm = {
    beatsPerMinute: 60,
    beatsPerMeasure: 4,
    firstVisibleMeasure: 0,
    cursorY0: -0.5,
    cursorY1: 0.5,
    anchorSeconds: 0,
};

// Canvas width 640 and height 240 (FakeCanvas defaults) with the 18 px side padding of mapX.
const mapSceneXToPixels = value => 18 + ((value + 1) / 2) * (640 - 36);

function liveTails(context) {
    return context.fillRects.filter(rect => rect.args[3] === 2)
        .map(({ args: [x, y, width, height], fillStyle }) => ({ x, x1: x + width, y: y + height / 2, height, fillStyle }));
}

test("a held live note's tail grows to the audio clock without redrawing the staff layer", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    const { x, scene } = createHeldLiveNoteScene();

    try {
        render(canvas, scene, false, false);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const scoreLayer = harness.scoreLayers.at(-1).context;
        const layerSegments = scoreLayer.lineSegments.length;
        const mainTails = liveTails(canvas.context).length;

        harness.audioContext.currentTime = 2.5;
        harness.animationFrames.shift().callback();

        const tails = liveTails(canvas.context).slice(mainTails);
        assert.equal(tails.length, 1);
        assert.ok(Math.abs(tails[0].x - mapSceneXToPixels(x)) < 1e-9, "the tail starts at the note head");
        assert.ok(
            Math.abs(tails[0].x1 - mapSceneXToPixels(mapAbsoluteBeatToScoreX(2.5, 4, 0))) < 1e-9,
            "the tail ends where the cursor is");
        assert.ok(Math.abs(tails[0].y - (120 - 0.2 * 102)) < 1e-9);
        assert.equal(tails[0].fillStyle, "#22d3ee");
        assert.equal(tails[0].height, 2);
        assert.equal(scoreLayer.lineSegments.length, layerSegments, "the staff layer is not redrawn");

        harness.audioContext.currentTime = 3.5;
        harness.animationFrames.shift().callback();

        const grown = liveTails(canvas.context).at(-1);
        assert.ok(Math.abs(grown.x1 - mapSceneXToPixels(mapAbsoluteBeatToScoreX(3.5, 4, 0))) < 1e-9);
        assert.equal(scoreLayer.lineSegments.length, layerSegments, "the staff layer is still not redrawn");

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("a held chord repaints only the columns passed by the live cursor, including a clock correction", async () => {
    const harness = await createScoreCursorHarness(2);
    window.devicePixelRatio = 1.5;
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene();
    scene.notes.push({ ...scene.notes[0], y: -0.2 });
    try {
        render(canvas, scene);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const context = canvas.context;
        const fills = context.fillRects.length;
        const tails = liveTails(context).length;
        for (const time of [2.04, 2.01]) {
            harness.audioContext.currentTime = time;
            harness.animationFrames.shift().callback();
        }

        assert.equal(liveTails(context).length, tails + 4);
        const strips = context.fillRects.slice(fills).filter(rect => rect.args[3] === canvas.clientHeight);
        assert.equal(strips.length, 2);
        for (const { args: [left, , width] } of strips) {
            assert.ok(width > 0 && width < 3, `repainted ${width} of 640 pixels`);
            assert.equal(left * window.devicePixelRatio, Math.floor(left * window.devicePixelRatio));
        }
        assert.ok(context.clipCalls >= 2);
    } finally {
        await harness.dispose();
    }
});

test("a live tail frame visits only ledger lines intersecting the changed strip", async () => {
    const harness = await createScoreCursorHarness(2);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene();
    for (let index = 0; index < 500; index++) {
        const x = mapAbsoluteBeatToScoreX(5 + index / 40, 4, 0);
        scene.lines.push({ kind: ledgerLineKind, x0: x - 0.01, x1: x + 0.01, y0: 0.2, y1: 0.2 });
    }
    const nearX = mapAbsoluteBeatToScoreX(2, 4, 0);
    scene.lines.push({ kind: ledgerLineKind, x0: nearX - 0.01, x1: nearX + 0.01, y0: 0.2, y1: 0.2 });
    try {
        render(canvas, scene);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const before = canvas.context.lineSegments.length;
        harness.audioContext.currentTime = 2.04;
        harness.animationFrames.shift().callback();
        assert.equal(canvas.context.lineSegments.length - before, 1);
    } finally {
        await harness.dispose();
    }
});

test("the live cursor and trailing edge move together between audio blocks", async () => {
    const harness = await createScoreCursorHarness(1);
    const cursor = { style: {} };
    const canvas = harness.createCanvas(cursor);
    try {
        render(canvas, createHeldLiveNoteScene({ startBeat: 0 }).scene);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        harness.animationFrames.shift().callback(1000);
        harness.animationFrames.shift().callback(1016);
        const expected = mapSceneXToPixels(mapAbsoluteBeatToScoreX(1.016, 4, 0));
        assert.ok(Math.abs(liveTails(canvas.context).at(-1).x1 - expected) < 1e-6);
        assert.ok(Math.abs(getCursorOverlayX(cursor) + 1 - expected) < 1e-6);
    } finally {
        await harness.dispose();
    }
});

test("a held live note's tail stops at the end of its measure until the scene is rebuilt", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene();

    try {
        render(canvas, scene, false, false);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);

        harness.audioContext.currentTime = 4.4;
        harness.animationFrames.shift().callback();

        const tail = liveTails(canvas.context).at(-1);
        assert.ok(Math.abs(tail.x1 - mapSceneXToPixels(mapAbsoluteBeatToScoreX(4, 4, 0))) < 1e-9);

        const draws = canvas.context.drawImageCalls;
        harness.audioContext.currentTime = 4.5;
        harness.animationFrames.shift().callback();
        assert.equal(canvas.context.drawImageCalls, draws, "the capped trail needs no redraw");

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("a held live note has no tail before the clock reaches its head", async () => {
    const harness = await createScoreCursorHarness(0.5);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene({ startBeat: 1 });

    try {
        render(canvas, scene, false, false);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const mainTails = liveTails(canvas.context).length;

        harness.animationFrames.shift().callback();

        assert.equal(liveTails(canvas.context).length, mainTails);

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("a live note that is no longer held gets no growing tail", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene({ isActive: false });
    scene.notes[0].durationGrowthLimitX = null;

    try {
        render(canvas, scene, false, false);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const drawImageCalls = canvas.context.drawImageCalls;
        const mainTails = liveTails(canvas.context).length;

        harness.audioContext.currentTime = 3;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.drawImageCalls, drawImageCalls, "a frame without a growing tail repaints nothing");
        assert.equal(liveTails(canvas.context).length, mainTails);

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("a held live note's tail follows the clock only while the live cursor runs", async () => {
    const harness = await createScoreCursorHarness(2.5);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene();

    try {
        const mainTails = liveTails(canvas.context).length;
        render(canvas, scene, false, false);

        assert.equal(liveTails(canvas.context).length, mainTails, "no cursor, no clock to grow the tail from");

        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);
        const withCursorTails = liveTails(canvas.context).length;

        assert.equal(withCursorTails, mainTails + 1, "the tail appears as soon as the cursor starts");

        stopLiveGrandStaffCursor(canvas);

        assert.equal(liveTails(canvas.context).length, withCursorTails, "the tail goes with the cursor");
    } finally {
        await harness.dispose();
    }
});

test("a held live note's tail is drawn in the light-mode active color", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    const { scene } = createHeldLiveNoteScene();

    try {
        render(canvas, scene, false, false, undefined, true);
        startLiveGrandStaffCursor(canvas, liveCursorAtSixtyBpm);

        harness.audioContext.currentTime = 2;
        harness.animationFrames.shift().callback();

        assert.equal(liveTails(canvas.context).at(-1).fillStyle, "#0369a1");

        stopLiveGrandStaffCursor(canvas);
    } finally {
        await harness.dispose();
    }
});

test("score cursor animation repaints when the playback highlight changes", async () => {
    const harness = await createScoreCursorHarness(0.5);
    const cursorOverlay = { style: {} };
    const canvas = harness.createCanvas(cursorOverlay);
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 4,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 1,
    };

    try {
        render(canvas, createEditableScoreScene([
            { x: 0, y: 0, scoreOnsetBeats: 1, scoreEndBeats: 2, isActive: false, isFilled: true },
        ]), false, false);
        startScoreCursor(canvas, cursor);
        const drawImageCalls = canvas.context.drawImageCalls;

        harness.audioContext.currentTime = 1;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.drawImageCalls, drawImageCalls + 1);
    } finally {
        await harness.dispose();
    }
});

test("the waveform updates while an unchanged score highlight stays on the canvas", async () => {
    const harness = await createScoreCursorHarness(1.25);
    const waveform = new FakeCanvas();
    const canvas = harness.createCanvas({ style: {} }, waveform);
    let onsetReads = 0;
    try {
        render(canvas, createEditableScoreScene([
            {
                x: 0, y: 0, isFilled: true, scoreEndBeats: 2,
                get scoreOnsetBeats() {
                    onsetReads++;
                    return 1;
                },
            },
        ]), true, false);
        startScoreCursor(canvas, {
            anchorSeconds: 0, beatsPerMinute: 60, beatsPerMeasure: 4, firstVisibleMeasure: 0,
            completionSeconds: 4, cursorY0: -0.5, cursorY1: 0.5, visibleMeasureCount: 1,
        });
        const draws = canvas.context.drawImageCalls;
        const waveformStrokes = waveform.context.strokeCalls;
        const reads = onsetReads;

        harness.audioContext.currentTime = 1.5;
        harness.animationFrames.shift().callback();

        assert.ok(waveform.context.strokeCalls > waveformStrokes);
        assert.equal(canvas.context.drawImageCalls, draws);
        assert.equal(onsetReads, reads);

        harness.audioContext.currentTime = 2;
        harness.animationFrames.shift().callback();
        assert.equal(canvas.context.drawImageCalls, draws + 1, "the highlight ends at its boundary");
    } finally {
        await harness.dispose();
    }
});

test("score playback highlights a chord only inside its half-open beat interval", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const noteX = mapScoreNotationBeatToX(1, 4, 0);
    const note = {
        y: 0.2,
        scoreOnsetBeats: 1,
        scoreEndBeats: 2,
        isActive: false,
        isFilled: true,
        label: "C4",
    };

    try {
        render(canvas, {
            kind: 0,
            lines: [
                { x0: -0.8, y0: 0.3, x1: 0.8, y1: 0.3, kind: 0 },
                { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            ],
            glyphs: [],
            notes: [
                { ...note, x: noteX },
                { ...note, x: noteX, y: 0.1, label: "E4" },
            ],
            beams: [],
            shouldClipNotesAtClefs: false,
        });
        startScoreCursor(canvas, {
            anchorSeconds: 0,
            beatsPerMinute: 60,
            beatsPerMeasure: 4,
            firstVisibleMeasure: 0,
            completionSeconds: 5,
            cursorY0: -0.5,
            cursorY1: 0.5,
            visibleMeasureCount: 5,
        });

        assert.equal(canvas.context.ellipseCalls.length, 2);
        assert.equal(canvas.context.fillStyle, "#a78bfa");
        assert.equal(canvas.context.ellipseCalls[0][0], canvas.context.lineSegments.at(-1).x);

        canvas.context.ellipseCalls.length = 0;
        harness.audioContext.currentTime = 2;
        harness.animationFrames.shift().callback();

        assert.equal(canvas.context.ellipseCalls.length, 0);
    } finally {
        await harness.dispose();
    }
});

// A playing note's length bar is lit by a tint blended over the static layer: multiply darkens a light-mode bar and
// screen lightens a dark-mode one, so the lines and notes painted over the bar keep their own ink.
const lengthBarScene = (bars, notes = [{ scoreOnsetBeats: 1, scoreEndBeats: 2 }]) => ({
    kind: 0,
    lines: [],
    glyphs: [],
    notes: notes.map((note, index) => ({
        x: mapScoreNotationBeatToX(note.scoreOnsetBeats, 4, 0),
        y: 0.2 - (index * 0.1),
        isActive: false,
        isFilled: true,
        ...note,
    })),
    lengthBars: bars.map((bar, index) => ({
        x0: -0.6 + (index * 0.05),
        x1: -0.56 + (index * 0.05),
        y: 0.2,
        hasStart: true,
        hasEnd: true,
        usesAlternateFill: false,
        scoreOnsetBeats: 1,
        scoreEndBeats: 2,
        ...bar,
    })),
    beams: [],
    shouldClipNotesAtClefs: false,
});

const playingCursor = {
    anchorSeconds: 0,
    beatsPerMinute: 60,
    beatsPerMeasure: 4,
    firstVisibleMeasure: 0,
    completionSeconds: 5,
    cursorY0: -0.5,
    cursorY1: 0.5,
    visibleMeasureCount: 5,
};

for (const [mode, isLightMode, operation, frames, tints] of [
    ["dark", false, "screen", ["#d07d86", "#c38b4e"], ["#61151f", "#552100"]],
    ["light", true, "multiply", ["#9e505a", "#935e1d"], ["#ea9caa", "#dbac59"]],
]) {
    test(`${mode} score playback lights a note's length bar only while the note plays`, async () => {
        const harness = await createScoreCursorHarness(1);
        const canvas = harness.createCanvas();

        try {
            render(canvas, lengthBarScene(
                [
                    { pitchClass: 0 },
                    { pitchClass: 2, y: 0.1, scoreOnsetBeats: 2, scoreEndBeats: 3 },
                ],
                [{ scoreOnsetBeats: 1, scoreEndBeats: 2 }, { scoreOnsetBeats: 2, scoreEndBeats: 3 }]),
            false, false, undefined, isLightMode);
            startScoreCursor(canvas, playingCursor);
            // A lit bar covers its static frame and start mark, as one path so the blend lands once where they overlap.
            const staticRects = harness.scoreLayers.flatMap(layer => layer.context.fillRects);
            const outline = frame => staticRects.filter(rect => rect.fillStyle === frame).map(rect => rect.args);
            // The cursor has not reached either bar, so no part of them is filled yet.
            const lit = () => canvas.context.fillCalls
                .filter(call => call.compositeOperation === operation && call.rects.length > 0)
                .map(call => [call.fillStyle, call.rects]);

            assert.deepEqual(lit(), [[tints[0], outline(frames[0])]]);
            assert.notEqual(canvas.context.globalCompositeOperation, operation);

            canvas.context.fillCalls.length = 0;
            harness.audioContext.currentTime = 2;
            harness.animationFrames.shift().callback();
            assert.deepEqual(lit(), [[tints[1], outline(frames[1])]]);

            canvas.context.fillCalls.length = 0;
            harness.audioContext.currentTime = 3;
            harness.animationFrames.shift().callback();
            assert.deepEqual(lit(), []);
        } finally {
            await harness.dispose();
        }
    });
}

// One measure across the row: beat 1 stands at 224.87 px, beat 1.25 at 256.96, beat 1.5 at 289.04 and beat 2 at 353.21.
const oneMeasureCursor = { ...playingCursor, visibleMeasureCount: 1 };
const oneMeasureBar = { pitchClass: 0, x0: mapScoreNotationBeatToX(1, 4, 0, 1), x1: mapScoreNotationBeatToX(2, 4, 0, 1) };

for (const [mode, isLightMode, operation] of [["dark", false, "color-dodge"], ["light", true, "multiply"]]) {
    test(`${mode} score playback fills a playing note's length bar up to the cursor`, async () => {
        const harness = await createScoreCursorHarness(1.5);
        const canvas = harness.createCanvas({ style: {} });

        try {
            render(canvas, lengthBarScene([
                oneMeasureBar,
                { ...oneMeasureBar, pitchClass: 2, y: 0.1, scoreOnsetBeats: 2, scoreEndBeats: 3 },
            ]), false, false, undefined, isLightMode);
            startScoreCursor(canvas, oneMeasureCursor);

            // Only the playing bar, from its start mark to the cursor, in a tint of its own after the bar was lit.
            const [lit, elapsed] = canvas.context.fillCalls
                .filter(call => call.compositeOperation !== undefined && call.compositeOperation !== "source-over")
                .filter(call => call.rects.length > 0);
            assert.equal(elapsed.compositeOperation, operation);
            assert.notEqual(elapsed.fillStyle, lit.fillStyle);
            assert.equal(elapsed.rects.length, 2, "the bar and its start mark");
            for (const [index, [x, y, width, height]] of elapsed.rects.entries()) {
                const [litX, litY, litWidth, litHeight] = lit.rects[index];
                assert.deepEqual([x, y, height], [litX, litY, litHeight]);
                assertClose(x + width, Math.min(litX + litWidth, 289), "the fill ends at the cursor");
            }
            assert.notEqual(canvas.context.globalCompositeOperation, operation);
        } finally {
            await harness.dispose();
        }
    });
}

// A frame's copies onto the score canvas: the whole static layer for a full redraw, or [x, y, width, height] of a part.
const takeRepaints = canvas => canvas.context.drawImageArgs.splice(0)
    .map(args => args.length === 8 ? args.slice(4) : "everything");

test("a frame copies only the columns the cursor passed onto a playing note's length bar", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    const frameAt = time => {
        harness.audioContext.currentTime = time;
        harness.animationFrames.shift().callback();
        return takeRepaints(canvas);
    };

    try {
        // The bars are centered on 99.6 px, with an 11 px staff space. Their 14.3 px start marks take rows 92 to 107.
        render(canvas, lengthBarScene([
            oneMeasureBar,
            { ...oneMeasureBar, x0: oneMeasureBar.x1, x1: mapScoreNotationBeatToX(3, 4, 0, 1), scoreOnsetBeats: 2, scoreEndBeats: 3 },
        ], [{ scoreOnsetBeats: 1, scoreEndBeats: 2 }, { scoreOnsetBeats: 2, scoreEndBeats: 3 }]), false, false);
        startScoreCursor(canvas, oneMeasureCursor);
        takeRepaints(canvas);

        assert.deepEqual(frameAt(1.25), [[225, 92, 257 - 225, 15]]);
        assert.deepEqual(frameAt(1.5), [[257, 92, 289 - 257, 15]]);
        assert.deepEqual(frameAt(1.501), [], "the cursor has not reached another column");
        assert.deepEqual(frameAt(2), ["everything"], "another note plays");
        assert.deepEqual(frameAt(2.25), [[353, 92, 385 - 353, 15]]);
    } finally {
        await harness.dispose();
    }
});

test("a playing note's length bar lights up but stays unfilled while the learner has not chosen note lengths", async () => {
    const harness = await createScoreCursorHarness(1.5);
    const canvas = harness.createCanvas({ style: {} });

    try {
        render(canvas, lengthBarScene([oneMeasureBar]), false, false);
        startScoreCursor(canvas, { ...oneMeasureCursor, fillsLengthBars: false });

        const blends = canvas.context.fillCalls.map(call => call.compositeOperation);
        assert.ok(blends.includes("screen"), "the bar lights up");
        assert.ok(!blends.includes("color-dodge"), "the bar is not filled");
        takeRepaints(canvas);

        harness.audioContext.currentTime = 1.75;
        harness.animationFrames.shift().callback();
        assert.deepEqual(takeRepaints(canvas), []);

        startScoreCursor(canvas, { ...oneMeasureCursor, fillsLengthBars: true });
        assert.ok(canvas.context.fillCalls.some(call => call.compositeOperation === "color-dodge"), "turned on mid-run");
    } finally {
        await harness.dispose();
    }
});

test("a repeat that plays the same note again empties its length bar and fills it from the start", async () => {
    const harness = await createScoreCursorHarness(3.5);
    const canvas = harness.createCanvas({ style: {} });
    const elapsedWidths = () => canvas.context.fillCalls.splice(0)
        .filter(call => call.compositeOperation === "color-dodge")
        .map(call => Math.round(call.rects[0][2]));

    try {
        const wholeNote = { scoreOnsetBeats: 0, scoreEndBeats: 4 };
        render(canvas, lengthBarScene([
            { ...wholeNote, pitchClass: 0, x0: mapScoreNotationBeatToX(0, 4, 0, 1), x1: 0.96 },
        ], [wholeNote]), false, false);
        startScoreCursor(canvas, {
            ...oneMeasureCursor,
            completionSeconds: 8,
            segments: [{ playedStartBeat: 0, writtenStartBeat: 0 }, { playedStartBeat: 4, writtenStartBeat: 0 }],
        });
        assert.deepEqual(elapsedWidths(), [449]);
        takeRepaints(canvas);

        harness.audioContext.currentTime = 4.5;
        harness.animationFrames.shift().callback();

        assert.deepEqual(takeRepaints(canvas), ["everything"]);
        assert.deepEqual(elapsedWidths(), [64]);
    } finally {
        await harness.dispose();
    }
});

test("a held press's length bar in the next measure stays empty until the cursor reaches it", async () => {
    const harness = await createScoreCursorHarness(3.5);
    const canvas = harness.createCanvas({ style: {} });
    const tiedPress = { pitchClass: 0, scoreOnsetBeats: 3, scoreEndBeats: 6 };
    const twoMeasureX = beat => mapScoreNotationBeatToX(beat, 4, 0, 2);

    try {
        render(canvas, lengthBarScene([
            { ...tiedPress, x0: twoMeasureX(3), x1: twoMeasureX(4), hasEnd: false },
            { ...tiedPress, x0: twoMeasureX(4), x1: twoMeasureX(6), hasStart: false },
        ], [tiedPress]), false, false);
        startScoreCursor(canvas, { ...oneMeasureCursor, completionSeconds: 8, visibleMeasureCount: 2 });

        const elapsed = canvas.context.fillCalls.filter(call => call.compositeOperation === "color-dodge");
        assert.equal(elapsed.length, 1);
        assert.equal(elapsed[0].rects.length, 2, "the first measure's bar and its start mark");
        takeRepaints(canvas);

        // Beat 3.5 stands at 321.13 px and beat 4.5 at 385.31.
        harness.audioContext.currentTime = 4.5;
        harness.animationFrames.shift().callback();
        const [[x, , width]] = takeRepaints(canvas);
        assert.deepEqual([x, width], [321, 385 - 321]);
    } finally {
        await harness.dispose();
    }
});

// An exercise that waits for the learner has no cursor: each key fills its own bar from its press, on the audio clock.
const pressedBar = { ...oneMeasureBar, y: 0.2 };
const pressedFill = { lengthBarIndex: 0, startSeconds: 10, endSeconds: 11, releasedSeconds: null };
const pressOverlay = (...lengthBarFills) => ({ notes: [], ledgerLines: [], playedBars: [], lengthBarFills });

async function createPressHarness(bars, isLightMode = false) {
    const harness = await createScoreCursorHarness(10);
    const canvas = harness.createCanvas({ style: {} });
    render(canvas, lengthBarScene(bars), false, false, undefined, isLightMode);
    takeRepaints(canvas);
    return {
        harness,
        canvas,
        frameAt(time) {
            harness.audioContext.currentTime = time;
            harness.animationFrames.shift().callback();
            return takeRepaints(canvas);
        },
        // The tints blended on the canvas itself: [operation, right edge of the bar's frame].
        takeTints: () => canvas.context.fillCalls.splice(0)
            .filter(call => call.compositeOperation !== undefined && call.compositeOperation !== "source-over")
            .map(call => [call.compositeOperation, Math.round(call.rects[0][0] + call.rects[0][2])]),
    };
}

for (const [mode, isLightMode, lights, fills] of [
    ["dark", false, "screen", "color-dodge"],
    ["light", true, "multiply", "multiply"],
]) {
    test(`${mode} length bar lights up and fills from its key press, a few copied columns a frame, until it is full`, async () => {
        const { harness, canvas, frameAt, takeTints } = await createPressHarness([pressedBar], isLightMode);

        try {
            updateScoreOverlay(canvas, pressOverlay(pressedFill));

            // The frame takes rows 93 to 106, its taller start mark rows 92 to 107.
            assert.deepEqual(frameAt(10), ["everything", [224, 93, 1, 13], [224, 92, 1, 15]], "the press");
            assert.deepEqual(takeTints(), [[lights, 354]], "the whole bar is lit");
            const layer = harness.scoreLayers.at(-1).context;
            assert.equal(layer.fillCalls.at(-1).compositeOperation, fills);

            assert.deepEqual(frameAt(10.25), [[225, 93, 257 - 225, 13], [225, 92, 1, 15]]);
            assert.deepEqual(frameAt(10.5), [[257, 93, 289 - 257, 13]]);
            assert.deepEqual(frameAt(10.501), [], "the fill has not reached another column");
            assert.deepEqual(frameAt(11.3), [[289, 93, 354 - 289, 13]], "held on past its end");
            assert.deepEqual(takeTints(), [], "a frame blends nothing on the canvas");
            assert.equal(harness.animationFrames.length, 0, "a full bar needs no more frames");
        } finally {
            await harness.dispose();
        }
    });
}

for (const [mode, isLightMode, blend] of [["dark", false, "screen"], ["light", true, "multiply"]]) {
    test(`${mode} length bar of a released key shows only how long it was held, until the next key`, async () => {
        const { harness, canvas, frameAt, takeTints } = await createPressHarness([pressedBar], isLightMode);

        try {
            updateScoreOverlay(canvas, pressOverlay({ ...pressedFill, releasedSeconds: 10.5 }));

            assert.deepEqual(frameAt(10.6), ["everything"]);
            assert.deepEqual(takeTints(), [[blend, 289]], "the rest of the bar is not lit");
            assert.equal(harness.animationFrames.length, 0, "nothing moves once the key is up");

            updateScoreOverlay(canvas, pressOverlay());
            assert.deepEqual(frameAt(10.8), ["everything"], "the next key empties it");
            assert.deepEqual(takeTints(), []);
        } finally {
            await harness.dispose();
        }
    });

    test(`${mode} length bar of a released key shows the held part clearly and keeps the colors of the verdicts`, async () => {
        const bars = Array.from({ length: 24 }, (_, index) => ({ pitchClass: index % 12, usesAlternateFill: index >= 12 }));
        const { harness, canvas, frameAt } = await createPressHarness(bars, isLightMode);

        try {
            updateScoreOverlay(canvas, pressOverlay({ ...pressedFill, releasedSeconds: 10.5 }));
            frameAt(10.6);
            const tint = canvas.context.fillCalls.find(call => call.compositeOperation === blend);
            const hold = color => hexToLinearRgb(blendHex(tint.compositeOperation, tint.fillStyle, color));
            const restingFills = harness.scoreLayers.flatMap(layer => layer.context.fillRects)
                .filter((_, index, rects) => rects[index - 1]?.args[2] === 1.5)
                .map(rect => rect.fillStyle);

            assert.equal(restingFills.length, 24);
            for (const resting of restingFills) {
                assert.ok(oklabDistance(hexToLinearRgb(resting), hold(resting)) >= 0.11, `${resting} barely changes`);
            }
            const [correct, tooShort] = isLightMode ? ["#007650", "#816500"] : ["#5ed99e", "#f2d76c"];
            assert.ok(oklabDistance(hold(correct), hold(tooShort)) >= 0.1);
        } finally {
            await harness.dispose();
        }
    });
}

test("the keys of a chord fill their length bars each from its own press", async () => {
    const { harness, canvas, frameAt } = await createPressHarness([pressedBar, { ...pressedBar, pitchClass: 4, y: -0.2 }]);
    const frames = repaints => repaints.filter(([, , , height]) => height === 13).map(([x, y, width]) => [y, x, x + width]);

    try {
        updateScoreOverlay(canvas, pressOverlay(
            pressedFill,
            { ...pressedFill, lengthBarIndex: 1, startSeconds: 10.25, endSeconds: 11.25 }));
        frameAt(10.25);

        assert.deepEqual(frames(frameAt(10.5)), [[93, 257, 289], [134, 225, 257]]);
        // The second key comes up, so its bar stands still. The redraw fills the first one from its start.
        updateScoreOverlay(canvas, pressOverlay(
            pressedFill,
            { ...pressedFill, lengthBarIndex: 1, startSeconds: 10.25, endSeconds: 11.25, releasedSeconds: 10.5 }));
        assert.deepEqual(frames(frameAt(10.75).slice(1)), [[93, 224, 321]]);
        assert.deepEqual(frames(frameAt(11)), [[93, 321, 354]]);
    } finally {
        await harness.dispose();
    }
});

test("a tied press's length bar in the next measure fills after the first one is full", async () => {
    const twoMeasureX = beat => mapScoreNotationBeatToX(beat, 4, 0, 2);
    const { harness, canvas, frameAt } = await createPressHarness([
        { pitchClass: 0, x0: twoMeasureX(3), x1: twoMeasureX(4), hasEnd: false },
        { pitchClass: 0, x0: twoMeasureX(4), x1: twoMeasureX(6), hasStart: false },
    ]);

    try {
        updateScoreOverlay(canvas, pressOverlay(
            pressedFill,
            { lengthBarIndex: 1, startSeconds: 11, endSeconds: 13, releasedSeconds: null }));
        assert.deepEqual(frameAt(10.5).slice(1).map(([x, , width]) => x + width), [321, 290], "only the first bar");

        // The barline stands at 353.22 px and beat 4.5 at 385.31.
        assert.deepEqual(frameAt(11.5).map(([x, , width]) => [x, x + width]), [[321, 354], [353, 385]]);
    } finally {
        await harness.dispose();
    }
});

// Notes on a lit bar keep 3:1. The "Playing now" head on its own lit bar is allowed less: the cursor runs through it and
// its bar is lit, so it is marked three ways. Where the cursor has passed, the bar goes further the same way.
for (const [mode, isLightMode, inks] of [
    ["dark", false, { "Other score note": ["#e2e8f0", 3], "Playing now": ["#a78bfa", 1.9] }],
    ["light", true, { "Other score note": ["#111827", 3], "Playing now": ["#6c3faf", 1.9] }],
]) {
    test(`${mode} lit length bars are more colorful, keep their hue and leave the notes on them readable`, async () => {
        const harness = await createScoreCursorHarness(1);
        const canvas = harness.createCanvas();
        const bars = Array.from({ length: 24 }, (_, index) => ({ pitchClass: index % 12, usesAlternateFill: index >= 12 }));

        try {
            render(canvas, lengthBarScene(bars), false, false, undefined, isLightMode);
            startScoreCursor(canvas, playingCursor);
            const blended = canvas.context.fillCalls.filter(call => call.compositeOperation !== undefined);
            assert.equal(blended.length, 25);
            const lit = blended.slice(0, 24);
            const operation = lit[0].compositeOperation;
            const elapsedTint = blended[24];
            // Each static bar is its frame, its 1.5 px start mark and then its fill.
            const staticFills = harness.scoreLayers.flatMap(layer => layer.context.fillRects)
                .filter((_, index, rects) => rects[index - 1]?.args[2] === 1.5)
                .map(rect => rect.fillStyle);

            assert.equal(staticFills.length, 24);
            for (let index = 0; index < 24; index++) {
                const resting = staticFills[index];
                const playing = blendHex(operation, lit[index].fillStyle, resting);
                const [restingLightness, restingChroma, restingHue] = toOklch(hexToLinearRgb(resting));
                const [playingLightness, playingChroma, playingHue] = toOklch(hexToLinearRgb(playing));
                const where = `${mode} bar ${index}: ${resting} -> ${playing}`;

                // A clear change, away from the canvas (darker on light mode's white, lighter on dark mode's near-black),
                // a little more colorful and in the same hue. Screen can only lighten, so dark bars gain less color.
                assert.ok(oklabDistance(hexToLinearRgb(resting), hexToLinearRgb(playing)) >= 0.09, `${where} barely changes`);
                assert.ok(isLightMode ? playingLightness <= restingLightness - 0.08 : playingLightness >= restingLightness + 0.08,
                    `${where} does not stand out more from the canvas`);
                assert.ok(playingChroma >= restingChroma + 0.02, `${where} is not more colorful`);
                assert.ok(Math.abs(((playingHue - restingHue + 540) % 360) - 180) < 15, `${where} changes hue`);

                // The elapsed tint lies over the finished frame, so it changes the notes on the bar as well.
                const elapse = color => blendHex(elapsedTint.compositeOperation, elapsedTint.fillStyle, color);
                const elapsed = elapse(playing);
                const [elapsedLightness, , elapsedHue] = toOklch(hexToLinearRgb(elapsed));
                assert.ok(isLightMode ? elapsedLightness <= playingLightness - 0.08 : elapsedLightness >= playingLightness + 0.08,
                    `${where} -> ${elapsed} does not show where the cursor has passed`);
                assert.ok(Math.abs(((elapsedHue - playingHue + 540) % 360) - 180) < 15, `${where} -> ${elapsed} changes hue`);
                for (const [meaning, [ink, minimum]] of Object.entries(inks)) {
                    assert.ok(contrastRatio(ink, playing) >= minimum, `${where}: ${meaning} ${ink} is below ${minimum}:1`);
                    assert.ok(contrastRatio(elapse(ink), elapsed) >= minimum - 0.05,
                        `${where} -> ${elapsed}: ${meaning} ${ink} is below ${minimum}:1`);
                }
            }
        } finally {
            await harness.dispose();
        }
    });
}

function withCanvasMocks(callback, { width = 640, height = 240, onCreateElement } = {}) {
    const originalWindow = globalThis.window;
    const originalDocument = globalThis.document;
    const originalResizeObserver = globalThis.ResizeObserver;
    const originalRequestAnimationFrame = globalThis.requestAnimationFrame;
    const originalCancelAnimationFrame = globalThis.cancelAnimationFrame;
    const createdCanvases = [];
    const resizeCallbacks = [];
    const observers = [];

    globalThis.window = { devicePixelRatio: 1 };
    globalThis.document = {
        createElement(tagName) {
            onCreateElement?.(tagName);
            const createdCanvas = new FakeCanvas();
            createdCanvas.clientWidth = width;
            createdCanvas.clientHeight = height;
            createdCanvases.push(createdCanvas);
            return createdCanvas;
        },
    };
    globalThis.ResizeObserver = class {
        observed = [];
        isDisconnected = false;

        constructor(resizeCallback) {
            resizeCallbacks.push(resizeCallback);
            observers.push(this);
        }

        observe(element) {
            this.observed.push(element);
        }

        disconnect() {
            this.isDisconnected = true;
        }
    };
    globalThis.requestAnimationFrame = () => 1;
    globalThis.cancelAnimationFrame = () => { };

    try {
        return callback({ createdCanvases, resizeCallbacks, observers });
    } finally {
        globalThis.window = originalWindow;
        globalThis.document = originalDocument;
        globalThis.ResizeObserver = originalResizeObserver;
        globalThis.requestAnimationFrame = originalRequestAnimationFrame;
        globalThis.cancelAnimationFrame = originalCancelAnimationFrame;
    }
}

function renderGrandStaffScene(
    scene, width = 640, height = 240, metricsByText = undefined, isLightMode = false, showBeatLines = true) {
    return withCanvasMocks(({ createdCanvases }) => {
        const canvas = new FakeCanvas();
        canvas.clientWidth = width;
        canvas.clientHeight = height;
        try {
            initialize(canvas, new FakeCanvas(), new FakeCanvas(), { spectrumVisibleBinCount: 32 });
            if (metricsByText) {
                createdCanvases[0].context.metricsByText = metricsByText;
            }
            render(canvas, scene, false, false, undefined, isLightMode, undefined, undefined, showBeatLines);
            return createdCanvases[0].context;
        } finally {
            dispose(canvas);
        }
    }, { width, height });
}

for (const width of [320, 640, 1400]) {
    test(`grand-staff brace outline fits the staff height with a fixed gap at width ${width}`, () => {
        const context = renderGrandStaffScene({
            kind: 0,
            lines: [{ x0: -0.92, y0: 0.5, x1: -0.92, y1: -0.5, kind: braceLineKind }],
            glyphs: [],
            notes: [],
            shouldClipNotesAtClefs: false,
        }, width, 240);

        assert.equal(context.fillTextCalls.length, 0, "the brace is a filled outline, not a font glyph");
        assert.equal(context.fillCalls.length, 1);
        assert.equal(context.fillCalls[0].fillStyle, "#94a3b8");
        const xs = context.lineSegments.flatMap(segment => [segment.x, segment.x1]);
        const ys = context.lineSegments.flatMap(segment => [segment.y, segment.y1]);
        const inkTop = Math.min(...ys);
        const inkBottom = Math.max(...ys);
        const inkLeft = Math.min(...xs);
        const inkRight = Math.max(...xs);
        const staffX = 18 + 0.04 * (width - 36);

        assert.ok(Math.abs(inkTop - 69) < 0.001, "brace starts at the top staff line");
        assert.ok(Math.abs(inkBottom - 171) < 0.001, "brace ends at the bottom staff line");
        assert.ok(Math.abs(staffX - inkRight - 5) < 0.001, "brace stays five pixels from the staff");
        assert.ok(Math.abs((inkRight - inkLeft) - ((inkBottom - inkTop) * grandStaffBraceAspect)) < 0.001, "brace keeps the reference proportions");
    });
}

test("final barline draws its thick line as heavy as a repeat sign's", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [{ x0: 0.8, y0: 0.5, x1: 0.8, y1: -0.5, kind: finalBarlineKind }],
        glyphs: [],
        notes: [],
        shouldClipNotesAtClefs: false,
    });

    // A scene without staff lines has the 11 px default staff space.
    assert.equal(context.lineSegments.length, 1);
    assertClose(context.lineSegments[0].lineWidth, 0.6 * 11, "thick line");
});

// A repeat sign on the 928 x 240 score canvas, where a staff space is 7.5276 px and one scene-X unit is 446 px. The scene's
// staff lines are the app's own: five per staff, one staff space (0.0738 scene units) apart.
const signStaffSpace = 0.0738 * 102;
const signBassBottomY = -0.6;
const signTrebleBottomY = 0.479;
const signPixelX = x => 18 + ((x + 1) * 446);
const signPixelY = y => 240 - 18 - ((y + 1) * 102);

function repeatSignScene(kind, x, { scale = 1, offset = 0, notes = [], glyphs = [] } = {}) {
    const fit = y => (scale * y) + offset;
    const staffLines = [signBassBottomY, signTrebleBottomY].flatMap(bottomY =>
        [0, 1, 2, 3, 4].map(index => fit(bottomY + (index * 0.0738))));
    return {
        kind: 0,
        lines: [
            ...staffLines.map(y => ({ x0: -0.92, y0: y, x1: 0.96, y1: y, kind: 0 })),
            { x0: x, y0: staffLines[0], x1: x, y1: staffLines[9], kind },
        ],
        glyphs,
        notes,
        beams: [],
        shouldClipNotesAtClefs: false,
    };
}

// The vertical lines and the dots of the one repeat sign in a rendered scene, from left to right.
function drawnRepeatSign(context) {
    const lines = context.lineSegments
        .filter(segment => segment.x === segment.x1)
        .map(segment => ({
            left: segment.x - (segment.lineWidth / 2),
            right: segment.x + (segment.lineWidth / 2),
            width: segment.lineWidth,
            top: Math.min(segment.y, segment.y1),
            bottom: Math.max(segment.y, segment.y1),
            color: segment.strokeStyle,
        }))
        .sort((first, second) => first.left - second.left);
    const dots = context.arcCalls
        .map(([x, y, radius]) => ({ x, y, radius, left: x - radius, right: x + radius }))
        .sort((first, second) => first.x - second.x || first.y - second.y);
    const ink = [...lines, ...dots];
    return {
        lines,
        dots,
        left: Math.min(...ink.map(item => item.left)),
        right: Math.max(...ink.map(item => item.right)),
    };
}

const assertClose = (actual, expected, message) =>
    assert.ok(Math.abs(actual - expected) < 1e-6, `${message}: expected ${expected}, got ${actual}`);

test("a forward repeat sign draws a heavy line, a thin line and two dots on each staff, centred on its boundary", () => {
    const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, 0.1), 928));

    assert.equal(sign.lines.length, 2);
    const [heavy, thin] = sign.lines;
    assertClose(heavy.width, 0.6 * signStaffSpace, "heavy line");
    assertClose(thin.left - heavy.right, 0.45 * signStaffSpace, "gap between the lines");
    // 0.13 staff space would be 0.98 px; the thin line is never thinner than a pixel.
    assertClose(thin.width, 1, "thin line");
    for (const line of sign.lines) {
        assertClose(line.top, signPixelY(signTrebleBottomY + (4 * 0.0738)), "a line starts at the top treble line");
        assertClose(line.bottom, signPixelY(signBassBottomY), "a line ends at the bottom bass line");
        assert.equal(line.color, "#64748b");
    }

    assert.equal(sign.dots.length, 4);
    for (const dot of sign.dots) {
        assertClose(dot.x - thin.right, 0.57 * signStaffSpace, "thin line to dot centre");
        // 0.2 staff space would be 1.5 px; a dot is never smaller than a dotted note's.
        assertClose(dot.radius, 2, "dot radius");
    }

    // The two spaces next to the middle line of each staff, treble first (its rows are higher on the canvas).
    const rows = sign.dots.map(dot => dot.y);
    [signTrebleBottomY + (2.5 * 0.0738), signTrebleBottomY + (1.5 * 0.0738), signBassBottomY + (2.5 * 0.0738), signBassBottomY + (1.5 * 0.0738)]
        .forEach((y, index) => assertClose(rows[index], signPixelY(y), `dot row ${index}`));
    assertClose((sign.left + sign.right) / 2, signPixelX(0.1), "the sign's centre");
});

test("a score beat line within 3 px of a repeat sign is left out, so it never reads as part of the sign", () => {
    // The sign at 0.1 reaches 0.0176 scene units (7.85 px) to each side on this canvas, as far as a measure's axis stops.
    const reach = 0.0176;
    const pixel = 1 / 446;
    const scene = repeatSignScene(repeatForwardLineKind, 0.1);
    const beatXs = [0.1 - reach, 0.1 + reach, 0.1 + reach + (2.5 * pixel), 0.1 + reach + (4 * pixel), 0.3];
    scene.lines.push(...beatXs.map(x => ({ x0: x, y0: -0.5, x1: x, y1: 0.5, kind: beatLineKind })));

    const drawn = renderGrandStaffScene(scene, 928).lineSegments
        .filter(segment => segment.strokeStyle === "#334155")
        .map(segment => segment.x);

    assert.equal(drawn.length, 2);
    assertClose(drawn[0], signPixelX(beatXs[3]), "the line 4 px from the sign");
    assertClose(drawn[1], signPixelX(beatXs[4]), "the line far from the sign");
});

for (const [staff, shouldClipNotesAtClefs] of [["score", false], ["live", true]]) {
    test(`a ${staff} staff leaves its beat lines out when they are turned off, and keeps its barlines`, () => {
        const scene = {
            kind: 0,
            lines: [
                { x0: 0, y0: -0.5, x1: 0, y1: 0.5, kind: beatLineKind },
                { x0: 0.5, y0: -0.5, x1: 0.5, y1: 0.5, kind: barlineKind },
            ],
            glyphs: [],
            notes: [],
            shouldClipNotesAtClefs,
        };
        const beatLineSegments = showBeatLines => renderGrandStaffScene(scene, 640, 240, undefined, false, showBeatLines)
            .lineSegments.filter(segment => segment.strokeStyle === "#334155").length;
        const barlineSegments = showBeatLines => renderGrandStaffScene(scene, 640, 240, undefined, false, showBeatLines)
            .lineSegments.filter(segment => segment.strokeStyle === "#64748b").length;

        assert.equal(beatLineSegments(true), 1);
        assert.equal(beatLineSegments(false), 0);
        assert.equal(barlineSegments(false), 1);
    });
}

test("a repeat sign's lines and dots keep their proportions on a taller canvas", () => {
    // 304 px: 134 px per scene unit, so a staff space is 9.8892 px.
    const staffSpace = 0.0738 * 134;
    const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, 0.1), 1810, 304));
    const [heavy, thin] = sign.lines;

    assertClose(heavy.width, 0.6 * staffSpace, "heavy line");
    assertClose(thin.left - heavy.right, 0.45 * staffSpace, "gap between the lines");
    assertClose(sign.dots[0].x - thin.right, 0.57 * staffSpace, "thin line to dot centre");
    assertClose(sign.dots[0].radius, 2, "dot radius");
});

test("a repeat sign's thin line and dots grow with the staff once they are thick enough to see", () => {
    // 500 px: 232 px per scene unit, so a staff space is 17.12 px.
    const staffSpace = 0.0738 * 232;
    const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, 0.1), 1810, 500));

    assertClose(sign.lines[1].width, 0.13 * staffSpace, "thin line");
    assertClose(sign.dots[0].radius, 0.2 * staffSpace, "dot radius");
});

test("a backward repeat sign mirrors a forward one", () => {
    const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatBackwardLineKind, 0.1), 928));

    const [thin, heavy] = sign.lines;
    assertClose(heavy.width, 0.6 * signStaffSpace, "heavy line");
    assertClose(heavy.left - thin.right, 0.45 * signStaffSpace, "gap between the lines");
    assert.equal(sign.dots.length, 4);
    sign.dots.forEach(dot => assertClose(thin.left - dot.x, 0.57 * signStaffSpace, "dot centre to thin line"));
    assertClose((sign.left + sign.right) / 2, signPixelX(0.1), "the sign's centre");
});

test("a sign that ends one section and starts the next has dots and a thin line on both sides of one heavy line", () => {
    const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatBothLineKind, 0.1), 928));

    assert.equal(sign.lines.length, 3);
    const [firstThin, heavy, secondThin] = sign.lines;
    assertClose(heavy.width, 0.6 * signStaffSpace, "heavy line");
    assertClose((heavy.left + heavy.right) / 2, signPixelX(0.1), "heavy line's centre");
    assertClose(heavy.left - firstThin.right, 0.45 * signStaffSpace, "left gap");
    assertClose(secondThin.left - heavy.right, 0.45 * signStaffSpace, "right gap");
    assert.equal(sign.dots.length, 8);
    sign.dots.slice(0, 4).forEach(dot => assertClose(firstThin.left - dot.x, 0.57 * signStaffSpace, "left dots"));
    sign.dots.slice(4).forEach(dot => assertClose(dot.x - secondThin.right, 0.57 * signStaffSpace, "right dots"));
});

test("a repeat sign that opens a row starts at the opening barline, clear of the time signature before it", () => {
    // A row's opening barline is at GrandStaffLayout.ScoreX0, a float that arrives as -0.7400000095367432.
    for (const x of [-0.74, -0.7400000095367432]) {
        const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, x), 928));

        assertClose(sign.left, signPixelX(x), `the left edge of the sign at ${x}`);
    }
});

test("a repeat sign at the staff's end stays inside it", () => {
    for (const kind of [repeatBackwardLineKind, repeatBothLineKind]) {
        const sign = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(kind, 0.96), 928));

        assertClose(sign.right, signPixelX(0.96), "the sign's right edge");
    }
});

// The scene's end of a score: a plain barline on the last measure's end and the final barline marked at the same X.
function finalBarlineScene(x) {
    const scene = repeatSignScene(barlineKind, x);
    const thin = scene.lines.at(-1);
    return { ...scene, lines: [...scene.lines, { ...thin, kind: finalBarlineKind }] };
}

const drawnStaffLines = context => context.lineSegments.filter(segment => segment.y === segment.y1);

for (const [width, height, staffSpace] of [[928, 240, signStaffSpace], [1810, 304, 0.0738 * 134]]) {
    test(`a final barline's thick line stands as far clear of its thin line as a repeat sign's lines on a ${height} px canvas`, () => {
        const pixelX = x => 18 + ((x + 1) / 2 * (width - 36));
        const { lines } = drawnRepeatSign(renderGrandStaffScene(finalBarlineScene(0.5), width, height));

        assert.equal(lines.length, 2);
        const [thin, thick] = lines;
        assertClose((thin.left + thin.right) / 2, pixelX(0.5), "the thin line on the measure's end");
        assertClose(thin.width, engravedLineWidth(staffSpace), "thin line");
        assertClose(thick.width, 0.6 * staffSpace, "thick line, as heavy as a repeat sign's");
        assertClose(thick.left - thin.right, 0.45 * staffSpace, "gap between the lines");
    });
}

test("a final barline at the staff's end runs the staff on to its thick line", () => {
    const context = renderGrandStaffScene(finalBarlineScene(0.96), 928);
    const thick = drawnRepeatSign(context).lines[1];

    const staffRows = Map.groupBy(drawnStaffLines(context), segment => segment.y);
    assert.equal(staffRows.size, 10);
    for (const [y, segments] of staffRows) {
        assertClose(Math.max(...segments.map(segment => segment.x1)), thick.right, `the staff line at ${y}`);
    }
});

// A stem-down note's accidental as the scene places it: 0.019 plus 0.005 scene-X left of its head, measured on a
// 916 x 240 canvas (440 px per scene-X unit, 7.5276 px per staff space).
const accidentalOffset = 0.024;
const accidentalOffsetInStaffSpaces = (accidentalOffset * 440) / (0.0738 * 102);

function accidentalScene(noteX, { note = {} } = {}) {
    const y = signTrebleBottomY + (2 * 0.0738);
    return {
        ...repeatSignScene(barlineKind, 0.9),
        notes: [{ x: noteX, y, isActive: false, isFilled: true, hasStem: false, flagCount: 0, label: "G#4", ...note }],
        glyphs: [{
            kind: accidentalGlyphKind,
            text: "♯",
            x: noteX - accidentalOffset,
            y,
            height: 2.6 * 0.0738,
            noteX,
            anchorX: noteX,
        }],
    };
}

// The engraved signs of a rendered scene, in the order they are drawn: which sign, and its ink box in pixels.
function drawnSigns(context) {
    return context.filledPolygonCalls.flatMap(({ contours, fillStyle, outlineWidth }) => {
        const points = contours.flat();
        const [xs, ys] = [points.map(point => point.x), points.map(point => point.y)];
        const left = Math.min(...xs);
        // A 6 and a 9 have as many points; where the first one is tells them apart.
        const firstPointX = (xs[0] - left) / (Math.max(...xs) - left);
        const text = Object.keys(grandStaffSigns).find(key =>
            grandStaffSigns[key].contours.length === contours.length &&
            grandStaffSigns[key].contours.every((contour, index) => contour.length === contours[index].length * 2) &&
            Math.abs((grandStaffSigns[key].contours[0][0] / grandStaffSigns[key].width) - firstPointX) < 1e-6);
        return text === undefined ? [] : [{
            text,
            left,
            right: Math.max(...xs),
            top: Math.min(...ys),
            bottom: Math.max(...ys),
            fillStyle,
            outlineWidth,
        }];
    });
}

const assertAccidentalX = (context, expected) => {
    const sign = drawnSigns(context).find(({ text }) => text === "♯");
    const x = (sign.left + sign.right) / 2;
    assert.ok(Math.abs(x - expected) < 0.01, `the sign's centre: expected ${expected}, got ${x}`);
};

test("an accidental stands where the scene put it on the 916 x 240 canvas its offset was measured on", () => {
    const context = renderGrandStaffScene(accidentalScene(0.1), 916, 240);

    assertAccidentalX(context, 18 + ((0.1 - accidentalOffset + 1) / 2 * 880));
});

test("an accidental stands as many staff spaces left of its head on a wider canvas", () => {
    const context = renderGrandStaffScene(accidentalScene(0.1), 1810, 304);

    const headX = 18 + ((0.1 + 1) / 2 * 1774);
    assertAccidentalX(context, headX - (accidentalOffsetInStaffSpaces * 0.0738 * 134));
});

test("an accidental keeps its distance on a narrower canvas too, where nothing is in its way", () => {
    const context = renderGrandStaffScene(accidentalScene(0.1), 640, 240);

    // Where the scene puts it is 2.6 px closer there, which is on the head.
    const headX = 18 + ((0.1 + 1) / 2 * 604);
    assertAccidentalX(context, headX - (accidentalOffsetInStaffSpaces * signStaffSpace));
});

// How far apart the ink of a head and a sharp is, in staff spaces, and how far the sharp is from what stands before it.
function drawnAccidentalGaps(scene, width, { headX, beforeRight }) {
    const context = renderGrandStaffScene(scene, width, 240);
    const [sign] = drawnSigns(context).filter(({ text }) => text === "♯");
    const pixelX = x => 18 + ((x + 1) / 2 * (width - 36));
    return {
        head: ((pixelX(headX) - sign.right) / signStaffSpace) - 0.6,
        before: (sign.left - beforeRight(pixelX)) / signStaffSpace,
        height: (sign.bottom - sign.top) / signStaffSpace,
    };
}

// A note `distance` scene-X before an F sharp, at the sharp's height.
function accidentalAfterNoteScene(distance, before = {}) {
    const scene = accidentalScene(0.1);
    return { ...scene, notes: [{ ...scene.notes[0], x: 0.1 - distance, label: "F4", ...before }, scene.notes[0]] };
}

test("a note's own stem is not in its accidental's way", () => {
    for (const stemDirection of [0, 1]) {
        const { head, height } = drawnAccidentalGaps(
            accidentalScene(0.1, { note: { hasStem: true, stemDirection, flagCount: 1, hasDot: true } }), 640, {
                headX: 0.1, beforeRight: () => 0 });

        assert.ok(Math.abs(head - 0.327) < 0.001, `the full gap: ${head}`);
        assertClose(height, 2.732, "its full size");
    }
});

test("an accidental between two notes close to each other shares what room there is with both", () => {
    // 2.33 staff spaces from head to head on the 640 px canvas. The sign and the two half heads take 2.15 of them.
    const gaps = drawnAccidentalGaps(accidentalAfterNoteScene(0.0605), 640, {
        headX: 0.1, beforeRight: pixelX => pixelX(0.1 - 0.0605) + (0.6 * signStaffSpace) });

    assert.ok(Math.abs(gaps.head - gaps.before) < 0.01, `${gaps.head} and ${gaps.before}`);
    assert.ok(gaps.head > 0.1 && gaps.head < 0.2, `the gaps: ${gaps.head}`);
    assertClose(gaps.height, 2.732, "the sign keeps its size");
});

test("an accidental without that room gets smaller, and stays off its own head to the last", () => {
    const scene = distance => drawnAccidentalGaps(accidentalAfterNoteScene(distance), 640, {
        headX: 0.1, beforeRight: pixelX => pixelX(0.1 - distance) + (0.6 * signStaffSpace) });

    const tight = scene(0.055);
    assert.ok(tight.height < 2.7 && tight.height > 0.75 * 2.732, `its height: ${tight.height}`);
    assert.ok(tight.before > 0.1 && tight.head > 0.1, `its gaps: ${tight.before} and ${tight.head}`);

    const crowded = scene(0.03);
    assertClose(crowded.height, 0.75 * 2.732, "no smaller than this");
    assert.ok(crowded.head > 0.1, `still off its head: ${crowded.head}`);
});

test("a note before an accidental that is not at its height leaves it alone", () => {
    const { head } = drawnAccidentalGaps(
        accidentalAfterNoteScene(0.05, { y: signTrebleBottomY + (5 * 0.0738) }), 640, { headX: 0.1, beforeRight: () => 0 });

    assert.ok(Math.abs(head - 0.327) < 0.001, `the full gap: ${head}`);
});

for (const [name, before, right] of [
    ["a stem", { y: signTrebleBottomY - (1.5 * 0.0738), hasStem: true, stemDirection: 0 }, 0.55],
    ["a dot", { hasDot: true, dotOffsetInHalfSpaces: 1 }, 1],
]) {
    test(`an accidental stays off ${name} of the note before it`, () => {
        const { head, before: gap } = drawnAccidentalGaps(accidentalAfterNoteScene(0.075, before), 640, {
            headX: 0.1, beforeRight: pixelX => pixelX(0.1 - 0.075) + (right * signStaffSpace) });

        assert.ok(gap > 0.1, `the gap before it: ${gap}`);
        assert.ok(head > 0.1, `the gap after it: ${head}`);
    });
}

test("a dot on a phone ends before the accidental where that is drawn, not where the scene put it", () => {
    const context = renderGrandStaffScene(
        accidentalAfterNoteScene(0.075, { hasDot: true, dotOffsetInHalfSpaces: 1, dotAnchorX: 0.025, dotLimitX: 0.1 - 0.024 }), 640, 240);
    const [[dotX, , dotRadius]] = context.arcCalls;
    const [sign] = drawnSigns(context).filter(({ text }) => text === "♯");

    assert.ok(dotX + dotRadius < sign.left, `${dotX + dotRadius} is past ${sign.left}`);
});

test("the dots of a chord stay in one column before an accidental that only one of them would meet", () => {
    const dotted = { hasDot: true, dotOffsetInHalfSpaces: 1, dotAnchorX: 0.04, dotLimitX: 0.1 - 0.024 };
    const scene = accidentalAfterNoteScene(0.06, dotted);
    const [low, sharp] = scene.notes;
    const context = renderGrandStaffScene({ ...scene, notes: [low, { ...low, y: low.y + (3 * 0.0738) }, sharp] }, 928, 240);

    const [[firstX, , firstRadius], [secondX, , secondRadius]] = context.arcCalls;
    assertClose(secondX, firstX, "their column");
    assertClose(secondRadius, firstRadius, "their size");
});

test("an accidental after a barline stands clear of it on a phone", () => {
    const scene = accidentalScene(0.1);
    const { head, before } = drawnAccidentalGaps(
        { ...scene, lines: [...scene.lines, { ...scene.lines.at(-1), kind: barlineKind, x0: 0.059, x1: 0.059 }] },
        640,
        { headX: 0.1, beforeRight: pixelX => pixelX(0.059) + 0.75 });

    assert.ok(before > 0.1, `the gap after the barline: ${before}`);
    assert.ok(head > 0.1, `the gap before the head: ${head}`);
});

// The three signs of a triad: the top one next to the heads, then the lowest, then the middle one.
function triadScene(before = []) {
    const scene = accidentalScene(0.1);
    const [note] = scene.notes;
    const [glyph] = scene.glyphs;
    const members = [[0, 2.206], [1, 3.485], [2, 0.927]].map(([spaces, right]) =>
        ({ y: signTrebleBottomY + (spaces * 0.0738), x: 0.1 - ((right + 0.476) / (440 / 7.5276)) }));
    return {
        ...scene,
        notes: [...before.map(change => ({ ...note, ...change })), ...members.map(({ y }) => ({ ...note, y, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 }))],
        glyphs: members.map(({ x, y }) => ({ ...glyph, x, y })),
    };
}

for (const [width, height] of [[1810, 304], [928, 240], [738, 257], [640, 240]]) {
    test(`a chord's accidentals keep their columns and their distances at ${width} px`, () => {
        const staffSpace = 0.0738 * ((height / 2) - 18);
        const [low, middle, high] = drawnSigns(renderGrandStaffScene(triadScene(), width, height));
        const headX = 18 + ((0.1 + 1) / 2 * (width - 36));

        [high, low, middle].forEach((sign, column) => assert.ok(
            Math.abs(((headX - sign.right) / staffSpace) - [0.927, 2.206, 3.485][column]) < 0.001,
            `column ${column}: ${(headX - sign.right) / staffSpace}`));
    });
}

test("a chord's accidentals without the room move together and never overlap", () => {
    const beforeX = 0.1 - 0.12;
    const [low, middle, high] = drawnSigns(renderGrandStaffScene(triadScene([{ x: beforeX }]), 640, 240));
    const pixelX = x => 18 + ((x + 1) / 2 * 604);

    const edges = [pixelX(beforeX) + (0.6 * signStaffSpace), middle.left, middle.right, low.left, low.right, high.left, high.right,
        pixelX(0.1) - (0.6 * signStaffSpace)];
    const gaps = [0, 2, 4, 6].map(index => (edges[index + 1] - edges[index]) / signStaffSpace);
    gaps.forEach(gap => assert.ok(gap > 0.1 && Math.abs(gap - gaps[0]) < 0.01, `the gaps: ${gaps}`));
});

// A meter change after a barline (or another sign) at x 0, whose measure's time axis starts at roomEndX.
function meterChangeScene(numerator, roomEndX, { kind = barlineKind, key = [] } = {}) {
    const [top, middle] = [signTrebleBottomY + (3 * 0.0738), signTrebleBottomY + 0.0738];
    const meter = (text, y) => ({ kind: 3, text, x: roomEndX / 2, y, height: 2 * 0.0738, roomEndX });
    return repeatSignScene(kind, 0, {
        glyphs: [
            ...key.map(x => ({ kind: 2, text: "♯", x, y: top, height: 2.6 * 0.0738, signatureX: key[0] })),
            meter(numerator, top),
            meter("4", middle),
        ],
    });
}

for (const [name, numerator, roomEndX, options, width] of [
    ["a 3/4 on a phone", "3", 0.057, {}, 640],
    ["a 12/4 on a phone", "12", 0.084, {}, 640],
    ["a 3/4 after a repeat sign on a phone", "3", 0.075, { kind: repeatForwardLineKind }, 640],
    ["a 3/4 after a new key on a phone", "3", 0.128, { key: [0.016, 0.041] }, 640],
    ["a 3/4 after a new key on a wide canvas", "3", 0.128, { key: [0.016, 0.041] }, 1810],
    ["a 12/4 in a row of twelve on a phone", "12", 0.047, {}, 640],
]) {
    test(`a meter change stands in the middle of its room: ${name}`, () => {
        const context = renderGrandStaffScene(meterChangeScene(numerator, roomEndX, options), width, 240);
        const signs = drawnSigns(context);
        const digits = signs.filter(({ text }) => text !== "♯");
        const [left, right] = [Math.min(...digits.map(digit => digit.left)), Math.max(...digits.map(digit => digit.right))];
        const pixelX = x => 18 + ((x + 1) / 2 * (width - 36));
        const before = options.key ? Math.max(...signs.filter(({ text }) => text === "♯").map(sign => sign.right))
            : options.kind ? drawnRepeatSign(renderGrandStaffScene(repeatSignScene(options.kind, 0), width, 240)).right
            : pixelX(0) + 0.75;

        const [gapBefore, gapAfter] = [left - before, pixelX(roomEndX) - right];
        assert.ok(Math.abs(gapBefore - gapAfter) < 0.8, `the gaps: ${gapBefore} and ${gapAfter}`);
        assert.ok(gapBefore > 1, `the gap before it: ${gapBefore}`);
    });
}

test("a new key after a repeat sign stands clear of it on a phone, and the meter after it clear of the key", () => {
    // Where the scene puts them: it reserves the repeat sign's width on a wider canvas.
    const scene = meterChangeScene("3", 0.146, { kind: repeatForwardLineKind, key: [0.034, 0.059] });
    const signs = drawnSigns(renderGrandStaffScene(scene, 640, 240));
    const [first, second] = signs.filter(({ text }) => text === "♯");
    const repeatRight = drawnRepeatSign(renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, 0), 640, 240)).right;

    assert.ok(first.left > repeatRight + 1, `${first.left - repeatRight} px after the repeat sign`);
    assert.ok(second.left > first.right, "the signs are clear of each other");
    assert.ok(Math.min(...signs.filter(({ text }) => text !== "♯").map(({ left }) => left)) > second.right + 1, "the meter");
});

test("a meter change with the room it needs has its full size", () => {
    const [three] = drawnSigns(renderGrandStaffScene(meterChangeScene("3", 0.057), 640, 240));

    assertClose((three.right - three.left) / signStaffSpace, grandStaffSigns["3"].width, "its width");
});

test("a review ring squeezed by a barline keeps round corners beside its accidental", () => {
    const scene = accidentalScene(0.1);
    const [note] = scene.notes;
    const barline = { kind: barlineKind, x0: 0.05, x1: 0.05, y0: signTrebleBottomY, y1: signTrebleBottomY + 0.3, width: 1.5 };
    const context = renderGrandStaffScene({
        ...scene,
        lines: [...scene.lines, barline],
        notes: [{ ...note, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 }],
    }, 640, 240);
    const [ring] = ringsOf(context);
    assert.ok(ring.radius > 4, `a radius of ${ring.radius} px`);
});

test("a review ring wraps all of a chord's accidentals", () => {
    const triad = triadScene();
    const [root, , first] = triad.glyphs;
    const third = { ...triad, notes: triad.notes.slice(0, 2), glyphs: [root, { ...triad.glyphs[1], x: first.x }] };
    for (const [scene, width] of [[triad, 928], [triad, 640], [third, 928], [third, 640]]) {
        const context = renderGrandStaffScene(scene, width, 240);
        const [ring, ...others] = ringsOf(context);
        assert.equal(others.length, 0);
        drawnSigns(context).forEach(sign => {
            assert.ok(ring.x < sign.left && ring.y < sign.top && ring.y + ring.height > sign.bottom, `the ring at ${width} px`);
            for (const y of [sign.top, sign.bottom]) {
                const fromLeft = Math.max(0, ring.x + ring.radius - sign.left);
                const fromEnd = Math.max(0, ring.y + ring.radius - y, y - (ring.y + ring.height - ring.radius));
                assert.ok(Math.hypot(fromLeft, fromEnd) < ring.radius, `the round corner of the ring at ${width} px`);
            }
        });
    }
});

test("an arpeggio stands before the accidentals of its chord", () => {
    const scene = { ...triadScene(), arpeggioMarks: [{ x: 0.07, y0: signTrebleBottomY, y1: signTrebleBottomY + (2 * 0.0738), isNonArpeggiate: true }] };
    for (const width of [1810, 640]) {
        const context = renderGrandStaffScene(scene, width, 240);
        const leftmostSign = Math.min(...drawnSigns(context).map(sign => sign.left));
        // The bracket's upper tick, the only line drawn from right to left, starts at its rightmost point.
        const tick = context.lineSegments.find(({ x, x1, y, y1 }) => y === y1 && x1 < x);
        assert.ok(tick.x < leftmostSign - (0.2 * signStaffSpace), `the bracket at ${width} px`);
    }
});

test("every accidental ends as far from its head as a sharp does, however wide it is", () => {
    const { x, y, noteX, height, kind } = accidentalScene(0.1).glyphs[0];
    const rights = ["♯", "♭", "♮", "𝄪", "𝄫"].map(text =>
        drawnSigns(renderGrandStaffScene(
            { ...accidentalScene(0.1), glyphs: [{ kind, text, x, y, height, noteX, anchorX: noteX }] }, 928))[0].right);

    rights.forEach(right => assertClose(right, rights[0], "the sign's right edge"));
    const headLeft = signPixelX(0.1) - (0.6 * signStaffSpace);
    assert.ok(headLeft - rights[0] > 0.25 * signStaffSpace, "and that is clear of the head");
});

test("a review ring wraps an accidental where it is drawn", () => {
    const scene = accidentalScene(0.1, { note: { reviewMark: reviewMarkTiming, reviewMarkGroup: 0 } });
    for (const [width, height] of [[1810, 304], [640, 240]]) {
        const context = renderGrandStaffScene(scene, width, height);
        const [ring] = ringsOf(context);
        const [sign] = drawnSigns(context);
        assert.ok(ring.x < sign.left && sign.left - ring.x < 0.6 * signStaffSpace * height / 240, `the ring at ${width} px`);
    }
});

test("a review ring wraps the whole of a wide or a tall accidental", () => {
    const scene = accidentalScene(0.1, { note: { reviewMark: reviewMarkTiming, reviewMarkGroup: 0 } });
    for (const text of ["♭", "♮", "𝄫"]) {
        const context = renderGrandStaffScene({ ...scene, glyphs: [{ ...scene.glyphs[0], text }] }, 928);
        const [ring] = ringsOf(context);
        const [sign] = drawnSigns(context);
        assert.ok(ring.x < sign.left && ring.y < sign.top && ring.y + ring.height > sign.bottom, `the ring around ${text}`);
    }
});

// A staff space above the scene's bottom treble or bass line, in pixels.
const signStaffPixelY = (bottomLineY, staffSpaces) => signPixelY(bottomLineY + (staffSpaces * 0.0738));

const signScene = glyphs => repeatSignScene(barlineKind, -0.74, { glyphs });

test("the clefs, the accidentals and a time signature need no font", () => {
    const y = signBassBottomY + (2 * 0.0738);
    const context = renderGrandStaffScene(signScene([
        { kind: 0, text: "𝄞", x: -0.885, y, height: 0.5 },
        { kind: 0, text: "𝄢", x: -0.885, y, height: 0.2 },
        ...["♯", "♭", "♮", "𝄪", "𝄫"].map((text, index) => ({ kind: accidentalGlyphKind, text, x: index / 10, y, height: 0.2 })),
        ...["♯", "♭", "♮"].map((text, index) => ({ kind: 2, text, x: 0.5 + (index / 10), signatureX: 0.5, y, height: 0.15 })),
        ...["2", "3", "4", "6", "9"].map((text, index) => ({ kind: 3, text, x: -0.6 + (index / 10), y, height: 0.15 })),
        { kind: 8, text: "♮", x: 0.9, y: 0.95, height: 0.19 },
    ]), 928);

    assert.deepEqual(
        drawnSigns(context).map(({ text }) => text).toSorted(),
        ["𝄞", "𝄢", "♯", "♭", "♮", "𝄪", "𝄫", "♯", "♭", "♮", "2", "3", "4", "6", "9", "♮"].toSorted());
    assert.equal(context.fillTextCalls.length, 0);
    assert.equal(context.measureTextCalls, 0);
});

test("the treble clef curls around the G line and reaches past the staff at both ends", () => {
    const gLineY = signTrebleBottomY + 0.0738;
    const [clef] = drawnSigns(renderGrandStaffScene(
        signScene([{ kind: 0, text: "𝄞", x: -0.885, y: gLineY, height: 0.5491 }]), 928));

    // Hutchinson, figure 1.2.4 (p. 2): 2.73 by 7.44 staff spaces, its top 1.68 over the top line.
    assertClose(clef.top, signStaffPixelY(signTrebleBottomY, 5.68), "its top");
    assertClose(clef.bottom, signStaffPixelY(signTrebleBottomY, -1.76), "its bottom");
    assertClose(clef.right - clef.left, 2.732 * signStaffSpace, "its width");
    assertClose(clef.left, signPixelX(-0.885) - (1.235 * signStaffSpace), "its left edge");
});

test("the bass clef hangs from the F line, from the top line to over the bottom one, and starts where the treble clef does", () => {
    const fLineY = signBassBottomY + (3 * 0.0738);
    const [clef] = drawnSigns(renderGrandStaffScene(
        signScene([{ kind: 0, text: "𝄢", x: -0.885, y: fLineY, height: 0.2468 }]), 928));

    // Hutchinson, figure 1.2.4 (p. 2): 3.345 staff spaces tall with its top on the top line.
    assertClose(clef.top, signStaffPixelY(signBassBottomY, 4), "its top");
    assertClose(clef.bottom, signStaffPixelY(signBassBottomY, 0.656), "its bottom");
    assertClose(clef.right - clef.left, 2.832 * signStaffSpace, "its width");
    assertClose(clef.left, signPixelX(-0.885) - (1.235 * signStaffSpace), "its left edge");
});

test("an accidental belongs to its note's line at its musical centre, not at the middle of its ink", () => {
    const y = signTrebleBottomY + (2 * 0.0738);
    const extent = text => {
        const [sign] = drawnSigns(renderGrandStaffScene(
            { ...accidentalScene(0.1), glyphs: [{ kind: accidentalGlyphKind, text, x: 0, y, height: 0.2 }] }, 928));
        return [(signPixelY(y) - sign.top) / signStaffSpace, (sign.bottom - signPixelY(y)) / signStaffSpace];
    };

    // Hutchinson, p. 3 and 4: how far each sign reaches above and below its note's line, in staff spaces. A flat's bowl is on
    // the line and its stem over it.
    for (const [text, above, below] of [
        ["♯", 1.38, 1.35], ["♭", 1.73, 0.63], ["♮", 1.52, 1.5], ["𝄪", 0.51, 0.5], ["𝄫", 1.73, 0.63],
    ]) {
        const [drawnAbove, drawnBelow] = extent(text);
        assert.ok(Math.abs(drawnAbove - above) < 0.02, `${text} above: ${drawnAbove}`);
        assert.ok(Math.abs(drawnBelow - below) < 0.02, `${text} below: ${drawnBelow}`);
    }
});

test("a number of a time signature fills its two spaces, with the digits of a longer one side by side", () => {
    const glyph = (text, spaces) => ({ kind: 3, text, x: -0.79, y: signTrebleBottomY + (spaces * 0.0738), height: 0.1476 });
    const [one, two, eight] = drawnSigns(renderGrandStaffScene(signScene([glyph("12", 3), glyph("8", 1)]), 928));

    assert.deepEqual([one.text, two.text, eight.text], ["1", "2", "8"]);
    assert.ok(Math.abs(one.top - signStaffPixelY(signTrebleBottomY, 4)) < 0.05 * signStaffSpace, "from the top line");
    assert.ok(Math.abs(one.bottom - signStaffPixelY(signTrebleBottomY, 2)) < 0.05 * signStaffSpace, "to the middle one");
    assert.ok(Math.abs(eight.bottom - signStaffPixelY(signTrebleBottomY, 0)) < 0.05 * signStaffSpace, "on the bottom line");
    assertClose(two.left - one.right, 0.14 * signStaffSpace, "the gap between the digits");
    assertClose((one.left + two.right) / 2, signPixelX(-0.79), "the number's middle");
    assertClose((eight.left + eight.right) / 2, signPixelX(-0.79), "the other number's middle");
});

test("the signs of common and cut time are drawn from outlines, centred on the middle line and on the meter's place", () => {
    const glyph = (text, x) => ({ kind: 3, text, x, y: signTrebleBottomY + (2 * 0.0738), height: 0.1476 });
    const context = renderGrandStaffScene(signScene([glyph("𝄴", -0.79), glyph("𝄵", 0)]), 928);
    const [common, cut] = drawnSigns(context);

    assert.deepEqual([common.text, cut.text], ["𝄴", "𝄵"]);
    assert.equal(context.fillTextCalls.length, 0);
    const middleY = signStaffPixelY(signTrebleBottomY, 2);
    // Hutchinson, p. 52 and 145: a C fills the two middle spaces, and the line of a cut one sticks out of it by half a space.
    assert.ok(Math.abs(common.top - (middleY - signStaffSpace)) < 0.05 * signStaffSpace, "from the line over the middle one");
    assert.ok(Math.abs(common.bottom - (middleY + signStaffSpace)) < 0.05 * signStaffSpace, "to the line under it");
    assertClose((common.left + common.right) / 2, signPixelX(-0.79), "the C's middle");
    assertClose((cut.left + cut.right) / 2, signPixelX(0), "the cut C's middle");
    for (const reach of [middleY - cut.top, cut.bottom - middleY]) {
        assert.ok(reach > 1.4 * signStaffSpace && reach < 1.7 * signStaffSpace, `the line reaches ${reach / signStaffSpace}`);
    }
});

test("two sharps written for a double sharp stand side by side, clear of the head", () => {
    const scene = accidentalScene(0.1);
    const [first, second] = drawnSigns(renderGrandStaffScene({ ...scene, glyphs: [{ ...scene.glyphs[0], text: "♯♯" }] }, 928));

    assert.deepEqual([first.text, second.text], ["♯", "♯"]);
    assert.ok(first.right < second.left);
    assert.ok(second.right < signPixelX(0.1) - (0.6 * signStaffSpace));
});

test("an accidental over a note is centred on its place in the stack and no taller than it", () => {
    const height = 2.6 * 0.0738;
    for (const text of ["♭", "♮", "𝄪"]) {
        const [sign] = drawnSigns(renderGrandStaffScene(signScene([{ kind: 8, text, x: 0.2, y: 0.9, height }]), 928));
        assertClose((sign.left + sign.right) / 2, signPixelX(0.2), "its middle");
        assertClose((sign.top + sign.bottom) / 2, signPixelY(0.9), "its place in the stack");
        assert.ok(sign.bottom - sign.top <= (2.6 * signStaffSpace) + 1e-9);
    }
});

// What a row opens with, as GrandStaffSceneBuilder places it: the clefs, a key of `count` signs and a meter.
const keySharpOffsets = [8, 5, 9, 6, 3, 7, 4];
function openingSignatureScene(count, text = "♯", numerator = "4") {
    const spacing = count <= 1 ? 0.025 : Math.min(0.025, 0.055 / (count - 1));
    const onStaves = glyph => [signTrebleBottomY, signBassBottomY]
        .map((bottomY, staff) => ({ ...glyph, y: bottomY + ((glyph.steps - (2 * staff * (glyph.kind === 2))) * 0.0369) }));
    const meterX = -0.845 + ((count - 1) * spacing) + 0.03;
    return signScene([
        { kind: 0, text: "𝄢", x: -0.885, y: signBassBottomY + (3 * 0.0738), height: 0.2468 },
        ...keySharpOffsets.slice(0, count).flatMap((steps, index) =>
            onStaves({ kind: 2, text, steps, x: -0.845 + (index * spacing), signatureX: -0.845, height: 0.2 })),
        ...onStaves({ kind: 3, text: numerator, steps: 6, x: meterX, height: 0.1476 }),
        ...onStaves({ kind: 3, text: "4", steps: 2, x: meterX, height: 0.1476 }),
    ]);
}

function drawnOpening(count, width, height, { text = "♯", numerator = "4" } = {}) {
    const signs = drawnSigns(renderGrandStaffScene(openingSignatureScene(count, text, numerator), width, height));
    // The signs are drawn on both staves; the treble ones are every other one.
    const keys = signs.filter(sign => sign.text === text).filter((_, index) => index % 2 === 0);
    const meter = signs.filter(sign => /\d/.test(sign.text));
    return {
        staffSpace: 0.0738 * ((height / 2) - 18),
        clef: signs.find(sign => sign.text === "𝄢"),
        keys,
        meter: { left: Math.min(...meter.map(sign => sign.left)), right: Math.max(...meter.map(sign => sign.right)) },
        barlineX: 18 + ((-0.74 + 1) / 2 * (width - 36)),
    };
}

test("a key signature is engraved at the size and the spacing of the book where the opening area has the room", () => {
    // Hutchinson, p. 7: a sharp every 1.126 staff spaces and a flat every one, 1.1 after the clef and 1.7 before the meter.
    for (const [text, spacing, height] of [["♯", 1.126, 2.732], ["♭", 1, 2.364]]) {
        const { staffSpace, clef, keys, meter, barlineX } = drawnOpening(4, 1803, 304, { text });
        assert.equal(keys.length, 4);
        keys.forEach(sign => assertClose(sign.bottom - sign.top, height * staffSpace, "a sign's height"));
        keys.slice(1).forEach((sign, index) =>
            assert.ok(Math.abs(sign.left - keys[index].left - (spacing * staffSpace)) < 0.02 * staffSpace, "the spacing"));
        assertClose(keys[0].left - clef.right, 1.1 * staffSpace, "the gap after the clef");
        assertClose(meter.left - keys[3].right, 1.7 * staffSpace, "the gap before the meter");
        assert.ok(meter.right < barlineX);
    }
});

for (const [width, height] of [[1803, 304], [938, 240], [640, 240]]) {
    for (const numerator of ["4", "12"]) {
        test(`a key signature stands between the clef and a ${numerator}/4 meter before the barline at ${width} px`, () => {
            for (let count = 1; count <= 7; count += 1) {
                const { staffSpace, clef, keys, meter, barlineX } = drawnOpening(count, width, height, { numerator });
                assert.equal(keys.length, count);
                assert.ok(keys[0].left > clef.right, `${count}: the first sign is clear of the clef`);
                keys.slice(1).forEach((sign, index) => assert.ok(
                    sign.left - keys[index].left > 0.59 * (sign.right - sign.left), `${count}: its signs can be told apart`));
                assert.ok(keys.at(-1).right < meter.left, `${count}: the meter is clear of the last sign`);
                assert.ok(meter.right < barlineX, `${count}: the meter is clear of the barline`);
                // On the narrowest canvas a key with many signs and the meter after it have to give way together.
                assert.ok(width < 900 || keys[0].bottom - keys[0].top > 2 * staffSpace, `${count}: two staff spaces tall`);
            }
        });
    }
}

test("a key change inside a row is drawn as large as the room between its signs allows", () => {
    const change = (spacing, x = 0.1) => [0, 1, 2].map(index => (
        { kind: 2, text: "♯", x: x + (index * spacing), signatureX: x, y: signTrebleBottomY + (3 * 0.0738), height: 0.2 }));

    // Two changes in one row, the second in a measure with little room.
    const signs = drawnSigns(renderGrandStaffScene(signScene([...change(0.025), ...change(0.017, 0.5)]), 928));
    const [roomy, narrow] = [signs.slice(0, 3), signs.slice(3)];
    assertClose(roomy[0].bottom - roomy[0].top, 2.732 * signStaffSpace, "a sign with room");
    assertClose((roomy[0].left + roomy[0].right) / 2, signPixelX(0.1), "where the scene put it");
    assert.ok(Math.abs(roomy[1].left - roomy[0].left - (1.126 * signStaffSpace)) < 0.02 * signStaffSpace, "the book's spacing");
    assert.ok(narrow[0].bottom - narrow[0].top < 2.732 * signStaffSpace);
    assert.ok(narrow[0].right < narrow[1].left, "signs in a narrow measure do not touch");
    assert.ok(narrow[2].right <= signPixelX(0.534) + (0.476 * signStaffSpace) + 1e-9, "nor leave their room");
});

test("a key signature's signs are a little heavier than a note's", () => {
    const signs = drawnSigns(renderGrandStaffScene(signScene([
        { kind: 2, text: "♯", x: 0.1, signatureX: 0.1, y: signTrebleBottomY, height: 0.2 },
        { kind: accidentalGlyphKind, text: "♯", x: 0.3, y: signTrebleBottomY, height: 0.2 },
    ]), 928));

    assert.ok(signs[0].outlineWidth > 0);
    assert.equal(signs[1].outlineWidth, undefined);
});

test("a final barline inside the row leaves the staff as it is", () => {
    const context = renderGrandStaffScene(finalBarlineScene(0.5), 928);

    const staffLines = drawnStaffLines(context);
    assert.equal(staffLines.length, 10);
    staffLines.forEach(segment => assertClose(segment.x1, signPixelX(0.96), "the staff's end"));
});

test("a repeat sign follows a window that is moved and shrunk to fit", () => {
    const scale = 0.8;
    const offset = -0.1;
    const sign = drawnRepeatSign(renderGrandStaffScene(
        repeatSignScene(repeatForwardLineKind, 0.1, { scale, offset }), 928));

    assertClose(sign.lines[0].width, 0.6 * signStaffSpace * scale, "heavy line");
    assertClose(sign.lines[0].bottom, signPixelY((scale * signBassBottomY) + offset), "lower end");
    assertClose(sign.dots[0].y, signPixelY((scale * (signTrebleBottomY + (2.5 * 0.0738))) + offset), "top dot row");
});

for (const [mode, isLightMode, barline, dot] of [["dark", false, "#64748b", "#f8fafc"], ["light", true, "#111827", "#111827"]]) {
    test(`${mode} mode draws a repeat sign's lines like barlines and its dots like the other dots of the score`, () => {
        const context = renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, 0.1), 928, 240, undefined, isLightMode);

        assert.deepEqual(drawnRepeatSign(context).lines.map(line => line.color), [barline, barline]);
        assert.deepEqual(context.fillCalls.slice(-4).map(call => call.fillStyle), [dot, dot, dot, dot]);
    });
}

for (const [side, noteOffset] of [["right", 0.04], ["left", -0.04]]) {
    test(`a fingering ${side} of a repeat sign clears the sign's whole width`, () => {
        // The note is 17.8 px from the boundary and its label 30 px wide, so the label would reach into the sign.
        const x = 0.1;
        const scene = repeatSignScene(repeatBothLineKind, x, {
            notes: [{ x: x + noteOffset, y: 0.5, isActive: false, isFilled: true, fingering: "R135", fingeringY: 0.1 }],
        });
        const context = renderGrandStaffScene(scene, 928);
        const sign = drawnRepeatSign(context);
        const label = context.fillTextCalls.find(call => call.args[0] === "R135").args[1];

        if (side === "right") {
            assertClose((label - 15) - sign.right, 2, "air between the sign and the label");
        } else {
            assertClose(sign.left - (label + 15), 2, "air between the label and the sign");
        }
    });
}

test("a review ring stays off a repeat sign's whole width", () => {
    // The head's left edge is 1.5 px right of the dots: a ring at its usual distance would cross them.
    const x = 0.1;
    const signHalfWidth = ((0.6 + 0.45 + 0.57) * signStaffSpace + 1 + 2) / 2;
    const noteX = x + ((signHalfWidth + 1.5 + (0.6 * signStaffSpace)) / 446);
    const context = renderGrandStaffScene(repeatSignScene(repeatForwardLineKind, x, {
        notes: [{ x: noteX, y: 0.6, isActive: false, isFilled: true, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 }],
    }), 928);

    const ring = ringsOf(context)[0];
    const distance = (signPixelX(noteX) - (0.6 * signStaffSpace)) - (ring.x - (ring.lineWidth / 2));
    const usualDistance = (0.4 * signStaffSpace) + (ring.lineWidth / 2);
    assert.ok(distance < usualDistance - 0.5, `the ring takes ${distance} px, as if the sign were not there`);
});

// The brackets over first and second endings, on the same canvas and staves as the repeat signs above.
const bracketY = signTrebleBottomY + ((4 + 4.2) * 0.0738);
const bracketLinePixelY = signPixelY(bracketY);
const endingBracket = overrides => ({
    x0: -0.2, x1: 0.1, y: bracketY, label: "1.", hasLeftHook: true, hasRightHook: true, ...overrides,
});

function renderEndingBrackets(endingBrackets, { kind = barlineKind, signX = 0.1, isLightMode = false, width = 928, scale = 1, offset = 0 } = {}) {
    return renderGrandStaffScene(
        { ...repeatSignScene(kind, signX, { scale, offset }), endingBrackets }, width, 240, undefined, isLightMode);
}

// A bracket is the only thing here above the staves: its horizontal line and its hooks, from left to right.
function drawnEndingBracket(context) {
    const segments = context.lineSegments.filter(segment => segment.y < signPixelY(signTrebleBottomY + (4 * 0.0738)) - 1);
    return {
        lines: segments.filter(segment => segment.y === segment.y1),
        hooks: segments.filter(segment => segment.x === segment.x1).sort((first, second) => first.x - second.x),
        labels: context.fillTextCalls.filter(call => /^\d/.test(call.args[0])),
    };
}

test("an ending bracket draws its line, both hooks and its label under the line", () => {
    const { lines, hooks, labels } = drawnEndingBracket(renderEndingBrackets([endingBracket()]));

    assert.equal(lines.length, 1);
    assertClose(lines[0].x, signPixelX(-0.2), "left end");
    assertClose(lines[0].x1, signPixelX(0.1), "right end");
    assertClose(lines[0].y, bracketLinePixelY, "height");
    assert.equal(hooks.length, 2);
    hooks.forEach((hook, index) => {
        assertClose(hook.x, signPixelX([-0.2, 0.1][index]), "hook");
        assertClose(Math.min(hook.y, hook.y1), bracketLinePixelY - (lines[0].lineWidth / 2), "a hook starts at the line's top edge");
        assertClose(Math.max(hook.y, hook.y1), bracketLinePixelY + (1.8 * signStaffSpace), "a hook's length");
    });
    assert.equal(labels.length, 1);
    const [text, x, y] = labels[0].args;
    assert.equal(text, "1.");
    assert.deepEqual([labels[0].textAlign, labels[0].textBaseline], ["left", "alphabetic"]);
    assertClose(x, signPixelX(-0.2) + (0.55 * signStaffSpace), "label's left edge");
    // Digits 1.3 staff spaces tall (this fake font's are 0.8 of its size) that start 0.4 staff space under the line.
    assertClose(y, bracketLinePixelY + (1.7 * signStaffSpace), "label's baseline");
    assertClose(Number.parseFloat(/([\d.]+)px/.exec(labels[0].font)[1]), 100 * 1.3 * signStaffSpace / 80, "label's font size");
    assert.match(labels[0].font, /serif/);
});

test("an ending label's digits are measured from their own baseline, whatever text was drawn before", () => {
    // An octave-shift numeral has no height of its own and is drawn around its middle.
    const scene = repeatSignScene(barlineKind, 0.1, { glyphs: [{ text: "8", x: 0, y: 0.8, kind: 9 }] });
    const context = renderGrandStaffScene({ ...scene, endingBrackets: [endingBracket()] }, 928);

    assert.deepEqual(
        context.measuredTexts.filter(({ text }) => text === "1").map(({ textBaseline }) => textBaseline), ["alphabetic"]);
});

test("a bracket that stops open has no right hook, and a row's continuation has no left hook and no label", () => {
    const open = drawnEndingBracket(renderEndingBrackets([endingBracket({ label: "2.", hasRightHook: false })]));
    assert.deepEqual(open.hooks.map(hook => hook.x), [signPixelX(-0.2)]);
    assert.deepEqual(open.labels.map(label => label.args[0]), ["2."]);

    const continuedContext = renderEndingBrackets([endingBracket({ label: "", hasLeftHook: false })]);
    const continued = drawnEndingBracket(continuedContext);
    assert.deepEqual(continued.hooks.map(hook => hook.x), [signPixelX(0.1)]);
    assert.equal(continuedContext.fillTextCalls.length, 0);
    assertClose(continued.lines[0].x, signPixelX(-0.2), "a continuation starts at the opening barline");
});

for (const [name, kind] of [["backward", repeatBackwardLineKind], ["two-sided", repeatBothLineKind]]) {
    test(`brackets that meet at a ${name} sign end at its thin line and start at its right edge`, () => {
        const context = renderEndingBrackets(
            [endingBracket(), endingBracket({ x0: 0.1, x1: 0.4, label: "2.", hasRightHook: false })], { kind });
        const bracket = drawnEndingBracket(context);
        const sign = drawnRepeatSign({
            lineSegments: context.lineSegments.filter(segment => segment.y1 > signPixelY(0) || segment.y > signPixelY(0)),
            arcCalls: context.arcCalls,
        });

        const thin = sign.lines[0];
        assertClose(bracket.lines[0].x1, (thin.left + thin.right) / 2, "the first bracket's end");
        assertClose(bracket.hooks[1].x, (thin.left + thin.right) / 2, "the first bracket's right hook");
        assertClose(bracket.lines[1].x, sign.right, "the second bracket's start");
        assertClose(bracket.hooks[2].x, sign.right, "the second bracket's left hook");
        assertClose(bracket.labels[1].args[1], sign.right + (0.55 * signStaffSpace), "the second label");
        assert.ok(bracket.hooks[2].x - bracket.hooks[1].x > 0.9 * signStaffSpace, "the two hooks stay apart");
    });
}

test("a bracket at a forward sign stays left of it when it ends there, and starts at its left edge", () => {
    const context = renderEndingBrackets(
        [
            endingBracket({ label: "2.", hasRightHook: false }),
            endingBracket({ x0: 0.1, x1: 0.4, label: "3." }),
        ],
        { kind: repeatForwardLineKind });
    const bracket = drawnEndingBracket(context);
    const signLeft = signPixelX(0.1) - ((((0.6 + 0.45 + 0.57) * signStaffSpace) + 1 + 2) / 2);

    assertClose(bracket.lines[0].x1, signLeft, "the end");
    assertClose(bracket.lines[1].x, signLeft, "the start");
});

test("a bracket label wider than its bracket is drawn smaller, so it stays inside", () => {
    // 0.03 scene units are 13.4 px: "1., 2., 3." at the fake font's half an em per character is wider than that.
    const bracket = endingBracket({ x1: -0.17, label: "1., 2., 3." });
    const { labels, hooks } = drawnEndingBracket(renderEndingBrackets([bracket], { signX: 0.5 }));
    const size = Number.parseFloat(/([\d.]+)px/.exec(labels[0].font)[1]);

    // Never smaller than half its size: there it would stop being readable.
    assertClose(size, 0.5 * 100 * 1.3 * signStaffSpace / 80, "the smallest size");
    const wide = endingBracket({ x1: -0.1, label: "1., 2., 3." });
    const fitted = drawnEndingBracket(renderEndingBrackets([wide], { signX: 0.5 }));
    const fittedSize = Number.parseFloat(/([\d.]+)px/.exec(fitted.labels[0].font)[1]);
    const right = fitted.labels[0].args[1] + (fittedSize * 10 * 0.5);
    assert.ok(right <= fitted.hooks[1].x, `the label ends ${right - fitted.hooks[1].x} px past its bracket`);
    assert.equal(hooks.length, 2);
});

test("an ending bracket's hooks and label shrink with a window that is shrunk to fit", () => {
    const scale = 0.8;
    const { hooks, labels } = drawnEndingBracket(renderEndingBrackets([endingBracket()], { scale, offset: -0.1 }));

    assertClose(Math.max(hooks[0].y, hooks[0].y1), bracketLinePixelY + (1.8 * signStaffSpace * scale), "hook");
    assertClose(Number.parseFloat(/([\d.]+)px/.exec(labels[0].font)[1]), 100 * 1.3 * signStaffSpace * scale / 80, "label");
});

for (const [mode, isLightMode, line, label] of [["dark", false, "#cbd5e1", "#f8fafc"], ["light", true, "#111827", "#111827"]]) {
    test(`${mode} mode draws ending brackets and their labels in colors that stand out from its background`, () => {
        const { lines, hooks, labels } = drawnEndingBracket(renderEndingBrackets([endingBracket()], { isLightMode }));

        assert.deepEqual([...lines, ...hooks].map(segment => segment.strokeStyle), [line, line, line]);
        assert.deepEqual(labels.map(call => call.fillStyle), [label]);
    });
}

test("a fingering stays centred over its note in a scene with an ending bracket", () => {
    const scene = repeatSignScene(barlineKind, 0.1, {
        notes: [{ x: 0, y: 0.5, isActive: false, isFilled: true, fingering: "R3", fingeringY: 0.8 }],
    });
    const context = renderGrandStaffScene({ ...scene, endingBrackets: [endingBracket()] }, 928);

    assert.equal(context.fillTextCalls.find(call => call.args[0] === "R3").textAlign, "center");
});

test("a tuplet bracket runs past its outer heads, hooks down and leaves a gap for its numeral", () => {
    const scene = repeatSignScene(barlineKind, 0.5);
    const context = renderGrandStaffScene(
        { ...scene, tupletBrackets: [{ x0: -0.2, x1: 0.1, y: bracketY, text: "3" }] }, 928);
    const { lines, hooks, labels } = drawnEndingBracket(context);

    const [left, right] = lines.sort((first, second) => first.x - second.x);
    assertClose(left.x, signPixelX(-0.2) - (0.7 * signStaffSpace), "left end");
    assertClose(right.x1, signPixelX(0.1) + (0.7 * signStaffSpace), "right end");
    assert.deepEqual(hooks.map(hook => hook.x), [left.x, right.x1]);
    hooks.forEach(hook => assertClose(Math.max(hook.y, hook.y1), bracketLinePixelY + (0.8 * signStaffSpace), "hook"));
    assert.equal(labels.length, 1);
    const [text, x, y] = labels[0].args;
    assert.equal(text, "3");
    assertClose(x, (left.x + right.x1) / 2, "numeral's centre");
    assertClose(y, bracketLinePixelY, "numeral's height");
    // The fake font is half an em wide.
    const halfWidth = Number.parseFloat(/([\d.]+)px/.exec(labels[0].font)[1]) / 4;
    assertClose(left.x1, x - halfWidth - 3, "gap's left edge");
    assertClose(right.x, x + halfWidth + 3, "gap's right edge");
});

const directionY = signTrebleBottomY + (8 * 0.0738);
const directionPixelY = signPixelY(directionY);
const renderDirections = directions => renderGrandStaffScene({
    ...repeatSignScene(barlineKind, 0.5),
    directions: directions.map(direction => ({ text: "", y: directionY, endX: null, startOpening: 0, endOpening: 0, ...direction })),
}, 928);

// The left and right edge of a drawn text; the fake font is half an em wide per character.
function textExtent({ args: [text, x], font, textAlign }) {
    const width = text.length * Number.parseFloat(/([\d.]+)px/.exec(font)[1]) / 2;
    const left = textAlign === "center" ? x - (width / 2) : x;
    return { left, right: left + width };
}

// The ink of the dynamics in a rendered scene: the letters filled in one lane, one box per letter.
function drawnDynamics(context, laneY = directionPixelY) {
    return context.filledPolygonCalls.map(inkOf)
        .filter(ink => ink.top > laneY - (2 * signStaffSpace) && ink.bottom < laneY + (2 * signStaffSpace));
}

test("direction texts start over their head's left edge, and dynamics and pedal marks are centred on theirs", () => {
    const context = renderDirections([
        { kind: 0, text: "Grave", x: -0.6 },
        { kind: 3, text: "ff", x: 0 },
        { kind: 4, text: "𝆮", x: 0.4 },
    ]);

    assert.deepEqual(context.fillTextCalls.map(call => call.args[0]), ["Grave"]);
    const [words] = context.fillTextCalls;
    assertClose(textExtent(words).left, signPixelX(-0.6) - (0.6 * signStaffSpace), "words");
    assert.match(words.font, /bold .*serif/);
    const size = Number.parseFloat(/([\d.]+)px/.exec(words.font)[1]);
    assert.ok(size > 1.5 * signStaffSpace && size < 4 * signStaffSpace, `the words are ${size} px`);
    assert.ok(Math.abs(words.args[2] - directionPixelY) < signStaffSpace, "the words are near the middle of their lane");
    const [firstLetter, secondLetter, pedal] = drawnDynamics(context);
    assertClose((firstLetter.left + secondLetter.right) / 2, signPixelX(0), "the dynamic's ink is centred on its onset");
    assertClose((pedal.left + pedal.right) / 2, signPixelX(0.4), "the pedal sign's centre");
    assertClose((pedal.top + pedal.bottom) / 2, directionPixelY, "a pedal sign's ink is centred in its lane");
});

test("direction text and music characters use the bundled notation fonts", () => {
    const directions = [
        { kind: directionKinds.text, text: "𝅘𝅥𝅮 = 96", x: -0.6 },
        { kind: directionKinds.expression, text: " très léger", x: -0.1 },
        { kind: directionKinds.text, text: "F𝄪△7", x: 0.5 },
    ];
    const context = renderDirections(directions);

    for (const direction of directions) {
        const call = context.fillTextCalls.find(item => item.args[0] === direction.text);
        assert.ok(call, `Draws ${direction.text}`);
        assert.match(call.font, /PianoER Notation.*PianoER Music.*PianoER Symbols/);
    }
});

test("the letters of a dynamic are engraved outlines in the size of the staff, on the baseline of the words beside them", () => {
    const context = renderDirections([{ kind: 3, text: "mf", x: 0 }, { kind: 1, text: "dolce", x: 0 }]);

    const letters = drawnDynamics(context);
    const [words] = context.fillTextCalls;
    assert.equal(letters.length, 2);
    for (const [index, letter] of ["m", "f"].entries()) {
        const outline = dynamicLetters[letter];
        assertClose(letters[index].right - letters[index].left, outline.width * signStaffSpace, `${letter}'s width`);
        assertClose(letters[index].top, words.args[2] + (outline.top * signStaffSpace), `${letter}'s top`);
        assertClose(letters[index].bottom, words.args[2] + (outline.bottom * signStaffSpace), `${letter}'s bottom`);
    }

    // The font sets the f under the m's last foot: its ink starts before the m's advance ends.
    assertClose(
        letters[1].left - letters[0].left,
        (dynamicLetters.m.advance - dynamicLetters.m.left + dynamicLetters.f.left) * signStaffSpace,
        "the distance between the letters");
});

test("a dynamic between words has engraved letters, and the words stay text", () => {
    const context = renderDirections([{ kind: 3, text: "subito p", x: 0 }]);

    const [letter] = drawnDynamics(context);
    const [words] = context.fillTextCalls;
    assert.deepEqual(context.fillTextCalls.map(call => call.args[0]), ["subito "]);
    assert.match(words.font, /italic bold .*serif/);
    assertClose(letter.left, textExtent(words).right, "the letter follows the words");
    assertClose((textExtent(words).left + letter.right) / 2, signPixelX(0), "the whole mark is centred on its onset");
});

test("a dynamic that a barline would run through stands just clear of it, on its onset's side", () => {
    // The barline is at 0.5 and runs through the gap between the staves, but not over them.
    const betweenStavesY = signTrebleBottomY - (3 * 0.0738);
    const getEdges = (x, y) => {
        const letters = drawnDynamics(renderDirections([{ kind: 3, text: "mf", x, y }]), signPixelY(y));
        return { left: letters[0].left, right: letters.at(-1).right };
    };

    assertClose(getEdges(0.51, betweenStavesY).left, signPixelX(0.5) + 2, "after the barline");
    assertClose(getEdges(0.49, betweenStavesY).right, signPixelX(0.5) - 2, "before the barline");
    const overStaves = getEdges(0.51, directionY);
    assertClose((overStaves.left + overStaves.right) / 2, signPixelX(0.51), "over the staves it is centred");
});

for (const kind of [0, 1]) {
    test(`words of kind ${kind} stay text, even when they hold only letters that dynamics have`, () => {
        const context = renderDirections([{ kind, text: "rfz", x: 0 }]);

        assert.deepEqual(context.fillTextCalls.map(call => call.args[0]), ["rfz"]);
        assert.deepEqual(drawnDynamics(context), []);
    });
}

test("the parentheses of a held pedal are as tall as its sign, around it and centred with it", () => {
    const sign = "\u{1D1AE}";
    const context = renderGrandStaffScene({
        ...repeatSignScene(barlineKind, 0.5),
        directions: [{ kind: 4, text: `(${sign})`, x: 0.4, y: directionY, endX: null, startOpening: 0, endOpening: 0 }],
    }, 928, 240, {
        "(": { actualBoundingBoxAscent: 75, actualBoundingBoxDescent: 25, actualBoundingBoxRight: 30, width: 30 },
        ")": { actualBoundingBoxAscent: 75, actualBoundingBoxDescent: 25, actualBoundingBoxRight: 30, width: 30 },
    });

    const [left, right] = ["(", ")"].map(text => context.fillTextCalls.find(call => call.args[0] === text));
    const pedal = inkOf(context.filledPolygonCalls.at(-1));
    assertClose((pedal.top + pedal.bottom) / 2, directionPixelY, "the sign's ink is centred in its lane");
    for (const parenthesis of [left, right]) {
        // Its ink is as tall as its font size.
        assertClose(Number.parseFloat(/([\d.]+)px/.exec(parenthesis.font)[1]), pedal.bottom - pedal.top, "as tall as the sign");
        assertClose(parenthesis.args[2], directionPixelY + 25, "its ink is centred in the lane");
    }
    assertClose(pedal.left, left.args[1] + 30, "the sign follows the left one");
    assertClose(right.args[1], pedal.right, "the right one follows the sign");
    assertClose((pedal.left + pedal.right) / 2, signPixelX(0.4), "the sign is centred on its onset");
});

test("a segno or coda in a line of words is drawn from its outline, in its place among them", () => {
    const context = renderDirections([{ kind: 0, text: "𝄋 Allegro", x: 0 }]);

    const segno = inkOf(context.filledPolygonCalls.at(-1));
    const [words] = context.fillTextCalls;
    assert.deepEqual(context.fillTextCalls.map(call => call.args[0]), [" Allegro"]);
    assertClose(segno.left, signPixelX(0) - (0.6 * signStaffSpace), "the segno starts the line");
    assertClose(words.args[1], segno.right, "the words follow it");
    assertClose((segno.top + segno.bottom) / 2, directionPixelY, "the segno is centred in the lane");
    assert.ok(segno.bottom - segno.top <= 2.2 * signStaffSpace, "it stays inside its lane");
});

test("a jump's words end at their barline, and give way to what stands before them", () => {
    const context = renderDirections([
        { kind: 0, text: "Fine", x: -0.2, endsAtX: true },
        { kind: 0, text: "molto espressivo", x: 0.2 },
        { kind: 0, text: "D.C. al Fine", x: 0.5, endsAtX: true },
    ]);

    const [fine, words, daCapo] = context.fillTextCalls.map(textExtent);
    assertClose(fine.right, signPixelX(-0.2), "the words end at the barline");
    assertClose(words.left, signPixelX(0.2) - (0.6 * signStaffSpace), "other words start at their head");
    assert.ok(daCapo.left >= words.right + (0.4 * signStaffSpace), "the jump moves off the words before it");
});

// The barline is at 0.5 and the next measure's first head just after it.
const nextMeasureX = 0.51;
const signExtent = context => inkOf(context.filledPolygonCalls.at(-1));
for (const [words, sign] of [["D.S. al Coda", "𝄌"], ["D.C. al Coda", "𝄌"], ["To Coda", "𝄋"], ["Fine", "𝄋"]]) {
    test(`"${words}" makes room for the ${sign} of the next measure in its own measure`, () => {
        const alone = signExtent(renderDirections([{ kind: 0, text: sign, x: nextMeasureX }]));
        const context = renderDirections([
            { kind: 0, text: words, x: 0.5, endsAtX: true },
            { kind: 0, text: sign, x: nextMeasureX },
        ]);

        assertClose(signExtent(context).left, alone.left, "the sign keeps its place over the measure's first beat");
        const text = textExtent(context.fillTextCalls[0]);
        assertClose(alone.left - text.right, 2 * signStaffSpace, "far more than the space between two words");
        assert.ok(text.right < signPixelX(0.5), "the words stay before the barline");
    });
}

test("in a measure too narrow for that, the words stay clear of what stands before them and the sign gives way", () => {
    const context = renderDirections([
        { kind: 0, text: "Allegro", x: 0.36 },
        { kind: 0, text: "D.S. al Coda", x: 0.5, endsAtX: true },
        { kind: 0, text: "𝄌", x: nextMeasureX },
    ]);

    const [tempo, words] = context.fillTextCalls.map(textExtent);
    assertClose(tempo.left, signPixelX(0.36) - (0.6 * signStaffSpace), "the tempo keeps its place");
    assertClose(words.left - tempo.right, 0.5 * signStaffSpace, "the words follow the tempo");
    assertClose(signExtent(context).left - words.right, 2 * signStaffSpace, "the sign still stands well clear of the words");
});

test("words that can stay clear of both neighbours before their barline do, and the sign gives way", () => {
    const render = (...others) => {
        const context = renderDirections([
            ...others, { kind: 0, text: "Fine", x: 0.5, endsAtX: true }, { kind: 0, text: "𝄋", x: nextMeasureX },
        ]);
        return { words: context.fillTextCalls.map(textExtent), sign: signExtent(context) };
    };
    // Its head stands so that the tempo leaves the word and 2.5 staff spaces before the barline.
    const [fine] = render().words;
    const tempoWidth = textExtent(renderDirections([{ kind: 0, text: "Lento", x: 0 }]).fillTextCalls[0]);
    const tempoLeft = signPixelX(0.5) - (2.5 * signStaffSpace) - (fine.right - fine.left) - (tempoWidth.right - tempoWidth.left);
    const { words: [tempo, words], sign } = render({ kind: 0, text: "Lento", x: ((tempoLeft + (0.6 * signStaffSpace) - 18) / 446) - 1 });

    assertClose(tempo.left, tempoLeft, "the tempo is where the test wants it");
    assertClose(words.left - tempo.right, 2 * signStaffSpace, "clear of the tempo");
    assertClose(sign.left - words.right, 2 * signStaffSpace, "clear of the sign");
    assert.ok(words.right < signPixelX(0.5), "before the barline");
});

test("a sign on the barline itself follows the words that end there", () => {
    const context = renderDirections([
        { kind: 0, text: "𝄋", x: 0.5 },
        { kind: 0, text: "Fine", x: 0.5, endsAtX: true },
    ]);

    const segno = signExtent(context);
    assertClose(segno.left, signPixelX(0.5) - (0.6 * signStaffSpace), "the sign stands over the barline");
    assertClose(segno.left - textExtent(context.fillTextCalls[0]).right, 2 * signStaffSpace, "the words stand before it");
});

test("direction marks of one lane move apart where they would overlap, and stay on the staff", () => {
    const context = renderDirections([
        { kind: 1, text: "dolce", x: 0 },
        { kind: 3, text: "pp", x: 0 },
        { kind: 0, text: "Allegro di molto e con brio", x: 0.9, y: directionY + 0.2 },
    ]);

    const [words, tempo] = ["dolce", "Allegro di molto e con brio"]
        .map(text => textExtent(context.fillTextCalls.find(call => call.args[0] === text)));
    const letters = drawnDynamics(context);
    const dynamics = { left: letters[0].left, right: letters.at(-1).right };
    assertClose((dynamics.left + dynamics.right) / 2, signPixelX(0), "the dynamic keeps its place");
    assert.ok(words.left >= dynamics.right + (0.4 * signStaffSpace), "the words follow it");
    assert.ok(tempo.right <= signPixelX(0.96) + 0.01, `the tempo ends ${tempo.right - signPixelX(0.96)} px past the staff`);
});

test("a hairpin opens from its closed end and stops short of the dynamics at its ends", () => {
    const context = renderDirections([
        { kind: 3, text: "p", x: -0.4 },
        { kind: 5, x: -0.4, endX: 0.2, startOpening: 0, endOpening: 1 },
        { kind: 3, text: "f", x: 0.2 },
    ]);

    // The letters' outlines are made of far shorter lines.
    const hairpin = context.lineSegments
        .filter(segment => segment.y !== segment.y1 && Math.abs(segment.x1 - segment.x) > 5 * signStaffSpace);
    assert.equal(hairpin.length, 2);
    const [piano, forte] = drawnDynamics(context);
    for (const [segment, sign] of [[hairpin[0], -1], [hairpin[1], 1]]) {
        assert.ok(segment.x > piano.right && segment.x < piano.right + signStaffSpace);
        assert.ok(segment.x1 < forte.left && segment.x1 > forte.left - signStaffSpace);
        assertClose(segment.y, directionPixelY, "closed end");
        assertClose(segment.y1, directionPixelY + (sign * 0.6 * signStaffSpace), "open end");
    }
});

test("a rehearsal mark is drawn in a box", () => {
    const plain = renderDirections([{ kind: 0, text: "A", x: 0 }]);
    const boxed = renderDirections([{ kind: 2, text: "A", x: 0 }]);

    assert.equal(boxed.lineSegments.length, plain.lineSegments.length + 4);
});

test("grand staff scenes without ending brackets keep their previous canvas operations", () => {
    const scene = repeatSignScene(barlineKind, 0.1);
    const without = renderGrandStaffScene(scene, 928);
    const empty = renderGrandStaffScene({ ...scene, endingBrackets: [] }, 928);

    assert.deepEqual(empty.operations, without.operations);
    assert.equal(empty.measureTextCalls, without.measureTextCalls);
});

for (const [mode, isLightMode, fill, frame] of [
    ["dark", false, "#5e3136", "#d07d86"],
    ["light", true, "#ffd1d5", "#9e505a"],
]) {
    for (const scale of [1, 0.5]) {
        test(`${mode} length bars use the fitted staff space at scale ${scale} and paint under the staff`, () => {
            const scene = {
                kind: 0,
                lines: [
                    { x0: -0.8, x1: 0.8, y0: 0, y1: 0, kind: 0 },
                    { x0: -0.8, x1: 0.8, y0: scale / 8, y1: scale / 8, kind: 0 },
                    { x0: 0, x1: 0, y0: -0.5, y1: 0.5, kind: beatLineKind },
                    { x0: 0.5, x1: 0.5, y0: -0.5, y1: 0.5, kind: barlineKind },
                ],
                glyphs: [],
                notes: [],
                lengthBars: [
                    { x0: -0.5, x1: 0.5, y: 0, hasStart: true, hasEnd: false, pitchClass: 0 },
                    { x0: 0.5, x1: 0.75, y: 0, hasStart: false, hasEnd: true, pitchClass: 0 },
                ],
            };
            const context = renderGrandStaffScene(scene, 676, 196, undefined, isLightMode);
            const halfHeight = 5 * scale;
            const centerY = 98;
            const top = centerY - halfHeight;
            const fills = context.fillRects.filter(rectangle => rectangle.fillStyle === fill);
            const frames = context.fillRects.filter(rectangle => rectangle.fillStyle === frame);

            assert.deepEqual(fills.map(rectangle => rectangle.args), [
                [178.75, top + 0.5, 319.25, halfHeight * 2 - 1],
                [498, top + 0.5, 79.5, halfHeight * 2 - 1],
            ]);
            assert.deepEqual(frames.map(rectangle => rectangle.args), [
                [178, top - 0.5, 320, halfHeight * 2 + 1],
                [177.25, centerY - halfHeight * 1.3, 1.5, halfHeight * 2 * 1.3],
                [498, top - 0.5, 80.5, halfHeight * 2 + 1],
            ]);
            const firstStaffLine = context.operations.findIndex(operation => operation.kind === "line");
            const lastBarOperation = context.operations.findLastIndex(operation =>
                fills.includes(operation.rectangle) || frames.includes(operation.rectangle));
            assert.ok(lastBarOperation < firstStaffLine);
            if (isLightMode) {
                assert.equal(context.operations[0].rectangle.fillStyle, "#fff");
            }
        });
    }
}

for (const isLightMode of [false, true]) {
    test(`length bars have two fills and one frame for each pitch class in ${isLightMode ? "light" : "dark"} mode`, () => {
        const scene = {
            kind: 0,
            lines: [],
            glyphs: [],
            notes: [],
            lengthBars: Array.from({ length: 24 }, (_, index) => ({
                x0: -0.8 + (index * 0.065),
                x1: -0.75 + (index * 0.065),
                y: 0,
                hasStart: false,
                hasEnd: false,
                pitchClass: index % 12,
                usesAlternateFill: index >= 12,
            })),
        };
        const context = renderGrandStaffScene(scene, 640, 240, undefined, isLightMode);
        const colors = context.fillRects.slice(isLightMode ? 1 : 0).map(rectangle => rectangle.fillStyle);
        const fills = colors.filter((_, index) => index % 2 === 1);
        const frames = colors.filter((_, index) => index % 2 === 0);

        assert.equal(new Set(fills.slice(0, 12)).size, 12);
        assert.equal(new Set(fills.slice(12)).size, 12);
        assert.equal(new Set(frames.slice(0, 12)).size, 12);
        assert.deepEqual(frames.slice(12), frames.slice(0, 12));
        assert.ok(fills.slice(0, 12).every((fill, index) => fill !== fills[index + 12]));
        assert.ok(fills.every((fill, index) => fill !== frames[index]));
    });

    test(`repeated length bars alternate fills with the same separator in ${isLightMode ? "light" : "dark"} mode`, () => {
        const scene = {
            kind: 0,
            lines: [],
            glyphs: [],
            notes: [],
            lengthBars: Array.from({ length: 3 }, (_, index) => ({
                x0: -0.5 + (index * 0.5),
                x1: index * 0.5,
                y: 0,
                hasStart: true,
                hasEnd: true,
                pitchClass: 0,
                usesAlternateFill: index === 1,
            })),
        };
        const context = renderGrandStaffScene(scene, 640, 240, undefined, isLightMode);
        const rectangles = context.fillRects.slice(isLightMode ? 1 : 0);
        const [first, second, third] = [rectangles[2], rectangles[5], rectangles[8]];

        assert.notEqual(first.fillStyle, second.fillStyle);
        assert.equal(first.fillStyle, third.fillStyle);
        const separators = [rectangles[1], rectangles[4], rectangles[7]];
        assert.ok(separators.every(rectangle => rectangle.fillStyle === rectangles[0].fillStyle && rectangle.args[2] === 1.5));
    });
}

test("length bars are painted in list order only when the static layer is rebuilt", () => {
    withCanvasMocks(({ createdCanvases, resizeCallbacks }) => {
        const canvas = new FakeCanvas();
        const scene = {
            kind: 0,
            lines: [],
            glyphs: [],
            notes: [],
            lengthBars: [
                { x0: 0, x1: 0.75, y: 0, hasStart: true, hasEnd: true, pitchClass: 0 },
                { x0: 0, x1: 0.25, y: 0, hasStart: true, hasEnd: true, pitchClass: 0 },
            ],
        };
        try {
            initialize(canvas, new FakeCanvas(), new FakeCanvas(), { spectrumVisibleBinCount: 32 });
            render(canvas, scene);
            const context = createdCanvases[0].context;
            const fills = () => context.fillRects.filter(rectangle => rectangle.fillStyle === "#5e3136")
                .map(rectangle => rectangle.args[2]);
            assert.deepEqual(fills(), [225.25, 74.25]);
            resizeCallbacks[0]();
            assert.equal(fills().length, 2);

            canvas.clientWidth = 800;
            resizeCallbacks[0]();
            assert.deepEqual(fills().slice(2), [285.25, 94.25]);

            const without = renderGrandStaffScene({ ...scene, lengthBars: undefined });
            const empty = renderGrandStaffScene({ ...scene, lengthBars: [] });
            assert.deepEqual(empty.operations, without.operations);
        } finally {
            dispose(canvas);
        }
    });
});

test("grand staff drawing caches its static layer until the scene or size changes", () => {
    withCanvasMocks(({ createdCanvases, resizeCallbacks }) => {
        const canvas = new FakeCanvas();
        const waveformCanvas = new FakeCanvas();
        const spectrumCanvas = new FakeCanvas();

        try {
            initialize(canvas, waveformCanvas, spectrumCanvas, { spectrumVisibleBinCount: 32 });
            render(canvas, {
                kind: 0,
                lines: [{ x0: -0.8, y0: 0.5, x1: 0.8, y1: 0.5, kind: 0 }],
                glyphs: [],
                notes: [],
                shouldClipNotesAtClefs: false,
            });

            const strokesAfterSceneRender = canvas.context.strokeCalls;
            const blitsAfterSceneRender = canvas.context.drawImageCalls;
            const scoreLayer = createdCanvases[0];
            const scoreLayerStrokesAfterSceneRender = scoreLayer.context.strokeCalls;

            resizeCallbacks[0]();

            assert.equal(canvas.context.strokeCalls, strokesAfterSceneRender);
            assert.equal(canvas.context.drawImageCalls, blitsAfterSceneRender);
            assert.equal(scoreLayer.context.strokeCalls, scoreLayerStrokesAfterSceneRender);

            canvas.clientWidth = 800;
            resizeCallbacks[0]();

            assert.equal(canvas.context.drawImageCalls, blitsAfterSceneRender + 1);
            assert.equal(scoreLayer.context.strokeCalls, scoreLayerStrokesAfterSceneRender + 1);

            render(canvas, {
                kind: 0,
                lines: [
                    { x0: -0.8, y0: 0.5, x1: 0.8, y1: 0.5, kind: 0 },
                    { x0: -0.8, y0: 0.4, x1: 0.8, y1: 0.4, kind: 0 },
                ],
                glyphs: [],
                notes: [],
                shouldClipNotesAtClefs: false,
            });

            assert.equal(scoreLayer.context.strokeCalls, scoreLayerStrokesAfterSceneRender + 3);
        } finally {
            dispose(canvas);
        }
    }, { onCreateElement: tagName => assert.equal(tagName, "canvas") });
});

// Some browsers keep the size of what a closed <details> holds, as the fake canvas does.
test("a sound view is not drawn while its card is closed, and catches up when the card opens", async () => {
    const harness = await createScoreCursorHarness(1);
    const waveformCanvas = new FakeCanvas();
    const canvas = harness.createCanvas(undefined, waveformCanvas);
    const drawings = () => waveformCanvas.context.fillRects.length;
    const setOpen = isOpen => {
        waveformCanvas.card.open = isOpen;
        waveformCanvas.card.dispatchEvent(new Event("toggle"));
    };

    try {
        render(canvas, createEditableScoreScene([]), true, false);
        assert.equal(drawings(), 1);

        setOpen(false);
        startScoreCursor(canvas, {
            anchorSeconds: 0,
            beatsPerMinute: 60,
            beatsPerMeasure: 4,
            firstVisibleMeasure: 0,
            completionSeconds: 4,
            cursorY0: -0.5,
            cursorY1: 0.5,
            visibleMeasureCount: 1,
        });
        harness.animationFrames.shift().callback();
        assert.equal(drawings(), 1);

        setOpen(true);
        assert.equal(drawings(), 2);

        dispose(canvas);
        setOpen(true);
        assert.equal(drawings(), 2);
    } finally {
        await harness.dispose();
    }
});

// The card around each graph has its name and the axis from left to right, so the graph has only the axis upwards.
test("the sound graphs draw only their upward axis, with its ends whole", () => {
    withCanvasMocks(() => {
        const canvas = new FakeCanvas();
        const waveformCanvas = new FakeCanvas();
        const spectrumCanvas = new FakeCanvas();

        try {
            initialize(canvas, waveformCanvas, spectrumCanvas, { spectrumVisibleBinCount: 32 });
            render(canvas, createEditableScoreScene([]), true, true);

            const labels = [waveformCanvas, spectrumCanvas].map(({ context }) => context.fillTextCalls);
            assert.deepEqual(
                labels.map(calls => calls.map(call => call.args[0])),
                [["amplitude", "+", "0", "-"], ["magnitude", "max", "0"]]);
            for (const { args: [text, , y], font } of labels.flat().filter(call => call.args[0].length < 4)) {
                const halfHeight = Number.parseFloat(font) / 2;
                assert.ok(y >= halfHeight && y <= waveformCanvas.clientHeight - halfHeight, `"${text}" is cut off at ${y}`);
            }
        } finally {
            dispose(canvas);
        }
    });
});

test("score overlay updates do not repaint the static score layer immediately", () => {
    withCanvasMocks(({ createdCanvases }) => {
        const canvas = new FakeCanvas();
        const waveformCanvas = new FakeCanvas();
        const spectrumCanvas = new FakeCanvas();

        try {
            initialize(canvas, waveformCanvas, spectrumCanvas, { spectrumVisibleBinCount: 32 });
            render(canvas, {
                kind: 0,
                lines: [{ x0: -0.8, y0: 0.5, x1: 0.8, y1: 0.5, kind: 0 }],
                glyphs: [],
                notes: [],
                shouldClipNotesAtClefs: false,
            });
            const scoreLayer = createdCanvases[0];
            const staticStrokes = scoreLayer.context.strokeCalls;

            updateScoreOverlay(canvas, {
                cursor: { x0: 0, y0: -0.5, x1: 0, y1: 0.5, kind: 3 },
                notes: [],
                ledgerLines: [],
            });

            assert.equal(scoreLayer.context.strokeCalls, staticStrokes);
            assert.equal(canvas.context.lineSegments.some(segment => segment.x === 320), false);
        } finally {
            dispose(canvas);
        }
    }, { onCreateElement: tagName => assert.equal(tagName, "canvas") });
});

test("score overlay updates share the queued playback frame", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const cursor = {
        anchorSeconds: 0,
        beatsPerMinute: 60,
        beatsPerMeasure: 4,
        firstVisibleMeasure: 0,
        completionSeconds: 4,
        cursorY0: -0.5,
        cursorY1: 0.5,
        visibleMeasureCount: 1,
    };

    try {
        startScoreCursor(canvas, cursor);
        canvas.context.lineSegments.length = 0;

        updateScoreOverlay(canvas, {
            cursor: { x0: 0, y0: -0.5, x1: 0, y1: 0.5, kind: 3 },
            notes: [],
            ledgerLines: [],
        });

        assert.equal(canvas.context.lineSegments.length, 0);
        assert.equal(harness.animationFrames.length, 1);

        harness.animationFrames.shift().callback();

        assert.ok(canvas.context.lineSegments.some(segment => segment.x === 320));
    } finally {
        await harness.dispose();
    }
});

for (const [mode, isLightMode] of [["dark", false], ["light", true]]) {
    test(`a ${mode} wrong key stands beside its note's head with its sign, in the wrong-pitch style`, async () => {
        const harness = await createScoreCursorHarness(0);
        const canvas = harness.createCanvas();

        try {
            render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] }, false, false, undefined, isLightMode);
            updateScoreOverlay(canvas, {
                notes: [],
                ledgerLines: [],
                wrongKeys: [{ x: 0, y: 0, accidental: "♯", ledgerLineYs: [0.1] }],
            });
            harness.animationFrames.shift().callback();

            // 640 x 240 canvas with no staff lines: an 11 px staff space, x 0 at 320 px, y 0 at 120 px. The note it was
            // graded against has its head there, 6.6 px either side.
            const context = canvas.context;
            const wrongColor = isLightMode ? "#a21a1e" : verdictColors[1];
            const head = context.ellipseCalls.at(-1);
            const headLeft = head[0] - head[2];
            const sign = drawnSigns(context).find(({ text }) => text === "♯");
            assert.equal(context.ellipseStyles.at(-1), wrongColor);
            assert.equal(sign.fillStyle, wrongColor);
            assert.ok(sign.left >= 320 + 6.6, "the sign is clear of the written head");
            assert.ok(sign.right <= headLeft, "the sign stands before the wrong key's head");
            assertClose(sign.top, 120 - (1.376 * 11), "the sign's top");
            assert.equal(head[1], 120);
            const crossLines = context.lineSegments.filter(segment =>
                segment.strokeStyle === wrongColor && segment.x > head[0] && segment.y !== segment.y1);
            assert.equal(crossLines.length, 2, "the wrong-pitch cross");
            const ledger = context.lineSegments.find(segment => segment.y === segment.y1 && segment.strokeStyle === wrongColor);
            assert.ok(ledger.x < head[0] && ledger.x1 > head[0], "its ledger line runs through its own head");
        } finally {
            await harness.dispose();
        }
    });
}

test("a played bar draws a translucent band between solid edges at its press and release", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();

    try {
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] });
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{ x0: -0.5, x1: 0, y: 0, hasStart: true, hasEnd: true }],
        });
        harness.animationFrames.shift().callback();

        // 640 x 240 canvas with no staff lines: an 11 px staff space, x -0.5 at 169 px, x 0 at 320 px, y 0 at 120 px. The
        // band is a step (half a staff space) less a pixel tall, 4.5 px, and its edges are as tall.
        const band = canvas.context.fillRects.find(rectangle => rectangle.fillStyle === "rgba(34, 211, 238, 0.4)");
        assert.deepEqual(band.args.map(value => Math.round(value * 100) / 100), [169, 117.75, 151, 4.5]);
        const edges = canvas.context.fillRects.filter(rectangle => rectangle.fillStyle === "#22d3ee");
        assert.deepEqual(edges.map(edge => edge.args[0] + (edge.args[2] / 2)), [169, 320]);
        assert.ok(edges.every(edge => Math.abs(edge.args[3] - 4.5) < 1e-9));
    } finally {
        await harness.dispose();
    }
});

for (const staffSpace of [7.5, 11, 30]) {
    test(`played bars a step apart keep a clear pixel between them with a ${staffSpace} px staff space`, async () => {
        const harness = await createScoreCursorHarness(0);
        const canvas = harness.createCanvas();
        // On a 240 px canvas a scene unit is 102 px tall; two staff lines this far apart set the staff space.
        const staffLineGap = staffSpace / 102;
        const staffLines = [0, staffLineGap].map(y => ({ x0: -1, y0: y, x1: 1, y1: y, kind: staffLineKind }));
        const step = staffLineGap / 2;

        try {
            render(canvas, { kind: 0, lines: staffLines, glyphs: [], notes: [] });
            updateScoreOverlay(canvas, {
                notes: [],
                ledgerLines: [],
                playedBars: [0, step].map(y => ({ x0: -0.5, x1: 0, y, hasStart: true, hasEnd: true })),
            });
            harness.animationFrames.shift().callback();

            const playedRects = canvas.context.fillRects.filter(
                rectangle => ["rgba(34, 211, 238, 0.4)", "#22d3ee"].includes(rectangle.fillStyle));
            // The lower bar is centred on 120 px, the upper one a step (half a staff space) above it.
            const isLower = rectangle => rectangle.args[1] + (rectangle.args[3] / 2) > 120 - (staffSpace / 4);
            const lowerBarTop = Math.min(...playedRects.filter(isLower).map(r => r.args[1]));
            const upperBarBottom = Math.max(...playedRects.filter(r => !isLower(r)).map(r => r.args[1] + r.args[3]));
            assert.ok(lowerBarTop - upperBarBottom >= 1 - 1e-9, `${lowerBarTop - upperBarBottom} px between the bars`);
            const band = playedRects.find(rectangle => rectangle.fillStyle === "rgba(34, 211, 238, 0.4)");
            assert.ok(band.args[3] <= staffSpace * 0.45 + 1e-9, "never taller than 0.45 staff space");
        } finally {
            await harness.dispose();
        }
    });
}

for (const [mode, isLightMode, solid, band] of [
    ["dark", false, "#ea6a64", "rgba(234, 106, 100, 0.4)"],
    ["light", true, "#a21a1e", "rgba(162, 26, 30, 0.35)"],
]) {
    test(`a wrong key's played bar, edges, band and ledger lines, takes the ${mode} wrong-pitch colour`, async () => {
        const harness = await createScoreCursorHarness(0);
        const canvas = harness.createCanvas();

        try {
            render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] }, false, false, undefined, isLightMode);
            updateScoreOverlay(canvas, {
                notes: [],
                ledgerLines: [],
                playedBars: [{ x0: -0.5, x1: 0, y: 0, hasStart: true, hasEnd: true, ledgerLineYs: [0], isWrongPitch: true }],
            });
            harness.animationFrames.shift().callback();

            assert.equal(canvas.context.fillRects.filter(rectangle => rectangle.fillStyle === band).length, 1);
            assert.equal(canvas.context.fillRects.filter(rectangle => rectangle.fillStyle === solid).length, 2);
            assert.equal(canvas.context.lineSegments.filter(segment => segment.strokeStyle === solid).length, 1);
        } finally {
            await harness.dispose();
        }
    });
}

test("a played bar's accidental stands just before its press, at a note accidental's size and in the bar's colour", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();

    try {
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] });
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{ x0: -0.5, x1: 0, y: 0, hasStart: true, hasEnd: true, isWrongPitch: true, accidental: "♯" }],
        });
        harness.animationFrames.shift().callback();

        const sign = drawnSigns(canvas.context).find(({ text }) => text === "♯");
        assert.equal(sign.fillStyle, "#ea6a64");
        // With an 11 px staff space. Its ink ends 2 px before the press edge's left side at 168 px.
        assertClose(sign.bottom - sign.top, 2.732 * 11, "the sign's height");
        assertClose(sign.right, 166, "the sign's right edge");
    } finally {
        await harness.dispose();
    }
});

test("a played bar draws its own ledger lines in its colour, centred on its press", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();

    try {
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] });
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{ x0: -0.5, x1: 0, y: 0, hasStart: true, hasEnd: true, ledgerLineYs: [0, 0.1] }],
        });
        harness.animationFrames.shift().callback();

        // An 11 px staff space: a ledger line is two staff spaces wide, centred on the press at 169 px.
        const ledgers = canvas.context.lineSegments.filter(segment => segment.strokeStyle === "#22d3ee");
        assert.equal(ledgers.length, 2);
        assert.ok(ledgers.every(segment => segment.x === 158 && segment.x1 === 180));
        assert.equal(ledgers[0].y, 120);
    } finally {
        await harness.dispose();
    }
});

const playedBarBandStyle = "rgba(34, 211, 238, 0.4)";
const playedBarBands = context => context.fillRects
    .filter(rectangle => rectangle.fillStyle === playedBarBandStyle)
    .map(({ args: [x, , width] }) => [x, x + width]);

test("a held played bar grows with the score cursor, a few copied columns a frame, and stops at its barline", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });
    // Two measures across the row: beat 0.5 stands at 128.61 px, beat 1 at 160.7, beat 2 at 224.87 and beat 4, the
    // barline, at 353.22. The band is centered on 120 px.
    const beatX = beat => mapScoreNotationBeatToX(beat, 4, 0, 2);
    const frameAt = time => {
        harness.audioContext.currentTime = time;
        harness.animationFrames.shift().callback();
        return takeRepaints(canvas);
    };

    try {
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] });
        startScoreCursor(canvas, { ...playingCursor, completionSeconds: 10, visibleMeasureCount: 2 });
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{ x0: beatX(0.5), x1: beatX(4), y: 0, hasStart: true, hasEnd: false, growStartBeat: 0.5, growEndBeat: 4 }],
        });
        takeRepaints(canvas);

        assert.deepEqual(frameAt(1), ["everything"], "the press");
        const [[bandStart, bandEnd]] = playedBarBands(canvas.context);
        assert.equal(bandStart.toFixed(2), "128.61", "the band starts at the press");
        assert.equal(bandEnd, 161);

        const [[x, top, width, height]] = frameAt(2);
        assert.deepEqual([x, width], [161, 225 - 161]);
        assert.ok(top <= 118 && top + height >= 122, "the copy holds the whole band");
        const [[layerBandStart, layerBandEnd]] = playedBarBands(harness.scoreLayers.at(-1).context);
        assert.equal(layerBandStart, 161, "the copied band goes on where the drawn one ended");
        assert.equal(layerBandEnd.toFixed(2), "353.22", "the band stops at the barline");

        assert.deepEqual(frameAt(4.5).map(([left, , copied]) => [left, left + copied]), [[225, 354]]);
        assert.deepEqual(frameAt(4.6), [], "the band is full");
        assert.equal(playedBarBands(canvas.context).length, 1, "only the press drew the band on the canvas itself");
    } finally {
        await harness.dispose();
    }
});

test("a held played bar stands at its full length once the run is over", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas({ style: {} });

    try {
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] });
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{ x0: -0.5, x1: 0.5, y: 0, hasStart: true, hasEnd: false, growStartBeat: 0.5, growEndBeat: 4 }],
        });
        harness.animationFrames.shift().callback();

        assert.deepEqual(playedBarBands(canvas.context), [[169, 471]]);
    } finally {
        await harness.dispose();
    }
});

test("a key held through a playing note fills the note's length bar over its own band", async () => {
    const harness = await createScoreCursorHarness(1.25);
    const canvas = harness.createCanvas({ style: {} });

    try {
        render(canvas, lengthBarScene([oneMeasureBar]), false, false);
        startScoreCursor(canvas, oneMeasureCursor);
        updateScoreOverlay(canvas, {
            notes: [],
            ledgerLines: [],
            playedBars: [{
                x0: oneMeasureBar.x0, x1: mapScoreNotationBeatToX(4, 4, 0, 1), y: 0.2,
                hasStart: true, hasEnd: false, growStartBeat: 1, growEndBeat: 4,
            }],
        });
        harness.animationFrames.shift().callback();
        takeRepaints(canvas);

        harness.audioContext.currentTime = 1.5;
        harness.animationFrames.shift().callback();

        assert.deepEqual(takeRepaints(canvas).map(([x, , width]) => [x, x + width]), [[257, 289]]);
        const layer = harness.scoreLayers.at(-1).context;
        assert.equal(playedBarBands(layer).length, 1);
        assert.equal(layer.fillCalls.filter(call => call.compositeOperation === "color-dodge").length, 1);
    } finally {
        await harness.dispose();
    }
});

test("practice feedback reuses the score layer's backing store at the same size", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    try {
        render(canvas, createEditableScoreScene([{ x: 0, y: 0, isFilled: true }]));
        const layer = harness.scoreLayers[0];
        let resets = 0;
        for (const dimension of ["width", "height"]) {
            const size = layer[dimension];
            Object.defineProperty(layer, dimension, { get: () => size, set: () => resets++ });
        }
        updateScoreOverlay(canvas, { feedback: [{ noteIndex: 0, isActive: true }] });
        harness.animationFrames.shift().callback();
        assert.equal(resets, 0);
        assert.ok(layer.context.ellipseStyles.includes("#22d3ee"));
    } finally {
        await harness.dispose();
    }
});

test("practice feedback recolors the cached score and clears on reset", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const notes = [
        { x: 0, y: 0, label: "C#4", labelY: -0.5, isFilled: true },
        { x: 0.1, y: 0, label: "D4", labelY: -0.5, isFilled: true },
    ];
    const glyphs = [{ kind: accidentalGlyphKind, text: "♯", x: -0.1, y: 0 }];
    const overlay = { notes: [], ledgerLines: [] };
    const scene = { kind: 0, lines: [], glyphs, notes };

    try {
        render(canvas, scene);
        const context = harness.scoreLayers[0].context;
        const initialMeasurements = context.measureTextCalls;
        const accidentalColor = () => drawnSigns(context).findLast(({ text }) => text === "♯").fillStyle;

        updateScoreOverlay(canvas, {
            ...overlay,
            feedback: [{ noteIndex: 0, accidentalGlyphIndex: 0, isActive: true }],
        });
        assert.equal(accidentalColor(), "#e2e8f0");
        harness.animationFrames.shift().callback();
        assert.equal(accidentalColor(), "#22d3ee");
        assert.ok(context.ellipseStyles.includes("#22d3ee"));
        assert.equal(context.measureTextCalls, initialMeasurements);

        updateScoreOverlay(canvas, overlay);
        harness.animationFrames.shift().callback();
        assert.equal(accidentalColor(), "#e2e8f0");
        assert.equal(context.measureTextCalls, initialMeasurements);
    } finally {
        await harness.dispose();
    }
});

test("score-only canvas owns independent resize, scene cache, and disposal state", () => {
    withCanvasMocks(({ createdCanvases, observers }) => {
        const primaryCanvas = new FakeCanvas();
        const waveformCanvas = new FakeCanvas();
        const spectrumCanvas = new FakeCanvas();
        const secondaryCanvas = new FakeCanvas();

        try {
            initialize(primaryCanvas, waveformCanvas, spectrumCanvas, { spectrumVisibleBinCount: 32 });
            initializeScoreCanvas(secondaryCanvas);
            render(primaryCanvas, {
                kind: 0,
                lines: [{ x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 }],
                glyphs: [],
                notes: [],
            });
            render(secondaryCanvas, {
                kind: 0,
                lines: [
                    { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
                    { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
                ],
                glyphs: [],
                notes: [],
            });

            assert.deepEqual(observers[0].observed, [primaryCanvas, primaryCanvas.sheet, waveformCanvas, spectrumCanvas]);
            assert.deepEqual(observers[1].observed, [secondaryCanvas, secondaryCanvas.sheet]);
            assert.equal(createdCanvases[0].context.strokeCalls, 1);
            assert.equal(createdCanvases[1].context.strokeCalls, 2);

            dispose(secondaryCanvas);
            assert.equal(observers[1].isDisconnected, true);
            assert.equal(observers[0].isDisconnected, false);
        } finally {
            dispose(secondaryCanvas);
            dispose(primaryCanvas);
        }
    });
});

const inkOf = ({ contours }) => {
    const points = contours.flat();
    const [xs, ys] = [points.map(point => point.x), points.map(point => point.y)];
    return { left: Math.min(...xs), right: Math.max(...xs), top: Math.min(...ys), bottom: Math.max(...ys) };
};

for (const [name, kind, texts] of [
    ["fermatas", 4, ["𝄐", "𝄑"]],
    ["articulations", 6, ["●", "–", ">", "^", "▾", "𝄒", "𝄓"]],
    ["ornaments", 7, ["tr", "𝆗", "𝆘", "𝆜𝆠𝆝", "𝆜𝆝", "𝆜𝆜𝆝"]],
]) {
    test(`${name} are drawn from their engraved outlines, centred on their places, without any font`, () => {
        for (const text of texts) {
            const context = renderGrandStaffScene(
                { ...repeatSignScene(barlineKind, 0.5), glyphs: [{ text, x: 0, y: 0, kind, height: 0.1 }] }, 928);
            const ink = inkOf(context.filledPolygonCalls[0]);
            const { width, top, bottom } = grandStaffMarks[text];

            assert.deepEqual(context.fillTextCalls, [], text);
            assertClose((ink.left + ink.right) / 2, signPixelX(0), `${text}'s centre`);
            assertClose((ink.top + ink.bottom) / 2, signPixelY(0), `${text}'s height on the canvas`);
            assertClose(ink.right - ink.left, width * signStaffSpace, `${text}'s width`);
            assertClose(ink.bottom - ink.top, (bottom - top) * signStaffSpace, `${text}'s size`);
        }
    });
}

test("a rest stands on the line that it belongs to, whatever its shape", () => {
    // The scene has a whole and a half rest a quarter of a space off that line, and the others on the middle line.
    for (const [text, edge, offset] of [["𝄻", "top", -0.25], ["𝄼", "bottom", 0.25], ["𝄽", "top", -1.548], ["𝄿", "bottom", 2.04]]) {
        const context = renderGrandStaffScene(
            { ...repeatSignScene(barlineKind, 0.5), glyphs: [{ text, x: 0, y: 0, kind: restGlyphKind, height: 0.2 }] }, 928);
        const ink = inkOf(context.filledPolygonCalls[0]);

        assert.deepEqual(context.fillTextCalls, [], text);
        assertClose((ink.left + ink.right) / 2, signPixelX(0), `${text}'s centre`);
        assertClose(ink[edge], signPixelY(0) + (offset * signStaffSpace), `${text}'s ${edge}`);
    }
});

test("a tuplet's and an octave line's numerals are bold italics, and the tuplet's are little taller than a staff space", () => {
    const context = renderGrandStaffScene({
        ...repeatSignScene(barlineKind, 0.5),
        glyphs: [
            { text: "3", x: 0, y: 0.6, kind: 5 },
            { text: "8va", x: 0.2, y: 0.6, kind: octaveShiftNumeralGlyphKind },
        ],
        tupletBrackets: [{ x0: -0.4, x1: -0.1, y: 0.6, text: "3" }],
    }, 928);

    for (const { args: [text], font } of context.fillTextCalls) {
        assert.match(font, /^italic bold [\d.]+px 'PianoER Notation'/, text);
    }
    const sizes = context.fillTextCalls.map(({ font }) => Number.parseFloat(/([\d.]+)px/.exec(font)[1]));
    assert.equal(sizes.length, 3);
    // Digits of a serif font are about 0.7 of its size tall.
    for (const size of [Math.min(...sizes)]) {
        assert.ok(size * 0.7 >= signStaffSpace && size * 0.7 <= 1.3 * signStaffSpace, `${size} px`);
    }
});

test("grand staff draws octave-shift lines dashed and resets the dash pattern", () => {
    const scoreContext = renderGrandStaffScene({
        kind: 0,
        lines: [{ x0: -0.4, y0: 0.6, x1: 0.4, y1: 0.6, kind: octaveShiftLineKind }],
        glyphs: [],
        notes: [],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    assert.equal(scoreContext.lineDashCalls.length, 2);
    assert.ok(scoreContext.lineDashCalls[0].length > 0);
    assert.deepEqual(scoreContext.lineDashCalls[1], []);
});

test("grand staff colors an accidental glyph to match its note", () => {
    const scoreContext = renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [
            { text: "𝄞", x: -0.87, y: 0.2, kind: 0, height: 0.4 },
            { text: "♯", x: -0.5, y: 0.2, kind: 1, height: 0.1 },
            { text: "♯", x: -0.3, y: 0.2, kind: 1, height: 0.1, isActive: true },
            { text: "♯", x: -0.1, y: 0.2, kind: 1, height: 0.1, verdict: 0 },
        ],
        notes: [],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    const [clef, ...accidentals] = drawnSigns(scoreContext);
    assert.equal(clef.fillStyle, "#e2e8f0"); // clef stays off-white
    assert.equal(accidentals[0].fillStyle, "#e2e8f0"); // default note in the notation's own ink
    assert.equal(accidentals[1].fillStyle, "#22d3ee"); // active note cyan
    assert.equal(accidentals[2].fillStyle, "#5ed99e"); // Verdict.Correct
});

test("grand staff verdict feedback colors keep each category distinct", () => {
    const feedbackColors = [
        verdictColors[0], // Correct
        verdictColors[1], // Wrong pitch
        verdictColors[2], // Early / late
        verdictColors[4], // Too short / long
        verdictColors[6], // Missed
        verdictColors[7], // Extra
    ];

    assert.equal(new Set(feedbackColors).size, feedbackColors.length);
    assert.equal(verdictColors[7], "#ed8ec0");
});

// WCAG 2.2 contrast ratio and the CSS Color 4 Oklab distance (deltaEOK), to check the palettes as a reader sees them.
function hexToLinearRgb(hex) {
    return [1, 3, 5].map(index => {
        const channel = Number.parseInt(hex.slice(index, index + 2), 16) / 255;
        return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
    });
}

function contrastRatio(first, second) {
    const luminance = hex => {
        const [red, green, blue] = hexToLinearRgb(hex);
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
    };
    const [lighter, darker] = [luminance(first), luminance(second)].sort((a, b) => b - a);
    return (lighter + 0.05) / (darker + 0.05);
}

function oklabDistance(firstLinear, secondLinear) {
    const toOklab = ([red, green, blue]) => {
        const l = Math.cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue);
        const m = Math.cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue);
        const s = Math.cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue);
        return [
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
        ];
    };
    const [first, second] = [toOklab(firstLinear), toOklab(secondLinear)];
    return Math.hypot(first[0] - second[0], first[1] - second[1], first[2] - second[2]);
}

// Lightness, chroma and hue (degrees) in Oklch.
function toOklch([red, green, blue]) {
    const l = Math.cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue);
    const m = Math.cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue);
    const s = Math.cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue);
    const a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
    const b = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
    return [
        0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
        Math.hypot(a, b),
        ((Math.atan2(b, a) * 180) / Math.PI + 360) % 360,
    ];
}

// What a canvas shows when a tint is painted with a blending composite operation over an opaque color.
function blendHex(operation, tint, base) {
    const channels = hex => [1, 3, 5].map(index => Number.parseInt(hex.slice(index, index + 2), 16) / 255);
    const blend = {
        multiply: (top, bottom) => top * bottom,
        screen: (top, bottom) => 1 - ((1 - top) * (1 - bottom)),
        "color-dodge": (top, bottom) => Math.min(1, bottom / (1 - top)),
    }[operation];
    const [tintChannels, baseChannels] = [channels(tint), channels(base)];
    return `#${tintChannels.map((top, index) => Math.round(blend(top, baseChannels[index]) * 255)
        .toString(16).padStart(2, "0")).join("")}`;
}

// Deuteranopia (the most common color vision deficiency) at full severity: Machado, Oliveira and Fernandes (2009).
function asDeuteranope([red, green, blue]) {
    return [
        [0.367322, 0.860646, -0.227968],
        [0.280085, 0.672501, 0.047413],
        [-0.011820, 0.042940, 0.968881],
    ].map(row => Math.min(1, Math.max(0, row[0] * red + row[1] * green + row[2] * blue)));
}

for (const [mode, isLightMode, canvasBackground] of [["dark", false, "#0d0a1c"], ["light", true, "#ffffff"]]) {
    test(`grand staff ${mode} note colors stand out from the canvas and from each other`, () => {
        // One head per meaning in the legend. Late and Too long share Early's and Too short's colors. The next note is
        // last because active heads are drawn after all the others.
        const meanings = [
            ["Other score note", {}],
            ["Correct", { verdict: 0 }],
            ["Wrong pitch", { verdict: 1 }],
            ["Early / late", { verdict: 2 }],
            ["Too short / long", { verdict: 4 }],
            ["Missed", { verdict: 6 }],
            ["Extra", { verdict: 7 }],
            ["Next note", { isActive: true }],
        ];
        const context = renderGrandStaffScene(
            reviewMarkScene(meanings.map(([, state], index) => ({ x: -0.7 + index * 0.2, y: 0, ...state }))),
            640,
            240,
            undefined,
            isLightMode);
        const colors = context.ellipseStyles;
        assert.equal(colors.length, meanings.length);

        // WCAG 1.4.11: graphics that carry meaning keep at least 3:1 against what is around them.
        meanings.forEach(([meaning], index) => assert.ok(
            contrastRatio(colors[index], canvasBackground) >= 3,
            `${meaning} ${colors[index]} on ${canvasBackground}`));
        // Every meaning keeps its own clearly different color.
        for (let first = 0; first < meanings.length; first++) {
            for (let second = first + 1; second < meanings.length; second++) {
                const distance = oklabDistance(hexToLinearRgb(colors[first]), hexToLinearRgb(colors[second]));
                assert.ok(
                    distance >= 0.1,
                    `${meanings[first][0]} ${colors[first]} and ${meanings[second][0]} ${colors[second]}: ${distance}`);
            }
        }
        // Right and wrong key still differ for a reader without green-red vision, by lightness and blue.
        const [correct, wrongPitch] = [colors[1], colors[2]].map(color => asDeuteranope(hexToLinearRgb(color)));
        assert.ok(oklabDistance(correct, wrongPitch) >= 0.06, `Correct and Wrong pitch as a deuteranope sees them`);
    });
}

// Early and Late share a color, as do Too short and Too long: each grade's own mark beside its head tells them apart.
test("every grade has a mark of its own, including correct notes", () => {
    const kinds = verdictMarks.map((_, verdict) => getGradeMark(verdict, 100, 50, 10).kind);

    assert.equal(kinds[0], "check");
    assert.equal(new Set(kinds).size, verdictMarks.length);
    const mark = getGradeMark(0, 100, 50, 10);
    assert.equal(mark.segments.length, 2);
    assert.deepEqual(mark.segments[0].slice(2), mark.segments[1].slice(0, 2));
    assert.ok(mark.segments[0][1] < mark.segments[0][3]);
    assert.ok(mark.segments[1][1] > mark.segments[1][3]);
});

test("an early mark points left and a late one right, both clear of the head", () => {
    const headRight = 100;
    const [early, late] = [2, 3].map(verdict => getGradeMark(verdict, headRight, 50, 10));
    const tipX = mark => mark.polygon.find(([, y]) => y === 50)[0];
    const baseX = mark => mark.polygon.find(([, y]) => y !== 50)[0];

    assert.ok(tipX(early) < baseX(early), "early points back, to the left");
    assert.ok(tipX(late) > baseX(late), "late points on, to the right");
    for (const mark of [early, late]) {
        assert.ok(Math.min(...mark.polygon.map(([x]) => x)) >= headRight + 2, "air between the head and its mark");
    }
});

test("a too-long mark reaches further from its head than a too-short one", () => {
    const [short, long] = [4, 5].map(verdict => getGradeMark(verdict, 100, 50, 10));
    const tickX = mark => mark.segments.find(([x0, , x1]) => x0 === x1)[0];

    assert.ok(tickX(long) - 100 >= 2 * (tickX(short) - 100));
});

test("grade marks are sized in staff spaces, with a pixel floor for a small canvas", () => {
    const width = mark => Math.max(...mark.segments.flatMap(([x0, , x1]) => [x0, x1])) -
        Math.min(...mark.segments.flatMap(([x0, , x1]) => [x0, x1]));
    const [small, large, tiny] = [8, 16, 2].map(staffSpace => getGradeMark(1, 0, 0, staffSpace));

    assert.ok(Math.abs(width(large) - (2 * width(small))) < 1e-9);
    assert.ok(width(tiny) >= 4, "still readable when the staff is tiny");
    assert.ok(large.lineWidth > small.lineWidth);
});

for (const [mode, isLightMode, palette] of [["dark", false, verdictColors], ["light", true, undefined]]) {
    test(`grand staff ${mode} draws a late note's wedge and a wrong one's cross in their grade colors`, () => {
        const context = renderGrandStaffScene(
            reviewMarkScene([{ x: -0.3, y: 0, verdict: 3 }, { x: 0.3, y: 0, verdict: 1 }]),
            640,
            240,
            undefined,
            isLightMode);
        const [lateColor, wrongColor] = context.ellipseStyles;

        assert.equal(context.fillCalls.filter(call => call.fillStyle === lateColor).length, 2, "the head and its wedge");
        const crossLines = context.lineSegments.filter(segment =>
            segment.strokeStyle === wrongColor && segment.x !== segment.x1 && segment.y !== segment.y1);
        assert.equal(crossLines.length, 2);
        if (palette) {
            assert.deepEqual([lateColor, wrongColor], [palette[3], palette[1]]);
        }
    });
}

test("a missed note's head is drawn hollow and dashed, and the dash is put away after it", () => {
    const context = renderGrandStaffScene(reviewMarkScene([{ x: 0, y: 0, verdict: 6 }]));

    assert.equal(context.fillCalls.length, 0, "a missed head is not filled");
    assert.ok(context.lineDashCalls.some(pattern => pattern.length === 2), "a dashed outline");
    assert.deepEqual(context.lineDashCalls.at(-1), [], "the dash is cleared for whatever is drawn next");
});

test("grand staff draws score beams", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [],
        notes: [],
        beams: [{ x0: -0.5, y0: 0.2, x1: 0.5, y1: 0.3, count: 1, stemDirection: 0 }],
        shouldClipNotesAtClefs: false,
    });

    assert.equal(context.filledPolygonCalls.length, 1);
});

test("grand staff offsets a secondary beam from its primary", () => {
    const renderBeam = (level) => renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [],
        notes: [],
        beams: [{ x0: -0.5, y0: 0.2, x1: 0.5, y1: 0.3, count: 1, stemDirection: 0, level }],
        shouldClipNotesAtClefs: false,
    });

    const primary = renderBeam(0).lineSegments[0];
    const secondary = renderBeam(1).lineSegments[0];

    // The staff space is the 11 px default.
    assertClose(secondary.y - primary.y, 0.75 * 11, "the second beam's distance");
});

// The stub canvas has no staff lines, so its staff space is the 11 px default.
const hookStaffSpace = 11;
const renderBeamSegment = (beam, width) => renderGrandStaffScene({
    kind: 0,
    lines: [],
    glyphs: [],
    notes: [],
    beams: [{ y0: 0.2, y1: 0.3, count: 1, stemDirection: 0, level: 1, ...beam }],
    shouldClipNotesAtClefs: false,
}, width).lineSegments[0];

// The two staff lines 0.0738 apart make a staff space of 7.5276 px on a canvas 240 px high.
const graceStaffSpace = 0.0738 * 102;
const graceChord = overrides => ({
    heads: [{ y: 0, isDisplaced: false, accidental: null }],
    ledgerLineYs: [],
    stemDirection: 0,
    stemEndY: 2.1 * 0.0738,
    strokeCount: 1,
    isBeamedToNext: false,
    hasSlash: false,
    ...overrides,
});

function graceScene(chords, { notes = [], glyphs = [], slurs = [], lines = [], group = {} } = {}) {
    return {
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.0738, x1: 0.8, y1: 0.0738, kind: staffLineKind },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: staffLineKind },
            ...lines,
        ],
        glyphs,
        slurs,
        notes: [{ x: 0, y: 0, isFilled: true, hasStem: true, stemDirection: 1, label: "" }, ...notes],
        beams: [],
        graceGroups: [{ anchorX: 0, isBeforeBarline: false, chords, ...group }],
    };
}

// The heads of a rendered scene from left to right, the small ones apart from the others.
function headsOf(context) {
    const heads = context.ellipseCalls.map(([x, y, radiusX, radiusY, rotation]) => {
        const reach = Math.hypot(radiusX * Math.cos(rotation), radiusY * Math.sin(rotation));
        return { x, y, radiusX, left: x - reach, right: x + reach };
    }).sort((first, second) => first.x - second.x);
    const largest = Math.max(...heads.map(head => head.radiusX));
    return { grace: heads.filter(head => head.radiusX < largest), main: heads.filter(head => head.radiusX === largest) };
}

// The main note's own stem is 3.5 staff spaces long.
const graceStemsOf = context => context.strokedLines.filter(line =>
    line.x === line.x1 && Math.abs(line.y1 - line.y) < 3.2 * graceStaffSpace);
const slashesOf = context => context.strokedLines.filter(line => line.x1 > line.x && line.y1 < line.y);

test("a grace note has 0.6 of the size of its main note and stands before it with a flag and a slash", () => {
    const context = renderGrandStaffScene(graceScene([graceChord({ hasSlash: true })]));
    const { grace: [head], main: [main] } = headsOf(context);
    const [stem] = graceStemsOf(context);
    const [slash] = slashesOf(context);
    const flag = boundsOf(context.filledPolygonCalls[0].contours[0]);

    assertClose(head.radiusX, main.radiusX * 0.6, "size");
    // Measured in the book: 2.44 from left edge to left edge, a little less here.
    assert.ok(Math.abs(((main.left - head.left) / graceStaffSpace) - 2.35) < 0.15, `${(main.left - head.left) / graceStaffSpace}`);
    assertClose(stem.y1, signPixelY(2.1 * 0.0738), "stem end");
    assertClose(stem.x + (stem.lineWidth / 2), head.right, "the stem is flush with its head");
    assert.ok(flag.left >= stem.x - 0.01 && flag.right < main.left - graceStaffSpace, "flag");
    assert.ok(slash.x < stem.x && slash.x1 > stem.x && slash.y1 > stem.y1 && slash.y < head.y, "the slash runs through the stem");
});

test("beamed grace notes stand close together under thin gray beams", () => {
    const chords = [0, 1, 2].map(index => graceChord({
        heads: [{ y: index * 0.0369, isDisplaced: false, accidental: null }],
        stemEndY: (2.8 + (0.15 * index)) * 0.0738,
        strokeCount: 2,
        isBeamedToNext: index < 2,
    }));
    const context = renderGrandStaffScene(graceScene(chords));
    const { grace, main: [main] } = headsOf(context);
    const stems = graceStemsOf(context);
    const beams = context.filledPolygonCalls;

    assert.equal(grace.length, 3);
    assert.ok(Math.abs(((grace[1].x - grace[0].x) / graceStaffSpace) - 1.25) < 0.01, "from head to head");
    assertClose(grace[2].x - grace[1].x, grace[1].x - grace[0].x, "from head to head");
    assert.ok(Math.abs(((main.left - grace[2].left) / graceStaffSpace) - 1.3) < 0.1, "to the main note");
    assert.equal(beams.length, 2);
    assert.deepEqual(new Set(beams.map(beam => beam.fillStyle)), new Set(["#64748b"]));
    const [topLeft, topRight, , bottomLeft] = beams[0].contours[0];
    assertClose(topLeft.x, stems[0].x - (stems[0].lineWidth / 2), "from the first stem");
    assertClose(topRight.x, stems[2].x + (stems[2].lineWidth / 2), "to the last stem");
    assertClose(bottomLeft.y - topLeft.y, 0.3 * graceStaffSpace, "thickness");
    assertClose(beams[1].contours[0][0].y - topLeft.y, 0.45 * graceStaffSpace, "distance");
    for (const stem of stems) {
        const progress = (stem.x - topLeft.x) / (topRight.x - topLeft.x);
        assert.ok(Math.abs(stem.y1 - (topLeft.y + (progress * (topRight.y - topLeft.y)))) < 0.05, "stems end at the beam");
    }
});

test("a slash through beamed grace notes crosses their first stem only", () => {
    const beamed = [true, false].map(isFirst => graceChord({ strokeCount: 2, isBeamedToNext: isFirst, hasSlash: isFirst }));
    const context = renderGrandStaffScene(graceScene(beamed));
    const [first, second] = graceStemsOf(context);
    const slashes = slashesOf(context);

    assert.equal(slashes.length, 1);
    assert.ok(slashes[0].x < first.x && slashes[0].x1 > first.x && slashes[0].x1 < second.x);
});

test("a grace chord shares one stem, with a 2nd on its other side and signs in columns", () => {
    const context = renderGrandStaffScene(graceScene([graceChord({
        heads: [
            { y: 0, isDisplaced: false, accidental: "♯" },
            { y: 0.0369, isDisplaced: true, accidental: "♯" },
        ],
    })]));
    const { grace: [lower, upper], main: [main] } = headsOf(context);
    const [stem, ...otherStems] = graceStemsOf(context);
    const signs = context.filledPolygonCalls.filter(call => call.contours.length > 1).map(call => boundsOf(call.contours.flat()));

    assert.equal(otherStems.length, 0);
    assert.ok(Math.abs(lower.right - (stem.x + (stem.lineWidth / 2))) < 0.02);
    assert.ok(Math.abs(upper.left - (stem.x - (stem.lineWidth / 2))) < 0.02);
    assert.ok(upper.right < main.left);
    assert.equal(signs.length, 2);
    assert.ok(signs.every(sign => sign.right < lower.left));
    assert.ok(signs[0].right < signs[1].left || signs[1].right < signs[0].left, "no sign over another");
});

test("grace notes stand before the accidental of their main note", () => {
    const context = renderGrandStaffScene(graceScene([graceChord()], {
        glyphs: [{ text: "♯", x: -0.03, y: 0, kind: accidentalGlyphKind, height: 0.2, noteX: 0, anchorX: 0 }],
    }));
    const sign = boundsOf(context.filledPolygonCalls.find(call => call.contours.length > 1).contours.flat());

    assert.ok(headsOf(context).grace[0].right < sign.left);
});

test("grace notes before a barline stand clear of it", () => {
    const context = renderGrandStaffScene(graceScene([graceChord({ strokeCount: 0 })], {
        group: { anchorX: 0.4, isBeforeBarline: true },
        lines: [{ x0: 0.4, y0: 0.0738, x1: 0.4, y1: 0, kind: barlineKind }],
    }));
    const distance = mapXForTest(0.4) - headsOf(context).grace[0].right;

    assert.ok(distance > 0.4 * graceStaffSpace && distance < 0.8 * graceStaffSpace, `${distance}`);
});

test("grace notes squeeze into a tight spot without touching the note before them or each other", () => {
    const chords = [0, 1, 2].map(index => graceChord({ strokeCount: 2, isBeamedToNext: index < 2 }));
    for (const distance of [0.16, 0.13, 0.11]) {
        const context = renderGrandStaffScene(graceScene(chords, {
            notes: [{ x: -distance, y: 0, isFilled: true, hasStem: false, label: "" }],
        }));
        const { grace, main: [before, main] } = headsOf(context);
        const row = [before, ...grace, main];

        assert.equal(grace.length, 3);
        for (const [index, head] of row.slice(1).entries()) {
            assert.ok(head.left > row[index].right, `head ${index + 1} at a distance of ${distance}`);
        }
    }
});

test("grace notes follow a main note that stands left of its stem", () => {
    const scene = graceScene([graceChord()], {
        notes: [{ x: -0.016, y: -0.0369, isFilled: true, hasStem: false, stemDirection: 1, label: "" }],
        group: { anchorX: -0.016 },
    });
    scene.headShifts = [{ x: -0.016, columnX: 0, distanceInStaffSpaces: -1.15, limitX: -0.5 }];
    const { grace: [head], main: [left] } = headsOf(renderGrandStaffScene(scene, 360, 217));

    assert.ok(head.right < left.left);
});

test("the slur of a grace note runs from under its head to beside its main note's", () => {
    const context = renderGrandStaffScene(graceScene([graceChord()], {
        slurs: [{
            x0: 0, y0: 0, x1: 0, y1: 0, curveDirection: 1, stopGrace: null,
            startGrace: { group: 0, chord: 0, isAtItsMainNote: true },
        }],
    }));
    const { grace: [head], main: [main] } = headsOf(context);
    const [{ start, bezierCurves: [{ x1: endX, y1: endY }] }] = context.filledPathCalls;

    assertClose(start.x, head.x, "from the middle of the grace note");
    assertClose(start.y - head.y, 0.85 * graceStaffSpace, "under it");
    assert.ok(endX < main.left && endX > head.right, "to the left side of the main note, clear of its stem");
    assertClose(endY - main.y, 0.66 * graceStaffSpace, "beside it");
});

test("the slur of a grace note far under its main note does not run through its flag", () => {
    const context = renderGrandStaffScene(graceScene([graceChord()], {
        slurs: [{
            x0: 0, y0: 0, x1: 0, y1: 0.3, curveDirection: 1, startGrace: { group: 0, chord: 0, isAtItsMainNote: true },
        }],
    }));
    const [{ start, bezierCurves: [{ x1, y1 }] }] = context.filledPathCalls;

    assertClose((start.y - y1) / (x1 - start.x), 2, "slope");
});

const boundsOf = points => ({
    left: Math.min(...points.map(point => point.x)),
    right: Math.max(...points.map(point => point.x)),
    top: Math.min(...points.map(point => point.y)),
    bottom: Math.max(...points.map(point => point.y)),
});

for (const [label, stemDirection] of [["up", 0], ["down", 1]]) {
    test(`tremolo strokes on a stem pointing ${label} rise to the right across its middle, in the note's color`, () => {
        const tremoloY = stemDirection === 0 ? 0.1 : -0.1;
        const { context, stem, staffSpace } = renderStemmedNote({
            stemDirection, isActive: true, tremolo: { marks: 3, y: tremoloY },
        });
        const strokes = context.filledPolygonCalls.filter(call => call.contours[0].length === 4);
        const boxes = strokes.map(call => boundsOf(call.contours[0]));

        assert.equal(strokes.length, 3);
        assert.deepEqual(new Set(strokes.map(call => call.fillStyle)), new Set([stem.strokeStyle]));
        for (const [index, box] of boxes.entries()) {
            const [topLeft, topRight, bottomRight, bottomLeft] = strokes[index].contours[0];
            assertClose((box.left + box.right) / 2, stem.x, "centred on the stem");
            assertClose(box.right - box.left, 1.12 * staffSpace, "width");
            assertClose(bottomLeft.y - topLeft.y, staffSpace / 2, "thickness");
            assertClose(topLeft.y - topRight.y, 0.55 * staffSpace, "rise");
            assertClose(bottomRight.y - topRight.y, staffSpace / 2, "vertical cuts");
        }
        assertClose(boxes[1].top - boxes[0].top, 0.73 * staffSpace, "distance");
        assertClose((boxes[0].top + boxes[2].bottom) / 2, 240 - 18 - ((tremoloY + 1) * 102), "middle");
    });
}

test("tremolo strokes of a whole note are centred on its head", () => {
    const context = renderGrandStaffScene({
        kind: 0, glyphs: [], beams: [], lines: [],
        notes: [{ x: 0, y: 0, isFilled: false, isWhole: true, hasStem: false, stemDirection: 0, tremolo: { marks: 1, y: 0.2 } }],
    });
    const box = boundsOf(context.filledPolygonCalls.find(call => call.contours[0].length === 4).contours[0]);

    assertClose((box.left + box.right) / 2, context.ellipseCalls[0][0], "middle");
});

test("tremolo strokes between two stems stop short of both and keep the slope between their ends", () => {
    const beam = { x0: -0.5, y0: 0.2, x1: 0.2, y1: 0.35, count: 3, stemDirection: 0 };
    const [whole] = renderStemmedNote({}, 240, { beams: [beam] }).context.filledPolygonCalls.map(call => call.contours[0]);
    const { context, staffSpace } = renderStemmedNote({}, 240, { beams: [{ ...beam, level: 1, tremoloSpan: 1 }] });
    const strokes = context.filledPolygonCalls.map(call => call.contours[0]);
    const slopeOf = ([from, to]) => (to.y - from.y) / (to.x - from.x);

    assert.equal(strokes.length, 3);
    assertClose(boundsOf(strokes[0]).left - boundsOf(whole).left, 0.6 * staffSpace, "gap after the first stem");
    assertClose(boundsOf(whole).right - boundsOf(strokes[0]).right, 0.6 * staffSpace, "gap before the second stem");
    assertClose(slopeOf(strokes[0]), slopeOf(whole), "slope");
    assertClose(strokes[1][0].y - strokes[0][0].y, 0.75 * staffSpace, "distance");
});

test("tremolo strokes between two stems that are close together take half of the room", () => {
    const beam = { x0: 0, y0: 0.2, x1: 0.03, y1: 0.2, count: 1, stemDirection: 0 };
    const [whole] = renderStemmedNote({}, 240, { beams: [beam] }).context.filledPolygonCalls.map(call => boundsOf(call.contours[0]));
    const [stroke] = renderStemmedNote({}, 240, { beams: [{ ...beam, tremoloSpan: 1 }] })
        .context.filledPolygonCalls.map(call => boundsOf(call.contours[0]));

    assertClose(stroke.right - stroke.left, (whole.right - whole.left) / 2, "length");
});

for (const accidental of [undefined, "♯"]) {
    test(`tremolo strokes between whole notes stand clear of the heads${accidental ? " and the second one's accidental" : ""}`, () => {
        const wholeNote = x => ({ x, y: 0, isFilled: false, isWhole: true, hasStem: false, stemDirection: 0 });
        const context = renderGrandStaffScene({
            kind: 0,
            lines: [],
            glyphs: accidental
                ? [{ text: accidental, x: 0.25, y: 0, kind: accidentalGlyphKind, height: 0.2, noteX: 0.3, anchorX: 0.3 }]
                : [],
            notes: [wholeNote(-0.3), wholeNote(0.3)],
            beams: [{ x0: -0.3, y0: 0.05, x1: 0.3, y1: 0.05, count: 1, stemDirection: 0, tremoloSpan: 2 }],
        });
        const stroke = boundsOf(context.filledPolygonCalls.find(call => call.contours[0].length === 4).contours[0]);
        const [first, second] = context.ellipseCalls.filter((_, index) => index % 2 === 0);
        const signLeft = accidental
            ? Math.min(...context.filledPolygonCalls.filter(call => call.contours[0].length > 4)
                .map(call => boundsOf(call.contours.flat()).left))
            : second[0] - second[2];

        assertClose(stroke.left - (first[0] + first[2]), 0.4 * 11, "gap after the first head");
        assertClose(signLeft - stroke.right, 0.4 * 11, "gap before the second note");
    });
}

for (const width of [640, 1810]) {
    test(`a partial beam is one staff space long with room to spare on a ${width} px canvas`, () => {
        for (const direction of [1, -1]) {
            const hook = renderBeamSegment({ x0: 0, x1: 0.2 * direction, isHook: true }, width);
            const whole = renderBeamSegment({ x0: 0, x1: 0.2 * direction, isHook: false }, width);

            assert.ok(Math.abs((hook.x1 - hook.x) - (hookStaffSpace * direction)) < 1e-6);
            assert.ok(Math.abs(
                ((hook.y1 - hook.y) / (hook.x1 - hook.x)) - ((whole.y1 - whole.y) / (whole.x1 - whole.x))) < 1e-6,
            "it keeps the slope of the beam it belongs to");
        }
    });
}

test("a partial beam without room for one staff space ends where its room ends", () => {
    const hook = renderBeamSegment({ x0: 0, x1: 0.01, isHook: true }, 640);
    const room = renderBeamSegment({ x0: 0, x1: 0.01, isHook: false }, 640);

    assert.ok(room.x1 - room.x < hookStaffSpace);
    assert.deepEqual([hook.x1, hook.y1], [room.x1, room.y1]);
});

for (const [mode, isLightMode, noteColor] of [["dark", false, "#e2e8f0"], ["light", true, "#111827"]]) {
    test(`grand staff draws beams and hooks in a gray distinct from the ${mode} mode note color`, () => {
        const context = renderGrandStaffScene({
            kind: 0,
            lines: [],
            glyphs: [],
            notes: [],
            beams: [
                { x0: -0.5, y0: 0.2, x1: 0.5, y1: 0.3, count: 2, stemDirection: 0 },
                { x0: 0.5, y0: 0.3, x1: 0.56, y1: 0.31, count: 1, stemDirection: 0, level: 2 },
            ],
            shouldClipNotesAtClefs: false,
        }, 640, 240, undefined, isLightMode);

        assert.equal(context.filledPolygonCalls.length, 3, "two primary beams and one hook");
        for (const { fillStyle } of context.filledPolygonCalls) {
            const [red, green, blue] = [1, 3, 5].map(index => Number.parseInt(fillStyle.slice(index, index + 2), 16));
            assert.notEqual(fillStyle, noteColor);
            assert.ok(
                Math.max(red, green, blue) - Math.min(red, green, blue) <= 40,
                `beam color ${fillStyle} is not gray-ish`);
            assert.ok(
                Math.min(red, green, blue) >= 0x50 && Math.max(red, green, blue) <= 0xb0,
                `beam color ${fillStyle} is neither a dark nor a pale gray in ${mode} mode`);
        }
    });
}

for (const [label, isActive] of [["a note", false], ["an active note", true]]) {
    test(`grand staff paints ${label} head above the beam that runs through it`, () => {
        // The head sits on the beam line: a middle note of a slanted group is not guaranteed to clear it.
        const context = renderGrandStaffScene({
            kind: 0,
            lines: [],
            glyphs: [],
            notes: [{
                x: 0,
                y: 0.25,
                isActive,
                isFilled: true,
                hasStem: false,
                hasDot: false,
                flagCount: 0,
                label: "C4",
            }],
            beams: [{ x0: -0.5, y0: 0.2, x1: 0.5, y1: 0.3, count: 1, stemDirection: 0 }],
            shouldClipNotesAtClefs: false,
        });

        const beamIndex = context.operations.findIndex(operation => operation.kind === "line");
        const headIndex = context.operations.findIndex(operation => operation.kind === "ellipse");
        assert.ok(beamIndex >= 0 && headIndex >= 0, "the scene draws both a beam and a head");
        assert.ok(headIndex > beamIndex, `head painted at ${headIndex}, before the beam at ${beamIndex}`);
    });
}

test("grand staff paints every head above the beams, but still paints stems under them", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [],
        notes: [-0.4, 0, 0.4].map(x => ({
            x,
            y: 0.1,
            isActive: false,
            isFilled: true,
            hasStem: true,
            stemDirection: 0,
            hasDot: false,
            flagCount: 0,
            label: "C4",
        })),
        beams: [{ x0: -0.4, y0: 0.4, x1: 0.4, y1: 0.4, count: 1, stemDirection: 0 }],
        shouldClipNotesAtClefs: false,
    });

    const lastBeam = context.operations.findLastIndex(operation => operation.kind === "line");
    const firstBeam = context.operations.findIndex(operation =>
        operation.kind === "line" && operation.segment.y === operation.segment.y1);
    const headIndexes = context.operations
        .map((operation, index) => operation.kind === "ellipse" ? index : -1)
        .filter(index => index >= 0);
    const stemsBeforeBeam = context.operations.slice(0, firstBeam)
        .filter(operation => operation.kind === "line" && operation.segment.x === operation.segment.x1);

    assert.equal(headIndexes.length, 3);
    assert.equal(stemsBeforeBeam.length, 3, "every stem is painted before the beam");
    assert.ok(headIndexes.every(index => index > lastBeam), "every head follows the beam");
});

test("grand staff draws compact angled noteheads", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [],
        notes: [{
            x: 0,
            y: 0,
            isActive: false,
            isFilled: true,
            hasStem: false,
            hasDot: false,
            flagCount: 0,
            label: "C4",
        }],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    const ellipse = context.ellipseCalls[0];
    assert.equal(ellipse[2], 6.6);
    assert.equal(ellipse[3], 4.4);
    assert.equal(ellipse[4], -Math.PI / 8);
});

// One open note on a staff, with its head's two ovals (its outline and the opening cut out of it) in staff spaces.
function renderOpenHead(note = {}, { height = 240, lines = [] } = {}) {
    const context = renderGrandStaffScene(
        reviewMarkScene([{ x: 0, y: 0, isFilled: false, ...note }], {
            lines: [
                { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
                { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: 0 },
                ...lines,
            ],
        }),
        640,
        height);
    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    const [outline, opening] = context.ellipseCalls.map(([x, y, radiusX, radiusY, rotation]) => {
        const reach = (first, second) => Math.hypot(first * Math.cos(rotation), second * Math.sin(rotation));
        return {
            x, y, radiusX, radiusY, rotation,
            left: x - reach(radiusX, radiusY),
            right: x + reach(radiusX, radiusY),
            halfHeight: reach(radiusY, radiusX),
        };
    });
    return { context, staffSpace, outline, opening };
}

// How far an oval reaches from its centre in a direction.
const ovalRadiusAt = ({ radiusX, radiusY, rotation }, angle) =>
    1 / Math.hypot(Math.cos(angle - rotation) / radiusX, Math.sin(angle - rotation) / radiusY);

// The thinnest and the thickest part of the ink between a head's outline and its opening.
function getHeadStrokes({ outline, opening }) {
    const strokes = Array.from({ length: 180 }, (_, degrees) => degrees * Math.PI / 180)
        .map(angle => ovalRadiusAt(outline, angle) - ovalRadiusAt(opening, angle));
    return [Math.min(...strokes), Math.max(...strokes)];
}

for (const [value, isWhole, width, height] of [["half", false, 1.31, 1.06], ["whole", true, 1.68, 1.06]]) {
    test(`a ${value} note's head is as large as engraved, with a stroke that swells from thin to thick`, () => {
        const head = renderOpenHead({ isWhole }, { height: 480 });
        const { context, staffSpace, outline, opening } = head;

        assert.equal(context.ellipseCalls.length, 2);
        assert.deepEqual(context.fillCalls.map(call => call.fillRule), ["evenodd"], "the opening is cut out, not painted over");
        assert.ok(Math.abs(((outline.right - outline.left) / staffSpace) - width) < 0.03);
        assert.ok(Math.abs((2 * outline.halfHeight / staffSpace) - height) < 0.03);
        assert.deepEqual([opening.x, opening.y], [outline.x, outline.y]);
        const [thinnest, thickest] = getHeadStrokes(head);
        assert.ok(thinnest > 0 && thickest >= thinnest * 2.5, `the stroke goes from ${thinnest} to ${thickest} px`);
    });

    test(`a ${value} note's head stays open and unbroken on the smallest score canvas`, () => {
        // 74 px of drawable height is a 7.4 px staff space with the staff lines above, about that of a 240 px score canvas.
        const head = renderOpenHead({ isWhole }, { height: 184 });

        assert.ok(head.staffSpace < 7.5);
        assert.ok(getHeadStrokes(head)[0] >= 1 - 1e-9, "its thinnest stroke is still a pixel");
        assert.ok(2 * head.opening.radiusY >= 3, "its opening is still three pixels across");
    });
}

test("the opening of a half note rises with its head, and that of a whole note leans the other way", () => {
    const half = renderOpenHead();
    const whole = renderOpenHead({ isWhole: true });

    assert.ok(half.outline.rotation < 0 && half.opening.rotation < 0);
    assert.ok(half.opening.radiusX > 2 * half.opening.radiusY, "a slit");
    assert.ok(whole.opening.rotation > Math.PI / 4 && whole.opening.rotation < Math.PI / 2);
});

test("a whole note's head starts where a half note's does and is wider to the right only", () => {
    const half = renderOpenHead();
    const whole = renderOpenHead({ isWhole: true });

    assert.ok(Math.abs(whole.outline.left - half.outline.left) < half.staffSpace * 0.02);
    assert.ok(whole.outline.right > half.outline.right + (half.staffSpace * 0.3));
});

for (const [label, stemDirection, side] of [["up", 0, 1], ["down", 1, -1]]) {
    test(`a half note's ${label} stem stands on the ink of its head and leaves the opening free`, () => {
        for (const height of [184, 240, 480]) {
            const head = renderOpenHead({ hasStem: true, stemDirection }, { height });
            const stem = head.context.lineSegments.find(segment => segment.x === segment.x1);
            const innerEdge = side * (stem.x - head.outline.x) - (stem.lineWidth / 2);

            assert.ok(innerEdge < ovalRadiusAt(head.outline, 0), "no gap between the stem and the head");
            assert.ok(innerEdge > ovalRadiusAt(head.opening, 0), "the stem is not in the opening");
        }
    });
}

test("a missed open note keeps the dashed outline of a missed head, in its own size", () => {
    for (const isWhole of [false, true]) {
        const { context, outline } = renderOpenHead({ isWhole, verdict: 6 });
        const open = renderOpenHead({ isWhole });

        assert.equal(context.ellipseCalls.length, 1);
        assert.equal(context.fillCalls.length, 0);
        assert.equal(outline.radiusX, open.outline.radiusX);
        assert.ok(context.lineDashCalls.some(pattern => pattern.length === 2));
    }
});

test("what stands right of a whole note clears its wider head", () => {
    const staffLinesAndLedger = [{ x0: -0.065, y0: -0.1, x1: 0.065, y1: -0.1, kind: 1, isWholeNoteLedger: true }];
    const { context, outline, staffSpace } = renderOpenHead(
        { isWhole: true, hasDot: true, y: -0.1, verdict: 4 }, { lines: staffLinesAndLedger });
    const [dotX, , dotRadius] = context.arcCalls[0];
    const [mark, ledger] = [context.lineSegments.slice(2, -1), context.lineSegments.at(-1)];

    assert.ok((dotX - dotRadius) - outline.right >= staffSpace * 0.39, "its dot");
    assert.ok(mark.length > 0 && mark.every(segment => Math.min(segment.x, segment.x1) > dotX + dotRadius), "its grade mark");
    const [leftEnd, rightEnd] = [outline.left - ledger.x, ledger.x1 - outline.right].map(end => end / staffSpace);
    assert.ok(leftEnd > 0.2 && Math.abs(leftEnd - rightEnd) < 0.03, `its ledger line, ${leftEnd} left and ${rightEnd} right`);
});

test("a review ring and the selection ring go round a whole note's own head", async () => {
    const { context, outline } = renderOpenHead({ isWhole: true, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 });
    const [ring] = ringsOf(context);
    assert.ok(ring.x + (ring.lineWidth / 2) < outline.left && ring.x + ring.width - (ring.lineWidth / 2) > outline.right);

    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    const address = { measureIndex: 0, noteIndex: 0 };
    try {
        render(canvas, createEditableScoreScene([{ x: 0, y: 0, isWhole: true, address }]), false, false, address);
        const [selection] = canvas.context.ellipseCalls;
        assert.ok(Math.abs(selection[0] - outline.x) < 1e-9);
        assert.ok(selection[2] >= outline.radiusX + 5 - 1e-9);
    } finally {
        await harness.dispose();
    }
});

test("a wrong key stands clear of the whole note it was graded against", async () => {
    const harness = await createScoreCursorHarness(0);
    const canvas = harness.createCanvas();
    try {
        const { outline } = renderOpenHead({ isWhole: true });
        render(canvas, { kind: 0, lines: [], glyphs: [], notes: [] }, false, false);
        updateScoreOverlay(canvas, { notes: [], ledgerLines: [], wrongKeys: [{ x: 0, y: 0, isBesideWholeNote: true }] });
        harness.animationFrames.shift().callback();

        const [headX, , radiusX] = canvas.context.ellipseCalls.at(-1);
        assert.ok(headX - radiusX > outline.right + 1);
    } finally {
        await harness.dispose();
    }
});

// Every line an engraver rules is one weight in the music-theory book (figure 4.2.1, p. 18): 0.08 staff space, but never less
// than a pixel here.
const engravedLineWidth = staffSpace => Math.max(1, staffSpace * 0.08);

// A stemmed note between two staff lines, so the staff space follows the canvas height.
const renderStemmedNote = (overrides, height = 240, scene = {}) => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.0738, x1: 0.8, y1: 0.0738, kind: staffLineKind },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: staffLineKind },
        ],
        glyphs: [],
        notes: [{ x: 0, y: 0, isActive: false, isFilled: true, hasStem: true, stemDirection: 0, label: "B4", ...overrides }],
        beams: [],
        shouldClipNotesAtClefs: false,
        ...scene,
    }, 640, height);
    const [x, y, radiusX, radiusY, rotation] = context.ellipseCalls[0];
    return {
        context,
        staffSpace: 0.0738 * (height - 36) / 2,
        stem: context.lineSegments.find(segment => segment.x === segment.x1),
        head: { x, y, radiusX, radiusY, rotation, reach: Math.hypot(radiusX * Math.cos(rotation), radiusY * Math.sin(rotation)) },
    };
};

for (const [value, isFilled] of [["quarter", true], ["half", false]]) {
    for (const [label, stemDirection, side] of [["up", 0, 1], ["down", 1, -1]]) {
        test(`a ${value} note's ${label} stem ends flush with the side of its head and starts where the head reaches it`, () => {
            for (const height of [184, 240, 480, 760]) {
                const { stem, head, staffSpace } = renderStemmedNote({ isFilled, stemDirection }, height);
                const outerEdge = side * (stem.x - head.x) + (stem.lineWidth / 2);
                // The height at which a tilted oval is widest, on the side the stem is on.
                const widestY = head.y + (side * (head.radiusX ** 2 - head.radiusY ** 2) *
                    Math.sin(head.rotation) * Math.cos(head.rotation) / head.reach);

                assertClose(stem.lineWidth, engravedLineWidth(staffSpace), "stem width");
                assertClose(outerEdge, head.reach, "the stem's outer edge");
                assertClose(stem.y, widestY, "the stem's start");
            }
        });
    }
}

test("a stem without an end of its own is an octave long, as in the book", () => {
    for (const [stemDirection, sign] of [[0, -1], [1, 1]]) {
        const { stem, head, staffSpace } = renderStemmedNote({ stemDirection });

        assertClose(stem.y1 - head.y, sign * 3.5 * staffSpace, "stem length");
    }
});

// A 2nd over middle C on a stem up: what belongs to its upper head, at 0.016, is where the scene has that head.
const secondScene = (shift = {}, notes = []) => ({
    notes: [
        { x: 0, y: 0, isFilled: true, hasStem: true, stemDirection: 0, label: "C4" },
        { x: 0.016, y: 0.0369, isFilled: true, hasStem: false, stemDirection: 0, label: "D4", hasDot: true, dotAnchorX: 0.016 },
        ...notes,
    ],
    lines: [
        { x0: -0.8, y0: 0.0738, x1: 0.8, y1: 0.0738, kind: staffLineKind },
        { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: staffLineKind },
        { x0: 0.016 - 0.065, y0: 0.0369, x1: 0.016 + 0.065, y1: 0.0369, kind: ledgerLineKind },
    ],
    ties: [],
    headShifts: [{ x: 0.016, columnX: 0, distanceInStaffSpaces: 1.15, limitX: 0.5, ...shift }],
});

test("the heads of a 2nd touch their stem from both sides on a phone's canvas and on a wide one", () => {
    for (const [width, height] of [[360, 217], [928, 240], [1810, 304]]) {
        const context = renderGrandStaffScene({ kind: 0, glyphs: [], beams: [], ...secondScene() }, width, height);
        const [[lowerX, , radiusX, radiusY, rotation], [upperX]] = context.ellipseCalls;
        const reach = Math.hypot(radiusX * Math.cos(rotation), radiusY * Math.sin(rotation));
        const stem = context.lineSegments.find(segment => segment.x === segment.x1);
        const ledgerLine = context.lineSegments.at(-1);

        assertClose(stem.x + (stem.lineWidth / 2), lowerX + reach, `the stem beside the lower head on ${width} px`);
        assert.ok(
            Math.abs(stem.x - (stem.lineWidth / 2) - (upperX - reach)) < 0.02,
            `the stem beside the upper head on ${width} px`);
        assertClose((ledgerLine.x + ledgerLine.x1) / 2, upperX, "the ledger line under the upper head");
        assert.ok(context.arcCalls[0][0] > upperX + reach, "the dot clears the upper head");
    }
});

test("the head of a 2nd does not run into the next head", () => {
    const width = 360;
    const pixelsPerSceneX = (width - 36) / 2;
    const nextX = 0.075;
    const context = renderGrandStaffScene({
        kind: 0, glyphs: [], beams: [],
        ...secondScene({ limitX: nextX }, [{ x: nextX, y: 0.0369, isFilled: true, label: "D4" }]),
    }, width, 217);
    const [[lowerX], [upperX, , radiusX, radiusY, rotation], [followingX]] = context.ellipseCalls;
    const reach = Math.hypot(radiusX * Math.cos(rotation), radiusY * Math.sin(rotation));

    assert.ok(upperX + reach <= followingX - reach || upperX - lowerX <= (0.016 * pixelsPerSceneX) + 1e-6);
    assert.ok(upperX - lowerX >= (0.016 * pixelsPerSceneX) - 1e-6, "never closer than the scene has it");
});

test("a live chord right behind a barline moves on for a head left of its stem, and back on a wider canvas", () => {
    // The barline is 0.02 before the chord, which is less than two heads take on a phone's 638 px.
    const scene = {
        kind: 0, glyphs: [], beams: [], shouldClipNotesAtClefs: true, ties: [],
        notes: [
            { x: 0, y: 0.0369, isFilled: true, hasStem: false, stemDirection: 1, label: "E5" },
            { x: -0.016, y: 0, isFilled: true, hasStem: false, stemDirection: 1, label: "D5" },
            { x: 0.2, y: 0, isFilled: true, hasStem: false, stemDirection: 1, label: "D5" },
        ],
        lines: [
            { x0: -0.8, y0: 0.0738, x1: 0.8, y1: 0.0738, kind: staffLineKind },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: staffLineKind },
            { x0: -0.02, y0: 0.0738, x1: -0.02, y1: 0, kind: barlineKind },
        ],
        headShifts: [{ x: -0.016, columnX: 0, distanceInStaffSpaces: -1.15, limitX: -0.02, columnLimitX: 0.2 }],
    };
    const place = (width, height) => {
        const [[columnX, , radiusX, radiusY, rotation], [displacedX], [nextX]] =
            renderGrandStaffScene(scene, width, height).ellipseCalls;
        const toPixels = x => 18 + ((x + 1) / 2 * (width - 36));
        const reach = Math.hypot(radiusX * Math.cos(rotation), radiusY * Math.sin(rotation));
        return { columnX, displacedX, nextX, reach, toPixels, staffSpace: 0.0738 * (height - 36) / 2 };
    };

    for (const [width, height] of [[638, 216], [1810, 304], [638, 216]]) {
        const { columnX, displacedX, nextX, reach, toPixels, staffSpace } = place(width, height);

        assertClose(columnX - displacedX, (1.15 * staffSpace) - engravedLineWidth(staffSpace), "side by side");
        assert.ok(displacedX - reach > toPixels(-0.02) + 1, `clear of the barline on ${width} px`);
        assert.ok(columnX - toPixels(0) < 1.2 * staffSpace, "no farther than it has to");
        assertClose(nextX, toPixels(0.2), "the next note stays");
    }
});

test("a live chord before a close note moves no farther than the room between them", () => {
    const context = renderGrandStaffScene({
        kind: 0, glyphs: [], beams: [], shouldClipNotesAtClefs: true,
        ...secondScene({ limitX: 0.03, columnLimitX: -0.03 }, [
            { x: 0.03, y: 0.0369, isFilled: true, label: "D4" },
            { x: -0.03, y: 0, isFilled: true, label: "C4" },
        ]),
    }, 360, 217);
    const [[lowerX]] = context.ellipseCalls;

    assertClose(lowerX, 18 + (324 / 2), "no room on either side");
});

test("multiple live chord shifts keep their ledger lines and dots attached across a resize", () => {
    const scene = { kind: 0, glyphs: [], beams: [], shouldClipNotesAtClefs: true,
        ...secondScene({ columnLimitX: -0.5, limitX: 0.3 }) };
    const otherColumnX = 0.4;
    scene.notes.push(...scene.notes.map(note => ({ ...note, x: note.x + otherColumnX,
        dotAnchorX: Number.isFinite(note.dotAnchorX) ? note.dotAnchorX + otherColumnX : undefined })));
    const ledger = scene.lines.find(line => line.kind === ledgerLineKind);
    scene.lines.push({ ...ledger, x0: ledger.x0 + otherColumnX, x1: ledger.x1 + otherColumnX });
    scene.headShifts.push({ ...scene.headShifts[0], x: 0.416, columnX: otherColumnX, columnLimitX: 0.3, limitX: 0.9 });

    for (const [width, height] of [[360, 217], [928, 240], [360, 217]]) {
        renderGrandStaffScene(scene, width, height);
        for (const [index, shift] of scene.headShifts.entries()) {
            const note = scene.notes[index * 2 + 1];
            const ledgerLine = scene.lines.filter(line => line.kind === ledgerLineKind)[index];
            assertClose(note.x, shift.x, "shifted head");
            assertClose(note.dotAnchorX, note.x, "dot follows head");
            assertClose((ledgerLine.x0 + ledgerLine.x1) / 2, note.x, "ledger follows head");
        }
    }
});

test("a head beside its column keeps its place on the staff when the canvas is resized", () => {
    const scene = { kind: 0, glyphs: [], beams: [], shouldClipNotesAtClefs: false, ...secondScene() };
    const distances = [[360, 217], [928, 240], [360, 217]].map(([width, height]) => {
        const [[lowerX], [upperX]] = renderGrandStaffScene(scene, width, height).ellipseCalls;
        return upperX - lowerX;
    });

    assertClose(distances[2], distances[0], "back on the first canvas");
    assert.ok(distances[1] > distances[0]);
});

test("staff lines, ledger lines, barlines and stems are ruled in one weight", () => {
    for (const height of [184, 240, 760]) {
        const { context, stem, staffSpace } = renderStemmedNote({}, height, {
            lines: [
                { x0: -0.8, y0: 0.0738, x1: 0.8, y1: 0.0738, kind: staffLineKind },
                { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: staffLineKind },
                { x0: -0.02, y0: -0.0738, x1: 0.02, y1: -0.0738, kind: ledgerLineKind },
                { x0: 0.5, y0: 0.0738, x1: 0.5, y1: 0, kind: barlineKind },
            ],
        });

        assert.deepEqual(
            [...new Set(context.lineSegments.map(segment => segment.lineWidth))],
            [stem.lineWidth],
            `line widths at ${height} px`);
        assertClose(stem.lineWidth, engravedLineWidth(staffSpace), "line width");
    }
});

for (const [label, stemDirection, side] of [["up", 0, 1], ["down", 1, -1]]) {
    test(`a beam of ${label} stems ends flush with their outer sides and at their ends, half a staff space thick`, () => {
        const stemEndY = side * 0.2;
        const { context, staffSpace } = renderStemmedNote({ stemDirection, stemEndY, x: -0.5 }, 240, {
            notes: [-0.5, 0.2].map(x => (
                { x, y: 0, isActive: false, isFilled: true, hasStem: true, stemDirection, stemEndY, label: "B4" })),
            beams: [{ x0: -0.5, y0: stemEndY, x1: 0.2, y1: stemEndY, count: 2, stemDirection }],
        });
        const stems = context.lineSegments.filter(segment => segment.x === segment.x1).slice(0, 2);
        const inwards = stemDirection === 0 ? 1 : -1;
        const [primary, secondary] = context.filledPolygonCalls.map(call => call.contours[0]);
        const xs = primary.map(point => point.x);
        const ys = primary.map(point => point.y);

        assertClose(Math.min(...xs), Math.min(...stems.map(stem => stem.x - (stem.lineWidth / 2))), "left end");
        assertClose(Math.max(...xs), Math.max(...stems.map(stem => stem.x + (stem.lineWidth / 2))), "right end");
        assertClose(inwards > 0 ? Math.min(...ys) : Math.max(...ys), stems[0].y1, "outer side");
        assertClose(Math.max(...ys) - Math.min(...ys), staffSpace / 2, "thickness");
        assertClose(secondary[0].y - primary[0].y, inwards * 0.75 * staffSpace, "the second beam's distance");
    });
}

test("a sloping beam ends in vertical cuts, along its stems", () => {
    const { context } = renderStemmedNote({}, 240, {
        beams: [{ x0: -0.5, y0: 0.2, x1: 0.2, y1: 0.35, count: 1, stemDirection: 0 }],
    });
    const [[topLeft, topRight, bottomRight, bottomLeft]] = context.filledPolygonCalls.map(call => call.contours[0]);

    assert.equal(topLeft.x, bottomLeft.x);
    assert.equal(topRight.x, bottomRight.x);
    assertClose(topRight.y - topLeft.y, bottomRight.y - bottomLeft.y, "the slope of both sides");
});

test("grand staff eighth and sixteenth flags begin at the stem end", () => {
    const renderShortNote = (flagCount, stemDirection) => renderGrandStaffScene({
        kind: 0,
        lines: [],
        glyphs: [],
        notes: [{
            x: 0,
            y: 0,
            isActive: false,
            isFilled: true,
            hasStem: true,
            stemEndY: -0.3,
            stemDirection,
            hasDot: false,
            flagCount,
            label: "C4",
        }],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    for (const stemDirection of [0, 1]) {
        for (const flagCount of [1, 2]) {
            const context = renderShortNote(flagCount, stemDirection);
            // The stem, then each flag: a filled outline that starts on the stem and runs along its right side.
            const [stem, ...flagSegments] = context.lineSegments.slice(
                context.lineSegments.findIndex(segment => segment.x === segment.x1));
            const flagStarts = new Set(flagSegments.map(segment => `${segment.x},${segment.y}`));

            assert.equal(flagStarts.size, flagCount);
            assert.equal(flagSegments[0].x, stem.x);
            assert.equal(flagSegments[0].y, stem.y1);
            assert.ok(flagSegments.every(segment => segment.x1 >= stem.x));
        }
    }
});

const renderDottedNote = overrides => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: 0 },
        ],
        glyphs: [],
        notes: [{
            x: 0,
            y: 0,
            isActive: false,
            isFilled: false,
            hasStem: true,
            stemEndY: -0.3,
            stemDirection: 0,
            hasDot: true,
            flagCount: 0,
            label: "F4",
            ...overrides,
        }],
        beams: [],
        shouldClipNotesAtClefs: false,
    });
    const [dotX, dotY, dotRadius] = context.arcCalls[0];
    const [headX, headY, headRadiusX, headRadiusY, rotation] = context.ellipseCalls[0];
    return {
        dotX,
        dotY,
        dotRadius,
        headX,
        headY,
        headRadiusX,
        headReach: Math.hypot(headRadiusX * Math.cos(rotation), headRadiusY * Math.sin(rotation)),
        stem: context.lineSegments.at(-1),
        staffSpace: Math.abs(context.lineSegments[0].y - context.lineSegments[1].y),
    };
};

for (const [label, stemDirection] of [["stem-up", 0], ["stem-down", 1]]) {
    test(`grand staff draws a ${label} note's dot 0.4 staff spaces clear of its head and stem`, () => {
        const { dotX, dotRadius, headX, headRadiusX, stem, staffSpace } = renderDottedNote({ stemDirection });

        assert.ok(Math.abs((dotX - dotRadius) - (headX + headRadiusX) - (staffSpace * 0.4)) < 1e-9);
        assert.ok((dotX - dotRadius) - (stem.x + (stem.lineWidth / 2)) >= staffSpace * 0.3);
        assert.ok(Math.abs(dotRadius - Math.max(2, staffSpace * 0.2)) < 1e-9);
    });
}

for (const [label, offset] of [["up", 1], ["nowhere", 0], ["down", -1]]) {
    test(`grand staff moves a dot ${label} by the scene's half spaces`, () => {
        const { dotY, headY, staffSpace } = renderDottedNote({ dotOffsetInHalfSpaces: offset });

        assert.ok(Math.abs((headY - dotY) - (offset * staffSpace / 2)) < 1e-9);
    });
}

// How far the next head's centre is from the dotted one's, in pixels, as the scene X the canvas gets.
const dotLimitAt = pixels => pixels * 2 / (640 - 36);

test("a dot with room before the next head stays where it is", () => {
    const free = renderDottedNote({});
    const roomy = renderDottedNote({ dotLimitX: dotLimitAt(40) });

    assert.deepEqual([roomy.dotX, roomy.dotY, roomy.dotRadius], [free.dotX, free.dotY, free.dotRadius]);
});

test("a dot without that room moves towards its own head and clears both heads", () => {
    const free = renderDottedNote({});
    const { dotX, dotRadius, headX, headReach } = renderDottedNote({ dotLimitX: dotLimitAt(20) });

    assert.ok(dotX < free.dotX);
    assert.equal(dotRadius, free.dotRadius);
    const leftAir = (dotX - dotRadius) - (headX + headReach);
    const rightAir = (headX + 20 - headReach) - (dotX + dotRadius);
    assert.ok(leftAir > 1 && rightAir > 1, `air left ${leftAir}, right ${rightAir}`);
    assert.ok(leftAir >= rightAir - 1e-9, "it is never nearer to its own head than to the next one");
});

test("a dot in a gap smaller than itself shrinks in the middle of it, but never disappears", () => {
    for (const pixels of [15.5, 14, 12.5]) {
        const { dotX, dotRadius, headX, headRadiusX } = renderDottedNote({ dotLimitX: dotLimitAt(pixels) });
        const gap = pixels - (2 * headRadiusX);

        assert.ok(Math.abs(dotX - (headX + (pixels / 2))) < 1e-6);
        assert.ok(dotRadius >= 1);
        assert.ok(dotRadius <= Math.max(1, gap / 2) + 1e-9, `radius ${dotRadius} in a ${gap} px gap`);
    }
});

test("grand staff draws a dot beside the head the scene anchors it to", () => {
    const own = renderDottedNote({});
    const anchored = renderDottedNote({ dotAnchorX: 0.05 });

    assert.ok(Math.abs((anchored.dotX - own.dotX) - (mapXForTest(0.05) - mapXForTest(0))) < 1e-9);
});

test("grand staff draws pitch labels on the supplied shared row", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.4, x1: 0.8, y1: 0.4, kind: 0 },
            { x0: -0.8, y0: 0.3, x1: 0.8, y1: 0.3, kind: 0 },
        ],
        glyphs: [],
        notes: [
            { x: -0.2, y: 0.35, labelY: 0.1, isActive: false, isFilled: true, label: "A4" },
            { x: 0.2, y: 0.55, labelY: 0.1, isActive: false, isFilled: true, label: "F#5" },
        ],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    const labelYs = context.fillTextCalls.map(call => call.args[2]);
    assert.equal(labelYs.length, 2);
    assert.equal(labelYs[0], labelYs[1]);
});

// A note-name label is 16 px text centred under its note. Labels of neighbouring notes in one row that would touch are
// drawn smaller (down to a floor), so a run of three-character names (F#4 Eb4 C#4) stays readable at a narrow width.
// The fake context measures text at half the font size per character, and 640 px is 302 px per scene-X unit.
function labelScene(notes) {
    return {
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.4, x1: 0.8, y1: 0.4, kind: 0 },
            { x0: -0.8, y0: 0.3, x1: 0.8, y1: 0.3, kind: 0 },
        ],
        glyphs: [],
        notes: notes.map(note => ({ y: 0.35, labelY: 0.1, isActive: false, isFilled: true, ...note })),
        beams: [],
        shouldClipNotesAtClefs: false,
    };
}

function labelFontSizes(context) {
    return context.fillTextCalls.map(call => ({ text: call.args[0], size: Number.parseFloat(call.font) }));
}

test("grand staff draws a label at full size when its neighbours leave room", () => {
    const context = renderGrandStaffScene(labelScene([
        { x: -0.2, label: "F#4" },
        { x: 0.2, label: "Eb4" },
    ]));

    assert.deepEqual(labelFontSizes(context), [{ text: "F#4", size: 16 }, { text: "Eb4", size: 16 }]);
});

test("grand staff shrinks labels that would touch their neighbour so they keep a gap", () => {
    // 0.04 either side of the centre is 24.16 px between the labels; three characters at 16 px are 24 px wide.
    const context = renderGrandStaffScene(labelScene([
        { x: -0.04, label: "F#4" },
        { x: 0.04, label: "Eb4" },
    ]));

    const expectedSize = 16 * (24.16 - 2) / 24;
    const sizes = labelFontSizes(context);
    assert.equal(sizes.length, 2);
    for (const { size } of sizes) {
        assert.ok(Math.abs(size - expectedSize) < 0.01, `expected ${expectedSize}, got ${size}`);
        // The two labels together now leave at least the minimum gap between them.
        assert.ok((size / 16 * 24 / 2) * 2 + 2 <= 24.16 + 1e-9);
    }
});

test("grand staff never shrinks a label below its floor, however close the neighbour", () => {
    const context = renderGrandStaffScene(labelScene([
        { x: -0.01, label: "F#4" },
        { x: 0.01, label: "Eb4" },
    ]));

    for (const { size } of labelFontSizes(context)) {
        assert.ok(Math.abs(size - 8) < 1e-9, `expected the 8 px floor (half the normal size), got ${size}`);
    }
});

test("grand staff only compares labels in the same row", () => {
    // Same x, different rows: a chord's stacked names never shrink each other.
    const context = renderGrandStaffScene(labelScene([
        { x: 0, label: "G4", labelY: 0.1 },
        { x: 0, label: "E4", labelY: 0.04 },
    ]));

    assert.deepEqual(labelFontSizes(context).map(label => label.size), [16, 16]);
});

// Where the names of a scene are drawn: their ink, as the fake canvas measures it.
const drawnNames = context => context.fillTextCalls.filter(({ args: [text] }) => /^[A-G][#b]*\d$/.test(text))
    .map(({ args: [text, x, y], font }) => {
        const size = Number.parseFloat(font);
        const halfWidth = text.length * size / 4;
        return { text, size, x, y, left: x - halfWidth, right: x + halfWidth, top: y + (0.15 * size), bottom: y + (0.9 * size) };
    });

function assertNamesAreClear(names) {
    for (const [index, name] of names.entries()) {
        for (const other of names.slice(index + 1)) {
            assert.ok(
                name.right <= other.left || name.left >= other.right || name.bottom <= other.top || name.top >= other.bottom,
                `${name.text} at ${name.x} and ${other.text} at ${other.x}`);
        }
    }
}

// Names over a second staff, as those of the treble staff are.
const denseScene = (notes, overrides = {}) => {
    const scene = labelScene(notes);
    scene.lines.push({ x0: -0.8, y0: -0.7, x1: 0.8, y1: -0.7, kind: staffLineKind });
    return { ...scene, ...overrides };
};
const denseRun = distance => Array.from({ length: 16 }, (_, index) => (
    { x: -0.5 + (index * distance), label: `${"CDEFGAB"[index % 7]}${4 + (index % 2)}`, scoreOnsetBeats: index }));

for (const [name, distance] of [["sixteenths", 0.02], ["thirty-seconds", 0.01]]) {
    test(`the names of a phone's ${name} take turns in rows instead of printing over each other`, () => {
        const context = renderGrandStaffScene(denseScene(denseRun(distance)));
        const names = drawnNames(context);

        assert.equal(names.length, 16);
        assertNamesAreClear(names);
        assert.ok(names.every(({ size }) => size >= 8), `${names[0].size}`);
        for (const [index, { x }] of names.entries()) {
            assert.ok(Math.abs(x - fingeringPixelX(-0.5 + (index * distance))) < 1e-6, "under its note");
        }
    });
}

test("the names of a fast free-play run take turns in rows too", () => {
    const run = denseRun(0.02).map(note => ({ ...note, scoreOnsetBeats: undefined }));
    const names = drawnNames(renderGrandStaffScene(denseScene(run, { shouldClipNotesAtClefs: true })));

    assert.equal(names.length, 16);
    assertNamesAreClear(names);
});

test("names in further rows stay off the notes, stems and fingerings of the staff below", () => {
    const run = denseRun(0.01);
    const bassNote = { x: -0.45, y: -0.42, label: "", labelY: null, hasStem: true, stemDirection: 0, stemEndY: -0.38 };
    const fingered = { x: -0.4, y: -0.8, label: "", labelY: null, fingering: "5", fingeringY: -0.42 };
    const context = renderGrandStaffScene(denseScene([...run, bassNote, fingered]));
    const [headX, headY, radiusX, radiusY] = context.ellipseCalls.at(-2);
    const digit = context.fillTextCalls.find(({ args: [text] }) => text === "5").args;
    const names = drawnNames(context);

    assertNamesAreClear(names);
    for (const name of names) {
        assert.ok(
            name.right <= headX - radiusX || name.left >= headX + radiusX || name.bottom <= headY - radiusY, `${name.text}`);
        assert.ok(name.right <= digit[1] - 3 || name.left >= digit[1] + 3 || name.bottom <= digit[2] - 5, `${name.text}`);
    }
});

function assertSlurIsClear(context, texts) {
    const { start, bezierCurves: [outer] } = context.filledPathCalls.find(({ bezierCurves }) => bezierCurves.length === 2);
    const point = (share, from, control1, control2, to) => (((1 - share) ** 3) * from) +
        (3 * ((1 - share) ** 2) * share * control1) + (3 * (1 - share) * (share ** 2) * control2) + ((share ** 3) * to);
    for (let share = 0; share <= 1; share += 0.05) {
        const x = point(share, start.x, outer.controlX1, outer.controlX2, outer.x1);
        const y = point(share, start.y, outer.controlY1, outer.controlY2, outer.y1);
        const crossed = texts.find(text => text.left < x && text.right > x && text.top < y && text.bottom > y);
        assert.equal(crossed?.text, undefined, `the slur at ${x}, ${y}`);
    }
}

test("names in further rows stay off a slur of the staff below", () => {
    const slur = { x0: -0.55, y0: -0.3, x1: -0.1, y1: -0.3, curveDirection: 0 };
    const context = renderGrandStaffScene(denseScene(denseRun(0.02), { slurs: [slur] }));
    const names = drawnNames(context);

    assert.equal(names.length, 16);
    assertNamesAreClear(names);
    assertSlurIsClear(context, names);
});

test("a playing note's name lights up in the row that it has", () => {
    const run = denseRun(0.01).map(note => ({ ...note, scoreDurationBeats: 1 }));
    const names = drawnNames(renderGrandStaffScene(denseScene(run)));

    assert.ok(new Set(names.map(({ y }) => y)).size > 1);
});

test("the name of a held key goes over the same name of the score, or else under those that are there", () => {
    const chord = [
        { x: 0, label: "G4", labelY: -0.15, scoreOnsetBeats: 0 },
        { x: 0, label: "C4", labelY: -0.3, scoreOnsetBeats: 0 },
    ];
    const held = label => ({ x: 0, y: 0.3, label, labelY: -0.15, isActive: true });
    const [g, c, heldC, heldD] = drawnNames(renderGrandStaffScene(denseScene([...chord, held("C4"), held("D4")])));

    assert.deepEqual([heldC.x, heldC.y, heldC.size], [c.x, c.y, c.size]);
    assertNamesAreClear([g, c, heldD]);
    assert.ok(heldD.y > c.y);
});

test("live chord names stack high to low within each staff, including slightly staggered MIDI strikes", () => {
    const scene = labelScene([
        { x: 0, label: "C4", y: 0.2, isActive: true },
        { x: 0.005, label: "E4", y: 0.3 },
        { x: 0.01, label: "G4", y: 0.4, isActive: true },
        { x: 0, label: "C3", y: -0.5, labelY: -0.8 },
        { x: 0.01, label: "G3", y: -0.3, labelY: -0.8 },
        { x: 0.4, label: "D4", y: 0.25 },
        { x: 0, label: "A4", y: 0.45, labelY: null },
    ]);
    scene.shouldClipNotesAtClefs = true;
    scene.lines.push({ x0: -0.8, y0: -0.4, x1: 0.8, y1: -0.4, kind: 0 });
    const context = renderGrandStaffScene(scene);
    const names = Object.fromEntries(context.fillTextCalls.map(({ args: [text, x, y], font }) =>
        [text, { x, y, size: Number.parseFloat(font) }]));

    assert.equal(names.A4, undefined);
    assert.equal(names.C4.x, 320, "each name stays under its head");
    assert.equal(names.G4.y, names.D4.y, "the next onset starts back on the first row");
    assert.ok(names.G4.y + names.G4.size <= names.E4.y);
    assert.ok(names.E4.y + names.E4.size <= names.C4.y);
    assert.ok(names.C4.y + names.C4.size < 161, "treble names stop above the bass staff");
    assert.ok(names.G3.y + names.G3.size <= names.C3.y);
    assert.ok(names.C3.y + names.C3.size <= 240);
});

test("the names of a live 2nd stack like those of any other chord", () => {
    const scene = labelScene([
        { x: 0, label: "C4", y: 0.2 },
        { x: 0.016, label: "D4", y: 0.237 },
    ]);
    scene.shouldClipNotesAtClefs = true;
    scene.headShifts = [{ x: 0.016, columnX: 0, distanceInStaffSpaces: 1.15, limitX: 0.5, columnLimitX: -0.5 }];
    const names = Object.fromEntries(renderGrandStaffScene(scene).fillTextCalls.map(({ args: [text, x, y], font }) =>
        [text, { x, y, size: Number.parseFloat(font) }]));

    assert.ok(names.D4.x - names.C4.x > 4, "each name stays under its head");
    assert.ok(names.D4.y + names.D4.size <= names.C4.y);
    assert.equal(names.D4.size, 16);
});

test("a nearby live note only shrinks the top name of a chord", () => {
    const scene = labelScene([
        { x: -0.07, label: "F#4" },
        { x: 0, label: "C4", y: 0.2 },
        { x: 0, label: "G#4", y: 0.4 },
    ]);
    scene.shouldClipNotesAtClefs = true;
    const sizes = Object.fromEntries(labelFontSizes(renderGrandStaffScene(scene)).map(({ text, size }) => [text, size]));
    assert.ok(sizes["G#4"] < 16);
    assert.equal(sizes.C4, 16);
});

test("grand staff leaves labels of the same moment at their own size", () => {
    // 0.01 scene-X is 3 px: two notes of one chord or a live note over another, which shrinking cannot separate.
    const context = renderGrandStaffScene(labelScene([
        { x: 0, label: "E4" },
        { x: 0.01, label: "C4" },
    ]));

    assert.deepEqual(labelFontSizes(context).map(label => label.size), [16, 16]);
});

test("grand staff fits a label by its own neighbours' distance, so only the crowded one shrinks", () => {
    // Left pair 24.16 px apart (crowded), right neighbour 200 px away: the middle label follows its nearest neighbour.
    const context = renderGrandStaffScene(labelScene([
        { x: -0.04, label: "F#4" },
        { x: 0.04, label: "Eb4" },
        { x: 0.7, label: "C#5" },
    ]));

    const sizes = Object.fromEntries(labelFontSizes(context).map(label => [label.text, label.size]));
    assert.ok(sizes["F#4"] < 16);
    assert.ok(sizes["Eb4"] < 16);
    assert.equal(sizes["C#5"], 16);
});

test("grand staff applies the fit on top of a label's own severe-stack scale", () => {
    const context = renderGrandStaffScene(labelScene([
        { x: -0.04, label: "F#4", labelFontScale: 0.75 },
        { x: 0.04, label: "Eb4", labelFontScale: 0.75 },
    ]));

    // At 0.75 x 16 px a three-character name is 18 px wide, which fits 24.16 px with the gap: left alone.
    assert.deepEqual(labelFontSizes(context).map(label => label.size), [12, 12]);
});

// A fingering is 600-weight 15 px text centred over its note in a lane above the staff, and a chord's merged label
// ("R135") is wider than its notes are apart in a dense passage. Neighbours in one lane that would touch are drawn smaller
// (down to a floor), the way note names are. A label that a barline would cross moves sideways just far enough to clear it.
function fingeringScene(notes, lines = []) {
    return {
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.4, x1: 0.8, y1: 0.4, kind: 0 },
            { x0: -0.8, y0: 0.3, x1: 0.8, y1: 0.3, kind: 0 },
            ...lines,
        ],
        glyphs: [],
        notes: notes.map(note => ({ y: 0.35, fingeringY: 0.1, isActive: false, isFilled: true, ...note })),
        beams: [],
        shouldClipNotesAtClefs: false,
    };
}

// canvas.js maps scene X onto the canvas minus 18 px each side: 302 px per scene unit at 640 px.
const fingeringPixelX = value => 18 + ((value + 1) / 2) * (640 - 36);

function fingeringDraws(context) {
    return context.fillTextCalls
        .filter(call => /^[LR]\d+$/.test(call.args[0]))
        .map(call => ({
            text: call.args[0],
            x: call.args[1],
            size: Number.parseFloat(/([\d.]+)px/.exec(call.font)[1]),
            weight: Number.parseFloat(call.font),
        }));
}

test("simple chord digits are drawn individually in pitch order below the bass staff", () => {
    const context = renderGrandStaffScene(fingeringScene([
        { x: 0, y: 0.30, fingering: "5", fingeringY: -0.5, isFingeringBelow: true, scoreOnsetBeats: 0 },
        { x: 0, y: 0.35, fingering: "3", fingeringY: -0.3, isFingeringBelow: true, scoreOnsetBeats: 0 },
        { x: 0, y: 0.40, fingering: "1", fingeringY: -0.1, isFingeringBelow: true, scoreOnsetBeats: 0 },
    ]));
    const digits = context.fillTextCalls.filter(call => /^[135]$/.test(call.args[0]));
    assert.deepEqual(digits.map(call => call.args[0]), ["5", "3", "1"]);
    assert.ok(digits.every(call => call.args[1] === fingeringPixelX(0)));
    assert.ok(digits[0].args[2] > digits[1].args[2] && digits[1].args[2] > digits[2].args[2]);
});

test("crowded simple chord fingerings keep each chord's digits together below the staff", () => {
    const notes = [0, 0.016].flatMap((x, chord) => ["5", "3", "1"].map((fingering, index) => ({
        x, y: 0.3 + index * 0.05, fingering, fingeringY: -0.36 + index * 0.115,
        isFingeringBelow: true, scoreOnsetBeats: chord,
    })));
    const context = renderGrandStaffScene(fingeringScene(notes));
    const digits = context.fillTextCalls.filter(call => /^[135]$/.test(call.args[0])).map(({ args: [text, x, y], font }) => {
        const size = Number.parseFloat(/([\d.]+)px/.exec(font)[1]);
        return { text, x, y, left: x - size / 4, right: x + size / 4, top: y - 0.36 * size, bottom: y + 0.36 * size };
    });
    assert.equal(digits.length, 6);
    assertNamesAreClear(digits);
    for (const chord of [digits.slice(0, 3), digits.slice(3)]) {
        assert.deepEqual(chord.map(digit => digit.text), ["5", "3", "1"]);
        assert.ok(chord[0].y > chord[1].y && chord[1].y > chord[2].y);
    }
});

test("grand staff draws a fingering at full size when its neighbours leave room", () => {
    const context = renderGrandStaffScene(fingeringScene([
        { x: -0.2, fingering: "R3" },
        { x: 0.2, fingering: "R4" },
    ]));

    assert.deepEqual(fingeringDraws(context).map(draw => [draw.text, draw.size, draw.weight]), [["R3", 15, 600], ["R4", 15, 600]]);
});

test("grand staff shrinks fingerings that would touch their neighbour so they keep a gap", () => {
    // 0.04 either side of the centre is 24.16 px between the labels; four characters at 15 px are 30 px wide.
    const context = renderGrandStaffScene(fingeringScene([
        { x: -0.04, fingering: "R135" },
        { x: 0.04, fingering: "R135" },
    ]));

    const expectedSize = 15 * (24.16 - 2) / 30;
    const draws = fingeringDraws(context);
    assert.equal(draws.length, 2);
    for (const { size } of draws) {
        assert.ok(Math.abs(size - expectedSize) < 0.01, `expected ${expectedSize}, got ${size}`);
    }
});

test("two chords' fingerings that would overlap at their floor take two rows", () => {
    const context = renderGrandStaffScene(fingeringScene([
        { x: -0.01, fingering: "R135" },
        { x: 0.01, fingering: "R135" },
    ]));
    const fingerings = drawnFingerings(context);

    assert.equal(fingerings.length, 2);
    assertNamesAreClear(fingerings);
    assert.ok(fingerings.every(({ size }) => size > 8), `${fingerings[0].size}`);
});

test("grand staff only compares fingerings in the same lane", () => {
    // Same x, different lanes (treble above its staff, bass above its own): they never shrink each other.
    const context = renderGrandStaffScene(fingeringScene([
        { x: 0, fingering: "R135", fingeringY: 0.8 },
        { x: 0, fingering: "L531", fingeringY: 0.1 },
    ]));

    assert.deepEqual(fingeringDraws(context).map(draw => draw.size), [15, 15]);
});

test("grand staff compares fingerings whose lanes step by less than a digit's height", () => {
    // A lane follows each measure's notation, so neighbours across a barline can sit at slightly different heights: 5 px
    // apart (0.049 scene units on this 240 px canvas) they still overlap, so they shrink together.
    const context = renderGrandStaffScene(fingeringScene([
        { x: -0.04, fingering: "R135", fingeringY: 0.1 },
        { x: 0.04, fingering: "R135", fingeringY: 0.149 },
    ]));

    for (const { size } of fingeringDraws(context)) {
        assert.ok(size < 15, `expected a shrunk label, got ${size}`);
    }
});

test("grand staff leaves fingerings a digit's height or more apart at full size", () => {
    // 16 px apart (0.157 scene units): they cannot overlap however close their x.
    const context = renderGrandStaffScene(fingeringScene([
        { x: -0.04, fingering: "R135", fingeringY: 0.1 },
        { x: 0.04, fingering: "R135", fingeringY: 0.257 },
    ]));

    assert.deepEqual(fingeringDraws(context).map(draw => draw.size), [15, 15]);
});

test("grand staff moves a fingering that a barline would cross clear of it", () => {
    // The note sits 0.02 (6.04 px) right of the barline and a four-character label is 30 px wide, so its left half would
    // cross the line.
    const barlineX = -0.2;
    const noteX = barlineX + 0.02;
    const context = renderGrandStaffScene(fingeringScene(
        [{ x: noteX, fingering: "R135" }],
        [{ x0: barlineX, y0: 0.5, x1: barlineX, y1: -0.5, kind: barlineKind }]));

    const [draw] = fingeringDraws(context);
    const barlinePixelX = fingeringPixelX(barlineX);
    // Left edge of the label (centre - half of 30 px) sits the 2 px gap right of the line.
    assert.ok(Math.abs((draw.x - 15) - (barlinePixelX + 2)) < 1e-6, `label centred at ${draw.x}, line at ${barlinePixelX}`);
});

test("the name of a free-play note on the first beat is not cut off at the barline", () => {
    // Free play starts with the first key, so that note always stands right behind the barline.
    const barlineX = 0;
    const firstNote = { x: 0.02, label: "C4", labelY: -0.15 };
    const laterNote = { x: 0.3, label: "E4", labelY: -0.15 };
    const scene = fingeringScene(
        [firstNote, laterNote],
        [{ x0: barlineX, x1: barlineX, y0: 0.5, y1: -0.5, kind: barlineKind }]);
    scene.shouldClipNotesAtClefs = true;
    const metrics = { width: 20, actualBoundingBoxAscent: 0, actualBoundingBoxDescent: 10 };

    const context = renderGrandStaffScene(scene, 640, 240, { C4: metrics, E4: metrics });

    const [first, later] = ["C4", "E4"].map(label => context.fillTextCalls.find(call => call.args[0] === label));
    // Half of the 20 px name right of the line, with the 2 px gap.
    assertClose(first.args[1], fingeringPixelX(barlineX) + 12);
    assertClose(later.args[1], fingeringPixelX(laterNote.x));
});

for (const kind of [barlineKind, repeatBothLineKind]) {
    test(`score note names move together clear of a boundary of kind ${kind}`, () => {
        const noteX = 0.02;
        const line = { x0: 0, x1: 0, y0: 0.5, y1: -0.5, kind };
        const notes = [
            { x: noteX, label: "C#4", labelY: 0, scoreOnsetBeats: 4 },
            { x: noteX, label: "E4", labelY: -0.15, scoreOnsetBeats: 4 },
            { x: noteX, label: "C3", labelY: -0.7, scoreOnsetBeats: 4 },
        ];
        const scene = fingeringScene(notes, [line]);
        scene.bands = [{ y0: -0.3, y1: 0.1 }, { y0: -0.9, y1: -0.6 }];
        const metrics = Object.fromEntries(notes.map(({ label }) =>
            [label, { width: label.length * 8, actualBoundingBoxAscent: 0, actualBoundingBoxDescent: 10 }]));
        const context = renderGrandStaffScene(scene, 640, 240, metrics);
        const [wide, narrow, below] = notes.map(note =>
            context.fillTextCalls.find(call => call.args[0] === note.label));
        assert.ok(wide.args[1] >= fingeringPixelX(0) + 14);
        assert.equal(narrow.args[1], wide.args[1]);
        assert.equal(below.args[1], fingeringPixelX(noteX));
        if (kind === repeatBothLineKind) {
            assert.ok(wide.args[1] > fingeringPixelX(0) + 20);
        }
    });
}

test("grand staff moves a fingering that the final barline would cross clear of it", () => {
    const barlineX = 0.2;
    const context = renderGrandStaffScene(fingeringScene(
        [{ x: barlineX - 0.02, fingering: "R135" }],
        [{ x0: barlineX, y0: 0.5, x1: barlineX, y1: -0.5, kind: finalBarlineKind }]));

    const [draw] = fingeringDraws(context);
    assert.ok(Math.abs((draw.x + 15) - (fingeringPixelX(barlineX) - 2)) < 1e-6, `label centred at ${draw.x}`);
});

test("grand staff moves a fingering that a barline to its right would cross to the left", () => {
    const barlineX = 0.2;
    const noteX = barlineX - 0.02;
    const context = renderGrandStaffScene(fingeringScene(
        [{ x: noteX, fingering: "R135" }],
        [{ x0: barlineX, y0: 0.5, x1: barlineX, y1: -0.5, kind: barlineKind }]));

    const [draw] = fingeringDraws(context);
    const barlinePixelX = fingeringPixelX(barlineX);
    assert.ok(Math.abs((draw.x + 15) - (barlinePixelX - 2)) < 1e-6, `label centred at ${draw.x}, line at ${barlinePixelX}`);
});

test("grand staff leaves a fingering where it is when no barline reaches its lane", () => {
    // The barline stops at y 0.5; a label centred at 0.8 (with its 7.5 px half height) sits wholly above it.
    const barlineX = -0.2;
    const noteX = barlineX + 0.02;
    const context = renderGrandStaffScene(fingeringScene(
        [{ x: noteX, fingering: "R135", fingeringY: 0.8 }],
        [{ x0: barlineX, y0: 0.5, x1: barlineX, y1: -0.5, kind: barlineKind }]));

    const [draw] = fingeringDraws(context);
    assert.ok(Math.abs(draw.x - fingeringPixelX(noteX)) < 1e-6);
});

// The ink of the drawn fingerings, as the fake canvas measures it.
const drawnFingerings = context => context.fillTextCalls.filter(({ args: [text] }) => /^[LR]\d+$/.test(text))
    .map(({ args: [text, x, y], font }) => {
        const size = Number.parseFloat(/([\d.]+)px/.exec(font)[1]);
        const halfWidth = text.length * size / 4;
        return { text, size, x, y, left: x - halfWidth, right: x + halfWidth, top: y - (0.36 * size), bottom: y + (0.36 * size) };
    });

// Two staves with fingerings over the notes of the upper one, and room for a second row over them and under them.
const upperStaffLines = [0.3, 0.25, 0.2, 0.15, 0.1].map(y => ({ x0: -0.8, y0: y, x1: 0.8, y1: y, kind: staffLineKind }));
const lowerStaffLines = [-0.5, -0.55, -0.6, -0.65, -0.7].map(y => ({ x0: -0.8, y0: y, x1: 0.8, y1: y, kind: staffLineKind }));
const fingeredRun = (distance, count = 12, overrides = {}) => Array.from({ length: count }, (_, index) => ({
    x: -0.5 + (index * distance), y: 0.12, isActive: false, isFilled: true, fingering: `R${(index % 5) + 1}`, fingeringY: 0.55,
    scoreOnsetBeats: index, ...overrides,
}));
const twoStaffScene = (notes, overrides = {}) => ({
    kind: 0, lines: [...upperStaffLines, ...lowerStaffLines], glyphs: [], notes, beams: [], shouldClipNotesAtClefs: false, ...overrides,
});

for (const [name, distance] of [["sixteenths", 0.02], ["close sixteenths", 0.016]]) {
    test(`the fingerings of a phone's ${name} take turns in two rows instead of printing over each other`, () => {
        const context = renderGrandStaffScene(twoStaffScene(fingeredRun(distance)));
        const fingerings = drawnFingerings(context);

        assert.equal(fingerings.length, 12);
        assertNamesAreClear(fingerings);
        assert.equal(new Set(fingerings.map(({ y }) => y)).size, 2);
        assert.ok(fingerings.every(({ size }) => size >= 8), `${fingerings[0].size}`);
        for (const [index, { x }] of fingerings.entries()) {
            assert.ok(Math.abs(x - fingeringPixelX(-0.5 + (index * distance))) < 1e-6, "over its note");
        }
    });
}

test("fingerings with room keep their one row beside a crowded measure", () => {
    const barline = { x0: -0.27, y0: 0.3, x1: -0.27, y1: -0.7, kind: barlineKind };
    const roomy = [0, 0.15, 0.3].map(x => ({ ...fingeredRun(0, 1)[0], x, fingering: "R2", scoreOnsetBeats: 20 + x }));
    const scene = twoStaffScene([...fingeredRun(0.016), ...roomy]);
    const context = renderGrandStaffScene({ ...scene, lines: [...scene.lines, barline] });
    const later = drawnFingerings(context).filter(({ x }) => x > fingeringPixelX(-0.27));

    assert.deepEqual(later.map(({ size }) => size), [15, 15, 15]);
    assert.equal(new Set(later.map(({ y }) => y)).size, 1);
});

// The second row goes over the first, or else under it: never into what stands there.
const markOver = { x0: -0.55, x1: -0.1, y: 0.64 };
for (const [name, marks, top, bottom] of [
    ["a chord symbol", { directions: [{ kind: directionKinds.text, text: "Cmaj7 Dm7 G7 C", x: -0.52, y: 0.68, endX: null }] }, 0.72, 0.64],
    ["an ending bracket", { endingBrackets: [{ ...markOver, label: "1.", hasLeftHook: true, hasRightHook: false }] }, 0.66, 0.6],
    ["a tuplet bracket", { tupletBrackets: [{ ...markOver, text: "3" }] }, 0.66, 0.62],
    ["an 8va line", { octaveShift: markOver }, 0.66, 0.62],
]) {
    test(`a second row of fingerings stays off ${name} over the first`, () => {
        const { octaveShift, ...overrides } = marks;
        const scene = twoStaffScene(fingeredRun(0.02), overrides);
        if (octaveShift) {
            scene.lines.push({ x0: octaveShift.x0, x1: octaveShift.x1, y0: octaveShift.y, y1: octaveShift.y, kind: octaveShiftLineKind });
        }

        const fingerings = drawnFingerings(renderGrandStaffScene(scene));
        const toPixel = value => 18 + ((1 - value) / 2 * (240 - 36));

        assert.equal(fingerings.length, 12);
        assertNamesAreClear(fingerings);
        assert.ok(fingerings.every(box => box.bottom <= toPixel(top) || box.top >= toPixel(bottom)), JSON.stringify(fingerings));
    });
}

test("a second row of fingerings stays off a slur over the first", () => {
    const slur = { ...markOver, y0: 0.58, y1: 0.58, curveDirection: stemDirectionUp };
    const context = renderGrandStaffScene(twoStaffScene(fingeredRun(0.02), { slurs: [slur] }));
    const fingerings = drawnFingerings(context);

    assert.equal(fingerings.length, 12);
    assertNamesAreClear(fingerings);
    assertSlurIsClear(context, fingerings);
});

test("a second row of fingerings stays off grace notes under the first", () => {
    const chord = { heads: [{ y: 0.45 }], ledgerLineYs: [], stemDirection: stemDirectionUp, stemEndY: 0.49, strokeCount: 1 };
    const scene = twoStaffScene(fingeredRun(0.02), {
        graceGroups: [{ anchorX: -0.38, chords: [chord] }],
        directions: [{ kind: directionKinds.text, text: "Cmaj7 Dm7 G7 C", x: -0.52, y: 0.68, endX: null }],
    });
    const context = renderGrandStaffScene(scene);
    const [headX, headY, radiusX, radiusY] = context.ellipseCalls.find(([, y]) => Math.abs(y - 74.1) < 0.1);

    assert.ok(drawnFingerings(context).every(box => box.right <= headX - radiusX || box.left >= headX + radiusX ||
        box.bottom <= headY - radiusY || box.top >= headY + radiusY));
});

test("a second row of fingerings stays off high notes under the first", () => {
    const notes = fingeredRun(0.02).map((note, index) => index === 3 ? { ...note, y: 0.46 } : note);
    const scene = twoStaffScene(notes, { directions: [{ kind: directionKinds.text, text: "Cmaj7 Dm7 G7 C", x: -0.52, y: 0.68, endX: null }] });
    const context = renderGrandStaffScene(scene);
    const [headX, headY, radiusX, radiusY] = context.ellipseCalls.find(([, y]) => Math.abs(y - 73) < 2);
    const fingerings = drawnFingerings(context);

    assertNamesAreClear(fingerings);
    assert.ok(fingerings.every(box =>
        box.right <= headX - radiusX || box.left >= headX + radiusX || box.bottom <= headY - radiusY || box.top >= headY + radiusY));
});

for (const [name, labelY] of [["over it", -0.12], ["that made room for it", -0.22]]) {
    test(`the lower staff's fingerings take their second row under the first where names are ${name}`, () => {
        const names = fingeredRun(0.08, 4, { fingering: undefined, fingeringY: undefined })
            .map((note, index) => ({ ...note, label: `${"CDEF"[index]}4`, labelY }));
        const fingered = fingeredRun(0.02, 12, { y: -0.6, fingeringY: -0.36 });
        const context = renderGrandStaffScene(twoStaffScene([...names, ...fingered]));
        const boxes = [...drawnFingerings(context), ...drawnNames(context)];

        assert.equal(boxes.length, 16);
        assertNamesAreClear(boxes);
        assert.ok(drawnNames(context).every(({ size }) => size === 16), "The names keep their size.");
    });
}

test("a second row of fingerings stays off the name that a barline moves toward it", () => {
    const barline = { x0: -0.53, y0: 0.3, x1: -0.53, y1: -0.7, kind: barlineKind };
    const name = { ...fingeredRun(0, 1)[0], x: -0.51, label: "A4", labelY: -0.24, y: 0.12, fingering: undefined, fingeringY: undefined };
    const fingered = fingeredRun(0.04, 4, { y: -0.42, fingering: "L31", fingeringY: -0.36 }).map(note => ({ ...note, x: note.x + 0.012 }));
    const scene = twoStaffScene([name, ...fingered]);
    const context = renderGrandStaffScene({ ...scene, lines: [...scene.lines, barline] });
    const [moved] = drawnNames(context);

    assert.ok(moved.x > fingeringPixelX(-0.51) + 1, "The barline moves the name.");
    assertNamesAreClear([moved, ...drawnFingerings(context)]);
});

test("a name beside a second row of fingerings keeps its size", () => {
    const name = { ...fingeredRun(0, 1)[0], x: -0.558, label: "D5", labelY: -0.24, fingering: "L3", y: -0.6, fingeringY: -0.36 };
    const fingered = fingeredRun(0.02, 5, { y: -0.6, fingeringY: -0.36 }).map((note, index) =>
        index % 2 === 0 ? { ...note, y: -0.42, hasStem: true, stemDirection: stemDirectionUp, stemEndY: -0.4 } : note);
    const context = renderGrandStaffScene(twoStaffScene([name, ...fingered]));
    const boxes = [...drawnFingerings(context), ...drawnNames(context)];

    assert.equal(boxes.length, 7);
    assertNamesAreClear(boxes);
    assert.equal(drawnNames(context)[0].size, 16);
});

test("fingerings too close for two rows leave out some of them, and those that are left can be read", () => {
    const fingerings = drawnFingerings(renderGrandStaffScene(twoStaffScene(fingeredRun(0.008))));

    assertNamesAreClear(fingerings);
    assert.ok(fingerings.length >= 6 && fingerings.length < 12, `${fingerings.length} of 12`);
    assert.ok(new Set(fingerings.map(({ y }) => y)).size <= 2);
});

test("grand staff leaves a fingering that clears every barline where it is", () => {
    const context = renderGrandStaffScene(fingeringScene(
        [{ x: 0.1, fingering: "R3" }],
        [{ x0: -0.2, y0: 0.5, x1: -0.2, y1: -0.5, kind: barlineKind }]));

    const [draw] = fingeringDraws(context);
    assert.ok(Math.abs(draw.x - fingeringPixelX(0.1)) < 1e-6);
});

// The bass fingering lane sits in the gap that a chord's stacked treble note names hang into. The names yield in real
// pixels: the stack closes up toward its first row (spacing and font together) just far enough to keep its lowest ink
// above the fingering's, and no further than the same floor crowded labels have. At 240 px a scene unit is 102 px, and the
// fake context measures a 16 px name's ink as ending 12.6 px below its row and a fingering digit as reaching 5 px.
const stackMetrics = {
    C4: { width: 18, actualBoundingBoxAscent: -2.6, actualBoundingBoxDescent: 12.6 },
    E4: { width: 18, actualBoundingBoxAscent: -2.6, actualBoundingBoxDescent: 12.6 },
    G4: { width: 18, actualBoundingBoxAscent: -2.6, actualBoundingBoxDescent: 12.6 },
    L5: { width: 17, actualBoundingBoxAscent: 5, actualBoundingBoxDescent: 5 },
};
const stackPixelToScene = pixel => ((240 - 18 - pixel) / 102) - 1;
const stackNameRows = [90, 108.8, 127.6];

function stackScene(fingering, rows = stackNameRows) {
    return fingeringScene([
        { x: 0, label: "G4", labelY: stackPixelToScene(rows[0]) },
        { x: 0, label: "E4", labelY: stackPixelToScene(rows[1]) },
        { x: 0, label: "C4", labelY: stackPixelToScene(rows[2]) },
        ...fingering,
    ]);
}

function stackDraws(context) {
    return context.fillTextCalls
        .filter(call => /^[CEG]4$/.test(call.args[0]))
        .map(call => ({ text: call.args[0], y: call.args[2], size: Number.parseFloat(/([\d.]+)px/.exec(call.font)[1]) }));
}

test("grand staff closes a name stack up so its ink stays above a fingering in the same column", () => {
    // The fingering's ink starts at 124.5 px, inside the lowest name's (127.6 + 12.6 = 140.2 px).
    const context = renderGrandStaffScene(
        stackScene([{ x: 0, fingering: "L5", fingeringY: stackPixelToScene(129.5) }]), 640, 240, stackMetrics);

    const draws = stackDraws(context);
    assert.equal(draws.length, 3);
    const first = draws.find(draw => draw.text === "G4");
    assert.ok(Math.abs(first.y - stackNameRows[0]) < 1e-9, "the first row stays where it is");
    const expectedScale = (124.5 - 2 - 90) / ((127.6 - 90) + 12.6);
    for (const draw of draws) {
        assert.ok(Math.abs(draw.size - 16 * expectedScale) < 0.01, `expected ${16 * expectedScale}, got ${draw.size}`);
    }

    const lowest = draws.find(draw => draw.text === "C4");
    assert.ok(lowest.y + (12.6 * lowest.size / 16) <= 124.5 - 2 + 1e-6, "the lowest name's ink ends above the fingering's");
    assert.ok(Math.abs(lowest.y - (90 + ((127.6 - 90) * expectedScale))) < 1e-6, "the rows close up toward the first");
});

test("grand staff leaves a name stack alone when a fingering clears it", () => {
    // The fingering's ink starts at 150 px, well below the stack's lowest ink at 140.2 px.
    const context = renderGrandStaffScene(
        stackScene([{ x: 0, fingering: "L5", fingeringY: stackPixelToScene(155) }]), 640, 240, stackMetrics);

    assert.deepEqual(stackDraws(context).map(draw => draw.size), [16, 16, 16]);
    assert.deepEqual(stackDraws(context).map(draw => draw.y), stackNameRows);
});

test("grand staff leaves a name stack alone when no fingering is beside it", () => {
    // 0.2 scene units (60 px) right of the stack: the fingering and the names cannot touch.
    const context = renderGrandStaffScene(
        stackScene([{ x: 0.2, fingering: "L5", fingeringY: stackPixelToScene(129.5) }]), 640, 240, stackMetrics);

    assert.deepEqual(stackDraws(context).map(draw => draw.size), [16, 16, 16]);
});

test("grand staff never closes a name stack up below its floor", () => {
    // Rows 10 px apart with a fingering whose ink starts 17 px under the first: 15 px of room for a 32.6 px stack.
    const context = renderGrandStaffScene(
        stackScene([{ x: 0, fingering: "L5", fingeringY: stackPixelToScene(112) }], [90, 100, 110]), 640, 240, stackMetrics);

    for (const { size } of stackDraws(context)) {
        assert.ok(Math.abs(size - 8) < 1e-9, `expected the 8 px floor (half the normal size), got ${size}`);
    }
});

// The names' ink is 10 px high, from 2.6 px under their row, and the staff ends at 89.4 px. The fingering's ink starts at
// 117 px, so names clear of it start at 102.4 px.
const raisedNameRow = 117 - 2 - 12.6;
const raisedNamesScene = (notes, overrides = {}) => ({
    ...fingeringScene([
        { x: 0, label: "G4", labelY: stackPixelToScene(110), scoreOnsetBeats: 0 },
        { x: 0.2, label: "E4", labelY: stackPixelToScene(110), scoreOnsetBeats: 1 },
        { x: 0, y: -0.9, fingering: "L5", fingeringY: stackPixelToScene(122) },
        ...notes,
    ]),
    ...overrides,
});

test("the names of a measure go up together where one would run into a fingering", () => {
    const scene = raisedNamesScene([{ x: 0.6, label: "C4", labelY: stackPixelToScene(110), scoreOnsetBeats: 4 }]);
    scene.lines.push({ x0: 0.4, y0: 0.5, x1: 0.4, y1: -0.5, kind: barlineKind });

    const draws = stackDraws(renderGrandStaffScene(scene, 640, 240, stackMetrics));

    assert.deepEqual(draws.map(draw => [draw.text, draw.size]), [["G4", 16], ["E4", 16], ["C4", 16]]);
    for (const [index, y] of [raisedNameRow, raisedNameRow, 110].entries()) {
        assert.ok(Math.abs(draws[index].y - y) < 1e-6, `${draws[index].text} at ${draws[index].y}, not ${y}`);
    }
});

test("a name between a stem and a fingering shrinks to the room there is, and the measure's others with it", () => {
    // The stem over G4's name ends at 108 px, which leaves its ink 7 px of the 10 it has at its normal size.
    const stem = { x: 0, y: 0.35, hasStem: true, stemDirection: 1, stemEndY: stackPixelToScene(108) };

    const draws = stackDraws(renderGrandStaffScene(raisedNamesScene([stem]), 640, 240, stackMetrics));

    const [first, next] = draws;
    assert.ok(first.size < 16 && first.size >= 8, `G4 has ${first.size} px`);
    assert.ok(first.y + (first.size * 12.6 / 16) <= 117 - 2 + 1e-6, "clear of the fingering");
    assert.ok(first.y + (first.size * 2.6 / 16) >= 108, "clear of the stem");
    assert.deepEqual([next.text, next.size, next.y], ["E4", first.size, first.y]);
});

test("a stem that passes a name from end to end does not keep the names of its measure down", () => {
    // From a note of the staff below up to a beam over the staff above.
    const stem = { x: -0.01, y: -0.9, hasStem: true, stemDirection: 1, stemEndY: 0.5 };

    const draws = stackDraws(renderGrandStaffScene(raisedNamesScene([stem]), 640, 240, stackMetrics));

    assert.deepEqual(draws.map(draw => [draw.text, draw.size]), [["G4", 16], ["E4", 16]]);
    for (const { text, y } of draws) {
        assert.ok(Math.abs(y - raisedNameRow) < 1e-6, `${text} at ${y}, not ${raisedNameRow}`);
    }
});

test("the name of a held key goes up too, off the fingering", () => {
    const scene = raisedNamesScene([]);
    scene.notes[0].label = "";
    scene.notes.push({
        x: 0, y: 0.35, isFilled: true, label: "C4", labelY: stackPixelToScene(110), isActive: true,
    });

    const draw = stackDraws(renderGrandStaffScene(scene, 640, 240, stackMetrics)).find(({ text }) => text === "C4");

    assert.ok(Math.abs(draw.y - raisedNameRow) < 1e-6, `at ${draw.y}`);
    assert.equal(draw.size, 16);
});

test("grand staff leaves names below a fingering alone", () => {
    // A bass name hangs below the bass staff: under the lane's label, never in its way.
    const context = renderGrandStaffScene(fingeringScene([
        { x: 0, label: "C4", labelY: stackPixelToScene(180) },
        { x: 0, fingering: "L5", fingeringY: stackPixelToScene(129.5) },
    ]), 640, 240, stackMetrics);

    assert.deepEqual(stackDraws(context).map(draw => draw.size), [16]);
});

test("score playback highlight redraws a crowded label at the same fitted size", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const noteX = mapScoreNotationBeatToX(1, 4, 0);
    const note = { y: 0.2, labelY: 0.1, isActive: false, isFilled: true, scoreOnsetBeats: 1, scoreEndBeats: 2 };

    try {
        render(canvas, {
            kind: 0,
            lines: [
                { x0: -0.8, y0: 0.3, x1: 0.8, y1: 0.3, kind: 0 },
                { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            ],
            glyphs: [],
            notes: [
                { ...note, x: noteX, label: "F#4" },
                { ...note, x: noteX + 0.04, label: "Eb4", scoreOnsetBeats: 2, scoreEndBeats: 3 },
            ],
            beams: [],
            shouldClipNotesAtClefs: false,
        });
        startScoreCursor(canvas, {
            anchorSeconds: 0,
            beatsPerMinute: 60,
            beatsPerMeasure: 4,
            firstVisibleMeasure: 0,
            completionSeconds: 5,
            cursorY0: -0.5,
            cursorY1: 0.5,
            visibleMeasureCount: 5,
        });

        const labelCalls = canvas.context.fillTextCalls.filter(call => call.args[0] === "F#4");
        assert.equal(labelCalls.length, 1, "the highlight redraws the highlighted note's label once on the main canvas");
        assert.ok(Number.parseFloat(labelCalls[0].font) < 16, `highlighted label font ${labelCalls[0].font} was not fitted`);
    } finally {
        await harness.dispose();
    }
});

// The highlight redraws the sounding note over the staff, so an uncentred fingering would show beside the first one ("RR1").
test("score playback highlight redraws a fingering centred over its note when note names are hidden", async () => {
    const harness = await createScoreCursorHarness(1);
    const canvas = harness.createCanvas();
    const x = mapScoreNotationBeatToX(1, 4, 0);
    const note = { x, isActive: false, isFilled: true, scoreOnsetBeats: 1, scoreEndBeats: 2 };

    try {
        render(canvas, fingeringScene([
            { ...note, y: 0.35, fingering: "R1", fingeringY: 0.6 },
            { ...note, y: -0.35, fingering: "L5", fingeringY: -0.1 },
        ]));
        startScoreCursor(canvas, {
            anchorSeconds: 0,
            beatsPerMinute: 60,
            beatsPerMeasure: 4,
            firstVisibleMeasure: 0,
            completionSeconds: 5,
            cursorY0: -0.5,
            cursorY1: 0.5,
            visibleMeasureCount: 5,
        });

        assert.deepEqual(
            canvas.context.fillTextCalls.map(call => [call.args[0], call.textAlign]),
            [["R1", "center"], ["L5", "center"]]);
    } finally {
        await harness.dispose();
    }
});

test("grand staff ledger lines extend visibly beyond noteheads", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: 0 },
            { x0: -0.065, y0: -0.1, x1: 0.065, y1: -0.1, kind: 1 },
        ],
        glyphs: [],
        notes: [{ x: 0, y: -0.1, isActive: false, isFilled: true, label: "C#4" }],
        beams: [],
        shouldClipNotesAtClefs: false,
    }, 1280);

    const [firstStaffLine, secondStaffLine, ledgerLine] = context.lineSegments;
    const staffSpace = Math.abs(firstStaffLine.y - secondStaffLine.y);
    const ledgerLineLength = Math.abs(ledgerLine.x1 - ledgerLine.x);
    const noteHeadWidth = context.ellipseCalls[0][2] * 2;
    assert.ok(ledgerLineLength - noteHeadWidth >= (staffSpace * 0.8) - 1e-9);
    const noteHeadOperationIndex = context.operations
        .findIndex(operation => operation.kind === "ellipse");
    const ledgerLineOperationIndex = context.operations
        .findIndex(operation => operation.kind === "line"
            && operation.segment.y === operation.segment.y1
            && Math.abs(operation.segment.x1 - operation.segment.x) === ledgerLineLength);
    assert.ok(ledgerLineOperationIndex > noteHeadOperationIndex);
});

// A tie as GrandStaffTiePlacement describes one over or under two single noteheads.
const scoreTie = overrides => ({
    curveDirection: 1,
    isActive: false,
    tipOffsetInStaffSpaces: 0.7,
    startInsetInStaffSpaces: 0.2,
    endInsetInStaffSpaces: 0.2,
    ...overrides,
});

test("grand staff draws clipped full ties and edge stubs behind noteheads", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        // A clef as wide as a real one, so the notes are clipped where the first measure starts, not after it.
        glyphs: [{ text: "𝄞", x: -0.87, y: 0.1, kind: 0, height: 0.4 }],
        notes: [
            { x: -0.2, y: 0, isActive: false, isFilled: true, label: "C4" },
            { x: 0.2, y: 0, isActive: false, isFilled: true, label: "C4" },
        ],
        beams: [],
        ties: [
            scoreTie({ x0: -0.2, y0: 0, x1: 0.2, y1: 0 }),
            scoreTie({ x0: -0.74, y0: 0, x1: -0.68, y1: 0, curveDirection: 0, isActive: true, startInsetInStaffSpaces: 0 }),
        ],
        shouldClipNotesAtClefs: true,
    }, 640, 240);

    assert.equal(context.filledPathCalls.length, 2);
    const [fullTie, incomingStub] = context.filledPathCalls;
    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    const fullTieStartCenterX = 18 + (0.8 / 2) * 604;
    const fullTieEndCenterX = 18 + (1.2 / 2) * 604;
    assert.ok(Math.abs(fullTie.start.x - (fullTieStartCenterX + staffSpace * 0.2)) < 1e-9);
    assert.ok(Math.abs(fullTie.bezierCurves[0].x1 - (fullTieEndCenterX - staffSpace * 0.2)) < 1e-9);
    assert.ok(Math.abs(fullTie.start.y - (120 + staffSpace * 0.7)) < 1e-9);
    assert.equal(fullTie.bezierCurves.length, 2);
    assert.ok(fullTie.isClosed);
    assert.ok(incomingStub.bezierCurves[0].controlY1 < incomingStub.start.y);
    assert.ok(incomingStub.bezierCurves[0].x1 > incomingStub.start.x);
    assert.ok(Math.abs(incomingStub.start.y - (120 - staffSpace * 0.7)) < 1e-9);
    assert.ok(incomingStub.bezierCurves[0].x1 < 18 + ((-0.68 + 1) / 2) * 604);
    assert.equal(fullTie.fillStyle, "#f8fafc");
    assert.equal(incomingStub.fillStyle, "#22d3ee");
    assert.ok(context.filledPathCalls.every(path => path.clipCalls > 0));
    assert.ok(Math.abs(context.rectCalls[0][0] - (18 + (0.26 / 2) * 604)) < 1e-9);
    assert.ok(
        context.operations.findIndex(operation => operation.kind === "filledPath")
        < context.operations.findIndex(operation => operation.kind === "ellipse"));
});

test("grand staff tie height and tapered thickness derive from staff spacing", () => {
    const scene = {
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        glyphs: [],
        notes: [],
        beams: [],
        ties: [scoreTie({ x0: -0.2, y0: 0, x1: 0.2, y1: 0 })],
        shouldClipNotesAtClefs: false,
    };

    // Tall canvases (28 px staff space), where 0.08 staff space is above the 1.2 px minimum thickness: this test pins the
    // staff-space rule itself, the minimum is pinned by the "at least 1.2 px thick" tests.
    const narrowContext = renderGrandStaffScene(scene, 640, 600);
    const wideContext = renderGrandStaffScene(scene, 1280, 600);
    const narrowTie = narrowContext.filledPathCalls[0];
    const wideTie = wideContext.filledPathCalls[0];
    const staffSpace = Math.abs(
        narrowContext.lineSegments[0].y - narrowContext.lineSegments[1].y);
    const firstArc = narrowTie.bezierCurves[0];
    const returnArc = narrowTie.bezierCurves[1];
    const centerControlY = (firstArc.controlY1 + returnArc.controlY2) / 2;
    const apexHeight = Math.abs(centerControlY - narrowTie.start.y) * 0.75;
    const centerThickness = Math.abs(firstArc.controlY1 - returnArc.controlY2) * 0.75;
    const wideFirstArc = wideTie.bezierCurves[0];
    const wideReturnArc = wideTie.bezierCurves[1];
    const wideCenterControlY = (wideFirstArc.controlY1 + wideReturnArc.controlY2) / 2;
    const wideApexHeight = Math.abs(wideCenterControlY - wideTie.start.y) * 0.75;
    const wideCenterThickness = Math.abs(wideFirstArc.controlY1 - wideReturnArc.controlY2) * 0.75;

    assert.ok(apexHeight >= staffSpace * 0.3 - 1e-9);
    assert.ok(apexHeight <= staffSpace * 0.45 + 1e-9);
    assert.ok(wideApexHeight >= apexHeight);
    assert.ok(wideApexHeight <= staffSpace * 0.45 + 1e-9);
    assert.ok(Math.abs(centerThickness - (staffSpace * 0.08)) < 1e-9);
    assert.ok(Math.abs(wideCenterThickness - (staffSpace * 0.08)) < 1e-9);
});

// The thickest point of a tie, from the control points of its two bezier arcs (each shifted by 2/3 of the thickness).
function tieThickness(filledTie) {
    const [firstArc, returnArc] = filledTie.bezierCurves;
    return Math.abs(firstArc.controlY1 - returnArc.controlY2) * 0.75;
}

// Real scene geometry of the exercise score view: staff lines 0.0738 scene units apart, on the smallest clamped canvas
// (916 x 240), which makes a staff space 7.5 px.
const scoreViewTieScene = ties => ({
    kind: 0,
    lines: [
        { x0: -0.92, y0: 0.5155, x1: 0.96, y1: 0.5155, kind: 0 },
        { x0: -0.92, y0: 0.4417, x1: 0.96, y1: 0.4417, kind: 0 },
    ],
    glyphs: [],
    notes: [],
    beams: [],
    ties,
    shouldClipNotesAtClefs: false,
});

test("dotted rests draw their augmentation dots to the right of the rest", () => {
    const scene = { ...scoreViewTieScene([]), glyphs: [
        { text: "𝄿", x: 0, y: 0.45, kind: 10, height: 0.22, dots: 2 },
    ] };
    const context = renderGrandStaffScene(scene, 916, 240);

    assert.equal(context.arcCalls.length, 2);
    assert.ok(context.arcCalls[0][0] > 458);
    assert.ok(context.arcCalls[1][0] > context.arcCalls[0][0]);
    assert.equal(context.arcCalls[0][1], context.arcCalls[1][1]);
});

test("light mode draws score ties black while keeping active ties distinguishable", () => {
    const context = renderGrandStaffScene(scoreViewTieScene([
        scoreTie({ x0: -0.2, y0: 0.45, x1: 0.2, y1: 0.45 }),
        scoreTie({ x0: 0.2, y0: 0.45, x1: 0.5, y1: 0.45, isActive: true }),
    ]), 916, 240, undefined, true);

    assert.equal(context.filledPathCalls[0].fillStyle, "#000000");
    assert.equal(context.filledPathCalls[1].fillStyle, "#0369a1");
});

test("grand staff ties stay at least 2 px thick on the smallest score canvas", () => {
    const context = renderGrandStaffScene(
        scoreViewTieScene([scoreTie({ x0: -0.2, y0: 0.45, x1: 0.2, y1: 0.45 })]),
        916,
        240);

    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    assert.ok(Math.abs(staffSpace - 7.5) < 0.05, `staff space ${staffSpace}`);
    assert.ok(
        tieThickness(context.filledPathCalls[0]) >= 2 - 1e-9,
        `thickness ${tieThickness(context.filledPathCalls[0])} px`);
});

test("grand staff ties keep their minimum thickness and scale on larger canvases", () => {
    for (const [height, expectedStaffSpace] of [[460, 15.6], [544, 18.7], [900, 31.9]]) {
        const context = renderGrandStaffScene(
            scoreViewTieScene([scoreTie({ x0: -0.2, y0: 0.45, x1: 0.2, y1: 0.45 })]),
            916,
            height);

        const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
        assert.ok(Math.abs(staffSpace - expectedStaffSpace) < 0.2, `staff space ${staffSpace} at ${height}`);
        assert.ok(
            Math.abs(tieThickness(context.filledPathCalls[0]) - Math.max(staffSpace * 0.08, 2)) < 1e-9,
            `thickness ${tieThickness(context.filledPathCalls[0])} at ${height} px`);
    }
});

test("grand staff keeps a tie's tapered shape and endpoint gaps when it thickens it", () => {
    const tie = scoreTie({ x0: -0.2, y0: 0.45, x1: 0.2, y1: 0.45 });
    for (const height of [240, 900]) {
        const context = renderGrandStaffScene(scoreViewTieScene([tie]), 916, height);
        const filled = context.filledPathCalls[0];
        const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
        const startCenterX = 18 + (0.8 / 2) * (916 - 36);
        const endCenterX = 18 + (1.2 / 2) * (916 - 36);

        // Both arcs run between the same two points (a lens, zero thickness at the ends), the scene's insets from the note
        // centres: only the control points move when the tie is thickened.
        assert.equal(filled.bezierCurves.length, 2);
        assert.ok(filled.isClosed);
        assert.ok(Math.abs(filled.start.x - (startCenterX + staffSpace * 0.2)) < 1e-9, `height ${height}`);
        assert.ok(Math.abs(filled.bezierCurves[0].x1 - (endCenterX - staffSpace * 0.2)) < 1e-9, `height ${height}`);
        assert.equal(filled.bezierCurves[0].x1, filled.bezierCurves[1].x);
        assert.equal(filled.bezierCurves[0].y1, filled.bezierCurves[1].y);
        assert.equal(filled.bezierCurves[1].x1, filled.start.x);
        assert.equal(filled.bezierCurves[1].y1, filled.start.y);
    }
});

test("grand staff starts the tie that arrives at a row at the opening barline, with no gap before it", () => {
    // The scene's X values are float-derived: ScoreX0 (-0.56f) - 0.02 arrives as -0.5800000023841858.
    const arriving = scoreTie({ x0: -0.5800000023841858, y0: 0.45, x1: -0.54, y1: 0.45, startInsetInStaffSpaces: 0 });

    const context = renderGrandStaffScene(scoreViewTieScene([arriving]), 916, 240);

    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    const start = context.filledPathCalls[0].start.x;
    assert.ok(Math.abs(start - (18 + (0.42 / 2) * 880)) < 1e-3, `starts at ${start}`);
    // It reaches over its note as any other tie does, and is long enough to see.
    const end = context.filledPathCalls[0].bezierCurves[0].x1;
    assert.ok(Math.abs(end - (18 + (0.46 / 2) * 880 - staffSpace * 0.2)) < 1e-3);
    assert.ok(end - start >= 10, `${end - start} px long`);
});

test("grand staff tie stops short of a stem or a chord's heads by the insets of its scene", () => {
    const context = renderGrandStaffScene(
        scoreViewTieScene([scoreTie({
            x0: -0.2, y0: 0.45, x1: 0.2, y1: 0.45, startInsetInStaffSpaces: 0.8, endInsetInStaffSpaces: 0.8,
        })]),
        916,
        240);

    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    const tie = context.filledPathCalls[0];
    assert.ok(Math.abs(tie.start.x - (18 + (0.8 / 2) * 880 + staffSpace * 0.8)) < 1e-9);
    assert.ok(Math.abs(tie.bezierCurves[0].x1 - (18 + (1.2 / 2) * 880 - staffSpace * 0.8)) < 1e-9);
});

test("grand staff tie between neighbouring sixteenths still reaches from head to head, clear of the heads", () => {
    // Measure 19 of "I Hope You Die" in a five-measure row on a 1316 px canvas: the heads are 1.07 staff spaces apart, and
    // a head is 1.2 wide, so a tie beside them would have no room at all.
    const tie = scoreTie({ x0: 0, y0: 0.45, x1: 0.0164, y1: 0.45, curveDirection: 0, tipOffsetInStaffSpaces: 1.1 });

    const context = renderGrandStaffScene(scoreViewTieScene([tie]), 1316, 304);

    const staffSpace = Math.abs(context.lineSegments[0].y - context.lineSegments[1].y);
    const noteCenterY = 304 - 18 - ((0.45 + 1) / 2) * 268;
    const filled = context.filledPathCalls[0];
    const length = filled.bezierCurves[0].x1 - filled.start.x;
    assert.ok(length >= staffSpace - 1e-9, `${length} px long, staff space ${staffSpace}`);
    // The tips are already past the top of the heads (0.44 staff space), and the arc only rises from there.
    assert.ok(filled.start.y < noteCenterY - staffSpace * 0.44);
    assert.ok(filled.bezierCurves[0].controlY1 < filled.start.y);
});

test("grand staff ties arriving from the left edge are at least 2 px thick too", () => {
    // The half tie of a note at the start of the next row: from the score's left edge to the first note.
    const context = renderGrandStaffScene(
        scoreViewTieScene([scoreTie({ x0: -0.56, y0: 0.45, x1: -0.535, y1: 0.45, curveDirection: 0, startInsetInStaffSpaces: 0 })]),
        916,
        240);

    assert.ok(tieThickness(context.filledPathCalls[0]) >= 2 - 1e-9);
});

test("grand staff scenes without ties keep their previous canvas operations", () => {
    const scene = {
        kind: 0,
        lines: [{ x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 }],
        glyphs: [],
        notes: [{ x: 0, y: 0, isActive: false, isFilled: true, label: "C4" }],
        beams: [],
        shouldClipNotesAtClefs: false,
    };

    const omittedTies = renderGrandStaffScene(scene);
    const emptyTies = renderGrandStaffScene({ ...scene, ties: [] });

    assert.equal(omittedTies.curveCalls.length, 0);
    assert.equal(emptyTies.curveCalls.length, 0);
    assert.equal(omittedTies.filledPathCalls.length, 0);
    assert.equal(emptyTies.filledPathCalls.length, 0);
    assert.equal(omittedTies.strokeCalls, emptyTies.strokeCalls);
    assert.equal(omittedTies.ellipseCalls.length, emptyTies.ellipseCalls.length);
    assert.deepEqual(omittedTies.lineSegments, emptyTies.lineSegments);
});

test("grand staff draws a slur as the music-theory book does: a tapered arc over its heads, clear of them", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        glyphs: [],
        notes: [
            { x: -0.2, y: 0, isActive: false, isFilled: true, label: "C4" },
            { x: 0.2, y: 0.05, isActive: false, isFilled: true, label: "E4" },
        ],
        beams: [],
        slurs: [{ x0: -0.2, y0: 0, x1: 0.2, y1: 0.05, curveDirection: 0 }],
        shouldClipNotesAtClefs: false,
    });

    const staffSpace = 0.1 * 102;
    const [slur] = context.filledPathCalls;
    const [outer, inner] = slur.bezierCurves;
    const [startHead, endHead] = context.ellipseCalls;
    const middleY = curve => (curve.y + (3 * curve.controlY1) + (3 * curve.controlY2) + curve.y1) / 8;
    // p. 151: the tips stand over the middle of the heads, a staff space up, and the arc is 0.19 staff space at its thickest.
    assertClose(slur.start.x, startHead[0], "the start");
    assertClose(slur.start.y, startHead[1] - staffSpace, "the start's distance from its head");
    assertClose(outer.x1, endHead[0], "the end");
    assertClose(outer.y1, endHead[1] - staffSpace, "the end's distance from its head");
    assertClose(middleY(inner) - middleY(outer), 0.19 * staffSpace, "the thickness");
});

test("grand staff slurs curve away from the note group, opposite a downward automatic stem", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        glyphs: [],
        notes: [],
        beams: [],
        // curveDirection 0 = StemDirection.Up: canvas.js bows the curve toward negative scene-Y
        // (screen-down) when the direction constant is Up (see drawTie's identical convention).
        slurs: [{ x0: -0.2, y0: 0, x1: 0.2, y1: 0, curveDirection: 0 }],
        shouldClipNotesAtClefs: false,
    });

    const slur = context.filledPathCalls[0];
    const midpointY = (slur.start.y + slur.bezierCurves[0].y1) / 2;
    const curveMidY = (slur.bezierCurves[0].controlY1 + slur.bezierCurves[0].controlY2) / 2;
    assert.ok(curveMidY < midpointY);
});

test("grand staff slurs arch as high as the scene says when the notes under them need more than their length gives", () => {
    const getSlurHeightInStaffSpaces = heightInStaffSpaces => {
        const context = renderGrandStaffScene({
            kind: 0,
            lines: [
                { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
                { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
            ],
            glyphs: [],
            notes: [],
            beams: [],
            slurs: [{ x0: -0.2, y0: 0, x1: 0.2, y1: 0, curveDirection: 0, heightInStaffSpaces }],
            shouldClipNotesAtClefs: false,
        });
        const [slur] = context.filledPathCalls;
        const [outer, inner] = slur.bezierCurves;
        return (slur.start.y - ((outer.controlY1 + inner.controlY1) / 2)) / (0.1 * 102);
    };

    const usualHeight = getSlurHeightInStaffSpaces(undefined);
    assertClose(getSlurHeightInStaffSpaces(0), usualHeight, "no height from the scene");
    assertClose(getSlurHeightInStaffSpaces(usualHeight / 2), usualHeight, "less than its length gives");
    assertClose(getSlurHeightInStaffSpaces(3.4), 3.4, "more than its length gives");
});

test("grand staff scenes without slurs keep their previous canvas operations", () => {
    const scene = {
        kind: 0,
        lines: [{ x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 }],
        glyphs: [],
        notes: [{ x: 0, y: 0, isActive: false, isFilled: true, label: "C4" }],
        beams: [],
        shouldClipNotesAtClefs: false,
    };

    const omittedSlurs = renderGrandStaffScene(scene);
    const emptySlurs = renderGrandStaffScene({ ...scene, slurs: [] });

    assert.equal(omittedSlurs.filledPathCalls.length, 0);
    assert.equal(emptySlurs.filledPathCalls.length, 0);
    assert.equal(omittedSlurs.strokeCalls, emptySlurs.strokeCalls);
});

test("grand staff draws an arpeggiate mark as a wavy line using curves", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        glyphs: [],
        notes: [],
        beams: [],
        arpeggioMarks: [{ x: -0.3, y0: -0.1, y1: 0.1, isNonArpeggiate: false }],
        shouldClipNotesAtClefs: false,
    });

    assert.ok(context.curveCalls.length > 0, "expected the wavy arpeggiate mark to use curves");
});

test("grand staff draws a non-arpeggiate mark as a straight bracket, distinct from the wavy line", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        ],
        glyphs: [],
        notes: [],
        beams: [],
        arpeggioMarks: [{ x: -0.3, y0: -0.1, y1: 0.1, isNonArpeggiate: true }],
        shouldClipNotesAtClefs: false,
    });

    assert.equal(context.curveCalls.length, 0, "a bracket should not use any curves");
    assert.ok(context.lineSegments.length > 0, "expected straight bracket line segments");
});

test("grand staff draws a glissando/slide line straight between noteheads, distinct from other line kinds", () => {
    const context = renderGrandStaffScene({
        kind: 0,
        lines: [
            { x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 },
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
            { x0: -0.2, y0: 0, x1: 0.2, y1: 0.05, kind: glissandoLineKind },
        ],
        glyphs: [],
        notes: [],
        beams: [],
        shouldClipNotesAtClefs: false,
    });

    const glissandoSegment = context.lineSegments.find(
        segment => segment.x === mapXForTest(-0.2) && segment.x1 === mapXForTest(0.2));
    assert.ok(glissandoSegment, "expected a straight line segment between the two note X positions");
});

function mapXForTest(value) {
    const padding = 18;
    return padding + ((value + 1) / 2) * Math.max(0, 640 - (padding * 2));
}

test("grand staff scenes without arpeggio marks keep their previous canvas operations", () => {
    const scene = {
        kind: 0,
        lines: [{ x0: -0.8, y0: 0.2, x1: 0.8, y1: 0.2, kind: 0 }],
        glyphs: [],
        notes: [{ x: 0, y: 0, isActive: false, isFilled: true, label: "C4" }],
        beams: [],
        shouldClipNotesAtClefs: false,
    };

    const omittedMarks = renderGrandStaffScene(scene);
    const emptyMarks = renderGrandStaffScene({ ...scene, arpeggioMarks: [] });

    assert.equal(omittedMarks.curveCalls.length, emptyMarks.curveCalls.length);
    assert.equal(omittedMarks.strokeCalls, emptyMarks.strokeCalls);
});

function reviewMarkScene(notes, { glyphs = [], bands = [], ties = [], lines = undefined } = {}) {
    return {
        kind: 0,
        lines: lines ?? [
            { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
            { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: 0 },
        ],
        glyphs,
        notes: notes.map(note => ({ isActive: false, isFilled: true, hasStem: false, flagCount: 0, label: "C4", ...note })),
        beams: [],
        ties,
        bands,
        shouldClipNotesAtClefs: false,
    };
}

const reviewMarkClean = 0;
const reviewMarkTiming = 1;
const reviewMarkPitch = 2;
const reviewMarkMissed = 3;

// The halos are the stroked rounded rectangles (the annotation bands are filled ones).
function ringsOf(context) {
    return context.roundRectCalls.filter(call => call.stroked);
}

test("grand staff paints no background behind the annotation rows in dark mode", () => {
    const context = renderGrandStaffScene(reviewMarkScene(
        [{ x: 0, y: 0 }],
        { bands: [{ x0: -0.9, y0: -0.6, x1: 0.9, y1: -0.8 }] }));

    assert.equal(context.roundRectCalls.length, 0);
    assert.equal(context.fillCalls.length, 1, "only the note head is filled");
});

test("review marks draw one ring per marked note and nothing for a clean or unmarked note", () => {
    const context = renderGrandStaffScene(reviewMarkScene([
        { x: -0.4, y: 0, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 },
        { x: -0.2, y: 0, reviewMark: reviewMarkClean, reviewMarkGroup: 1 },
        { x: 0, y: 0, reviewMark: reviewMarkMissed, reviewMarkGroup: 2 },
        { x: 0.2, y: 0 },
    ]));

    assert.equal(ringsOf(context).length, 2);
    // Both rings are drawn around a head, and the heads themselves are still drawn.
    assert.equal(context.ellipseCalls.length, 4);
});

test("review marks leave scenes without marks (or with only clean marks) exactly as they were", () => {
    const notes = [{ x: -0.2, y: 0 }, { x: 0.2, y: 0 }];
    const plain = renderGrandStaffScene(reviewMarkScene(notes));
    const allClean = renderGrandStaffScene(reviewMarkScene(notes.map((note, index) => ({
        ...note,
        reviewMark: reviewMarkClean,
        reviewMarkGroup: index,
    }))));

    assert.equal(ringsOf(allClean).length, 0);
    assert.deepEqual(allClean.operations, plain.operations);
    assert.equal(allClean.strokeCalls, plain.strokeCalls);
});

test("review marks are shape coded as well as colored: thick pitch ring, dashed missed ring, plain timing ring", () => {
    const context = renderGrandStaffScene(reviewMarkScene([
        { x: -0.4, y: 0, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 },
        { x: 0, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 1 },
        { x: 0.4, y: 0, reviewMark: reviewMarkMissed, reviewMarkGroup: 2 },
    ]));

    const [timing, pitch, missed] = ringsOf(context);
    assert.deepEqual(timing.lineDash, []);
    assert.deepEqual(pitch.lineDash, []);
    assert.ok(missed.lineDash.length >= 2 && missed.lineDash.every(length => length > 0));
    assert.ok(pitch.lineWidth > timing.lineWidth);
    assert.equal(new Set([timing.strokeStyle, pitch.strokeStyle, missed.strokeStyle]).size, 3);
});

test("review marks draw a ring around the heads of a chord as one halo", () => {
    const context = renderGrandStaffScene(reviewMarkScene([
        { x: 0, y: 0.1, reviewMark: reviewMarkPitch, reviewMarkGroup: 4 },
        { x: 0, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 4 },
        { x: 0, y: -0.1, reviewMark: reviewMarkPitch, reviewMarkGroup: 4 },
    ]));

    assert.equal(ringsOf(context).length, 1);
    const ring = ringsOf(context)[0];
    const headCenters = context.ellipseCalls.map(call => call[1]);
    const headHeight = context.ellipseCalls[0][3] * 2;
    assert.ok(ring.y < Math.min(...headCenters) - (headHeight / 2));
    assert.ok(ring.y + ring.height > Math.max(...headCenters) + (headHeight / 2));
});

test("review marks give two groups at the same beat on different staves a ring each", () => {
    const context = renderGrandStaffScene(reviewMarkScene([
        { x: 0, y: 0.5, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 },
        { x: 0, y: -0.5, reviewMark: reviewMarkTiming, reviewMarkGroup: 1 },
    ]));

    assert.equal(ringsOf(context).length, 2);
});

test("review marks wrap a note's accidental instead of cutting through it", () => {
    const accidentalX = -0.019;
    const context = renderGrandStaffScene(reviewMarkScene(
        [{ x: 0, y: 0, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 }],
        { glyphs: [{ text: "♯", x: accidentalX, y: 0, kind: 1, height: 0.1 }] }));

    const ring = ringsOf(context)[0];
    const accidentalCenter = mapXForTest(accidentalX);
    assert.ok(ring.x < accidentalCenter, "the ring must start left of the accidental's center");
    assert.ok(ring.x + (ring.lineWidth / 2) < accidentalCenter - 1);
});

test("review marks stay clear of an annotation strip and never draw over their own head", () => {
    // The head sits about 4 px above the strip, so there is no room for a full ring below it.
    const staffSpace = 10.2;
    const headY = 0.0;
    const stripTopY = headY - ((staffSpace * 0.4 + 4) / 102);
    const context = renderGrandStaffScene(reviewMarkScene(
        [{ x: 0, y: headY, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 }],
        { bands: [{ x0: -0.9, y0: stripTopY, x1: 0.9, y1: stripTopY - 0.3 }] }));

    const ring = ringsOf(context)[0];
    const stripTop = context.ellipseCalls[0][1] + (staffSpace * 0.4 + 4);
    const headBottom = context.ellipseCalls[0][1] + context.ellipseCalls[0][3];
    assert.ok(ring.y + ring.height + (ring.lineWidth / 2) < stripTop, "the ring's outer edge must stay above the strip");
    assert.ok(ring.y + ring.height - (ring.lineWidth / 2) >= headBottom - 1e-9, "the ring must not cut into the head");
});

test("review marks stay off a neighbouring head, and share the space with a neighbour's own ring", () => {
    const neighbourX = 0.0736; // 22.2 px between centers: the heads are 12.2 px wide, so 10 px of free space
    const unmarkedNeighbour = renderGrandStaffScene(reviewMarkScene([
        { x: 0, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 },
        { x: neighbourX, y: 0 },
    ]));
    const markedNeighbour = renderGrandStaffScene(reviewMarkScene([
        { x: 0, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 },
        { x: neighbourX, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 1 },
    ]));

    const neighbourHeadLeft = unmarkedNeighbour.ellipseCalls[1][0] - unmarkedNeighbour.ellipseCalls[1][2];
    const [ring] = ringsOf(unmarkedNeighbour);
    assert.ok(ring.x + ring.width + (ring.lineWidth / 2) <= neighbourHeadLeft, "ring touches the neighbouring head");
    const [first, second] = ringsOf(markedNeighbour);
    assert.ok(first.x + first.width + (first.lineWidth / 2) <= second.x - (second.lineWidth / 2) + 1e-9,
        "two neighbouring rings overlap");
});

test("review marks stay off barlines and rests", () => {
    const barlineX = -0.0334; // 4 px left of the head's left edge, as for the first note of a measure
    const lines = [
        { x0: -0.8, y0: 0.1, x1: 0.8, y1: 0.1, kind: 0 },
        { x0: -0.8, y0: 0, x1: 0.8, y1: 0, kind: 0 },
        { x0: barlineX, y0: 0.2, x1: barlineX, y1: -0.2, kind: 2 },
    ];
    const context = renderGrandStaffScene(reviewMarkScene(
        [{ x: 0, y: 0, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 }],
        { lines, glyphs: [{ text: "𝄽", x: 0.0736, y: 0.05, kind: 10, height: 0.12 }] }));

    const ring = ringsOf(context)[0];
    assert.ok(ring.x - (ring.lineWidth / 2) >= mapXForTest(barlineX), "the ring crosses the barline");
    const restHalfWidth = 0.1 * 102 * grandStaffMarks["𝄽"].width / 2;
    assert.ok(ring.x + ring.width + (ring.lineWidth / 2) <= mapXForTest(0.0736) - restHalfWidth + 1e-9,
        "the ring reaches into the rest");
});

test("review marks are drawn under the noteheads and the ties", () => {
    const context = renderGrandStaffScene(reviewMarkScene(
        [
            { x: -0.2, y: 0, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 },
            { x: 0.2, y: 0 },
        ],
        { ties: [scoreTie({ x0: -0.2, y0: 0, x1: 0.2, y1: 0 })] }));

    const ringIndex = context.operations.findIndex(operation => operation.kind === "roundRect");
    const firstHeadIndex = context.operations.findIndex(operation => operation.kind === "ellipse");
    const tieIndex = context.operations.findIndex(operation => operation.kind === "filledPath");
    assert.ok(ringIndex >= 0 && ringIndex < firstHeadIndex, "the ring must be drawn before any notehead");
    assert.ok(ringIndex < tieIndex, "the ring must be drawn before the tie");
});

test("review marks never use the verdict channel", () => {
    // A note that carries both a live verdict (Late, orange) and a Pitch review mark gets the mark's own ring color,
    // not the verdict's.
    const context = renderGrandStaffScene(reviewMarkScene([
        { x: 0, y: 0, verdict: 3, reviewMark: reviewMarkPitch, reviewMarkGroup: 0 },
    ]));

    assert.equal(ringsOf(context).length, 1);
    assert.equal(ringsOf(context)[0].strokeStyle, "#ea6a64");
    assert.notEqual(ringsOf(context)[0].strokeStyle, verdictColors[3]);
});

for (const [mode, isLightMode] of [["dark", false], ["light", true]]) {
    test(`a ${mode} review ring takes the color of the verdict it sums up`, () => {
        // One color keeps one meaning: a timing ring is the early/late color, a pitch ring the wrong-pitch color and a
        // missed ring the missed color. The ring's shape (solid, thick, dashed) tells it apart from the head.
        const context = renderGrandStaffScene(reviewMarkScene([
            { x: -0.4, y: 0, verdict: 2, reviewMark: reviewMarkTiming, reviewMarkGroup: 0 },
            { x: 0, y: 0, verdict: 1, reviewMark: reviewMarkPitch, reviewMarkGroup: 1 },
            { x: 0.4, y: 0, verdict: 6, reviewMark: reviewMarkMissed, reviewMarkGroup: 2 },
        ]), 640, 240, undefined, isLightMode);

        assert.deepEqual(ringsOf(context).map(ring => ring.strokeStyle), context.ellipseStyles);
    });
}
