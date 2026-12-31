import { toAudioTime } from "./audio-clock.js";

let attached;

export function attach(element, dotNetReference, headerAudio) {
    dispose();

    const surfaces = headerAudio ? [element, headerAudio] : [element];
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

        const eventAudioTimeSeconds = toAudioTime(performance.now());
        queueMicrotask(() => dotNetReference.invokeMethodAsync("HandleFocusLostAsync", eventAudioTimeSeconds)
            .catch(error => console.error("Pianoer could not handle the lost focus.", error)));
    };
    const visibilityChanged = () => {
        if (document.hidden) {
            focusLost();
        }
    };

    for (const surface of surfaces) {
        surface.addEventListener("focusout", focusLost);
    }
    document.addEventListener("visibilitychange", visibilityChanged);
    attached = { surfaces, focusLost, visibilityChanged };
}

export function dispose() {
    if (!attached) {
        return;
    }

    const { surfaces, focusLost, visibilityChanged } = attached;
    for (const surface of surfaces) {
        surface.removeEventListener("focusout", focusLost);
    }
    document.removeEventListener("visibilitychange", visibilityChanged);
    attached = undefined;
}
