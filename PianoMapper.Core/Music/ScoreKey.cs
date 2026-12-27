namespace PianoMapper.Music;

/// <summary>
/// The major or minor key of a score. A key signature stands for one key of each, and a file that says which is often wrong
/// (notation programs write "major" by default), so the ending decides.
/// </summary>
public static class ScoreKey
{
    private const double BeatComparisonTolerance = 1e-9;
    private const string LettersInFifths = "FCGDAEB";

    // Where the tonics of the signature without sharps and flats, C and A, stand in LettersInFifths.
    private const int MajorTonicPosition = 1;
    private const int MinorTonicPosition = 4;

    /// <summary>
    /// The key's name, e.g. "A minor" or "F♯ major", when the piece comes to its end on the tonic of the major or the minor
    /// key of its opening signature. Null when it ends on another note, or without a final barline: then the notes do not say.
    /// </summary>
    public static string? FindName(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (score.Measures.Count == 0)
        {
            return null;
        }

        // A piece that goes back and stops at its Fine ends there, and not with what is printed last.
        int lastIndex = ScorePlayOrder.Create(score, 0, score.Measures.Count - 1)[^1];
        ScoreMeasure last = score.Measures[lastIndex];
        if (last.Notes.Count == 0 ||
            (lastIndex == score.Measures.Count - 1 &&
            last.RightBarline is not ({ Style: ScoreBarlineStyle.Final } or { Repeat: ScoreRepeatDirection.Backward })))
        {
            return null;
        }

        double lastOnset = last.Notes.Max(note => note.BeatOffset);
        Pitch bass = last.Notes
            .Where(note => note.BeatOffset + MusicalTime.GetBeats(note.NoteValue, score.TimeSignature) >
                lastOnset + BeatComparisonTolerance)
            .Select(note => note.Pitch)
            .MinBy(pitch => pitch.MidiNumber);
        return IsTonic(bass, score.KeyFifths + MajorTonicPosition) ? $"{TonicName(bass)} major"
            : IsTonic(bass, score.KeyFifths + MinorTonicPosition) ? $"{TonicName(bass)} minor"
            : null;
    }

    private static bool IsTonic(Pitch pitch, int position)
    {
        int alter = (int)Math.Floor((double)position / LettersInFifths.Length);
        return pitch.Alter == alter && $"{pitch.Letter}"[0] == LettersInFifths[position - (alter * LettersInFifths.Length)];
    }

    private static string TonicName(Pitch pitch) =>
        $"{pitch.Letter}{pitch.Alter switch { > 0 => "♯", < 0 => "♭", _ => string.Empty }}";
}
