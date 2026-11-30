using PianoMapper.Music;
using PianoMapper.Web.Playback;

namespace PianoMapper.Tests.UnitTests;

public sealed class KeyboardPlaybackPulseTrackerTests
{
    [Fact]
    public void GetNewPitches_RepeatedNotesAndChord_ReportsEachNewOccurrenceOnce()
    {
        var tracker = new KeyboardPlaybackPulseTracker();
        Pitch c = new(NoteLetter.C, 0, 4);
        Pitch e = new(NoteLetter.E, 0, 4);
        PerformedNote first = PerformedNote.Completed(c, TimeSpan.Zero, TimeSpan.FromSeconds(1));
        PerformedNote repeated = PerformedNote.Completed(c, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        PerformedNote chordNote = PerformedNote.Completed(e, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

        Assert.Equal([60], tracker.GetNewPitches([first]));
        Assert.Empty(tracker.GetNewPitches([first]));
        Assert.Equal([60, 64], tracker.GetNewPitches([first, repeated, chordNote]));
        Assert.Empty(tracker.GetNewPitches([first, repeated, chordNote]));
        tracker.Reset();
        Assert.Equal([60], tracker.GetNewPitches([first]));
    }
}
