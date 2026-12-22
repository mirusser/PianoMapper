# Server routes and recovery

`PianoMapper.Server` hosts the browser app and the recognition and recovery APIs. Current clients store scores and all exercise sessions locally. Legacy score and progress routes remain available to older clients during the transition.

## Legacy progress routes

The shared PostgreSQL history is available through the existing routes. Current clients use explicit protected recovery to copy all sessions, including those beyond the legacy list limit.

| Route | Behavior |
| --- | --- |
| `GET /api/progress/sessions?limit=100` | The newest sessions, newest first, as a JSON array. `limit` is 1–100 (default 100); anything else is `400`. |
| `POST /api/progress/sessions` | Stores a JSON array of sessions and answers `204`. Sending a session again changes nothing. One entry the server can't read (malformed, or an unknown schema version) rejects the whole request with `400`. |
| `DELETE /api/progress/sessions` | Deletes every stored session and answers `204`. This is a legacy operation; current clients clear their browser history. |

## Database errors

- Database routes, saved scores included, answer `503` problem details while PostgreSQL is unreachable and recover without a restart once it's back.
- Invalid input, such as a blank score title, is `400`.
- AI image import returns the converted original for in-memory use when saving fails (see below).
- The host starts even when PostgreSQL is down and logs failures without the connection string. A missing `ConnectionStrings__PianoMapper` still stops startup.

## Score routes

| Route | Behavior |
| --- | --- |
| `GET api/score-images/capabilities` | `{"isAiReviewAvailable": bool}`: true when AI review is enabled with a model. Kept for copies of the app cached before learners brought their own OpenRouter keys; the current app doesn't ask. No secrets. |
| `POST api/score-images/ai-key` | See [below](#post-apiscore-imagesai-key). |
| `POST api/score-images/convert-with-ai` | See [below](#post-apiscore-imagesconvert-with-ai). |
| `GET /api/scores/{id}/source` | The saved score's normalized source `.mxl` as `application/vnd.recordare.musicxml`, named after its title. `404` when the score has none (saved before AI import, or by other imports) or no longer exists. |
| `GET /api/scores/{id}/export` | The saved score as it is now, as compressed MusicXML (`application/vnd.recordare.musicxml`, one piano part on a grand staff) named after its title. It reads back into PianoMapper as the same score. `404` when it no longer exists. |
| `PUT /api/scores/{id}/title` | Body `{"title": "..."}`. Renames the saved score without touching its music or saved time: `204`, `400` for a blank title, `404` when it no longer exists. |

The legacy `/api/scores` routes use PostgreSQL and follow the error rules above. The recovery token protects only `/api/recovery`. Keep access to the shared legacy routes private.

### AI refusals

Both AI routes answer only over HTTPS, and refuse before any conversion, review or save when they can't go ahead. A refusal is plain text with an `X-PianoMapper-Ai-Refusal` header naming its cause, so a client can tell it from other errors with the same code:

| Code | `X-PianoMapper-Ai-Refusal` | Cause |
| --- | --- | --- |
| `400` | `KeyMalformed` | The body isn't `{"key": "sk-or-..."}` with a well-formed OpenRouter key (`ai-key` only) |
| `401` | `KeyNeeded` | No sealed key, or one this server can't open (`convert-with-ai` only) |
| `401` | `KeyRejected` | OpenRouter doesn't accept the key |
| `402` | `CreditUsedUp` | The key has no credit left |
| `403` | `InsecureConnection` | The request didn't come over HTTPS |
| `502` | `ProviderUnreachable` | OpenRouter couldn't be reached to check the key within 15 seconds |
| `503` | `NotSetUp` | AI review is off, or no model is set |

The server checks the key with `GET https://openrouter.ai/api/v1/key`, which runs no model. It never logs or returns the key or the sealed key.

### `POST api/score-images/ai-key`

Checks a learner's OpenRouter key and returns it sealed for this server.

**Request**: `Content-Type: application/json`, body `{"key": "sk-or-..."}`, at most 4 KiB.

**Response `200`** (`Cache-Control: no-store`)

| Field | Meaning |
| --- | --- |
| `sealedKey` | The key encrypted with this server's Data Protection key ring. Only this server can open it. |
| `limitRemaining` | Credit left under the key's limit in US dollars, or null when the key has no limit |

Errors are the [AI refusals](#ai-refusals), and `499` when the client cancels.

### `POST api/score-images/convert-with-ai`

**Request**

- Body: the JPEG, PNG, or PDF, at most 10 MiB.
- `Content-Type` matching the file extension: `image/jpeg`, `image/png`, or `application/pdf`.
- `X-PianoMapper-Source-Name`: the file name, at most 255 characters.
- `X-PianoMapper-Import-Id`: a non-empty GUID the client picks. Repeat it to retry.
- `X-PianoMapper-Ai-Key`: the `sealedKey` from `ai-key`. Every request needs it, retries included, and its key is checked with OpenRouter each time.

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

A retry with the same id and file returns what the first request saved, without converting or reviewing again. Its `importWarnings` then name only measures that don't add up, were repaired or lack something the page prints, not lost measures or unread clefs. AI review failures aren't HTTP errors: they return `200` with the original and a failure status. That includes credit running out during the review itself (ImprovementFailed).

**Errors** (plain text): the [AI refusals](#ai-refusals), and

| Code | Cause |
| --- | --- |
| `400` | Invalid name, type, or id, or an empty body |
| `409` | The id was already used for another file |
| `413` | Over 10 MiB |
| `422` | The file couldn't be converted |
| `499` | The client cancelled; nothing is saved |
| `503` | Image recognition unavailable |
| `504` | Image recognition timed out |


## Private recovery

Set `Recovery__AccessToken` on a private HTTPS host to enable recovery. Every route requires `Authorization: Bearer <token>`. An unconfigured host returns 404; an invalid token or non-HTTPS request returns 401. The token is entered into the operation controls and is excluded from archive files.

| Route | Behavior |
| --- | --- |
| `GET /api/recovery/legacy` | Consistent archive of legacy scores, sources, import identities and all sessions for the shared learner. |
| `PUT /api/recovery/snapshots/{id}` | Creates an immutable snapshot, returning its metadata. Identical retries return the same snapshot; different content with the same ID returns 409. |
| `GET /api/recovery/snapshots` | Lists snapshot IDs, dates, archive versions and bytes. |
| `GET /api/recovery/snapshots/{id}` | Retrieves a dated archive. |

The binary archive begins with `PMBACKUP`, a little-endian 32-bit UTF-8 manifest length, the versioned JSON manifest, then source bytes in manifest order. Version 1 requires counts for scores, sessions, import identities, preferences and sources. Source entries identify their score, size and SHA-256 checksum. The archive is limited to 128 MiB. `Recovery__MaximumBytes` can lower the upload limit. Recognition uploads retain their 10 MiB limit. Snapshots are kept until the owner chooses a retention policy.
