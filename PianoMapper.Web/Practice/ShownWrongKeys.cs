using PianoMapper.Music;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Web.Practice;

/// <summary>
/// The wrong keys note checking shows on the staff, each graded against the written note of the prompt nearest to it. A key
/// stays from its press until the next key goes down (longer while it is still held), so a quick wrong key is still there to
/// read after its release.
/// </summary>
internal sealed class ShownWrongKeys
{
    private readonly List<(PerformedNote Note, WrongKeyPress Press)> shown = [];

    internal IReadOnlyList<WrongKeyPress> Presses => [.. shown.Select(item => item.Press)];

    internal bool IsEmpty => shown.Count == 0;

    /// <summary>A key goes down: the wrong keys already released stop showing.</summary>
    internal void KeyDown() => shown.RemoveAll(item => item.Note.ReleaseTime is not null);

    /// <param name="expectedNotes">The notes of the prompt the key was graded against.</param>
    /// <param name="onsetBeats">That prompt's beat; null when nothing is left to play.</param>
    internal void Add(PerformedNote note, IReadOnlySet<ScoreNote> expectedNotes, double? onsetBeats)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(expectedNotes);
        if (onsetBeats is not double beats || expectedNotes.Count == 0)
        {
            return;
        }

        ScoreNote gradedNote = expectedNotes.MinBy(expected =>
            Math.Abs(expected.Pitch.DiatonicIndex - note.Pitch.DiatonicIndex))!;
        shown.Add((note, new WrongKeyPress(note.Pitch, gradedNote, beats)));
    }

    internal void Clear() => shown.Clear();
}
