using System.Globalization;
using System.Text;
using PianoMapper.Music;

namespace PianoMapper.Web.Components;

/// <summary>
/// Engraves the opening of the right hand of "Für Elise" (WoO 59) for the <see cref="HeaderStaff"/>, as Mutopia prints it (piece
/// 931, after Breitkopf &amp; Härtel, 1888). The five lines come down below the ☰ button and turn to the right in front of the
/// clef. Everything is in pixels, unless it says staff spaces.
/// </summary>
internal sealed class HeaderStaffLayout
{
    /// <summary>The middle of the five bends: right of the ☰ button's corner, so that the innermost one stays clear of it.</summary>
    internal const double BendX = 58;
    /// <summary>Low enough for the clef, which reaches over the staff, to stay inside the picture.</summary>
    internal const double BendY = 2.5;

    private const double InnermostBend = 14;

    /// <summary>The half pixel puts the middle of every line on a row of pixels.</summary>
    private const double TopLine = BendY + InnermostBend;

    /// <summary>The picture cuts the lines off at its end.</summary>
    private const double PastAnyScreen = 9999;

    // In staff spaces, as in a LevelPictureLayout.
    private const double HeadReach = 0.595;
    private const double SignGap = 0.3;
    private const double StemLength = 3;
    private const double StemWidth = 0.15;
    private const double BeamThickness = 0.5;
    private const double SecondBeam = 0.75;
    private const double LedgerLineReach = 1;
    /// <summary>The G line.</summary>
    private const double ClefDepth = 3;

    private static readonly Note B4 = new(NoteLetter.B, 4);
    private static readonly Note C5 = new(NoteLetter.C, 5);
    private static readonly Note DSharp5 = new(NoteLetter.D, 5, CanvasOutline.Sharp);
    private static readonly Note DNatural5 = new(NoteLetter.D, 5, CanvasOutline.Natural);
    private static readonly Note E5 = new(NoteLetter.E, 5);
    private static readonly Note A4 = new(NoteLetter.A, 4);
    private static readonly Note C4 = new(NoteLetter.C, 4);
    private static readonly Note E4 = new(NoteLetter.E, 4);

    private readonly double noteGap;
    private readonly StringBuilder lines = new();
    private readonly StringBuilder stemsAndBeams = new();
    private readonly List<(double X, double Y)> heads = [];
    private readonly List<(string Outline, string Transform)> glyphs = [];

    /// <summary>Where the next note goes.</summary>
    private double x;

    private HeaderStaffLayout(double space, double noteGap, bool isWhole)
    {
        Space = space;
        this.noteGap = noteGap;
        for (int line = 0; line < 5; line++)
        {
            double radius = InnermostBend + line * space;
            AddLine($"M{BendX - radius:0.##} {BendY:0.##}a{radius:0.##} {radius:0.##} 0 0 0 {radius:0.##} {radius:0.##}H{PastAnyScreen}");
        }

        x = AddMeter(AddSign(CanvasOutline.Treble, BendX + 0.3 * space, ClefDepth) + 0.5 * space) + 0.7 * noteGap;
        AddSixteenths(isUp: false, 4, 4.3, E5, DSharp5);
        AddBarline();
        AddSixteenths(isUp: false, 4.3, 4.9, E5, DSharp5, E5, B4, DNatural5, C5);
        AddBarline();
        AddEighth(A4);
        if (isWhole)
        {
            AddSixteenthRest();
            AddSixteenths(isUp: true, 0.9, -0.2, C4, E4, A4);
            AddBarline();
        }
    }

    /// <summary>For wide windows.</summary>
    internal static HeaderStaffLayout Wide { get; } = new(space: 9, noteGap: 30, isWhole: true);

    /// <summary>For an upright phone, which has room up to the third measure's first note.</summary>
    internal static HeaderStaffLayout Narrow { get; } = new(space: 8, noteGap: 17.5, isWhole: false);

    /// <summary>The distance between two staff lines.</summary>
    internal double Space { get; }

    /// <summary>Down to the clef's tail, with a pixel to spare.</summary>
    internal double Height => Math.Ceiling(GetY(ClefDepth + CanvasOutline.Treble.Top + CanvasOutline.Treble.Height)) + 1;

    /// <summary>The staff lines, barlines and ledger lines, to be stroked.</summary>
    internal string Lines => lines.ToString();

    /// <summary>To be filled.</summary>
    internal string StemsAndBeams => stemsAndBeams.ToString();

    internal IReadOnlyList<(double X, double Y)> Heads => heads;

    internal IReadOnlyList<(string Outline, string Transform)> Glyphs => glyphs;

    /// <summary>A note, and the sign in front of it.</summary>
    private sealed record Note(NoteLetter Letter, int Octave, StaffGlyph? Sign = null)
    {
        internal int Step { get; } = StaffSteps.GetStep(new Pitch(Letter, 0, Octave), Staff.Treble);
    }

    /// <summary>The height of a line or space, in staff spaces below the top line.</summary>
    private static double GetDepth(int step) => 4 - step / 2.0;

    private double GetY(double depth) => TopLine + depth * Space;

    /// <summary>Adds a sign at the depth it belongs to and returns where it ends.</summary>
    private double AddSign(StaffGlyph sign, double left, double depth)
    {
        glyphs.Add((sign.Outline, sign.PlaceOn(left, GetY(depth), Space)));
        return left + sign.Width * Space;
    }

    private double AddMeter(double left)
    {
        (StaffGlyph upper, StaffGlyph lower) = (CanvasOutline.Digits[3], CanvasOutline.Digits[8]);
        double width = Math.Max(upper.Width, lower.Width) * Space;
        AddSign(upper, left + (width - upper.Width * Space) / 2, 1);
        AddSign(lower, left + (width - lower.Width * Space) / 2, 3);
        return left + width;
    }

    /// <summary>Notes on two beams, whose outer edge goes from one depth to another.</summary>
    private void AddSixteenths(bool isUp, double from, double to, params ReadOnlySpan<Note> notes)
    {
        double[] stems = new double[notes.Length];
        for (int index = 0; index < notes.Length; index++)
        {
            stems[index] = AddHead(notes[index]) + (isUp ? HeadReach - StemWidth : -HeadReach) * Space;
        }

        double GetEdge(double stem) => from + (to - from) * (stem - stems[0]) / (stems[^1] - stems[0]);
        for (int index = 0; index < notes.Length; index++)
        {
            AddStem(stems[index], notes[index], GetEdge(stems[index]));
        }

        double inwards = isUp ? 1 : -1;
        double end = stems[^1] + StemWidth * Space;
        foreach (double beam in (double[])[0, SecondBeam])
        {
            (double left, double right) = (GetY(from + inwards * beam), GetY(to + inwards * beam));
            double thickness = inwards * BeamThickness * Space;
            AddInk($"M{stems[0]:0.##} {left:0.##}L{end:0.##} {right:0.##}v{thickness:0.##}L{stems[0]:0.##} {left + thickness:0.##}Z");
        }
    }

    private void AddEighth(Note note)
    {
        double stem = AddHead(note) + (HeadReach - StemWidth) * Space;
        double end = GetDepth(note.Step) - StemLength;
        AddStem(stem, note, end);
        glyphs.Add((CanvasOutline.Flag.Outline, CanvasOutline.Flag.Place(stem + StemWidth * Space, GetY(end), Space)));
    }

    private void AddSixteenthRest()
    {
        const double Height = 2.8;
        x += 0.6 * noteGap;
        double left = x - StaffGlyph.SixteenthRest.WidthAt(Height * Space) / 2;
        glyphs.Add((StaffGlyph.SixteenthRest.Outline, StaffGlyph.SixteenthRest.Place(left, GetY(0.6), Height * Space)));
        x += 1.1 * noteGap;
    }

    /// <summary>Adds a head with its sign and ledger lines, moves on to the next note and returns the head's middle.</summary>
    private double AddHead(Note note)
    {
        double y = GetY(GetDepth(note.Step));
        if (note.Sign is { } sign)
        {
            x += 0.8 * Space;
            AddSign(sign, x - (HeadReach + SignGap + sign.Width) * Space, GetDepth(note.Step));
        }

        foreach (int step in StaffSteps.GetLedgerLines(note.Step))
        {
            AddLine($"M{x - LedgerLineReach * Space:0.##} {GetY(GetDepth(step)):0.##}h{2 * LedgerLineReach * Space:0.##}");
        }

        heads.Add((x, y));
        x += noteGap;
        return heads[^1].X;
    }

    private void AddStem(double left, Note note, double end) =>
        AddInk($"M{left:0.##} {GetY(GetDepth(note.Step)):0.##}V{GetY(end):0.##}h{StemWidth * Space:0.##}V{GetY(GetDepth(note.Step)):0.##}Z");

    private void AddBarline()
    {
        double barline = Math.Floor(x - 0.4 * noteGap) + 0.5;
        AddLine($"M{barline:0.##} {TopLine:0.##}v{4 * Space:0.##}");
        x += 0.2 * noteGap;
    }

    private void AddLine(FormattableString path) => lines.Append(path.ToString(CultureInfo.InvariantCulture));

    private void AddInk(FormattableString path) => stemsAndBeams.Append(path.ToString(CultureInfo.InvariantCulture));
}
