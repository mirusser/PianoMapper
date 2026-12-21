# Offline-first PianoMapper

**21 December 2026 · Implementation complete · Release verification pending**

## Goal

After one completed online setup, a learner can close the browser, disconnect, reopen PianoMapper, import MusicXML, edit and save a piece, practise with sound, and find the piece and progress on the next offline launch. Ordinary use must work with the entire server stopped.

Keep the Blazor WebAssembly PWA. Use IndexedDB for the learner's data, Cache Storage for the published application and sounds, and PostgreSQL for optional backup and recovery. Keep image and PDF recognition, the alternate recognizer and opt-in AI review on the server. Support the same core workflow on Linux, Windows, macOS, Android and iOS.

## Decisions for review

| Decision | Proposed behavior |
|---|---|
| Local ownership | Each browser profile at a given site has its own library. Initialize it automatically. No account, database installation, server lookup or upload is required to practise. |
| Existing data | Migrate the current browser's history and preferences once. Offer **Import existing server data** for the shared PostgreSQL collection. Explain what will be copied before importing. Leave the old rows intact. |
| Backup | Offer **Export backup** and **Restore backup** offline. On a configured private host, also offer **Back up to server** and restore from a dated snapshot. Server backups are manual and opt-in in this release. |
| Deletion | **Delete score** and **Clear history** affect this device only. Explain that existing backup files, server snapshots and legacy server records remain. Reconnecting cannot bring them back. |
| Online tools | Only a learner action may submit sheet music for recognition or review. Once received and saved, the result works offline. Retain the current server's AI import records for safe retries. |
| Deferred | Automatic bidirectional sync, accounts, native clients and moving recognition into the browser. Snapshot restore can transfer data between devices. It does not keep devices synchronized. |

## Baseline before implementation

- [The published worker](../../PianoMapper.Web/wwwroot/service-worker.published.js) caches application assets and MP3s in one install operation. The development worker is inert. The source contains 120 samples totaling about 20.5 MiB. [Startup](../../PianoMapper.Web/wwwroot/index.html) registers the worker without telling the learner when installation finishes.
- [SavedScoreLibrary](../../PianoMapper.Web/Components/SavedScoreLibrary.razor) calls [SavedScoreClient](../../PianoMapper.Web/Scores/SavedScoreClient.cs) on initialization and for every mutation. Download links also go to the server. The library listing only contains summaries.
- [ProgressStore](../../PianoMapper.Web/Practice/ProgressStore.cs) reconciles browser history with the server and writes to both. [SightReadingHistory](../../PianoMapper.Core/Practice/SightReadingHistory.cs) and the [progress list route](../http-api.md) each cap reads at 100. PostgreSQL retains older sessions. All clients currently share one learner.
- [ScoreFileImporter](../../PianoMapper.Web/Importing/ScoreFileImporter.cs) already reads MusicXML locally. The AI response includes normalized source bytes for each returned version. The browser currently retains parsed music and server IDs. [AI import](../../PianoMapper.Server/Omr/AiScoreImageImportService.cs) uses PostgreSQL to make retries safe.
- [The standalone deployment](../make.md#publishing-by-hand) can serve static HTTPS files without a backend. The hosted app still requires a configured database connection string. A database outage must leave local use unaffected.

## Local data and recovery

| IndexedDB data | Identity and rules |
|---|---|
| Score documents and summaries | Key by score ID. Index saved time for paging. Search titles without reading the full notation or audio. Commit the summary, document and edit revision together. |
| Source files and AI imports | Key source bytes by score ID and the relationship between versions by import ID. Deleting a version removes its source. Retain the import identity so a retry cannot recreate it. |
| Exercise history | Key by session ID. Index completion time. Keep all records until the learner clears them. |
| Preferences and migration state | Use named keys. Track completed migrations separately from user preferences so a restore cannot rerun an old migration. |

Use separate versions for the IndexedDB schema, score and session documents, and backup format. A service worker update must never erase the local library. A snapshot contains the learner's records, including import relationships, and excludes device-specific migration state.

## Implementation checklist

Work in dependency order. Each checkbox includes its acceptance conditions and verification. Keep the existing deployment serving learners until file recovery and legacy import have passed. Use disposable profiles and databases for rehearsals.

### Phase 1 — Open the app and retain work locally

- [x] **1. Initialize storage automatically on first use.** Start in `PianoMapper.Web/Program.cs`, `Pages/Piano.razor` and a small IndexedDB module under `wwwroot/js`. Open one versioned database per origin. Share that operation among the page, library and progress readers. Keep the first staff render and audio controls responsive. Show storage availability, estimated usage where supported and a persistent-storage request. A declined request permits ordinary storage. A failed write must never produce a saved confirmation.
  - **Verify** in a browser with a new profile, a second open tab, a blocked upgrade and denied storage. Check a committed write across reload. With storage blocked, allow in-memory practice, explain the limitation and offer retry. Never reset a database to resolve an upgrade error.

- [x] **2. Save and reopen a complete MusicXML score.** Depends on 1. Share the existing [versioned score document format](../../PianoMapper.Core/Scores/ScoreDocumentSerializer.cs) through `PianoMapper.Core` and keep existing PostgreSQL documents readable. Connect Save, list and open in `SavedScoreLibrary` to IndexedDB. Use stable client-generated GUIDs for new pieces. Preserve imported IDs. Save the title, timestamps, document version and complete music together. Keep `ScoreTiming.GetScoreToSave` and the open score's identity.
  - **Verify** with `ScoreDocumentSerializerTests`, `SavedScoreLibraryTests` and a published browser run. With `/api/scores` blocked, import, edit fingering, save, close and reopen. Compare notes, repeats, endings, meter and fingering. Fail the write and verify the previous record survives.

- [x] **3. Finish the local library and downloads.** Depends on 2. Implement search, paging, save changes, rename and delete. Retain newest-first ordering with an ID tie-breaker, rename without changing the saved time, and the existing behavior when deleting an open piece. Detect stale edits from another tab using a record revision. Keep immutable source bytes separate from edits. For **Download .mxl**, serve the stored source when present and otherwise write the saved score with [MusicXmlScoreWriter](../../PianoMapper.Core/Music/MusicXmlScoreWriter.cs). Preserve filename handling.
  - **Verify** two pages of results, duplicate titles, rename followed by save, last-page deletion, cancelled deletion and a stale save. Read exported music back with `MusicXmlScoreReader`. Compare a source download byte for byte after editing. Confirm no score HTTP traffic.

**Checkpoint A** — In a published standalone build, disconnect and reopen a saved, edited score. It must play, support practice and download without the original file or any server.

### Phase 2 — Preserve learning history, settings and recognized scores

- [x] **4. Keep every completed session locally.** Depends on 1. Replace the active `ProgressStore` reconciliation path with local append, recent read and clear operations. Store one summary per `SessionId`, indexed by completion time. Keep the newest 100 in `ProgressViews` for the existing mastery and recommendation behavior. Use `SightReadingSessionSerializer` for legacy IDs. Migrate `pianomapper-sight-reading-history-v1` once, with a completion marker committed alongside the records. Report unreadable entries and preserve their source for recovery. Update progress messages and the clear confirmation.
  - **Verify** the updated `ProgressStoreTests` and browser migration with older summaries, duplicates, interrupted import, malformed entries and 125 completed exercises. All valid sessions remain exportable. The current view uses 100. Clearing, reloading and reconnecting leaves history empty. No automatic upload, merge or remote delete occurs.

- [x] **5. Restore preferences before they affect practice.** Depends on 1. Import panel visibility, the fingering reach profile and sound preference from `BrowserPanelVisibilityStore`, `fingering-profile.js` and `audio-preferences.js`. Store them in IndexedDB. Preserve the synchronous panel choice before first render with a small local mirror if needed. Refresh that mirror on restore. Keep the existing fallback when the chosen audio device is unavailable.
  - **Verify** existing and new profiles, interrupted migration and restart after changing each preference. Hidden panels must stay hidden on first paint. Do not copy stale settings over newer ones. Clear a legacy key only after its replacement is committed and verified.

- [x] **6. Save results of server recognition locally.** Depends on 3. Keep local MusicXML selection available regardless of connectivity. Move the AI capability check off the startup path and allow retry from the import controls. Explain unavailable online tools without blocking practice. Preserve the normal Save action for ordinary conversions. For AI review, retain the returned source bytes in `AiScoreImportResult` and save the Original and any AI-improved version together. Make `AiScoreImportFlow.OpenOriginalAsync` read locally. Keep warnings, manual fixes, opt-in and retry semantics. Never queue uploaded images or PDFs for later transmission.
  - **Verify** with `ScoreFileImporterTests`, `AiScoreImportFlowTests` and simulated endpoint responses. Cover original only, improved pair, partial review, timeout, `PreviouslyDeleted` and `PersistenceFailed`. Retry the same import without duplicating, overwriting local edits or reviving a deleted version. Keep a returned unsaved original available for local saving. If the local transaction fails, allow saving the received result again without paying for another review.

**Checkpoint B** — Start with legacy browser data. Verify migrated progress and settings, save a recognized pair, stop the server and reopen both versions. Clear local history and reconnect. Verify that only an explicit recovery action can restore old sessions.

### Phase 3 — Make offline readiness visible and reliable

- [x] **7. Show accurate first-download progress.** Depends on 1. Update `index.html` and `service-worker.published.js`. Report separate states for database initialization, required application assets and piano sounds. Count completed manifest entries, including all velocity layers, imported JavaScript modules and manifest icons. Check the installed cache on subsequent visits so a page that missed worker messages still reports accurately. Show **Ready offline** only after a usable installation and a successful database check. Report failures with retry. Show persistence and backup status separately.
  - **Verify** a slow first visit, interruption midway through the sounds, insufficient quota, failed integrity check, completion before the page subscribes and a warm reopen. Do not infer completion from page load or [worker activation alone](https://developer.mozilla.org/en-US/docs/Web/API/ServiceWorkerContainer/ready). Keep the existing synthesized sound available while samples are incomplete.

- [x] **8. Protect practice and saved data during updates.** Depends on 3–7. Serve cached application navigations and versioned static assets only. Bypass API requests, downloads from the server and non-GET traffic. Stage new assets while the current version runs. Activate the complete update between sessions after open tabs release it. Keep the last working cache through failed installation. Clean up obsolete application caches only. Handle IndexedDB upgrades separately and close outdated connections on version changes.
  - **Verify** two sequential published versions with a score and history in place. Interrupt the update during playback, reopen offline on the prior version, then complete the update with two tabs open. Check that the library, sessions and preferences survive. Confirm that failed API requests never return cached HTML.

**Checkpoint C** — From a clean browser profile, wait for **Ready offline**, close every tab, disable the network and reopen from the saved URL or installed app. Import a new MusicXML file, edit fingering, save and export. Exercise the piano, multiple sample velocities, metronome, note reading, scales, chords, playback and grading. Restart offline a second time and check the new data. The network trace must show no score, progress, backup or recognition requests during this workflow.

### Phase 4 — Recover a library without a server

- [x] **9. Export a complete portable backup.** Depends on 3–6. Capture a consistent read of all committed user records. Use a versioned archive with a manifest, counts, score documents, original source files, session summaries, preferences and import identities needed for safe retries. Keep cache files, credentials, raw images and PDFs out. Make clear that unsaved work is excluded. Use binary transfers for source files and measure peak memory on a representative large library.
  - **Verify** a file export while offline with duplicate titles, edited AI versions, a deleted counterpart and more than 100 sessions. Compare IDs, versions, timestamps, counts and source bytes against the database. Test a concurrent edit and confirm a consistent snapshot.

- [x] **10. Preview and restore a backup safely.** Depends on 9. Use one reader for file restore, legacy imports and server recovery. Validate archive structure, record versions, sizes, IDs and source associations before committing. Preview additions, identical records and conflicts. Add missing records and skip exact matches. Keep local changes on conflict and report them. Let the learner recover a conflicting score as a separate copy with a fresh ID and its own source. Apply backed-up preferences only by explicit choice. Recheck conflicting writes at commit and refresh open views. A clean profile must recover the full snapshot.
  - **Verify** restore into empty and populated profiles, repeated restore, cancelled preview, conflicting edits, corrupt or future-version data, oversized input and quota failure. Confirm all-or-nothing changes and no silent overwrite. Read back the restored library, sessions and settings after restart.

**Checkpoint D** — Export offline, restore into a separate blank profile and compare all records and files. Repeat the restore to prove it is safe to retry. Keep the source profile untouched.

### Phase 5 — Bring over existing PostgreSQL data and offer server backups

- [x] **11. Provide protected recovery access and a complete legacy export.** Depends on 9. Add a private, explicitly configured recovery route group to `PianoMapper.Server`. Require owner authorization for the whole group. Leave it disabled when unconfigured. For the current single-learner host, propose an operator-supplied access token entered for the operation over HTTPS. Keep it out of bundles, URLs, logs and backups. Read scores, artifacts, import relationships and all sessions for the current learner in one consistent database snapshot. Produce the archive from 9. Avoid the 100-session list limit and timestamp-based change detection, which misses renames and deletions.
  - **Verify** with Testcontainers, seeded pre-upgrade rows, a concurrent rename, multiple library pages, 125 sessions and an AI pair with edits. Ensure unauthorized calls reveal no data, every expected record is accounted for and the legacy tables are unchanged. Report unsupported records without silently dropping them.

- [x] **12. Offer existing users a one-time import.** Depends on 10–11. Place **Import existing server data** in storage settings and surface it to upgrading users. Describe the shared collection before access. Reuse the restore preview and preserve server IDs, titles, dates, source bytes and current edited documents. Keep pieces with the same title distinct. Record completion only on commit. Allow dismissal, retry and later explicit reimport. Never make this a startup dependency.
  - **Verify** with overlapping browser and server history, an interrupted download, an offline first launch after upgrading, server outage and repeated import. Check that no existing server data is deleted and subsequent local changes stay local.

- [x] **13. Save and retrieve dated PostgreSQL snapshots.** Depends on 11. Append a migration through `SchemaSteps` for immutable backup records with snapshot ID, creation time, archive version, size and payload. Add authorized create, list and retrieve operations. A retry of the same snapshot must be idempotent. Reject reuse of an ID for different content. Use a bounded backup-specific request limit, preserving the existing 10 MiB image limit in [Program.cs](../../PianoMapper.Server/Program.cs). Do not prune snapshots automatically in this release.
  - **Verify** migration from the current schema, repeated startup, simultaneous retries, interrupted writes, a backup larger than 10 MiB, configured size rejection and database recovery after an outage. Confirm prior snapshots stay readable and no other endpoint's upload limit changes. See [Kestrel request limits](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/options).

- [x] **14. Connect backup and recovery controls.** Depends on 10, 12 and 13. Reuse the exact file archive for server backup. Show the timestamp of the last server-confirmed snapshot and indicate later local changes. List dated snapshots for restore through the same preview. Separate local-save success from backup failure. Offer retry and file export on failure. Keep static hosting fully usable without server configuration.
  - **Verify** response loss after a committed upload, a changed local record during upload, invalid authorization, stopped PostgreSQL, restored connectivity and recovery from an earlier snapshot into a blank profile. No automatic uploads or restores occur on reconnect.

**Checkpoint E** — Rehearse the full transition using a disposable copy of the pre-upgrade schema. Compare source and destination counts, open a previously edited piece offline, practise, reconnect to back up, recover into another browser and confirm the old PostgreSQL library still opens with the previous client.

### Phase 6 — Release and document

- [ ] **15. Verify both published deployments and update guidance.** Depends on 8 and 14. Update `README.md`, `CONTEXT.md`, the user guide, HTTP and deployment guidance, AI review notes and [browser test matrix](../browser-test-matrix.md). Explain the change from automatic progress sync, first download, local deletion, backup ownership, restoring and offline limits. Record browser versions, results, download sizes and any unverified platforms. Keep tested and pending results distinct.
  - **Verify** the commands below and checkpoints C–E. Cover current desktop browsers on Linux, Windows and macOS and touch workflows on Android and iOS. Check visible status, file selection, download, audio activation, touch chords, narrow screens and reopening after closing the app. Include a physical MIDI smoke test on a supported setup.

## Verification commands for implementation

Run focused tests during each slice, then the following checks before release. Docker is needed for the PostgreSQL suite. Use fixtures and simulated AI responses. Leave paid live evaluation disabled.

```bash
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "Category!=Integration&Category!=LiveApi"
rtk node --test PianoMapper.Tests/JavaScript/*.test.mjs
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "Category=Integration&Category!=LiveApi"
rtk dotnet build PianoMapper.slnx --configuration Release
rtk dotnet publish PianoMapper.Web/PianoMapper.Web.csproj --configuration Release
rtk dotnet publish PianoMapper.Server/PianoMapper.Server.csproj --configuration Release
```

Serve published output over HTTPS. Include `rtk make run-release` for the hosted AOT path on its supported build machine with disposable configuration. Use real browser storage and worker lifecycle checks alongside .NET and JavaScript tests. The ordinary `make` development worker cannot establish offline readiness.

## Implementation verification — 21 December 2026

IndexedDB schema 2 upgrades existing score summaries in place so paging uses the saved-time index and preserves sub-millisecond ordering. The version-1 portable archive requires record counts, versioned score and session documents, and SHA-256 integrity checks for source bytes. Uncompressed MusicXML sources retain their original bytes and download as `.musicxml`. Compressed sources and generated score exports use `.mxl`. The 128 MiB archive limit and separately configured recovery access token follow the proposed defaults.

- **Checkpoint A:** Linux Chromium 153, HTTPS standalone and hosted AOT. Imported MusicXML with the network disabled, regenerated fingerings, saved, closed and reopened the score, played sample velocities, paged and deleted scores, and downloaded the original source byte for byte. The published test now accepts the regeneration prompt and compares the saved notation before and after the edit. After the AOT host stopped, Chromium restarted offline, imported and saved MusicXML, then restarted again and opened the saved score. Linux Firefox 162.0.1 also restarted twice with the standalone HTTPS process stopped, saved an edited score, played it and downloaded the original source and a backup.
- **Checkpoint B:** Migrated 125 current and three older browser sessions, deduplicated and reported the unreadable entry; progress still displayed the newest 100. Real browser storage tests exercised interrupted migrations, storage denial and retry, blocked upgrades, schema 1 to 2 migration, stale saves and preferences before audio activation. Simulated AI review returned both versions in a published browser; a failed local transaction was retried offline with one recognition request, and both versions survived restart. Cleared sessions stayed empty after reconnecting.
- **Checkpoint C:** Both published deployments reached **Ready offline** with 87 application entries and all 120 piano samples. The worker lifecycle test injected Cache Storage, quota and integrity failures, checked warm cache readiness, and exercised failed and successful updates with two open tabs. Interrupting an AOT update during playback left the prior published version usable offline. The new build activated after both tabs closed and preserved the score, session and preferences. Offline tests recorded no score, progress or recognition HTTP traffic in ordinary use. Chromium touch emulation exercised a two-finger chord, sample audio, MusicXML and playback. Desktop checks also ran the metronome, completed a graded recommended note-reading exercise and started guided scale and chord exercises.
- **Checkpoint D:** Exported offline and restored in a fresh offline profile, then restored the same archive again. The archive included all 128 migrated sessions and the edited score. Browser checks exercised conflict copies, cancellation, concurrent score and preference changes, quota failure and rollback. .NET tests rejected missing counts, corrupted source bytes, future versions and oversized archives. A synthetic large library produced a 26,228,351-byte archive. Sampled Chromium JS heap plus backing storage increased 34,404 bytes. Aggregate browser and driver process-tree RSS increased 77,877,248 bytes, including shared pages.
- **Checkpoint E:** Rehearsed against a disposable PostgreSQL schema at version 3 with an edited legacy score, a source file, an import identity with a deleted counterpart and 125 sessions. Recovery applied migration 4, imported all records, reopened the score offline, created a snapshot and restored to a fresh offline profile. A repeated legacy import preserved a local rename. Legacy rows remained intact. The recovery route returned 503 when PostgreSQL was paused and 200 after recovery, with the snapshot intact. Concurrent snapshot retries, a backup over 10 MiB, configured size rejection, simulated committed-upload response loss across restart and later local changes passed.

| Check | Result |
|---|---|
| .NET non-integration, non-live suite | 4,726 passed |
| JavaScript suite | 352 passed |
| PostgreSQL integration suite | 171 passed. The endpoint fixture now matches the recognition accuracy checks for Mozart measures 3 and 23. |
| Release solution build | Passed with 13 existing analyzer warnings in test code |
| Standalone and hosted Release publish | Passed |
| Hosted `make run-release` (AOT, disposable configuration) | Passed |
| Browser regression scripts | [Local library](../../PianoMapper.Tests/Browser/local-library.mjs), [worker lifecycle](../../PianoMapper.Tests/Browser/offline-worker.mjs), [published workflow](../../PianoMapper.Tests/Browser/published-offline.mjs) passed on Linux Chromium 153 |

Both .NET runs included PDF rendering with `PIANOMAPPER_PDF_RENDERER_TESTS=1`, `Omr__JavaExecutable` and `Omr__PdfRendererClassPath` set to the local Java and PDFBox installations. No paid live AI review was run. Task 15 remains open for physical MIDI and the real desktop and mobile platforms listed in the [browser test matrix](../browser-test-matrix.md).

## Risks and rollback

| Risk | Mitigation |
|---|---|
| Storage is full, cleared or evicted | Request [persistent storage](https://developer.mozilla.org/en-US/docs/Web/API/StorageManager/persist), expose usage, warn about unprotected work and offer file recovery. Only report a save after [transaction completion](https://developer.mozilla.org/en-US/docs/Web/API/IDBTransaction/complete_event). |
| A migration or restore is interrupted | Keep the prior data readable. Validate before opening a short write transaction. Commit records and completion markers together. Never remove the only copy on an error. |
| A previously shared server contains another learner's work | Explain the shared scope before legacy import. Keep new backup access private and explicitly enabled. Existing legacy routes still require a trusted deployment. |
| Older browser tabs or cached builds remain active | Preserve legacy endpoint compatibility during transition. Prompt for release of blocked tabs and handle incompatible storage versions without a reset. |
| A release must be withdrawn | Retain the prior published assets and existing PostgreSQL rows. Preserve IndexedDB and offer export from the compatible client before switching back. An older client cannot see local-only changes. Prefer a compatible corrective release for storage failures. |

## Open questions

The proposed defaults above allow implementation to proceed after review.

- Should the private host use its existing deployment access controls or a separately configured backup token? The plan assumes a dedicated token because the application has no accounts.
- What archive size and retention policy suit the actual library? Measure the seeded and representative real-world cases before fixing limits. Keep dated snapshots until the owner chooses a retention policy.
- Is scheduled backup desirable later? The proposed release uses an explicit backup action and makes subsequent unprotected changes visible.
