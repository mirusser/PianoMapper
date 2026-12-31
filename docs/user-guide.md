# Pianoer user guide

The details behind the [README](../README.md): how exercises judge timing, what score import supports, and how fingering works.

## Panels

The menu button at the top left (☰) shows or hides each panel, including **Practice**, the 88-key piano, and Progress. On a first visit, **Device storage**, **Free play**, **Fingering tools**, Progress and the sound views are hidden. The crossed-out eye in a panel's heading (**Hide**) hides it too, and selecting the heading closes or opens the panel. Audio and the grand staff always stay. The browser remembers your panel choices and the options you set in the panels for your next visit. The title **PianoER** at the top loads the page again.

## On-screen piano

Tap or click the keys of the 88-key piano to play. They also light up while notes from your MIDI piano sound. Open **Options** in the panel's heading to show all note names, all names with octave numbers, or just numbered C keys. Labels start off, and black keys use sharp names. The chosen labels stay visible when you close the options and on your next visit. When the piano is wider than the screen, as on a phone, it starts around middle C and moves to the keys of each exercise or score you open. The arrows move it by an octave, or by the keys in view when fewer fit, and the text beside them names those keys. **Key width** makes the keys 1.5, 2 or 2.5 times as wide, so they are easier to hit with a finger. They keep their height, and the piano stays where it was, with fewer keys in view. It starts at 1×, and your choice is kept for your next visit. On a phone both stand under the keys, on wider screens in the panel's heading. **Highlight next keys** lights the keys to play while you practice a score and in exercises. It starts off, and the same choice carries across scores, exercises, free play and review. **Color keys by note** gives each of the 12 notes of an octave a saturated color, repeated in every octave. The hues follow those of the note-length bars on the staff (see **Note lengths** under [Display options](#display-options)), with greater contrast on the keys. Note names use dark or white text for readability. It starts off too. Pressed keys and the next keys to play keep their own feedback colors.

## Sustain pedal

The sustain pedal of a connected MIDI piano works in free play, score practice and exercises.

- **Sound:** while the pedal is down, a note sounds on after you let go of its key, also one played on the on-screen piano. Playing the same key again ends the earlier note. With the **MIDI piano** sound the piano sustains its own keys, and the app only holds the on-screen ones for it.
- **Grading:** you may let go of a key early while the pedal holds its note: it is **Too short** only if the sound ended too early. **Too long** is still about the key alone, so using the pedal is never too long. In **Wait for me** and exercises, a note let go early gets its grade when the pedal comes up, or at your next key if it has sounded long enough by then. After the last note, let the pedal up to finish. Whether you use the pedal where the score asks for it isn't graded.
- **Staff and keys:** lit keys, free play and the bars of **Play along** show how long you held the keys, not the pedal.
- **Scores:** [playback follows written pedal signs](#what-musicxml-import-covers), and [**Pedal the whole piece**](#practicing-a-score) keeps pedalling where a score only says "Ped." once. Your own pedal has no effect on a playing score.

The pedal is either down or up: half-pedalling isn't followed, nor are the soft and sostenuto pedals.

## Practice

In **Practice**, choose **Note reading**, **Scales**, or **Chords**. Each activity keeps its own setup, mode, pacing, and tempo, also for your next visit. Changing tabs shows a different setup. The current exercise stays on the grand staff until you start another one or end it. Restarting after playing a key or loading a score during an exercise asks for confirmation. **Retry**, review, and automatic progression follow the exercise on the staff.

When a run ends, the header above the staff shows its result, for example "7 of 8 right", and "Level 1 passed" when it completes a level of a [guided path](#progress).

Ten seconds after a run ends, the next exercise starts by itself. After a run that a guided path chose, that is the same level again until you have passed it, and then the next one. After a scale or chords you chose yourself, it is the same one again until a run is good enough to pass a level, and then the next key. To repeat the one you just played instead, open **Practice feedback** and tick **Restart the current exercise**. It does what **Retry same notes** does. The field after each of the two options sets its wait, from 1 to 600 seconds. A new number starts a countdown that is already running over from that number. Ticking one of the two options unticks the other, and with neither ticked the finished run stays on the staff. **Stay here** in the panel, or on the countdown at the top of the staff, stops it for one run. Both options apply to all three activities.

The name of the score or exercise stands over the grand staff. A score also shows its opus or work number if its file has one, its length, and its key if the ending makes it clear. In free play the space stays empty.

The grand staff header shows a run's count-in, its latest grade, the accuracy at the end, and a start or end button. **Play score** becomes available when a score is loaded and audio is enabled. An import can be played before you save it. It pauses or resumes playback, and the square stop button ends playback. In free play the same button is available once you play something: it clears the staff and silences everything the app plays, also notes held by the pedal and the metronome. Your next key starts at the beginning of the staff again. Set the tempo directly in the BPM field or use the minus and plus buttons; on a phone, upright or on its side, both are in **Staff view**, and in full screen beside **End exercise** while an exercise is on the staff. Select the metronome beside the tempo to start or stop the click; on a phone it stands in the header's top right corner. Its arm reaches one side on every beat, and its weight lights up amber on beat 1 and cyan on the others. It follows every click: the manual one, the count-in, a timed exercise and **Play with click**. Started during a **Play along** run of a score, it clicks the run's own beats, with beat 1 on the barlines. While a score plays, you can't start or stop it here. If your device asks for reduced motion, the arm stands still and the weight only lights up. Turn the metronome off in **Staff view**, and open **Timing & metronome** for its sound, its volume and how well your playing lands on the beat. **Play along** and **End practice** control the timed run of a score from the staff. The **Color key** explains the marks on graded notes: a check for correct, a cross for wrong pitch, a left or right wedge for early or late, a short or long end tick for hold errors, a dashed head for missed and a plus for extra. In note checking a wrong key appears beside the target with its accidental and stays visible after release until the next key.

### Note reading

Start with plain reading and add rhythm, timing, and duration as you go. **Start** names and uses the selected settings. **Start recommended** plays the next level of the guided path for reading and leaves your settings as they are. Play on a MIDI keyboard or the on-screen piano. If the staff is off screen when you start, the page scrolls to it, and to the on-screen piano as well if both fit. On a touch screen, it also moves down to the piano's keys if they are cut off below the staff and both fit.

- **Patterns:** random, melodic, or fixed-interval.
- **Ranges:** five-note, octave, key-signature, ledger-line, accidental, and chord (triad inversions), in the order of the guided path. The list shows a picture of each range, in the style of the guided path. The picture of the one you choose stands above **Start** and follows the staff, mode and rhythm you set.
- **Rhythm:** quarter notes only, basic 4/4, 2/4, 3/4, extended 4/4, 6/8, or syncopated 4/4.
- **Length:** 16 notes at first.

In a key with sharps or flats, every random or melodic line contains all of them, and a melodic line ends on the key note.

After a run, the review separates pitch, timing, and missed-note issues and can build a focused retry (**Retry missed notes**). The optional [guided paths](#progress) pick the next exercise from your progress history.

Choose **Note names**, **Simple note names**, **Fingering**, **Simple fingering** and **Note lengths** in **Staff view** before or during an exercise, or in review. These choices apply to scores and exercises alike. All five are off until you turn them on, so you start by reading without those hints. Only **Fingering** starts on for scales and chords, where it is part of the exercise. The app remembers that choice apart from the one for note reading, scores and free play. Use **Options** on the 88-key piano for next-key highlighting and **Practice feedback** in the exercise panel for coach hints. **Note lengths** draws each note's length as a colored bar, including in review. In **Play along** a note's bar lights up and fills behind the red cursor while it plays. In **Wait for me** it fills from the moment you press the right key until you let go, at the exercise's tempo, so a full bar means you held the note for its written length. After you let go, the part you held stays filled until your next right key. A finished row stays until you let go of its last key or press the next one, so you can see that note fill too.

### Scales

**Scales** holds the 12 major, 12 natural minor, 12 harmonic minor, and 12 melodic minor scales. Choose **Major**, **Natural minor**, **Harmonic minor** or **Melodic minor**, then a key: the key buttons go round the circle of fifths, and each shows its key signature. Switching between major and minor keeps the key signature, so C major becomes A minor and D major becomes B minor; F♯ major (six sharps) pairs with E♭ minor (six flats). Switching between the minors keeps the key. Choose the right hand, the left hand, or both, choose one or two octaves, then select **Start scale**. Each one runs up and back down in even quarter notes, with its key signature and fingering. Turn **Fingering** off in **Staff view** to play without the finger numbers.

A melodic minor scale raises its sixth and seventh notes on the way up and lowers them again on the way down. In A minor you play F♯ and G♯ going up, then G and F coming down. The staff prints a sign where the way down cancels a raised note.

With **Both hands**, the hands play the same notes, each on its own staff. **Hands apart** sets the distance: **1 octave**, as ABRSM exams ask, or **2 octaves**. Over two octaves at 1 octave apart, the left hand would climb into the treble staff, so its top octave is written an octave lower under an **8va** line: play those notes an octave higher than written. In a row with that line the staves stand a little further apart, to keep room for the note names and fingering around it. At 2 octaves apart no 8va is needed. In **Wait for me**, hold both keys down together to move on. One hand alone doesn't count.

**Both hands, divergent** and **Both hands, convergent** play the scale in contrary motion: one hand goes up while the other goes down, each with its own fingering. Divergent starts both hands on the same tonic, as ABRSM's contrary-motion scales do, moves them apart over the chosen octaves, and brings them back. Convergent starts them that far apart and brings them together on that tonic, then back out. Where the hands meet they share one key, so one press answers both. In a melodic minor scale, each hand raises the sixth and seventh notes while it goes up, so one hand can play F♯ and the other F. **Hands apart** doesn't apply to either.

A scale uses its tab's mode, pacing, and tempo, and gets the same review, retry, and history as any exercise. Afterwards **Next scale** moves to the next key of the same type, in circle-of-fifths order, and so does the automatic next exercise after a good run, unless you chose to restart the current one. If you change the scale, the hands, or the octaves first, it plays your new choice instead. One octave counts toward the **Scales** path when the scale and the hands are one of its levels: in **Pitch only** for most of them, and in **Pitch + rhythm** for the ones on a steady beat. **Both hands** counts one octave apart. **Rhythm only** is available in **Note reading**.

The scales are built into the app, so they work offline and never appear among your saved scores.

Sources:

- **Keys:** the scale requirements of the [ABRSM Piano Practical Grades syllabus](https://www.abrsm.org/sites/default/files/2024-06/Piano%202025%20&%202026%20Prac%20syllabus%2020240524_access.pdf), which name these 12 major and 12 minor keys.
- **Notes:** the step patterns in Open Music Theory, [major](https://human.libretexts.org/Bookshelves/Music/Music_Theory/Open_Music_Theory_2e_(Gotham_et_al.)/01%3A_Fundamentals/1.12%3A_Major_Scales_Scale_Degrees_and_Key_Signatures) and [minor](https://human.libretexts.org/Bookshelves/Music/Music_Theory/Open_Music_Theory_2e_(Gotham_et_al.)/01%3A_Fundamentals/1.13%3A_Minor_Scales_Scale_Degrees_and_Key_Signatures). The melodic minor also follows Robert Hutchinson's [Music Theory for the 21st-Century Classroom](https://musictheory.pugetsound.edu/), pages 11 and 13 of the PDF edition.
- **Octaves:** the ABRSM syllabus above asks for one octave at Initial Grade, two octaves from Grade 1 to Grade 5 (Grade 1 still plays C major hands together over one), and four from Grade 6. Its scale rules say the hands play one octave apart when together.
- **Contrary motion:** the ABRSM syllabus above, whose contrary-motion scales start with the hands on the tonic in unison, over a fifth at Initial Grade, one octave at Grade 1, and two octaves from Grade 2. Convergent is the same scale started from its far ends. For minor keys the syllabus asks for contrary motion in the harmonic form only; the app plays the natural and melodic forms the same way.
- **Both hands an octave apart:** the [ABRSM piano specification](https://www.abrsm.org/sites/default/files/2026-06/Piano%20Practical%20Grades%20Qualification%20Specification%202027%20&%202028.pdf), whose hands-together scales are played one octave apart.
- **Fingering:** the piano proficiency packets of [Utah Valley University](https://www.uvu.edu/music/docs/students/group-piano-1-proficiency-exam-packet.pdf) and [Arkansas Tech University](https://www.atu.edu/humanities/music/docs/ATU%20Piano%20Proficiency%20Packet%20-%20updated%207-2025.pdf), which agree on every major and harmonic minor scale. Their charts run two octaves, and the second octave repeats the first one's fingering. Natural minors use the harmonic minor's fingering, except G♯ in the left hand, which follows [Robert Kelley's chart](https://robertkelleyphd.com/home/scalfing.htm). Melodic minors take Kelley's fingering on the way up and the natural minor's on the way down; the fourth finger falls on the same keys as in the [University of Miami's chart](https://www.cs.miami.edu/~burt/music/finger-charts.html). Other fingerings are also taught, and ABRSM accepts any that works.

### Chords

In **Practice**, open **Chords** and choose a chord pattern, a key or root, and a hand. Starting with **Major cadence** in **C** gives you C major → F major → G major → C major (I–IV–V–I). The minor cadence ends with a major V before returning to minor i. In A minor, that V is E major, spelled E–G♯–B. The **Pop progression** uses I–V–vi–IV. [ABRSM Music Theory syllabus](https://www.abrsm.org/sites/default/files/2024-01/music-theory-syllabus-outline-grades-1-5-from-2020.pdf), [Multimodal Musicianship](https://pressbooks.macalester.digital/multimodalmusicianship/chapter/harmonic-function-cadences/), [Open Music Theory on four-chord patterns](https://human.libretexts.org/Bookshelves/Music/Music_Theory/Open_Music_Theory_2e_%28Gotham_et_al.%29/07%3A_Popular_Music/7.09%3A_Four-Chord_Schemas).

**Major cadence, nearest keys** plays the same four chords without jumping: each chord keeps the note it shares with the one before, if there is one, and the other fingers move to the nearest keys. From IV to V, which share none, the hand moves down while the bass moves up. In C the right hand plays C–E–G, C–F–A, B–D–G and C–E–G. With **Both hands** the left hand plays the roots C, F, G and C, so the chords sound like the plain cadence. One hand alone plays the F and G chords as inversions. [Hutchinson's textbook](https://musictheory.pugetsound.edu/) covers this way of connecting chords on pages 379 and 380 of the PDF edition.

A triad has three notes. For a single C triad, try C–E–G (major), C–E♭–G (minor), C–E♭–G♭ (diminished), or C–E–G♯ (augmented). Each chord occupies one measure. Play all three keys together, then release them before the next chord. Turn on **Highlight next keys** for a visual guide. [Open Music Theory on triads](https://viva.pressbooks.pub/openmusictheory/chapter/triads/).

**Play as** chooses between **Chords**, which asks for the three keys together, and **Arpeggios**, which asks for the same notes one at a time: up through the chord and back in quarter notes, C–E–G–E for a C major chord. It works with every chord pattern, key and hand. The hand stays where the chord puts it, so the fingering is the chord's. With **Both hands**, the left hand holds its note for the whole measure while the right hand plays the arpeggio. Robert Hutchinson's [Music Theory for the 21st-Century Classroom](https://musictheory.pugetsound.edu/) describes arpeggios over a bass line, and arpeggios that go up and back down through a chord, on pages 171 to 173 of the PDF edition.

The diminished and minor patterns use the roots of the minor keys, so you get C♯ and G♯ where the major patterns have D♭ and A♭.

**Major inversions** and **Minor inversions** take one triad through root position, first inversion, second inversion, and back down. In C that is C–E–G, E–G–C, G–C–E, E–G–C, C–E–G. The panel names an inversion by its lowest note after a slash: C/E is a C major chord with E at the bottom.

Choose **Both hands** to add the chord's root in the left hand while the right hand plays the triad. For the inversions, the left hand plays the triad's lowest note. In C major, play C3 in the bass together with C4–E4–G4 on the treble staff. Use a MIDI piano or multitouch on the on-screen **88-key piano** to play all four notes together. [Royal Conservatory keyboard-style chord progressions](https://teacherportal.rcmusic.com/getattachment/ca8bb6d9-8334-4eef-b876-c8e1f17afaea/rcm-musicianship-addendum-2024.pdf#page=25).

For one-hand practice, use a MIDI piano or multitouch on the on-screen piano.

With **Fingering** on in **Staff view**, as it is at first, every chord shows the usual fingers for its hand. They are the same in every key: 1-3-5, 1-2-5 and 1-3-5 for the right hand's root position, first inversion and second inversion, and 5-3-1, 5-3-1 and 5-2-1 for the left hand's ([Pianote on chord inversions](https://www.pianote.com/blog/how-to-practice-chord-inversions/)). With **Both hands**, the left hand's single notes get fingers that keep the hand in one place: 5 on the lowest note, and the finger that lies over each of the others.

The exercise uses the selected pitch mode, pacing, and tempo. Review and retry work as in the other exercises, and **Next key** continues the selected pattern around the circle of fifths. A run counts toward the **Chords** path when it is one of its levels, in **Pitch only** for most of them and in **Pitch + rhythm** for the ones on a steady beat. The first sixteen levels ask for whole chords. The last four ask for arpeggios: I–IV–V–I in C with the right hand, the left hand and both, and then on a steady beat. Starting a level sets **Play as** for you, and arpeggios don't count toward a level that asks for whole chords, or the other way round.

## Timing

Timed exercises have an adjustable tempo and a click, which the metronome above the staff shows. **Metronome** beside the tempo turns the click off for the exercises, also in the middle of one. In **Play along**, **Count-in only** keeps the measure before the start. The timing is graded the same without the click.

You can set both above the grand staff too, also in full screen. During an exercise the tempo there is the same one as in **Practice**, and in 6/8 it counts dotted quarters.

- **Tempo:** in **Pitch only** it sets the metronome and nothing else. In a timed exercise in **Wait for me**, what you set before your first key is the tempo of the run. In the middle of a run, a new tempo starts the same notes again, with a new count-in in **Play along**, like **Retry same notes**. In review it is for the next run. In an exercise of a guided path it holds for this run and the next, and your own settings stay as they are.
- **Metronome:** select it before your first key in **Wait for me** to hear the tempo. The beat nearest to that key is then beat 1 of the run, and the modes with rhythm grade the key against it. If the metronome is still, your first key is beat 1. During a timed run a press turns the click off or on, as **Metronome** in **Practice** does, and the run and its grades go on.

**Metronome** in **Staff view** is the main switch. While it is off nothing clicks: no exercise, no count-in, no score and no metronome you start yourself, on this device or on the MIDI piano. Runs, playback and grading go on, and the other metronome controls wait until you turn it on again.

- **Wait for me:** nothing counts or clicks until you play, unless you start the metronome yourself. Your first correct key sets the beat grid at that note's written position, so reading time never counts as lateness, and the click starts on that grid. The exercise waits at each note for the right key.
- **Play along:** counts in one measure, keeps time, and records missed or extra notes. A score that starts with a pickup is counted in for a measure and the beats before the pickup: 1-2-3-1-2 in 3/4 with a pickup of one beat. So beat 1 falls on the first full measure.

A timing gauge above the staff shows how far off the beat your latest notes landed.

How Pianoer judges a key:

- The click never moves once it starts. The grading anchor owns it for the whole run, so changing controls can't re-phase it mid-exercise.
- Each key is judged against the nearest matching position within a main beat, at most half a beat early or late, keeping the note's written subdivision.
- A chord is one event, timed by its first key. A key that follows within 150 ms belongs to it; a later one is judged by itself. A late chord is one mistake, however many keys it has.
- In 6/8 the main beat is a dotted quarter. The metronome swings twice per bar and lights up less for the eighth notes between, and both main beats get visual and audible emphasis.
- A key that lands a whole number of main beats away from the previous key (a held note cut short, a skipped beat, a pause) is a wrong beat. The note turns early/late orange and counts as a timing mistake, and the gauge and the review say "a beat late" or "2 beats early". **Wait for me** in a loaded score has no gauge, so a message at the top says it there.
- If you stay a whole beat behind, Pianoer marks it once, where you slipped. Playing on the wrong subdivision counts as a timing error on every note.

Score playback can share the same click anchor.

With **MIDI piano** selected in **Audio**, the metronome click goes to the piano as short high notes (with the same accents as the usual click) instead of this device's speakers.

## Scores

### Formats

- **MusicXML** (`.mxl`, `.musicxml`, `.xml`) works offline. Export one score without image links or attachments. The expanded score in a compressed file must fit within 10 MiB.
- **JPEG, PNG, and PDF** need the hosted app, which converts them with Audiveris. See [Image and PDF import](#image-and-pdf-import).

Open **Import** in the **Scores** card and drop a file on **Import your score**, or click it (tap it on a phone) to choose one. A file dropped anywhere else on the page is ignored. The browser rejects files over 10 MiB before parsing or recognition.

While a file is being imported, the box shows a spinner with the file's name, and the box and the settings for AI review can't be used. An image or PDF can take a while, so its box also has a **Cancel** button. [Keep practising meanwhile](#importing-while-others-do). The result appears under the box, with anything to check, until you save the score or open another one. If an AI review lists changes to make by hand, that list stays after a save, until you open another score.

An imported score is on the staff but not in your library yet. An amber message at **Save score** says **Not saved yet** until you save it. After each save, the button shows a check mark for two seconds. An import with AI review saves its versions by itself.

### What MusicXML import covers

Import takes one part with one or two staves, or two single-staff piano parts. Playback and grading use sounding pitch; the staff shows written position, including supported octave-shift brackets.

The grand staff draws dotted values through 128th notes, tuplets, chords, beam groups, key signatures, time-signature changes, the C and cut-time signs where the file asks for them, ties, rests, grace notes, tremolos, and these marks: fermata, staccato, tenuto, accent, staccatissimo, trill, turn, mordent, accidental marks, slurs, arpeggios, and glissando/slide.

Tuplets that no beam of their own holds together get a bracket. Marks that belong to the music rather than to one note stand in their own rows: tempo words, metronome marks, rehearsal marks, segno and coda signs, and chord symbols above the staves; dynamics, hairpins, and expression words between or below them; pedal signs at the bottom. A pedal held over a page shows its sign in parentheses at the start of the next one.

Playback strikes grace notes just before their main note, which stays on its beat. They last a tenth of a second each, or less after a short note, and take that time from the note before. In practice they are optional: playing them is no mistake, leaving them out costs nothing, and they aren't counted. Tremolos are for reading only: playback holds one as a plain note, and practice doesn't expect the repeated strokes. A score saved before the app could draw tremolos or the C and cut-time signs shows them after you import its file again.

Playback follows the pedal signs: the notes let go under one, on both staves, sound until the pedal comes up, and a pedal change ends them. A "Ped." without a release holds until the next one, but no longer than its own measure, unless it is the score's only pedal sign and [**Pedal the whole piece**](#practicing-a-score) is on. A pedal ends at a repeat or jump. Words such as "con pedale" are not followed.

Time-signature changes at measure boundaries preserve the written bar lengths. Numeric tempo changes and recognized tempo words are retained in the score and its MusicXML export, with warnings that practice still uses the opening tempo, and that its count-in uses the opening meter. **Play with click** and the click of **Play along** follow the written meters, with beat 1 on the bar lines after a pickup too. Import fails with a readable error on more than two staves in total, cue notes, mid-measure meter changes, stem values `none`/`double`, and other musical content it can't represent. It reports presentation and practice limitations as warnings.

### Repeats, endings and jumps

Pianoer draws repeat signs, ending brackets, segno and coda signs, and words such as "D.C. al Fine" as saved. In the browser, playback and score practice follow them by default; turn off **Follow repeats and jumps** to play the selected range straight through.

| Mark | What Pianoer does |
|---|---|
| D.C., Da Capo | Goes back to the beginning. |
| D.S., Dal Segno | Goes back to the nearest segno sign before it, or to the one the file names. |
| al Fine | On the way back, ends at the Fine. |
| al Coda | On the way back, leaves at To Coda and goes on at the coda sign. |

- Each D.C. and D.S. is taken once, after the repeats of its measure. One without "al Fine" or "al Coda" takes the first Fine or To Coda it meets, unless that belongs to another jump, and otherwise goes on to the end of the piece.
- After a D.C. or D.S., repeats are not taken again and the last ending is played. "Con repetizione" or "with repeats" after the words takes them again. The coda's own repeats always count.
- D.C., D.S., To Coda and Fine act at the end of the measure they stand in, wherever in it they are printed, and their words are drawn up to its barline, or a little before it when the next measure starts with a mark of its own, such as a coda sign. Segno and coda signs stand for the start of their measure. A Fine in the middle of a measure therefore plays that measure to its end.
- The wording has to be a standard one. A longer sentence, such as "Menuetto D.C.", is drawn but followed only when the file also marks the jump for playback. A jump that names a missing segno, Fine or coda is listed as "jump instruction" under **Simplified on import**. A D.S. without a segno is not taken; without the Fine or coda the piece goes on to its end.
- Pianoer follows a repeated section only when its start and last backward repeat are inside the selected range, and a D.C. or D.S. only when it, the measure it goes back to and its coda are.
- If you pick another meter, repeats, endings and jumps stay only when every one of them still lands on a barline. Otherwise none is drawn or followed, and saving keeps the score in its own meter so you lose none.
- Scores you saved earlier are followed too, by their printed signs and words. Import the file again if its jumps are marked for playback only.

### Practicing a score

Choose the shared measure range under **Passage** and pick both staves, treble, or bass separately under **Playback** and **Practice** in **Loaded score**. The info icon in the card heading opens the practice guidance. Expand **Practice results** once grades are available to see the individual verdict counts. You also get random measures, a tempo cursor, and, in the browser, an adjustable page size.

There are two ways to practice, with the same names as in the exercises. **Wait for me** needs no button: play, and the score waits for each right note. **Play along** above the grand staff counts you in and keeps time.

**Note checking** decides what is graded in both:

| Note checking | **Wait for me** | **Play along** |
| --- | --- | --- |
| **Pitch only** | The right keys, in order | The right keys. Early and late ones count as correct |
| **Pitch + rhythm** | Also when you press them, counted from your first right key | Also when you press them |
| **Pitch + hold**, with or without the cursor | Also how long you hold them | Also how long you hold them |
| **Pitch + hold + rhythm** | All three | All three |
| **Off** | Nothing | The right keys, as in **Pitch only** |

In **Play along** the cursor never waits. A key counts for its note from when the note before it is due (at least one beat ahead) until the cursor reaches the next note on the same staff, or a full beat after it was due, whichever is later. When your timing is graded, a right key in that range but more than the **On-time tolerance** off is **Early** or **Late**. A note turns **Missed** only when that range has passed.

The grades stay on the staff after a run, also when you end it early, until you play again. In **Wait for me**, a red ring marks each note you first played a wrong key for. After a run with mistakes, a button at the top of the staff, such as **Practice measures 3–4**, selects the neighboring measures with the most mistakes. It is left out when that would be the whole passage. After **Play along** it also starts the next run. Choose **From measure** and **To measure** under **Passage** to go back to the whole piece.

How long you hold a key is judged the same in both kinds of practice, and in the exercises: letting go before half of the note's length is **Too short**, and holding past one and a half times its length is **Too long**. The [sustain pedal](#sustain-pedal) can hold a note for you. A staccato note is never too short and a note under a fermata never too long.

- **Pitch + hold with cursor** checks pitch, order, and release duration. The red cursor moves at the selected BPM and waits at each onset until you play the note or chord. You can play the next prompt early or take extra time to find the keys. Each hold is measured from the moment you press its key.
- **Metronome** sets when you hear the click in **Play along**: **On** from the count-in to the end, as at first, **Count-in only**, or **Off**. It needs **Metronome** on in **Staff view**.
- **Repeat passage** starts the passage again after every run, right or wrong, until you end it or turn the option off. In **Play along** the next count-in stays on the beat, and the grades of the last run stay on the staff until it is over. In **Wait for me** they stay until your next key.
- **Pedal the whole piece**, under **Playback**, appears when a "Ped." without a release is the only pedal sign of the score. That usually asks for pedal to the end. While the option is on, as it is at first, playback and the other staff in **Play along** keep pedalling from the sign on, with a new press at every measure and when the left hand moves to a new chord. The app guesses the chords from the left hand's notes, a beat at a time: a beat whose notes don't fit one chord with those since the last press gets a new one. So a few presses can come too early and end notes that belong together, or be missing where the chord changes within a beat. With the option off, the pedal is held to the end of the sign's measure only. You can change it while nothing plays.
- **Hear other staff in Play along** appears when **Practice staff** is Treble or Bass. From beat 1, after the count-in, the app plays the staff you are not practicing in time with the run: same tempo, measures, repeats, endings, and jumps, with the selected sound (**This device** or **MIDI piano**). Only your staff is graded, and the on-screen keyboard lights only your keys and the next-key hints. **End practice** stops it; a retry or a repeat starts it again from the top. **Wait for me** never plays it. When enabled, **Other staff volume** (Quiet, Medium, or Full; Medium at first) sets how loud it plays; on the MIDI piano a quieter setting sends softer notes.
- When a timed run has finished, pressing any key on your MIDI piano starts it again. That key is neither played nor graded.
- During **Play along** each key you press draws a see-through bar at its pitch, from when you pressed it to when you let go, on the same time axis as the beat lines. A held key's bar grows with the cursor. **Play along** always shows the note length bars, whatever **Note lengths** is set to. Compare the solid edges with the written note's length bar, not its head: heads are not on the time axis, so a key pressed right on beat 1 starts at the barline, left of its head. A key played for a written note is blue and sits at that note's height. Any other key is red and sits at its own pitch, with red ledger lines when it is off the staff. When its line or space alone would read as another pitch, a sharp, flat, or natural sign stands before the press. The bars stay after a finished run until you start again.

### Display options

Open **Staff view** next to **Color key** above the Grand staff. It holds the appearance settings for the view on screen, including **Metronome** to turn it on or off everywhere and **Measures per page** for scores and exercises. On a phone, each switch has its own row, followed by the **Staff theme** Light/Dark choices, **Staff size**, Measures per page for scores and exercises, and Tempo. The left and right chevrons beneath the notation move between measure pages. Their hover labels are **Previous measure** and **Next measure**. The browser remembers these settings for your next visit, like the options in the other panels. The selected measures, meter and tempo of a loaded score are not among them: opening the score again starts from its own.

The icon under the staff's bottom right corner (**Full screen**) gives the grand staff the whole screen. The same icon (**Exit full screen**) or **Esc** brings the page back where it was. Both rows fit on the screen at once, with larger notes than on the page unless the music or **Fixed staff height** needs very tall rows. One line under them holds the playback and practice buttons, **Staff view**, **Color key** and the arrows; an upright phone needs two lines. The tempo and the metronome stand there too. On a phone an exercise has its tempo in the place of **Play score**, and scores and free play have theirs in **Staff view**. A run or a playing score goes on through the switch. Your MIDI piano still plays, but the on-screen piano doesn't show. On a phone on its side there is room for one row, so the row you are playing takes the place of the other one. Set **Staff size** in **Staff view** to 50% to see both. A browser without full screen, such as Safari on an iPhone, fills its window with the staff instead.

- **Beat lines** (off by default) draw gray lines at the beats inside each measure, in scores and in note-reading exercises. The red cursor follows the same time axis.
- **Staff size** (100% by default) makes the staff smaller or larger: 50%, 75%, 100%, 125% or 150%. Notes, names and fingering grow and shrink with it, on the page and in full screen, in free play, scores and exercises. You can change it while a score plays or a run is on. A smaller staff shows more at once: at 50% an upright phone shows whole rows without moving sideways, and a phone on its side shows both rows in full screen. In full screen a staff above 100% takes the place of the second row where two no longer fit, and a row never gets higher than the screen.
- **Note names** and **Fingering** (off by default, but **Fingering** is on for scales and chords) show pitch names and available fingering numbers. Where notes stand too close for names in one row, the names take turns in several rows, each under its own note. Fingering labels can also take turns in rows. Simple fingering stacks the digits of each chord in pitch order and shows them only once for consecutive identical notes or chords with the same fingering in a measure. Labels that have no room are left out. Fewer **Measures per page** make both larger and bring those numbers back. Their settings carry across free play, scores, exercises and review; **Fingering** has one for scales and chords and one for everything else.
- **Simple note names** (off by default) shows the names without their octave (C and F# instead of C4 and F#4), and names a note that repeats only the first time it comes in a measure. The same letter in another octave or on the other staff is another note and has its own name. This leaves more room for the names that stay. It is available while **Note names** is on.
- **Note lengths** (off by default) draws a colored bar behind each written key press, ties included. A note keeps its color across octaves, and repeated strikes of one key alternate shades. While a note plays, its bar lights up and fills behind the red cursor with a stronger shade: darker in light mode, brighter in dark mode. **Play along** in a score shows the bars and lights them up even when this is off, but fills them only when it is on. In **Wait for me**, each bar fills from the moment you press its key, even when the score cursor is waiting.

### Saved scores

A new library starts with five scores, from very easy to very hard: *Ode to Joy*, Beyer's Op. 101 No. 38, Burgmüller's *Arabesque*, Czerny's Op. 299 No. 1 and Chopin's *Revolutionary Étude*. They behave like scores you saved yourself. Any you delete stay deleted. A library that already holds scores doesn't get them. [ATTRIBUTION.txt](../Pianoer.Web/wwwroot/scores/ATTRIBUTION.txt) lists their sources.

Select a score to open it. The page then scrolls up to the staff. A score from a file leaves the page where it is, so that you can check the import and save it.

The browser keeps a local library in IndexedDB. Save, update, load, rename and delete work offline. Renaming keeps the saved time. If another tab changed a score, reopen it before saving.

Select the ellipsis beside a score to open **Score actions**, where you can download, rename or delete it.

Drag the grip under the list to make the list taller or shorter, or focus the grip and press the up and down arrow keys. The browser remembers the height for your next visit.

Download the original MusicXML source when it is stored, including normalized recognition results. Editing a score preserves that source. Scores without a source are exported as compressed MusicXML from the saved notation. Deleting a score affects this device. If it is open, it stays on the staff until you unload or replace it. Existing backup files and legacy server records remain.

## Image and PDF import

Choose a clear, upright photo or scan of a piano score. Crop out illustrations, shadows and surroundings. Each page needs visible staves with barlines: a grand staff, or a melody on a single staff. Leave some space around a single line, as images less than 80 pixels high are refused. Remove cover sheets and blank pages, and split PDFs longer than 20 pages. The server screens every page before either recognizer runs. If one fails, try a clearer scan or export MusicXML.

The hosted app converts JPEG, PNG and PDF files with Audiveris. The local check looks for printed music and large picture regions. It can miss inappropriate drawings or reject valid music. Only import files from sources you trust.

Recognition is approximate. Check pitches, rhythm, and fingering before you rely on playback or grading.

- A PDF of up to five pages is read at two resolutions at once, because neither is better for every score, and the reading with fewer problems is kept. If measures in it are still too long, it is read once more with unmarked triplets allowed. That takes up to three times as long as one reading: 12 to 50 seconds for the one-page test scores. A longer PDF, or one whose pages the app can't count, is read once.
- The app then compares the score with its pages. A PDF made by notation software places every symbol exactly, so the app corrects the pitches from it. On a scan or photo, it can only see that something as large as a notehead was not read. Either way, it puts a missed chord back where its staff would otherwise be silent, and adds notes that Audiveris recognized but couldn't time if a rhythm fits them.
- A short measure that completes a pickup stays short. Any other measure whose notes don't add up, or in which a staff has neither a note nor a rest for a while, gets the rhythm closest to what was read that fills it and lines up the notes printed above each other. If nothing fits, or several rhythms fit equally well, the app takes the measure from one of the other readings, if it adds up and lines up there. Otherwise it stays as read. When more than half of the measures don't add up, the time signature is probably misread and none is changed.
- **Simplified on import** names the measures that still don't add up, the ones whose notes or rhythm the app repaired, and the ones that lack a note or accidental the page seems to print ("measures 4, 10 may be misread"). It also names any measure Audiveris lost or clef it couldn't read. Check those first. Measures where only pitches were corrected from the PDF aren't named. A measure that isn't named can still hold wrong notes, above all on a scan or photo, where nothing confirms the pitches.
- A key change at the start of a line that only one staff has is taken as a misreading and removed, and the notes it changed get their pitch back.
- Saved scores aren't read again. Import the PDF again to get a better reading.

### Importing while others do

The server reads one PDF and one image at a time. If others were faster, the box says **Waiting in line…** and how many are ahead of you. An image waits only for other images, and a PDF only for other PDFs. Everybody gets a turn: a visitor with several imports doesn't go before you with all of them. **Cancel** gives up your place. So does closing or reloading the page, or a phone that is locked for more than about two minutes.

You can practise while you wait. If the import finishes during an exercise, a practice run or playback, or while the score on the staff has unsaved changes to its fingering, the staff stays as it is. The message at the top and the **Scores** card say that the score is ready, and **Open score** opens it. It waits there until you close the page or the next import is ready, and only AI review saves it by itself. Otherwise, a finished import opens at once.

One browser can import one score at a time. There is also a limit for everybody on the same internet connection, and one for the whole line. If you meet one, the app says so. Try again a few minutes later.

On the hosted site, an import ends when reading the score takes more than five minutes or too much memory. The wait in the line doesn't count. The app then says so: import fewer pages at a time, or an image of part of a page.

### Alternate recognizer

When Audiveris can't read an image, for example because it misses a staff, the app offers **Try alternate recognizer (slower, less precise)**. It runs [oemer](https://github.com/BreezeWhite/oemer) on the server. You start it yourself; it never replaces an Audiveris result, and it takes images only, not PDFs. Setup: [docs/make.md](make.md#alternate-image-recognizer-oemer).

- A run takes minutes on a CPU: about three for a five-system page on 16 cores.
- The server repairs oemer's MusicXML before import and lists measures whose notes don't fill their bar as "may be misread" under **Simplified on import**. It can't catch every error, such as a whole note read as a whole rest.
- oemer reads one grand-staff part, ignores octave-shift lines, dynamics, and pedal marks, and sometimes splits or misreads rests and rhythms. Treat its result as a draft.

### AI review

For optional corrections, open the trusted HTTPS app, open **Import** in the **Scores** panel and enter a dedicated, spending-limited OpenRouter key. Select **Use for one hour** for this visit. To keep it across restarts, tick **Remember on this device** and select **Save key**. Anyone using this browser profile can spend your credit. Access ends after 90 days of inactivity or one year in total. **Replace** changes the key. **Forget** removes the remembered key from the server.

Tick **AI review for imports** before choosing a file. If there is no key yet, **Enter key** focuses the key field just below. Each review sends screened page images and recognized MusicXML to OpenRouter and can cost credit. See [AI image review](ai-image-review.md).

## Fingering

Turn on **Fingering** in **Staff view** to see it. It uses hand prefixes (R or L) and combines the digits for each chord above its staff. Turn on **Simple fingering** as well to read conventional piano fingering. The digits 1–5 sit above the right-hand notes and below the left-hand notes, in pitch order for chords. This follows the [Dorico piano engraving conventions](https://www.steinberg.help/r/dorico-pro/6.2/en/dorico/topics/notation_reference/notation_reference_fingering/notation_reference_fingering_general_placement_conventions_c.html).

### Editing

Turn on **Edit fingering** under **Fingering tools** (show it from the ☰ menu) to change single notes.

- **Regenerate → All fingerings** writes deterministic, ergonomic suggestions for every note, keeps the score's right- and left-hand assignments, and clears your locks.
- **Lock fingering** keeps a corrected number for the loaded score; the note list marks locked notes. Loading another score drops the locks.
- **Regenerate → Unlocked only** rewrites only the unlocked notes.
- **Alternatives** offers up to two other coherent options after a regeneration. Picking one swaps its numbers in.

Nothing is saved until you save the score. With unsaved changes to the fingering, the app asks before another score replaces this one, or before you unload it.

The generator keeps the written pitches, timing and hand assignments. If the reach profile cannot fit a chord, **Fingering tools** can suggest rolling it from low to high with the sustain pedal. It lists the locations where this is required. The suggestion is independent of **Pedal the whole piece** and respects written pedal releases and non-arpeggiate marks. The score's notation and playback timing stay as written. The generator does not make silent finger substitutions.

### Reach profile

**Reach profile** (under **Fingering tools**) stores a comfortable and a maximum thumb-to-little-finger (1–5) reach for each hand. To measure it, play C and another white key together with your thumb and little finger. Choose the widest interval that feels comfortable and the widest you can play without strain. For example, C4–C5 is an octave and C4–D5 is a ninth (an octave plus one white key).

- The unmeasured default is between a seventh and an octave for comfort, and a tenth for maximum reach. Each hand can be set independently.
- The generator estimates the other finger-pair limits from the two selected reaches using the relative comfortable and practical maximum spans in [Parncutt et al., Table 1](https://static.uni-graz.at/fileadmin/_Persoenliche_Webseite/parncutt_richard/Pdfs/PaSlClRaDe97_FingeringModel.pdf). Adjacent fingers have much less reach than thumb and little finger. These estimates are approximate, since individual finger spans also vary. [Hand span versus interval reach](https://paskpiano.org/hand-span-versus-interval-reach/) describes the distinction between comfortable and maximum intervals.
- The maximum is a hard limit for keys held together, including notes sustained from earlier. A pedal-assisted roll releases the earlier keys while their sound is sustained. Going past the comfortable span only adds cost. Leaps with a released hand stay possible.
- A key struck again while still held keeps the finger already on it.
- If no fingering fits the profile, regeneration names the measure and note and leaves the score unchanged.
- Spans saved by an earlier version retain their precise values, including fractional white-key spacings.

Imported scores, new note-reading exercises, and **Retry missed notes** all use the same profile.

## Input and sound

### Browser

- Audio starts by itself when the page opens if the browser allows it. Otherwise, your first click, tap or computer key on the page starts it. If you play a MIDI key before audio starts, a hint asks you to click or tap because browsers require an interaction on the page. **Enable audio** in **Audio** is there to try again if audio fails to start.
- Select the MIDI connection status in the header to connect or reconnect a MIDI piano. **Audio** opens the input and output device details. MIDI input reads velocity and note-on/note-off.
- Two buttons in **Audio** choose where the sound comes from. **This device** plays the app's piano sounds. **MIDI piano** plays on a connected Roland piano, with the tone selected on it. Pianos of other makes work as input only. If the piano isn't connected yet, **This device** plays until it is.
- In free play, the red line waits at the start of the staff and sets off with the first key you play. The stop button above the staff and **Clear notes** put it back there, and so does leaving a score or an exercise.
- In free play, the staves stay where they are, and move only when a very high or very low note needs the room.

The metronome has tap tempo, several sounds, and groupings for common irregular meters.

### Offline and remote use

Install the published browser client as a PWA, or bookmark its address. On the first online visit, select **Device storage** in the ☰ menu and open the panel to follow the app and piano sound downloads. Wait for **Ready** under **Offline access** before disconnecting. Close and reopen the same site offline. MusicXML import, editing, saving, playback, exercises and downloads run locally. Image and PDF recognition and AI review require the server. The development worker does not download the application.

A page that is already open keeps its scripts and piano sounds, so you can enable audio and play after the connection drops, also with `make`. The sounds (about 21 MB) download in the background once the page is up. Opening or reloading the page offline still needs the published client, on an address whose certificate the browser trusts. If you opened the site through a certificate warning, **Device storage** says that the page cannot open offline.

MIDI, rendering, and audio run in the browser connected to the piano, even when the server runs on another machine. See [remote access](remote-access.md).

## Progress

The **Progress** card says on how many of the last seven days you practised. From top to bottom it shows:

- **Next step:** the next level of one guided path, the score it takes to pass it, and your last three runs of that level. A tick marks a run that passed. **Start recommended** starts it, and the automatic next exercise repeats it until you pass it. There are three paths: **Reading**, **Scales** and **Chords**. The switch changes between them and counts the levels you have passed in each. When you open the page, it shows the path you practised least recently.
- **Weak notes:** up to five notes, each on its staff, with how often you got it right first try. **lately** is the same count over the last five runs that asked for the note, and appears once more runs than that have asked for it. A note can also be weak because you need much longer to find it than your usual time. Only note reading counts: in a scale or a chord progression you know which keys come next, and rhythm-only runs accept any key. **Drill my weak notes** starts at once and changes only the **Practice** settings it cannot run with: the pattern becomes **Random notes**, rhythm only becomes **Pitch only**, and the staff or range changes when it has none of your weak notes. It then picks the easiest range that has the weakest ones. **Practice** shows the new settings, and they stay after the drill.
- **History:** select it to open these two parts. **History**, **Charts** and **Guided path** are closed each time you open the page.
  - **Then and now:** your first runs against your latest ones, up to ten each, for pitch, on time, held and finding a note. No run is in both groups, so a skill needs two graded runs before it is compared. **Off the beat** counts your early and late notes, and **Wrong keys** names the mistake you make most often.
  - **Recent runs:** the latest five. **Show more** adds ten at a time and **Show less** goes back to five. A dash means the run did not grade that skill. **Drill** marks a run from **Drill my weak notes** and **Retry** one from **Retry missed notes**, also when you repeated it with **Retry same notes**. These runs do not count toward a level. Runs from before the app kept track of this have no label.
- **Charts:** one point for each day you practised, for note reading, scales or chords. Point at a day, tap it, or select a chart and use the left and right arrow keys to read its figures. The dashed line is the score that passes a level.
- **Guided path:** every level of the path chosen in **Next step**, in the recommended order. The **Reading** path asks for each range on the treble staff, then on the bass staff. Each path also has levels on a steady beat, in **Pitch + rhythm**, whose tempo goes up step by step. A level's picture is an example of what it asks for: clef, key and range, and, when you play on the beat, meter and rhythm. White paper means you have played the level or it is your next step, which also has a cyan ring. Dark paper means the level is still ahead. A tick marks a passed level. The three dots on a level under way stand for its last three runs, and a dot turns green for each run that passed. Three passing runs in a row pass a level for good, whatever you play later. **Retry missed notes** and **Drill my weak notes** do not count toward a level, because they ask for only some of its notes. In **Note reading**, **Retry same notes** and **Restart the current exercise** do not either, because you have just seen those notes. The same scale or chords again do count. Every run counts for the rest of the Progress card. The app could not tell such runs apart before, so an older one can still count toward a reading level. When an update adds levels, they take their place in the order and your passed levels stay passed, so your next step can be a new level before the one you were on. The order is a suggestion. You can start any exercise from **Practice**.

Before your first run, the card shows the first level of the chosen path, the notes in it, and the guided path.

The browser stores every finished session in IndexedDB. The Progress card uses the newest 100. Your passed levels stay passed when their runs are older than that, and the weak notes go back to your latest 30 note-reading runs when the newest 100 hold fewer. Automatic progress sync has ended. On upgrade, the app copies the old browser history once and reports unreadable entries. Practice can continue in memory when device storage is unavailable.

**Clear history**, above the recent runs in **History**, asks first and then clears the sessions on this device, and with them your passed levels. Existing backup files and shared legacy server records remain. Reconnecting does not restore history automatically.

## Backup and recovery

Open **Device storage** (show it from the ☰ menu) to check browser storage and request persistence. Export a `.pmb` backup of all committed scores, their sources, import identities, exercise summaries and preferences. Keep the backup somewhere you can access if browser data is cleared. Unsaved score edits are excluded. If the browser cannot store data, the panel appears by itself with a warning and **Retry storage**.

**Restore** previews additions, identical records and conflicts. Confirm to add the missing records together and keep this device's version of each conflict. You can also restore conflicting scores as separate copies. Choose whether to apply the backup's preferences. If another tab changes a record or setting you want to restore, preview the backup again.

Each browser profile has its own library. To move it to another device or browser, export a backup there and restore it on the other one. Backups and restores are manual.

## Known limits

- Clef changes and trill lines (the wavy line after **tr**) aren't drawn; import lists them under **Simplified on import**. Notes after a clef change keep their pitch on the treble and bass staves, with ledger lines where needed.
- Timed exercises use the audio clock and don't compensate for output latency yet. A high-latency device can make an on-beat player look a little late.
- Web MIDI depends on browser support, permission, and a secure context (HTTPS or localhost).
- There are no accounts. The app no longer reads the previous shared server collection.
