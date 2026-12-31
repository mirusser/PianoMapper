using Pianoer.Music;

namespace Pianoer.Practice;

public static class Grader
{
    /// <summary>
    /// Grades the keys pressed so far in a timed run: which note each was for (see <see cref="ExpectedNotes"/> and
    /// <see cref="KeyMatcher"/>), and whether it was the right one, on the beat and held for its length, as far as
    /// <paramref name="options"/> grades that. The result lists the expected notes first, in their order, then the extra keys.
    /// </summary>
    /// <param name="graceNotes">The grace notes the learner may play, or null for none.</param>
    public static GradingResult Grade(
        IReadOnlyList<ScoreEvent> expectedEvents,
        Tempo tempo,
        IReadOnlyList<PerformedNote> performedNotes,
        TimeSpan practiceAnchor,
        TimeSpan evaluationTime,
        GradingOptions? options = null,
        IReadOnlyList<ScoreGraceEvent>? graceNotes = null)
    {
        options ??= new GradingOptions();
        return Grade(
            new ExpectedNotes(expectedEvents, tempo, options, graceNotes ?? []),
            performedNotes,
            practiceAnchor,
            evaluationTime,
            options);
    }

    internal static GradingResult Grade(
        ExpectedNotes expected,
        IReadOnlyList<PerformedNote> performedNotes,
        TimeSpan practiceAnchor,
        TimeSpan evaluationTime,
        GradingOptions options)
    {
        (PerformedNote?[] keysByNote, IReadOnlyList<GradedGraceNote> graceNotes, IReadOnlyList<PerformedNote> extraKeys) =
            KeyMatcher.Match(expected, performedNotes, practiceAnchor, options);
        var gradedEvents = new List<GradedEvent>(expected.Events.Count + extraKeys.Count);
        for (int index = 0; index < expected.Events.Count; index++)
        {
            ScoreEvent scoreEvent = expected.Events[index];
            PerformedNote? performed = keysByNote[index];
            Verdict verdict = performed is null
                ? Verdict.Missed
                : Classify(scoreEvent, expected.Tempo, performed, GetChordOnset(index, performed), practiceAnchor, evaluationTime, options);
            gradedEvents.Add(new GradedEvent(scoreEvent, performed, verdict));
        }

        gradedEvents.AddRange(extraKeys.Select(key => new GradedEvent(null, key, Verdict.Extra)));

        var counts = Enum.GetValues<Verdict>().ToDictionary(verdict => verdict, _ => 0);
        foreach (var gradedEvent in gradedEvents)
        {
            counts[gradedEvent.Verdict]++;
        }

        int correctCount = counts[Verdict.Correct];
        double accuracy = expected.Events.Count == 0 ? 100.0 : 100.0 * correctCount / expected.Events.Count;
        return new GradingResult(gradedEvents, new GradingSummary(accuracy, counts)) { GraceNotes = graceNotes };

        TimeSpan GetChordOnset(int note, PerformedNote performed) =>
            GetOnset(performed, expected.GetEntrance(note).Select(other => keysByNote[other]));
    }

    /// <summary>When a key of a chord was played: with the chord's first one, unless it came too long after that.</summary>
    internal static TimeSpan GetOnset(PerformedNote key, IEnumerable<PerformedNote?> chordKeys)
    {
        TimeSpan first = chordKeys.Min(chordKey => chordKey?.StartTime) ?? key.StartTime;
        return GradingOptions.IsPlayedWith(first, key.StartTime) ? first : key.StartTime;
    }

    /// <summary>
    /// When a right key still held in <paramref name="result"/> has been held too long, so its verdict changes; nothing else
    /// in a result changes while time passes. Null when no held key can change.
    /// </summary>
    public static TimeSpan? GetNextHoldVerdictChange(
        GradingResult result,
        Tempo tempo,
        TimeSpan evaluationTime,
        GradingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        options ??= new GradingOptions();
        TimeSpan? next = null;
        foreach (GradedEvent gradedEvent in result.Events)
        {
            if (!options.GradeDuration ||
                gradedEvent is not
                {
                    Verdict: Verdict.Correct,
                    Expected: { HasFermata: false } expected,
                    Performed: { ReleaseTime: null } performed,
                })
            {
                continue;
            }

            TimeSpan change = performed.StartTime +
                MusicalTime.BeatsToDuration(expected.DurationBeats * options.MaximumDurationRatio, tempo);
            if (change < evaluationTime)
            {
                change = evaluationTime;
            }

            if (next is null || change < next)
            {
                next = change;
            }
        }

        return next;
    }

    private static Verdict Classify(
        ScoreEvent expected,
        Tempo tempo,
        PerformedNote performed,
        TimeSpan onset,
        TimeSpan practiceAnchor,
        TimeSpan evaluationTime,
        GradingOptions options)
    {
        if (!options.IgnorePitch && performed.Pitch.MidiNumber != expected.Pitch.MidiNumber)
        {
            return Verdict.WrongPitch;
        }

        if (options.GradeOnset)
        {
            TimeSpan expectedOnset = practiceAnchor + MusicalTime.BeatsToDuration(expected.OnsetBeats, tempo);
            TimeSpan onsetDeviation = onset - expectedOnset;
            if (onsetDeviation.Duration() > options.OnTimeTolerance)
            {
                return onsetDeviation < TimeSpan.Zero ? Verdict.Early : Verdict.Late;
            }
        }

        return options.GradeDuration
            ? ClassifyDuration(expected, tempo, performed, evaluationTime, options)
            : Verdict.Correct;
    }

    private static Verdict ClassifyDuration(
        ScoreEvent expected,
        Tempo tempo,
        PerformedNote performed,
        TimeSpan evaluationTime,
        GradingOptions options)
    {
        TimeSpan expectedDuration = MusicalTime.BeatsToDuration(expected.DurationBeats, tempo);
        // The sustain pedal holds a note whose key was let go early. A note that still sounds has not ended too early.
        if (performed.SoundEndTime is { } soundEnd && !expected.IsStaccato &&
            GetDurationRatio(soundEnd) < options.MinimumDurationRatio)
        {
            return Verdict.TooShort;
        }

        // Only the key counts here: joining notes past their length is what the pedal is for.
        return !expected.HasFermata &&
            GetDurationRatio(performed.ReleaseTime ?? evaluationTime) > options.MaximumDurationRatio
                ? Verdict.TooLong
                : Verdict.Correct;

        double GetDurationRatio(TimeSpan end) =>
            Math.Max(0.0, (end - performed.StartTime).TotalSeconds) / expectedDuration.TotalSeconds;
    }
}
