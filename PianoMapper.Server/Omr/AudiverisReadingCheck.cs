using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Counts what an Audiveris reading gets wrong by its own account, from its MusicXML and its log.</summary>
internal static partial class AudiverisReadingCheck
{
    internal static AudiverisReadingProblems Find(byte[] compressedMusicXml, string log)
    {
        ArgumentNullException.ThrowIfNull(compressedMusicXml);
        ArgumentNullException.ThrowIfNull(log);

        XDocument score = MusicXmlArchive.Open(compressedMusicXml).Score;
        RecognizedBar[] bars = RecognizedBar.ReadAll(score);
        return new AudiverisReadingProblems(
            FindPositions(bars, index => bars[index].IsOverfull),
            FindPositions(bars, index => bars[index].IsShort && !RecognizedBar.CompletesPickup(bars, index)),
            [.. LostMeasurePattern().Matches(log)
                .Select(match => (ReadNumber(match, "page"), ReadNumber(match, "number"))).Distinct()],
            MissingClefPattern().Count(log))
        {
            SuspectMeasures = SuspectMeasures.Read(score),
            Coverage = PhotoCoverage.Read(score),
        };
    }

    private static int[] FindPositions(RecognizedBar[] bars, Predicate<int> isWrong) =>
        [.. Enumerable.Range(0, bars.Length).Where(index => isWrong(index)).Select(index => index + 1)];

    private static int ReadNumber(Match match, string group) =>
        int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"Error visiting Measure\{#(?<number>\d+)\} in \{Page#(?<page>\d+)")]
    private static partial Regex LostMeasurePattern();

    [GeneratedRegex(@"Staff#\d+ no recognized header clef")]
    private static partial Regex MissingClefPattern();
}
