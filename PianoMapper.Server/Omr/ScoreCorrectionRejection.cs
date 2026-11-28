namespace PianoMapper.Server.Omr;

/// <summary>Why <see cref="MusicXmlCorrectionPatcher"/> refused a review. Logged; never shown to the learner.</summary>
internal enum ScoreCorrectionRejection
{
    /// <summary>The review is not valid version 2 JSON.</summary>
    MalformedReview,

    /// <summary>The review reports incomplete coverage or uncertainty.</summary>
    IncompleteReview,

    /// <summary>The baseline cannot be addressed safely: duplicate part ids, repeated or unreadable values.</summary>
    AmbiguousScore,

    /// <summary>A target's part, measure or note does not exist.</summary>
    MissingTarget,

    /// <summary>An operation's <c>old</c> value differs from the baseline.</summary>
    StaleValue,

    /// <summary>An operation's <c>new</c> value equals its <c>old</c> value.</summary>
    NoChange,

    /// <summary>Two operations change the same part of one note.</summary>
    ConflictingOperations,

    /// <summary>A pitch operation changes the alteration, which a pitch change keeps.</summary>
    AlterationChange,

    /// <summary>The target is a rest or unpitched, tied, or has a printed accidental, glissando or slide.</summary>
    ProtectedPitch,

    /// <summary>The target is not a single pitched note with at most one plain fingering.</summary>
    ProtectedFingering,

    /// <summary>The target is beamed, tied, slurred, a tuplet or grace note, or a whole-measure rest.</summary>
    ProtectedRhythm,

    /// <summary>The target does not start a tuplet group that can be removed safely, or the new values do not fit it.</summary>
    ProtectedTuplet,

    /// <summary>The anchor or position cannot take a new event: a chord member, a grace note, or inside a beam, tie or tuplet.</summary>
    ProtectedInsertion,

    /// <summary>The event cannot be removed without breaking a tie, slur, beam, tuplet, chord or grace note.</summary>
    ProtectedDeletion,

    /// <summary>The event cannot change between rest and note: a chord, grace, beamed, tied or slurred event, or one with other marks.</summary>
    ProtectedSwap,

    /// <summary>
    /// A mark cannot be removed unambiguously: an articulation that occurs twice, a slur whose number starts again before
    /// it stops, or two slurs from the target to the same end.
    /// </summary>
    ProtectedMark,

    /// <summary>
    /// Events cannot be regrouped: a chord member, grace note or whole-measure rest is listed; a listed event is beamed,
    /// tied, a tuplet member or slurred; the target's voice has an unlisted event; staff or voice elements differ in
    /// presence; or the regroup would empty the measure's first segment.
    /// </summary>
    ProtectedRegroup,

    /// <summary>A timing edit is in an implicit measure, or in one with mid-measure attributes or an unreadable meter.</summary>
    UnsupportedMeasure,

    /// <summary>After timing edits a chord, voice or measure is inconsistent, or another voice, forward or direction would move.</summary>
    InvalidTiming,

    /// <summary>The corrected score could not be packaged or read back.</summary>
    UnreadableResult,
}
