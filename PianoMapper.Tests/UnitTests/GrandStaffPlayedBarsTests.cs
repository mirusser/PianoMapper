using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffPlayedBarsTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);

    [Fact]
    public void BuildScoreOverlay_KeyPlayedForAWrittenNote_LiesOnTheTimeAxisAtThatNote()
    {
        Score score = CreateScore(measureCount: 2);
        ScoreNote written = score.Measures[1].Notes[1];
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var span = new PlayedBarSpan(C4, 1, 0.9, 2.25, HasStart: true, HasEnd: true, IsHeld: false, written);

        GrandStaffScoreOverlay overlay = BuildOverlay(score, parts, span);

        GrandStaffPlayedBar bar = Assert.Single(overlay.PlayedBars);
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, 1, 0.9, 0, 5), bar.X0, 6);
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, 1, 2.25, 0, 5), bar.X1, 6);
        Assert.Equal(parts.Notes.Single(note => note.Address == new ScoreNoteAddress(1, 1)).Y, bar.Y, precision: 9);
        Assert.Equal((true, true), (bar.HasStart, bar.HasEnd));
        Assert.Null(bar.GrowStartBeat);
        Assert.Empty(bar.LedgerLineYs);
        Assert.Empty(overlay.LedgerLines);
        Assert.False(bar.IsWrongPitch);
        Assert.Null(bar.Accidental);
    }

    [Theory]
    // A black key shows its sign (input spells every black key as a sharp), even where the key signature has it.
    [InlineData(0, "C4", "C#4", "♯")]
    [InlineData(1, "G4", "F#4", "♯")]
    // A white key on the line or space of the altered note it was graded against shows a natural.
    [InlineData(-1, "Bb4", "B4", "♮")]
    [InlineData(2, "C#5", "C5", "♮")]
    // A white key the key signature would alter shows a natural; any other white key needs no sign.
    [InlineData(-1, "A4", "B4", "♮")]
    [InlineData(0, "C4", "D4", null)]
    [InlineData(0, "C#5", "C4", null)]
    // A key nobody wrote: the same, against the key signature alone.
    [InlineData(0, null, "D#5", "♯")]
    [InlineData(-1, null, "B4", "♮")]
    [InlineData(-1, null, "C5", null)]
    public void BuildScoreOverlay_KeyOfAnotherPitch_IsWrongWithTheSignItsLineOrSpaceNeedsAtThePress(
        int keyFifths,
        string? writtenPitch,
        string keyPitch,
        string? expectedAccidental)
    {
        Score score = CreateOneNoteScore(keyFifths, ParsePitch(writtenPitch ?? "C4"));
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        ScoreNote? gradedNote = writtenPitch is null ? null : score.Measures[0].Notes[0];
        var span = new PlayedBarSpan(ParsePitch(keyPitch), 0, 1, 2, HasStart: true, HasEnd: true, IsHeld: false, gradedNote);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        Assert.True(bar.IsWrongPitch);
        Assert.Equal(expectedAccidental, bar.Accidental);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyHeldOverABarline_ShowsItsSignOnlyAtThePress()
    {
        Score score = CreateScore(measureCount: 2);
        var cSharp4 = new Pitch(NoteLetter.C, 1, 4);
        PlayedBarSpan[] spans =
        [
            new(cSharp4, 0, 3, 4, HasStart: true, HasEnd: false, IsHeld: false, score.Measures[0].Notes[3]),
            new(cSharp4, 1, 0, 0.5, HasStart: false, HasEnd: true, IsHeld: false, score.Measures[0].Notes[3]),
        ];
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);

        GrandStaffScoreOverlay overlay = BuildOverlay(score, parts, spans);

        Assert.Equal(["♯", null], overlay.PlayedBars.Select(bar => bar.Accidental));
        Assert.All(overlay.PlayedBars, bar => Assert.True(bar.IsWrongPitch));
    }

    [Fact]
    public void BuildScoreOverlay_HeldKey_GrowsBetweenItsWrittenBeatsUpToTheBarline()
    {
        Score score = CreateScore(measureCount: 2);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var span = new PlayedBarSpan(C4, 1, 0.5, 4, HasStart: true, HasEnd: false, IsHeld: true, score.Measures[1].Notes[0]);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        Assert.Equal((4.5, 8.0), (bar.GrowStartBeat, bar.GrowEndBeat));
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, 1, 4, 0, 5), bar.X1, 6);
        Assert.False(bar.HasEnd);
    }

    [Fact]
    public void BuildScoreOverlay_KeyOfNoWrittenNote_StandsAtItsPitchWithItsOwnLedgerLines()
    {
        Score score = CreateScore(measureCount: 1);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var c6 = new Pitch(NoteLetter.C, 0, 6);
        var span = new PlayedBarSpan(c6, 0, 1, 1.5, HasStart: true, HasEnd: true, IsHeld: false, WrittenNote: null);

        GrandStaffScoreOverlay overlay = BuildOverlay(score, parts, span);

        GrandStaffPlayedBar bar = Assert.Single(overlay.PlayedBars);
        StaffPlacement position = GrandStaffLayout.GetLivePosition(c6);
        Assert.Equal(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Treble), bar.Y, precision: 9);
        // The bar carries its ledger lines, drawn in its own colour, instead of adding notation ledger lines without a head.
        Assert.Equal(
            position.LedgerLineYs.Select(y => parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(y, Staff.Treble))),
            bar.LedgerLineYs);
        Assert.Empty(overlay.LedgerLines);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyForABassNote_StandsOnTheBassStaffAtItsPitch()
    {
        var c3 = new Pitch(NoteLetter.C, 0, 3);
        var cSharp4 = new Pitch(NoteLetter.C, 1, 4);
        var score = new Score(
            "bass chord",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.E, 0, 5), new NoteValue(1), 0, 0, Staff.Treble),
                        new ScoreNote(c3, new NoteValue(1), 0, 0, Staff.Bass),
                        new ScoreNote(C4, new NoteValue(1), 0, 0, Staff.Bass, IsChordContinuation: true),
                    ],
                    []),
            ]);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var span = new PlayedBarSpan(cSharp4, 0, 0, 1, HasStart: true, HasEnd: true, IsHeld: false, score.Measures[0].Notes[2]);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        // C#4 shares the bass C4's line (the first ledger line above the bass staff), not the treble staff's.
        StaffPlacement position = GrandStaffLayout.GetPosition(cSharp4, Staff.Bass);
        Assert.Equal(parts.Notes.Single(note => note.Address == new ScoreNoteAddress(0, 2)).Y, bar.Y, precision: 9);
        Assert.Equal(
            position.LedgerLineYs.Select(y => parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(y, Staff.Bass))),
            bar.LedgerLineYs);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyFarFromTheBassNoteItWasGradedAgainst_StandsOnTheStaffOfItsPitch()
    {
        var score = new Score(
            "bass chord",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.E, 0, 5), new NoteValue(1), 0, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(1), 0, 0, Staff.Bass),
                        new ScoreNote(C4, new NoteValue(1), 0, 0, Staff.Bass, IsChordContinuation: true),
                    ],
                    []),
            ]);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var d5 = new Pitch(NoteLetter.D, 0, 5);
        var span = new PlayedBarSpan(d5, 0, 0, 1, HasStart: true, HasEnd: true, IsHeld: false, score.Measures[0].Notes[2]);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        // Keys pressed together are paired with notes by time alone, so a D5 can be graded against the bass C4; it still
        // reads on the treble staff's fourth line, not five ledger lines over the bass staff.
        StaffPlacement position = GrandStaffLayout.GetPosition(d5, Staff.Treble);
        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Treble)), bar.Y, precision: 9);
        Assert.Empty(bar.LedgerLineYs);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyUnderAnOctaveShift_StandsWhereItsNoteIsWritten()
    {
        var c6 = new Pitch(NoteLetter.C, 0, 6);
        var score = new Score(
            "8va",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(c6, new NoteValue(1), 0, 0, Staff.Treble, SoundingOctavesAboveNotated: 1)],
                    []),
            ]);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var d6 = new Pitch(NoteLetter.D, 0, 6);
        var span = new PlayedBarSpan(d6, 0, 0, 1, HasStart: true, HasEnd: true, IsHeld: false, score.Measures[0].Notes[0]);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        // D6 under the 8va reads as D5, on the staff's fourth line, a step above the written C5.
        StaffPlacement position = GrandStaffLayout.GetPosition(new Pitch(NoteLetter.D, 0, 5), Staff.Treble);
        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Treble)), bar.Y, precision: 9);
        Assert.Empty(bar.LedgerLineYs);
    }

    [Fact]
    public void BuildScoreOverlay_ExtraKeyUnderAnOctaveShift_StandsAtTheOctaveTheLineWritesItIn()
    {
        Score score = CreateOctaveShiftScore();
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var e6 = new Pitch(NoteLetter.E, 0, 6);
        var span = new PlayedBarSpan(e6, 0, 1.5, 2, HasStart: true, HasEnd: true, IsHeld: false, WrittenNote: null);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        // E6 under the 8va reads as E5, in the staff's top space, not three ledger lines above it.
        StaffPlacement position = GrandStaffLayout.GetPosition(new Pitch(NoteLetter.E, 0, 5), Staff.Treble);
        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Treble)), bar.Y, precision: 9);
        Assert.Empty(bar.LedgerLineYs);
    }

    /// <summary>A grace note's key is right, and stands on its grace note, under an octave-shift line too.</summary>
    [Fact]
    public void BuildScoreOverlay_GraceNotesKey_IsARightOneOnItsGraceNote()
    {
        Score score = CreateOctaveShiftScore();
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var cSharp6 = new Pitch(NoteLetter.C, 1, 6);
        var span = new PlayedBarSpan(cSharp6, 0, 1.5, 2, HasStart: true, HasEnd: true, IsHeld: false, WrittenNote: null)
        {
            GraceNote = new ScoreGraceNote(cSharp6, new NoteValue(8), 2, Staff.Treble, SoundingOctavesAboveNotated: 1),
        };

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        StaffPlacement position = GrandStaffLayout.GetPosition(new Pitch(NoteLetter.C, 1, 5), Staff.Treble);
        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Treble)), bar.Y, precision: 9);
        Assert.False(bar.IsWrongPitch);
        Assert.Null(bar.Accidental);
    }

    [Fact]
    public void BuildScoreOverlay_ExtraKeyOnTheStaffWithoutTheOctaveShift_StandsAtItsPitch()
    {
        Score score = CreateOctaveShiftScore();
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        var g2 = new Pitch(NoteLetter.G, 0, 2);
        var span = new PlayedBarSpan(g2, 0, 1.5, 2, HasStart: true, HasEnd: true, IsHeld: false, WrittenNote: null);

        GrandStaffPlayedBar bar = Assert.Single(BuildOverlay(score, parts, span).PlayedBars);

        // The 8va is over the treble staff only: a G2 still reads on the bass staff's bottom line.
        StaffPlacement position = GrandStaffLayout.GetPosition(g2, Staff.Bass);
        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, Staff.Bass)), bar.Y, precision: 9);
    }

    [Fact]
    public void BuildScoreOverlay_KeyOutsideTheRow_IsLeftOut()
    {
        Score score = CreateScore(measureCount: 2);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            score, firstVisibleMeasure: 0, visibleMeasureCount: 1);
        var span = new PlayedBarSpan(C4, 1, 0, 1, HasStart: true, HasEnd: true, IsHeld: false, score.Measures[1].Notes[0]);

        GrandStaffScoreOverlay overlay = GrandStaffSceneBuilder.BuildScoreOverlay(
            parts, score, firstVisibleMeasure: 0, cursorBeats: null, visibleMeasureCount: 1, playedBarSpans: [span]);

        Assert.Same(GrandStaffScoreOverlay.Empty, overlay);
    }

    private static GrandStaffScoreOverlay BuildOverlay(
        Score score,
        GrandStaffStaticScoreParts parts,
        params PlayedBarSpan[] spans) =>
        GrandStaffSceneBuilder.BuildScoreOverlay(parts, score, firstVisibleMeasure: 0, cursorBeats: null, playedBarSpans: spans);

    private static Pitch ParsePitch(string value) =>
        Pitch.TryParse(value, out Pitch pitch) ? pitch : throw new ArgumentException($"Not a pitch: {value}", nameof(value));

    // One whole note in a key of the given number of sharps (negative: flats).
    private static Score CreateOneNoteScore(int keyFifths, Pitch pitch) =>
        new(
            "one note",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            keyFifths,
            [new ScoreMeasure([new ScoreNote(pitch, new NoteValue(1), 0, 0, Staff.Treble)], [])]);

    // Quarter-note C6s on every beat, written as C5 under an 8va line, over a whole-note C3 in the bass.
    private static Score CreateOctaveShiftScore() =>
        new(
            "8va",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(1), 0, 0, Staff.Bass),
                        .. Enumerable.Range(0, 4).Select(beat => new ScoreNote(
                            new Pitch(NoteLetter.C, 0, 6), new NoteValue(4), 0, beat, Staff.Treble, SoundingOctavesAboveNotated: 1)),
                    ],
                    []),
            ]);

    // Quarter-note C4s on every beat.
    private static Score CreateScore(int measureCount) =>
        new(
            "played bars",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [.. Enumerable.Range(0, measureCount).Select(measureIndex => new ScoreMeasure(
                [.. Enumerable.Range(0, 4).Select(beat =>
                    new ScoreNote(C4, new NoteValue(4), measureIndex, beat, Staff.Treble))],
                []))]);
}
