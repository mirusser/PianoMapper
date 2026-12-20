# Server routes and progress sync

`PianoMapper.Server` hosts the browser app and a small JSON API. This page covers progress sync and the score routes for AI import, export, and renaming. The remaining routes live in `PianoMapper.Server/Program.cs` and `PianoMapper.Server/Persistence/`.

## Progress sync

The browser keeps finished note-reading sessions in local storage (key `pianomapper-sight-reading-history-v1`) and reads and writes there first, so the Progress panel and guided path appear at once and work offline. On the hosted app, the browser then writes each session to the `progress_sessions` table in PostgreSQL.

On every page load, the browser and server reconcile. The browser adds sessions only the server has and uploads sessions only it has (old browser data, or writes made while the server was down). Each session carries its own id, so nothing gets stored twice.

- The browser keeps the newest 100 sessions; the server keeps all of them.
- There is one shared history for now, with no learner id in the routes.

| Route | Behavior |
| --- | --- |
| `GET /api/progress/sessions?limit=100` | The newest sessions, newest first, as a JSON array. `limit` is 1–100 (default 100); anything else is `400`. |
| `POST /api/progress/sessions` | Stores a JSON array of sessions and answers `204`. Sending a session again changes nothing. One entry the server can't read (malformed, or an unknown schema version) rejects the whole request with `400`. |
| `DELETE /api/progress/sessions` | Deletes every stored session and answers `204`. The **Clear history** button calls it. |

## Database errors

- Database routes, saved scores included, answer `503` problem details while PostgreSQL is unreachable and recover without a restart once it's back.
- Invalid input, such as a blank score title, is `400`.
- AI image import returns the converted original for in-memory use when saving fails (see below).
- The host starts even when PostgreSQL is down and logs failures without the connection string. A missing `ConnectionStrings__PianoMapper` still stops startup.

## Score routes

| Route | Behavior |
| --- | --- |
| `GET api/score-images/capabilities` | `{"isAiReviewAvailable": bool}`: true when AI review is enabled with a key and a model. No secrets. |
| `POST api/score-images/convert-with-ai` | See [below](#post-apiscore-imagesconvert-with-ai). |
| `GET /api/scores/{id}/source` | The saved score's normalized source `.mxl` as `application/vnd.recordare.musicxml`, named after its title. `404` when the score has none (saved before AI import, or by other imports) or no longer exists. |
| `GET /api/scores/{id}/export` | The saved score as it is now, as compressed MusicXML (`application/vnd.recordare.musicxml`, one piano part on a grand staff) named after its title. It reads back into PianoMapper as the same score. `404` when it no longer exists. |
| `PUT /api/scores/{id}/title` | Body `{"title": "..."}`. Renames the saved score without touching its music or saved time: `204`, `400` for a blank title, `404` when it no longer exists. |

The three `/api/scores` routes are database routes and follow the error rules above.

### `POST api/score-images/convert-with-ai`

**Request**

- Body: the JPEG, PNG, or PDF, at most 10 MiB.
- `Content-Type` matching the file extension: `image/jpeg`, `image/png`, or `application/pdf`.
- `X-PianoMapper-Source-Name`: the file name, at most 255 characters.
- `X-PianoMapper-Import-Id`: a non-empty GUID the client picks. Repeat it to retry.

**Response `200`**

| Field | Meaning |
| --- | --- |
| `status` | 1 Improved, 2 NoChanges, 3 Unavailable, 4 ImprovementFailed, 5 ValidationFailed, 6 PersistenceFailed, 7 PreviouslyDeleted, 8 TimedOut, 9 PartiallyImproved |
| `original`, `improved` | Base64 `.mxl`, or null |
| `originalId`, `improvedId` | Saved-score ids, or null when not saved |
| `summary` | A short message about the review's outcome |
| `manualFixes` | Changes the review found but couldn't make, for the learner. Present for PartiallyImproved, possible for ImprovementFailed, otherwise empty. |
| `importWarnings` | What the recognition is unsure about in the version that opens, for the learner, such as "measures 4, 10 may be misread". Empty when nothing is doubtful. |

A retry with the same id and file returns what the first request saved, without converting or reviewing again. Its `importWarnings` then name only measures that don't add up, were repaired or lack something the page prints, not lost measures or unread clefs. AI review failures aren't HTTP errors: they return `200` with the original and a failure status.

**Errors** (plain text)

| Code | Cause |
| --- | --- |
| `400` | Invalid name, type, or id, or an empty body |
| `409` | The id was already used for another file |
| `413` | Over 10 MiB |
| `422` | The file couldn't be converted |
| `499` | The client cancelled; nothing is saved |
| `503` | Image recognition unavailable |
| `504` | Image recognition timed out |
