namespace PianoMapper.Scores;

/// <summary>
/// The outcome of an AI image import. The numbers travel in JSON; the member names of the storable outcomes are
/// stored in <c>score_imports.status</c> and constrained there, so renaming one needs a schema step.
/// </summary>
public enum ScoreImageAiStatus
{
    /// <summary>The original and a separate AI-improved version were saved.</summary>
    Improved = 1,

    /// <summary>The review proposed no changes; only the original was saved.</summary>
    NoChanges = 2,

    Unavailable = 3,
    ImprovementFailed = 4,
    ValidationFailed = 5,

    /// <summary>Saving failed or could not be confirmed; the original is returned for in-memory use only.</summary>
    PersistenceFailed = 6,

    /// <summary>A retried import whose saved version was deleted since; it is not recreated.</summary>
    PreviouslyDeleted = 7,

    TimedOut = 8,

    /// <summary>
    /// The original and a separate AI-improved version were saved, but the review reported needed changes it could not
    /// make, listed as manual fixes: the improved version is known to be incomplete.
    /// </summary>
    PartiallyImproved = 9,
}
