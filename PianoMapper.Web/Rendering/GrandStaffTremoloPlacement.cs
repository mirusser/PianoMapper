using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The room that tremolo strokes take, in staff spaces, as in the music-theory book (pp. 122 and 307): canvas.js draws them
/// this size, and a stem that is too short for them is made longer.
/// </summary>
internal static class GrandStaffTremoloPlacement
{
    internal const double StrokeSpacing = 0.73;

    // One slanted stroke, from its lowest corner to its highest one.
    private const double StrokeHeight = 1.05;
    private const double HeadReach = 0.5;
    private const double Gap = 0.2;
    private const double WholeNoteGap = 0.35;
    // How far down its stem a flag hangs before it curls back.
    private const double FlagReach = 2.1;
    internal const double BeamThickness = 0.5;

    /// <summary>The most strokes that a chord's notes are written with: a file may give them to one of its notes only.</summary>
    internal static int GetMarks(IEnumerable<ScoreNote> chord, ScoreTremoloKind kind) =>
        chord.Select(note => note.Tremolo is { } tremolo && tremolo.Kind == kind ? tremolo.Marks : 0).Max();

    /// <summary>Whether a note is one of two that alternate, which its half length stands for: it is in no tuplet of two.</summary>
    internal static bool IsOfAPair(ScoreNote note) =>
        note.Tremolo is { Kind: ScoreTremoloKind.Start or ScoreTremoloKind.Stop } &&
        note.NoteValue.TupletActualNotes == 2 * note.NoteValue.TupletNormalNotes;

    internal static double GetHeight(int marks) => StrokeHeight + ((marks - 1) * StrokeSpacing);

    /// <summary>The shortest stem that holds strokes between its nearest head and its beams or flag.</summary>
    internal static double GetMinimumStemLength(int marks, double lengthOfBeamsOrFlag) =>
        HeadReach + Gap + GetHeight(marks) + Gap + lengthOfBeamsOrFlag;

    /// <summary>How much of a stem, from its end, its beams or flag take.</summary>
    internal static double GetLengthOfBeamsOrFlag(int beamCount, int flagCount, double beamSpacing) =>
        beamCount > 0 ? BeamThickness + ((beamCount - 1) * beamSpacing)
        : flagCount > 0 ? FlagReach
        : 0;

    /// <summary>How far from the nearest head the middle of the strokes is on a stem: halfway along what is free of it.</summary>
    internal static double GetDistanceOnStem(double stemLength, double lengthOfBeamsOrFlag) =>
        (HeadReach + stemLength - lengthOfBeamsOrFlag) / 2;

    internal static double GetDistanceFromWholeNote(int marks) => HeadReach + WholeNoteGap + (GetHeight(marks) / 2);
}
