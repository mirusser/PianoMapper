using PianoMapper.Music;

namespace PianoMapper.Web.Input;

/// <summary>
/// The keys pressed on the on-screen piano before audio runs. Such a press is often the click or tap that lets the browser
/// start audio, so it waits here and is played once audio runs, instead of being lost.
/// </summary>
internal sealed class EarlyKeyPresses
{
    private readonly List<EarlyKeyPress> presses = [];

    /// <summary>Keeps the press. A pointer that slid here from another key plays only this one.</summary>
    internal void Press(string sourceNoteId, Pitch pitch)
    {
        presses.RemoveAll(press => press.SourceNoteId == sourceNoteId);
        presses.Add(new EarlyKeyPress(sourceNoteId, pitch, IsReleased: false));
    }

    /// <summary>
    /// Releases a key pressed before audio ran; false if the key is not one of those. The browser allows audio only when a
    /// finger lifts, so a tap that is over by the time audio runs is still played. While audio stays off, the key is
    /// forgotten.
    /// </summary>
    internal bool Release(string sourceNoteId, bool isAudioAllowed)
    {
        int index = presses.FindIndex(press => press.SourceNoteId == sourceNoteId);
        if (index < 0)
        {
            return false;
        }

        if (isAudioAllowed)
        {
            presses[index] = presses[index] with { IsReleased = true };
        }
        else
        {
            presses.RemoveAt(index);
        }

        return true;
    }

    /// <summary>Hands over the keys in the order they were pressed, once.</summary>
    internal IReadOnlyList<EarlyKeyPress> Take()
    {
        EarlyKeyPress[] taken = [.. presses];
        presses.Clear();
        return taken;
    }
}

internal sealed record EarlyKeyPress(string SourceNoteId, Pitch Pitch, bool IsReleased);
