using System.IO.Compression;
using System.Text;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Scores as Audiveris exports them.</summary>
internal static class RecognizedScore
{
    private const string Mozart = "Mozart_K331_1st-mov";

    /// <summary>
    /// What the app's converter returns for one of the complex PDF fixtures, without the log. The readings it did not keep
    /// are stored for Mozart only, the one score that borrows a bar from them, and without their project files.
    /// </summary>
    internal static AudiverisReading ReadStored(string name) => new(ReadFixture(name), string.Empty)
    {
        Project = File.ReadAllBytes(PrintedScore.GetFixturePath(name + "-audiveris.omr")),
        Pdf = File.ReadAllBytes(PrintedScore.GetFixturePath(name + ".pdf")),
        OtherReadings = name == Mozart ?
            [.. new[] { "-300dpi-triplets", "-350dpi" }.Select(reading => new AudiverisReading(ReadFixture(name + reading), string.Empty))] : [],
    };

    /// <summary>Bars of quarter notes in 3/4. Audiveris marks the ones numbered 0 or X as incomplete by design.</summary>
    internal static byte[] CreateThreeFour(params (string Number, int Quarters)[] bars)
    {
        const string attributes =
            "<attributes><divisions>1</divisions><time><beats>3</beats><beat-type>4</beat-type></time></attributes>";
        const string quarter =
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>";
        IEnumerable<string> measures = bars.Select((bar, index) =>
            $"<measure number=\"{bar.Number}\"{(bar.Number[0] is '0' or 'X' ? " implicit=\"yes\"" : string.Empty)}>" +
            $"{(index == 0 ? attributes : string.Empty)}{string.Concat(Enumerable.Repeat(quarter, bar.Quarters))}</measure>");
        return Create(string.Concat(measures));
    }

    /// <param name="measures">The MusicXML of every <c>measure</c>.</param>
    internal static byte[] Create(string measures)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "META-INF/container.xml", "<container><rootfiles><rootfile full-path=\"score.xml\"/></rootfiles></container>");
            Write(archive, "score.xml", $"""
                <score-partwise>
                  <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
                  <part id="P1">{measures}</part>
                </score-partwise>
                """);
        }

        return output.ToArray();
    }

    private static byte[] ReadFixture(string name) => File.ReadAllBytes(PrintedScore.GetFixturePath(name + "-audiveris.mxl"));

    private static void Write(ZipArchive archive, string name, string contents)
    {
        var entry = archive.CreateEntry(name);
        // The same score is the same bytes whenever it is made.
        entry.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(contents);
    }
}
