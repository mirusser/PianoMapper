// The audio clock (AudioContext.currentTime, in seconds) on the page clock (performance.now() and event timestamps, in
// milliseconds). Every conversion between the two goes through here, so a key press is graded, the FP-10 sounds and the
// score cursor moves on one clock.
//
// Firefox moves currentTime on only once per audio block (11 or 21 ms) and not at all while the page is busy, so a
// single reading can lag the audio by tens of milliseconds, but never lead it. Of the readings from the last second, the
// one with the smallest gap between the page clock and the audio clock saw the freshest audio clock, and every
// conversion uses that gap. A reading further behind than a block can lag means the audio clock itself fell back, and the
// readings start over.

const readingWindowMilliseconds = 1000;
const maximumLagMilliseconds = 100;
// Readings are taken this often while audio runs, so the gap is fresh when a key press or a schedule needs it.
const readingIntervalMilliseconds = 50;

const readings = [];
let audioContext;
let readingTimer;

export function attachAudioClock(context) {
    detachAudioClock();
    audioContext = context;
    readClock();
    readingTimer = window.setInterval(readClock, readingIntervalMilliseconds);
}

export function detachAudioClock() {
    if (readingTimer !== undefined) {
        window.clearInterval(readingTimer);
        readingTimer = undefined;
    }

    audioContext = undefined;
    readings.length = 0;
}

// The page-clock time, in milliseconds, at which the audio clock reads `audioTimeSeconds`.
export function toPageTime(audioTimeSeconds) {
    return (audioTimeSeconds * 1000) + readClock();
}

// The audio-clock time, in seconds, at page-clock time `pageTimeMilliseconds` (an event's timeStamp, a frame's time);
// null while no audio runs.
export function toAudioTime(pageTimeMilliseconds) {
    return audioContext ? (pageTimeMilliseconds - readClock()) / 1000 : null;
}

// Takes a reading and returns the gap, page clock minus audio clock in milliseconds, that conversions use.
function readClock() {
    const now = performance.now();
    const gap = now - (audioContext.currentTime * 1000);
    while (readings.length > 0 && now - readings[0].pageTime > readingWindowMilliseconds) {
        readings.shift();
    }

    if (readings.length > 0 && gap - getSmallestGap() > maximumLagMilliseconds) {
        readings.length = 0;
    }

    readings.push({ pageTime: now, gap });
    return getSmallestGap();
}

function getSmallestGap() {
    let smallest = Number.POSITIVE_INFINITY;
    for (const reading of readings) {
        smallest = Math.min(smallest, reading.gap);
    }

    return smallest;
}
