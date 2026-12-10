import { attachAudioClock, detachAudioClock } from "../../PianoMapper.Web/wwwroot/js/audio-clock.js";

// Runs `body` with the shared audio clock reading `audioTimeSeconds` at page time `pageTimeMilliseconds`, then puts the
// page's globals back.
export async function withAudioClock(pageTimeMilliseconds, audioTimeSeconds, body) {
    const originalPerformance = Object.getOwnPropertyDescriptor(globalThis, "performance");
    const originalWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
    Object.defineProperty(globalThis, "performance", {
        configurable: true,
        value: { now: () => pageTimeMilliseconds },
    });
    Object.defineProperty(globalThis, "window", {
        configurable: true,
        value: { setInterval: () => 1, clearInterval() { } },
    });

    try {
        attachAudioClock({ currentTime: audioTimeSeconds });
        await body();
    } finally {
        detachAudioClock();
        restoreGlobal("performance", originalPerformance);
        restoreGlobal("window", originalWindow);
    }
}

function restoreGlobal(name, descriptor) {
    if (descriptor) {
        Object.defineProperty(globalThis, name, descriptor);
        return;
    }

    delete globalThis[name];
}
