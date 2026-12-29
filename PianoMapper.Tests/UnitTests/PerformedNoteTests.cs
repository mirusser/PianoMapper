using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class PerformedNoteTests
{
    [Fact]
    public void Completed_PitchAndTimes_ReturnsTheNoteAlreadyReleased()
    {
        var pitch = new Pitch(NoteLetter.C, 0, 4);

        PerformedNote note = PerformedNote.Completed(pitch, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1.5));

        Assert.Equal(pitch, note.Pitch);
        Assert.Equal(TimeSpan.FromSeconds(1), note.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(1.5), note.ReleaseTime);
    }

    [Fact]
    public void RelativeTo_NoteThePedalHeld_MovesTheEndOfItsSoundToo()
    {
        PerformedNote note = PerformedNote.Completed(
            new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(11), TimeSpan.FromSeconds(12));
        note.HoldByPedal();
        Assert.True(note.RelativeTo(TimeSpan.FromSeconds(10)).IsHeldByPedal);

        note.EndPedalSound(TimeSpan.FromSeconds(15));

        Assert.Equal(TimeSpan.FromSeconds(5), note.RelativeTo(TimeSpan.FromSeconds(10)).SoundEndTime);
    }
}
