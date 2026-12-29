import { toAudioTime } from "./audio-clock.js";

let midiAccess;
let dotNetReference;
const attachedInputs = new Map();
// The channels, by input, whose sustain pedal is down.
const downPedals = new Set();
// What the page was last told about the pedal; undefined while it has to be told again.
let isPedalDown;
let selectedOutput;
// What was sent lately and has not come back.
let sentMessages = [];

const selectedToneMidiChannel = 4;
const selectedToneChannelIndex = selectedToneMidiChannel - 1;
const noteOnStatus = 0x90 | selectedToneChannelIndex;
const noteOffStatus = 0x80 | selectedToneChannelIndex;
const controlChangeStatus = 0xb0 | selectedToneChannelIndex;
const sustainPedalController = 64;
// A pedal that sends every position between up (0) and down (127) counts as down from half way.
const sustainPedalDownValue = 64;
const allSoundOffController = 120;
const resetControllersController = 121;
// The controllers after it change the channel's mode, which ends its notes too.
const allNotesOffController = 123;
const returnWindowMilliseconds = 250;

export async function connect(reference) {
    dispose();
    dotNetReference = reference;

    if (typeof navigator.requestMIDIAccess !== "function") {
        return createConnectionStatus(false, false);
    }

    midiAccess = await navigator.requestMIDIAccess();
    synchronizePorts();
    midiAccess.onstatechange = handleStateChange;
    return createConnectionStatus(true, false);
}

export async function connectIfPermitted(reference) {
    if (typeof navigator.requestMIDIAccess !== "function") {
        return createConnectionStatus(false, false);
    }

    if (typeof navigator.permissions?.query !== "function") {
        return createConnectionStatus(true, true);
    }

    try {
        const permission = await navigator.permissions.query({ name: "midi", sysex: false });
        if (permission.state !== "granted") {
            return createConnectionStatus(true, true);
        }
    } catch {
        return createConnectionStatus(true, true);
    }

    return connect(reference);
}

export function dispose() {
    if (midiAccess) {
        midiAccess.onstatechange = null;
    }

    // Firefox goes on using a port that was left open, also after the piano was switched off and on again: nothing it sends
    // there reaches the piano any more, not even after a reload.
    for (const { input } of attachedInputs.values()) {
        input.onmidimessage = null;
        input.close();
    }

    clearMidiOutput();
    selectedOutput?.close();
    attachedInputs.clear();
    forgetPedal();
    selectedOutput = undefined;
    midiAccess = undefined;
    dotNetReference = undefined;
}

function handleStateChange() {
    synchronizePorts();
    // The page lets go of the pedal too.
    forgetPedal();
    invoke("HandleMidiConnectionChangedAsync", createConnectionStatus(true, false));
}

function synchronizePorts() {
    synchronizeInputs();
    synchronizeOutput();
}

function synchronizeInputs() {
    const connectedInputIds = new Set();
    for (const input of midiAccess.inputs.values()) {
        if (input.state !== "connected" || isLoopback(input)) {
            continue;
        }

        connectedInputIds.add(input.id);
        const attached = attachedInputs.get(input.id);
        if (attached?.input === input) {
            continue;
        }

        if (attached) {
            attached.input.onmidimessage = null;
        }

        const heldNoteIds = new Set();
        input.onmidimessage = event => handleMidiMessage(input, heldNoteIds, event);
        attachedInputs.set(input.id, { input });
    }

    for (const [inputId, { input }] of attachedInputs) {
        if (connectedInputIds.has(inputId)) {
            continue;
        }

        input.onmidimessage = null;
        attachedInputs.delete(inputId);
    }
}

function synchronizeOutput() {
    const connectedOutputs = [...(midiAccess.outputs?.values() ?? [])]
        .filter(output => output.state === "connected");
    const preferredOutput = connectedOutputs.find(isRolandPiano);
    if (selectedOutput === preferredOutput) {
        return;
    }

    if (selectedOutput?.state === "connected") {
        silenceOutput(selectedOutput);
    }

    selectedOutput = preferredOutput;
    // Firefox opens a port once more for every message sent before it is open, and then closes it only once, so it stays
    // open for good. Not waited for: Firefox never answers for a piano that is gone. A note that fails says so itself.
    selectedOutput?.open().catch(() => { });
}

export function sendMidiNoteOn(midiNumber, velocity, timestampMilliseconds) {
    sendToSelectedOutput([noteOnStatus, midiNumber, velocity], timestampMilliseconds);
}

export function sendMidiNoteOff(midiNumber, timestampMilliseconds) {
    sendToSelectedOutput([noteOffStatus, midiNumber, 0], timestampMilliseconds);
}

export function clearMidiOutput() {
    if (selectedOutput?.state === "connected") {
        silenceOutput(selectedOutput);
    }
}

export function hasMidiOutput() {
    return selectedOutput?.state === "connected";
}

export function getMidiOutputName() {
    return hasMidiOutput() ? getPortName(selectedOutput) : null;
}

function handleMidiMessage(input, heldNoteIds, event) {
    if (isReturnedMessage(event)) {
        return;
    }

    const eventAudioTimeSeconds = toAudioTime(event.timeStamp);
    const message = parseNoteMessage(input.id, event.data, eventAudioTimeSeconds);
    if (message) {
        if (message.isNoteOn) {
            heldNoteIds.add(message.noteId);
        } else {
            heldNoteIds.delete(message.noteId);
        }

        invoke("HandleMidiMessageAsync", message);
        return;
    }

    const [status, controller, value] = event.data;
    if ((status & 0xf0) === 0xb0) {
        handleControlChange(getChannelId(input.id, status & 0x0f), heldNoteIds, controller, value, eventAudioTimeSeconds);
    }
}

function handleControlChange(channelId, heldNoteIds, controller, value, eventAudioTimeSeconds) {
    // Some pianos send this instead of releasing each key, for example when they are reset.
    if (controller === allSoundOffController || controller >= allNotesOffController) {
        for (const noteId of [...heldNoteIds].filter(id => id.startsWith(`${channelId}:`))) {
            heldNoteIds.delete(noteId);
            invoke("HandleMidiMessageAsync", {
                noteId,
                midiNumber: Number(noteId.slice(channelId.length + 1)),
                velocity: 0,
                isNoteOn: false,
                eventAudioTimeSeconds,
            });
        }
    }

    if (controller === sustainPedalController) {
        setPedal(channelId, value >= sustainPedalDownValue, eventAudioTimeSeconds);
    } else if (controller === allSoundOffController || controller === resetControllersController) {
        setPedal(channelId, false, eventAudioTimeSeconds);
    }
}

function setPedal(channelId, isDown, eventAudioTimeSeconds) {
    if (isDown) {
        downPedals.add(channelId);
    } else {
        downPedals.delete(channelId);
    }

    if (isPedalDown !== downPedals.size > 0) {
        isPedalDown = downPedals.size > 0;
        invoke("HandleSustainPedalAsync", { isDown: isPedalDown, eventAudioTimeSeconds });
    }
}

function forgetPedal() {
    downPedals.clear();
    isPedalDown = undefined;
}

function getChannelId(inputId, channel) {
    return `midi:${inputId}:${channel}`;
}

// Some connections send back what they get, and the click would then be graded as a key. Only the very message that was sent
// counts, once and at about its time: a piano plays its own keys on another channel, unless it is set to this one.
function isReturnedMessage({ data, timeStamp }) {
    const index = sentMessages.findIndex(sent =>
        Math.abs(timeStamp - sent.time) < returnWindowMilliseconds &&
        sent.data.every((value, position) => value === data[position]));
    if (index < 0) {
        return false;
    }

    sentMessages.splice(index, 1);
    return true;
}

export function parseNoteMessage(inputId, data, eventAudioTimeSeconds) {
    if (!data || data.length < 3) {
        return null;
    }

    const status = data[0];
    const messageType = status & 0xf0;
    if (messageType !== 0x80 && messageType !== 0x90) {
        return null;
    }

    const midiNumber = data[1];
    const velocity = data[2];
    const channel = status & 0x0f;
    return {
        noteId: `${getChannelId(inputId, channel)}:${midiNumber}`,
        midiNumber,
        velocity,
        isNoteOn: messageType === 0x90 && velocity > 0,
        eventAudioTimeSeconds,
    };
}

function createConnectionStatus(isSupported, isPermissionRequired) {
    return {
        isSupported,
        isPermissionRequired,
        inputNames: [...attachedInputs.values()].map(({ input }) =>
            getPortName(input, "MIDI input")),
        outputName: getMidiOutputName(),
    };
}

function sendToSelectedOutput(data, timestampMilliseconds) {
    if (!hasMidiOutput()) {
        throw new Error("No MIDI output is connected.");
    }

    selectedOutput.send(data, timestampMilliseconds);
    rememberSentMessage(data, timestampMilliseconds);
}

function silenceOutput(output) {
    const message = [controlChangeStatus, allNotesOffController, 0];
    // Chromium has no clear().
    output.clear?.();
    output.send(message);
    rememberSentMessage(message, 0);
}

function rememberSentMessage(data, timestampMilliseconds) {
    const now = performance.now();
    sentMessages = sentMessages.filter(sent => now - sent.time < returnWindowMilliseconds);
    sentMessages.push({ data, time: Math.max(now, timestampMilliseconds) });
}

function isRolandPiano(output) {
    const identity = `${output.manufacturer ?? ""} ${output.name ?? ""}`;
    return /roland|fp-?10/i.test(identity);
}

// Inputs that return what is sent instead of keys that are played: ALSA's virtual Midi Through, and on Linux Firefox's own
// connections to an output, which it lists as inputs once one is open.
function isLoopback(input) {
    return /midi through|webmidi output/i.test(getPortName(input));
}

function getPortName(port, fallback = "MIDI output") {
    return port.name || port.manufacturer || fallback;
}

function invoke(methodName, argument) {
    dotNetReference?.invokeMethodAsync(methodName, argument)
        .catch(error => console.error(`PianoMapper MIDI callback ${methodName} failed.`, error));
}
