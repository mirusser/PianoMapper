using System.Text.Json;
using System.Xml;

namespace PianoMapper.Web.Importing;

/// <summary>
/// The failures a score import reports to the learner instead of crashing the page: unreadable or unsupported files,
/// a server that refuses, cannot be reached, answers something unreadable, or times out, and an AI import refused
/// before anything was converted.
/// </summary>
internal static class ScoreImportFailure
{
    /// <summary>What the learner reads when the file is not XML, or a .mxl that is not an archive.</summary>
    internal const string UnreadableMusicXmlMessage =
        "This file isn't readable MusicXML. Export it again as .musicxml or .mxl.";

    /// <summary>What the learner reads when no answer came from the server, whichever way a file was sent to it.</summary>
    internal const string ServerUnreachableMessage =
        "Could not reach the server, so images and PDFs can't be imported right now. Check your connection and try again. " +
        "MusicXML files still work.";

    // The browser build trims the framework's messages to resource keys, so the XML parser's and the archive reader's
    // own wording never reaches the learner.
    private const string ArchiveReaderSource = "System.IO.Compression";

    internal static bool IsExpected(Exception exception) =>
        exception is IOException or InvalidDataException or NotSupportedException or ArgumentException or
            HttpRequestException or JsonException or TaskCanceledException or AiImportRefusedException;

    /// <summary>
    /// The plain line shown under the file input for an expected failure. A file the parser or the archive reader
    /// cannot read, and a server that gave no answer, get their next step; any other failure keeps its own readable
    /// reason.
    /// </summary>
    internal static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (IsUnreadableFile(exception))
        {
            return UnreadableMusicXmlMessage;
        }

        // Without a status there was no answer. The message is then the browser's own, and each browser words it differently.
        return exception is HttpRequestException { StatusCode: null }
            ? ServerUnreachableMessage
            : $"Could not load score: {exception.Message}";
    }

    private static bool IsUnreadableFile(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is XmlException ||
                current is InvalidDataException && current.Source == ArchiveReaderSource)
            {
                return true;
            }
        }

        return false;
    }
}
