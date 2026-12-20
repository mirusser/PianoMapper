using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>The notes struck together in one voice of a bar, or a rest, as Audiveris read them.</summary>
/// <param name="Notes">The MusicXML notes, the one the others join first.</param>
/// <param name="X">Where it is printed, in tenths of a staff space; null for a rest that fills the bar.</param>
/// <param name="BeamGroup">The beam it is under, counted within the bar, or null.</param>
/// <param name="Written">Its rhythm as read.</param>
internal sealed record BarChord(XElement[] Notes, int Staff, string Voice, double? X, int? BeamGroup, ChordRhythm Written)
{
    internal bool FillsBar => X is null;

    /// <returns>The chords in document order, or null when one has no position or no note type to go by.</returns>
    internal static BarChord[]? ReadAll(RecognizedBar bar, BarRhythm rhythm)
    {
        var chords = new List<BarChord>();
        var openBeams = new Dictionary<(int Staff, string Voice), int>();
        int beams = 0;
        long cursor = 0;
        foreach (var element in bar.Measure.Elements())
        {
            long duration = rhythm.ToTicks(RecognizedBar.ReadNumber(element, "duration") ?? 0, bar.Divisions);
            switch (element.Name.LocalName)
            {
                case "backup":
                    cursor -= duration;
                    break;
                case "forward":
                    cursor += duration;
                    break;
                case "note" when Child(element, "chord") is not null && chords.Count > 0:
                    chords[^1] = chords[^1] with { Notes = [.. chords[^1].Notes, element] };
                    break;
                case "note":
                    int staff = RecognizedBar.ReadNumber(element, "staff") ?? 1;
                    string voice = Child(element, "voice")?.Value.Trim() ?? "1";
                    bool fillsBar = Child(element, "rest")?.Attribute("measure")?.Value == "yes";
                    double? x = ReadPosition(element);
                    int type = Array.IndexOf(BarRhythm.Types, Child(element, "type")?.Value.Trim());
                    if (!fillsBar && (x is null || type < 0))
                    {
                        return null;
                    }

                    string? beam = Child(element, "beam")?.Value.Trim();
                    if (beam == "begin")
                    {
                        openBeams[(staff, voice)] = beams++;
                    }

                    XElement? ratio = Child(element, "time-modification");
                    chords.Add(new BarChord(
                        [element],
                        staff,
                        voice,
                        fillsBar ? null : x,
                        beam is not null && openBeams.TryGetValue((staff, voice), out int group) ? group : null,
                        new ChordRhythm(
                            cursor,
                            type,
                            RecognizedBar.Children(element, "dot").Count(),
                            ratio is null ? 1 : RecognizedBar.ReadNumber(ratio, "actual-notes") ?? 1,
                            ratio is null ? 1 : RecognizedBar.ReadNumber(ratio, "normal-notes") ?? 1)));
                    if (beam == "end")
                    {
                        openBeams.Remove((staff, voice));
                    }

                    cursor += duration;
                    break;
            }
        }

        return [.. chords.Select(chord => chord.FillsBar ? chord : chord with { X = GetColumn(chord.Notes) })];
    }

    /// <summary>Where most of the noteheads stand; one that has no room there stands beside them.</summary>
    internal static double GetColumn(IEnumerable<XElement> notes)
    {
        double[] places = [.. notes.Select(ReadPosition).OfType<double>().Order()];
        return places[places.Length / 2];
    }

    private static double? ReadPosition(XElement note) =>
        double.TryParse(note.Attribute("default-x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : null;

    private static XElement? Child(XElement parent, string name) => RecognizedBar.Children(parent, name).FirstOrDefault();
}
