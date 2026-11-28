using System.Text.Json;

namespace PianoMapper.Web.Importing;

/// <summary>
/// The failures a score import reports to the learner instead of crashing the page: unreadable or unsupported files,
/// and a server that refuses, cannot be reached, answers something unreadable, or times out.
/// </summary>
internal static class ScoreImportFailure
{
    internal static bool IsExpected(Exception exception) =>
        exception is IOException or InvalidDataException or NotSupportedException or ArgumentException or
            HttpRequestException or JsonException or TaskCanceledException;
}
