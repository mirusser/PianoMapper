using Pianoer.Scores;

namespace Pianoer.Web.Scores;

internal sealed record SavedImportVersions(SavedScoreDetails? Original, SavedScoreDetails? Improved);
