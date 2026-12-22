using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

internal sealed class MusicXmlArchive
{
    /// <summary>The largest archive read or written, compressed or expanded: no larger than the library stores.</summary>
    internal const int MaximumArchiveBytes = ScoreArtifactRepository.MaximumArtifactBytes;

    /// <summary>The largest container or score XML document in an archive.</summary>
    internal const int MaximumXmlBytes = 1024 * 1024;

    internal const int MaximumEntries = 32;
    private const string ContainerName = "META-INF/container.xml";

    private readonly IReadOnlyDictionary<string, byte[]> entries;
    private readonly string scorePath;

    private MusicXmlArchive(IReadOnlyDictionary<string, byte[]> entries, string scorePath, string xmlText, XDocument score)
    {
        this.entries = entries;
        this.scorePath = scorePath;
        XmlText = xmlText;
        Score = score;
    }

    internal string XmlText { get; }

    internal XDocument Score { get; }

    /// <summary>Compact review copy with the exact zero-based addresses used by the patcher. The saved XML stays intact.</summary>
    internal string BuildReviewXml()
    {
        XElement root = new(Score.Root!);
        foreach (var whitespace in root.DescendantNodes().OfType<XText>()
                     .Where(node => node.Parent!.HasElements && string.IsNullOrWhiteSpace(node.Value)).ToArray())
        {
            whitespace.Remove();
        }

        foreach (var part in root.Elements().Where(element => element.Name.LocalName == "part"))
        {
            int measureIndex = 0;
            foreach (var measure in part.Elements().Where(element => element.Name.LocalName == "measure"))
            {
                measure.SetAttributeValue("review-index", measureIndex++);
                int noteIndex = 0;
                foreach (var note in measure.Elements().Where(element => element.Name.LocalName == "note"))
                {
                    note.SetAttributeValue("review-index", noteIndex++);
                }
            }
        }

        return root.ToString(SaveOptions.DisableFormatting);
    }

    internal static MusicXmlArchive Open(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length is 0 or > MaximumArchiveBytes)
        {
            throw new InvalidDataException("The MusicXML archive exceeds its size limit.");
        }

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count > MaximumEntries)
            {
                throw new InvalidDataException("The MusicXML archive contains too many entries.");
            }

            var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int totalBytes = 0;
            foreach (var entry in archive.Entries)
            {
                if (!IsSafePath(entry.FullName) || entries.ContainsKey(entry.FullName) || entry.Length > MaximumArchiveBytes)
                {
                    throw new InvalidDataException("The MusicXML archive contains an invalid entry.");
                }

                using var entryStream = entry.Open();
                byte[] contents = ReadBounded(entryStream, MaximumArchiveBytes - totalBytes);
                totalBytes += contents.Length;
                entries.Add(entry.FullName, contents);
            }

            if (!entries.TryGetValue(ContainerName, out byte[]? containerBytes) || containerBytes.Length > MaximumXmlBytes)
            {
                throw new InvalidDataException("The MusicXML archive has no valid container.");
            }

            XDocument container = ParseXml(containerBytes);
            var rootFiles = container.Descendants().Where(element => element.Name.LocalName == "rootfile").ToArray();
            string? scorePath = rootFiles.Length == 1 ? rootFiles[0].Attribute("full-path")?.Value : null;
            if (scorePath is null || !IsSafePath(scorePath) || !entries.TryGetValue(scorePath, out byte[]? scoreBytes) ||
                scoreBytes.Length > MaximumXmlBytes)
            {
                throw new InvalidDataException("The MusicXML archive has no valid score.");
            }

            XDocument score = ParseXml(scoreBytes);
            if (score.Root?.Name.LocalName != "score-partwise")
            {
                throw new InvalidDataException("The MusicXML score is unsupported.");
            }

            using var scoreStream = new MemoryStream(scoreBytes, writable: false);
            using var textReader = new StreamReader(scoreStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return new MusicXmlArchive(entries, scorePath, textReader.ReadToEnd(), score);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException("The MusicXML archive contains invalid XML.", exception);
        }
    }

    internal byte[] Save()
    {
        using var scoreStream = new MemoryStream();
        using (var writer = XmlWriter.Create(scoreStream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            CloseOutput = false,
        }))
        {
            Score.Save(writer);
        }

        if (scoreStream.Length > MaximumXmlBytes)
        {
            throw new InvalidDataException("The MusicXML score exceeds its size limit.");
        }

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
                byte[] result = name == scorePath ? scoreStream.ToArray() : content;
                entry.Write(result);
            }
        }

        if (output.Length > MaximumArchiveBytes)
        {
            throw new InvalidDataException("The MusicXML archive exceeds its size limit.");
        }

        return output.ToArray();
    }

    internal static XDocument LoadRecognizedXml(Stream stream, string recognizer)
    {
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumArchiveBytes,
            });
            return XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException($"{recognizer} produced unreadable or oversized MusicXML.", exception);
        }
    }

    internal static async Task<byte[]> ReadRecognizedFileAsync(string path, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).Length > MaximumArchiveBytes)
        {
            throw new InvalidDataException("The recognized MusicXML file exceeds its size limit.");
        }

        return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
    }

    private static XDocument ParseXml(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlBytes,
            MaxCharactersFromEntities = 1024,
        });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        if (!string.IsNullOrWhiteSpace(document.DocumentType?.InternalSubset))
        {
            throw new InvalidDataException("MusicXML entity declarations are unsupported.");
        }

        return document;
    }

    private static bool IsSafePath(string path) =>
        path.Length > 0 && !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(segment => segment.Length > 0 && segment is not ("." or ".."));

    private static byte[] ReadBounded(Stream input, int limit)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = input.Read(buffer)) != 0)
        {
            if (output.Length + count > limit)
            {
                throw new InvalidDataException("The MusicXML archive exceeds its expanded size limit.");
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }
}
