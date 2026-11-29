using Microsoft.Extensions.Time.Testing;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePlaybackTests
{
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
}
