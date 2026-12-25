import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running PianoMapper, also the one that make starts.");
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    // Without a service worker, as on a phone that opens the development server through its certificate warning.
    const context = await browser.newContext({ ignoreHTTPSErrors: true, serviceWorkers: "block" });
    await context.addInitScript(() => {
        Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" });
        const connect = AudioNode.prototype.connect;
        AudioNode.prototype.connect = function (target, ...rest) {
            if (target instanceof AudioDestinationNode) {
                window.audioOutput = this;
            }
            return connect.call(this, target, ...rest);
        };
        // Every panel hidden in an earlier visit, so that each one is first drawn offline.
        localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({
            ImportedScore: false, LoadedScore: false, TimingAndMetronome: false, PianoKeyboard: false, NoteReadingExercise: false,
        }));
    });
    const page = await context.newPage();
    let sampleCount = 0;
    page.on("requestfinished", request => sampleCount += request.url().endsWith(".mp3") ? 1 : 0);
    await page.goto(url);
    await page.getByRole("button", { name: "Audio", exact: true }).click({ timeout: 60000 });
    const enableAudio = page.getByRole("button", { name: "Enable audio" });
    await enableAudio.waitFor({ timeout: 60000 });
    for (let attempt = 0; attempt < 300 && sampleCount < 120; attempt++) {
        await page.waitForTimeout(100);
    }
    assert.equal(sampleCount, 120, "Every piano sample is downloaded before audio is enabled.");

    await context.setOffline(true);
    const failed = [];
    page.on("requestfailed", request => failed.push(new URL(request.url()).pathname));
    await enableAudio.click();
    await page.locator("#audio-controls-popover button.button-primary:disabled").waitFor({ timeout: 30000 });
    await page.keyboard.press("Escape");
    const peaks = await page.evaluate(async () => {
        const audio = await import("/js/audio.js");
        const peaks = [];
        for (const velocity of [10, 40, 80, 120]) {
            await audio.noteOn("test", 440, audio.getCurrentTime(), false, velocity);
            await new Promise(resolve => setTimeout(resolve, 250));
            const samples = new Float32Array(2048);
            window.audioOutput.getFloatTimeDomainData(samples);
            peaks.push(Math.max(...samples));
            audio.noteOff("test", audio.getCurrentTime());
            await new Promise(resolve => setTimeout(resolve, 200));
        }
        return peaks;
    });
    assert.ok(peaks.every(peak => peak > 0.001), "Every velocity sounds: " + peaks);
    await page.evaluate(() => Promise.all(["confirm-dialog", "scroll-into-view"].map(name => import(`/js/${name}.js`))));

    await page.getByRole("button", { name: "Panels" }).click();
    const panels = await page.locator("#panel-menu").getByRole("checkbox").all();
    for (const panel of panels) {
        assert.equal(await panel.isChecked(), false, "Every panel starts hidden.");
        await panel.check();
    }
    await page.keyboard.press("Escape");
    // A key lights up only when the piano's script is attached.
    const middleC = page.locator("[data-midi='60']");
    await middleC.scrollIntoViewIfNeeded();
    await middleC.hover();
    await page.mouse.down();
    await page.locator("[data-midi='60'].piano-key-active").waitFor({ timeout: 5000 }).catch(() => {});
    assert.deepEqual(failed.filter(path => /^\/(js|audio)\//.test(path)), []);
    assert.equal(await page.locator("#blazor-error-ui").isVisible(), false, "Every panel opens without an error.");
    assert.match(await middleC.getAttribute("class"), /piano-key-active/, "The 88-key piano plays.");
    await page.mouse.up();

    console.log("Audio enabled offline without a service worker, every velocity layer, the on-demand scripts and every panel passed.");
} finally {
    await browser.close();
}
