import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const url = process.env.PIANOMAPPER_PUBLISHED_URL;
assert.ok(url, "Set PIANOMAPPER_PUBLISHED_URL to a disposable published deployment.");
const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM_EXECUTABLE,
    args: process.env.PIANOMAPPER_TEST_CERTIFICATE === "1" ? ["--ignore-certificate-errors"] : [],
});
const temporary = await mkdtemp(join(tmpdir(), "pianomapper-offline-"));
const music = new URL("../Fixtures/ai-score-import/clean-audiveris.mxl", import.meta.url);
const legacy = JSON.parse(await readFile(new URL("../Fixtures/sight-reading-history-v1.json", import.meta.url), "utf8"));
const current = JSON.parse(await readFile(new URL("../Fixtures/sight-reading-history-v3.json", import.meta.url), "utf8"));
const storageHeading = page => page.getByRole("heading", { name: "Device storage", exact: true });
try {
    const context = await browser.newContext({ acceptDownloads: true });
    const requests = [];
    context.on("request", request => {
        if (new URL(request.url()).pathname.startsWith("/api/")) {
            requests.push(request.url());
        }
    });
    await context.addInitScript(({ legacy, current }) => {
        const firstPaint = new MutationObserver(() => {
            const panel = document.querySelector(".visualization-help");
            if (panel) {
                window.firstNotationHelpHidden = panel.hidden;
                firstPaint.disconnect();
            }
        });
        firstPaint.observe(document, { childList: true, subtree: true });
        if (localStorage.getItem("test-seeded")) {
            return;
        }
        Object.defineProperty(navigator, "getAutoplayPolicy", { value: () => "disallowed" });
        const sessions = Array.from({ length: 125 }, (_, index) => ({
            ...current[0], sessionId: crypto.randomUUID(), completedAt: new Date(1700000000000 + index * 1000).toISOString(),
        }));
        localStorage.setItem("pianomapper-sight-reading-history-v1", JSON.stringify([...legacy, ...sessions, sessions[0], {}]));
        localStorage.setItem("pianomapper-panel-visibility-v1", '{"NotationHelp":false}');
        document.cookie = "pianomapper-sound-source=synth";
        localStorage.setItem("pianomapper-fingering-profile-v1", '{"rightComfortable":6,"rightMaximum":8,"leftComfortable":6,"leftMaximum":8}');
        localStorage.setItem("test-seeded", "true");
    }, { legacy, current });
    let page = await context.newPage();
    await page.goto(url);
    const storage = page.locator('details[aria-labelledby="device-storage-heading"]');
    const readiness = storage.getByText("Ready offline", { exact: true });
    await readiness.waitFor({ state: "attached", timeout: 120000 });
    assert.equal(await page.locator('body > aside[aria-label="Offline availability"]').count(), 0);
    assert.equal(await readiness.isVisible(), false);
    await page.waitForFunction(() => window.firstNotationHelpHidden !== undefined);
    assert.equal(await page.evaluate(() => window.firstNotationHelpHidden), true);
    await page.waitForFunction(async () => {
        const library = await import("/js/local-library.js");
        return (await library.readLegacyHistory()).isMigrated;
    });
    assert.equal(await page.evaluate(async () => JSON.parse((await (await import("/js/local-library.js")).recentSessions()).json).length), 100);
    // Audio may require a gesture. A backup taken before touching the page must include its migrated setting.
    const earlyDownload = page.waitForEvent("download");
    await page.evaluate(async () => (await import("/js/local-library.js")).exportBackup());
    const earlyBackup = await readFile(await (await earlyDownload).path());
    assert.equal(JSON.parse(earlyBackup.subarray(12, 12 + earlyBackup.readInt32LE(8))).preferences.sound, "synth");
    await page.evaluate(async () => (await import("/js/local-library.js")).writePreference("sound", "piano"));
    await storageHeading(page).click();
    await readiness.waitFor();
    console.log("Published readiness:", await readiness.textContent());
    const dismiss = page.getByRole("button", { name: "Dismiss import reminder" });
    await dismiss.click();
    await dismiss.waitFor({ state: "detached" });
    assert.equal(await storage.locator("summary [role=status]").textContent(), "");
    await storage.getByRole("button", { name: "Hide" }).click();
    await storage.waitFor({ state: "hidden" });
    await page.waitForFunction(() => JSON.parse(localStorage.getItem("pianomapper-panel-visibility-v1"))?.DeviceStorage === false);

    await context.setOffline(true);
    await page.close();
    page = await context.newPage();
    await page.goto(url);
    await page.getByRole("button", { name: "Panels" }).click();
    const storageChoice = page.getByRole("checkbox", { name: "Device storage" });
    assert.equal(await storageChoice.isChecked(), false);
    assert.equal(await storageHeading(page).isVisible(), false);
    await storageChoice.check();
    await page.keyboard.press("Escape");
    await storageHeading(page).waitFor();
    await page.locator("#score-file").setInputFiles(music.pathname);
    await page.getByRole("button", { name: "Save score", exact: true }).click();
    await page.locator(".saved-score-row").first().waitFor();
    const beforeEdit = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        return (await library.findScore((await library.listScores(1, 1, "")).scores[0].id)).document;
    });
    await page.locator(".fingering-tools-card summary").first().click();
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Regenerate all fingerings" }).click();
    await page.getByText(/Generated fingering numbers for/).first().waitFor();
    await page.getByRole("button", { name: "Save changes" }).click();
    await page.waitForFunction(async () => (await (await import("/js/local-library.js")).listScores(1, 10, "")).scores[0].revision >= 2);

    const document = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const record = (await library.listScores(1, 10, "")).scores[0];
        return library.findScore(record.id);
    });
    assert.ok(JSON.parse(document.document).measures.some(measure => measure.notes.some(note => note.fingering)));
    assert.notEqual(document.document, beforeEdit, "Regenerating fingerings must change the stored notation");
    await page.close();
    page = await context.newPage();
    await page.goto(url);
    await page.locator(".saved-score-row").first().click();
    await page.getByRole("button", { name: "Save changes" }).waitFor();
    assert.equal(await page.evaluate(async id => (await (await import("/js/local-library.js")).findScore(id)).document,
        document.id), document.document);
    const audio = page.getByRole("button", { name: "Enable audio" });
    if (await audio.isEnabled()) {
        try {
            await audio.click({ timeout: 3000 });
        } catch (error) {
            if (await audio.isEnabled()) {
                throw error;
            }
        }
    }
    await page.waitForFunction(() => [...document.querySelectorAll(".sound-source-picker button")].some(
        button => button.textContent.trim() === "PC piano" && !button.disabled));
    await page.getByRole("button", { name: /Play \/ restart/ }).click();
    await page.getByRole("button", { name: "Pause", exact: true }).click();
    await page.getByRole("button", { name: "Stop", exact: true }).click();
    // Different MIDI velocities exercise the cached sample layers in the real audio module.
    await page.evaluate(async () => {
        const audio = await import("/js/audio.js");
        for (const [index, velocity] of [15, 45, 80, 120].entries()) {
            const now = audio.getCurrentTime();
            await audio.noteOn("offline-smoke-" + index, 440, now, false, velocity);
            audio.noteOff("offline-smoke-" + index, now + 0.1);
        }
    });
    const download = page.waitForEvent("download");
    await page.getByRole("button", { name: /Download source MusicXML/ }).first().click();
    assert.deepEqual(await readFile(await (await download).path()), await readFile(music));

    await storageHeading(page).click();
    assert.equal(await page.getByRole("button", { name: "Dismiss import reminder" }).count(), 0);
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).legacyImportCompleted()), false);
    const backupDownload = page.waitForEvent("download");
    await page.getByRole("button", { name: "Export backup" }).click();
    const path = join(temporary, "backup.pmb");
    await (await backupDownload).saveAs(path);
    const bytes = await readFile(path);
    const manifest = JSON.parse(bytes.subarray(12, 12 + bytes.readInt32LE(8)));
    assert.equal(manifest.sessions.length, 128);
    assert.equal(manifest.scores[0].document, document.document);

    const restored = await browser.newContext({ acceptDownloads: true });
    restored.on("request", request => {
        if (new URL(request.url()).pathname.startsWith("/api/")) {
            requests.push(request.url());
        }
    });
    const recovery = await restored.newPage();
    await recovery.goto(url);
    await storageHeading(recovery).click();
    await recovery.getByText("Ready offline", { exact: true }).waitFor({ timeout: 120000 });
    await restored.setOffline(true);
    await recovery.locator('input[accept=".pmb"]').setInputFiles(path);
    await recovery.getByRole("button", { name: "Confirm restore" }).waitFor();
    await recovery.getByText("Apply backed-up preferences").check();
    await recovery.getByRole("button", { name: "Confirm restore" }).click();
    await recovery.locator(".saved-score-row").first().waitFor();
    await recovery.locator('input[accept=".pmb"]').setInputFiles(path);
    await recovery.getByText("0 additions · 129 identical · 0 conflicts").waitFor();
    await recovery.getByRole("button", { name: "Confirm restore" }).click();
    await recovery.reload();
    await recovery.locator(".saved-score-row").first().click();
    await recovery.getByRole("button", { name: "Save changes" }).waitFor();
    await recovery.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const first = (await library.listScores(1, 10, "")).scores[0];
        const record = await library.findScore(first.id);
        for (let index = 0; index < 10; index++) {
            await library.saveScore({ ...record, id: crypto.randomUUID(), title: "Paged copy " + index }, 0, null);
        }
    });
    await recovery.getByRole("button", { name: "Refresh", exact: true }).click();
    await recovery.getByRole("button", { name: "Next", exact: true }).click();
    await recovery.getByText("Page 2 of 2").waitFor();
    const toDelete = recovery.locator(".saved-score-list").getByRole("button", { name: /^Delete / }).first();
    recovery.once("dialog", dialog => dialog.dismiss());
    await toDelete.click();
    await recovery.getByText("Page 2 of 2").waitFor();
    recovery.once("dialog", dialog => dialog.accept());
    await toDelete.click();
    await recovery.getByText("Page 1 of 1").waitFor();

    await recovery.evaluate(async () => (await import("/js/local-library.js")).clearSessions());
    await restored.setOffline(false);
    await recovery.reload();
    assert.equal(JSON.parse((await recovery.evaluate(async () => (await import("/js/local-library.js")).recentSessions())).json).length, 0);
    assert.equal(requests.length, 0);
    if (new URL(url).protocol === "https:") {
        await restored.setOffline(true);
        await storageHeading(recovery).click();
        await recovery.locator('input[accept=".pmb"]').setInputFiles(path);
        const confirm = recovery.getByRole("button", { name: "Confirm restore" });
        await confirm.waitFor();
        await recovery.getByText("Server backup and recovery", { exact: true }).click();
        await recovery.locator('input[type="password"]').fill("offline-test");
        await recovery.getByRole("button", { name: "Import existing server data" }).click();
        await recovery.waitForFunction(() => document.querySelector('input[type="password"]').value === "");
        assert.equal(await confirm.count(), 0, "A failed server download must clear the previous file preview.");
    }
    console.log("Offline migration, edited score, sample velocities, paging/deletion, exact source download, backup, repeat restore and restart passed.");
    await restored.close();
    await context.close();
} finally {
    await browser.close();
    await rm(temporary, { recursive: true, force: true });
}
