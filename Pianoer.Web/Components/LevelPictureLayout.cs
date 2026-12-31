using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Web.Components;

/// <summary>
/// Engraves the example of an exercise (<see cref="SightReadingExerciseComposer.ComposeExample"/>) or of a level
/// (<see cref="ExerciseLevel.ComposeExample"/>) for its <see cref="LevelPicture"/>. Barlines are left out. The clefs and signatures stand at the left. A note stands at a share of the width after them,
/// and its parts at a distance from the middle of its head. Everything is in pixels, unless it says staff spaces.
/// </summary>
internal sealed class LevelPictureLayout
{
    internal const double Height = 64;

    // In staff spaces. A head is an ellipse with radii of 0.62 and 0.42, tilted by 22.5 degrees, so it reaches this far.
    private const double HeadReach = 0.595;
    private const double HollowHeadHeight = 1.08;
    private const double StemLength = 3;
    private const double StemWidth = 0.15;
    private const double BeamThickness = 0.5;
    private const double DotRadius = 0.2;
    private const double DotGap = 0.4;
    private const double SignGap = 0.33;

    /// <summary>As in print, a longer note takes more room than a shorter one, but less than its length would.</summary>
    private const double SpacingExponent = 0.6;

    /// <summary>The extra room, as a part of a quarter note's, after a flag, which hangs towards the next note.</summary>
    private const double RoomAfterFlag = 0.3;

    /// <summary>The part of the room that would follow the last note which is kept, so that it does not end the staff.</summary>
    private const double RoomAfterLastNote = 0.4;

    /// <summary>The extra room, as a part of a quarter note's, a sign gets in front of it where the notes stand close together, and half of it elsewhere.</summary>
    private const double RoomBeforeSign = 0.5;

    /// <summary>With more notes than this every pixel goes between them.</summary>
    private const int MostNotesWithAir = 5;

    private readonly Staff[] staves;
    private readonly List<Glyph> signatures = [];
    private readonly List<Note> notes = [];
    private readonly List<Beam> beams = [];

    internal LevelPictureLayout(SightReadingExerciseOptions exercise)
        : this(SightReadingExerciseComposer.ComposeExample(exercise), exercise.Mode.IsTimingGraded())
    {
    }

    internal LevelPictureLayout(Score example, bool isTimed)
    {
        // One row of notes, so a note's offset counts from the first measure instead of its own.
        ScoreNote[] exampleNotes = example.Measures
            .SelectMany(measure => measure.Notes)
            .Select(note => note with { BeatOffset = note.MeasureIndex * example.TimeSignature.Numerator + note.BeatOffset })
            .ToArray();
        staves = exampleNotes.Select(note => note.Staff).Distinct().Order().ToArray();
        Space = IsGrandStaff ? 4 : 6;
        StaffLeft = IsGrandStaff ? 6 : 0;
        StaffLines = staves.SelectMany(staff => Enumerable.Range(0, 5).Select(line => GetY(8 - 2 * line, staff))).ToArray();

        Dictionary<double, double> positions = SpreadOut(exampleNotes, example.TimeSignature);
        bool isCrowded = positions.Count > MostNotesWithAir;
        bool startsWithSign = exampleNotes.Any(note => note.BeatOffset == 0 && note.Accidental is not null);
        FirstNoteInset = PlaceSignatures(example.KeyFifths, isTimed ? example.TimeSignature : null)
            + (startsWithSign ? 2.4 : isCrowded ? 1.3 : 1.7) * Space;
        LastNoteInset = (exampleNotes[^1].NoteValue.Dots > 0 ? 1.7 : 1.1) * Space;
        // Short enough to touch neither the next ledger line nor a sign.
        LedgerLineReach = (isCrowded || exampleNotes.Any(note => note.Accidental is not null) ? 0.75 : 0.95) * Space;
        foreach (Staff staff in staves)
        {
            var group = new List<ScoreNote[]>();
            foreach (IGrouping<double, ScoreNote> chord in exampleNotes.Where(note => note.Staff == staff).GroupBy(note => note.BeatOffset))
            {
                group.Add([.. chord]);
                if (group[^1][0].BeamState is BeamState.None or BeamState.End)
                {
                    PlaceGroup(group, staff, positions, isTimed);
                    group.Clear();
                }
            }
        }
    }

    /// <summary>A clef, number, sign, hollow head or flag.</summary>
    internal sealed record Glyph(string Outline, string Transform);

    /// <summary>The notes on one beat of one staff.</summary>
    /// <param name="Position">Its share of the notes' width, 0 for the first beat.</param>
    /// <param name="Heads">The heights of the filled heads.</param>
    internal sealed record Note(
        double Position,
        IReadOnlyList<double> LedgerLines,
        IReadOnlyList<double> Heads,
        IReadOnlyList<Glyph> Glyphs,
        IReadOnlyList<Dot> Dots,
        Stem? Stem);

    internal sealed record Dot(double X, double Y, double Radius);

    internal sealed record Stem(double Left, double Top, double Width, double Height);

    /// <summary>A beam from one position to another, <paramref name="Shift"/> away from the middle of the heads there.</summary>
    internal sealed record Beam(double From, double To, double Shift, double FromY, double ToY, double Thickness);

    internal bool IsGrandStaff => staves.Length > 1;

    /// <summary>The distance between two staff lines.</summary>
    internal double Space { get; }

    internal double StaffLeft { get; }

    internal IReadOnlyList<double> StaffLines { get; }

    internal IReadOnlyList<Glyph> Signatures => signatures;

    /// <summary>How far the first beat stands from the left end of the picture.</summary>
    internal double FirstNoteInset { get; }

    /// <summary>How far the last beat stands from the right end at least.</summary>
    internal double LastNoteInset { get; }

    internal double LedgerLineReach { get; }

    internal IReadOnlyList<Note> Notes => notes;

    internal IReadOnlyList<Beam> Beams => beams;

    /// <summary>The height of a line or space; the half pixels put the middle of every line on a row of pixels.</summary>
    private double GetY(int step, Staff staff)
    {
        double topLine = !IsGrandStaff ? 20.5 : staff == Staff.Treble ? 8.5 : 40.5;
        return topLine + Space * (4 - step / 2.0);
    }

    /// <summary>Stands the brace, clefs, key and time signature side by side and returns where they end.</summary>
    private double PlaceSignatures(int keyFifths, TimeSignature? timeSignature)
    {
        if (IsGrandStaff)
        {
            signatures.Add(new Glyph(
                CanvasOutline.Brace.Outline,
                CanvasOutline.Brace.Place(0, StaffLines[0], StaffLines[^1] - StaffLines[0])));
        }

        double left = StaffLeft + 0.3 * Space;
        double end = left;
        foreach (Staff staff in staves)
        {
            (StaffGlyph clef, int step) = staff == Staff.Treble ? (CanvasOutline.Treble, 2) : (CanvasOutline.Bass, 6);
            end = Math.Max(end, AddSign(clef, left, GetY(step, staff)));
        }

        if (CanvasOutline.ForAlteration(Math.Sign(keyFifths)) is { } sign)
        {
            left = end + 0.35 * Space;
            for (int index = 0; index < Math.Abs(keyFifths); index++)
            {
                foreach (Staff staff in staves)
                {
                    end = AddSign(sign, left, GetY(GrandStaffSceneBuilder.GetKeySignatureOffsets(staff, keyFifths > 0)[index], staff));
                }

                left = end + 0.12 * Space;
            }
        }

        if (timeSignature is { } meter)
        {
            left = end + 0.5 * Space;
            StaffGlyph[] digits = [CanvasOutline.Digits[meter.Numerator], CanvasOutline.Digits[meter.BeatNoteValue.Denominator]];
            double width = digits.Max(digit => digit.Width) * Space;
            foreach (Staff staff in staves)
            {
                for (int index = 0; index < digits.Length; index++)
                {
                    double indent = (width - digits[index].Width * Space) / 2;
                    AddSign(digits[index], left + indent, GetY(6 - 4 * index, staff));
                }
            }

            end = left + width;
        }

        return end;
    }

    /// <summary>Puts a sign on the line or space it belongs to and returns where it ends.</summary>
    private double AddSign(StaffGlyph sign, double left, double y)
    {
        signatures.Add(new Glyph(sign.Outline, sign.PlaceOn(left, y, Space)));
        return left + sign.Width * Space;
    }

    /// <summary>The position of each beat.</summary>
    private static Dictionary<double, double> SpreadOut(IReadOnlyList<ScoreNote> exampleNotes, TimeSignature timeSignature)
    {
        (double BeatOffset, double Room)[] beats = exampleNotes
            .DistinctBy(note => note.BeatOffset)
            .Select(note => (
                note.BeatOffset,
                Math.Pow(MusicalTime.GetBeats(note.NoteValue, timeSignature), SpacingExponent) +
                    (note is { NoteValue.Denominator: 8, BeamState: BeamState.None } ? RoomAfterFlag : 0)))
            .ToArray();
        double roomBeforeSign = beats.Length > MostNotesWithAir ? RoomBeforeSign : RoomBeforeSign / 2;
        for (int index = 1; index < beats.Length; index++)
        {
            if (exampleNotes.Any(note => note.BeatOffset == beats[index].BeatOffset && note.Accidental is not null))
            {
                beats[index - 1].Room += roomBeforeSign;
            }
        }

        double all = beats.SkipLast(1).Sum(beat => beat.Room) + (beats.Length > MostNotesWithAir ? 0 : RoomAfterLastNote * beats[^1].Room);
        double before = 0;
        var positions = new Dictionary<double, double>();
        foreach ((double beatOffset, double room) in beats)
        {
            positions[beatOffset] = before / all;
            before += room;
        }

        return positions;
    }

    /// <summary>
    /// Adds one beat's notes, or all that a beam joins. Their stems go the way the note farthest from the middle line asks for
    /// and reach at least that line.
    /// </summary>
    private void PlaceGroup(IReadOnlyList<ScoreNote[]> group, Staff staff, Dictionary<double, double> positions, bool hasStems)
    {
        (double Position, int Lowest, int Highest)[] beats = group
            .Select(chord => (
                positions[chord[0].BeatOffset],
                chord.Min(note => StaffSteps.GetStep(note.Pitch, staff)),
                chord.Max(note => StaffSteps.GetStep(note.Pitch, staff))))
            .ToArray();
        bool isUp = StaffSteps.MiddleLine - beats.Min(beat => beat.Lowest) > beats.Max(beat => beat.Highest) - StaffSteps.MiddleLine;
        double middle = GetY(StaffSteps.MiddleLine, staff);
        double GetStemEnd((double Position, int Lowest, int Highest) beat) => isUp
            ? Math.Min(GetY(beat.Highest, staff) - StemLength * Space, middle)
            : Math.Max(GetY(beat.Lowest, staff) + StemLength * Space, middle);
        (double from, double to) = (beats[0].Position, beats[^1].Position);
        (double fromY, double toY) = (GetStemEnd(beats[0]), GetStemEnd(beats[^1]));
        double stemWidth = StemWidth * Space;
        double stemLeft = isUp ? HeadReach * Space - stemWidth : -HeadReach * Space;
        bool hasBeam = hasStems && group.Count > 1;

        foreach ((ScoreNote[] chord, (double Position, int Lowest, int Highest) beat) in group.Zip(beats))
        {
            Stem? stem = null;
            List<Glyph> glyphs = [.. chord.SelectMany(note => GetGlyphs(note, staff, hasStems))];
            if (hasStems && !IsWhole(chord[0]))
            {
                double start = GetY(isUp ? beat.Lowest : beat.Highest, staff);
                double end = hasBeam ? fromY + (toY - fromY) * (beat.Position - from) / (to - from) : fromY;
                stem = new Stem(stemLeft, Math.Min(start, end), stemWidth, Math.Abs(end - start));
                if (!hasBeam && chord[0].NoteValue.Denominator == 8)
                {
                    glyphs.Add(new Glyph(
                        CanvasOutline.Flag.Outline,
                        CanvasOutline.Flag.Place(stemLeft + stemWidth, end, Space, isUpsideDown: !isUp)));
                }
            }

            notes.Add(new Note(
                beat.Position,
                StaffSteps.GetLedgerLines(beat.Lowest).Union(StaffSteps.GetLedgerLines(beat.Highest)).Select(line => GetY(line, staff)).ToArray(),
                chord.Where(note => !IsHollow(note, hasStems)).Select(note => GetY(StaffSteps.GetStep(note.Pitch, staff), staff)).ToArray(),
                glyphs,
                chord.Where(note => note.NoteValue.Dots > 0).Select(note => GetDot(note, staff)).ToArray(),
                stem));
        }

        if (hasBeam)
        {
            double inwards = BeamThickness / 2 * Space * (isUp ? 1 : -1);
            beams.Add(new Beam(from, to, stemLeft + stemWidth / 2, fromY + inwards, toY + inwards, BeamThickness * Space));
        }
    }

    /// <summary>Only where a beat is played do the note values say something; elsewhere all heads are alike.</summary>
    private static bool IsHollow(ScoreNote note, bool hasStems) => hasStems && note.NoteValue.Denominator <= 2;

    private static bool IsWhole(ScoreNote note) => note.NoteValue.Denominator == 1;

    /// <summary>The sign in front of a note, and its head when that is hollow.</summary>
    private IEnumerable<Glyph> GetGlyphs(ScoreNote note, Staff staff, bool hasStems)
    {
        double y = GetY(StaffSteps.GetStep(note.Pitch, staff), staff);
        if (note.Accidental is not null && CanvasOutline.ForAlteration(note.Pitch.Alter) is { } sign)
        {
            yield return new Glyph(sign.Outline, sign.PlaceOn(-(HeadReach + SignGap + sign.Width) * Space, y, Space));
        }

        if (IsHollow(note, hasStems) && IsWhole(note))
        {
            yield return new Glyph(StaffGlyph.WholeHead.Outline, StaffGlyph.WholeHead.PlaceOn(-HeadReach * Space, y, Space));
        }
        else if (IsHollow(note, hasStems))
        {
            double height = HollowHeadHeight * Space;
            yield return new Glyph(StaffGlyph.HalfHead.Outline, StaffGlyph.HalfHead.Place(-HeadReach * Space, y - height / 2, height));
        }
    }

    /// <summary>On a line a dot is barely visible, so there it goes into the space above.</summary>
    private Dot GetDot(ScoreNote note, Staff staff)
    {
        int step = StaffSteps.GetStep(note.Pitch, staff);
        return new Dot((HeadReach + DotGap + DotRadius) * Space, GetY(step % 2 == 0 ? step + 1 : step, staff), DotRadius * Space);
    }
}
