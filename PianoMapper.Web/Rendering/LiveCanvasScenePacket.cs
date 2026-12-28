using System.Runtime.InteropServices;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The hot path for free-play drawing. Transfers changed measure geometry as a Blazor byte array,
/// avoiding decimal number formatting and per-property JSON serialization on the audio/input thread.
/// The matching reader is unpackLiveScene in canvas.js. Score scenes retain the JSON contract.
/// </summary>
internal static class LiveCanvasScenePacket
{
    private const double Version = 1;

    internal static byte[] Pack(LiveGrandStaffRowParts parts, LiveGrandStaffRowParts? previous)
    {
        var values = new List<double>(512) { Version, parts.Measures.Count };
        WriteScene(values, parts.Base);
        for (int index = 0; index < parts.Measures.Count; index++)
        {
            GrandStaffScene measure = parts.Measures[index];
            bool isUnchanged = previous is not null && index < previous.Measures.Count &&
                ReferenceEquals(previous.Measures[index], measure);
            values.Add(isUnchanged ? 0 : 1);
            if (!isUnchanged)
            {
                WriteScene(values, measure);
            }
        }

        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values)).ToArray();
    }

    private static void WriteScene(List<double> values, GrandStaffScene scene)
    {
        values.Add(scene.VerticalFitScale);
        values.Add(scene.Lines.Count);
        values.Add(scene.Glyphs.Count);
        values.Add(scene.Notes.Count);
        values.Add(scene.HeadShifts.Count);
        values.Add(scene.Ties.Count);
        values.Add(scene.Bands.Count);

        foreach (GrandStaffLine line in scene.Lines)
        {
            values.Add(line.X0);
            values.Add(line.Y0);
            values.Add(line.X1);
            values.Add(line.Y1);
            values.Add((int)line.Kind);
            values.Add(line.IsWholeNoteLedger ? 1 : 0);
        }

        foreach (GrandStaffGlyph glyph in scene.Glyphs)
        {
            WriteText(values, glyph.Text);
            values.Add(glyph.X);
            values.Add(glyph.Y);
            values.Add((int)glyph.Kind);
            values.Add(glyph.Height ?? double.NaN);
            values.Add(glyph.IsActive ? 1 : 0);
            values.Add(glyph.Verdict is { } verdict ? (int)verdict : double.NaN);
            values.Add(glyph.Dots);
            values.Add(glyph.NoteX ?? double.NaN);
            values.Add(glyph.AnchorX ?? double.NaN);
            values.Add(glyph.SignatureX ?? double.NaN);
            values.Add(glyph.RoomEndX ?? double.NaN);
        }

        foreach (GrandStaffNote note in scene.Notes)
        {
            WriteText(values, note.Label);
            values.Add(note.X);
            values.Add(note.Y);
            values.Add(note.DurationSeconds);
            int flags = (note.IsActive ? 1 : 0) | (note.IsFilled ? 2 : 0) | (note.HasStem ? 4 : 0) |
                (note.HasDot ? 8 : 0) | (note.IsWhole ? 16 : 0);
            values.Add(flags);
            values.Add((int)note.StemDirection);
            values.Add(note.FlagCount);
            values.Add(note.DurationEndX ?? double.NaN);
            values.Add(note.StemEndY ?? double.NaN);
            values.Add(note.LabelY ?? double.NaN);
            values.Add(note.LabelFontScale);
            values.Add(note.DurationGrowthLimitX ?? double.NaN);
            values.Add(note.DotAnchorX ?? double.NaN);
            values.Add(note.DotLimitX ?? double.NaN);
            values.Add(note.DotOffsetInHalfSpaces);
            values.Add(note.Verdict is { } verdict ? (int)verdict : double.NaN);
        }

        foreach (GrandStaffHeadShift shift in scene.HeadShifts)
        {
            values.Add(shift.X);
            values.Add(shift.ColumnX);
            values.Add(shift.DistanceInStaffSpaces);
            values.Add(shift.LimitX);
            values.Add(shift.ColumnLimitX ?? double.NaN);
        }

        foreach (GrandStaffTie tie in scene.Ties)
        {
            values.Add(tie.X0);
            values.Add(tie.Y0);
            values.Add(tie.X1);
            values.Add(tie.Y1);
            values.Add((int)tie.CurveDirection);
            values.Add(tie.IsActive ? 1 : 0);
            values.Add(tie.TipOffsetInStaffSpaces);
            values.Add(tie.StartInsetInStaffSpaces);
            values.Add(tie.EndInsetInStaffSpaces);
        }

        foreach (GrandStaffBand band in scene.Bands)
        {
            values.Add(band.X0);
            values.Add(band.Y0);
            values.Add(band.X1);
            values.Add(band.Y1);
        }
    }

    private static void WriteText(List<double> values, string text)
    {
        values.Add(text.Length);
        foreach (char character in text)
        {
            values.Add(character);
        }
    }
}
