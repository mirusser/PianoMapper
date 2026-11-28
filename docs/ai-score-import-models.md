# Vision model candidates for score-image review

Research date: 2026-11-28. This is a shortlist for a **live evaluation**, not a
claim that any model corrects PianoMapper imports reliably. The application
does not choose a model automatically.

## Starting candidate

Try **`openai/gpt-6.1-sol`** first. OpenRouter lists image input and JSON-schema
output, which the implemented request requires. Its price depends on the provider
endpoint OpenRouter routes to: on 2026-11-28 the endpoints that support the
JSON-schema response format ranged from $1 to $12 per million input tokens and
$5 to $60 per million output tokens (OpenAI flex, standard, fast and ultrafast
tiers, and Azure). The standard OpenAI and Azure endpoints list $2 and $10, the
rates used below. Amazon Bedrock also serves the model but without the
response-format parameter, so the request's `require_parameters` setting keeps
it out. [OpenRouter model and pricing](https://openrouter.ai/openai/gpt-6.1-sol)

The [OmniScore-Bench preprint](https://arxiv.org/html/2611.17870) reports
single-page transcription notation edit distance of 30.5 for GPT-6.1 Sol and
26.8 for GPT-6 Astra (lower is better), over 125 questions. It also reports
91.0% notehead/rest localisation F1 for Sol. Astra costs $10/$50 per million
input/output tokens on [OpenRouter's standard tier](https://openrouter.ai/openai/gpt-6-astra),
five times Sol's listed rates. Sol is therefore a plausible cost-conscious
first candidate, not a proven winner for this task.

That study asked models to read or transcribe scores; PianoMapper asks a model
to compare a supplied Audiveris result with an image and return bounded edits.
The benchmark does not measure introduced regressions for this workflow, nor
does it establish performance on our fingering examples. It also reports
substantial remaining errors and differences across score types. Use the
repository fixtures and additional real-world images to make the decision.

## Comparison candidates

| Model | Standard input / output price per million tokens | Why compare it |
| --- | --- | --- |
| `openai/gpt-6-astra` | $10 / $50 | Higher-cost reference; lower single-page edit distance in OmniScore-Bench. |
| `google/gemini-4-argon` | $2 / $10 at a 50% promotion | Image and schema support; OmniScore-Bench reports 52.0 single-page edit distance. The [listed rates](https://openrouter.ai/google/gemini-4-argon) are promotional. |
| `google/gemini-3.8-flash` | $0.75 / $3.75 at a 50% promotion | Cheaper comparison, but the same study reports 85.7 single-page edit distance and frequent strict-format failures. [Listed rates and capabilities](https://openrouter.ai/google/gemini-3.8-flash). |

These are the listed prices on the research date, not quotes or measured
per-import costs; provider routing, promotions, image tokenisation, reasoning
tokens, retries and pricing changes affect charges. For illustration only, a
Sol request with 10,000 total billable input tokens (including image tokens) and
2,000 output tokens at those rates costs about $0.04 before any other charges.
Actual token usage and latency have not been measured here. The application
limits input size, output tokens and retries, but it does not enforce a dollar
budget; set an OpenRouter account/key spending limit before evaluation.

## Evaluation before release

Configure a key outside source control and start with a small, explicitly
budgeted run. Evaluate the clean/no-change and dense fixtures, including the
real Audiveris errors and the labelled synthetic cases, then add representative
photos and scans. Compare every output against its image and reference; record
corrected errors, introduced errors, errors left unchanged, refusals, invalid
responses, actual provider/model version, usage, cost and latency. Repeat each
case to gauge variability. Synthetic mutations are useful regression cases but
are not evidence of real Audiveris error frequency.

Do not infer musical correctness from schema compliance or the app's structural
validation. Select a release threshold with the operator and compare the
observed improvement against the regressions before enabling this feature for
routine use.

## First live run (2026-11-28)

One run of the six fixture cases with `openai/gpt-6.1-sol`, routed by OpenRouter to
OpenAI, using the live evaluation test. Error counts are per event field against
the reference MusicXML (see the README's live evaluation section); cost is what the
provider reported.

| Case | Outcome | Baseline errors | Corrected | Introduced | Untouched | Latency | Tokens in/out | Cost |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| clean-control | no changes | 0 | 0 | 0 | 0 | 7.2 s | 4,622 / 161 | $0.013 |
| clean-audiveris | 16 fingering edits applied | 16 | 16 | 0 | 0 | 21.0 s | 5,852 / 1,278 | $0.027 |
| clean-blurred | refused: unsupported changes | 28 | 0 | 0 | 28 | 30.4 s | 5,635 / 1,874 | $0.033 |
| synthetic-errors | 8 edits applied | 8 | 6 | 0 | 2 | 16.7 s | 4,600 / 1,005 | $0.022 |
| dense-audiveris | refused: unsupported changes | 21 | 0 | 0 | 21 | 12.3 s | 14,549 / 665 | $0.043 |
| dense-blurred | refused: unsupported changes | 10 | 0 | 0 | 10 | 14.8 s | 14,151 / 775 | $0.043 |

About $0.18 in all. What it shows, from one run only, so repeatability is not yet known:

- No case introduced an error, and the no-change control stayed unchanged.
- The model found every fingering error Audiveris made on the clean score.
- On `synthetic-errors` it fixed the pitches and the chord and note rhythms, but it
  reported the review as complete and supported although it could not swap the
  misplaced rest and G4. Instead it changed the A4 standing in for the rest to G4
  and gave it fingering 5, which makes the misplaced note look plausible. Those two
  edits are not counted as errors, because that event's real error is rest versus
  note, which stayed untouched.
- On the blurred and dense scores it correctly flagged differences outside the
  operation set (false tuplets, a note for a rest, extra chord members, spurious
  slurs and accents). Version 1 then rejects the whole review, so its valid
  fingering corrections in the same answer (22 on the blurred clean score, 5 on
  each dense score) were discarded and only the original was saved.

Whether this is good enough to release, and whether a review flagged as
unsupported should still apply its supported operations, were open decisions.
The second run below is after the decision to apply them.

## Second live run, contract version 2 (2026-11-28)

One run of the same six cases with `openai/gpt-6.1-sol`, routed to OpenAI, after
two changes: a review now applies its valid operations and lists what it cannot
express as changes for the learner (partial application), and the contract gained
`removeTuplet`, `insert`, `delete` and `swap` ([contract version 2](ai-score-import-contract.md)).
The error comparison also changed: events at one onset are now matched by pitch
first, so an inserted, deleted or swapped event no longer shifts the others. On
the same baselines it counts dense-blurred as 9 errors instead of 10, and
synthetic-errors as 8 (the first run's generated report counted 12; the table
above already gave 8).

| Case | Outcome | Operations | Left to the learner | Baseline errors | Corrected | Introduced | Untouched | Latency | Tokens in/out | Cost | First run corrected |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| clean-control | no changes | none | 0 | 0 | 0 | 0 | 0 | 4.7 s | 5,901 / 136 | $0.016 | 0 of 0 |
| clean-audiveris | improved | 16 fingering | 0 | 16 | 16 | 0 | 0 | 21.2 s | 7,131 / 1,325 | $0.026 | 16 of 16 |
| clean-blurred | partially improved | 1 removeTuplet, 1 swap, 2 delete, 22 fingering | 3 | 28 | 26 | 0 | 2 | 42.8 s | 6,914 / 2,728 | $0.040 | 0 of 28 |
| synthetic-errors | improved | 3 rhythm, 3 pitch, 1 swap, 1 delete, 1 insert | 0 | 8 | 8 | 0 | 0 | 25.1 s | 5,879 / 1,589 | $0.026 | 6 of 8 |
| dense-audiveris | partially improved | 2 removeTuplet, 5 fingering | 5 | 21 | 15 | 0 | 6 | 26.4 s | 15,828 / 1,655 | $0.051 | 0 of 21 |
| dense-blurred | partially improved | 5 fingering | 2 | 9 | 5 | 0 | 4 | 15.6 s | 15,430 / 916 | $0.043 | 0 of 9 |

About $0.20 in all. Again one run, so repeatability is unknown.

- No case introduced an error, and the control stayed unchanged.
- The new operations were used where they fit: the false triplets on the blurred
  clean and dense scores were removed, the blurred score's quarter rest restored
  with a swap and its extra B3 chord members deleted, and the synthetic score's
  misplaced rest and G4 put in their places (this time with a swap, a deletion and
  an insertion instead of a misleading pitch change).
- Every remaining counted error was among the changes the model left to the
  learner: the displaced bass notes of the blurred clean score and of the dense
  score's first measure (fixable with deletions and insertions, but the model
  chose to list them), and dense-blurred measure 7, whose slurred notes cannot be
  deleted safely. The other listed changes were spurious slurs, accents and
  staccato marks, which no operation removes and the counts ignore.
- Some descriptions of those changes use MusicXML terms (divisions, voices,
  backups) rather than musical ones; they are shown to the learner as written.

Whether this is good enough to release remains an open decision.

## Third live run: regroup and mark removal (2026-11-28)

Two more operations were added to [contract version 2](ai-score-import-contract.md)
before this run. `regroup` rebuilds events that Audiveris split over several voices
into one voice, in order, keeping the original notes and their fingerings.
`removeMark` takes off a spurious slur (both ends) or a staccato, staccatissimo,
tenuto, accent or strong accent. The error comparison now also compares each
note's marks, its articulations and slur ends. The stray marks of the blurred
and dense baselines therefore count as errors, which raises their baseline
counts (clean-blurred 28 → 30, dense-audiveris 21 → 27, dense-blurred 9 → 14).

A first run of the six cases left the dense score's first measure to the
learner. There the model wrote that the timing repairs "must be coordinated with
the existing forwards and backups", because the prompt said forwards must keep
their onsets without saying that a regroup removes the forwards that only placed
the moved notes. The prompt now says so. The table is the run after that change,
with `openai/gpt-6.1-sol` routed to OpenAI:

| Case | Outcome | Operations | Left to the learner | Baseline errors | Corrected | Introduced | Untouched | Latency | Tokens in/out | Cost | Second run corrected |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| clean-control | no changes | none | 0 | 0 | 0 | 0 | 0 | 5.1 s | 6,639 / 145 | $0.018 | 0 of 0 |
| clean-audiveris | improved | 16 fingering | 0 | 16 | 16 | 0 | 0 | 21.5 s | 7,869 / 1,318 | $0.026 | 16 of 16 |
| clean-blurred | improved | 2 removeMark, 1 removeTuplet, 1 swap, 1 regroup, 2 delete, 22 fingering | 0 | 30 | 30 | 0 | 0 | 43.1 s | 7,652 / 2,740 | $0.040 | 26 of 28 |
| synthetic-errors | improved | 1 regroup, 4 pitch, 1 fingering | 0 | 8 | 8 | 0 | 0 | 24.3 s | 6,617 / 1,491 | $0.025 | 8 of 8 |
| dense-audiveris | improved | 4 removeMark, 2 removeTuplet, 1 regroup, 5 fingering | 0 | 27 | 27 | 0 | 0 | 27.2 s | 16,566 / 1,663 | $0.052 | 15 of 21 |
| dense-blurred | improved | 3 removeMark, 1 regroup, 5 fingering | 0 | 14 | 14 | 0 | 0 | 26.0 s | 16,168 / 1,580 | $0.050 | 5 of 9 |

About $0.21 for this run and $0.21 for the one before it.

- Every counted error was corrected and none was introduced; no change was left
  to the learner.
- The model chose `regroup` itself for each split line: the blurred score's bass,
  the dense score's four bass quarters, and dense-blurred measure 7's right hand,
  whose events it listed out of XML order as the line requires. On the synthetic
  score it used a regroup instead of a swap, a deletion and an insertion to put
  the misplaced rest and G4 in order.
- It removed every spurious slur and articulation, including the two slurs that
  had kept dense-blurred measure 7 from being repaired.
- These are still six small synthetic fixtures and one run per prompt, so
  repeatability, real photos and longer scores are untested. Whether this is
  good enough to release remains an open decision.
