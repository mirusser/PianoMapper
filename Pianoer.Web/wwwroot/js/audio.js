import { readPreference, writePreference } from "./local-library.js";
import {
    defaultPianoVelocity,
    getAllPianoSampleLayers,
    getPianoSamplesForVelocity,
    selectPianoSample,
} from "./piano-samples.js";
import {
    createSoundSourceCookie,
    defaultSoundSource,
    externalMidiSoundSource,
    isSoundSource,
    readSoundSourcePreference,
} from "./audio-preferences.js";
import { attachAudioClock, detachAudioClock, toAudioTime, toPageTime } from "./audio-clock.js";
import { movePendulumDownbeat, startPendulum, stopPendulum } from "./metronome-pendulum.js";
import {
    clearMidiOutput,
    hasMidiOutput,
    sendMidiNoteOff,
    sendMidiNoteOn,
} from "./midi.js";

let audioContext;
// Listens for the user gesture that audio waits for, until it comes or audio runs without one.
let userGestureWait;
// Starts audio again after the phone stopped it, from the moment it first ran.
let interruptionWatch;
let midiSoundWaits = false;
let masterGain;
let analyser;
let soundSource = defaultSoundSource;
const activeNotes = new Map();
// Notes whose key came up while the sustain pedal was down: they sound until it comes up, or until their key is struck again.
const pedalHeldNotes = new Set();
// Notes whose noteOn is still waiting for its piano samples, by note id (the latest per id): a noteOff or clear
// arriving in that window has no active note to release, so it is remembered here and applied once the note exists.
const pendingNotes = new Map();
const scheduledScoreNotes = new Map();
// The events of the running score that are not in the audio graph yet, in the order they start.
let waitingScoreEvents = [];
let waitingScoreAnchorSeconds;
let scoreInterval;
const scheduledMetronomeClicks = new Set();
const schedulingDelaysMilliseconds = [];
let totalSchedulingSamples = 0;
const pianoBuffers = new Map();
const pianoSampleLoads = new Map();
const warmingPianoLayers = new Set();
// The MP3 bytes of samples that are downloaded, or on their way, but not decoded yet, by file name.
const pianoSampleDownloads = new Map();
let metronomeInterval;
// The beats it clicks, in stretches of one meter and tempo: each lasts from its `startSeconds` until the next one starts, and
// counts its beats from its `anchorSeconds`, a beat 1. The first is the one that the next click belongs to.
let metronomeSections = [];
let metronomeVolume = 1;
let metronomeTimbre = "sine";
let nextMetronomeBeatIndex;
let metronomeBeatCount = null;

const autoplayTimeoutMilliseconds = 1000;
const startTimeoutMilliseconds = 5000;
const userGestureEvents = ["pointerdown", "pointerup", "keydown", "click"];
const synthAttackSeconds = 0.012;
// A recording has its own attack. This only takes the edge off its start.
const pianoAttackSeconds = 0.003;
const audibleShareOfPeak = 0.02;
const soundStartLeadSeconds = 0.002;
const soundStartSearchSeconds = 0.1;
const releaseSeconds = 0.08;
const minimumEnvelopeGain = 0.0001;
const fullVolume = 1;
const metronomeLookaheadSeconds = 0.2;
const metronomeSchedulerIntervalMilliseconds = 25;
const metronomeClickDurationSeconds = 0.04;
// A click may start this late and still sound its first beat (immediately) instead of skipping it: an exercise starts
// its click on the learner's first key, which is already a few milliseconds in the past by the time it is requested.
const metronomeStartGraceSeconds = 0.05;
// A metronome that is heard again leaves out a beat closer than this: its click could be over before the audio thread got it.
const metronomeResumeLeadSeconds = 0.1;
// A note or a click for the FP-10 is handed to the MIDI port only this long before it is due, with its exact timestamp.
// Firefox cannot take back a message once it is on the port (MIDIOutput.clear() and close() drop nothing), so a score
// handed over in full kept playing on the FP-10 after Stop. Longer than the lead a metronome starts with, so its first
// click goes out with the start and not from a timer, which the page's work after the start held up until it was over.
const externalMidiLeadSeconds = 0.1;
// A score note ends this long before its key is struck again on the MIDI piano. Browsers time every message by itself, so of
// two for the same moment the strike could arrive first, and the late release then cut the new note short. Firefox drops the
// fraction of a millisecond from each wait, and in Chromium a fresher reading of the audio clock while a score is handed over
// makes the notes after it earlier by up to an audio block (15 ms seen with large ones).
const externalMidiRestrikeGapSeconds = 0.02;
// Notes that start this close together are struck together: the times of one beat can be a rounding apart.
const sameStrikeSeconds = 0.001;
// A score note for the PC sounds enters the audio graph only this long before it is due. Chromium renders every started
// note all the time, also one that is due minutes later: with a long score's thousand notes in the graph at once, a phone
// could not render the audio in time, so the sound broke up and the audio clock, and the cursor with it, fell behind.
// Still long enough for a page that is busy, or hidden and down to one timer a second, to add the next notes in time.
const scoreLookaheadSeconds = 3;
const scoreSchedulerIntervalMilliseconds = 500;
const metronomeMidiDownbeatVelocity = 100;
const metronomeDownbeatPeakGain = 0.55;
const harmonics = [
    { multiplier: 1, gain: 0.72 },
    { multiplier: 2, gain: 0.2 },
    { multiplier: 3, gain: 0.08 },
];
const pianoSampleBaseUrl = new URL("../audio/piano/salamander/", import.meta.url);

// Tries to start audio as the page opens, without a click or key press, and returns whether the browser let it. If not, the
// page is told once audio can start: in the learner's first click, tap or key press, or when a slow device got there late.
export async function startWithoutUserGesture(dotNetReference) {
    const wait = userGestureWait = new AbortController();
    const tellPage = () => {
        if (!wait.signal.aborted) {
            wait.abort();
            dotNetReference.invokeMethodAsync("HandleAudioAllowedAsync")
                .catch(error => console.error("Pianoer could not enable audio.", error));
        }
    };
    const handleGesture = () => {
        // A finger that goes down may scroll, so it only counts for the browser when it lifts. Escape never counts.
        if (navigator.userActivation?.isActive !== false) {
            tellPage();
        }
    };
    for (const type of userGestureEvents) {
        document.addEventListener(type, handleGesture, { capture: true, signal: wait.signal });
    }

    // Firefox says beforehand that it would refuse. Chromium has no such API: there only trying tells.
    if (navigator.getAutoplayPolicy?.("audiocontext") === "disallowed") {
        return false;
    }

    if (await startAudioContext(autoplayTimeoutMilliseconds)) {
        wait.abort();
        return true;
    }

    void audioContext.resume().then(tellPage);
    // Decode what the first tap plays while waiting for it: on a phone that takes more than half a second. Samples that
    // cannot be loaded yet are tried again when audio starts.
    ensurePianoSamplesLoaded(defaultPianoVelocity).catch(() => { });
    return false;
}

// Downloads every piano sample as the page opens, so that audio can be enabled, and played at any velocity, once the
// connection or the server is gone. The page keeps the bytes itself instead of leaving them to a browser cache: the
// development service worker caches nothing, and on an address with a certificate warning, such as the development server
// opened from a phone, Chromium neither registers a service worker nor keeps responses in its HTTP cache.
export function startPianoSampleDownload() {
    void downloadPianoSamples();
}

export async function initialize() {
    if (!await startAudioContext(startTimeoutMilliseconds)) {
        throw new Error(`Web Audio is ${audioContext.state}.`);
    }

    try {
        soundSource = await readPreference("sound") ?? defaultSoundSource;
    } catch {
        soundSource = readSoundSourcePreference(document.cookie);
    }
    midiSoundWaits = soundSource === externalMidiSoundSource && !hasMidiOutput();
    if (midiSoundWaits) {
        soundSource = defaultSoundSource;
    } else if (soundSource === "synth") {
        // Synth is no longer offered: it only stands in below while the piano samples cannot load.
        soundSource = defaultSoundSource;
        await storeSoundPreference(soundSource);
    }

    if (!masterGain) {
        masterGain = audioContext.createGain();
        masterGain.gain.value = 0.35;
    }

    if (!analyser) {
        analyser = audioContext.createAnalyser();
        analyser.fftSize = 2048;
        analyser.smoothingTimeConstant = 0.2;
        masterGain.connect(analyser);
        analyser.connect(audioContext.destination);
    }

    if (soundSource === "piano") {
        try {
            await ensurePianoSamplesLoaded(defaultPianoVelocity);
        } catch {
            // A first visit may not have downloaded all the sampled instruments yet.
            soundSource = "synth";
        }
    } else if (soundSource === externalMidiSoundSource) {
        ensureMidiOutputAvailable();
    }

    attachAudioClock(audioContext);
    resumeAfterInterruptions();
    return {
        audioTimeSeconds: audioContext.currentTime,
    };
}

export async function noteOn(
    noteId,
    frequency,
    startTimeSeconds,
    shouldMeasureLatency,
    velocity = defaultPianoVelocity) {
    ensureReady();
    releasePedalHeldNotes(startTimeSeconds, note => note.frequency === frequency);
    const pending = beginPendingNote(noteId, startTimeSeconds);
    let sample;
    try {
        if (soundSource === "piano") {
            // Schedule a warm key in this input callback. A cold key only needs its own sample.
            sample = selectPianoSample(frequency, velocity);
            if (!pianoBuffers.has(sample.fileName)) {
                await loadPianoSample(sample);
                void warmPianoLayer(velocity, sample);
            }
        } else if (soundSource === externalMidiSoundSource) {
            ensureMidiOutputAvailable();
        }
    } catch (error) {
        endPendingNote(noteId, pending);
        throw error;
    }

    const isLatestNote = endPendingNote(noteId, pending);
    if (isLatestNote) {
        releaseNote(noteId, audioContext.currentTime);
    }

    if (shouldMeasureLatency) {
        totalSchedulingSamples++;
        schedulingDelaysMilliseconds.push(Math.max(0, performance.now() - toPageTime(startTimeSeconds)));
        if (schedulingDelaysMilliseconds.length > 500) {
            schedulingDelaysMilliseconds.shift();
        }
    }

    const startTime = Math.max(startTimeSeconds, audioContext.currentTime);
    const note = createNote(noteId, frequency, velocity, startTime, fullVolume, sample);
    note.frequency = frequency;
    if (isLatestNote && pending.releaseTimeSeconds === undefined) {
        if (pending.isHeldByPedal) {
            pedalHeldNotes.add(note);
        } else {
            activeNotes.set(noteId, note);
        }

        return;
    }

    // Released while it was waiting for its samples (or replaced by a newer note of the same pitch): play it for the
    // time it was held, starting from when it could actually start, so a short tap is a short note, not a stuck one.
    releaseNodes(note, startTime + Math.max(0, pending.releaseTimeSeconds - startTimeSeconds));
}

export async function setSoundSource(source) {
    ensureReady();
    if (!isSoundSource(source)) {
        throw new RangeError(`Unknown sound source: ${source}`);
    }

    if (source === soundSource) {
        return;
    }

    if (source === "piano") {
        await ensurePianoSamplesLoaded(defaultPianoVelocity);
    } else if (source === externalMidiSoundSource) {
        ensureMidiOutputAvailable();
    }

    clear(audioContext.currentTime);
    stopScore();
    soundSource = source;
    midiSoundWaits = false;
    await storeSoundPreference(source);
}

// Whether the learner chose the MIDI piano's sound, but audio started before the piano was connected.
export function isMidiSoundWaiting() {
    return midiSoundWaits;
}

async function storeSoundPreference(source) {
    try {
        await writePreference("sound", source);
    } catch {
        // Sound remains usable for this visit; retain the existing cookie fallback.
        document.cookie = createSoundSourceCookie(source);
    }
}

export function getSoundSource() {
    return soundSource;
}

export function getCurrentTime() {
    ensureInitialized();
    return audioContext.currentTime;
}

export async function scheduleScore(events) {
    await prepareScoreSound(events);
    createScoreNotes(events, 0);
}

// Schedules a score whose event times are offsets from an anchor this function picks (`leadSeconds` after the audio
// clock) and returns that anchor in audio-clock seconds. The caller cannot pick it: it does not know how long building
// and passing the events takes, and Firefox neither refreshes `currentTime` during a task nor gives the audio thread
// the nodes a task created until it ends. An anchor read before that work left the first notes already past when
// they arrived, and a past note is silent or cut short. So the anchor is read at the start of a task of its own, and
// that task ends right after the notes are created.
//
// With `click`, the metronome starts in that same task, on the same anchor: started by the caller once it knew the anchor,
// its first click was over before the audio thread got it.
export async function scheduleScoreAhead(packedEvents, leadSeconds, velocity, click = null) {
    const events = unpackScoreEvents(packedEvents, velocity);
    await prepareScoreSound(events);
    const anchorSeconds = await pickAnchorAhead(leadSeconds);
    if (click) {
        // The click goes first: handing a long score to the FP-10 takes longer than the lead. The notes of the score it
        // replaces end before that, as ending them silences the FP-10.
        stopScore();
        startScoreClick(click, anchorSeconds);
    }

    createScoreNotes(events, anchorSeconds);
    await nextTask();
    return anchorSeconds;
}

function startScoreClick(click, playsFromSeconds) {
    const scoreStartSeconds = playsFromSeconds - click.scorePositionSeconds;
    clickSections(
        moveSections(click.sections, scoreStartSeconds),
        // Resumed within the start's grace after a beat, it would sound that beat again, just before the score plays on.
        playsFromSeconds,
        click.volume,
        click.timbre,
        null,
        metronomeStartGraceSeconds);
}

// A long score's events arrive as one byte array of float64 triples (frequency, start offset, duration), which Blazor
// hands over in a few milliseconds where a thousand event objects took a tenth of a second of WebAssembly time.
function unpackScoreEvents(packedEvents, velocity) {
    const values = new Float64Array(packedEvents.slice().buffer);
    const events = [];
    for (let index = 0; index < values.length; index += 3) {
        events.push({
            noteId: `score-${index / 3}`,
            frequency: values[index],
            velocity,
            startTimeSeconds: values[index + 1],
            durationSeconds: values[index + 2],
        });
    }

    return events;
}

// The audio-clock time `leadSeconds` from now, in a task of its own. In the first task after the page was busy, Firefox still
// reads the audio clock from before that work, however long it took; in the second it is at most a block behind, which
// toAudioTime makes up for.
async function pickAnchorAhead(leadSeconds) {
    await nextTask();
    await nextTask();
    return toAudioTime(performance.now()) + leadSeconds;
}

function nextTask() {
    return new Promise(resolve => setTimeout(resolve));
}

async function prepareScoreSound(events) {
    ensureReady();
    if (soundSource === "piano") {
        const velocities = [...new Set(events.map(event => event.velocity ?? defaultPianoVelocity))];
        await Promise.all(velocities.map(ensurePianoSamplesLoaded));
    } else if (soundSource === externalMidiSoundSource) {
        ensureMidiOutputAvailable();
    }
}

function createScoreNotes(events, anchorSeconds) {
    stopScore();

    waitingScoreEvents = soundSource === externalMidiSoundSource ? createKeyStrikes(events) : [...events];
    waitingScoreAnchorSeconds = anchorSeconds;
    createDueScoreNotes();
    if (waitingScoreEvents.length > 0) {
        scoreInterval = window.setInterval(createDueScoreNotes, scoreSchedulerIntervalMilliseconds);
    }
}

// What the MIDI piano's keys do for the events, which are in the order they start. The score can have two notes on one key, from
// both hands or two voices, and the first release would end both. Struck together they are one strike. Struck while the other
// is held, the key goes up for the restrike gap (see externalMidiRestrikeGapSeconds) and down again. Either way it stays down
// until the longer note ends. Half of the time until the next strike always stays.
function createKeyStrikes(events) {
    const strikes = [];
    const lastStrikes = new Map();
    for (const event of events) {
        const key = frequencyToMidiNumber(event.frequency);
        const last = lastStrikes.get(key);
        const secondsSinceLast = last ? event.startTimeSeconds - last.startTimeSeconds : Number.POSITIVE_INFINITY;
        if (secondsSinceLast < sameStrikeSeconds) {
            last.durationSeconds = Math.max(last.durationSeconds, secondsSinceLast + event.durationSeconds);
            continue;
        }

        const strike = { ...event };
        if (last && last.durationSeconds > secondsSinceLast - externalMidiRestrikeGapSeconds) {
            strike.durationSeconds = Math.max(event.durationSeconds, last.durationSeconds - secondsSinceLast);
            last.durationSeconds = Math.max(secondsSinceLast - externalMidiRestrikeGapSeconds, secondsSinceLast / 2);
        }

        lastStrikes.set(key, strike);
        strikes.push(strike);
    }

    return strikes;
}

function createDueScoreNotes() {
    // FP-10 notes are not in the audio graph, and one reading of the clocks times them all, which keeps their spacing even.
    const createUntil = soundSource === externalMidiSoundSource
        ? Number.POSITIVE_INFINITY
        : audioContext.currentTime + scoreLookaheadSeconds;
    while (waitingScoreEvents.length > 0 &&
        waitingScoreAnchorSeconds + waitingScoreEvents[0].startTimeSeconds <= createUntil) {
        const event = waitingScoreEvents.shift();
        // After the page stood still, a note that should have ended by now is left out: all of them would sound at once.
        if (waitingScoreAnchorSeconds + event.startTimeSeconds + event.durationSeconds > audioContext.currentTime) {
            createScoreNote(event, waitingScoreAnchorSeconds);
        }
    }

    if (waitingScoreEvents.length === 0) {
        window.clearInterval(scoreInterval);
    }
}

function createScoreNote(event, anchorSeconds) {
    const startTime = Math.max(anchorSeconds + event.startTimeSeconds, audioContext.currentTime);
    const note = createNote(
        event.noteId,
        event.frequency,
        event.velocity ?? defaultPianoVelocity,
        startTime,
        event.volume ?? fullVolume);
    scheduledScoreNotes.set(event.noteId, note);
    releaseNodes(note, startTime + event.durationSeconds, () => {
        if (scheduledScoreNotes.get(event.noteId) === note) {
            scheduledScoreNotes.delete(event.noteId);
        }
    });
}

export function stopScore() {
    ensureInitialized();
    window.clearInterval(scoreInterval);
    waitingScoreEvents = [];
    if (soundSource === externalMidiSoundSource) {
        if (scheduledScoreNotes.size === 0) {
            return;
        }

        for (const note of scheduledScoreNotes.values()) {
            silenceExternalMidiNote(note);
        }

        scheduledScoreNotes.clear();
        clearMidiOutput();
        return;
    }

    const releaseTime = audioContext.currentTime;
    for (const [noteId, note] of scheduledScoreNotes) {
        scheduledScoreNotes.delete(noteId);
        releaseNodes(note, releaseTime);
    }
}

export function startMetronome(
    anchorSeconds,
    secondsPerBeat,
    beatsPerMeasure,
    groupStartBeatIndices = [0],
    volume = 1,
    timbre = "sine",
    beatCount = null) {
    ensureReady();
    let groupStarts = Array.isArray(groupStartBeatIndices) && groupStartBeatIndices.length > 0
        ? groupStartBeatIndices.filter(index => Number.isInteger(index) && index >= 0 && index < beatsPerMeasure)
        : Number.isInteger(groupStartBeatIndices) && groupStartBeatIndices > 0
            ? Array.from(
                { length: Math.ceil(beatsPerMeasure / groupStartBeatIndices) },
                (_, group) => group * groupStartBeatIndices)
            : [0];
    if (groupStarts.length === 0) {
        groupStarts = [0];
    }

    clickSections(
        [{ startSeconds: anchorSeconds, anchorSeconds, secondsPerBeat, beatsPerMeasure, groupStartBeatIndices: groupStarts }],
        audioContext.currentTime - metronomeStartGraceSeconds,
        volume,
        timbre,
        Number.isInteger(beatCount) ? beatCount : null,
        metronomeStartGraceSeconds);
}

// Stops the metronome and starts it again on `sections` (see metronomeSections), from their first beat that is not before
// `firstClickSeconds`. At volume 0 it only keeps the beats, for setMetronomeSound to make them heard.
function clickSections(sections, firstClickSeconds, volume, timbre, beatCount = null, lateGraceSeconds = 0) {
    stopMetronome();

    metronomeSections = sections.map(section => ({
        ...section,
        beatCount,
        firstBeatIndex: findBeatIndex(section, Math.max(section.startSeconds, firstClickSeconds)),
    }));
    metronomeVolume = Math.min(1, Math.max(0, volume));
    metronomeTimbre = timbre === "triangle" ? "triangle" : "sine";
    metronomeBeatCount = beatCount;
    nextMetronomeBeatIndex = metronomeSections[0].firstBeatIndex;
    if (metronomeVolume === 0) {
        return;
    }

    startPendulum(metronomeSections);
    scheduleMetronomeClicks(lateGraceSeconds);
    metronomeInterval = window.setInterval(
        () => scheduleMetronomeClicks(),
        metronomeSchedulerIntervalMilliseconds);
}

// The first beat of a section at or after a time. The times are rounded, so one a thousandth of a beat past it still counts.
function findBeatIndex({ anchorSeconds, secondsPerBeat }, timeSeconds) {
    return Math.max(0, Math.ceil(((timeSeconds - anchorSeconds) / secondsPerBeat) - 0.001));
}

// Starts the metronome `leadSeconds` from now and returns the audio-clock time of its first beat. The caller cannot pick
// that time, for the reasons it cannot pick a score's (see scheduleScoreAhead): the page's work before and after the start
// used the lead up, so the first click, which lasts only 40 ms, was over before the audio thread got it.
export async function startMetronomeAhead(
    leadSeconds,
    secondsPerBeat,
    beatsPerMeasure,
    groupStartBeatIndices,
    volume,
    timbre,
    beatCount) {
    ensureReady();
    const anchorSeconds = await pickAnchorAhead(leadSeconds);
    startMetronome(anchorSeconds, secondsPerBeat, beatsPerMeasure, groupStartBeatIndices, volume, timbre, beatCount);
    await nextTask();
    return anchorSeconds;
}

// Starts the metronome on beats that something else counts already, a practice run, from the first one that is at least
// `leadSeconds` away. A closer one is left out: it would come late, or be over before the audio thread got it (see
// scheduleScoreAhead). The clicks are on the audio clock the run was started on, so they keep in step with it.
export async function startMetronomeAlong(leadSeconds, sections, volume, timbre) {
    ensureReady();
    clickSections(sections, await pickAnchorAhead(leadSeconds), volume, timbre);
    await nextTask();
}

// Starts the metronome of a practice run, whose count-in is the first of `sections` and starts at 0 there, and returns the
// audio-clock time of that start: `leadSeconds` from now or, while the click of the pass before still goes on, its next
// pulse, so that a repeated passage never falls out of the beat.
export async function startMetronomeRun(leadSeconds, sections, volume, timbre) {
    ensureReady();
    const startSeconds = findNextPulse(await pickAnchorAhead(leadSeconds));
    clickSections(moveSections(sections, startSeconds), startSeconds, volume, timbre);
    await nextTask();
    return startSeconds;
}

// The first pulse of the running metronome after a time, in 6/8 a dotted quarter, or the time itself while none is heard. A
// click for one closer than the FP-10's lead may be on the port already, and it would sound twice.
function findNextPulse(timeSeconds) {
    if (metronomeInterval === undefined) {
        return timeSeconds;
    }

    const earliestSeconds = timeSeconds + externalMidiLeadSeconds;
    const section = metronomeSections.findLast(({ startSeconds }) => startSeconds <= earliestSeconds) ?? metronomeSections[0];
    let beatIndex = findBeatIndex(section, earliestSeconds);
    while (section.groupStartBeatIndices.length > 1 &&
        !section.groupStartBeatIndices.includes(beatIndex % section.beatsPerMeasure)) {
        beatIndex++;
    }

    return section.anchorSeconds + (beatIndex * section.secondsPerBeat);
}

function moveSections(sections, seconds) {
    return sections.map(section => ({
        ...section,
        startSeconds: seconds + section.startSeconds,
        anchorSeconds: seconds + section.anchorSeconds,
    }));
}

// Changes the sound of the metronome from its next click on. At volume 0 it goes silent at once, and with a volume again it
// clicks the beats it would have reached by then.
export function setMetronomeSound(volume, timbre) {
    ensureReady();
    const wasSilent = metronomeVolume === 0;
    metronomeVolume = Math.min(1, Math.max(0, volume));
    metronomeTimbre = timbre === "triangle" ? "triangle" : "sine";
    if (metronomeVolume === 0) {
        cancelMetronomeClicks();
    } else if (wasSilent && metronomeSections.length > 0) {
        clickSections(
            metronomeSections,
            audioContext.currentTime + metronomeResumeLeadSeconds,
            volume,
            timbre,
            metronomeBeatCount);
    }
}

// Makes the beat that is `beats` after the first one of the running metronome a first beat, for a practice run that counts
// from it. No click moves, as one on its way to the FP-10 cannot be taken back: only the accents of the next ones do.
export function moveMetronomeDownbeat(beats) {
    const [section] = metronomeSections;
    section.anchorSeconds += beats * section.secondsPerBeat;
    section.startSeconds = section.anchorSeconds;
    section.firstBeatIndex -= beats;
    nextMetronomeBeatIndex -= beats;
    movePendulumDownbeat(beats);
}

export function stopMetronome() {
    cancelMetronomeClicks();
    metronomeSections = [];
}

function cancelMetronomeClicks() {
    if (metronomeInterval !== undefined) {
        window.clearInterval(metronomeInterval);
        metronomeInterval = undefined;
    }

    for (const click of scheduledMetronomeClicks) {
        window.clearTimeout(click.midiSendTimer);
        window.clearTimeout(click.midiEndTimer);
        if (click.oscillator && audioContext && audioContext.state !== "closed") {
            const stopTime = audioContext.currentTime;
            click.envelope.gain.cancelScheduledValues(stopTime);
            click.envelope.gain.setValueAtTime(0.0001, stopTime);
            click.oscillator.stop(stopTime);
        }
    }

    scheduledMetronomeClicks.clear();
    stopPendulum();
}

function scheduleMetronomeClicks(lateGraceSeconds = 0) {
    if (!audioContext || audioContext.state !== "running") {
        return;
    }

    // A count-in is only a few clicks: they are all scheduled at the start, as a slow page is busy past the next one.
    const scheduleUntil = metronomeBeatCount === null
        ? audioContext.currentTime + metronomeLookaheadSeconds
        : Number.POSITIVE_INFINITY;
    while (true) {
        const [section, nextSection] = metronomeSections;
        nextMetronomeBeatIndex = Math.max(
            nextMetronomeBeatIndex,
            findBeatIndex(section, audioContext.currentTime - lateGraceSeconds));
        if (nextSection && nextMetronomeBeatIndex >= findBeatIndex(section, nextSection.startSeconds)) {
            // The page's metronome still shows the section that ends, so it keeps its own list.
            metronomeSections = metronomeSections.slice(1);
            nextMetronomeBeatIndex = nextSection.firstBeatIndex;
            continue;
        }

        const clickTime = section.anchorSeconds + (nextMetronomeBeatIndex * section.secondsPerBeat);
        if (clickTime > scheduleUntil ||
            (metronomeBeatCount !== null && nextMetronomeBeatIndex >= metronomeBeatCount)) {
            return;
        }

        const beatInMeasure = nextMetronomeBeatIndex % section.beatsPerMeasure;
        const isDownbeat = beatInMeasure === 0;
        const isGroupStart = !isDownbeat && section.groupStartBeatIndices.includes(beatInMeasure);
        scheduleMetronomeClick(
            Math.max(clickTime, audioContext.currentTime),
            isDownbeat,
            isGroupStart);
        nextMetronomeBeatIndex++;
    }
}

function scheduleMetronomeClick(startTime, isDownbeat, isGroupStart = false) {
    // Downbeat strongest, a beat group's start (6/8: beats 1 and 4) in between, every other beat plainest.
    const peakGain = (isDownbeat
        ? metronomeDownbeatPeakGain
        : isGroupStart ? 0.45 : 0.35) * metronomeVolume;
    const frequency = isDownbeat ? 1760 : isGroupStart ? 1540 : 1320;
    const click = {};
    scheduledMetronomeClicks.add(click);

    // With the FP-10's own sound selected the click belongs on the FP-10 too, next to the notes it plays.
    if (soundSource === externalMidiSoundSource && hasMidiOutput()) {
        scheduleExternalMidiClick(click, startTime, frequency, peakGain);
        return;
    }

    const oscillator = audioContext.createOscillator();
    const envelope = audioContext.createGain();
    oscillator.type = metronomeTimbre;
    oscillator.frequency.setValueAtTime(frequency, startTime);
    envelope.gain.setValueAtTime(0.0001, startTime);
    envelope.gain.exponentialRampToValueAtTime(peakGain, startTime + 0.002);
    envelope.gain.exponentialRampToValueAtTime(0.0001, startTime + metronomeClickDurationSeconds);
    oscillator.connect(envelope);
    envelope.connect(masterGain);

    click.oscillator = oscillator;
    click.envelope = envelope;
    oscillator.onended = () => {
        scheduledMetronomeClicks.delete(click);
        oscillator.disconnect();
        envelope.disconnect();
    };
    oscillator.start(startTime);
    oscillator.stop(startTime + metronomeClickDurationSeconds);
}

// The click as a short note on the FP-10, at the pitch and relative strength of the PC click. The timbre choice only
// shapes the PC oscillator; the FP-10 plays its own piano tone.
function scheduleExternalMidiClick(click, startTime, frequency, peakGain) {
    const velocity = Math.round(
        metronomeMidiDownbeatVelocity * Math.min(1, peakGain / metronomeDownbeatPeakGain));
    const delayMilliseconds = Math.max(0, (startTime - audioContext.currentTime) * 1000);
    if (velocity < 1) {
        click.midiEndTimer = window.setTimeout(
            () => scheduledMetronomeClicks.delete(click),
            delayMilliseconds + (metronomeClickDurationSeconds * 1000));
        return;
    }

    const midiNumber = frequencyToMidiNumber(frequency);
    const noteOnTimestamp = toPageTime(startTime);
    const send = () => {
        if (hasMidiOutput()) {
            sendMidiNoteOn(midiNumber, velocity, noteOnTimestamp);
            sendMidiNoteOff(midiNumber, noteOnTimestamp + (metronomeClickDurationSeconds * 1000));
        }
    };
    const sendDelayMilliseconds = delayMilliseconds - (externalMidiLeadSeconds * 1000);
    if (sendDelayMilliseconds > 0) {
        click.midiSendTimer = window.setTimeout(send, sendDelayMilliseconds);
    } else {
        send();
    }

    click.midiEndTimer = window.setTimeout(
        () => scheduledMetronomeClicks.delete(click),
        delayMilliseconds + (metronomeClickDurationSeconds * 1000));
}

// `volume` (0 to 1) scales how loud the note sounds, apart from how hard it is struck: the PC sounds keep the piano sample
// of their velocity and lower their gain, and the FP-10, whose only loudness is velocity, gets a softer one.
function createNote(noteId, frequency, velocity, startTime, volume, sample) {
    if (soundSource === "piano") {
        return createPianoNote(sample ?? selectPianoSample(frequency, velocity), startTime, volume);
    }

    if (soundSource === externalMidiSoundSource) {
        return createExternalMidiNote(noteId, frequency, Math.max(1, Math.round(velocity * volume)), startTime);
    }

    return createSynthNote(frequency, startTime, volume);
}

function createExternalMidiNote(noteId, frequency, velocity, startTime) {
    const note = {
        isExternalMidi: true,
        midiNumber: frequencyToMidiNumber(frequency),
        startTime,
        wasSent: !noteId.startsWith("midi:"),
        noteOnTimestamp: undefined,
        sendTimers: new Set(),
    };
    if (note.wasSent) {
        const noteOnTimestamp = toPageTime(startTime);
        sendToExternalMidiWhenDue(note, startTime, () => {
            note.noteOnTimestamp = noteOnTimestamp;
            sendMidiNoteOn(note.midiNumber, velocity, noteOnTimestamp);
        });
    }

    return note;
}

function sendToExternalMidiWhenDue(note, timeSeconds, send) {
    const sendIfConnected = () => {
        if (hasMidiOutput()) {
            send();
        }
    };
    const delayMilliseconds = (timeSeconds - externalMidiLeadSeconds - audioContext.currentTime) * 1000;
    if (delayMilliseconds <= 0) {
        sendIfConnected();
        return;
    }

    const timer = window.setTimeout(() => {
        note.sendTimers.delete(timer);
        sendIfConnected();
    }, delayMilliseconds);
    note.sendTimers.add(timer);
}

// Cancels what has not been handed to the FP-10 yet. A note-on already on the port cannot be taken back, so that note is
// ended right after it starts. Its release is never for a time that is past: a browser sends that at once, ahead of a note-on
// that is due but still waits for its timer, and the key then sounded on. No timer stays behind: a stopped long score's
// thousand made Firefox slower to hand over the next one.
function silenceExternalMidiNote(note) {
    for (const timer of note.sendTimers) {
        window.clearTimeout(timer);
    }

    note.sendTimers.clear();
    window.clearTimeout(note.endTimer);
    if (note.noteOnTimestamp !== undefined && hasMidiOutput()) {
        sendMidiNoteOff(
            note.midiNumber,
            Math.max(note.noteOnTimestamp, performance.now()) + (externalMidiRestrikeGapSeconds * 1000));
    }
}

function createSynthNote(frequency, startTime, volume) {
    const envelope = createNoteEnvelope(startTime, volume, synthAttackSeconds);
    const oscillators = harmonics.map(harmonic => {
        const oscillator = audioContext.createOscillator();
        const harmonicGain = audioContext.createGain();
        oscillator.type = "sine";
        oscillator.frequency.setValueAtTime(frequency * harmonic.multiplier, startTime);
        harmonicGain.gain.value = harmonic.gain;
        oscillator.connect(harmonicGain);
        harmonicGain.connect(envelope);
        oscillator.start(startTime);
        return { oscillator, harmonicGain };
    });

    return {
        envelope,
        startTime,
        attackSeconds: synthAttackSeconds,
        peakGain: volume,
        stop: stopTime => oscillators.forEach(({ oscillator }) => oscillator.stop(stopTime)),
        disconnect: () => {
            for (const { oscillator, harmonicGain } of oscillators) {
                oscillator.disconnect();
                harmonicGain.disconnect();
            }
        },
    };
}

function createPianoNote(sample, startTime, volume) {
    const recording = pianoBuffers.get(sample.fileName);
    if (!recording) {
        throw new Error(`Piano sample ${sample.fileName} is not loaded.`);
    }

    const envelope = createNoteEnvelope(startTime, volume, pianoAttackSeconds);
    const source = audioContext.createBufferSource();
    source.buffer = recording.buffer;
    source.playbackRate.setValueAtTime(sample.playbackRate, startTime);
    source.connect(envelope);
    source.start(startTime, recording.soundStartSeconds);
    return {
        envelope,
        startTime,
        attackSeconds: pianoAttackSeconds,
        peakGain: volume,
        stop: stopTime => source.stop(stopTime),
        disconnect: () => source.disconnect(),
    };
}

function createNoteEnvelope(startTime, peakGain, attackSeconds) {
    const envelope = audioContext.createGain();
    envelope.gain.setValueAtTime(minimumEnvelopeGain, startTime);
    envelope.gain.exponentialRampToValueAtTime(peakGain, startTime + attackSeconds);
    envelope.connect(masterGain);
    return envelope;
}

// With `isHeldByPedal` only the key comes up: the note sounds on until liftPedal.
export function noteOff(noteId, releaseTimeSeconds, isHeldByPedal = false) {
    ensureInitialized();
    const pending = pendingNotes.get(noteId);
    if (pending) {
        if (isHeldByPedal) {
            pending.isHeldByPedal = true;
        } else {
            pending.releaseTimeSeconds ??= releaseTimeSeconds;
        }

        return;
    }

    if (isHeldByPedal && activeNotes.has(noteId)) {
        pedalHeldNotes.add(activeNotes.get(noteId));
        activeNotes.delete(noteId);
        return;
    }

    releaseNote(noteId, releaseTimeSeconds);
}

export function liftPedal(releaseTimeSeconds) {
    ensureInitialized();
    for (const pending of pendingNotes.values()) {
        if (pending.isHeldByPedal) {
            pending.releaseTimeSeconds ??= releaseTimeSeconds;
        }
    }

    releasePedalHeldNotes(releaseTimeSeconds);
}

export function clear(releaseTimeSeconds) {
    ensureInitialized();
    for (const pending of pendingNotes.values()) {
        pending.releaseTimeSeconds ??= releaseTimeSeconds;
    }

    for (const noteId of [...activeNotes.keys()]) {
        releaseNote(noteId, releaseTimeSeconds);
    }

    releasePedalHeldNotes(releaseTimeSeconds);
}

export function getSchedulingLatency() {
    const sorted = [...schedulingDelaysMilliseconds].sort((left, right) => left - right);
    if (sorted.length === 0) {
        return { sampleCount: 0, totalSampleCount: totalSchedulingSamples, medianMilliseconds: 0, p95Milliseconds: 0 };
    }

    const medianIndex = Math.floor((sorted.length - 1) * 0.5);
    const p95Index = Math.ceil(sorted.length * 0.95) - 1;
    return {
        sampleCount: sorted.length,
        totalSampleCount: totalSchedulingSamples,
        medianMilliseconds: sorted[medianIndex],
        p95Milliseconds: sorted[p95Index],
    };
}

export function getActiveNoteCount() {
    return activeNotes.size + pedalHeldNotes.size + scheduledScoreNotes.size + waitingScoreEvents.length;
}

export function getAnalyserNode() {
    return analyser;
}

export function isAudioActive() {
    return getActiveNoteCount() > 0;
}

// Whether audio runs within the time. A browser that refuses leaves the context suspended and resume() pending: it neither
// fails nor answers, so waiting for it alone could last forever.
async function startAudioContext(timeoutMilliseconds) {
    const AudioContextType = window.AudioContext ?? window.webkitAudioContext;
    if (!AudioContextType) {
        throw new Error("Web Audio is not supported by this browser.");
    }

    audioContext ??= new AudioContextType();
    if (audioContext.state !== "running") {
        let timer;
        await Promise.race([
            audioContext.resume(),
            new Promise(resolve => {
                timer = window.setTimeout(resolve, timeoutMilliseconds);
            }),
        ]);
        window.clearTimeout(timer);
    }

    return audioContext.state === "running";
}

// Safari on iOS interrupts the context when the phone is locked or the page is left, and does not always start it again.
function resumeAfterInterruptions() {
    interruptionWatch?.abort();
    interruptionWatch = new AbortController();
    const resume = () => {
        if (!document.hidden && audioContext.state !== "running" && audioContext.state !== "closed") {
            // Refused, as in a call: the next gesture tries again.
            audioContext.resume().catch(() => { });
        }
    };
    for (const type of ["visibilitychange", ...userGestureEvents]) {
        document.addEventListener(type, resume, { capture: true, signal: interruptionWatch.signal });
    }
}

export async function dispose() {
    userGestureWait?.abort();
    interruptionWatch?.abort();
    if (!audioContext) {
        return;
    }

    // A context the browser refused to start has nothing that sounds.
    if (masterGain) {
        stopMetronome();
        clear(audioContext.currentTime);
        stopScore();
    }

    detachAudioClock();
    await audioContext.close();
    audioContext = undefined;
    masterGain = undefined;
    analyser = undefined;
    soundSource = readSoundSourcePreference(document.cookie);
    pianoBuffers.clear();
    pianoSampleLoads.clear();
    warmingPianoLayers.clear();
    pianoSampleDownloads.clear();
    pendingNotes.clear();
}

function ensureReady() {
    ensureInitialized();
    if (audioContext.state !== "running") {
        throw new Error("Audio is not initialized.");
    }
}

function ensureInitialized() {
    if (!audioContext || !masterGain || audioContext.state === "closed") {
        throw new Error("Audio is not initialized.");
    }
}

function beginPendingNote(noteId, startTimeSeconds) {
    // A retrigger releases the note it replaces, exactly as it does for a note that is already sounding.
    const replaced = pendingNotes.get(noteId);
    if (replaced) {
        replaced.releaseTimeSeconds ??= startTimeSeconds;
    }

    const pending = { releaseTimeSeconds: undefined, isHeldByPedal: false };
    pendingNotes.set(noteId, pending);
    return pending;
}

// Returns whether the note is still the latest for its id (nothing replaced it while it loaded).
function endPendingNote(noteId, pending) {
    if (pendingNotes.get(noteId) !== pending) {
        return false;
    }

    pendingNotes.delete(noteId);
    return true;
}

function releaseNote(noteId, releaseTimeSeconds) {
    const note = activeNotes.get(noteId);
    if (!note) {
        return;
    }

    activeNotes.delete(noteId);
    releaseNodes(note, releaseTimeSeconds);
}

function releasePedalHeldNotes(releaseTimeSeconds, isReleased = () => true) {
    for (const note of [...pedalHeldNotes].filter(isReleased)) {
        pedalHeldNotes.delete(note);
        releaseNodes(note, releaseTimeSeconds);
    }
}

function releaseNodes(note, releaseTimeSeconds, onDisconnected) {
    if (note.isExternalMidi) {
        releaseExternalMidiNote(note, releaseTimeSeconds, onDisconnected);
        return;
    }

    if (note.releaseTime <= audioContext.currentTime) {
        // It is already fading out; releasing it again would start a second fade from its full gain.
        return;
    }

    const isRunning = audioContext.state === "running";
    const releaseTime = isRunning
        ? Math.max(releaseTimeSeconds, audioContext.currentTime)
        : audioContext.currentTime;
    const stopTime = isRunning ? releaseTime + releaseSeconds : audioContext.currentTime;
    const releaseGain = getEnvelopeGainAtTime(note, releaseTime);
    if (typeof note.envelope.gain.cancelAndHoldAtTime === "function") {
        note.envelope.gain.cancelAndHoldAtTime(releaseTime);
    } else {
        note.envelope.gain.cancelScheduledValues(releaseTime);
    }

    // The fade starts from the value set before it. After the attack cancelAndHoldAtTime sets none, so in Chromium the
    // fade ran from the end of the attack: a score note died away over its whole length instead of sounding until its end.
    note.envelope.gain.setValueAtTime(releaseGain, releaseTime);
    if (isRunning) {
        note.envelope.gain.exponentialRampToValueAtTime(minimumEnvelopeGain, stopTime);
    } else {
        note.envelope.gain.setValueAtTime(minimumEnvelopeGain, stopTime);
    }

    note.stop(stopTime);
    note.releaseTime = releaseTime;

    // A note released again (a scheduled score note is, when the score stops) replaces its earlier cleanup timer
    // rather than leaving it to hold the note's nodes until the time it was first due to end.
    window.clearTimeout(note.disconnectTimer);
    note.disconnectTimer = window.setTimeout(() => {
        note.disconnect();
        note.envelope.disconnect();
        onDisconnected?.();
    }, Math.max(0, (stopTime - audioContext.currentTime) * 1000) + 25);
}

function releaseExternalMidiNote(note, releaseTimeSeconds, onDisconnected) {
    if (note.wasSent) {
        const noteOffTimestamp = toPageTime(releaseTimeSeconds);
        sendToExternalMidiWhenDue(note, releaseTimeSeconds, () => sendMidiNoteOff(note.midiNumber, noteOffTimestamp));
    }

    note.endTimer = window.setTimeout(
        () => onDisconnected?.(),
        Math.max(0, (releaseTimeSeconds - audioContext.currentTime) * 1000) + 25);
}

function frequencyToMidiNumber(frequency) {
    return Math.max(0, Math.min(127, Math.round(69 + (12 * Math.log2(frequency / 440)))));
}

function ensureMidiOutputAvailable() {
    if (!hasMidiOutput()) {
        throw new Error("Connect a Roland piano before selecting MIDI piano.");
    }
}

function ensurePianoSamplesLoaded(velocity) {
    return Promise.all(getPianoSamplesForVelocity(velocity)
        .filter(sample => !pianoBuffers.has(sample.fileName))
        .map(loadPianoSample));
}

// After the first strike at a new dynamic, prepare nearby pitches first. Live keys can
// still load any sample immediately, including when the browser has no idle callbacks.
async function warmPianoLayer(velocity, { sampleMidi, velocityLayer }) {
    if (!window.requestIdleCallback || warmingPianoLayers.has(velocityLayer)) {
        return;
    }

    warmingPianoLayers.add(velocityLayer);
    const context = audioContext;
    const samples = getPianoSamplesForVelocity(velocity)
        .filter(sample => !pianoBuffers.has(sample.fileName))
        .sort((a, b) => Math.abs(a.sampleMidi - sampleMidi) - Math.abs(b.sampleMidi - sampleMidi));
    for (const sample of samples) {
        await new Promise(resolve => window.requestIdleCallback(resolve));
        if (audioContext !== context) {
            return;
        }
        if (soundSource !== "piano") {
            break;
        }
        if (pianoBuffers.has(sample.fileName)) {
            continue;
        }

        try {
            await loadPianoSample(sample);
        } catch {
            // A live key retries this sample on demand.
        }
    }
    warmingPianoLayers.delete(velocityLayer);
}

async function downloadPianoSamples() {
    for (const samples of getAllPianoSampleLayers()) {
        // A sample that fails here is downloaded again when it is needed.
        await Promise.allSettled(samples
            .filter(sample => !pianoBuffers.has(sample.fileName))
            .map(downloadPianoSample));
    }
}

function downloadPianoSample(sample) {
    const { fileName } = sample;
    let download = pianoSampleDownloads.get(fileName);
    if (!download) {
        download = fetchPianoSample(fileName);
        pianoSampleDownloads.set(fileName, download);
        download.catch(() => pianoSampleDownloads.delete(fileName));
    }

    return download;
}

async function fetchPianoSample(fileName) {
    const response = await fetch(new URL(fileName, pianoSampleBaseUrl));
    if (!response.ok) {
        throw new Error(`Could not load piano sample ${fileName}: HTTP ${response.status}.`);
    }

    return response.arrayBuffer();
}

function loadPianoSample(sample) {
    const { fileName } = sample;
    let load = pianoSampleLoads.get(fileName);
    if (!load) {
        load = decodePianoSample(sample).finally(() => {
            if (pianoSampleLoads.get(fileName) === load) {
                pianoSampleLoads.delete(fileName);
            }
        });
        pianoSampleLoads.set(fileName, load);
    }
    return load;
}

// The recordings start with up to 25 ms of near silence. A key played from the very start is heard that much late.
function findSoundStart(buffer) {
    const channels = Array.from({ length: buffer.numberOfChannels }, (_, index) =>
        buffer.getChannelData(index).subarray(0, buffer.sampleRate * soundStartSearchSeconds));
    const peak = channels.flatMap(samples => [...samples]).reduce((highest, value) => Math.max(highest, Math.abs(value)), 0);
    const firstAudible = Math.min(...channels.map(samples =>
        samples.findIndex(value => Math.abs(value) > peak * audibleShareOfPeak)));
    return Math.max(0, firstAudible / buffer.sampleRate - soundStartLeadSeconds);
}

async function decodePianoSample(sample) {
    const context = audioContext;
    const encodedAudio = await downloadPianoSample(sample);
    // Decoding detaches the bytes. Keep the download available until decoding succeeds.
    const buffer = await context.decodeAudioData(encodedAudio.slice(0));
    if (audioContext !== context) {
        return;
    }

    pianoBuffers.set(sample.fileName, { buffer, soundStartSeconds: findSoundStart(buffer) });
    pianoSampleDownloads.delete(sample.fileName);
}

function getEnvelopeGainAtTime(note, timeSeconds) {
    const attackEndTime = note.startTime + note.attackSeconds;
    if (timeSeconds <= note.startTime) {
        return minimumEnvelopeGain;
    }

    if (timeSeconds >= attackEndTime) {
        return note.peakGain;
    }

    const attackProgress = (timeSeconds - note.startTime) / note.attackSeconds;
    return minimumEnvelopeGain * Math.pow(note.peakGain / minimumEnvelopeGain, attackProgress);
}
