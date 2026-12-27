import { toAudioTime } from "./audio-clock.js";
import { attach as attachKeyboardView } from "./piano-keyboard-view.js";
import { darkPitchClassColors, lightPitchClassColors } from "./pitch-class-colors.js";

export { showKeys } from "./piano-keyboard-view.js";

let attachedKeyboard;
let detachKeyboardView;
const activePointers = new Map();
const keyboardNotes = new WeakMap();

// Key geometry is static. Change only the classes that differ instead of rebuilding the 88-button render tree.
export function updateNotes(container, activeMidiNumbers, nextMidiNumbers) {
    const state = getKeyboardNoteState(container);
    const active = new Set(activeMidiNumbers.filter(midi => state.keys.has(midi)));
    const next = new Set(nextMidiNumbers.filter(midi => state.keys.has(midi)));
    updateKeyClasses(state.keys, state.active, active, "piano-key-active");
    updateKeyClasses(state.keys, state.next, next, "piano-key-next");
    state.active = active;
    state.next = next;

    const names = numbers => [...numbers].sort((left, right) => left - right)
        .map(midi => state.keys.get(midi).dataset.pitch).join(", ");
    const activeNames = names(active);
    const nextNames = names(next);
    const prefix = "Full 88-key piano keyboard from A0 through C8. Tap or click a key to play it.";
    const label = activeNames ? `${prefix} Sounding: ${activeNames}.` : `${prefix} No keys are sounding.`;
    container.setAttribute("aria-label", nextNames ? `${label} Next to play: ${nextNames}.` : label);
}

export function pulseNotes(container, midiNumbers) {
    const state = getKeyboardNoteState(container);
    for (const midi of new Set(midiNumbers)) {
        const key = state.keys.get(midi);
        if (!key) {
            continue;
        }

        state.animations.get(midi)?.cancel();
        state.animations.set(midi, key.animate(
            [{ filter: "brightness(1.9)" }, { filter: "brightness(1)" }],
            { duration: 180, easing: "ease-out" }));
    }
}

function getKeyboardNoteState(container) {
    let state = keyboardNotes.get(container);
    if (!state) {
        const keys = new Map([...container.querySelectorAll("[data-midi]")]
            .map(key => [Number(key.dataset.midi), key]));
        state = {
            keys,
            animations: new Map(),
            active: new Set([...keys].filter(([, key]) => key.classList.contains("piano-key-active")).map(([midi]) => midi)),
            next: new Set([...keys].filter(([, key]) => key.classList.contains("piano-key-next")).map(([midi]) => midi)),
        };
        keyboardNotes.set(container, state);
    }
    return state;
}

function updateKeyClasses(keys, previous, current, className) {
    for (const midi of previous) {
        if (!current.has(midi)) {
            keys.get(midi).classList.toggle(className, false);
        }
    }
    for (const midi of current) {
        if (!previous.has(midi)) {
            keys.get(midi).classList.toggle(className, true);
        }
    }
}

export function attach(container, dotNetReference) {
    dispose();
    setKeyColors(container);

    const pointerDown = event => {
        const keyElement = event.target.closest("[data-pitch]");
        if (!keyElement || event.button !== 0) {
            return;
        }

        event.preventDefault();
        container.setPointerCapture(event.pointerId);
        startPointerNote(event.pointerId, keyElement, dotNetReference, event.timeStamp);
    };
    const pointerMove = event => {
        if (!activePointers.has(event.pointerId)) {
            return;
        }

        // The release was lost, to a dialog of the system for example.
        if ((event.buttons & 1) === 0) {
            pointerEnd(event);
            return;
        }

        // One event holds every move since the last frame: in a fast slide the finger crossed several keys by then.
        const moves = event.getCoalescedEvents?.() ?? [];
        for (const move of moves.length > 0 ? moves : [event]) {
            const keyElement = document.elementFromPoint(move.clientX, move.clientY)?.closest("[data-pitch]");
            if (keyElement && keyElement !== activePointers.get(event.pointerId).element) {
                stopPointerNote(event.pointerId, dotNetReference, move.timeStamp);
                startPointerNote(event.pointerId, keyElement, dotNetReference, move.timeStamp);
            }
        }
    };
    const pointerEnd = event => stopPointerNote(event.pointerId, dotNetReference, event.timeStamp);

    container.addEventListener("pointerdown", pointerDown);
    container.addEventListener("pointermove", pointerMove);
    container.addEventListener("pointerup", pointerEnd);
    container.addEventListener("pointercancel", pointerEnd);
    container.addEventListener("lostpointercapture", pointerEnd);
    attachedKeyboard = { container, dotNetReference, pointerDown, pointerMove, pointerEnd };
}

// The stylesheet tints the keys with these while the learner has them on.
function setKeyColors(container) {
    for (const key of container.querySelectorAll("[data-midi]")) {
        const colors = key.classList.contains("piano-key-black") ? darkPitchClassColors : lightPitchClassColors;
        const [fill] = colors[Number(key.dataset.midi) % 12];
        key.style.setProperty("--key-color", fill);
    }
}

// navigations are the rows that name the keys in view: one in the card's heading and one under the keys.
export function attachView(container, ...navigations) {
    const controls = navigations.map(({ firstElementChild: label, lastElementChild: arrows }) => ({ arrows, label }));
    detachKeyboardView = attachKeyboardView(container, controls, () => activePointers.size > 0);
}

export function dispose() {
    if (!attachedKeyboard) {
        return;
    }

    const { container, dotNetReference, pointerDown, pointerMove, pointerEnd } = attachedKeyboard;
    container.removeEventListener("pointerdown", pointerDown);
    container.removeEventListener("pointermove", pointerMove);
    container.removeEventListener("pointerup", pointerEnd);
    container.removeEventListener("pointercancel", pointerEnd);
    container.removeEventListener("lostpointercapture", pointerEnd);
    // The piano can be hidden while a finger still holds a key. Its release will not get here.
    for (const pointerId of [...activePointers.keys()]) {
        stopPointerNote(pointerId, dotNetReference, performance.now());
    }
    attachedKeyboard = undefined;
    detachKeyboardView?.();
    detachKeyboardView = undefined;
}

function startPointerNote(pointerId, keyElement, dotNetReference, timeStamp) {
    const pitch = keyElement.dataset.pitch;
    activePointers.set(pointerId, { element: keyElement });
    invoke(dotNetReference, "HandlePointerNoteOnAsync", {
        pointerId: String(pointerId),
        pitch,
        eventAudioTimeSeconds: toAudioTime(timeStamp),
    });
}

function stopPointerNote(pointerId, dotNetReference, timeStamp) {
    if (!activePointers.has(pointerId)) {
        return;
    }

    activePointers.delete(pointerId);
    invoke(dotNetReference, "HandlePointerNoteOffAsync", {
        pointerId: String(pointerId),
        eventAudioTimeSeconds: toAudioTime(timeStamp),
    });
}

function invoke(dotNetReference, methodName, argument) {
    dotNetReference.invokeMethodAsync(methodName, argument)
        .catch(error => console.error(`PianoMapper piano keyboard callback ${methodName} failed.`, error));
}
