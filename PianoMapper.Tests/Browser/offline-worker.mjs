import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { createRequire } from "node:module";
import { createServer } from "node:http";
import { readFile } from "node:fs/promises";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const worker = await readFile(new URL("../../PianoMapper.Web/wwwroot/service-worker.published.js", import.meta.url));
const localLibrary = await readFile(new URL("../../PianoMapper.Web/wwwroot/js/local-library.js", import.meta.url), "utf8");
const audioPreferences = await readFile(new URL("../../PianoMapper.Web/wwwroot/js/audio-preferences.js", import.meta.url), "utf8");
let version = 1;
let failSound = false;
let failOpen = true;
let quotaFailure = true;

function assets() {
    return {
        "index.html": '<!doctype html><title>Version ' + version + '</title><script>window.messages=[]; navigator.serviceWorker.addEventListener("message",e=>messages.push(e.data));</script>',
        "js/library.js": "export const version = " + version,
        "js/local-library.js": localLibrary,
        "js/audio-preferences.js": audioPreferences,
        "audio/first.mp3": "first-sound-" + version,
        "audio/test.mp3": "sound-" + version,
    };
}

const server = createServer((request, response) => {
    const path = new URL(request.url, "http://localhost").pathname.slice(1) || "index.html";
    response.setHeader("Cache-Control", "no-store");
    if (path === "service-worker.js") {
        response.setHeader("Content-Type", "text/javascript");
        if (failOpen) {
            response.write('self.caches.open = async () => { throw new Error("Cannot open Cache Storage"); };\n');
        } else if (quotaFailure) {
            response.write(`const originalPut = Cache.prototype.put;
Cache.prototype.put = function(request, response) {
    if (request.url.endsWith("/test.mp3")) throw new DOMException("Quota exceeded", "QuotaExceededError");
    return originalPut.call(this, request, response);
};
`);
        }
        response.end(worker);
    } else if (path === "service-worker-assets.js") {
        response.setHeader("Content-Type", "text/javascript");
        response.end("self.assetsManifest = " + JSON.stringify({
            version: String(version),
            assets: Object.entries(assets()).map(([url, content]) => ({
                url, hash: "sha256-" + createHash("sha256").update(content).digest("base64"),
            })),
        }));
    } else if (path === "audio/test.mp3" && failSound) {
        response.end("corrupted sample");
    } else if (Object.hasOwn(assets(), path)) {
        response.setHeader("Content-Type", path.endsWith(".html") ? "text/html" : "text/javascript");
        response.end(assets()[path]);
    } else {
        response.writeHead(503).end("Unavailable");
    }
});
await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
const url = "http://127.0.0.1:" + server.address().port;
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    const context = await browser.newContext();
    const page = await context.newPage();
    await page.goto(url);
    const register = () => navigator.serviceWorker.register("/service-worker.js", { updateViaCache: "none" });
    await page.evaluate(register);
    await page.waitForFunction(() => messages.some(message => message.state === "failed" && message.error.includes("Cannot open")), null, { timeout: 5000 });
    failOpen = false;
    await page.evaluate(() => { messages.length = 0; });
    await page.evaluate(register);
    await page.waitForFunction(() => messages.some(message => message.state === "failed"));
    assert.equal(await page.evaluate(() => !!navigator.serviceWorker.controller), false);
    assert.ok(await page.evaluate(() => messages.some(message => message.state === "installing" && message.sounds === 1 && message.soundTotal === 2)));
    quotaFailure = false;
    await page.evaluate(register);
    await page.waitForFunction(() => !!navigator.serviceWorker.controller);
    assert.equal(await page.evaluate(async () => (await fetch("/audio/test.mp3")).text()), "sound-1");
    const id = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const id = crypto.randomUUID();
        await library.saveScore({ id, title: "Keep through update", measureCount: 1, createdAt: new Date().toISOString(),
            updatedAt: new Date().toISOString(), documentVersion: 1, document: "{}" }, 0, null);
        await library.appendSession(JSON.stringify({ sessionId: crypto.randomUUID(), completedAt: new Date().toISOString() }));
        await library.writePreference("sound", "synth");
        return id;
    });

    const second = await context.newPage();
    await second.goto(url);
    assert.equal(await second.title(), "Version 1");
    const warm = await second.evaluate(async () => {
        const channel = new MessageChannel();
        const result = new Promise(resolve => channel.port1.onmessage = event => resolve(event.data));
        (await navigator.serviceWorker.getRegistration()).active.postMessage({ type: "offline-status" }, [channel.port2]);
        return result;
    });
    assert.equal(warm.state, "complete");
    assert.equal(warm.sounds, warm.soundTotal);
    version = 2;
    failSound = true;
    await page.evaluate(async () => (await navigator.serviceWorker.getRegistration()).update());
    await page.waitForFunction(() => messages.some(message => message.version === "2" && message.state === "failed"));
    await context.setOffline(true);
    await second.reload();
    assert.equal(await second.title(), "Version 1");
    assert.equal(await second.evaluate(async () => (await fetch("/audio/test.mp3")).text()), "sound-1");
    await assert.rejects(second.evaluate(() => fetch("/api/scores")));
    await context.setOffline(false);

    failSound = false;
    await page.evaluate(async () => (await navigator.serviceWorker.getRegistration()).update());
    await page.waitForFunction(async () => !!(await navigator.serviceWorker.getRegistration()).waiting);
    assert.equal(await second.evaluate(async () => (await fetch("/audio/test.mp3")).text()), "sound-1");
    await page.close();
    await second.close();
    // Closing a tab returns before Chromium finishes releasing the service worker client.
    // Wait for activation's cache cleanup without opening another controlled tab.
    let activated = false;
    for (let attempt = 0; attempt < 50 && !activated; attempt++) {
        for (const worker of context.serviceWorkers()) {
            try {
                activated ||= await worker.evaluate(async () => {
                    const keys = await caches.keys();
                    return keys.includes("pianomapper-offline-2") && !keys.includes("pianomapper-offline-1");
                });
            } catch { /* The previous worker may have terminated. */ }
        }
        if (!activated) {
            await new Promise(resolve => setTimeout(resolve, 100));
        }
    }
    assert.ok(activated, "The complete waiting version activates after its clients close.");
    const reopened = await context.newPage();
    await reopened.goto(url);
    await reopened.waitForFunction(async () => (await navigator.serviceWorker.getRegistration()).active &&
        !(await navigator.serviceWorker.getRegistration()).waiting);
    await context.setOffline(true);
    await reopened.reload();
    assert.equal(await reopened.title(), "Version 2");
    assert.equal(await reopened.evaluate(async () => (await fetch("/audio/test.mp3")).text()), "sound-2");
    const recovered = await reopened.evaluate(async id => {
        const library = await import("/js/local-library.js");
        return { title: (await library.findScore(id)).title, sound: await library.readPreference("sound"),
            sessions: JSON.parse((await library.recentSessions()).json).length };
    }, id);
    assert.deepEqual(recovered, { title: "Keep through update", sound: "synth", sessions: 1 });

    console.log("Worker quota and integrity failures, retry, warm cache inspection, staged update, old-cache survival, API bypass and offline activation passed.");
} finally {
    await browser.close();
    server.close();
}
