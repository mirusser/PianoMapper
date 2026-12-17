using PianoMapper.Music;

namespace PianoMapper.Practice;

public static class Grader
{
    private const double BeatComparisonTolerance = 1e-9;

    public static GradingResult Grade(
        IReadOnlyList<ScoreEvent> expectedEvents,
        Tempo tempo,
        IReadOnlyList<PerformedNote> performedNotes,
        TimeSpan practiceAnchor,
        TimeSpan evaluationTime,
        GradingOptions? options = null)
    {
        options ??= new GradingOptions();
        int[] performedByTime = Enumerable.Range(0, performedNotes.Count).ToArray();
        Array.Sort(performedByTime, (left, right) =>
        {
            int byTime = performedNotes[left].StartTime.CompareTo(performedNotes[right].StartTime);
            return byTime != 0 ? byTime : left.CompareTo(right);
        });
        var matchedPerformed = new bool[performedNotes.Count];
        var matches = new PerformedNote?[expectedEvents.Count];

        for (int expectedIndex = 0; expectedIndex < expectedEvents.Count; expectedIndex++)
        {
            int performedIndex = FindNearestCandidate(
                expectedEvents[expectedIndex],
                tempo,
                performedNotes,
                performedByTime,
                matchedPerformed,
                practiceAnchor,
                options.OnsetTolerance,
                requireMatchingPitch: !options.IgnorePitch);
            if (performedIndex >= 0)
            {
                matchedPerformed[performedIndex] = true;
                matches[expectedIndex] = performedNotes[performedIndex];
            }
            else if (!options.IgnorePitch)
            {
                matches[expectedIndex] = FindUnisonMatch(expectedEvents, matches, expectedIndex);
            }
        }

        for (int expectedIndex = 0; expectedIndex < expectedEvents.Count; expectedIndex++)
        {
            // Ignoring pitch means the first pass already offered every performed note to every event.
            if (matches[expectedIndex] is not null || options.IgnorePitch)
            {
                continue;
            }

            int performedIndex = FindNearestCandidate(
                expectedEvents[expectedIndex],
                tempo,
                performedNotes,
                performedByTime,
                matchedPerformed,
                practiceAnchor,
                options.OnsetTolerance,
                requireMatchingPitch: false);
            if (performedIndex >= 0)
            {
                matchedPerformed[performedIndex] = true;
                matches[expectedIndex] = performedNotes[performedIndex];
            }
        }

        var gradedEvents = new List<GradedEvent>(expectedEvents.Count + performedNotes.Count);
        for (int index = 0; index < expectedEvents.Count; index++)
        {
            var expected = expectedEvents[index];
            var performed = matches[index];
            var verdict = performed is null
                ? Verdict.Missed
                : Classify(expected, tempo, performed, practiceAnchor, evaluationTime, options);
            gradedEvents.Add(new GradedEvent(expected, performed, verdict));
        }

        for (int index = 0; index < performedNotes.Count; index++)
        {
            if (!matchedPerformed[index])
            {
                gradedEvents.Add(new GradedEvent(null, performedNotes[index], Verdict.Extra));
            }
        }

        var counts = Enum.GetValues<Verdict>().ToDictionary(verdict => verdict, _ => 0);
        foreach (var gradedEvent in gradedEvents)
        {
            counts[gradedEvent.Verdict]++;
        }

        int correctCount = counts[Verdict.Correct];
        double accuracy = expectedEvents.Count == 0 ? 100.0 : 100.0 * correctCount / expectedEvents.Count;
        return new GradingResult(gradedEvents, new GradingSummary(accuracy, counts));
    }

    /// <summary>
    /// When a key still held in <paramref name="result"/> next crosses a hold limit, so its verdict changes from too short to
    /// correct or from correct to too long; nothing else in a result changes while time passes. Null when no held key can
    /// change; <paramref name="evaluationTime"/> itself when a key is due to change but the result does not show it yet.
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
            if (gradedEvent is not { Expected: { } expected, Performed: { ReleaseTime: null } performed })
            {
                continue;
            }

            double? limitRatio = gradedEvent.Verdict switch
            {
                Verdict.TooShort => options.MinimumDurationRatio,
                Verdict.Correct => options.MaximumDurationRatio,
                _ => null,
            };
            if (limitRatio is not { } ratio)
            {
                continue;
            }

            TimeSpan change = performed.StartTime + MusicalTime.BeatsToDuration(expected.DurationBeats * ratio, tempo);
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

    private static int FindNearestCandidate(
        ScoreEvent expected,
        Tempo tempo,
        IReadOnlyList<PerformedNote> performedNotes,
        IReadOnlyList<int> performedByTime,
        IReadOnlyList<bool> matchedPerformed,
        TimeSpan practiceAnchor,
        TimeSpan onsetTolerance,
        bool requireMatchingPitch)
    {
        TimeSpan expectedOnset = practiceAnchor + MusicalTime.BeatsToDuration(expected.OnsetBeats, tempo);
        int nearestIndex = -1;
        TimeSpan nearestDistance = TimeSpan.MaxValue;

        if (onsetTolerance < TimeSpan.Zero)
        {
            return -1;
        }

        // Clamp the search window at TimeSpan's limits; the former full scan did not add the tolerance to the anchor.
        long onsetTicks = expectedOnset.Ticks;
        long toleranceTicks = onsetTolerance.Ticks;
        long firstOnsetTicks = onsetTicks < long.MinValue + toleranceTicks ? long.MinValue : onsetTicks - toleranceTicks;
        long lastOnsetTicks = onsetTicks > long.MaxValue - toleranceTicks ? long.MaxValue : onsetTicks + toleranceTicks;
        // A window that opens after the latest press holds none: most of a score while it is still being played.
        if (performedByTime.Count == 0 || performedNotes[performedByTime[^1]].StartTime.Ticks < firstOnsetTicks)
        {
            return -1;
        }

        int low = 0;
        int high = performedByTime.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (performedNotes[performedByTime[middle]].StartTime.Ticks < firstOnsetTicks)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        for (int position = low; position < performedByTime.Count; position++)
        {
            int index = performedByTime[position];
            PerformedNote performed = performedNotes[index];
            if (performed.StartTime.Ticks > lastOnsetTicks)
            {
                break;
            }

            if (matchedPerformed[index] ||
                requireMatchingPitch && performed.Pitch.MidiNumber != expected.Pitch.MidiNumber)
            {
                continue;
            }

            TimeSpan distance = (performed.StartTime - expectedOnset).Duration();
            if (distance < nearestDistance || distance == nearestDistance && index < nearestIndex)
            {
                nearestIndex = index;
                nearestDistance = distance;
            }
        }

        return nearestIndex;
    }

    /// <summary>
    /// The key already matched to an earlier note of the same pitch and onset, such as both hands on one key: the piano has
    /// one key for the two notes, so one press answers both. Null when there is none.
    /// </summary>
    private static PerformedNote? FindUnisonMatch(
        IReadOnlyList<ScoreEvent> expectedEvents,
        PerformedNote?[] matches,
        int expectedIndex)
    {
        ScoreEvent expected = expectedEvents[expectedIndex];
        for (int index = 0; index < expectedIndex; index++)
        {
            if (matches[index] is { } match &&
                expectedEvents[index].Pitch.MidiNumber == expected.Pitch.MidiNumber &&
                Math.Abs(expectedEvents[index].OnsetBeats - expected.OnsetBeats) <= BeatComparisonTolerance)
            {
                return match;
            }
        }

        return null;
    }

    private static Verdict Classify(
        ScoreEvent expected,
        Tempo tempo,
        PerformedNote performed,
        TimeSpan practiceAnchor,
        TimeSpan evaluationTime,
        GradingOptions options)
    {
        if (!options.IgnorePitch && performed.Pitch.MidiNumber != expected.Pitch.MidiNumber)
        {
            return Verdict.WrongPitch;
        }

        TimeSpan expectedOnset = practiceAnchor + MusicalTime.BeatsToDuration(expected.OnsetBeats, tempo);
        TimeSpan onsetDeviation = performed.StartTime - expectedOnset;
        if (onsetDeviation.Duration() > options.OnTimeTolerance && onsetDeviation < TimeSpan.Zero)
        {
            return Verdict.Early;
        }

        if (onsetDeviation > options.OnTimeTolerance)
        {
            return Verdict.Late;
        }

        TimeSpan expectedDuration = MusicalTime.BeatsToDuration(expected.DurationBeats, tempo);
        TimeSpan performedEnd = performed.ReleaseTime ?? evaluationTime;
        double durationRatio = Math.Max(0.0, (performedEnd - performed.StartTime).TotalSeconds) / expectedDuration.TotalSeconds;
        if (durationRatio < options.MinimumDurationRatio)
        {
            return Verdict.TooShort;
        }

        if (durationRatio > options.MaximumDurationRatio)
        {
            return Verdict.TooLong;
        }

        return Verdict.Correct;
    }
}
