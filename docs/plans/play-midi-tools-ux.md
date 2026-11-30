# Play & MIDI tools UX/UI plan

Date: 2026-11-29

## Goal and request

Make the current **Play & MIDI tools** disclosure easier to scan and use, while retaining the look and interaction conventions of the surrounding PianoMapper controls. Keep existing playback, MIDI, notation, fingering, and keyboard behavior intact. This is a plan for review; it does not implement the changes.

Success means a user can find the desired action, understand the active octave and keyboard mode, locate MIDI connection, and understand why a relevant action is unavailable. The panel should remain usable with a keyboard and on narrow screens, and its conditional score and fingering workflows must still work.

## Current context and design direction

- `PianoMapper.Web/Pages/Piano.razor:163` contains the closed-by-default disclosure. It combines quick actions, notation focus, optional computer-key input, display options, and a conditional fingering editor. Its collapsed summary shows only the octave range. The content is centered in a 42rem column (`PianoMapper.Web/wwwroot/css/app.css:638`), which can make the expanded card long on wide screens.
- MIDI connection, device summaries, permission guidance, and sound-source selection already live in the always-visible Audio card (`PianoMapper.Web/Components/AudioControls.razor:1`). The current card title can lead users to expect connection controls inside it. Keep Audio as the single place to connect and inspect devices.
- The keyboard help says `Z` through `/`, but the mapping ends at `.` and includes specific black-key bindings (`PianoMapper.Web/Input/BrowserComputerPianoBindings.cs:15`). C, M, and V are also action shortcuts; when computer-key playing is enabled, the notes take precedence. The current action badges do not explain that (`PianoMapper.Web/Input/BrowserKeyBindings.cs:10`).
- The imported-score and timing panels use native disclosures, labeled groups, compact helper text, existing buttons, and responsive wrapping. Reuse those styles, focus indicators, colors, and semantics; avoid a new design system or new dependencies.
- Findings are based on source and the existing browser matrix, not a live visual or user study. Validate layout and wording in the running app before treating the proposed arrangement as final.

## Proposed arrangement

Rename the disclosure **Play & notation** and retain an explicit `Notation focus: C4–C5`-style summary derived from the selected octave. Add a short note near the top: MIDI devices are connected in **Audio**. This is a discoverability cue, not a second connection workflow. Keep the disclosure closed by default.

Inside the card, use the existing section and control styles in a responsive layout: **Play actions**, **Notation focus**, **Computer keyboard**, and **Notation & fingering**. On wide screens, arrange the first three compact groups alongside the notation group as space allows; stack in a logical reading order on narrow screens. Keep the full fingering editor and its status with the notation group. Use labels and brief contextual help, rather than relying on color or tooltip-only explanations.

Clarify that notation focus changes the live staff and computer-key starting octave, while MIDI notes retain their actual pitches. Show the exact current computer-key mapping and explain that it works when the play surface has focus. When enabled, explain that C, M, and V play notes instead of invoking their shortcuts; make their displayed badges reflect that state without removing the buttons. Explain unavailable controls where the user encounters them, especially exercise restrictions and the lock-dependent regeneration action. Preserve existing confirmation, persistence, and score editing behavior.

## Phased checklist

### 1. Organize the card around tasks

- [ ] Update the disclosure title, descriptive octave summary, and Audio connection cue in `PianoMapper.Web/Pages/Piano.razor`; retain the native disclosure and its current initial state.
- [ ] Reorganize existing controls into the proposed groups using existing card patterns, with a responsive layout in `PianoMapper.Web/wwwroot/css/app.css`. Keep DOM and keyboard order consistent with the visual order; retain all callbacks, conditionals, disabled rules, and associated labels.
- **Acceptance:** All current actions and settings remain available in their existing applicable states; MIDI connection still resides in Audio; the summary identifies the octave as notation focus; the expanded panel has no horizontal page overflow at 320px and remains legible at desktop width.
- **Verification:** Build the web project; inspect closed/open states at 320px, 768px, and a wide desktop viewport, including the available light and dark notation views. Compare card, group, button, disclosure, and focus styling with Audio and Timing & metronome. Check no score loaded and a loaded score.
- **Dependencies:** None. **Likely files:** `PianoMapper.Web/Pages/Piano.razor`, `PianoMapper.Web/wwwroot/css/app.css`. **Scope:** Small.

### 2. Make keyboard input and focus understandable

- [ ] Replace the inaccurate key range with a readable mapping matching `BrowserComputerPianoBindings`; identify that the focused play surface receives these keys and that the selected octave sets the starting C. Keep the optional mode off by default.
- [ ] Reflect C/M/V shortcut availability when computer-key playing is enabled and explain the priority near the toggle and actions. Keep buttons operable and preserve existing shortcut routing and form-input behavior.
- **Acceptance:** Every displayed key matches the current mapping; users can tell when C/M/V act as piano notes and how to return to shortcuts; octave limits and MIDI pitch behavior are clear; no input behavior changes.
- **Verification:** With audio enabled, test the mapped white/black keys and C/M/V with the mode both off and on, on a focused play surface and in a focused form field; confirm buttons still work and Down/Up disable at octaves 1/8. Use existing keyboard and MIDI tests and the relevant browser-matrix scenarios.
- **Dependencies:** Task 1. **Likely files:** `PianoMapper.Web/Pages/Piano.razor`, `PianoMapper.Web/wwwroot/css/app.css` if needed. **Scope:** Small.

### Checkpoint: Review the basic flow

- [ ] In the running app, find MIDI connection, change octave, enable computer-key play, and use the action buttons without prior instructions. Confirm the card still looks like its neighbors and that visual and keyboard orders agree.
- [ ] Check labels and focus indicators with keyboard-only navigation; verify screen-reader names and that explanations are associated with the controls they describe.

### 3. Clarify conditional notation and fingering workflows

- [ ] Group score-specific fingering controls and their existing editor, alternatives, reach profile, and feedback under notation. Keep their existing visibility, editing/lock rules, confirmations, and storage behavior. Place concise guidance beside controls whose disabled state depends on an active exercise, edit mode, generation, or an absent lock, as applicable.
- [ ] Keep error and success feedback discoverable near the relevant controls, including rejected reach values and regeneration outcomes; preserve existing announcements without creating repeated live-region chatter.
- **Acceptance:** A user can distinguish display settings, reach profile, and score fingering actions; the reason for applicable disabled controls is available without hover; alternatives, note selection, finger/hand assignment, lock state, and save guidance are retained.
- **Verification:** In a loaded score, enter/exit editing, select a note, change and lock a fingering, regenerate with and without locks, choose an alternative when offered, and verify save guidance. Check invalid reach input and reload persistence, exercise-active/review states, piano-roll mode, and no-score state. Compare behavior with the current browser matrix.
- **Dependencies:** Task 1. **Likely files:** `PianoMapper.Web/Pages/Piano.razor`, `PianoMapper.Web/wwwroot/css/app.css` if needed. **Scope:** Small.

### 4. Validate and update user-facing guidance

- [ ] Update `README.md` and `docs/browser-test-matrix.md` only where labels, instructions, or verified evidence change. Correct stale keyboard directions using observed behavior, including shortcut priority and focused form controls. Follow the repository's test and documentation skills during implementation.
- [ ] Run the appropriate existing .NET and JavaScript keyboard/input tests and web build; add a focused regression test only if a new behavior or extracted state warrants one. Record actual browser, viewport, device, and results; do not claim physical MIDI or audio validation without performing it.
- **Acceptance:** Documentation matches the finished interface and behavior, existing input tests pass, and manual coverage includes responsive layout, keyboard access, current conditional states, and MIDI connection/error discoverability. Any untested physical MIDI or assistive-technology cases are explicitly recorded as pending.
- **Verification:** Follow `.agents/skills/run-tests/SKILL.md` for the relevant test tier, run the web build, and complete the affected rows of `docs/browser-test-matrix.md` in available browsers. Check actual focus, labels, announcements, contrast, wrapping, and 200% zoom.
- **Dependencies:** Tasks 1–3. **Likely files:** `README.md`, `docs/browser-test-matrix.md`, and a focused existing test only if needed. **Scope:** Small.

### Implementation verification (2026-11-30)

- Web project builds. Existing JavaScript keyboard/MIDI/pointer tests passed (22); existing focused .NET input tests passed using `--no-build` (38). A fresh test-project build is blocked by the checkout's missing `mia_sebastians_theme_ivanovskaya_transcription.musicxml` fixture.
- Headless Chromium 153 at 320, 768 and 1400 CSS pixels showed no page overflow and verified octave endpoint controls and keyboard-mode badges. With audio enabled, all 15 computer keys highlighted the expected pitches; V switched views only when its shortcut applied, and the view button remained usable in computer-key mode.
- With `grand-staff-demo.musicxml`, browser checks selected a note, assigned and locked a finger, regenerated preserving the lock, and confirmed invalid reach input reset and local feedback. Exercise restrictions and explanations appeared during an exercise and reset after it ended. Physical MIDI, screen-reader, listening, additional exercise states, and remaining matrix cases are still pending; unchecked items below retain their original broader verification requirements.

### Final checkpoint

- [ ] Review the actual result against the proposed hierarchy and neighboring cards; verify no functionality, shortcuts, or MIDI states were lost. Confirm all acceptance criteria and document remaining test limitations.

## Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| A renamed panel makes existing features harder to find. | Keep the play/notation terms explicit, give MIDI a direct Audio cue, and update affected guidance. |
| Moving conditional controls breaks editing, focus, announcements, or state. | Preserve handlers and conditions; exercise each score, exercise, lock, and generation state in the browser. |
| A denser desktop layout becomes awkward on mobile or at zoom. | Use the existing responsive patterns, logical source order, wrapping, and explicit narrow-screen checks. |
| Keyboard help drifts from the implementation. | Verify every displayed key and C/M/V priority against the binding and existing tests; avoid implying shortcuts work while typing in form fields. |
| MIDI status is misrepresented. | Leave connection and its live status in Audio; verify permission, unsupported, disconnected, and connected messages using available mocks, and record physical-device gaps. |

## Assumptions and open questions

- The scope is the existing browser disclosure and its immediate Audio discoverability cue; no new MIDI device-selection functionality, playback features, or redesign of other panels is proposed.
- Proposed title, layout, and wording are reviewable design choices, not findings from usability testing. A short hands-on review after Task 1 can adjust them before the remaining work.
- No blocking question identified. Physical MIDI and screen-reader access depend on the implementation environment and should be reported honestly if unavailable.
