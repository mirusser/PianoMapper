using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Web.Importing;

/// <param name="ManualFixes">The changes the AI review could not make, for the learner to make by hand.</param>
internal sealed record AiScoreImportResult(
    ScoreImageAiStatus Status,
    MusicXmlReadResult? Original,
    MusicXmlReadResult? Improved,
    Guid? OriginalId,
    Guid? ImprovedId,
    string Summary,
    IReadOnlyList<string> ManualFixes)
{
    internal byte[]? OriginalSource { get; init; }
    internal byte[]? ImprovedSource { get; init; }
}
