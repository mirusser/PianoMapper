using Microsoft.Extensions.Time.Testing;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePlaybackTests
{
    private static readonly Pitch C3 = new(NoteLetter.C, 0, 3);
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch D4 = new(NoteLetter.D, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly Pitch F4 = new(NoteLetter.F, 0, 4);
    private static readonly Pitch G4 = new(NoteLetter.G, 0, 4);

    [Fact]
    public void CreateSchedule_StaccatoChord_ShortensChordWithoutChangingWrittenTimingOrOtherVoice()
    {
        var score = new Score("Staccato", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [new ScoreMeasure(
        [
            new ScoreNote(new Pitch(NoteLetter.C, 0, 2), new NoteValue(4, dots: 1), 0, 0, Staff.Bass,
                Articulation: ScoreArticulation.Staccato | ScoreArticulation.Accent),
            new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4, dots: 1), 0, 0, Staff.Bass,
                IsChordContinuation: true),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new ScoreNote(new Pitch(NoteLetter.D, 0, 2), new NoteValue(4), 0, 1.5, Staff.Bass),
        ], [])]);

        var schedule = ScorePlayback.CreateSchedule(score, TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromSeconds(0.375), schedule.Single(item => item.Event.Pitch == new Pitch(NoteLetter.C, 0, 2)).Duration);
        Assert.Equal(TimeSpan.FromSeconds(0.375), schedule.Single(item => item.Event.Pitch == new Pitch(NoteLetter.C, 0, 3)).Duration);
        Assert.Equal(TimeSpan.FromSeconds(0.5), schedule.Single(item => item.Event.Pitch == new Pitch(NoteLetter.E, 0, 4)).Duration);
        Assert.Equal(TimeSpan.FromSeconds(0.75), schedule.Single(item => item.Event.Pitch == new Pitch(NoteLetter.D, 0, 2)).DueTime);
        Assert.Equal(1.5, schedule[0].Event.DurationBeats);
    }

    [Fact]
    public void CreateSchedule_StaccatoOnTie_SustainsThroughTheContinuation()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        var score = new Score("Tie", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [new ScoreMeasure(
        [
            new ScoreNote(pitch, new NoteValue(4), 0, 0, Staff.Treble, TiesToNext: true,
                Articulation: ScoreArticulation.Staccato),
            new ScoreNote(pitch, new NoteValue(4), 0, 1, Staff.Treble),
        ], [])]);

        ScheduledScoreEvent note = Assert.Single(ScorePlayback.CreateSchedule(score, TimeSpan.Zero));

        Assert.Equal(TimeSpan.FromSeconds(0.75), note.Duration);
        Assert.Equal(2, note.Event.DurationBeats);
    }

    [Fact]
    public void CreateSchedule_ImportedStaccatoChordAndRepeatedNote_UsesArticulationOnlyForTheMarkedChord()
    {
        const string xml = """
            <score-partwise version="4.0">
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1"><measure number="1">
                <attributes><divisions>4</divisions><time><beats>4</beats><beat-type>4</beat-type></time>
                  <clef><sign>G</sign><line>2</line></clef></attributes>
                <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type></note>
                <note><chord/><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>
                  <notations><articulations><staccato/></articulations></notations></note>
                <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type></note>
              </measure></part>
            </score-partwise>
            """;
        using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        Score score = new MusicXmlScoreReader().Read(input, "staccato.musicxml");

        var schedule = ScorePlayback.CreateSchedule(score, TimeSpan.Zero);

        Assert.Equal(3, schedule.Count);
        Assert.All(schedule.Take(2), note => Assert.Equal(TimeSpan.FromSeconds(0.125), note.Duration));
        Assert.Equal(TimeSpan.FromSeconds(0.25), schedule[2].DueTime);
        Assert.Equal(TimeSpan.FromSeconds(0.25), schedule[2].Duration);
    }

    /// <summary>Grace notes sound just before the beat, in the time of the note before: every written note stays on its beat.</summary>
    [Fact]
    public void CreateSchedule_GraceNotesBeforeABeat_TakeTheirTimeFromTheNoteBefore()
    {
        Score score = CreateGraceScore(
            [Quarter(C4, 0), Quarter(C3, 0, Staff.Bass), Quarter(E4, 1)],
            [Grace(D4, 1), Grace(G4, 1, isChordContinuation: true), Grace(F4, 1)]);

        Assert.Equal(
            [
                // At 120 BPM a quarter lasts half a second. The other hand's note keeps its length.
                (C3, 0, 500),
                (C4, 0, 300),
                (D4, 300, 100),
                (G4, 300, 100),
                (F4, 400, 100),
                (E4, 500, 500),
            ],
            GetTimes(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    [Fact]
    public void CreateSchedule_GraceNoteBeforeTheFirstBeat_SoundsAheadOfTheAnchor()
    {
        Score score = CreateGraceScore([Quarter(C4, 0)], [Grace(D4, 0)]);

        IReadOnlyList<ScheduledScoreEvent> schedule = ScorePlayback.CreateSchedule(score, TimeSpan.FromSeconds(3));

        Assert.Equal([(D4, 2900, 100), (C4, 3000, 500)], GetTimes(schedule));
    }

    /// <summary>A grace group never takes more than half of the note before it, so that note is still heard.</summary>
    [Fact]
    public void CreateSchedule_GraceNotesAfterAVeryShortNote_LeaveItHalfItsTime()
    {
        Score score = CreateGraceScore(
            [new ScoreNote(C4, new NoteValue(16), 0, 0, Staff.Treble), Quarter(E4, 0.25)],
            [Grace(D4, 0.25), Grace(F4, 0.25)]);

        Assert.Equal(
            [(C4, 0, 62.5), (D4, 62.5, 31.25), (F4, 93.75, 31.25), (E4, 125, 500)],
            GetTimes(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    [Fact]
    public void CreateSchedule_GraceNoteBeforeTheClosingBarline_SoundsAtTheMeasuresEnd()
    {
        Score score = CreateGraceScore([new ScoreNote(C4, new NoteValue(1), 0, 0, Staff.Treble)], [Grace(D4, 4)]);

        Assert.Equal(
            [(C4, 0, 1900), (D4, 1900, 100)],
            GetTimes(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    /// <summary>A note held on in another voice sounds through a grace note, but a key can't be struck while it is down.</summary>
    [Fact]
    public void CreateSchedule_GraceNoteUnderAHeldNote_EndsItOnlyWhenItIsTheSameKey()
    {
        ScoreNote Held(Pitch pitch) => new(pitch, new NoteValue(2), 0, 0, Staff.Treble) { Voice = "2" };
        Score score = CreateGraceScore(
            [Held(G4), Held(D4), Quarter(C4, 0) with { Voice = "1" }, Quarter(E4, 1) with { Voice = "1" }],
            [Grace(D4, 1) with { Voice = "1" }]);

        Assert.Equal(
            [(C4, 0, 400), (D4, 0, 400), (G4, 0, 1000), (D4, 400, 100), (E4, 500, 500)],
            GetTimes(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    [Fact]
    public void CreateSchedule_GraceNoteInARepeatedMeasure_SoundsInEveryPass()
    {
        Score score = CreateGraceScore([Quarter(C4, 0), Quarter(E4, 1)], [Grace(D4, 1)]);
        score = score with { Measures = [score.Measures[0] with { RightBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward) }] };
        Score played = ScorePerformance.Create(score, score, 0, 0).Played;

        Assert.Equal(
            [400, 2400],
            GetTimes(ScorePlayback.CreateSchedule(played, TimeSpan.Zero)).Where(item => item.Pitch == D4).Select(item => item.Start));
    }

    /// <summary>
    /// At 120 BPM a quarter lasts half a second. The pedal, under the lower staff, is down from the first beat to the third:
    /// it holds what is let go meanwhile in both hands, but not a note whose key goes up with it or one after it.
    /// </summary>
    [Fact]
    public void CreateSchedule_PedalMarks_KeepNotesOfBothStavesSoundingUntilThePedalComesUp()
    {
        Score score = CreatePedalScore(
            [Quarter(C4, 0), Quarter(C3, 0, Staff.Bass), Quarter(E4, 1), Quarter(G4, 2)],
            PedalDown(0), PedalUp(2));

        IReadOnlyList<ScheduledScoreEvent> schedule = ScorePlayback.CreateSchedule(score, TimeSpan.FromSeconds(3));

        Assert.Equal([(C3, 1000), (C4, 1000), (E4, 500), (G4, 500)], GetSoundingLengths(schedule));
        Assert.All(schedule, note => Assert.Equal(TimeSpan.FromSeconds(0.5), note.Duration));
    }

    [Fact]
    public void CreateSchedule_PedalMarkWhereANoteEnds_DoesNotCatchThatNote()
    {
        Score score = CreatePedalScore([Quarter(C4, 0), Quarter(E4, 1), Quarter(G4, 2)], PedalDown(1), PedalUp(4));

        Assert.Equal([(C4, 500), (E4, 1500), (G4, 1000)], GetSoundingLengths(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    /// <summary>A changed pedal clears the old harmony, except for a key still down, which the new pedal catches.</summary>
    [Fact]
    public void CreateSchedule_PedalChange_ClearsWhatNoKeyHolds()
    {
        ScoreNote held = new(C3, new NoteValue(4, dots: 1), 0, 0, Staff.Bass);
        Score score = CreatePedalScore([held, Quarter(C4, 0), Quarter(E4, 1)],
            PedalDown(0), new ScoreDirection(ScoreDirectionKind.PedalChange, 1, Staff.Bass), PedalUp(4));

        Assert.Equal([(C3, 2000), (C4, 500), (E4, 1500)], GetSoundingLengths(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    /// <summary>A string struck again starts over, whichever hand strikes it. The first note ends a moment before.</summary>
    [Fact]
    public void CreateSchedule_KeyStruckAgainUnderThePedal_EndsTheFirstNoteThere()
    {
        Score score = CreatePedalScore([Quarter(C4, 0), Quarter(C4, 2, Staff.Bass)], PedalDown(0), PedalUp(4));

        Assert.Equal(
            [(C4, 1000 - ScorePlayback.RestrikeGap.TotalMilliseconds), (C4, 1000)],
            GetSoundingLengths(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    /// <summary>A note repeated without a rest keeps its written length: the pedal adds nothing and takes nothing away.</summary>
    [Fact]
    public void CreateSchedule_RepeatedNoteOrUnisonUnderThePedal_KeepsItsWrittenLength()
    {
        Score score = CreatePedalScore([Quarter(C4, 0), Quarter(C4, 0, Staff.Bass), Quarter(C4, 1)], PedalDown(0), PedalUp(4));

        Assert.Equal([(C4, 500), (C4, 500), (C4, 1500)], GetSoundingLengths(ScorePlayback.CreateSchedule(score, TimeSpan.Zero)));
    }

    /// <summary>The pedal holds a staccato note's short tap and a note cut short by the grace note after it.</summary>
    [Fact]
    public void CreateSchedule_StaccatoAndGraceNotesUnderThePedal_SoundOnFromWhereTheirKeysComeUp()
    {
        Score score = CreatePedalScore(
            [Quarter(C4, 0) with { Articulation = ScoreArticulation.Staccato }, Quarter(E4, 1), Quarter(G4, 2)],
            PedalDown(0), PedalUp(2));
        score = score with { Measures = [score.Measures[0] with { GraceNotes = [Grace(D4, 2)] }] };

        IReadOnlyList<ScheduledScoreEvent> schedule = ScorePlayback.CreateSchedule(score, TimeSpan.Zero);

        Assert.Equal([250, 400, 100, 500], schedule.Select(note => note.Duration.TotalMilliseconds));
        Assert.Equal([(C4, 1000), (E4, 500), (D4, 100), (G4, 500)], GetSoundingLengths(schedule));
    }

    [Fact]
    public void GetDueEvents_FakeClockAdvances_ReturnsOnlyNewlyDueEvents()
    {
        var time = new FakeTimeProvider();
        long startTimestamp = time.GetTimestamp();
        var schedule = new[]
        {
            new ScheduledScoreEvent(
                new ScoreEvent(new Pitch(NoteLetter.C, 0, 4), 0, 1, Staff.Treble, []),
                TimeSpan.Zero,
                TimeSpan.FromSeconds(0.5)),
            new ScheduledScoreEvent(
                new ScoreEvent(new Pitch(NoteLetter.D, 0, 4), 1, 1, Staff.Treble, []),
                TimeSpan.FromSeconds(0.5),
                TimeSpan.FromSeconds(0.5)),
        };

        var initiallyDue = ScorePlayback.GetDueEvents(schedule, time.GetElapsedTime(startTimestamp), startIndex: 0);
        time.Advance(TimeSpan.FromSeconds(0.5));
        var laterDue = ScorePlayback.GetDueEvents(schedule, time.GetElapsedTime(startTimestamp), startIndex: initiallyDue.Count);

        Assert.Single(initiallyDue);
        Assert.Single(laterDue);
        Assert.Equal(new Pitch(NoteLetter.D, 0, 4), laterDue[0].Event.Pitch);
    }

    [Fact]
    public void GetCursorBeats_ElapsedTime_ReturnsTempoRelativePosition()
    {
        double beats = ScorePlayback.GetCursorBeats(
            now: TimeSpan.FromSeconds(6),
            anchor: TimeSpan.FromSeconds(5),
            new Tempo(120));

        Assert.Equal(2, beats);
    }

    [Fact]
    public void GetDueEvents_ChordAtAnchor_ReturnsEveryChordMemberTogether()
    {
        var score = new Score(
            "Chord",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                    ],
                    []),
            ]);
        var schedule = ScorePlayback.CreateSchedule(score, TimeSpan.FromSeconds(5));

        var due = ScorePlayback.GetDueEvents(schedule, TimeSpan.FromSeconds(5), startIndex: 0);

        Assert.Equal(2, due.Count);
        Assert.All(due, item => Assert.Equal(TimeSpan.FromSeconds(5), item.DueTime));
    }

    [Fact]
    public void CreateSchedule_SelectedTiming_RecalculatesOnsetAndDuration()
    {
        var score = new Score(
            "Selected timing",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 2, Staff.Treble)],
                    []),
            ]);

        ScheduledScoreEvent scheduledEvent = Assert.Single(ScorePlayback.CreateSchedule(score, TimeSpan.FromSeconds(5)));

        Assert.Equal(TimeSpan.FromSeconds(6), scheduledEvent.DueTime);
        Assert.Equal(TimeSpan.FromSeconds(1), scheduledEvent.Duration);
    }

    [Fact]
    public void CreateSchedule_EighthNoteTriplet_ScalesOnsetAndDurationByRatio()
    {
        var pitchD = new Pitch(NoteLetter.D, 0, 4);
        var score = new Score(
            "Triplet",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(
                            pitchD,
                            new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2),
                            0,
                            1,
                            Staff.Treble),
                    ],
                    []),
            ]);
        var anchor = TimeSpan.FromSeconds(5);

        var schedule = ScorePlayback.CreateSchedule(score, anchor);

        var tripletEvent = Assert.Single(schedule, item => item.Event.Pitch == pitchD);
        Assert.Equal(anchor + TimeSpan.FromSeconds(0.5), tripletEvent.DueTime);
        Assert.Equal(TimeSpan.FromSeconds(1.0 / 6.0), tripletEvent.Duration);
    }

    [Fact]
    public void CreateSchedule_AnchorTempoChordsAndTie_ReturnsAbsoluteDueTimesAndDurations()
    {
        var pitchC = new Pitch(NoteLetter.C, 0, 4);
        var pitchE = new Pitch(NoteLetter.E, 0, 4);
        var pitchG = new Pitch(NoteLetter.G, 0, 4);
        var score = new Score(
            "Playback",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(pitchC, new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(pitchE, new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(pitchG, new NoteValue(4), 0, 3, Staff.Treble, TiesToNext: true),
                    ],
                    []),
                new ScoreMeasure([new ScoreNote(pitchG, new NoteValue(4), 1, 0, Staff.Treble)], []),
            ]);
        var anchor = TimeSpan.FromSeconds(5);

        var schedule = ScorePlayback.CreateSchedule(score, anchor);

        Assert.Equal(3, schedule.Count);
        Assert.Equal(2, schedule.Count(item => item.DueTime == anchor));
        var tied = Assert.Single(schedule, item => item.Event.Pitch == pitchG);
        Assert.Equal(TimeSpan.FromSeconds(6.5), tied.DueTime);
        Assert.Equal(TimeSpan.FromSeconds(1), tied.Duration);
    }

    [Fact]
    public void CreateSchedule_ImplicitPickup_UsesItsActualLengthBeforeTheNextMeasure()
    {
        var secondPitch = new Pitch(NoteLetter.D, 0, 4);
        var score = new Score(
            "Pickup",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)],
                    [],
                    LengthInBeats: 1),
                new ScoreMeasure([new ScoreNote(secondPitch, new NoteValue(4), 1, 0, Staff.Treble)], []),
            ]);

        var schedule = ScorePlayback.CreateSchedule(score, TimeSpan.Zero);

        ScheduledScoreEvent second = Assert.Single(schedule, item => item.Event.Pitch == secondPitch);
        Assert.Equal(TimeSpan.FromSeconds(0.5), second.DueTime);
    }

    private static Score CreatePedalScore(IReadOnlyList<ScoreNote> notes, params ScoreDirection[] marks) =>
        new("Pedal", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, [new ScoreMeasure(notes, [], Directions: marks)]);

    private static ScoreDirection PedalDown(double beatOffset) => new(ScoreDirectionKind.PedalStart, beatOffset, Staff.Bass);

    private static ScoreDirection PedalUp(double beatOffset) => new(ScoreDirectionKind.PedalStop, beatOffset, Staff.Bass);

    private static IEnumerable<(Pitch Pitch, double Milliseconds)> GetSoundingLengths(IEnumerable<ScheduledScoreEvent> schedule) =>
        schedule.Select(note => (note.Event.Pitch, Math.Round(note.SoundingDuration.TotalMilliseconds, 1)));

    private static ScoreNote Quarter(Pitch pitch, double beatOffset, Staff staff = Staff.Treble) =>
        new(pitch, new NoteValue(4), 0, beatOffset, staff);

    private static ScoreGraceNote Grace(Pitch pitch, double beatOffset, bool isChordContinuation = false) =>
        new(pitch, new NoteValue(8), beatOffset, Staff.Treble, HasSlash: true, isChordContinuation);

    private static Score CreateGraceScore(IReadOnlyList<ScoreNote> notes, IReadOnlyList<ScoreGraceNote> graceNotes) =>
        new("Grace notes", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure(notes, []) { GraceNotes = graceNotes }]);

    private static IEnumerable<(Pitch Pitch, double Start, double Length)> GetTimes(IEnumerable<ScheduledScoreEvent> schedule) =>
        schedule.Select(item => (
            item.Event.Pitch, Math.Round(item.DueTime.TotalMilliseconds, 3), Math.Round(item.Duration.TotalMilliseconds, 3)));
}
