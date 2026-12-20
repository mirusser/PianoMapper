using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Visible staff or barline coverage that the retained recognition could not account for.</summary>
internal sealed record PhotoCoverage(int MissingStaves, int MissingBars, bool IsUnverified = false)
{
    private const string FieldName = "photo-coverage";

    internal bool IsIncomplete => MissingStaves > 0 || MissingBars > 0 || IsUnverified;

    internal void Write(XDocument score) => SuspectMeasures.WriteField(score, FieldName,
        $"{MissingStaves.ToString(CultureInfo.InvariantCulture)} {MissingBars.ToString(CultureInfo.InvariantCulture)} {(IsUnverified ? 1 : 0)}");

    internal static PhotoCoverage? Read(XDocument score)
    {
        string? value = score.Descendants().FirstOrDefault(element => element.Name.LocalName == "miscellaneous-field" &&
            element.Attribute("name")?.Value == FieldName)?.Value;
        return value?.Split(' ') is [var first, var second, var unverified] && int.TryParse(first, out int staves) && int.TryParse(second, out int bars) &&
            staves >= 0 && bars >= 0 ? new PhotoCoverage(staves, bars, unverified == "1") : null;
    }
}
