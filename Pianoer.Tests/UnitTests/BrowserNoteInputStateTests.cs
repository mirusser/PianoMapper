using Pianoer.Music;
using Pianoer.Web.Input;

namespace Pianoer.Tests.UnitTests;

public sealed class BrowserNoteInputStateTests
{
    [Fact]
    public void StartNote_AndReleaseNote_AtOneHundredNotesPerSecond_RetainsExactPerformanceData()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        const int count = 1200;
        for (int index = 0; index < count; index++)
        {
            string id = $"midi:{index % 12}";
            TimeSpan onset = TimeSpan.FromMilliseconds(index * 10);
            int velocity = 60 + index % 60;
            state.StartNote(id, new Pitch(NoteLetter.C, 0, 4), onset, velocity);
            state.ReleaseNote(id, onset + TimeSpan.FromMilliseconds(7));
        }

        IReadOnlyList<PerformedNote> recorded = timeline.Snapshot(TimeSpan.FromSeconds(12));
        Assert.Equal(count, recorded.Count);
        Assert.Equal(0, state.ActiveNoteCount);
        for (int index = 0; index < count; index++)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(index * 10), recorded[index].StartTime);
            Assert.Equal(TimeSpan.FromMilliseconds(index * 10 + 7), recorded[index].ReleaseTime);
            Assert.Equal(60 + index % 60, recorded[index].Velocity);
        }
    }

    private static readonly Pitch MiddleC = new(NoteLetter.C, 0, 4);

    [Fact]
    public void StartNote_NewNote_ReturnsNoteOnCommandAndTracksIt()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);

        BrowserInputCommand command = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), velocity: 90);

        Assert.Equal(BrowserInputCommandKind.NoteOn, command.Kind);
        Assert.Equal("pointer:1", command.NoteId);
        Assert.Equal(MiddleC, command.Pitch);
        Assert.Equal(90, command.Velocity);
        Assert.Equal(90, Assert.Single(timeline.Snapshot(TimeSpan.FromSeconds(1))).Velocity);
        Assert.Equal(1, state.ActiveNoteCount);
    }

    [Fact]
    public void StartNote_DuplicateSourceId_ReturnsNoneCommandWithoutRetriggering()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        state.StartNote("key:KeyA", MiddleC, TimeSpan.FromSeconds(1), velocity: 90);

        BrowserInputCommand command = state.StartNote(
            "key:KeyA",
            new Pitch(NoteLetter.D, 0, 4),
            TimeSpan.FromSeconds(1.1),
            velocity: 90);

        Assert.Equal(BrowserInputCommandKind.None, command.Kind);
        Assert.Equal(1, state.ActiveNoteCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(128)]
    public void StartNote_VelocityOutOfRange_Throws(int velocity)
    {
        var state = new BrowserNoteInputState(new NoteTimeline());

        Assert.Throws<ArgumentOutOfRangeException>(
            () => state.StartNote("pointer:1", MiddleC, TimeSpan.Zero, velocity));
    }

    [Fact]
    public void ReleaseNote_TrackedNote_CompletesItInTimelineAndReturnsNoteOff()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        BrowserInputCommand started = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90);

        BrowserInputCommand released = state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));

        Assert.Equal(BrowserInputCommandKind.NoteOff, released.Kind);
        Assert.Same(started.Note, released.Note);
        Assert.Equal(TimeSpan.FromSeconds(2), started.Note?.ReleaseTime);
        Assert.Equal(0, state.ActiveNoteCount);
    }

    [Fact]
    public void ReleaseNote_UnknownSourceId_ReturnsNoneCommandWithoutThrowing()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());

        BrowserInputCommand command = state.ReleaseNote("pointer:missing", TimeSpan.FromSeconds(1));

        Assert.Equal(BrowserInputCommandKind.None, command.Kind);
    }

    [Fact]
    public void Clear_HeldNotes_RemovesThemFromTimeline()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90);

        BrowserInputCommand command = state.Clear(TimeSpan.FromSeconds(2));

        Assert.Equal(BrowserInputCommandKind.Clear, command.Kind);
        Assert.Equal(0, state.ActiveNoteCount);
        Assert.Empty(timeline.Snapshot(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Clear_NoHeldNotes_ReturnsClearCommandWithoutThrowing()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());

        BrowserInputCommand command = state.Clear(TimeSpan.FromSeconds(1));

        Assert.Equal(BrowserInputCommandKind.Clear, command.Kind);
    }

    [Fact]
    public void ReleaseAll_HeldNotes_CompletesEveryOneAtTheGivenTime()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90);
        state.StartNote("key:KeyD", new Pitch(NoteLetter.D, 0, 4), TimeSpan.FromSeconds(1), 90);
        var releaseTime = TimeSpan.FromSeconds(2);

        BrowserInputCommand command = state.ReleaseAll(releaseTime);

        Assert.Equal(BrowserInputCommandKind.ReleaseHeldNotes, command.Kind);
        Assert.Equal(0, state.ActiveNoteCount);
        Assert.All(timeline.Snapshot(releaseTime), note => Assert.Equal(releaseTime, note.ReleaseTime));
    }

    [Fact]
    public void ReleaseAll_NoHeldNotes_ReturnsNoneCommand()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());

        BrowserInputCommand command = state.ReleaseAll(TimeSpan.FromSeconds(1));

        Assert.Equal(BrowserInputCommandKind.None, command.Kind);
    }

    [Fact]
    public void StartNote_SamePitchFromTwoDifferentSources_BothTrackedIndependently()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);

        state.StartNote("midi:roland:0:60", MiddleC, TimeSpan.FromSeconds(1), 90);
        BrowserInputCommand pointerStart = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1.1), 90);

        Assert.Equal(BrowserInputCommandKind.NoteOn, pointerStart.Kind);
        Assert.Equal(2, state.ActiveNoteCount);
    }

    [Fact]
    public void ReleaseNote_OneOfTwoSourcesHoldingSamePitch_OnlyReleasesThatSource()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        state.StartNote("midi:roland:0:60", MiddleC, TimeSpan.FromSeconds(1), 90);
        state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90);

        BrowserInputCommand released = state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));

        Assert.Equal(BrowserInputCommandKind.NoteOff, released.Kind);
        Assert.Equal(1, state.ActiveNoteCount);
    }

    [Fact]
    public void ReleaseNote_PedalDown_NoteSoundsOnUntilThePedalComesUp()
    {
        var timeline = new NoteTimeline();
        var state = new BrowserNoteInputState(timeline);
        Assert.Equal(BrowserInputCommandKind.None, state.SetPedal(isDown: true, TimeSpan.FromSeconds(0.5)).Kind);
        state.StartNote("midi:roland:0:60", MiddleC, TimeSpan.FromSeconds(1), 90);

        BrowserInputCommand released = state.ReleaseNote("midi:roland:0:60", TimeSpan.FromSeconds(2));

        Assert.Equal(BrowserInputCommandKind.NoteOff, released.Kind);
        Assert.True(released.Note!.IsHeldByPedal);
        // The key itself is up: it is not lit, and nothing that waits for keys waits for it.
        Assert.Equal(TimeSpan.FromSeconds(2), released.Note.ReleaseTime);
        Assert.Equal(0, state.ActiveNoteCount);

        BrowserInputCommand lifted = state.SetPedal(isDown: false, TimeSpan.FromSeconds(4));

        Assert.Equal(BrowserInputCommandKind.PedalUp, lifted.Kind);
        Assert.Equal(TimeSpan.FromSeconds(4), lifted.EventTime);
        Assert.Equal(TimeSpan.FromSeconds(4), released.Note.SoundEndTime);
    }

    [Fact]
    public void SetPedal_KeyStillDownWhenThePedalComesUp_IsNotReleased()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        BrowserInputCommand held = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90);
        state.SetPedal(isDown: true, TimeSpan.FromSeconds(2));

        state.SetPedal(isDown: false, TimeSpan.FromSeconds(3));

        Assert.Null(held.Note!.SoundEndTime);
        Assert.Equal(1, state.ActiveNoteCount);
    }

    /// <summary>The first message after a reconnect can say what the app knows already.</summary>
    [Fact]
    public void SetPedal_SameStateAgain_ReturnsNone()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());

        Assert.Equal(BrowserInputCommandKind.None, state.SetPedal(isDown: false, TimeSpan.FromSeconds(1)).Kind);
        state.SetPedal(isDown: true, TimeSpan.FromSeconds(2));
        Assert.Equal(BrowserInputCommandKind.None, state.SetPedal(isDown: true, TimeSpan.FromSeconds(3)).Kind);
        Assert.Equal(BrowserInputCommandKind.PedalUp, state.SetPedal(isDown: false, TimeSpan.FromSeconds(4)).Kind);
    }

    [Fact]
    public void SetPedal_ThreeSourcesHoldThePedal_ReleasesOnlyWhenAllAreUp()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(true, TimeSpan.Zero, BrowserSustainPedalSource.VirtualControl);
        state.SetPedal(true, TimeSpan.Zero, BrowserSustainPedalSource.ComputerKey);
        state.SetPedal(true, TimeSpan.Zero);
        PerformedNote note = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 80).Note!;
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));

        Assert.True(state.IsVirtualPedalDown);
        Assert.Equal(BrowserInputCommandKind.None,
            state.SetPedal(false, TimeSpan.FromSeconds(3), BrowserSustainPedalSource.VirtualControl).Kind);
        Assert.False(state.IsVirtualPedalDown);
        Assert.Equal(BrowserInputCommandKind.None,
            state.SetPedal(false, TimeSpan.FromSeconds(4)).Kind);
        Assert.True(state.IsPedalDown);
        Assert.True(note.IsHeldByPedal);

        Assert.Equal(BrowserInputCommandKind.PedalUp,
            state.SetPedal(false, TimeSpan.FromSeconds(5), BrowserSustainPedalSource.ComputerKey).Kind);
        Assert.False(state.IsPedalDown);
        Assert.Equal(TimeSpan.FromSeconds(5), note.SoundEndTime);
    }

    /// <summary>Whatever plays the key again, a string sounds once.</summary>
    [Fact]
    public void StartNote_KeyThePedalStillHolds_EndsTheEarlierNote()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(isDown: true, TimeSpan.Zero);
        PerformedNote first = state.StartNote("midi:roland:0:60", MiddleC, TimeSpan.FromSeconds(1), 90).Note!;
        PerformedNote other = state.StartNote("midi:roland:0:62", new Pitch(NoteLetter.D, 0, 4), TimeSpan.FromSeconds(1), 90).Note!;
        state.ReleaseNote("midi:roland:0:60", TimeSpan.FromSeconds(1.5));
        state.ReleaseNote("midi:roland:0:62", TimeSpan.FromSeconds(1.5));

        state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(3), 90);

        Assert.Equal(TimeSpan.FromSeconds(3), first.SoundEndTime);
        Assert.True(other.IsHeldByPedal);
    }

    /// <summary>The page is left, and the pedal goes on telling where it is.</summary>
    [Fact]
    public void ReleaseAll_PedalDown_EndsWhatItHoldsAndKeepsThePedalDown()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(isDown: true, TimeSpan.Zero);
        PerformedNote rung = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90).Note!;
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));

        BrowserInputCommand command = state.ReleaseAll(TimeSpan.FromSeconds(3));

        Assert.Equal(BrowserInputCommandKind.ReleaseHeldNotes, command.Kind);
        Assert.Equal(TimeSpan.FromSeconds(3), rung.SoundEndTime);
        PerformedNote next = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(4), 90).Note!;
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(5));
        Assert.True(next.IsHeldByPedal);
    }

    [Fact]
    public void ReleaseAll_PedalDownWithAKeyHeld_EndsTheKeysNote()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(isDown: true, TimeSpan.Zero);
        PerformedNote held = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90).Note!;

        state.ReleaseAll(TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(3), held.SoundEndTime);
    }

    /// <summary>The pedal can be down before audio runs, when there is nothing to silence and no way to.</summary>
    [Fact]
    public void ReleaseAll_PedalDownWithNothingSounding_ReturnsNone()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(isDown: true, TimeSpan.Zero);

        Assert.Equal(BrowserInputCommandKind.None, state.ReleaseAll(TimeSpan.FromSeconds(1)).Kind);
    }

    [Fact]
    public void HasSoundingNotes_KeyThenPedal_IsTrueUntilNeitherHoldsANote()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(true, TimeSpan.FromSeconds(1));
        Assert.False(state.HasSoundingNotes);

        state.StartNote("pointer:1", new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1), 80);
        Assert.True(state.HasSoundingNotes);
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));
        Assert.True(state.HasSoundingNotes);

        state.SetPedal(false, TimeSpan.FromSeconds(3));
        Assert.False(state.HasSoundingNotes);
    }

    /// <summary>A run that starts silences what sounds, but the learner's foot is still on the pedal.</summary>
    [Fact]
    public void Clear_PedalDown_EndsWhatItHoldsAndKeepsThePedalDown()
    {
        var state = new BrowserNoteInputState(new NoteTimeline());
        state.SetPedal(isDown: true, TimeSpan.Zero);
        PerformedNote rung = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(1), 90).Note!;
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(2));

        state.Clear(TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(3), rung.SoundEndTime);
        PerformedNote next = state.StartNote("pointer:1", MiddleC, TimeSpan.FromSeconds(4), 90).Note!;
        state.ReleaseNote("pointer:1", TimeSpan.FromSeconds(5));
        Assert.True(next.IsHeldByPedal);
    }
}
