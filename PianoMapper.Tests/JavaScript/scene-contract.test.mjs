import assert from "node:assert/strict";
import test from "node:test";

// Pins the JS half of the scene contract that crosses the Blazor/JS interop seam in
// wwwroot/js/canvas.js. Canvas.js matches these values against C# enum ordinals by hand — there
// is no shared source of truth between the two languages. If a C# enum's ordinals change without
// canvas.js, the matching assertions in PianoMapper.Tests/UnitTests/GrandStaffSceneContractTests.cs
// stay green while these fail (or vice versa), which is the point: either side drifting alone
// shows up as a failure.
import {
    accidentalGlyphKind,
    accidentalMarkGlyphKind,
    barlineKind,
    braceLineKind,
    beatLineKind,
    clefGlyphKind,
    cursorLineKind,
    directionKinds,
    finalBarlineKind,
    glissandoLineKind,
    grandStaffSceneKind,
    keySignatureGlyphKind,
    ledgerLineKind,
    mapAbsoluteBeatToScoreX,
    octaveShiftLineKind,
    octaveShiftNumeralGlyphKind,
    repeatBackwardLineKind,
    repeatBothLineKind,
    repeatForwardLineKind,
    restGlyphKind,
    reviewMarkClean,
    reviewMarkMissed,
    reviewMarkPitch,
    reviewMarkTiming,
    staffLineKind,
    stemDirectionUp,
    timeSignatureGlyphKind,
    tremoloSpans,
    verdictColors,
    verdictMarks,
} from "../../PianoMapper.Web/wwwroot/js/canvas.js";
import { dynamicLetters, grandStaffMarks } from "../../PianoMapper.Web/wwwroot/js/grand-staff-marks.js";
import { grandStaffSigns } from "../../PianoMapper.Web/wwwroot/js/grand-staff-signs.js";

test("scene kind constants match PianoCanvasSceneKind ordinals", () => {
    assert.equal(grandStaffSceneKind, 0); // PianoCanvasSceneKind.GrandStaff
});

test("line kind constants match GrandStaffLineKind ordinals", () => {
    assert.equal(staffLineKind, 0);
    assert.equal(ledgerLineKind, 1);
    assert.equal(barlineKind, 2);
    assert.equal(cursorLineKind, 3);
    assert.equal(beatLineKind, 4);
    assert.equal(glissandoLineKind, 5);
    assert.equal(octaveShiftLineKind, 6);
    assert.equal(braceLineKind, 7);
    assert.equal(finalBarlineKind, 8);
    assert.equal(repeatForwardLineKind, 9);
    assert.equal(repeatBackwardLineKind, 10);
    assert.equal(repeatBothLineKind, 11);
});

test("direction kinds match GrandStaffDirectionKind ordinals", () => {
    assert.deepEqual(directionKinds, { text: 0, expression: 1, boxedText: 2, dynamics: 3, pedal: 4, hairpin: 5 });
});

test("tremolo spans match GrandStaffTremoloSpan ordinals", () => {
    assert.deepEqual(tremoloSpans, { none: 0, betweenStems: 1, betweenHeads: 2 });
});

test("clef glyph kind constant matches GrandStaffGlyphKind.Clef ordinal", () => {
    assert.equal(clefGlyphKind, 0);
});

test("accidental glyph kind constant matches GrandStaffGlyphKind.Accidental ordinal", () => {
    assert.equal(accidentalGlyphKind, 1);
});

test("signature and accidental mark kind constants match GrandStaffGlyphKind ordinals", () => {
    assert.equal(keySignatureGlyphKind, 2);
    assert.equal(timeSignatureGlyphKind, 3);
    assert.equal(accidentalMarkGlyphKind, 8);
});

test("the accidentals' outlines reach as far as GrandStaffSceneBuilder.GetAccidentalInk says", () => {
    const ink = ["♯", "♭", "♮", "𝄪", "𝄫"].map(text => {
        const { width, top, bottom } = grandStaffSigns[text];
        return [text, -top, bottom, width];
    });
    assert.deepEqual(ink, [
        ["♯", 1.376, 1.356, 0.952],
        ["♭", 1.732, 0.632, 0.84],
        ["♮", 1.524, 1.5, 0.66],
        ["𝄪", 0.516, 0.488, 1.008],
        ["𝄫", 1.732, 0.632, 1.74],
    ]);
});

test("the clefs' outlines reach as far as GrandStaffSceneBuilder.GetClefInk says", () => {
    const ink = ["𝄞", "𝄢"].map(text => [text, -grandStaffSigns[text].top, grandStaffSigns[text].bottom]);
    assert.deepEqual(ink, [["𝄞", 4.68, 2.76], ["𝄢", 1, 2.344]]);
});

test("octave-shift numeral kind constant matches GrandStaffGlyphKind ordinal", () => {
    assert.equal(octaveShiftNumeralGlyphKind, 9);
});

test("every mark has an outline of the height that the scene reckons with", () => {
    // GrandStaffSceneContractTests.cs pins the same heights on GrandStaffSceneBuilder.GetMarkHeight.
    const heights = {
        "●": 0.4, "–": 0.14, ">": 0.92, "^": 1.3, "▾": 0.92, "𝄒": 1.06, "𝄓": 2.03,
        "tr": 1.54, "𝆗": 1.19, "𝆘": 1.19, "𝆜𝆠𝆝": 1.69, "𝆜𝆝": 1, "𝆜𝆜𝆝": 1.01, "𝄐": 1.6, "𝄑": 1.6,
    };
    for (const [text, height] of Object.entries(heights)) {
        const { top, bottom } = grandStaffMarks[text];
        assert.ok(Math.abs(bottom - top - height) < 0.011, `${text} is ${bottom - top}`);
    }
});

test("the letters of dynamics stay inside the reach that the scene keeps for them", () => {
    // Their baseline is 0.57 staff spaces under the middle of the lane. GrandStaffDirectionBuilder.DynamicReachInStaffSpaces.
    const [above, below] = [
        Math.max(...Object.values(dynamicLetters).map(letter => -letter.top)) - 0.57,
        Math.max(...Object.values(dynamicLetters).map(letter => letter.bottom)) + 0.57,
    ];
    assert.ok(above > 1.2 && above <= 1.35, `they reach ${above} up`);
    assert.ok(below > 1.3 && below <= 1.35, `they reach ${below} down`);
});

test("every rest has an outline that reaches as far from its place as the scene reckons with", () => {
    // GrandStaffSceneContractTests.cs pins the same numbers on GrandStaffSceneBuilder.GetRestInk.
    const inks = {
        "𝄻": [0.25, 0.33], "𝄼": [0.26, 0.25], "𝄽": [1.55, 1.44], "𝄾": [0.86, 0.99],
        "𝄿": [0.86, 2.04], "𝅀": [1.87, 2.02], "𝅁": [1.86, 3.04], "𝅂": [2.87, 3.05],
    };
    for (const [text, [above, below]] of Object.entries(inks)) {
        const { top, bottom } = grandStaffMarks[text];
        assert.ok(Math.abs(-top - above) < 0.011 && Math.abs(bottom - below) < 0.011, `${text} reaches ${-top} and ${bottom}`);
    }
});

test("rest glyph kind constant matches GrandStaffGlyphKind.Rest ordinal", () => {
    assert.equal(restGlyphKind, 10);
});

test("review mark constants match ReviewMark ordinals", () => {
    assert.equal(reviewMarkClean, 0);
    assert.equal(reviewMarkTiming, 1);
    assert.equal(reviewMarkPitch, 2);
    assert.equal(reviewMarkMissed, 3);
});

test("stem direction up constant matches StemDirection.Up ordinal", () => {
    assert.equal(stemDirectionUp, 0);
});

test("verdict colors array has one entry per Verdict ordinal, in order", () => {
    // Must stay length 8, in Verdict's declared order: Correct, WrongPitch, Early, Late,
    // TooShort, TooLong, Missed, Extra. A new Verdict value needs a new entry appended here.
    assert.equal(verdictColors.length, 8);
});

test("verdict marks have one entry per Verdict ordinal, in order", () => {
    // The shape beside a graded head, so a grade never rests on its color alone. Same order as verdictColors.
    assert.deepEqual(verdictMarks, [
        "check", // Correct
        "cross", // WrongPitch
        "earlyWedge", // Early
        "lateWedge", // Late
        "shortEndTick", // TooShort
        "longEndTick", // TooLong
        "dashedHead", // Missed
        "plus", // Extra
    ]);
});

test("score cursor X mapping mirrors GrandStaffLayout.ScoreX0/ScoreX1/VisibleMeasureCount", () => {
    // These three literals (-0.74, 0.96, 5) are canvas.js's own copy of
    // PianoMapper.Core/Rendering/GrandStaffLayout.cs's ScoreX0/ScoreX1/VisibleMeasureCount,
    // duplicated so the score-playback cursor can animate off the Web Audio clock without a
    // per-frame interop round trip (see the comment above scoreCursorX0 in canvas.js). If Core's
    // constants change, these expected values must change with them.
    const beatsPerMeasure = 4;
    assert.ok(Math.abs(mapAbsoluteBeatToScoreX(0, beatsPerMeasure, 0) - -0.74) < 1e-9);
    assert.ok(Math.abs(mapAbsoluteBeatToScoreX(20, beatsPerMeasure, 0) - 0.96) < 1e-9);
});
