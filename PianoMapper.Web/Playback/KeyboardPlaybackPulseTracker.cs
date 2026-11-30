using PianoMapper.Music;

namespace PianoMapper.Web.Playback;

internal sealed class KeyboardPlaybackPulseTracker
{
    private int processedCount;

    // BrowserScorePlayback returns started notes in onset order; that prefix grows until start or resume resets it.
    internal IReadOnlyList<int> GetNewPitches(IReadOnlyList<PerformedNote> startedNotes)
    {
        int previousCount = Math.Min(processedCount, startedNotes.Count);
        processedCount = startedNotes.Count;
        return [.. startedNotes.Skip(previousCount).Select(note => note.Pitch.MidiNumber).Distinct()];
    }

    internal void Reset() => processedCount = 0;
}
