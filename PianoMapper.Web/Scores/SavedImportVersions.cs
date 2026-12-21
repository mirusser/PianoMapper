using PianoMapper.Scores;

namespace PianoMapper.Web.Scores;

internal sealed record SavedImportVersions(SavedScoreDetails? Original, SavedScoreDetails? Improved);
