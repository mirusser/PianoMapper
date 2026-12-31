import assert from "node:assert/strict";
import test from "node:test";

import {
    dispose as disposeAudio,
    getSoundSource,
    initialize,
    noteOn,
    setSoundSource,
    startPianoSampleDownload,
} from "../../Pianoer.Web/wwwroot/js/audio.js";
import { createFakeAudioBuffer } from "./fake-audio-buffer.mjs";

test("samples downloaded with the page let the piano be enabled and played at every velocity offline", async () => {
    await withSampleServer(async ({ server, sources }) => {
        startPianoSampleDownload();
        await settle();
        server.isOnline = false;

        await initialize();
        assert.equal(getSoundSource(), "piano");
        for (const velocity of [1, 40, 80, 127]) {
            await noteOn(`note-${velocity}`, 440, 2, false, velocity);
        }

        assert.equal(sources.length, 4);
        assert.equal(server.requests.length, 120);
    });
});

test("a key with a decoded sample starts before the input handler yields", async () => {
    await withSampleServer(async ({ sources }) => {
        await initialize();
        const started = noteOn("pointer:1", 440, 2, true);
        const immediateCount = sources.length;
        await started;
        assert.equal(immediateCount, 1);
    });
});

test("live keys share just their nearest sample without waiting for the rest of the velocity layer", async () => {
    await withSampleServer(async ({ server, sources }) => {
        await initialize();
        const release = server.hold("C8v15.mp3");
        const first = noteOn("midi:1", 440, 2, true, 127);
        const second = noteOn("midi:2", 466, 2, true, 110);
        await settle();
        const started = sources.length;
        release();
        await Promise.all([first, second]);

        assert.equal(started, 2);
        assert.deepEqual(server.requests.filter(name => name.endsWith("v15.mp3")), ["A4v15.mp3"]);
        assert.equal(sources[0].buffer, sources[1].buffer);
    });
});

test("after a cold key, nearby samples from its layer decode one at a time when idle", async () => {
    await withSampleServer(async ({ sources, server }) => {
        const idle = [];
        window.requestIdleCallback = callback => idle.push(callback);
        await initialize();
        await noteOn("midi:1", 440, 2, true, 127);
        assert.equal(sources.length, 1);
        assert.equal(server.requests.length, 31);
        assert.equal(idle.length, 1);

        idle.shift()();
        await settle();
        assert.equal(server.requests.length, 32);
        assert.equal(idle.length, 1);
        const nearest = server.requests.at(-1);
        assert.ok(["Fs4v15.mp3", "C5v15.mp3"].includes(nearest));
        const pending = noteOn("midi:2", nearest === "Fs4v15.mp3" ? 370 : 523, 2, true, 110);
        const immediateCount = sources.length;
        await pending;
        assert.equal(immediateCount, 2);

        await disposeAudio();
        idle.shift()();
        await settle();
        assert.equal(server.requests.length, 32);
        assert.equal(idle.length, 0);
    });
});

test("the samples that Enable audio needs are downloaded before the other velocity layers", async () => {
    await withSampleServer(async ({ server }) => {
        startPianoSampleDownload();
        await initialize();

        assert.ok(server.requests.slice(0, 30).every(fileName => fileName.endsWith("v10.mp3")));
    });
});

test("samples needed while the rest are still downloading are not asked for twice", async () => {
    await withSampleServer(async ({ server }) => {
        const releaseQuietLayer = server.hold("C8v1.mp3");
        startPianoSampleDownload();
        await initialize();
        await noteOn("loud", 440, 2, false, 127);
        releaseQuietLayer();
        await settle();

        assert.equal(getSoundSource(), "piano");
        assert.equal(server.requests.length, 120);
        assert.equal(new Set(server.requests).size, 120);
    });
});

test("samples that could not be downloaded with the page are fetched when they are needed", async () => {
    await withSampleServer(async ({ server }) => {
        server.isOnline = false;
        startPianoSampleDownload();
        await settle();
        await initialize();
        assert.equal(getSoundSource(), "synth");

        server.isOnline = true;
        await setSoundSource("piano");

        assert.equal(getSoundSource(), "piano");
    });
});

test("a retry after one failed sample shares the samples that are still on their way", async () => {
    await withSampleServer(async ({ server }) => {
        const release = server.hold("A4v10.mp3");
        server.missing.add("C4v10.mp3");
        await initialize();
        assert.equal(getSoundSource(), "synth");

        server.missing.clear();
        const retry = setSoundSource("piano");
        release();
        await retry;

        assert.equal(getSoundSource(), "piano");
    });
});

function settle() {
    return new Promise(resolve => setImmediate(resolve));
}

// Runs the test body against a server that can go offline and a Web Audio fake that, as browsers do, takes the bytes it
// decodes away from the caller.
async function withSampleServer(body) {
    const held = new Map();
    const server = {
        isOnline: true,
        missing: new Set(),
        requests: [],
        hold(fileName) {
            let release;
            held.set(fileName, new Promise(resolve => { release = resolve; }));
            return release;
        },
    };
    const sources = [];
    const decoded = new WeakSet();
    const connectable = () => ({ connect() {}, disconnect() {} });
    class FakeAudioContext {
        currentTime = 2;
        destination = {};
        state = "running";

        createAnalyser = connectable;

        createGain() {
            return {
                ...connectable(),
                gain: { cancelScheduledValues() {}, exponentialRampToValueAtTime() {}, setValueAtTime() {} },
            };
        }

        createBufferSource() {
            const source = { ...connectable(), playbackRate: { setValueAtTime() {} }, start() {}, stop() {} };
            sources.push(source);
            return source;
        }

        async close() {
            this.state = "closed";
        }

        async decodeAudioData(bytes) {
            assert.ok(!decoded.has(bytes), "The bytes were already decoded, which detaches them.");
            decoded.add(bytes);
            return createFakeAudioBuffer();
        }
    }

    const fakes = {
        document: { addEventListener() { }, cookie: "", querySelector: () => null, querySelectorAll: () => [] },
        fetch: async url => {
            const fileName = String(url).split("/").at(-1);
            if (!server.isOnline || server.missing.has(fileName)) {
                throw new TypeError("Failed to fetch");
            }

            server.requests.push(fileName);
            await held.get(fileName);
            return { ok: true, arrayBuffer: async () => new ArrayBuffer(8) };
        },
        window: { AudioContext: FakeAudioContext, clearInterval() {}, clearTimeout() {}, setInterval: () => 1, setTimeout: () => 1 },
    };
    const originals = Object.keys(fakes).map(name => [name, Object.getOwnPropertyDescriptor(globalThis, name)]);
    for (const [name, value] of Object.entries(fakes)) {
        Object.defineProperty(globalThis, name, { configurable: true, value });
    }

    try {
        await body({ server, sources });
    } finally {
        await disposeAudio();
        for (const [name, descriptor] of originals) {
            if (descriptor) {
                Object.defineProperty(globalThis, name, descriptor);
            } else {
                delete globalThis[name];
            }
        }
    }
}
