using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Playback;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffLengthBarsTests
{
    [Fact]
    public void BuildScore_RepeatedAndEnharmonicPitches_KeepTheSameLengthBarPitchClass()
    {
        ScoreNote[] notes =
        [
            Note(0, 0, 8) with { Pitch = new Pitch(NoteLetter.C, 1, 4) },
            Note(0, 0.5, 8) with { Pitch = new Pitch(NoteLetter.D, -1, 4) },
            Note(0, 1, 8) with { Pitch = new Pitch(NoteLetter.C, 1, 5), SoundingOctavesAboveNotated = 1 },
            Note(0, 1.5, 8) with { Pitch = new Pitch(NoteLetter.D, 0, 4) },
            Note(0, 2, 8) with { Pitch = new Pitch(NoteLetter.C, -1, -1) },
        ];
        Score score = Create(new ScoreMeasure(notes, []));

        var scene = GrandStaffSceneBuilder.BuildScore(score, 0, showLengthBars: true);

        Assert.Equal([1, 1, 1, 2, 11], scene.LengthBars.Select(bar => bar.PitchClass));
        Assert.Equal([false, true, false, false, false], scene.LengthBars.Select(bar => bar.UsesAlternateFill));
    }

    [Fact]
    public void BuildScore_RepeatedKeyAcrossRows_AlternatesAttacksAndDrawsATiedPressAsOneBar()
    {
        Score score = Create(
            new ScoreMeasure([Note(0, 3, 4)], []),
            new ScoreMeasure([
                Note(1, 0, 8) with { TiesToNext = true },
                Note(1, 0.5, 8),
                Note(1, 1, 4),
                Note(1, 2, 8),
                Note(1, 3, 4),
            ], []));

        var firstRow = GrandStaffSceneBuilder.BuildScore(score, 0, visibleMeasureCount: 1, showLengthBars: true);
        var secondRow = GrandStaffSceneBuilder.BuildScore(score, 1, visibleMeasureCount: 1, showLengthBars: true);
        var fullScore = GrandStaffSceneBuilder.BuildScore(score, 0, showLengthBars: true);

        Assert.False(Assert.Single(firstRow.LengthBars).UsesAlternateFill);
        Assert.Equal([true, false, true, false], secondRow.LengthBars.Select(bar => bar.UsesAlternateFill));
        Assert.Equal(
            fullScore.LengthBars.Skip(1).Select(bar => bar.UsesAlternateFill),
            secondRow.LengthBars.Select(bar => bar.UsesAlternateFill));
        AssertSegment(score, 1, 1, secondRow.LengthBars[0], 0, 1, true, true, visibleMeasures: 1);
        Assert.True(secondRow.LengthBars[1].HasStart);
    }

    [Fact]
    public void BuildScore_SimultaneousVoicesOnARepeatedKey_ShareOneShade()
    {
        Score score = Create(new ScoreMeasure(
            [Note(0, 0, 4), Note(0, 1, 4), Note(0, 1, 8), Note(0, 2, 4)], []));

        var scene = GrandStaffSceneBuilder.BuildScore(score, 0, showLengthBars: true);

        Assert.Equal([false, true, true, false], scene.LengthBars.Select(bar => bar.UsesAlternateFill));
    }

    [Fact]
    public void BuildScore_WrittenRhythm_DrawsOnePairOfEdgesPerPress()
    {
        ScoreNote[] right =
        [
            Note(0, 0, 8), Note(0, 0.5, 4), Note(0, 1.5, 8), Note(0, 2, 8, dots: 1),
            Note(0, 2.75, 16) with { TiesToNext = true }, Note(0, 3, 16),
            Note(0, 3.25, 8), Note(0, 3.75, 16),
        ];
        ScoreNote[] left = [.. Enumerable.Range(0, 4).SelectMany(beat => new[]
        {
            Note(0, beat, 4, bass: true),
            Note(0, beat, 4, bass: true, letter: NoteLetter.E) with { IsChordContinuation = true },
            Note(0, beat, 4, bass: true, letter: NoteLetter.G) with { IsChordContinuation = true },
        })];
        Score score = Create(new ScoreMeasure([.. right.Concat(left).OrderBy(note => note.BeatOffset)], []));

        var scene = GrandStaffSceneBuilder.BuildScore(score, 0, cursorBeats: 2, showLengthBars: true);

        double rightY = scene.Notes.First(note => note.Label == "C4").Y;
        var rightBars = scene.LengthBars.Where(bar => bar.Y == rightY).ToArray();
        Assert.Equal(7, rightBars.Count(bar => bar.HasStart));
        Assert.Equal(7, rightBars.Count(bar => bar.HasEnd));
        var leftPitches = scene.LengthBars.Where(bar => bar.Y != rightY).GroupBy(bar => bar.Y).ToArray();
        Assert.Equal(3, leftPitches.Length);
        foreach (var pitch in leftPitches)
        {
            GrandStaffLengthBar[] beats = [.. pitch];
            Assert.Equal(4, beats.Length);
            for (int beat = 0; beat < beats.Length; beat++)
            {
                AssertSegment(score, 0, 0, beats[beat], beat, beat + 1, true, true);
            }
        }

        // The tied sixteenths at beats 2.75 and 3 are one press, so one bar.
        (double Start, double End)[] presses = [(0, 0.5), (0.5, 1.5), (1.5, 2), (2, 2.75), (2.75, 3.25), (3.25, 3.75), (3.75, 4)];
        Assert.Equal(presses.Length, rightBars.Length);
        for (int index = 0; index < presses.Length; index++)
        {
            AssertSegment(score, 0, 0, rightBars[index], presses[index].Start, presses[index].End, true, true);
        }
    }

    [Fact]
    public void BuildScore_TieChangesRenderedStaffAcrossRows_FollowsTheContinuation()
    {
        Score score = Create(
            new ScoreMeasure([
                Note(0, 0, 4), Note(0, 0, 4, bass: true),
                Note(0, 3, 4, bass: true, letter: NoteLetter.D) with
                {
                    Pitch = new Pitch(NoteLetter.D, 0, 4), TiesToNext = true,
                },
            ], []),
            new ScoreMeasure([
                Note(1, 0, 4, bass: true, letter: NoteLetter.D) with { Pitch = new Pitch(NoteLetter.D, 0, 4) },
            ], []));

        var before = GrandStaffSceneBuilder.BuildScore(score, 0, visibleMeasureCount: 1, showLengthBars: true);
        var after = GrandStaffSceneBuilder.BuildScore(score, 1, visibleMeasureCount: 1, showLengthBars: true);

        GrandStaffLengthBar last = before.LengthBars[^1];
        GrandStaffLengthBar first = Assert.Single(after.LengthBars);
        AssertSegment(score, 0, 0, last, 3, 4, true, false, 1);
        AssertSegment(score, 1, 1, first, 0, 1, false, true, 1);
        Assert.Equal(before.Notes.Single(note => note.Label == "D4").Y, last.Y);
        Assert.Equal(Assert.Single(after.Notes).Y, first.Y);
        Assert.True(last.Y < first.Y);
        Assert.Equal(2, last.PitchClass);
        Assert.Equal(last.PitchClass, first.PitchClass);

        Score from = ScoreMeasureRange.Create(score, 1, 1);
        Assert.True(Assert.Single(GrandStaffSceneBuilder.BuildScore(from, 0, showLengthBars: true).LengthBars).HasStart);
        Score to = ScoreMeasureRange.Create(score, 0, 0);
        Assert.True(GrandStaffSceneBuilder.BuildScore(to, 0, showLengthBars: true).LengthBars[^1].HasEnd);
    }

    [Fact]
    public void BuildScore_PressOutlastsItsRowAndScore_FillsIntermediateMeasuresAndEndsOpen()
    {
        Score score = Create(
            new ScoreMeasure([Note(0, 0, 1) with { Pitch = new Pitch(NoteLetter.A, 0, 2) }], []),
            new ScoreMeasure([], []),
            new ScoreMeasure([], [])) with { TimeSignature = new TimeSignature(1, new NoteValue(4)) };
        var first = GrandStaffSceneBuilder.BuildScore(score, 0, visibleMeasureCount: 1, showLengthBars: true);
        var rest = GrandStaffSceneBuilder.BuildScore(score, 1, visibleMeasureCount: 2, showLengthBars: true);

        Assert.Equal(2, rest.LengthBars.Count);
        for (int index = 0; index < rest.LengthBars.Count; index++)
        {
            GrandStaffLengthBar bar = rest.LengthBars[index];
            AssertSegment(score, index + 1, 1, bar, 0, 1, false, false, 2);
            Assert.Equal(Assert.Single(first.Notes).Y, bar.Y);
        }
        Assert.Empty(rest.Notes);
    }

    [Fact]
    public void BuildScore_RebarredPlainNote_SplitsAtTheNewBarlineWithoutNewEdges()
    {
        Score score = Create(new ScoreMeasure([Note(0, 2, 2)], []));
        Score rebarred = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), score.Tempo);
        var scene = GrandStaffSceneBuilder.BuildScore(rebarred, 0, showLengthBars: true);

        Assert.Equal(2, scene.LengthBars.Count);
        AssertSegment(rebarred, 0, 0, scene.LengthBars[0], 2, 3, true, false);
        AssertSegment(rebarred, 1, 0, scene.LengthBars[1], 0, 1, false, true);
        Assert.All(scene.LengthBars, bar => Assert.Equal(Assert.Single(scene.Notes).Y, bar.Y));
    }

    [Fact]
    public void BuildScore_EqualNotesAndDifferentTupletLengths_KeepsEveryPressAndDrawsLongerFirst()
    {
        ScoreNote note = Note(0, 1, 8);
        ScoreNote equalNote = note with { };
        ScoreNote triplet = note with { NoteValue = new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2) };
        Score score = Create(new ScoreMeasure([triplet, note, equalNote], []));
        var scene = GrandStaffSceneBuilder.BuildScore(score, 0, showLengthBars: true);

        Assert.Equal(3, scene.LengthBars.Count);
        AssertSegment(score, 0, 0, scene.LengthBars[0], 1, 1.5, true, true);
        Assert.Equal(scene.LengthBars[0], scene.LengthBars[1]);
        AssertSegment(score, 0, 0, scene.LengthBars[2], 1, 1 + (1.0 / 3), true, true);
    }

    [Fact]
    public void BuildScore_FittedNotationWithLengthBars_PreservesTheFitAndNoteGeometry()
    {
        Score score = Create(new ScoreMeasure([
            Note(0, 0, 4) with { Pitch = new Pitch(NoteLetter.C, 0, 8) },
            Note(0, 0, 4, bass: true) with { Pitch = new Pitch(NoteLetter.C, 0, 1) },
            Note(0, 1, 4) with { Pitch = new Pitch(NoteLetter.C, 1, 7), SoundingOctavesAboveNotated = 1 },
        ], [new ScoreRest(new NoteValue(4), 0, 2, Staff.Treble)]));

        var without = GrandStaffSceneBuilder.BuildScore(score, 0, cursorBeats: 1, drawRests: true);
        var with = GrandStaffSceneBuilder.BuildScore(score, 0, cursorBeats: 1, drawRests: true, showLengthBars: true);

        Assert.Empty(without.LengthBars);
        Assert.True(with.VerticalFitScale < 1);
        Assert.Equal(without.VerticalFitScale, with.VerticalFitScale);
        Assert.Equal(without.Notes, with.Notes);
        Assert.Equal(without.Lines, with.Lines);
        Assert.Equal(without.Glyphs, with.Glyphs);
        Assert.Equal(with.Notes.Select(note => note.Y).Order(), with.LengthBars.Select(bar => bar.Y).Order());
    }

    [Fact]
    public void BuildScore_TiedNotes_DrawOneBarPerMeasureThatSoundsForTheWholePress()
    {
        // Three tied C4s in measure 1 are one held key: one bar, with no joint between the written notes. The tie into
        // measure 2 splits it only at the barline, and both parts sound from the first attack to the last release.
        Score score = Create(
            new ScoreMeasure([
                Note(0, 0, 2),
                Note(0, 2, 8) with { TiesToNext = true },
                Note(0, 2.5, 8) with { TiesToNext = true },
                Note(0, 3, 4) with { TiesToNext = true },
            ], []),
            new ScoreMeasure([Note(1, 0, 8), Note(1, 0.5, 8, letter: NoteLetter.E), Note(1, 1, 2, dots: 1)], []));

        var scene = GrandStaffSceneBuilder.BuildScore(score, 0, showLengthBars: true);

        Assert.Equal(5, scene.LengthBars.Count);
        AssertSegment(score, 0, 0, scene.LengthBars[1], 2, 4, true, false);
        AssertSegment(score, 1, 0, scene.LengthBars[2], 0, 0.5, false, true);
        Assert.Equal(
            [(0, 2), (2, 4.5), (2, 4.5), (4.5, 5), (5, 8)],
            scene.LengthBars.Select(bar => (bar.ScoreOnsetBeats, bar.ScoreEndBeats)));
    }

    private static void AssertSegment(
        Score score, int measure, int firstMeasure, GrandStaffLengthBar bar,
        double start, double end, bool hasStart, bool hasEnd, int visibleMeasures = 5)
    {
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, measure, start, firstMeasure, visibleMeasures), bar.X0, 6);
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, measure, end, firstMeasure, visibleMeasures), bar.X1, 6);
        Assert.Equal(hasStart, bar.HasStart);
        Assert.Equal(hasEnd, bar.HasEnd);
    }

    private static Score Create(params ScoreMeasure[] measures) =>
        new("length bars", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

    private static ScoreNote Note(int measure, double beat, int denominator, int dots = 0, bool bass = false,
        NoteLetter letter = NoteLetter.C) =>
        new(new Pitch(letter, 0, bass ? 3 : 4), new NoteValue(denominator, dots), measure, beat,
            bass ? Staff.Bass : Staff.Treble);
}
