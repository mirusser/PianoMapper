# AI score correction contract, version 2

This is the model response contract used by the hosted image-import path. The
server sends the complete normalized MusicXML and screened grayscale PNG pages. A model
may only return data; it must not return executable code or a replacement XML
document. The review copy of the XML has compact formatting and `review-index`
attributes on each measure and direct note to make these zero-based addresses
explicit. The original archive is preserved. Identifiers refer to the unmodified
baseline for the entire response.

Version 2 replaces version 1. It adds six operations (remove a false tuplet,
insert a note or rest, delete a note or rest, swap a rest and a note, remove a
spurious slur or articulation, and regroup events split over several voices
into one voice), and replaces the `unsupported` flag with a list of the changes the model could not
express, so that a review can apply what it can and leave the rest to the
learner. A version 1 answer is now malformed.

## Addressing

An event target is `{ "partId": "P1", "measureIndex": 0, "noteIndex": 1 }`.
`partId` is the exact, unique MusicXML `part/@id`. `measureIndex` is the
zero-based index of a direct `measure` child of that part, regardless of its
possibly repeated or non-numeric `number`. `noteIndex` is the zero-based index
of a direct `note` child in that measure, in XML order, including notes marked
`chord`, rests, grace notes and notes on every staff and voice. Other elements,
including `backup`, `forward` and `direction`, do not count. A chord member and
a later repeated pitch therefore have different targets even when their
sounding pitch or onset matches. Indexes are resolved on the original document
before any change; they do not shift as changes are applied, also not after an
insertion or deletion. Missing or duplicate part IDs and missing targets reject
the entire response. A target is never guessed from its measure label, pitch or
onset.

For example, in `Fixtures/ai-score-import/clean.musicxml`, notes 0 and 1 are
the C4 and E4 chord members, note 2 is the repeated C4, note 3 is the rest,
and notes 5 and 6 are on the bass staff. All have part ID `P1` and measure
index 0. An address without `noteIndex` is ambiguous and invalid.

An inserted event has no index of its own. It is anchored to an existing
baseline note, `before` or `after` it; a voice is the pair of a note's `staff`
and `voice` values (1 when absent), and the new event takes its anchor's.
Several insertions at one anchor and position keep the order in which they
appear in `operations`. Where two anchors meet, events inserted `after` the
earlier note come before events inserted `before` the later one.

## Response envelope

The response is one JSON object, no markdown, with exactly these fields:

```json
{
  "version": 2,
  "coverage": "complete",
  "uncertain": false,
  "operations": [],
  "unsupportedChanges": [],
  "summary": "No differences found."
}
```

All fields are required. The model sets `coverage` to `incomplete` when it
cannot inspect the entire image and score, and `uncertain` when it is unable to
judge a potential difference. Either one, a refusal, a truncated provider
response, unknown or duplicate JSON properties, invalid JSON or an unknown
version fails the whole review: nothing is applied and only the original is
saved.

`unsupportedChanges` lists every needed change that the operations below
cannot express, each as `{ "target": { "partId", "measureIndex", "noteIndex" },
"description" }`. `noteIndex` may be null when the change concerns a measure
rather than one event; part and measure (and note, when given) must exist in
the baseline, or the whole response is rejected. The descriptions are shown to
the learner as changes to make by hand. They are model text, not validated
edits, and they cannot authorize anything.

The outcome follows from the two lists:

| `operations` | `unsupportedChanges` | Outcome |
| --- | --- | --- |
| empty | empty | `NoChanges`: a complete no-change review; only the original is saved. |
| not empty | empty | `Improved`: the original and an AI-improved version are saved. |
| not empty | not empty | `PartiallyImproved`: the original and an AI-improved version are saved, with the list of changes still to make by hand. The improved version is known to be incomplete. |
| empty | not empty | `ImprovementFailed`: only the original is saved, with the list of changes to make by hand. |

Partial application is all or nothing for the operations themselves: an
operation that is stale, conflicting, out of range or otherwise invalid rejects
every operation of the response (status `ValidationFailed`), because it
suggests the model misread the score, and then its other edits cannot be
trusted either. Only the changes the model itself declares unsupported are
left out.

The server rejects responses exceeding its byte and operation limits, and
rejects text or image inputs exceeding their limits rather than truncating
them. The byte limits are server settings that default to their maximum and may
only be lowered: 10 MiB of image, 1 MiB of XML and 128 KiB of response JSON.
A recognized score itself may take up to 10 MiB. One that is too large for the
review, from about six dense pages on, is saved without it.
The other limits are fixed by version 2: at most 128 operations, 32 unsupported
changes, 32 notes in one removed tuplet, a 512-character summary, a
256-character explanation per operation and description per unsupported change,
and a 256-character part id. The summary, explanations and descriptions must be
nonempty plain text. The request's JSON schema states the same limits and value
sets as the server's validator, so an answer that follows the schema is never
rejected as malformed.

## Values

* A **pitch** is `{ "step": "C", "alter": 0, "octave": 4 }`: steps A–G,
  integer alteration -2 through 2, octave 0 through 9; absent `alter` in the
  score means zero.
* A **rhythm** is `{ "duration": 2, "type": "quarter", "dots": 0 }`: duration
  is a positive integer in the measure's active divisions; `type` is one of
  `whole`, `half`, `quarter`, `eighth`, `16th`, `32nd`, `64th` and `128th`, and dots
  range from zero to three. Type and dots must describe the same duration (and,
  in a tuplet, its ratio); the score reader rejects a mismatch.
* A **fingering** is an integer 1–5, or `null` for none.
* An **event** is `{ "pitch": pitch or null, "duration", "type", "dots" }`,
  where a null pitch means a rest.

## Operations

Every operation contains `kind`, `target`, `old`, `new` and `explanation`. The
`old` value must equal the current baseline's full supported value, and `new`
must differ. Values are compared structurally, not as arbitrary XML. Anything
an operation cannot preserve safely is refused, and a refusal rejects the whole
response.

* `pitch`: replace an existing pitched note's pitch. Version 2, like version 1,
  keeps the alteration unchanged and refuses a change on a note with an
  explicit accidental. Rests, unpitched notes, tied notes, and notes with a
  glissando or slide are refused, since their meaning would become inconsistent
  with the replacement.
* `rhythm`: replace an existing note or rest's rhythm. A beamed event may change
  dots or duration only when its note type stays unchanged and its beams remain
  intact. Tied, slurred, tuplet and grace notes and whole-measure rests are
  refused. All members of a chord must agree; change each chord member when its
  duration changes. A set of operations may adjust multiple events.
* `fingering`: replace, add or delete a single fingering in `technical` on an
  existing pitched note; null to a number adds, and a number to null deletes.
  Existing positioning attributes are preserved when changing a fingering.
  Multiple fingerings, substitutions, alternate fingerings, nested content and
  more than one `notations` or `technical` element are refused. Other technical
  notations remain unchanged, also when the fingering beside them is deleted.
* `removeTuplet`: turn a false tuplet group into plain notes. `target` is the
  group's first note, which carries the `tuplet` start; the group runs through
  the note carrying the matching `tuplet` stop (the same `number`, 1 when
  absent). `old` and `new` are arrays of rhythms, one per note element of the
  group in XML order, chord members included. Each member loses its
  `time-modification`, the start and stop lose their `tuplet` notation (an
  emptied `notations` is removed), and each member takes its new rhythm.
  Refused: a target without exactly one tuplet start and no other tuplet
  notation; a stop missing from the measure; another tuplet notation inside the
  group (nesting); a `backup`, `forward` or grace note between members; members
  in different voices; a member without exactly one `time-modification`, or
  members whose time modifications differ in ratio or in the note they count
  in (`normal-type`, the member's own type when absent, and `normal-dot`, so a
  half note counted in quarters belongs with quarter notes); arrays whose
  lengths differ from the group's; a chord member whose new rhythm differs from
  its chord's; a beamed member whose type or dots change. Ties and slurs on the
  members are kept, because no note is added, removed or repitched.
* `insert`: add a note or rest. `target` is the anchor, `old` is null and `new`
  is `{ "position": "before" | "after", "pitch", "duration", "type", "dots",
  "fingering" }`, where a null pitch inserts a rest and a rest's fingering must
  be null. `after` places the event behind the anchor's chord (the anchor and
  the chord members that follow it); `before` places it directly in front of
  the anchor. The event gets the anchor's staff and voice, a `pitch` (or
  `rest`), `duration`, `type`, dots and, when given, one fingering; never a
  stem, beam, tie, tuplet, accidental or other notation. Refused: an anchor that
  is a chord member or grace note; `before` an anchor directly preceded by a
  grace note; and any position a beam, tie or tuplet spans, that is `after` an
  anchor whose chord has a beam that begins or continues, a tie start or a
  tuplet that does not stop there, or `before` an anchor with a beam that
  continues or ends, a tie stop, or a tuplet that does not start there. A slur
  spanning the position simply covers the new event. An anchor may itself be
  deleted by the same review; the event then takes its place.
* `delete`: remove a note or rest. `old` is the event and `new` is null.
  Refused: grace notes, whole-measure rests, tied, slurred, beamed and tuplet
  notes, and notes with a glissando or slide, whose partners would be left
  unpaired. A chord member may be deleted alone; the first note of a chord
  only together with every member of that chord.
* `swap`: change a rest into a pitched note or a pitched note into a rest,
  keeping its duration, type, dots, voice, staff and any tuplet. `old` is the
  pitch and `new` null (note to rest), or `old` null and `new` the pitch (rest
  to note). A note to rest loses its pitch, stem, notehead, accidental,
  technical marks (fingerings included) and articulations; a rest to note
  loses only the rest's display position. Refused: chord notes, grace notes,
  unpitched notes, whole-measure rests, beamed, tied and slurred events, and
  notes with lyrics or with any other notation than technical marks,
  articulations and a tuplet.
* `removeMark`: remove a spurious slur or articulation. `target` is the note
  carrying the mark (for a slur, the note where it starts), `new` is null and
  `old` is `{ "mark", "end" }`. `mark` is `slur`, `staccato`, `staccatissimo`,
  `tenuto`, `accent` or `strong-accent`. For a slur, `end` is `{ "measureIndex",
  "noteIndex" }` of the note where it stops, in the same part and at or after
  the target; for an articulation `end` is null. A slur is followed from its
  start through the part, by `number` (1 when absent), to the next slur stop of
  that number; its start, any `continue` elements and its stop are removed. An
  articulation must occur exactly once in the note's `articulations`. Emptied
  `articulations` and `notations` elements are removed. Refused: a missing
  mark, a slur whose stop is not at `end`, a slur with another start of the
  same number before its stop, two slurs from the target to `end`, and an
  articulation that occurs more than once. Other marks are kept.
* `ornament`: add, remove or replace standalone ornaments on an existing
  pitched note. `old` and `new` are complete lists of unique ornament names
  (`trill-mark`, `turn`, `inverted-turn`, `mordent`, `inverted-mordent`, `shake`),
  with an empty list for no ornaments. Existing unchanged elements are kept.
  Refused when the old list is stale, the note is a rest or grace note, there
  are ambiguous notation containers, a connecting wavy line, an ornament
  accidental, or another unsupported ornament.
* `measureTiming`: correct an ordinary written time signature at the start of
  a measure, or mark a genuine pickup or partial measure. Target note 0 in
  that measure. `old` and `new` are `{ "beats", "beatType", "implicit" }`.
  Both meter fields are null when there is no explicit time signature in the
  addressed measure, or `beats` is 1–32 and `beatType` is one of 1, 2, 4, 8,
  16, 32, 64 or 128. `implicit` is true for a partial measure. The new meter
  carries to the next explicit meter. Note durations and positions within the
  measure are preserved. The patcher refuses stale values, ambiguous or
  mid-measure meter declarations, overlong affected measures, and a partial
  measure with no timed events or a full measure's duration.
* `regroup`: rebuild events that Audiveris split over several voices into one
  voice, in order, each at its correct rhythm. `target` is the first event of
  the rebuilt voice, whose staff and voice number the voice keeps. `old` is an
  array of two to 32 events in their new order, each `{ "noteIndex", "pitch",
  "duration", "type", "dots" }` (an event value plus its index in the measure),
  the first one being the target. `new` is an array of rhythms of the same
  length, one per event. Each event is a rest, a single note or the first note
  of a chord, and its chord members move with it and take its rhythm. The
  events follow the target, directly behind its chord, in the listed order. The
  moved notes take the target's staff and voice. A segment of the measure that
  starts at a `backup` and is left with only `backup` and `forward` elements is
  removed. Refused: an event that is a chord member, a grace note or a
  whole-measure rest, or listed twice; a partial beam group or a group whose
  members change order or are no longer adjacent, a change to a beamed note's
  type, or an event or chord member that is tied or a tuplet member or carries a slur, glissando or slide when the
  regroup applies (a slur the same review removes is gone by then); an event of
  the target's voice that is neither listed nor deleted by the same review; a
  moved note whose `staff` or `voice` element is present when the target's is
  not, or the reverse; emptying the measure's first segment; an insertion
  anchored to a regrouped event. Like other operations, the old values
  describe the baseline.
* `openingTempo`: add a missing printed quarter-note metronome mark and playback
  tempo at the opening. Target note 0 of measure 0, use `old: null` and an
  integer `new` from 1 to 400. Refused if the score has any metronome or sound
  tempo indication, or the opening cannot be placed at zero beats. This does not
  add or change later tempos.
* `openingPedal`: add a missing pedal-start direction at the opening. Target
  note 0 of measure 0, use `old: null` and `new` equal to staff 1 or 2. Refused
  if another opening pedal mark exists, the requested staff is absent, or the
  opening cannot be placed at zero beats.
* `ending`: change an existing single-number ending bracket. Target note 0 of
  its starting measure; `old` is `{ "number": 1, "endMeasureIndex": 15 }`
  and `new` is the new integer number from 1 to 99. The uniquely matched start
  and stop/discontinue must carry the old number, and both are updated. A
  missing, ambiguous, out-of-order or stale endpoint is refused.

### Combining operations

Operations are applied in this order, whatever their order in the list:
measure timing, removed marks and ornaments, then rhythms and removed tuplets, then swaps, pitches and
fingerings of existing events, then regroups, then insertions, then deletions.
After timing validation, opening tempo, opening pedal and ending-label changes
are applied; they do not alter note timing.
Each operation's preconditions are checked when it is applied, so an insertion
beside a tuplet that the same review removes is not inside a tuplet any more,
and a slurred note whose slur the same review removes can take a rhythm,
regroup, swap or deletion. A regroup's old events are checked against the
baseline, before any other operation. An operation claims parts of its target:
`pitch` the pitch, `rhythm` the rhythm, `fingering` the fingering, `swap` the
pitch and whether it is a rest, `removeTuplet` the rhythm of every member,
`regroup` the rhythm and placement of every event and chord member it moves,
and `delete` all of them. Two operations claiming the same part of one note
conflict and reject the response, even when their old values match; so do two
operations of the same kind on one target, except insertions, and except mark
removals of different marks (or slurs to different ends). Different parts may
change together if all preconditions and final musical invariants hold: a
removed tuplet and a swap on one member, a swap to a note and a fingering on
it, a rhythm change and a swap, or a regroup and a pitch or fingering change
on one of its events. Insertions and mark removals claim nothing.

### Timing

Timing is checked only in measures with a timing edit: a rhythm change, a
removed tuplet, a regroup, an insertion, or the deletion of an event (deleting
only a chord member does not change timing). A regroup re-times the rebuilt
voice and every voice it takes events from. Such a measure must not be implicit, must have
all its `attributes` before its first note, backup or forward, and a readable
divisions value and single numeric time signature (carried over from earlier
measures when it has none). Every voice whose events were re-timed, inserted or
deleted must then fill the bar exactly without overlapping itself, unless it has
no timed notes left, and chord members must keep their chord's onset and
duration. Every note of another voice, and every `direction`, `harmony`,
`figured-bass` and `sound`, must keep its onset. A voice is told apart by staff
and voice number, so notes of the same voice on another staff (cross-staff
notes) count as another voice and must not move.

Each `backup` keeps the position it returns to in the baseline: its duration is
recomputed from the edited content before it, and the edit is refused when
that would not be positive. A `forward` may be a hidden rest of its voice or a
move to another voice, so it is never resized: an edit that would change where
a forward starts is refused. Measures without a timing edit, and pitch,
fingering and swap edits, are never timing-checked: their timing is whatever
the baseline has, which the reader has already accepted.

## Examples

Changing only the second member of the chord in the clean fixture, and noting
a change no operation expresses:

```json
{
  "version": 2,
  "coverage": "complete",
  "uncertain": false,
  "operations": [{
    "kind": "pitch",
    "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 1 },
    "old": { "step": "E", "alter": 0, "octave": 4 },
    "new": { "step": "F", "alter": 0, "octave": 4 },
    "explanation": "Example only; this is not a correction to the fixture."
  }],
  "unsupportedChanges": [{
    "target": { "partId": "P1", "measureIndex": 2, "noteIndex": null },
    "description": "Example only: the image has a fermata here that the score lacks."
  }],
  "summary": "One example pitch change."
}
```

In `clean-blurred-audiveris.mxl` measure 0, the false triplet C4–G4 (notes 2
and 3) is a quarter note and a quarter rest in the image:

```json
[{
  "kind": "removeTuplet",
  "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 2 },
  "old": [{ "duration": 2, "type": "quarter", "dots": 0 }, { "duration": 4, "type": "half", "dots": 0 }],
  "new": [{ "duration": 3, "type": "quarter", "dots": 0 }, { "duration": 3, "type": "quarter", "dots": 0 }],
  "explanation": "The image has no triplet here."
}, {
  "kind": "swap",
  "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 3 },
  "old": { "step": "G", "alter": 0, "octave": 4 },
  "new": null,
  "explanation": "The image has a quarter rest here."
}]
```

Two insertions after the same anchor keep their order: an E4 eighth note,
then an eighth rest, both behind note 3 and in its voice. (Only the order is
shown here; the rest of that measure would still have to fill the bar.)

```json
[{
  "kind": "insert",
  "target": { "partId": "P1", "measureIndex": 6, "noteIndex": 3 },
  "old": null,
  "new": { "position": "after", "pitch": { "step": "E", "alter": 0, "octave": 4 },
           "duration": 1, "type": "eighth", "dots": 0, "fingering": null },
  "explanation": "First missing eighth note."
}, {
  "kind": "insert",
  "target": { "partId": "P1", "measureIndex": 6, "noteIndex": 3 },
  "old": null,
  "new": { "position": "after", "pitch": null,
           "duration": 1, "type": "eighth", "dots": 0, "fingering": null },
  "explanation": "Then an eighth rest."
}]
```

Invalid responses include an otherwise valid envelope with two pitch
operations for the same `target`, a pitch and a swap on one note, a deletion
and a fingering on one note, a target with `noteIndex` omitted, a response
ending after `"operations": [`, a version 1 envelope, and an envelope with
`coverage` set to `incomplete` even when its operation list is empty. A rhythm
operation that updates only one member of the chord is likewise invalid, and so
is an insertion whose voice then overfills the bar. Validation is a structural
check, not evidence that the music matches the image.

In `dense-audiveris.mxl` measure 0, Audiveris spread the four bass quarter
notes over voices 5–8 at onsets 0, 5, 9 and 14, each placed by a backup and a
forward, and added a slur and a strong accent the image does not show. One
regroup puts the bass back into voice 5 on beats 1–4 and drops the three
segments that only placed the moved notes; the slur and accent are removed:

```json
[{
  "kind": "regroup",
  "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 8 },
  "old": [
    { "noteIndex": 8, "pitch": { "step": "C", "alter": 0, "octave": 3 }, "duration": 6, "type": "quarter", "dots": 0 },
    { "noteIndex": 9, "pitch": { "step": "G", "alter": 0, "octave": 2 }, "duration": 6, "type": "quarter", "dots": 0 },
    { "noteIndex": 10, "pitch": { "step": "E", "alter": 0, "octave": 3 }, "duration": 6, "type": "quarter", "dots": 0 },
    { "noteIndex": 11, "pitch": { "step": "G", "alter": 0, "octave": 2 }, "duration": 6, "type": "quarter", "dots": 0 }
  ],
  "new": [
    { "duration": 6, "type": "quarter", "dots": 0 }, { "duration": 6, "type": "quarter", "dots": 0 },
    { "duration": 6, "type": "quarter", "dots": 0 }, { "duration": 6, "type": "quarter", "dots": 0 }
  ],
  "explanation": "The bass is one voice of four quarter notes."
}, {
  "kind": "removeMark",
  "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 3 },
  "old": { "mark": "slur", "end": { "measureIndex": 0, "noteIndex": 5 } },
  "new": null,
  "explanation": "The image has no slur here."
}, {
  "kind": "removeMark",
  "target": { "partId": "P1", "measureIndex": 0, "noteIndex": 4 },
  "old": { "mark": "strong-accent", "end": null },
  "new": null,
  "explanation": "The image shows fingering 5, not an accent."
}]
```
