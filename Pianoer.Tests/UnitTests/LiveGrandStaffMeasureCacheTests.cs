using Pianoer.Music;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed class LiveGrandStaffMeasureCacheTests
{
    private static readonly TimeSignature Signature = new(4, new NoteValue(4));
    private static readonly Tempo Tempo = new(120);

    [Fact]
    public void BuildLivePair_NewKeyInLaterMeasure_ReusesTheFinishedMeasureScene()
    {
        var cache = new LiveGrandStaffMeasureCache();
        PerformedNote[] notes = [Note(0.1, 0.2), Note(1.9, 2.1), Note(2.2, 2.3)];
        var (first, _) = Build(notes, 2.4, cache);
        var (second, _) = Build([.. notes, Note(2.5, 2.6)], 2.7, cache);

        Assert.Same(first.LiveParts!.Measures[0], second.LiveParts!.Measures[0]);
        Assert.NotSame(first.LiveParts.Measures[1], second.LiveParts.Measures[1]);
        Assert.Same(first.LiveParts.Measures[2], second.LiveParts.Measures[2]);
        AssertEquivalent(Build([.. notes, Note(2.5, 2.6)], 2.7), Build([.. notes, Note(2.5, 2.6)], 2.7, cache));
    }

    [Fact]
    public void BuildRow_RapidNewKeys_ReusesAlreadyEngravedHeadsWithinTheMeasure()
    {
        var cache = new LiveGrandStaffMeasureCache();
        var timeline = new NoteTimeline();
        PerformedNote[] finished = [.. Enumerable.Range(0, 100).Select(index => Note(index * 0.01, index * 0.01 + 0.005))];
        GrandStaffScene BuildMeasure(IReadOnlyList<PerformedNote> notes, double time)
        {
            TimeSpan currentTime = TimeSpan.FromSeconds(time);
            cache.PrepareRows(notes, currentTime, Signature, Tempo, upperFirstMeasure: 0, lowerFirstMeasure: 5, origin: null);
            GrandStaffScene row = cache.BuildRow(notes, currentTime, Signature, Tempo,
                firstMeasure: 0, showLabels: true, simpleLabels: false,
                rowBase: new GrandStaffScene([], [], [], ShouldClipNotesAtClefs: true), origin: TimeSpan.Zero);
            return row.LiveParts!.Measures[0];
        }

        GrandStaffScene initial = BuildMeasure(finished, 1.1);
        PerformedNote held = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1.2));
        GrandStaffScene withHeld = BuildMeasure([.. finished, held], 1.21);
        timeline.Complete(held, TimeSpan.FromSeconds(1.25));
        GrandStaffScene released = BuildMeasure([.. finished, held], 1.26);

        // Every settled head is reused even though the entire measure acquired a new scene.
        for (int index = 0; index < finished.Length; index++)
        {
            Assert.Same(initial.Notes[index], withHeld.Notes[index]);
            Assert.Same(initial.Notes[index], released.Notes[index]);
        }
        Assert.True(withHeld.Notes[^1].IsActive);
        Assert.False(released.Notes[^1].IsActive);
        Assert.NotSame(withHeld.Notes[^1], released.Notes[^1]);
    }

    [Fact]
    public void BuildLivePair_HeldKeyCrossingSeveralBarlines_UpdatesTiesAndMatchesFullLayout()
    {
        var cache = new LiveGrandStaffMeasureCache();
        var timeline = new NoteTimeline();
        PerformedNote held = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1.9));
        PerformedNote[] notes = [Note(0.1, 0.2), held, Note(2.3, 2.8), Note(3.9, 4.1)];
        foreach (double time in new[] { 1.99, 2, 2.01, 3.9, 4, 4.01, 9.99, 10, 10.1 })
        {
            AssertEquivalent(Build(notes, time), Build(notes, time, cache));
        }

        timeline.Complete(held, TimeSpan.FromSeconds(10.2));
        AssertEquivalent(Build(notes, 10.3), Build(notes, 10.3, cache));
        AssertEquivalent(Build(notes, 20.1), Build(notes, 20.1, cache));
    }

    [Fact]
    public void BuildLivePair_KeyReleasedAfterBarline_ReusesTheFinishedHeadAndUpdatesItsTie()
    {
        var cache = new LiveGrandStaffMeasureCache();
        var timeline = new NoteTimeline();
        PerformedNote held = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1.8));
        var (sustained, _) = Build([held], 2.2, cache);
        timeline.Complete(held, TimeSpan.FromSeconds(2.3));
        var (released, _) = Build([held], 2.4, cache);

        Assert.Same(sustained.LiveParts!.Measures[0], released.LiveParts!.Measures[0]);
        Assert.True(Assert.Single(sustained.Ties).IsActive);
        Assert.False(Assert.Single(released.Ties).IsActive);
        AssertEquivalent(Build([held], 2.4), Build([held], 2.4, cache));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildLivePair_ExtremeNotes_ReuseCachedMeasuresOnlyWhenFitIsStable(bool fixedStaffHeight)
    {
        var cache = new LiveGrandStaffMeasureCache();
        PerformedNote middle = Note(0.1, 0.3);
        var (firstUpper, firstLower) = Build([middle], 1, cache, fixedStaffHeight);
        PerformedNote high = PerformedNote.Completed(new Pitch(NoteLetter.C, 0, 8),
            TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2.3));
        PerformedNote low = PerformedNote.Completed(new Pitch(NoteLetter.A, 0, 0),
            TimeSpan.FromSeconds(2.2), TimeSpan.FromSeconds(2.4));
        var (upper, lower) = Build([middle, high, low], 2.5, cache, fixedStaffHeight);

        Assert.Equal(fixedStaffHeight, firstUpper.VerticalFitScale == upper.VerticalFitScale);
        Assert.Equal(upper.VerticalFitScale, lower.VerticalFitScale);
        Assert.Equal(fixedStaffHeight, ReferenceEquals(firstUpper.LiveParts!.Measures[0], upper.LiveParts!.Measures[0]));
        Assert.Equal(fixedStaffHeight, ReferenceEquals(firstLower.LiveParts!.Measures[0], lower.LiveParts!.Measures[0]));
        AssertEquivalent(Build([middle, high, low], 2.5, fixedStaffHeight: fixedStaffHeight),
            Build([middle, high, low], 2.5, cache, fixedStaffHeight));
    }

    [Fact]
    public void BuildLivePair_AudioClockOrigin_UsesOriginalPressesAndMatchesRelativeLayout()
    {
        var cache = new LiveGrandStaffMeasureCache();
        TimeSpan origin = TimeSpan.FromSeconds(100);
        var timeline = new NoteTimeline();
        PerformedNote carried = timeline.Start(new Pitch(NoteLetter.C, 0, 4), origin + TimeSpan.FromSeconds(1.9));
        PerformedNote old = PerformedNote.Completed(new Pitch(NoteLetter.A, 0, 3), origin - TimeSpan.FromSeconds(1), origin + TimeSpan.FromMilliseconds(20));
        PerformedNote completed = PerformedNote.Completed(new Pitch(NoteLetter.D, 1, 4), origin + TimeSpan.FromSeconds(2.1), origin + TimeSpan.FromSeconds(2.2));
        var actual = GrandStaffSceneBuilder.BuildLivePair([old, carried, completed], TimeSpan.FromSeconds(2.3),
            Signature, Tempo, growsActiveNotesInBrowser: true, measureCache: cache, origin: origin);
        AssertEquivalent(Build([carried.RelativeTo(origin), completed.RelativeTo(origin)], 2.3), actual);
        timeline.Complete(carried, origin + TimeSpan.FromSeconds(2.4));
        actual = GrandStaffSceneBuilder.BuildLivePair([old, carried, completed], TimeSpan.FromSeconds(2.5),
            Signature, Tempo, growsActiveNotesInBrowser: true, measureCache: cache, origin: origin);
        AssertEquivalent(Build([carried.RelativeTo(origin), completed.RelativeTo(origin)], 2.5), actual);
    }

    [Fact]
    public void BuildLivePair_NotesInLaterRow_ReusesSettledUpperRow()
    {
        var cache = new LiveGrandStaffMeasureCache();
        PerformedNote first = Note(0.1, 0.3);
        PerformedNote second = Note(10.2, 10.3);
        var (upper, lower) = Build([first, second], 10.4, cache);
        var (nextUpper, nextLower) = Build([first, second, Note(10.5, 10.6)], 10.7, cache);

        Assert.Same(upper, nextUpper);
        Assert.NotSame(lower, nextLower);
    }

    private static (GrandStaffScene Upper, GrandStaffScene Lower) Build(
        IReadOnlyList<PerformedNote> notes, double time, LiveGrandStaffMeasureCache? cache = null, bool fixedStaffHeight = false) =>
        GrandStaffSceneBuilder.BuildLivePair(notes, TimeSpan.FromSeconds(time), Signature, Tempo,
            growsActiveNotesInBrowser: true, measureCache: cache, fixedStaffHeight: fixedStaffHeight);

    private static PerformedNote Note(double start, double release) =>
        PerformedNote.Completed(new Pitch(NoteLetter.D, 1, 4), TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(release));

    private static void AssertEquivalent(
        (GrandStaffScene Upper, GrandStaffScene Lower) expected,
        (GrandStaffScene Upper, GrandStaffScene Lower) actual)
    {
        AssertRow(expected.Upper, actual.Upper);
        AssertRow(expected.Lower, actual.Lower);

        static void AssertRow(GrandStaffScene expected, GrandStaffScene actual)
        {
            Assert.Equal(expected.VerticalFitScale, actual.VerticalFitScale);
            Assert.Equal(expected.Notes.OrderBy(note => note.X).ThenBy(note => note.Y),
                actual.Notes.OrderBy(note => note.X).ThenBy(note => note.Y));
            Assert.Equal(expected.Lines.OrderBy(line => line.Kind).ThenBy(line => line.X0).ThenBy(line => line.Y0),
                actual.Lines.OrderBy(line => line.Kind).ThenBy(line => line.X0).ThenBy(line => line.Y0));
            Assert.Equal(expected.Glyphs.OrderBy(glyph => glyph.X).ThenBy(glyph => glyph.Y),
                actual.Glyphs.OrderBy(glyph => glyph.X).ThenBy(glyph => glyph.Y));
            Assert.Equal(expected.Ties.OrderBy(tie => tie.X0).ThenBy(tie => tie.Y0),
                actual.Ties.OrderBy(tie => tie.X0).ThenBy(tie => tie.Y0));
            Assert.Equal(expected.Bands, actual.Bands);
            Assert.Equal(expected.HeadShifts.OrderBy(shift => shift.X), actual.HeadShifts.OrderBy(shift => shift.X));
        }
    }
}
