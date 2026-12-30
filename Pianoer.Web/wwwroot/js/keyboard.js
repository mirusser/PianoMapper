import { toAudioTime } from "./audio-clock.js";

let attachedKeyboard;
const pianoKeyInputTypes = new Set(["checkbox", "file", "radio"]);

export function attach(element, dotNetReference, handledCodes, headerAudio, isComputerPianoEnabled = false) {
    dispose();

    const surfaces = headerAudio ? [element, headerAudio] : [element];
    const handledCodeSet = new Set(handledCodes);
    let isSpaceHeld = false;
    const keyDown = event => {
        if (isEditableTarget(event.target)) {
            return;
        }

        if (event.code === "Space" && isComputerPianoEnabled) {
            if (isSpaceHeld) {
                event.preventDefault();
                return;
            }

            if (event.repeat || event.target?.closest?.("button, input, summary, a, [role=button]")) {
                return;
            }

            isSpaceHeld = true;
            event.preventDefault();
            invoke(dotNetReference, "HandleKeyDownAsync", createKeyboardEvent(event));
            return;
        }

        if (!handledCodeSet.has(event.code)) {
            return;
        }

        event.preventDefault();
        invoke(dotNetReference, "HandleKeyDownAsync", createKeyboardEvent(event));
    };
    const keyUp = event => {
        if (event.code === "Space" && isSpaceHeld) {
            isSpaceHeld = false;
            event.preventDefault();
            invoke(dotNetReference, "HandleKeyUpAsync", createKeyboardEvent(event));
            return;
        }

        if (isEditableTarget(event.target) || !handledCodeSet.has(event.code)) {
            return;
        }

        event.preventDefault();
        invoke(dotNetReference, "HandleKeyUpAsync", createKeyboardEvent(event));
    };
    const focusLost = event => {
        if (event?.relatedTarget && surfaces.some(surface => surface.contains(event.relatedTarget))) {
            return;
        }

        // A run disables the buttons that would change its clock, and the focus leaves the one it is on. The learner is still
        // here, so the play surface takes it.
        if (event?.currentTarget === element && event.target.disabled) {
            element.focus({ preventScroll: true });
            return;
        }

        isSpaceHeld = false;
        const eventAudioTimeSeconds = toAudioTime(performance.now());
        queueMicrotask(() => invoke(dotNetReference, "HandleFocusLostAsync", eventAudioTimeSeconds));
    };
    const visibilityChanged = () => {
        if (document.hidden) {
            focusLost();
        }
    };

    for (const surface of surfaces) {
        surface.addEventListener("keydown", keyDown);
        surface.addEventListener("keyup", keyUp);
        surface.addEventListener("focusout", focusLost);
    }
    document.addEventListener("visibilitychange", visibilityChanged);
    const setEnabled = enabled => {
        isComputerPianoEnabled = enabled;
        if (!enabled) {
            isSpaceHeld = false;
        }
    };
    attachedKeyboard = { surfaces, keyDown, keyUp, focusLost, visibilityChanged, setEnabled };
}

export function setComputerPianoEnabled(enabled) {
    attachedKeyboard?.setEnabled(enabled);
}

export function dispose() {
    if (!attachedKeyboard) {
        return;
    }

    const { surfaces, keyDown, keyUp, focusLost, visibilityChanged } = attachedKeyboard;
    for (const surface of surfaces) {
        surface.removeEventListener("keydown", keyDown);
        surface.removeEventListener("keyup", keyUp);
        surface.removeEventListener("focusout", focusLost);
    }
    document.removeEventListener("visibilitychange", visibilityChanged);
    attachedKeyboard = undefined;
}

function createKeyboardEvent(event) {
    return {
        code: event.code,
        isRepeat: event.repeat,
        eventAudioTimeSeconds: toAudioTime(event.timeStamp),
    };
}

// Inputs that take no typing keep the piano keys. A list control (the app's own select, role "combobox") keeps its
// keys: letters search its list. So does an open confirmation, which asks before a run is lost: no note plays behind it.
function isEditableTarget(target) {
    return (target instanceof HTMLInputElement && !pianoKeyInputTypes.has(target.type)) ||
        target instanceof HTMLTextAreaElement ||
        target instanceof HTMLSelectElement ||
        target?.getAttribute?.("role") === "combobox" ||
        target?.closest?.("dialog[open]") != null ||
        target?.isContentEditable === true;
}

function invoke(dotNetReference, methodName, argument) {
    dotNetReference.invokeMethodAsync(methodName, argument)
        .catch(error => console.error(`Pianoer keyboard callback ${methodName} failed.`, error));
}
