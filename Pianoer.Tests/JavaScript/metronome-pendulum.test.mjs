import assert from "node:assert/strict";
import test from "node:test";

import { movePendulumDownbeat, readSwing, startPendulum, stopPendulum } from "../../Pianoer.Web/wwwroot/js/metronome-pendulum.js";
import { withAudioClock } from "./fake-audio-clock.mjs";

// Beat 1 at 10 s of the audio clock.
const metronome = (beatsPerMeasure, beatsPerMinute, groupStartBeatIndices = [0], options = {}) => ({
    anchorSeconds: 10,
    secondsPerBeat: 60 / beatsPerMinute,
    beatsPerMeasure,
    groupStartBeatIndices,
    beatCount: null,
    firstBeatIndex: 0,
    ...options,
});

const near = (actual, expected, message) => assert.ok(Math.abs(actual - expected) < 1e-6, `${message}: ${actual}, not ${expected}`);

test("the arm reaches a side on every click, starting from where it rests, and beat 1 is the downbeat", () => {
    const grid = metronome(4, 60);
    const clicks = [10, 11, 12, 13, 14].map(time => readSwing(time, grid));

    assert.deepEqual(clicks.map(swing => Math.round(swing.angle)), [26, -26, 26, -26, 26]);
    assert.deepEqual(clicks.map(swing => swing.beat), ["downbeat", "beat", "beat", "beat", "downbeat"]);
    assert.deepEqual(clicks.map(swing => swing.flash), [1, 1, 1, 1, 1]);
    near(readSwing(10.5, grid).angle, 0, "Halfway between two clicks the arm is upright");
    assert.equal(readSwing(10.5, grid).flash, 0, "The light of a click is out before the next one.");
});

test("in 6/8, 9/8 and 12/8 the arm swings once for a dotted beat, and the clicks in between light up less", () => {
    for (const beatsPerMeasure of [6, 9, 12]) {
        const groupStarts = Array.from({ length: beatsPerMeasure / 3 }, (_, index) => index * 3);
        const grid = metronome(beatsPerMeasure, 120, groupStarts);
        for (let click = 0; click < beatsPerMeasure * 2; click++) {
            const swing = readSwing(10 + (click * 0.5), grid);
            const inMeasure = click % beatsPerMeasure;
            const dottedBeat = click / 3;
            near(swing.angle, [26, 13, -13, -26, -13, 13][click % 6], `${beatsPerMeasure}/8, click ${click}`);
            assert.equal(swing.beat, inMeasure === 0 ? "downbeat" : Number.isInteger(dottedBeat) ? "group" : "subdivision");
            assert.equal(swing.flash < 1, swing.beat === "subdivision");
        }
    }
});

test("5/8 and 7/8 swing with every click and mark the start of each group", () => {
    const beats = groupStarts => count => Array.from({ length: count }, (_, click) => readSwing(10 + click, metronome(count, 60, groupStarts)));

    assert.deepEqual(beats([0, 2])(5).map(swing => swing.beat), ["downbeat", "beat", "group", "beat", "beat"]);
    assert.deepEqual(beats([0, 3, 5])(7).map(swing => swing.beat), ["downbeat", "beat", "beat", "group", "beat", "group", "beat"]);
    assert.deepEqual(beats([0, 2])(5).map(swing => Math.sign(swing.angle)), [1, -1, 1, -1, 1]);
});

test("past two swings a second the arm takes a shorter way, still in step", () => {
    const grid = metronome(3, 300);

    near(readSwing(10, grid).angle, -readSwing(10.2, grid).angle, "Both sides are as far");
    assert.ok(readSwing(10, grid).angle > 13 && readSwing(10, grid).angle < 26);
    assert.equal(Math.round(readSwing(10, metronome(3, 60)).angle), 26);
});

test("the arm stands still before the first click and after a count-in's last beat", () => {
    const grid = metronome(3, 60, [0], { beatCount: 3 });

    assert.equal(readSwing(9.99, grid), null);
    assert.equal(readSwing(12.99, grid).beat, "beat");
    assert.equal(readSwing(13, grid), null);
    assert.equal(readSwing(null, grid), null, "Without audio nothing clicks.");
});

test("a click that did not sound does not light up, as when a score goes on in the middle of a beat", () => {
    const grid = metronome(4, 60, [0], { firstBeatIndex: 6 });

    assert.equal(readSwing(15.05, grid).flash, 0);
    assert.equal(readSwing(16, grid).flash, 1);
});

test("the pendulum follows the audio clock on every frame, and comes to rest when the click stops", async () => {
    await withPendulum(async ({ element, frame }) => {
        startPendulum([metronome(4, 60, [0], { anchorSeconds: 1000 })]);

        // The clock reads 999.95 s at 5000 ms, so the first click is due at 5050 ms.
        frame(5010);
        assert.deepEqual([element.dataset.beat, element.style.get("--metronome-angle")], [undefined, "26deg"]);
        frame(5050);
        assert.deepEqual([element.dataset.beat, element.style.get("--metronome-flash")], ["downbeat", 1]);
        frame(6050);
        assert.deepEqual([element.dataset.beat, element.style.get("--metronome-angle")], ["beat", "-26deg"]);

        stopPendulum();
        frame(6060);
        assert.equal(element.dataset.beat, undefined);
        assert.match(element.style.get("--metronome-angle"), /^-\d/, "It does not jump to its place.");
        frame(6500);
        assert.equal(element.style.size, 0, "What the stylesheet draws at rest is left.");
        assert.equal(frame(6520), false, "A still metronome asks for no frames.");
    });
});

test("the arm keeps swinging from side to side where a run changes its meter or completes a pickup", async () => {
    await withPendulum(async ({ element, frame }) => {
        // A count-in of four beats, then a pickup, which is beat 4, and the measure after it.
        startPendulum([
            metronome(4, 60, [0], { anchorSeconds: 1000, startSeconds: 1000 }),
            metronome(4, 60, [0], { anchorSeconds: 1001, startSeconds: 1004, firstBeatIndex: 3 }),
        ]);

        // The first click is due at 5050 ms, as above. Every beat gets the frame before it too, as on the page.
        const swings = [0, 1, 2, 3, 4, 5, 6].map(beat => {
            frame(5034 + (beat * 1000));
            frame(5050 + (beat * 1000));
            return [element.dataset.beat, Math.round(Number.parseFloat(element.style.get("--metronome-angle")))];
        });

        assert.deepEqual(swings, [
            ["downbeat", 26], ["beat", -26], ["beat", 26], ["beat", -26],
            ["beat", 26], ["downbeat", -26], ["beat", 26],
        ]);
        stopPendulum();
        frame(12000);
        frame(12500);
    });
});

test("the first click of a score that opens with a pickup finds the arm where it rests", async () => {
    await withPendulum(async ({ element, frame }) => {
        // A pickup of the last beat in 4/4, and of the second half of a measure in 6/8.
        for (const [score, angles] of [
            [metronome(4, 60, [0], { anchorSeconds: 997, startSeconds: 1000, firstBeatIndex: 3 }), [26, -26, 26]],
            [metronome(6, 60, [0, 3], { anchorSeconds: 997, startSeconds: 1000, firstBeatIndex: 3 }), [26, 13, -13, -26]],
        ]) {
            startPendulum([score]);

            assert.deepEqual(angles.map((_, click) => {
                frame(5050 + (click * 1000));
                return Math.round(Number.parseFloat(element.style.get("--metronome-angle")));
            }), angles);
            stopPendulum();
            frame(12000);
            frame(12500);
        }
    });
});

test("the arm does not jump where a pickup of half a beat shifts the run's beats against its count-in", async () => {
    await withPendulum(async ({ element, frame }) => {
        startPendulum([
            metronome(4, 60, [0], { anchorSeconds: 1000, startSeconds: 1000 }),
            metronome(4, 60, [0], { anchorSeconds: 1000.5, startSeconds: 1004, firstBeatIndex: 4 }),
        ]);

        const [before, after, downbeat] = [3990, 4000, 4500].map(time => {
            frame(5050 + time);
            return Number.parseFloat(element.style.get("--metronome-angle"));
        });

        assert.ok(Math.abs(after - before) < 1, `The arm goes from ${before} to ${after} degrees in a frame.`);
        assert.equal(downbeat, -26);
        assert.equal(element.dataset.beat, "downbeat");
        stopPendulum();
        frame(12000);
        frame(12500);
    });
});

test("a pendulum counted from another beat swings on without a jump, and lights up the new beat 1", async () => {
    await withPendulum(async ({ element, frame }) => {
        const read = time => {
            frame(time);
            return [element.dataset.beat, Math.round(Number.parseFloat(element.style.get("--metronome-angle")))];
        };
        startPendulum([metronome(4, 60, [0], { anchorSeconds: 1000, startSeconds: 1000 })]);
        assert.deepEqual([read(5050), read(6050), read(6950)], [["downbeat", 26], ["beat", -26], ["beat", 25]]);

        // The third click, 0.1 s from now, becomes beat 1.
        movePendulumDownbeat(-2);

        assert.deepEqual([read(6960), read(7050), read(8050), read(11050)], [["beat", 25], ["downbeat", 26], ["beat", -26], ["downbeat", 26]]);
        stopPendulum();
        frame(12000);
        frame(12500);
    });
});

test("a pendulum taken off the page and put back goes on in step", async () => {
    await withPendulum(async ({ element, page, frame }) => {
        startPendulum([metronome(4, 60, [0], { anchorSeconds: 1000 })]);
        page.element = null;
        frame(5300);
        page.element = element;
        frame(7050);

        assert.deepEqual([element.dataset.beat, element.style.get("--metronome-angle")], ["beat", "26deg"]);
        stopPendulum();
        frame(8000);
    });
});

// Runs `body` with the metronome's button on the page. The audio clock reads 999.95 s at 5000 ms of the page's clock, and
// frame(time) draws the frame that was asked for, or returns false when none was.
async function withPendulum(body) {
    const style = new Map();
    style.setProperty = (name, value) => style.set(name, value);
    style.removeProperty = name => style.delete(name);
    const element = { dataset: {}, style };
    const page = { element };
    let requested = null;
    const values = {
        document: { getElementById: id => id === "staff-metronome" ? page.element : null },
        requestAnimationFrame: callback => {
            requested = callback;
            return 1;
        },
    };
    const originals = Object.keys(values).map(name => [name, Object.getOwnPropertyDescriptor(globalThis, name)]);
    for (const [name, value] of Object.entries(values)) {
        Object.defineProperty(globalThis, name, { configurable: true, value });
    }

    const frame = time => {
        const draw = requested;
        requested = null;
        draw?.(time);
        return draw !== null;
    };
    try {
        await withAudioClock(5000, 999.95, () => body({ element, page, frame }));
    } finally {
        for (const [name, descriptor] of originals) {
            if (descriptor) {
                Object.defineProperty(globalThis, name, descriptor);
            } else {
                delete globalThis[name];
            }
        }
    }
}
