import { readSoundSourcePreference, createSoundSourceCookie } from "./audio-preferences.js";

const databaseName = "pianomapper-library";
const databaseVersion = 2;
let opening;
let changeChannel;
const changeListeners = new Set();
const userStores = new Set(["scores", "documents", "sources", "sessions", "imports", "preferences"]);

function publishChanges() {
    for (const listener of changeListeners) {
        listener();
    }
}

export function subscribeChanges(element, receiver) {
    if (!changeChannel && typeof BroadcastChannel !== "undefined") {
        changeChannel = new BroadcastChannel("pianomapper-library-changes");
        changeChannel.onmessage = publishChanges;
    }
    let timer;
    const listener = () => {
        if (!element.open) {
            return;
        }
        clearTimeout(timer);
        timer = setTimeout(() => {
            receiver.invokeMethodAsync("LocalDataChanged").catch(() => {});
        }, 200);
    };
    changeListeners.add(listener);
    return {
        dispose() {
            changeListeners.delete(listener);
            clearTimeout(timer);
        },
    };
}


function requestResult(request) {
    return new Promise((resolve, reject) => {
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

// IndexedDB orders equal index keys by ascending primary ID. Negate the instant for newest first,
// keeping the fractional ticks that Date.parse drops from PostgreSQL and .NET timestamps.
function savedOrder(timestamp) {
    const fraction = timestamp.match(/\.(\d+)/)?.[1] ?? "";
    return [-Date.parse(timestamp), -Number(fraction.padEnd(7, "0").slice(3))];
}

function openDatabase() {
    if (!opening) {
        opening = new Promise((resolve, reject) => {
            const request = indexedDB.open(databaseName, databaseVersion);
            let blocked = false;
            request.onblocked = () => {
                blocked = true;
                reject(new Error("Close other PianoMapper tabs, then retry storage."));
            };
            request.onerror = () => reject(request.error);
            request.onupgradeneeded = event => {
                const db = request.result;
                if (event.oldVersion === 0) {
                    db.createObjectStore("scores", { keyPath: "id" });
                    db.createObjectStore("documents", { keyPath: "id" });
                    db.createObjectStore("sources", { keyPath: "id" });
                    db.createObjectStore("imports", { keyPath: "id" });
                    db.createObjectStore("sessions", { keyPath: "sessionId" }).createIndex("completedAt", ["completedAt", "sessionId"]);
                    db.createObjectStore("preferences");
                    db.createObjectStore("migrations");
                }
                if (event.oldVersion < 2) {
                    const scores = request.transaction.objectStore("scores");
                    if (event.oldVersion === 1) {
                        scores.deleteIndex("updatedAt");
                        const scan = scores.openCursor();
                        scan.onsuccess = () => {
                            const cursor = scan.result;
                            if (cursor) {
                                cursor.update({ ...cursor.value, savedOrder: savedOrder(cursor.value.updatedAt) });
                                cursor.continue();
                            }
                        };
                    }
                    scores.createIndex("updatedAt", "savedOrder");
                }
            };
            request.onsuccess = () => {
                const db = request.result;
                if (blocked) {
                    db.close();
                    return;
                }
                db.onversionchange = () => {
                    db.close();
                    opening = undefined;
                };
                resolve(db);
            };
        }).catch(error => {
            opening = undefined;
            throw error;
        });
    }
    return opening;
}

// Resolve writes only after the transaction commits. Abort if validation or any request fails.
async function transact(names, mode, action) {
    const db = await openDatabase();
    const transaction = db.transaction(names, mode);
    const complete = new Promise((resolve, reject) => {
        transaction.oncomplete = resolve;
        transaction.onabort = () => reject(transaction.error ?? new Error("Storage transaction aborted."));
    });
    const stores = Object.fromEntries(names.map(name => [name, transaction.objectStore(name)]));
    try {
        const result = await action(stores);
        await complete;
        if (mode === "readwrite" && names.some(name => userStores.has(name))) {
            try {
                publishChanges();
                changeChannel?.postMessage(null);
            } catch {
                // A notification failure cannot change the outcome of an already committed write.
            }
        }
        return result;
    } catch (error) {
        try { transaction.abort(); } catch { /* Already completed or aborted. */ }
        await complete.catch(() => {});
        throw error;
    }
}

export async function storageStatus() {
    let hasLegacyData = false;
    try {
        hasLegacyData = await transact(["migrations"], "readwrite", async ({ migrations }) => {
            let detected = await requestResult(migrations.get("legacy-profile"));
            if (detected === undefined) {
                try {
                    detected = ["pianomapper-sight-reading-history-v1", "pianomapper-panel-visibility-v1",
                        "pianomapper-fingering-profile-v1"].some(key => localStorage.getItem(key) !== null);
                } catch {
                    detected = false;
                }
                await requestResult(migrations.put(detected, "legacy-profile"));
            }
            await requestResult(migrations.put(true, "storage-checked"));
            return detected && !await requestResult(migrations.get("legacy-server-import"));
        });
    } catch (error) {
        return { isAvailable: false, error: error.message };
    }
    let estimate;
    let persistent = false;
    try {
        estimate = await navigator.storage?.estimate?.();
        persistent = await navigator.storage?.persisted?.() ?? false;
    } catch { /* The database can still be used. */ }
    return { isAvailable: true, usage: estimate?.usage, quota: estimate?.quota, isPersistent: persistent, hasLegacyData };
}

export async function dismissImportReminder() {
    await transact(["migrations"], "readwrite", ({ migrations }) => requestResult(migrations.put(false, "legacy-profile")));
}

export async function requestPersistence() {
    try {
        await navigator.storage?.persist?.();
    } catch { /* The browser may decline the request. */ }
    return storageStatus();
}

export async function listScores(page, pageSize, title) {
    return transact(["scores"], "readonly", async ({ scores }) => {
        const query = title?.trim().toLowerCase() ?? "";
        const index = scores.index("updatedAt");
        const skip = (page - 1) * pageSize;
        if (query) {
            const matches = (await requestResult(index.getAll())).filter(score => score.title.toLowerCase().includes(query));
            return { scores: matches.slice(skip, skip + pageSize), totalCount: matches.length };
        }
        const totalCount = await requestResult(index.count());
        const results = [];
        if (skip < totalCount) {
            const request = index.openCursor();
            let cursor = await requestResult(request);
            if (skip > 0) {
                cursor.advance(skip);
                cursor = await requestResult(request);
            }
            while (cursor && results.length < pageSize) {
                results.push(cursor.value);
                cursor.continue();
                cursor = await requestResult(request);
            }
        }
        return { scores: results, totalCount };
    });
}

async function findStoredScore(stores, id) {
    const summary = await requestResult(stores.scores.get(id));
    if (!summary) {
        throw new Error("The score was deleted or does not exist on this device.");
    }
    const document = await requestResult(stores.documents.get(id));
    return { ...summary, ...document };
}

export async function findScore(id) {
    return transact(["scores", "documents"], "readonly", stores => findStoredScore(stores, id));
}

async function writeScore(stores, record, revision, source) {
    const previous = await requestResult(stores.scores.get(record.id));
    if ((previous?.revision ?? 0) !== revision) {
        throw new Error("The score changed in another tab. Reopen it before saving.");
    }
    if (revision !== 0 && !previous) {
        throw new Error("The score was deleted.");
    }
    const { document, documentVersion, ...summary } = record;
    summary.createdAt = previous?.createdAt ?? record.createdAt;
    if (previous && indexedDB.cmp(savedOrder(summary.updatedAt), previous.savedOrder) > 0) {
        summary.updatedAt = previous.updatedAt;
    }
    summary.savedOrder = savedOrder(summary.updatedAt);
    summary.revision = revision + 1;
    summary.hasSource = previous?.hasSource ?? source != null;
    await requestResult(stores.scores.put(summary));
    await requestResult(stores.documents.put({ id: record.id, document, documentVersion }));
    if (!previous && source != null) {
        await requestResult(stores.sources.add({ id: record.id, content: source }));
    }
    return { ...summary, document, documentVersion };
}

export async function saveScore(record, revision, source) {
    return transact(["scores", "documents", "sources"], "readwrite", stores => writeScore(stores, record, revision, source));
}

export async function renameScore(id, title, revision) {
    return transact(["scores"], "readwrite", async ({ scores }) => {
        const score = await requestResult(scores.get(id));
        if (!score || (revision != null && score.revision !== revision)) {
            throw new Error("The score changed or was deleted. Refresh the library.");
        }
        score.title = title;
        score.revision++;
        await requestResult(scores.put(score));
        return score;
    });
}

export async function deleteScore(id, revision) {
    await transact(["scores", "documents", "sources"], "readwrite", async stores => {
        const score = await requestResult(stores.scores.get(id));
        if (!score || (revision != null && score.revision !== revision)) {
            throw new Error("The score changed or was deleted. Refresh the library.");
        }
        for (const store of Object.values(stores)) {
            await requestResult(store.delete(id));
        }
    });
}

export async function readSource(id) {
    return transact(["sources"], "readonly", async ({ sources }) =>
        (await requestResult(sources.get(id)))?.content ?? new Uint8Array());
}

export function downloadBytes(name, bytes, mediaType) {
    const url = URL.createObjectURL(new Blob([bytes], { type: mediaType }));
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = name;
    document.body.append(anchor);
    anchor.click();
    anchor.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

const historyMigration = "legacy-history-v1";

export async function readLegacyHistory() {
    return transact(["migrations"], "readonly", async ({ migrations }) => {
        const migration = await requestResult(migrations.get(historyMigration));
        if (migration != null) {
            return { isMigrated: true, isAvailable: true };
        }
        try {
            return { isMigrated: false, isAvailable: true, json: localStorage.getItem("pianomapper-sight-reading-history-v1") };
        } catch {
            return { isMigrated: false, isAvailable: false };
        }
    });
}

async function appendStoredSession(sessions, document) {
    const session = JSON.parse(document);
    const sessionId = session.sessionId.toLowerCase();
    if (!await requestResult(sessions.get(sessionId))) {
        await requestResult(sessions.add({ sessionId, completedAt: Date.parse(session.completedAt), document }));
    }
}

export async function migrateSessions(documents, unreadableEntries) {
    await transact(["sessions", "migrations"], "readwrite", async ({ sessions, migrations }) => {
        if (await requestResult(migrations.get(historyMigration)) != null) {
            return;
        }
        for (const document of documents) {
            await appendStoredSession(sessions, document);
        }
        await requestResult(migrations.put({ unreadableEntries }, historyMigration));
    });
}

export async function appendSession(document) {
    await transact(["sessions"], "readwrite", ({ sessions }) => appendStoredSession(sessions, document));
}

export async function recentSessions() {
    return transact(["sessions", "migrations"], "readonly", async ({ sessions, migrations }) => {
        const documents = [];
        await new Promise((resolve, reject) => {
            const request = sessions.index("completedAt").openCursor(null, "prev");
            request.onerror = () => reject(request.error);
            request.onsuccess = () => {
                const cursor = request.result;
                if (!cursor || documents.length === 100) {
                    resolve();
                    return;
                }
                documents.push(cursor.value.document);
                cursor.continue();
            };
        });
        const migration = await requestResult(migrations.get(historyMigration));
        return { json: "[" + documents.join(",") + "]", unreadableEntries: migration?.unreadableEntries ?? 0 };
    });
}

export async function clearSessions() {
    await transact(["sessions", "migrations"], "readwrite", async ({ sessions, migrations }) => {
        await requestResult(sessions.clear());
        await requestResult(migrations.put({ unreadableEntries: 0 }, historyMigration));
    });
}

const panelMirror = "pianomapper-panel-visibility-v1";
const fingeringLegacy = "pianomapper-fingering-profile-v1";

function legacyPreference(key) {
    switch (key) {
        case "panels": return localStorage.getItem(panelMirror);
        case "fingering": return localStorage.getItem(fingeringLegacy);
        case "sound": return readSoundSourcePreference(document.cookie);
        default: throw new Error("Unknown preference.");
    }
}

function refreshPreferenceMirror(key, value) {
    try {
        if (key === "panels") {
            if (value != null) {
                localStorage.setItem(panelMirror, value);
            }
        } else if (key === "sound" && value != null) {
            document.cookie = createSoundSourceCookie(value);
        }
    } catch { /* IndexedDB is authoritative when a mirror is unavailable. */ }
}

export async function readPreference(key) {
    const value = await transact(["preferences", "migrations"], "readwrite", async ({ preferences, migrations }) => {
        const marker = "preference-" + key;
        let stored = await requestResult(preferences.get(key));
        if (!await requestResult(migrations.get(marker))) {
            if (stored === undefined) {
                stored = legacyPreference(key);
                if (stored != null && key !== "sound") {
                    try {
                        const parsed = JSON.parse(stored);
                        if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
                            stored = null;
                        }
                    } catch {
                        stored = null;
                    }
                }
                if (stored != null) {
                    await requestResult(preferences.put(stored, key));
                }
            }
            await requestResult(migrations.put(true, marker));
        }
        return stored ?? null;
    });
    refreshPreferenceMirror(key, value);
    if (key === "fingering") {
        try {
            if (localStorage.getItem(fingeringLegacy) === value) {
                localStorage.removeItem(fingeringLegacy);
            }
        } catch { /* Preserve the legacy value if it cannot be removed. */ }
    }
    return value;
}

export async function writePreference(key, value) {
    await transact(["preferences", "migrations"], "readwrite", async ({ preferences, migrations }) => {
        await requestResult(preferences.put(value, key));
        await requestResult(migrations.put(true, "preference-" + key));
    });
    refreshPreferenceMirror(key, value);
}

export async function saveReceivedVersion(received, record, source) {
    return transact(["scores", "documents", "sources", "imports"], "readwrite", async stores => {
        let identity = await requestResult(stores.imports.get(received.importId));
        const key = received.isImproved ? "improvedId" : "originalId";
        if (identity?.[key] || (identity && !identity.isPending)) {
            throw new Error("This import was already saved or deleted. Refresh the library.");
        }
        identity ??= { id: received.importId, originalId: null, improvedId: null, isPending: true };
        const saved = await writeScore(stores, record, 0, source);
        identity[key] = record.id;
        await requestResult(stores.imports.put(identity));
        return saved;
    });
}

export async function saveImport(id, original, originalSource, improved, improvedSource) {
    return transact(["scores", "documents", "sources", "imports"], "readwrite", async stores => {
        let identity = await requestResult(stores.imports.get(id));
        if (!identity || identity.isPending) {
            identity ??= { id, originalId: null, improvedId: null };
            for (const [key, record, source] of [
                ["originalId", original, originalSource], ["improvedId", improved, improvedSource],
            ]) {
                if (record && !identity[key]) {
                    if (!await requestResult(stores.scores.get(record.id))) {
                        await writeScore(stores, record, 0, source);
                    }
                    identity[key] = record.id;
                }
            }
            identity.isPending = false;
            await requestResult(stores.imports.put(identity));
        }

        async function existing(scoreId) {
            return scoreId && await requestResult(stores.scores.get(scoreId))
                ? findStoredScore(stores, scoreId)
                : null;
        }

        return { original: await existing(identity.originalId), improved: await existing(identity.improvedId) };
    });
}

const backupStores = ["scores", "documents", "sessions", "imports", "preferences", "sources"];
const maximumBackupBytes = 128 * 1024 * 1024;
let pendingRestore;

async function captureSnapshot() {
    return transact(backupStores, "readonly", async stores => {
        const [scores, documents, sessions, imports, keys, values, sources] = await Promise.all([
            requestResult(stores.scores.getAll()), requestResult(stores.documents.getAll()),
            requestResult(stores.sessions.getAll()), requestResult(stores.imports.getAll()),
            requestResult(stores.preferences.getAllKeys()), requestResult(stores.preferences.getAll()),
            requestResult(stores.sources.getAll()),
        ]);
        const docs = new Map(documents.map(document => [document.id, document]));
        const manifest = {
            version: 1,
            scores: scores.map(({ savedOrder, ...score }) => ({ ...score, ...docs.get(score.id) })),
            sessions, imports,
            preferences: Object.fromEntries(keys.map((key, index) => [key, values[index]])),
            sources: sources.map(source => ({ id: source.id, size: source.content.byteLength })),
        };
        return { manifest, sources };
    });
}

async function makeBackup() {
    const { manifest, sources } = await captureSnapshot();
    manifest.counts = {
        scores: manifest.scores.length, sessions: manifest.sessions.length, imports: manifest.imports.length,
        preferences: Object.keys(manifest.preferences).length, sources: manifest.sources.length,
    };
    for (let index = 0; index < sources.length; index++) {
        manifest.sources[index].sha256 = await hashBytes(sources[index].content);
    }
    const json = new TextEncoder().encode(JSON.stringify(manifest));
    const header = new Uint8Array(12);
    header.set(new TextEncoder().encode("PMBACKUP"));
    new DataView(header.buffer).setInt32(8, json.length, true);
    const blob = new Blob([header, json, ...sources.map(source => source.content)], { type: "application/octet-stream" });
    if (blob.size > maximumBackupBytes) {
        throw new Error("The backup exceeds the 128 MiB limit.");
    }
    return blob;
}

function downloadBlob(name, blob) {
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = name;
    document.body.append(anchor);
    anchor.click();
    anchor.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export async function exportBackup() {
    const blob = await makeBackup();
    downloadBlob("PianoMapper-" + new Date().toISOString().slice(0, 10) + ".pmb", blob);
    return blob.size;
}

function unpackBackup(bytes, manifest) {
    const length = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getInt32(8, true);
    let offset = 12 + length;
    const sources = new Map();
    for (const source of manifest.sources) {
        sources.set(source.id, bytes.slice(offset, offset + source.size));
        offset += source.size;
    }
    return { manifest, sources };
}

function canonical(value) {
    if (Array.isArray(value)) {
        return value.map(canonical);
    }
    if (value !== null && typeof value === "object") {
        return Object.fromEntries(Object.keys(value).sort().map(key => [key, canonical(value[key])]));
    }
    return value;
}

function equalDocument(left, right) {
    return JSON.stringify(canonical(JSON.parse(left))) === JSON.stringify(canonical(JSON.parse(right)));
}

function equalBytes(left, right) {
    return (!left && !right) || (left && right && left.length === right.length && left.every((value, index) => value === right[index]));
}

async function compareBackup(stores, backup) {
    const result = { additions: 0, identical: 0, conflicts: 0, scoreConflicts: [], preferences: Object.keys(backup.manifest.preferences).length };
    const changes = [];
    for (const score of backup.manifest.scores) {
        const local = await requestResult(stores.scores.get(score.id));
        let state = "additions";
        if (local) {
            const document = await requestResult(stores.documents.get(score.id));
            const source = await requestResult(stores.sources.get(score.id));
            state = local.title === score.title && local.measureCount === score.measureCount &&
                indexedDB.cmp(savedOrder(local.createdAt), savedOrder(score.createdAt)) === 0 &&
                indexedDB.cmp(local.savedOrder, savedOrder(score.updatedAt)) === 0 &&
                document.documentVersion === score.documentVersion && equalDocument(document.document, score.document) &&
                equalBytes(source?.content, backup.sources.get(score.id)) ? "identical" : "conflicts";
        }
        if (state === "conflicts") {
            result.scoreConflicts.push(score.title);
        }
        result[state]++;
        changes.push({ store: "scores", id: score.id, state, revision: local?.revision ?? 0 });
    }
    for (const [store, records, key] of [["sessions", backup.manifest.sessions, "sessionId"], ["imports", backup.manifest.imports, "id"]]) {
        for (const record of records) {
            const local = await requestResult(stores[store].get(record[key]));
            const state = !local ? "additions" : (store === "sessions"
                ? equalDocument(local.document, record.document)
                : local.originalId === record.originalId && local.improvedId === record.improvedId && !!local.isPending === !!record.isPending) ? "identical" : "conflicts";
            result[state]++;
            changes.push({ store, id: record[key], state });
        }
    }
    const preferences = await Promise.all(Object.keys(backup.manifest.preferences)
        .map(key => requestResult(stores.preferences.get(key))));
    return { result, changes, preferences };
}

// Called only after the shared .NET reader has validated the complete archive.
export async function previewBackup(bytes, manifest) {
    const backup = unpackBackup(bytes, manifest);
    const comparison = await transact(backupStores, "readonly", stores => compareBackup(stores, backup));
    pendingRestore = { backup, changes: comparison.changes, preferences: comparison.preferences };
    return comparison.result;
}

export function cancelRestore() {
    pendingRestore = undefined;
}

export async function restoreBackup(applyPreferences, copyConflicts, legacyImport) {
    if (!pendingRestore) {
        throw new Error("Preview a backup first.");
    }
    const { backup, changes, preferences } = pendingRestore;
    await transact([...backupStores, "migrations"], "readwrite", async stores => {
        const current = await compareBackup(stores, backup);
        if (JSON.stringify(current.changes) !== JSON.stringify(changes) ||
            (applyPreferences && current.preferences.some((value, index) => value !== preferences[index]))) {
            throw new Error("The library changed since preview. Preview the backup again.");
        }
        for (const change of changes) {
            if (change.store === "scores" && (change.state === "additions" || (copyConflicts && change.state === "conflicts"))) {
                const score = backup.manifest.scores.find(record => record.id === change.id);
                const id = change.state === "conflicts" ? crypto.randomUUID() : score.id;
                const { document, documentVersion, ...summary } = score;
                await requestResult(stores.scores.add({ ...summary, id, savedOrder: savedOrder(summary.updatedAt) }));
                await requestResult(stores.documents.add({ id, document, documentVersion }));
                if (score.hasSource) {
                    await requestResult(stores.sources.add({ id, content: backup.sources.get(score.id) }));
                }
            } else if (change.state === "additions" && change.store !== "scores") {
                const records = backup.manifest[change.store];
                const key = change.store === "sessions" ? "sessionId" : "id";
                await requestResult(stores[change.store].add(records.find(record => record[key] === change.id)));
            }
        }
        if (applyPreferences) {
            for (const [key, value] of Object.entries(backup.manifest.preferences)) {
                await requestResult(stores.preferences.put(value, key));
                await requestResult(stores.migrations.put(true, "preference-" + key));
            }
        }
        if (legacyImport) {
            await requestResult(stores.migrations.put(true, "legacy-server-import"));
        }
    });
    if (applyPreferences) {
        for (const [key, value] of Object.entries(backup.manifest.preferences)) {
            refreshPreferenceMirror(key, value);
        }
    }
    pendingRestore = undefined;
}

async function recoveryRequest(path, token, options = {}) {
    const response = await fetch(new URL("api/recovery/" + path, document.baseURI), {
        ...options,
        headers: { ...options.headers, Authorization: "Bearer " + token },
        cache: "no-store",
        redirect: "error",
    });
    if (!response.ok) {
        const detail = [400, 409, 422].includes(response.status) ? (await response.text()).slice(0, 1000) : "";
        const error = new Error("Recovery server returned HTTP " + response.status + "." + (detail ? " " + detail : ""));
        error.status = response.status;
        throw error;
    }
    return response;
}

async function hashBytes(bytes) {
    return Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes)),
        byte => byte.toString(16).padStart(2, "0")).join("");
}

async function digest(blob) {
    return hashBytes(await blob.arrayBuffer());
}

export async function uploadBackup(token) {
    const pendingKey = "pending-server-backup";
    let uploaded = await transact(["migrations"], "readonly", ({ migrations }) =>
        requestResult(migrations.get(pendingKey)));
    if (!uploaded) {
        const blob = await makeBackup();
        const proposed = { id: crypto.randomUUID(), blob, hash: await digest(blob) };
        uploaded = await transact(["migrations"], "readwrite", async ({ migrations }) => {
            const existing = await requestResult(migrations.get(pendingKey));
            if (existing) {
                return existing;
            }
            await requestResult(migrations.put(proposed, pendingKey));
            return proposed;
        });
    }
    async function clearPending(migrations) {
        const pending = await requestResult(migrations.get(pendingKey));
        if (pending?.id === uploaded.id) {
            await requestResult(migrations.delete(pendingKey));
        }
    }

    let snapshot;
    try {
        const response = await recoveryRequest("snapshots/" + uploaded.id, token, {
            method: "PUT", body: uploaded.blob, headers: { "Content-Type": "application/octet-stream" },
        });
        snapshot = await response.json();
    } catch (error) {
        // Keep the exact bytes for an uncertain outcome. A rejected payload needs a fresh snapshot.
        if ([400, 409, 413, 422].includes(error.status)) {
            await transact(["migrations"], "readwrite", ({ migrations }) => clearPending(migrations));
        }
        throw error;
    }
    await transact(["migrations"], "readwrite", async ({ migrations }) => {
        const last = await requestResult(migrations.get("last-server-backup"));
        if (!last || Date.parse(snapshot.createdAt) >= Date.parse(last.snapshot.createdAt)) {
            await requestResult(migrations.put({ snapshot, hash: uploaded.hash }, "last-server-backup"));
        }
        await clearPending(migrations);
    });
    return snapshot;
}

export async function serverBackupStatus() {
    const { last, pending } = await transact(["migrations"], "readonly", async ({ migrations }) => ({
        last: await requestResult(migrations.get("last-server-backup")),
        pending: !!await requestResult(migrations.get("pending-server-backup")),
    }));
    if (!last) {
        return { hasChanges: true, hasPending: pending };
    }
    return { snapshot: last.snapshot, hasChanges: await digest(await makeBackup()) !== last.hash, hasPending: pending };
}

export async function listServerBackups(token) {
    return (await recoveryRequest("snapshots", token)).json();
}

export async function fetchBackup(token, id) {
    const response = await recoveryRequest(id ? "snapshots/" + id : "legacy", token);
    if (Number(response.headers.get("Content-Length")) > maximumBackupBytes) {
        throw new Error("The backup exceeds the 128 MiB limit.");
    }
    const reader = response.body.getReader();
    const chunks = [];
    let length = 0;
    try {
        while (true) {
            const { done, value } = await reader.read();
            if (done) {
                break;
            }
            length += value.byteLength;
            if (length > maximumBackupBytes) {
                throw new Error("The backup exceeds the 128 MiB limit.");
            }
            chunks.push(value);
        }
    } finally {
        await reader.cancel();
    }
    const bytes = new Uint8Array(length);
    let offset = 0;
    for (const chunk of chunks) {
        bytes.set(chunk, offset);
        offset += chunk.byteLength;
    }
    return bytes;
}

export async function legacyImportCompleted() {
    return transact(["migrations"], "readonly", async ({ migrations }) =>
        !!await requestResult(migrations.get("legacy-server-import")));
}
