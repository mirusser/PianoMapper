using PianoMapper.Music;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class FreePlayClockTests
{
    [Fact]
    public void GetStaffTime_NoKeyPressed_StaysAtZeroHoweverLongAudioRuns()
    {
        var clock = new FreePlayClock();

        Assert.Null(clock.StartTime);
        Assert.Equal(TimeSpan.Zero, clock.GetStaffTime(AtSeconds(0.5)));
        Assert.Equal(TimeSpan.Zero, clock.GetStaffTime(AtSeconds(90)));
    }

    [Fact]
    public void GetStaffTime_AfterTheFirstKey_CountsFromThatKey()
    {
        var clock = new FreePlayClock();

        clock.KeyPressed(AtSeconds(90));

        Assert.Equal(AtSeconds(90), clock.StartTime);
        Assert.Equal(TimeSpan.Zero, clock.GetStaffTime(AtSeconds(90)));
        Assert.Equal(AtSeconds(2.5), clock.GetStaffTime(AtSeconds(92.5)));
    }

    [Fact]
    public void GetStaffTime_AudioClockStillBehindTheFirstKey_IsZero()
    {
        var clock = new FreePlayClock();

        clock.KeyPressed(AtSeconds(90));

        Assert.Equal(TimeSpan.Zero, clock.GetStaffTime(AtSeconds(89.98)));
    }

    [Fact]
    public void KeyPressed_LaterKey_LeavesTheStartWhereItIs()
    {
        var clock = new FreePlayClock();
        clock.KeyPressed(AtSeconds(90));

        clock.KeyPressed(AtSeconds(95));

        Assert.Equal(AtSeconds(90), clock.StartTime);
    }

    [Fact]
    public void PlaceOnStaff_FirstChordReachesThePageOutOfOrder_KeepsBothNotes()
    {
        var clock = new FreePlayClock();
        PerformedNote handledFirst = Note(NoteLetter.C, 90.004);
        PerformedNote pressedFirst = Note(NoteLetter.E, 90);
        clock.KeyPressed(handledFirst.StartTime);
        clock.KeyPressed(pressedFirst.StartTime);

        IReadOnlyList<PerformedNote> notes = clock.PlaceOnStaff([handledFirst, pressedFirst]);

        Assert.Equal([AtSeconds(0.004), TimeSpan.Zero], notes.Select(note => note.StartTime));
    }

    [Fact]
    public void PlaceOnStaff_AfterTheFirstKey_PutsThatKeyOnTheFirstBeat()
    {
        var clock = new FreePlayClock();
        clock.KeyPressed(AtSeconds(90));

        IReadOnlyList<PerformedNote> notes = clock.PlaceOnStaff(
            [Note(NoteLetter.C, 90, 90.5), Note(NoteLetter.D, 91)]);

        Assert.Equal([NoteLetter.C, NoteLetter.D], notes.Select(note => note.Pitch.Letter));
        Assert.Equal([TimeSpan.Zero, AtSeconds(1)], notes.Select(note => note.StartTime));
        Assert.Equal([AtSeconds(0.5), null], notes.Select(note => note.ReleaseTime));
    }

    [Fact]
    public void PlaceOnStaff_NotesPlayedBeforeTheFirstKey_LeavesThemOut()
    {
        // Played in an exercise that has just ended; the timeline keeps them for some seconds.
        PerformedNote exerciseNote = Note(NoteLetter.G, 80, 80.5);
        var clock = new FreePlayClock();

        Assert.Empty(clock.PlaceOnStaff([exerciseNote]));

        clock.KeyPressed(AtSeconds(82));

        PerformedNote note = Assert.Single(clock.PlaceOnStaff([exerciseNote, Note(NoteLetter.C, 82)]));
        Assert.Equal(NoteLetter.C, note.Pitch.Letter);
    }

    [Fact]
    public void PlaceOnStaff_VisibleStart_KeepsNotesSustainedAcrossTheBoundary()
    {
        var clock = new FreePlayClock();
        clock.KeyPressed(AtSeconds(90));
        PerformedNote crossing = Note(NoteLetter.E, 99, 101) with { Velocity = 92 };

        IReadOnlyList<PerformedNote> notes = clock.PlaceOnStaff(
            [Note(NoteLetter.C, 90, 91), crossing, Note(NoteLetter.G, 100)], AtSeconds(100));

        Assert.Equal([NoteLetter.E, NoteLetter.G], notes.Select(note => note.Pitch.Letter));
        Assert.Equal(AtSeconds(9), notes[0].StartTime);
        Assert.Equal(AtSeconds(11), notes[0].ReleaseTime);
        Assert.Equal(92, notes[0].Velocity);
    }

    [Fact]
    public void Reset_AfterPlaying_WaitsForTheNextKeyAgain()
    {
        PerformedNote earlier = Note(NoteLetter.C, 90, 90.5);
        var clock = new FreePlayClock();
        clock.KeyPressed(earlier.StartTime);

        clock.Reset();

        Assert.Null(clock.StartTime);
        Assert.Equal(TimeSpan.Zero, clock.GetStaffTime(AtSeconds(95)));
        Assert.Empty(clock.PlaceOnStaff([earlier]));

        clock.KeyPressed(AtSeconds(100));

        Assert.Equal(AtSeconds(1), clock.GetStaffTime(AtSeconds(101)));
    }

    private static TimeSpan AtSeconds(double seconds) => TimeSpan.FromSeconds(seconds);

    private static PerformedNote Note(NoteLetter letter, double startSeconds, double? releaseSeconds = null) =>
        new()
        {
            Pitch = new Pitch(letter, 0, 4),
            StartTime = AtSeconds(startSeconds),
            ReleaseTime = releaseSeconds is { } release ? AtSeconds(release) : null,
        };
}
