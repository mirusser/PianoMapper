import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer, also the one that make starts.");
// The server's own recognizer reads the image then. Without it, this script answers in the server's place.
const isReal = process.env.PIANOMAPPER_REAL_IMPORT === "1";
const fixture = name => new URL(`../Fixtures/ai-score-import/${name}`, import.meta.url);

// Two minutes, so that every import ends while it plays.
const measure = number => `<measure number="${number}">${number > 1 ? "" : `<attributes><divisions>1</divisions><key><fifths>0</fifths></key>
<time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>
<direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>60</per-minute></metronome>
</direction-type><sound tempo="60"/></direction>`}${["C", "D", "E", "F"].map(step =>
    `<note><pitch><step>${step}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>`).join("")}</measure>`;
const score = `<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0"><work><work-title>Long study</work-title></work><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
<part id="P1">${Array.from({ length: 30 }, (_, index) => measure(index + 1)).join("")}</part></score-partwise>`;

const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: ["--autoplay-policy=no-user-gesture-required"],
});
const errors = [];

const open = async () => {
    const context = await browser.newContext({
        viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true, deviceScaleFactor: 3, ignoreHTTPSErrors: true,
    });
    await context.addInitScript(() => {
        localStorage.setItem("pianomapper-panel-visibility-v1", JSON.stringify({ Notation: true }));
        window.soundCount = 0;
        for (const source of [AudioBufferSourceNode, OscillatorNode]) {
            const { start } = source.prototype;
            source.prototype.start = function (...when) {
                window.soundCount++;
                return start.apply(this, when);
            };
        }
    });
    const page = await context.newPage();
    page.on("pageerror", error => errors.push(error.message));
    let answer;
    const answered = new Promise(resolve => { answer = resolve; });
    if (!isReal) {
        await page.route("**/api/score-images/convert", async route => route.fulfill(await answered));
    }
    await page.goto(url);
    await page.locator(".saved-score-row").first().waitFor({ timeout: 60000 });
    return { context, page, answer };
};

const chooseFile = async (page, file) => {
    const options = page.locator('[aria-controls="score-options"]');
    if (await options.getAttribute("aria-expanded") === "false") {
        await options.click();
    }
    await page.locator(".score-drop-zone input[type=file]").setInputFiles(file);
};
const chooseImage = page => chooseFile(page, { name: "clean.png", mimeType: "image/png", buffer: readFileSync(fixture("clean.png")) });
const loadedTitle = async page => {
    const heading = page.locator(".loaded-score-card > summary > span").first();
    return await heading.count() === 0 ? "nothing" : (await heading.textContent()).split(" · ")[0];
};

const runs = [
    {
        name: "an exercise",
        start: page => page.getByRole("button", { name: /^Start(: | exercise)/ }).first().click(),
        isRunning: page => page.getByRole("button", { name: "End exercise" }).first().isVisible(),
        confirm: page => page.locator("dialog[open] button").last().click(),
    },
    {
        name: "a practice run",
        needsScore: true,
        start: page => page.getByRole("button", { name: /^Start practice/ }).first().click(),
        isRunning: page => page.getByRole("button", { name: "End practice" }).first().isVisible(),
    },
    {
        name: "playback",
        needsScore: true,
        isHeard: true,
        start: page => page.getByRole("button", { name: "Play score" }).first().click(),
        isRunning: page => page.getByRole("button", { name: "Pause score" }).first().isVisible(),
    },
    {
        name: "an unsaved change of the fingering",
        needsScore: true,
        start: async page => {
            await page.locator("#fingering-tools-heading").click();
            page.once("dialog", dialog => dialog.accept());
            await page.getByRole("button", { name: "Regenerate" }).click();
            await page.getByRole("button", { name: "All fingerings" }).click();
        },
        isRunning: async page => await loadedTitle(page) === "long-study",
        confirm: async page => {
            const question = page.locator("dialog[open]", { hasText: "Your changes to the fingering aren't saved." });
            await question.getByRole("button", { name: "Cancel" }).click();
            await question.waitFor({ state: "hidden" });
            assert.equal(await loadedTitle(page), "long-study", "Cancel keeps the changed score");
            await page.getByRole("button", { name: "Open score" }).click();
            await question.getByRole("button", { name: "Load score" }).click();
        },
    },
];

try {
    for (const run of runs) {
        const { context, page, answer } = await open();
        if (run.needsScore) {
            await chooseFile(page, { name: "long-study.musicxml", mimeType: "application/xml", buffer: Buffer.from(score) });
            await page.locator(".loaded-score-card").waitFor({ timeout: 30000 });
            // Only a saved score can be played.
            await page.getByRole("button", { name: "Save score", exact: true }).click();
        }
        const before = await loadedTitle(page);
        await chooseImage(page);
        await page.locator(".score-import-cancel").waitFor();
        await page.locator('[aria-controls="score-options"]').click();
        await page.locator("#score-options").waitFor({ state: "hidden" });
        await run.start(page);
        await page.waitForTimeout(1500);
        assert.ok(await run.isRunning(page), `${run.name} runs during the import`);

        answer({
            status: 200, contentType: "application/vnd.recordare.musicxml", body: readFileSync(fixture("clean-audiveris.mxl")),
        });
        const result = page.locator(".score-import-result");
        await result.filter({ hasText: "is ready" }).waitFor({ timeout: isReal ? 90000 : 10000 });
        const soundsBefore = await page.evaluate(() => window.soundCount);
        await page.waitForTimeout(2500);

        assert.ok(await run.isRunning(page), `${run.name} goes on when the import ends`);
        assert.ok(!run.isHeard || await page.evaluate(() => window.soundCount) > soundsBefore, "The notes go on");
        assert.equal(await loadedTitle(page), before);
        const notice = page.locator(".status-chip").filter({ hasText: "is ready. Open it in Scores." });
        assert.ok(await notice.first().isVisible(), "The header says that the score is ready");
        const button = page.getByRole("button", { name: "Open score" });
        const box = await button.boundingBox();
        assert.ok(box.x >= 0 && box.x + box.width <= 360 && box.height >= 40, "Open score fits a phone");

        await button.click();
        await run.confirm?.(page);
        await page.waitForFunction(title => document.querySelector(".loaded-score-card > summary > span")?.textContent.split(" · ")[0] !== title &&
            document.querySelector(".loaded-score-card"), before);
        assert.ok(!await run.isRunning(page), "The opened score ends the run");
        assert.equal(await button.count(), 0);
        assert.equal(await page.locator(".status-chip").count(), 0, "The header has nothing more to say");
        console.log(`During ${run.name}: the import waits, then opens as "${await loadedTitle(page)}".`);
        await context.close();
    }
    assert.deepEqual(errors, []);
} finally {
    await browser.close();
}
