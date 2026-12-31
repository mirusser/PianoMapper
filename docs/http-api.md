# Server routes

`Pianoer.Server` hosts the browser app and the recognition APIs. The browser stores scores and all exercise sessions locally. The server has no routes for saved scores or progress.

## Database errors

- Remembered keys require PostgreSQL. Temporary key submission works without it unless replacing a remembered key.
- AI image import uses PostgreSQL to keep each import for retries. Saving one deletes the scores of imports that are more than 7 days old. Imports from before 2026-12-28 stay, because an older database can hold a learner's library. It returns the converted original for in-memory use when PostgreSQL is unreachable or saving fails (see below), and saves again without a restart once the database is back.
- The host starts even when PostgreSQL is down and logs failures without the connection string. A missing `ConnectionStrings__PianoMapper` still stops startup.

## Score routes

Conversions take turns in [a line](#the-import-line). Browser POSTs must be same-origin. Use HTTPS for remote uploads and for all AI operations. `make` listens on all network interfaces; `make run-release` binds to localhost.

All three conversion routes accept a raw body up to 10 MiB and require a matching media type, file signature and `X-PianoMapper-Source-Name`: the file's basename, percent-encoded as UTF-8, at most 255 characters once decoded. The standard and AI routes accept JPEG, static PNG and PDF. The alternate route accepts JPEG and static PNG. Before recognition, the server decodes the image or renders every PDF page locally. It checks for staves with barlines, paired or single, and large picture regions. Each page is limited to 12,000 pixels per side and 24 megapixels. PDFs are limited to 20 pages and 32 MiB of rendered PNGs. Screening failures stop the import. A `422` with `X-PianoMapper-Upload-Rejected: true` tells the picker to discard the file.

| Route | Behavior |
| --- | --- |
| `GET api/score-images/capabilities` | `{"isAiReviewAvailable": bool}`: true when AI review is enabled with a model. Kept for copies of the app cached before learners brought their own OpenRouter keys; the current app doesn't ask. No secrets. |
| `POST api/score-images/convert` | Audiveris recognition, returns compressed MusicXML. |
| `POST api/score-images/convert-alternate` | Optional oemer recognition, returns compressed MusicXML. |
| `POST api/score-images/ai-key` | See [below](#post-apiscore-imagesai-key). |
| `POST api/score-images/ai-key/restore` | Restore a remembered reference and refresh credit. |
| `POST api/score-images/ai-key/forget` | Revoke this remembered reference. |
| `POST api/score-images/convert-with-ai` | See [below](#post-apiscore-imagesconvert-with-ai). |

### The import line

One PDF and one image are converted at a time, and each waits for its own kind only. An AI import takes the turn of its file's kind. A conversion takes a place when its request arrives, waits for its turn once the file is there, and ends the turn when the recognizer is done. Slow uploads and AI reviews therefore hold up nobody. The key and capabilities routes are not limited.

Turns go in order of arrival, except that imports of one internet address are spaced four turns apart. So somebody else's import goes before the second one of a busy address, and nobody waits forever.

| Route | Behavior |
| --- | --- |
| `GET api/score-images/line/{ticket}` | `{"ahead": 2}`: how many imports get their turn before this one. `null` once it has its turn, or if the server doesn't know the ticket. |
| `POST api/score-images/line/{ticket}/leave` | Cancels the import and frees its place. Always `204`. |

A conversion request can carry two GUIDs, which the app makes up:

- `X-PianoMapper-Import-Ticket`, a new one for each conversion, is the `ticket` of the routes above. The app asks for its place every five seconds until the answer arrives. After two minutes without a question the server cancels the import, because a proxy may not tell it that a visitor left. Without a ticket, only a closed connection ends an import.
- `X-PianoMapper-Browser-Id` stays the same for a browser and tells apart people who share an internet address. It identifies nobody.

A conversion that may not join receives `429` with a sentence for the visitor in plain text, after the upload:

| Limit | Setting | Default |
| --- | --- | --- |
| Imports of one browser, from the request until the answer | none | 1 |
| Imports of one internet address, counted the same way | `ScoreImports__PerAddress` | 4 |
| Imports that still upload or wait for a turn, PDFs and images from everybody together. A file whose kind has no import before it always gets a place. | `ScoreImports__Waiting` | 6 |

An IPv6 address counts by its first 64 bits, which one household shares. A visitor can make up a new browser ID for each request, so the limit per address is the one that holds.

A conversion that has its place can still use too much of the server. It then ends with its recognizer processes, and the next one gets the turn:

| Limit | Setting | Default | [Server image](../deploy/aws/server/Dockerfile) | Answer |
| --- | --- | --- | --- | --- |
| Seconds until the file is there | `ScoreImports__UploadTimeLimitSeconds` | 120 | 120 | `408` |
| Seconds of one turn, all readings together. Waiting doesn't count. | `ScoreImports__TimeLimitSeconds` | none | 300 | `504` |
| Seconds of one Audiveris reading, and of rendering a PDF | `Omr__TimeoutSeconds` | 180 | 300 | `504` |
| Megabytes of Java memory for one Audiveris reading, at least 512. PDF rendering always has 1024. | `Omr__MemoryLimitMegabytes` | Audiveris's own, 8192 | 1024 | `422` |

The answer says in plain text what the visitor can do. With `X-PianoMapper-Import-Stopped: true`, for the second and the last limit, the same file would fail again, in the alternate recognizer too, so the app doesn't offer that. When a PDF or photo gets several readings and one of them is finished, the answer is that one and not an error.

**Behind a proxy**, every connection comes from the proxy's address. Set `ScoreImports__ProxySecret` to a long random value and let the proxy add two headers, replacing what a visitor sends in them:

- `X-PianoMapper-Proxy-Secret`: that value. Score routes then answer `403` to any request without it, so nobody can go around the proxy.
- `X-PianoMapper-Visitor-Address`: the visitor's internet address. The server believes it only with the secret. It does not read `X-Forwarded-For`, which a visitor can start with anything.

Without the secret, everybody behind the proxy shares one limit per address. `make` needs neither: browsers on the local network connect directly.

### Delayed answers

Proxies give up on a server that stays silent: CloudFront after 120 seconds at most, while a long PDF can take longer. A conversion request with `X-PianoMapper-Allow-Delayed-Answer: true`, which the app sends, therefore hears from the server every 20 seconds. If the answer takes longer than that, the response is `200` with the media type `application/vnd.pianomapper.delayed-answer+json`: spaces while the conversion runs, then a JSON object with the real answer's `statusCode`, `headers` and base64 `body`. A faster answer is sent as it is. Without the header nothing changes.

### AI refusals

AI routes require HTTPS. Key submission and AI conversion refuse before any conversion, review or save when they can't go ahead. A refusal is plain text with an `X-PianoMapper-Ai-Refusal` header naming its cause, so a client can tell it from other errors with the same code:

| Code | `X-PianoMapper-Ai-Refusal` | Cause |
| --- | --- | --- |
| `400` | `KeyMalformed` | The body isn't `{"key": "sk-or-v1-..."}` with a well-formed OpenRouter key (`ai-key` only) |
| `401` | `KeyNeeded` | Missing, expired or mismatched key reference (`convert-with-ai` only) |
| `401` | `KeyRejected` | OpenRouter doesn't accept the key |
| `402` | `CreditUsedUp` | The key has no credit left |
| `403` | `InsecureConnection` | The request didn't come over HTTPS |
| `502` | `ProviderUnreachable` | OpenRouter couldn't be reached to check the key within 15 seconds |
| `503` | `StorageUnavailable` | Remembered key storage could not be accessed |
| `503` | `NotSetUp` | AI review is off, or no model is set |

The server checks the key with `GET https://openrouter.ai/api/v1/key`, which runs no model.

### `POST api/score-images/ai-key`

Checks a learner's OpenRouter key and returns a reference for this browser.

**Request**: `Content-Type: application/json`, body `{"key": "sk-or-v1-...", "remember": false}`, at most 4 KiB. Omitting `remember` selects temporary use.

**Response `200`** (`Cache-Control: no-store`)

| Field | Meaning |
| --- | --- |
| `sealedKey` | Opaque reference to send with the matching cookie. Keep it in page memory. |
| `remembered` | True when the server stored the key encrypted for this browser. |
| `creditUnavailable` | True if the balance is unavailable. Even an unreadable key can be forgotten or replaced. |
| `limitRemaining` | Credit left under the key's limit in US dollars, or null when the key has no limit |

The server sets `__Host-PianoMapper-Ai` with `Secure`, `HttpOnly`, `SameSite=Strict` and `Path=/`. Temporary keys use a session cookie and a one-hour token valid only on that server process. With `remember: true`, the cookie lasts up to 365 days. The server enforces a 90-day idle limit and the 365-day maximum. A validated AI import renews the idle period. Successful replacement retires the previous remembered key even when switching to temporary use.

Errors are the [AI refusals](#ai-refusals), and `499` when the client cancels.

### Restoring and forgetting a remembered key

Send an empty HTTPS POST with the cookie and the `X-PianoMapper-Ai-Key` header. The server sets `Cache-Control: no-store`.

- `api/score-images/ai-key/restore` requires the literal header value `restore`. It returns the same JSON fields as key submission or `204` if no remembered session is active. It never renews the idle period or calls a model.
- `api/score-images/ai-key/forget` requires the current `sealedKey` header value. It deletes the database entry, clears the cookie and returns `204`. A stale tab receives `409` so it cannot delete a replacement. Forget works even when AI review is disabled.

### `POST api/score-images/convert-with-ai`

**Request**

- Body: the JPEG, PNG, or PDF, at most 10 MiB.
- `Content-Type` matching the file extension: `image/jpeg`, `image/png`, or `application/pdf`.
- `X-PianoMapper-Source-Name`: the file name, percent-encoded as UTF-8, at most 255 characters once decoded.
- `X-PianoMapper-Import-Id`: a non-empty GUID the client picks. Repeat it to retry.
- `X-PianoMapper-Ai-Key`: the `sealedKey` from `ai-key`. Send the matching cookie too. Retries require both, and the server checks the key with OpenRouter each time.

**Response `200`**

| Field | Meaning |
| --- | --- |
| `status` | 1 Improved, 2 NoChanges, 3 Unavailable, 4 ImprovementFailed, 5 ValidationFailed, 6 PersistenceFailed, 7 PreviouslyDeleted, 8 TimedOut, 9 PartiallyImproved |
| `original`, `improved` | Base64 `.mxl`, or null |
| `originalId`, `improvedId` | Saved-score ids, or null when not saved |
| `summary` | A short message about the review's outcome |
| `manualFixes` | Changes the review found but couldn't make, for the learner. Present for PartiallyImproved, possible for ImprovementFailed, otherwise empty. |
| `importWarnings` | What the recognition is unsure about in the version that opens, for the learner, such as "measures 4, 10 may be misread". Empty when nothing is doubtful. |
| `limitRemaining` | Credit left under the key's limit in US dollars before this review, or null when the key has no limit |

A retry with the same id and file returns what the first request saved, without converting or reviewing again. Once the saved scores are deleted, it returns PreviouslyDeleted without them. Its `importWarnings` then name only measures that don't add up, were repaired or lack something the page prints, not lost measures or unread clefs. A provider refusal or content filter returns `422` without saving. Other AI review failures return `200` with the original and a failure status. That includes credit running out during the review itself (ImprovementFailed).

**Errors** (plain text): the [AI refusals](#ai-refusals), and

| Code | Cause |
| --- | --- |
| `400` | Invalid name, type, or id, or an empty body |
| `409` | The id was already used for another file |
| `408`, `504` | One of the [time limits](#the-import-line) |
| `413` | Over 10 MiB |
| `422` | Screening or conversion failed, the conversion needed too much memory, or the provider refused the review |
| `429` | One of [the line's limits](#the-import-line) |
| `499` | The client cancelled or left the line; nothing is saved |
| `503` | PDF screening or image recognition unavailable |

## Operating the score routes

Behind a proxy that ends the HTTPS connection, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` and name the headers it sends, or the server takes every request for plain HTTP and refuses the AI routes. For CloudFront, [the server's image](../deploy/aws/server/Dockerfile) sets `ForwardedHeaders__ForwardedHeaders="XForwardedHost, XForwardedProto"` and `ForwardedHeaders__ForwardedProtoHeaderName=CloudFront-Forwarded-Proto`. The server then believes these headers from anyone, so only the proxy may be able to reach it. [Deployment](deployment.md#who-can-reach-what) describes how the hosted site does that.

Keep the server private. Browser origin checks and the limits on imports do not authenticate a caller. For shared hosting, restrict access, keep request bodies and credentials out of proxy logs, and isolate PDFBox and the recognizers with CPU, memory, disk and network limits. The local screen checks for printed music. It can miss disturbing content or reject legitimate scores. Audiveris still reads the original PDF after screening.

The server uses ImageSharp 2.1.13. NuGet reports five advisories. [The server project](../Pianoer.Server/Pianoer.Server.csproj) records the affected APIs and why they are excluded from this path. Keep the decoder limited to JPEG and PNG, avoid processing ICC profiles, and review those exceptions when updating the package. [Six Labors documents the build key requirement](https://sixlabors.com/posts/security-support-and-license-enforcement/) for the patched release.

See the OWASP guidance for [file uploads](https://cheatsheetseries.owasp.org/cheatsheets/File_Upload_Cheat_Sheet.html) and [document rendering](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Document_and_Media_Rendering_Cheat_Sheet.html).

## Backup archive format

**Export** and **Restore** under **Device storage** write and read this format; no server route takes part. The binary archive begins with `PMBACKUP`, a little-endian 32-bit UTF-8 manifest length, the versioned JSON manifest, then source bytes in manifest order. Version 1 requires counts for scores, sessions, import identities, preferences and sources. Source entries identify their score, size and SHA-256 checksum. The archive is limited to 128 MiB.
