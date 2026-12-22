# Server routes

`PianoMapper.Server` hosts the browser app and the recognition APIs. The browser stores scores and all exercise sessions locally. The server has no routes for saved scores or progress.

## Database errors

- Only AI image import uses PostgreSQL, to keep each import for retries. It returns the converted original for in-memory use when PostgreSQL is unreachable or saving fails (see below), and saves again without a restart once the database is back.
- The host starts even when PostgreSQL is down and logs failures without the connection string. A missing `ConnectionStrings__PianoMapper` still stops startup.

## Score routes

| Route | Behavior |
| --- | --- |
| `GET api/score-images/capabilities` | `{"isAiReviewAvailable": bool}`: true when AI review is enabled with a model. Kept for copies of the app cached before learners brought their own OpenRouter keys; the current app doesn't ask. No secrets. |
| `POST api/score-images/ai-key` | See [below](#post-apiscore-imagesai-key). |
| `POST api/score-images/convert-with-ai` | See [below](#post-apiscore-imagesconvert-with-ai). |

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


## Backup archive format

**Export backup** and **Restore backup** in the browser write and read this format; no server route takes part. The binary archive begins with `PMBACKUP`, a little-endian 32-bit UTF-8 manifest length, the versioned JSON manifest, then source bytes in manifest order. Version 1 requires counts for scores, sessions, import identities, preferences and sources. Source entries identify their score, size and SHA-256 checksum. The archive is limited to 128 MiB.
