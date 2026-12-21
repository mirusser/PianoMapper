import assert from "node:assert/strict";
import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";

// Sample the browser and driver process tree on Linux, in addition to the Chromium JS heap counter.
function processTreeRss(pid) {
    if (process.platform !== "linux") {
        return 0;
    }
    try {
        const status = readFileSync(`/proc/${pid}/status`, "utf8");
        const own = Number(status.match(/^VmRSS:\s+(\d+)/m)?.[1] ?? 0) * 1024;
        const children = readFileSync(`/proc/${pid}/task/${pid}/children`, "utf8").trim();
        return own + (children ? children.split(/\s+/).reduce((total, child) => total + processTreeRss(Number(child)), 0) : 0);
    } catch {
        return 0;
    }
}

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const snapshots = new Map();
let dropUploadResponse = true;
let rejectUpload = false;
const server = createServer(async (request, response) => {
    try {
        const path = new URL(request.url, "http://localhost").pathname;
        if (path.startsWith("/api/recovery/")) {
            if (request.headers.authorization !== "Bearer test-token") {
                response.writeHead(401).end();
                return;
            }
            if (request.method === "PUT") {
                const id = path.split("/").at(-1);
                const chunks = [];
                for await (const chunk of request) {
                    chunks.push(chunk);
                }
                const uploaded = Buffer.concat(chunks);
                if (rejectUpload) {
                    response.writeHead(413).end();
                    return;
                }
                const previous = snapshots.get(id);
                if (previous && !uploaded.equals(previous.bytes)) {
                    response.writeHead(409).end();
                    return;
                }
                const metadata = previous?.metadata ?? { id, createdAt: new Date().toISOString(), archiveVersion: 1, size: uploaded.length };
                snapshots.set(id, { bytes: uploaded, metadata });
                if (dropUploadResponse) {
                    response.destroy();
                    return;
                }
                response.setHeader("Content-Type", "application/json");
                response.end(JSON.stringify(metadata));
                return;
            }
            if (path === "/api/recovery/legacy") {
                response.writeHead(200, { "Content-Type": "application/octet-stream", "Content-Length": "4096" });
                response.write("PMBACKUP");
                response.destroy();
                return;
            }
            response.setHeader("Content-Type", "application/json");
            response.end(JSON.stringify([...snapshots.values()].map(item => item.metadata)));
        } else if (path === "/") {
            response.setHeader("Content-Type", "text/html");
            response.end("<!doctype html><title>Local library test</title>");
        } else {
            response.setHeader("Content-Type", "text/javascript");
            response.end(await readFile(new URL("../../PianoMapper.Web/wwwroot" + path, import.meta.url)));
        }
    } catch {
        response.writeHead(404).end();
    }
});
await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    const context = await browser.newContext();
    const url = "http://127.0.0.1:" + server.address().port;
    const page = await context.newPage();
    await page.goto(url);
    const initialize = () => import("/js/local-library.js").then(module => module.storageStatus());
    assert.equal((await page.evaluate(initialize)).isAvailable, true);
    const second = await context.newPage();
    await second.goto(url);
    assert.equal((await second.evaluate(initialize)).isAvailable, true);
    await page.reload();
    assert.equal((await page.evaluate(initialize)).isAvailable, true);

    const ids = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const ids = [];
        for (let index = 0; index < 12; index++) {
            const id = crypto.randomUUID();
            ids.push(id);
            await library.saveScore({ id, title: "Duplicate", measureCount: 1, createdAt: "2026-01-01T00:00:00Z",
                updatedAt: "2026-01-01T00:00:00Z", documentVersion: 1, document: "{}" }, 0,
                index === 0 ? new Uint8Array([1, 2, 3]) : null);
        }
        return ids;
    });
    const first = await page.evaluate(async () => (await import("/js/local-library.js")).listScores(1, 10, "duplicate"));
    const next = await page.evaluate(async () => (await import("/js/local-library.js")).listScores(2, 10, "duplicate"));
    assert.equal(first.totalCount, 12);
    assert.equal(first.scores.length, 10);
    assert.equal(next.scores.length, 2);
    assert.deepEqual([...first.scores, ...next.scores].map(score => score.id), [...ids].sort());
    const opened = await second.evaluate(async id => (await import("/js/local-library.js")).findScore(id), ids[0]);
    const renamed = await page.evaluate(async id => (await import("/js/local-library.js")).renameScore(id, "New title"), ids[0]);
    assert.equal(renamed.updatedAt, opened.updatedAt);
    await assert.rejects(second.evaluate(async score => (await import("/js/local-library.js")).saveScore(score, score.revision, null), opened), /changed/);
    const edited = await page.evaluate(async id => {
        const library = await import("/js/local-library.js");
        const score = await library.findScore(id);
        return library.saveScore({ ...score, document: "{edited}" }, score.revision, null);
    }, ids[0]);
    assert.equal(edited.title, "New title");
    const bytes = await page.evaluate(async id => [...await (await import("/js/local-library.js")).readSource(id)], ids[0]);
    assert.deepEqual(bytes, [1, 2, 3]);
    await page.reload();
    assert.equal((await page.evaluate(async id => (await import("/js/local-library.js")).findScore(id), ids[0])).document, "{edited}");
    await second.evaluate(async id => (await import("/js/local-library.js")).deleteScore(id), ids[0]);
    await assert.rejects(page.evaluate(async id => (await import("/js/local-library.js")).findScore(id), ids[0]), /deleted/);

    // A server snapshot can have finer timestamp precision or a later clock than this device.
    const timeOrder = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const template = (await library.listScores(1, 1, "")).scores[0];
        const timestamps = ["2030-01-01T00:00:00.123001Z", "2030-01-01T01:00:00.123002+01:00"];
        for (const [index, time] of timestamps.entries()) {
            await library.saveScore({ ...template, id: "00000000-0000-4000-8000-00000000000" + index,
                title: "Future " + index, documentVersion: 1, document: "{}", createdAt: time, updatedAt: time }, 0, null);
        }
        const first = (await library.listScores(1, 1, "")).scores[0];
        const second = (await library.listScores(2, 1, "future")).scores[0];
        const score = await library.findScore(first.id);
        const saved = await library.saveScore({ ...score, updatedAt: "2026-01-01T00:00:00Z" }, 1, null);
        return [first.title, second.title, saved.updatedAt];
    });
    assert.deepEqual(timeOrder, ["Future 1", "Future 0", "2030-01-01T01:00:00.123002+01:00"]);

    await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        for (let index = 0; index < 125; index++) {
            await library.appendSession(JSON.stringify({ sessionId: crypto.randomUUID(), completedAt: new Date(index * 1000).toISOString() }));
        }
        localStorage.setItem("pianomapper-panel-visibility-v1", '{"Notation":false}');
        localStorage.setItem("pianomapper-fingering-profile-v1", '{"rightMaximum":8}');
        document.cookie = "pianomapper-sound-source=synth";
    });
    assert.equal(JSON.parse((await page.evaluate(async () => (await import("/js/local-library.js")).recentSessions())).json).length, 100);
    const preferences = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        return [await library.readPreference("panels"), await library.readPreference("fingering"), await library.readPreference("sound")];
    });
    assert.deepEqual(preferences, ['{"Notation":false}', '{"rightMaximum":8}', "synth"]);
    await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        await library.writePreference("sound", "piano");
        await library.writePreference("panels", '{"Notation":true}');
        await library.clearSessions();
    });
    await page.reload();
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).readPreference("sound")), "piano");
    assert.equal(await page.evaluate(() => localStorage.getItem("pianomapper-panel-visibility-v1")), '{"Notation":true}');
    assert.equal(JSON.parse((await page.evaluate(async () => (await import("/js/local-library.js")).recentSessions())).json).length, 0);
    const writeFailureId = ids[1];
    await assert.rejects(page.evaluate(async id => {
        const library = await import("/js/local-library.js");
        const record = await library.findScore(id);
        const originalPut = IDBObjectStore.prototype.put;
        IDBObjectStore.prototype.put = function (...args) {
            if (this.name === "documents") {
                this.transaction.abort();
                throw new DOMException("Quota exceeded", "QuotaExceededError");
            }
            return originalPut.apply(this, args);
        };
        try {
            return await library.saveScore({ ...record, title: "Not committed" }, record.revision, null);
        } finally {
            IDBObjectStore.prototype.put = originalPut;
        }
    }, writeFailureId), /Quota exceeded/);
    assert.equal((await page.evaluate(async id => (await import("/js/local-library.js")).findScore(id), writeFailureId)).title, "Duplicate");

    const importId = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const id = crypto.randomUUID();
        const originalId = crypto.randomUUID();
        const improvedId = crypto.randomUUID();
        const record = { title: "AI original", measureCount: 1, createdAt: "2026-01-01T00:00:00Z",
            updatedAt: "2026-01-01T00:00:00Z", documentVersion: 1, document: "{}" };
        const original = { ...record, id: originalId };
        const improved = { ...record, id: improvedId, title: "AI improved" };
        await library.saveImport(id, original, new Uint8Array([9]), improved, new Uint8Array([8]));
        await library.deleteScore(originalId, 1);
        await library.renameScore(improvedId, "Edited AI improved", 1);
        const retried = await library.saveImport(id, original, new Uint8Array([9]), improved, new Uint8Array([8]));
        return { original: retried.original, title: retried.improved.title };
    });
    assert.equal(importId.original, null);
    assert.equal(importId.title, "Edited AI improved");

    const manuallySaved = await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const importId = crypto.randomUUID();
        const record = { id: importId, title: "Manually edited original", measureCount: 1,
            createdAt: "2026-01-01T00:00:00Z", updatedAt: "2026-01-01T00:00:00Z", documentVersion: 1, document: "{}" };
        await library.saveReceivedVersion({ importId, scoreId: importId, isImproved: false }, record, new Uint8Array([5]));
        const original = { ...record, id: crypto.randomUUID(), title: "Server original" };
        const improved = { ...record, id: crypto.randomUUID(), title: "Server improved" };
        const saved = await library.saveImport(importId, original, new Uint8Array([5]), improved, new Uint8Array([6]));
        return { preserved: saved.original.id === importId, originalTitle: saved.original.title, improvedTitle: saved.improved.title };
    });
    assert.deepEqual(manuallySaved, { preserved: true, originalTitle: "Manually edited original", improvedTitle: "Server improved" });

    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).uploadBackup("test-token")));
    assert.equal(snapshots.size, 1);
    dropUploadResponse = false;
    const originalSnapshot = [...snapshots.keys()][0];
    await page.reload();
    await page.evaluate(async () => (await import("/js/local-library.js")).writePreference("sound", "synth"));
    const confirmed = await page.evaluate(async () => (await import("/js/local-library.js")).uploadBackup("test-token"));
    assert.equal(confirmed.id, originalSnapshot);
    assert.equal(snapshots.size, 1);
    assert.equal((await page.evaluate(async () => (await import("/js/local-library.js")).serverBackupStatus())).hasChanges, true);
    await page.evaluate(async () => (await import("/js/local-library.js")).uploadBackup("test-token"));
    assert.equal(snapshots.size, 2);
    assert.equal((await page.evaluate(async () => (await import("/js/local-library.js")).serverBackupStatus())).hasChanges, false);
    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).listServerBackups("wrong")), /401/);

    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).fetchBackup("test-token", null)));
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).legacyImportCompleted()), false);

    const archived = snapshots.get(originalSnapshot).bytes;
    const manifest = JSON.parse(archived.subarray(12, 12 + archived.readInt32LE(8)));
    assert.ok(manifest.imports.some(identity => identity.originalId && !manifest.scores.some(score => score.id === identity.originalId)));
    const archivedScore = manifest.scores[0];
    await page.evaluate(async id => (await import("/js/local-library.js")).renameScore(id, "Local conflict"), archivedScore.id);
    const preview = await page.evaluate(async ({ bytes, manifest }) =>
        (await import("/js/local-library.js")).previewBackup(Uint8Array.from(bytes), manifest), { bytes: [...archived], manifest });
    assert.equal(preview.conflicts, 1);
    await page.evaluate(async () => (await import("/js/local-library.js")).cancelRestore());
    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).restoreBackup(false, true, true)), /Preview/);
    await page.evaluate(async ({ bytes, manifest }) =>
        (await import("/js/local-library.js")).previewBackup(Uint8Array.from(bytes), manifest), { bytes: [...archived], manifest });
    await page.evaluate(async id => (await import("/js/local-library.js")).renameScore(id, "Changed during preview"), archivedScore.id);
    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).restoreBackup(false, true, true)), /changed since preview/);
    await page.evaluate(async ({ bytes, manifest }) =>
        (await import("/js/local-library.js")).previewBackup(Uint8Array.from(bytes), manifest), { bytes: [...archived], manifest });
    await assert.rejects(page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const add = IDBObjectStore.prototype.add;
        IDBObjectStore.prototype.add = function (...args) {
            if (this.name === "documents") {
                this.transaction.abort();
                throw new Error("Quota exceeded restoring document");
            }
            return add.apply(this, args);
        };
        try {
            await library.restoreBackup(false, true, true);
        } finally {
            IDBObjectStore.prototype.add = add;
        }
    }), /Quota exceeded/);
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).legacyImportCompleted()), false);
    await page.evaluate(async () => (await import("/js/local-library.js")).restoreBackup(false, true, true));
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).legacyImportCompleted()), true);
    assert.equal(await page.evaluate(async id => (await (await import("/js/local-library.js")).findScore(id)).title, archivedScore.id), "Changed during preview");
    assert.equal((await page.evaluate(async () => (await import("/js/local-library.js")).listScores(1, 100, ""))).totalCount, manifest.scores.length + 1);

    await page.evaluate(async ({ bytes, manifest }) =>
        (await import("/js/local-library.js")).previewBackup(Uint8Array.from(bytes), manifest), { bytes: [...archived], manifest });
    await second.evaluate(async () => (await import("/js/local-library.js")).writePreference("sound", "external-midi"));
    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).restoreBackup(true, false, false)), /changed since preview/);
    await page.evaluate(async () => (await import("/js/local-library.js")).restoreBackup(false, false, false));
    assert.equal(await page.evaluate(async () => (await import("/js/local-library.js")).readPreference("sound")), "external-midi");

    rejectUpload = true;
    await assert.rejects(page.evaluate(async () => (await import("/js/local-library.js")).uploadBackup("test-token")), /413/);
    rejectUpload = false;
    await page.evaluate(async () => (await import("/js/local-library.js")).writePreference("sound", "piano"));
    await page.evaluate(async () => (await import("/js/local-library.js")).uploadBackup("test-token"));
    assert.equal((await page.evaluate(async () => (await import("/js/local-library.js")).serverBackupStatus())).hasChanges, false);

    const migrationContext = await browser.newContext();
    const migration = await migrationContext.newPage();
    await migration.goto(url);
    const migrationResult = await migration.evaluate(async () => {
        const library = await import("/js/local-library.js");
        await library.storageStatus();
        localStorage.setItem("pianomapper-sight-reading-history-v1", "legacy source retained");
        const session = JSON.stringify({ sessionId: crypto.randomUUID(), completedAt: new Date().toISOString() });
        const put = IDBObjectStore.prototype.put;
        IDBObjectStore.prototype.put = function (...args) {
            if (this.name === "migrations") {
                this.transaction.abort();
                throw new Error("Interrupted migration");
            }
            return put.apply(this, args);
        };
        let rejected = false;
        try {
            await library.migrateSessions([session, session], 1);
        } catch {
            rejected = true;
        } finally {
            IDBObjectStore.prototype.put = put;
        }
        const afterFailure = JSON.parse((await library.recentSessions()).json).length;
        await library.migrateSessions([session, session], 1);
        await library.migrateSessions([JSON.stringify({ sessionId: crypto.randomUUID(), completedAt: new Date().toISOString() })], 0);
        const afterRetry = await library.recentSessions();
        return { rejected, afterFailure, count: JSON.parse(afterRetry.json).length, unreadable: afterRetry.unreadableEntries,
            source: localStorage.getItem("pianomapper-sight-reading-history-v1") };
    });
    assert.deepEqual(migrationResult, { rejected: true, afterFailure: 0, count: 1, unreadable: 1, source: "legacy source retained" });
    await assert.rejects(migration.evaluate(async () => {
        const library = await import("/js/local-library.js");
        localStorage.setItem("pianomapper-fingering-profile-v1", '{"rightMaximum":7}');
        const put = IDBObjectStore.prototype.put;
        IDBObjectStore.prototype.put = function (...args) {
            if (this.name === "migrations") {
                this.transaction.abort();
                throw new Error("Interrupted preference migration");
            }
            return put.apply(this, args);
        };
        try {
            await library.readPreference("fingering");
        } finally {
            IDBObjectStore.prototype.put = put;
        }
    }), /Interrupted preference migration/);
    assert.equal(await migration.evaluate(() => localStorage.getItem("pianomapper-fingering-profile-v1")), '{"rightMaximum":7}');
    await migration.evaluate(async () => {
        const library = await import("/js/local-library.js");
        localStorage.setItem("pianomapper-fingering-profile-v1", '{"rightMaximum":7}');
        await library.readPreference("fingering");
        await library.writePreference("fingering", '{"rightMaximum":9}');
        localStorage.setItem("pianomapper-fingering-profile-v1", '{"rightMaximum":7}');
    });
    assert.equal(await migration.evaluate(async () => (await import("/js/local-library.js")).readPreference("fingering")), '{"rightMaximum":9}');
    await migrationContext.close();

    const upgradeContext = await browser.newContext();
    const old = await upgradeContext.newPage();
    await old.goto(url);
    const previousId = await old.evaluate(async () => {
        const id = crypto.randomUUID();
        const request = indexedDB.open("pianomapper-library", 1);
        request.onupgradeneeded = () => {
            const db = request.result;
            const scores = db.createObjectStore("scores", { keyPath: "id" });
            scores.createIndex("updatedAt", ["updatedAt", "id"]);
            scores.add({ id, title: "Existing score", revision: 4, updatedAt: "2026-03-01T10:00:00Z" });
            db.createObjectStore("documents", { keyPath: "id" }).add({ id, document: "existing notation" });
            db.createObjectStore("migrations");
        };
        await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result.close());
            request.onerror = () => reject(request.error);
        });
        return id;
    });
    assert.equal((await old.evaluate(initialize)).isAvailable, true);
    const upgraded = await old.evaluate(async () => {
        const library = await import("/js/local-library.js");
        const page = await library.listScores(1, 10, "");
        return library.findScore(page.scores[0].id);
    });
    assert.equal(upgraded.id, previousId);
    assert.equal(upgraded.revision, 4);
    assert.equal(upgraded.document, "existing notation");
    await old.evaluate(async () => {
        window.heldDatabase = await new Promise((resolve, reject) => {
            const request = indexedDB.open("pianomapper-library");
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    });
    const upgrade = await upgradeContext.newPage();
    await upgrade.addInitScript(() => {
        const open = IDBFactory.prototype.open;
        IDBFactory.prototype.open = function (name, version) {
            return open.call(this, name, name === "pianomapper-library" ? version + 1 : version);
        };
    });
    await upgrade.goto(url);
    const blockedUpgrade = await upgrade.evaluate(initialize);
    assert.equal(blockedUpgrade.isAvailable, false);
    assert.match(blockedUpgrade.error, /Close other/);
    await old.evaluate(() => heldDatabase.close());
    assert.equal((await upgrade.evaluate(initialize)).isAvailable, true);
    await upgrade.close();
    await old.close();
    await upgradeContext.close();

    await page.evaluate(() => Object.defineProperty(navigator.storage, "persist", { value: async () => false }));
    assert.equal((await page.evaluate(async () => (await import("/js/local-library.js")).requestPersistence())).isAvailable, true);

    const blocked = await browser.newContext();
    const denied = await blocked.newPage();
    await denied.addInitScript(() => Object.defineProperty(globalThis, "indexedDB", {
        get() { throw new DOMException("Denied", "SecurityError"); },
    }));
    await denied.goto(url);
    assert.equal((await denied.evaluate(initialize)).isAvailable, false);
    await blocked.close();
    await page.evaluate(async () => {
        const library = await import("/js/local-library.js");
        for (let index = 0; index < 25; index++) {
            await library.saveScore({ id: crypto.randomUUID(), title: "Large test score " + index, measureCount: 1,
                createdAt: "2026-01-01T00:00:00Z", updatedAt: "2026-01-01T00:00:00Z", documentVersion: 1, document: "{}" },
                0, new Uint8Array(1024 * 1024));
        }
    });
    const cdp = await context.newCDPSession(page);
    const memory = async () => {
        const usage = await cdp.send("Runtime.getHeapUsage");
        return usage.usedSize + (usage.backingStorageSize ?? 0);
    };
    const baseline = await memory();
    let peak = baseline;
    const baselineRss = processTreeRss(process.pid);
    let peakRss = baselineRss;
    const sampler = setInterval(async () => {
        try {
            peak = Math.max(peak, await memory());
            peakRss = Math.max(peakRss, processTreeRss(process.pid));
        } catch { /* The browser may have finished the operation. */ }
    }, 10);
    const exportedBytes = await page.evaluate(async () => (await import("/js/local-library.js")).exportBackup());
    clearInterval(sampler);
    peak = Math.max(peak, await memory());
    peakRss = Math.max(peakRss, processTreeRss(process.pid));
    console.log("Synthetic large backup bytes:", exportedBytes,
        "sampled JS heap and backing storage increase bytes:", peak - baseline,
        "sampled process-tree RSS increase bytes:", peakRss - baselineRss);
    await context.close();
    console.log("Local library browser checks passed.");
} finally {
    await browser.close();
    server.close();
}
