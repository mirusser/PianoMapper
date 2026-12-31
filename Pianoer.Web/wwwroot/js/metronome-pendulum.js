// The swinging arm of the metronome over the grand staff (StaffMetronome.razor). audio.js hands over the sections of beats it
// clicks, and every frame is placed on them by the audio clock, as the score cursor is, so the arm cannot drift from the clicks.
import { toAudioTime } from "./audio-clock.js";

// Where the arm leans while nothing clicks; app.css draws it there too.
const restAngle = 26;
const restlessSwingSeconds = 0.5;
const settleMilliseconds = 200;

let metronome = null;
let drawnSection = null;
let angle = restAngle;
let angleBefore = restAngle;
let changedAt; // The time of the first frame after a change.
let animationFrame;

export function startPendulum(sections) {
    metronome = [];
    for (const section of sections) {
        // The arm goes on from the side where the section before leaves it. The first click, which can be a later beat than
        // the grid's first, as in a pickup, finds it where it rests.
        const before = metronome.at(-1);
        const swingsBefore = before
            ? Math.round(countSwings(section.startSeconds, before) - countSwings(section.startSeconds, section))
            : Math.round(section.firstBeatIndex / getClicksPerSwing(section));
        metronome.push({ ...section, swingsBefore });
    }

    settle();
}

// Counts the measures from another beat, `beats` after the first one. The arm swings on as it did.
export function movePendulumDownbeat(beats) {
    if (metronome) {
        const [section] = metronome;
        section.anchorSeconds += beats * section.secondsPerBeat;
        section.startSeconds = section.anchorSeconds;
        section.firstBeatIndex -= beats;
        section.swingsBefore += beats / getClicksPerSwing(section);
    }
}

export function stopPendulum() {
    if (metronome) {
        metronome = null;
        settle();
    }
}

// Where the arm is at a time of the audio clock, the kind of the last click and how bright it still lights the weight (1 to
// 0); null while nothing clicks. The arm is at a side on every beat, and the first click finds it where it rests.
export function readSwing(audioTimeSeconds, beats) {
    const { anchorSeconds, secondsPerBeat, beatsPerMeasure, groupStartBeatIndices, beatCount, firstBeatIndex } = beats;
    const elapsedBeats = audioTimeSeconds === null ? -1 : (audioTimeSeconds - anchorSeconds) / secondsPerBeat;
    if (elapsedBeats < 0 || (beatCount !== null && elapsedBeats >= beatCount)) {
        return null;
    }

    const clicksPerSwing = getClicksPerSwing(beats);
    // Past two swings a second the arm would shake, so it takes a shorter way.
    const reach = restAngle *
        Math.min(1, Math.max(0.6, Math.sqrt(secondsPerBeat * clicksPerSwing / restlessSwingSeconds)));

    const click = Math.floor(elapsedBeats);
    const beatInMeasure = click % beatsPerMeasure;
    const beat = beatInMeasure === 0 ? "downbeat"
        : groupStartBeatIndices.includes(beatInMeasure) ? "group"
            : clicksPerSwing > 1 ? "subdivision" : "beat";
    const lightSeconds = Math.min(0.26, 0.75 * secondsPerBeat);
    const light = Math.max(0, 1 - ((elapsedBeats - click) * secondsPerBeat / lightSeconds)) ** 1.6;
    return {
        angle: reach * Math.cos(Math.PI * countSwings(audioTimeSeconds, beats)),
        beat,
        flash: click < firstBeatIndex ? 0 : beat === "subdivision" ? light * 0.55 : light,
    };
}

// How often the arm has swung by a time, whole on every beat it swings to.
function countSwings(audioTimeSeconds, beats) {
    const swingSeconds = beats.secondsPerBeat * getClicksPerSwing(beats);
    return ((audioTimeSeconds - beats.anchorSeconds) / swingSeconds) + (beats.swingsBefore ?? 0);
}

// In 6/8, 9/8 and 12/8 the clicks are eighth notes and the beat is a dotted quarter.
function getClicksPerSwing({ beatsPerMeasure, groupStartBeatIndices }) {
    const isCompound = groupStartBeatIndices.length > 1 &&
        groupStartBeatIndices.length * 3 === beatsPerMeasure &&
        groupStartBeatIndices.every((start, index) => start === index * 3);
    return isCompound ? 3 : 1;
}

// The arm goes on from where it is instead of jumping to where it belongs.
function settle() {
    angleBefore = angle;
    changedAt = undefined;
    animationFrame ??= requestAnimationFrame(draw);
}

function draw(frameTimestamp) {
    const audioTimeSeconds = metronome && toAudioTime(frameTimestamp);
    const section = metronome && (metronome.findLast(({ startSeconds }) => startSeconds <= audioTimeSeconds) ?? metronome[0]);
    if (section !== drawnSection) {
        drawnSection = section;
        settle();
    }

    const swing = section && readSwing(audioTimeSeconds, section);
    // A count-in ends by itself, a moment before the page stops it.
    if (metronome && !swing && audioTimeSeconds > metronome[0].anchorSeconds) {
        stopPendulum();
    }

    changedAt ??= frameTimestamp;
    const unsettled = Math.max(0, 1 - ((frameTimestamp - changedAt) / settleMilliseconds)) ** 2;
    const target = swing?.angle ?? restAngle;
    angle = target + ((angleBefore - target) * unsettled);
    const isMoving = metronome !== null || unsettled > 0;

    // Looked up on every frame: the learner can take the metronome off the page and put it back while it runs.
    const button = document.getElementById("staff-metronome");
    if (button) {
        show(button, swing, isMoving);
    }

    animationFrame = isMoving ? requestAnimationFrame(draw) : undefined;
}

function show(button, swing, isMoving) {
    if (swing) {
        button.dataset.beat = swing.beat;
        button.style.setProperty("--metronome-flash", swing.flash);
    } else {
        delete button.dataset.beat;
        button.style.removeProperty("--metronome-flash");
    }

    if (isMoving) {
        button.style.setProperty("--metronome-angle", `${angle}deg`);
    } else {
        button.style.removeProperty("--metronome-angle");
    }
}
