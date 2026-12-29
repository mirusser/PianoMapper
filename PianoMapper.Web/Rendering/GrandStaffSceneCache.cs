using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// Caller-owned memoization for <see cref="GrandStaffSceneBuilder.BuildScore"/>. A hot loop that
/// re-renders every tick purely because the playback cursor moved (e.g. practice mode) can reuse
/// this cache across calls instead of rebuilding barlines, ledger lines, and note glyphs from
/// scratch every 16ms. Live verdicts and expected notes travel separately from the cached notation.
/// </summary>
/// <remarks>
/// This is deliberately an explicit object the caller creates and owns (one per grand-staff view
/// in <c>Piano.razor</c>), not a static field on <see cref="GrandStaffSceneBuilder"/>. A static
/// cache would turn a currently pure, stateless builder into hidden global state shared by every
/// caller and every test in the process — including unrelated <c>GrandStaffSceneBuilderTests</c>
/// cases that call <c>BuildScore</c>/<c>Build</c> directly and expect a fresh computation every
/// time. Keeping the cache instance-scoped preserves that test isolation and keeps
/// <see cref="GrandStaffSceneBuilder"/> itself unchanged in behavior.
/// </remarks>
internal sealed class GrandStaffSceneCache
{
    private Score? cachedScore;
    private int cachedFirstVisibleMeasure;
    private bool cachedShowNoteLabels;
    private bool cachedSimpleNoteLabels;
    private bool cachedShowFingerings;
    private bool cachedSimpleFingerings;
    private bool cachedShowLengthBars;
    private int cachedVisibleMeasureCount;
    private bool cachedDrawRests;
    private bool cachedDrawTies;
    private IReadOnlyDictionary<ScoreNote, ReviewMark>? cachedReviewMarks;
    private GrandStaffStaticScoreParts? cachedStaticParts;
    private GrandStaffScene? cachedStaticScene;
    private IReadOnlyList<ScoreNoteFeedback> cachedFeedback = [];
    private GrandStaffStaticScoreParts? cachedColoredParts;
    private IReadOnlyList<PlayedBarSpan>? cachedPracticeSpans;
    private GrandStaffScoreOverlay? cachedPracticeOverlay;

    internal GrandStaffScene BuildScore(
        Score score,
        int firstVisibleMeasure,
        double? cursorBeats = null,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts = null,
        IReadOnlyList<PerformedNote>? performedNotes = null,
        double? performedNoteBeats = null,
        bool showNoteLabels = true,
        bool showFingerings = true,
        IReadOnlySet<ScoreNote>? expectedNotes = null,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawRests = false,
        bool drawTies = false,
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null,
        bool showLengthBars = false,
        bool simpleNoteLabels = false,
        bool simpleFingerings = false)
    {
        GrandStaffScoreRenderState renderState = BuildScoreRenderState(
            score,
            firstVisibleMeasure,
            cursorBeats,
            verdicts,
            performedNotes,
            performedNoteBeats,
            showNoteLabels,
            showFingerings,
            expectedNotes,
            visibleMeasureCount,
            drawRests,
            drawTies,
            reviewMarks,
            showLengthBars,
            simpleNoteLabels: simpleNoteLabels,
            simpleFingerings: simpleFingerings);
        if (cachedColoredParts is null && cachedFeedback.Count > 0)
        {
            GrandStaffNote[] notes = renderState.StaticParts.Notes.ToArray();
            GrandStaffGlyph[] glyphs = renderState.StaticParts.Glyphs.ToArray();
            foreach (ScoreNoteFeedback feedback in cachedFeedback)
            {
                var note = notes[feedback.NoteIndex];
                notes[feedback.NoteIndex] = note with { IsActive = feedback.IsActive, Verdict = feedback.Verdict };
                if (feedback.AccidentalGlyphIndex is int index)
                {
                    glyphs[index] = glyphs[index] with { IsActive = feedback.IsActive, Verdict = feedback.Verdict };
                }
            }

            cachedColoredParts = renderState.StaticParts with { Notes = notes, Glyphs = glyphs };
        }

        return GrandStaffSceneBuilder.ComposeScore(cachedColoredParts ?? renderState.StaticParts, renderState.Overlay);
    }

    /// <param name="playedBarSpans">
    /// The practice coordinator's snapshot. A press, release, or measure change replaces the list.
    /// </param>
    internal GrandStaffScoreRenderState BuildScoreRenderState(
        Score score,
        int firstVisibleMeasure,
        double? cursorBeats = null,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts = null,
        IReadOnlyList<PerformedNote>? performedNotes = null,
        double? performedNoteBeats = null,
        bool showNoteLabels = true,
        bool showFingerings = true,
        IReadOnlySet<ScoreNote>? expectedNotes = null,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawRests = false,
        bool drawTies = false,
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null,
        bool showLengthBars = false,
        IReadOnlyList<PlayedBarSpan>? playedBarSpans = null,
        IReadOnlyList<NoteReadingPress>? presses = null,
        IReadOnlyList<WrongKeyPress>? wrongKeys = null,
        bool simpleNoteLabels = false,
        bool simpleFingerings = false)
    {
        ArgumentNullException.ThrowIfNull(score);

        if (cachedStaticParts is not { } staticParts ||
            !ReferenceEquals(cachedScore, score) ||
            cachedFirstVisibleMeasure != firstVisibleMeasure ||
            cachedShowNoteLabels != showNoteLabels ||
            cachedSimpleNoteLabels != simpleNoteLabels ||
            cachedShowFingerings != showFingerings ||
            cachedSimpleFingerings != simpleFingerings ||
            cachedShowLengthBars != showLengthBars ||
            cachedVisibleMeasureCount != visibleMeasureCount ||
            cachedDrawRests != drawRests ||
            cachedDrawTies != drawTies ||
            !MapsEqual(cachedReviewMarks, reviewMarks))
        {
            staticParts = GrandStaffSceneBuilder.BuildStaticScoreParts(
                score,
                firstVisibleMeasure,
                showNoteLabels: showNoteLabels,
                showFingerings: showFingerings,
                visibleMeasureCount: visibleMeasureCount,
                drawRests: drawRests,
                drawTies: drawTies,
                reviewMarks: reviewMarks,
                showLengthBars: showLengthBars,
                simpleNoteLabels: simpleNoteLabels,
                simpleFingerings: simpleFingerings);
            cachedStaticParts = staticParts;
            cachedStaticScene = GrandStaffSceneBuilder.CreateStaticScoreScene(staticParts);
            cachedScore = score;
            cachedFirstVisibleMeasure = firstVisibleMeasure;
            cachedShowNoteLabels = showNoteLabels;
            cachedSimpleNoteLabels = simpleNoteLabels;
            cachedShowFingerings = showFingerings;
            cachedSimpleFingerings = simpleFingerings;
            cachedShowLengthBars = showLengthBars;
            cachedVisibleMeasureCount = visibleMeasureCount;
            cachedDrawRests = drawRests;
            cachedDrawTies = drawTies;
            cachedReviewMarks = reviewMarks;
            cachedColoredParts = null;
            cachedPracticeSpans = null;
            cachedPracticeOverlay = null;
        }

        IReadOnlyList<ScoreNoteFeedback> feedback = BuildFeedback(score, staticParts, verdicts, expectedNotes);
        if (!cachedFeedback.SequenceEqual(feedback))
        {
            cachedFeedback = feedback;
            cachedColoredParts = null;
        }

        // The browser advances the timed-practice cursor and held bars between snapshots.
        bool canReusePracticeOverlay = playedBarSpans is not null && cursorBeats is null &&
            performedNotes is null or { Count: 0 } && presses is null or { Count: 0 } && wrongKeys is null or { Count: 0 };
        GrandStaffScoreOverlay overlay = canReusePracticeOverlay &&
            ReferenceEquals(cachedPracticeSpans, playedBarSpans) && cachedPracticeOverlay is { } practiceOverlay
                ? practiceOverlay
                : GrandStaffSceneBuilder.BuildScoreOverlay(
                    staticParts,
                    score,
                    firstVisibleMeasure,
                    cursorBeats,
                    performedNotes,
                    performedNoteBeats,
                    showNoteLabels,
                    visibleMeasureCount,
                    drawTies,
                    playedBarSpans,
                    presses,
                    wrongKeys,
                    simpleNoteLabels);
        if (canReusePracticeOverlay)
        {
            cachedPracticeSpans = playedBarSpans;
            cachedPracticeOverlay = overlay;
        }

        return new GrandStaffScoreRenderState(
            cachedStaticScene!,
            cachedFeedback.Count == 0 ? overlay : overlay with { Feedback = cachedFeedback },
            staticParts);
    }

    private static bool MapsEqual<TValue>(
        IReadOnlyDictionary<ScoreNote, TValue>? left,
        IReadOnlyDictionary<ScoreNote, TValue>? right)
        where TValue : struct
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var (note, value) in left)
        {
            if (!right.TryGetValue(note, out var otherValue) || !EqualityComparer<TValue>.Default.Equals(otherValue, value))
            {
                return false;
            }
        }

        return true;
    }

    private static IReadOnlyList<ScoreNoteFeedback> BuildFeedback(
        Score score,
        GrandStaffStaticScoreParts staticParts,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts,
        IReadOnlySet<ScoreNote>? expectedNotes)
    {
        if (verdicts is not { Count: > 0 } && expectedNotes is not { Count: > 0 })
        {
            return [];
        }

        var feedback = new List<ScoreNoteFeedback>();
        for (int index = 0; index < staticParts.Notes.Count; index++)
        {
            if (staticParts.Notes[index].Address is not { } address)
            {
                continue;
            }

            ScoreNote note = score.Measures[address.MeasureIndex].Notes[address.NoteIndex];
            bool isActive = expectedNotes?.Contains(note) == true;
            Verdict? verdict = verdicts is not null && verdicts.TryGetValue(note, out var value) ? value : null;
            if (isActive || verdict.HasValue)
            {
                feedback.Add(new ScoreNoteFeedback(index, staticParts.NoteAccidentalGlyphIndexes[index], isActive, verdict));
            }
        }

        return feedback;
    }
}
