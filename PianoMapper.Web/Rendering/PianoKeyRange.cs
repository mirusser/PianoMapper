using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The keys the 88-key piano shows while it is wider than its card. The piano moves when it gets another instance, so this
/// is a class without value equality: the next exercise places the piano anew, also when its range is the same.
/// </summary>
public sealed class PianoKeyRange
{
    /// <summary>For playing freely.</summary>
    internal static readonly PianoKeyRange MiddleC = new(60, 60);

    internal PianoKeyRange(int lowestMidiNumber, int highestMidiNumber)
    {
        LowestMidiNumber = ClampToPiano(lowestMidiNumber);
        HighestMidiNumber = ClampToPiano(highestMidiNumber);
    }

    internal int LowestMidiNumber { get; }

    internal int HighestMidiNumber { get; }

    /// <summary>All keys the exercise can ask for, not only those it does, so that the piano does not hint at its notes.</summary>
    internal static PianoKeyRange ForExercise(SightReadingExerciseOptions options) =>
        Containing(SightReadingExerciseComposer.GetPossiblePitches(options))!;

    /// <summary>The keys of a score's notes, or null when it has none.</summary>
    internal static PianoKeyRange? ForScore(Score score) =>
        Containing(score.Measures.SelectMany(measure => measure.Notes).Select(note => note.Pitch));

    private static PianoKeyRange? Containing(IEnumerable<Pitch> pitches)
    {
        int[] midiNumbers = [.. pitches.Select(pitch => pitch.MidiNumber)];
        return midiNumbers.Length == 0 ? null : new PianoKeyRange(midiNumbers.Min(), midiNumbers.Max());
    }

    private static int ClampToPiano(int midiNumber) => Math.Clamp(
        midiNumber,
        FullPianoKeyboardLayout.LowestMidiNumber,
        FullPianoKeyboardLayout.HighestMidiNumber);
}
