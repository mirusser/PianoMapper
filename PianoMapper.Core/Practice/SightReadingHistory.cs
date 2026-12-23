using System.Text.Json;
using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// A pure, bounded, newest-first collection of completed exercise summaries: the newest ones of any kind
/// (<see cref="Entries"/>), and the older ones the learner's passed levels and weak notes rest on
/// (<see cref="LastingRuns"/>), which no amount of other practice takes away. Has no knowledge of browser storage;
/// <c>PianoMapper.Web</c> adapts <see cref="FromJson"/>/<see cref="ToJson"/> to it. Parsing tolerates
/// malformed or unrecognized individual entries (a future schema version, corrupt JSON for one array element) by
/// skipping just that entry rather than losing the whole history.
/// </summary>
public sealed class SightReadingHistory
{
    /// <summary>
    /// The fewest attempts a note needs across history before its accuracy is considered meaningful enough to
    /// rank in <see cref="ComputeNoteMasteryWeakestFirst"/>.
    /// </summary>
    public const int MinimumMasteryAttempts = 5;

    private const int MaxEntries = 100;

    /// <summary>How many note reading runs are kept when newer runs of other kinds have pushed them out of the newest ones.</summary>
    private const int MinimumNoteReadingRuns = 30;

    private SightReadingHistory(IEnumerable<SightReadingSessionSummary> runs)
    {
        SightReadingSessionSummary[] newestFirst = runs.OrderByDescending(run => run.CompletedAt).ToArray();
        Entries = newestFirst.Take(MaxEntries).ToArray();
        int newestReadingCount = Entries.Count(run => run.ShowsNoteReading());
        NoteReadingRuns = newestFirst
            .Where(run => run.ShowsNoteReading())
            .Take(Math.Max(newestReadingCount, MinimumNoteReadingRuns))
            .ToArray();
        LastingRuns = NoteReadingRuns
            .Union(LevelProgression.SelectDecidingRuns(newestFirst))
            .OrderByDescending(run => run.CompletedAt)
            .ToArray();
        Runs = newestFirst.Length <= MaxEntries
            ? newestFirst
            : Entries.Union(LastingRuns).OrderByDescending(run => run.CompletedAt).ToArray();
    }

    public static SightReadingHistory Empty { get; } = new([]);

    /// <summary>The newest runs of any kind, which the figures and the recent runs are about.</summary>
    public IReadOnlyList<SightReadingSessionSummary> Entries { get; }

    /// <summary>
    /// The runs the weak notes come from: those among <see cref="Entries"/> that show which notes the learner can read, and
    /// older ones when there are only a few.
    /// </summary>
    public IReadOnlyList<SightReadingSessionSummary> NoteReadingRuns { get; }

    /// <summary>
    /// The runs that must still be there when this history is read again, however many newer ones there are by then:
    /// <see cref="NoteReadingRuns"/> and the runs that decide where the learner stands on a level.
    /// </summary>
    public IReadOnlyList<SightReadingSessionSummary> LastingRuns { get; }

    /// <summary><see cref="Entries"/> and the older <see cref="LastingRuns"/>.</summary>
    public IReadOnlyList<SightReadingSessionSummary> Runs { get; }

    public static SightReadingHistory FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        JsonElement root;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Empty;
        }

        if (root.ValueKind != JsonValueKind.Array)
        {
            return Empty;
        }

        var validEntries = new List<SightReadingSessionSummary>();
        foreach (JsonElement element in root.EnumerateArray())
        {
            if (SightReadingSessionSerializer.TryParse(element) is { } summary)
            {
                validEntries.Add(summary);
            }
        }

        return new SightReadingHistory(validEntries);
    }

    public string ToJson() => SightReadingSessionSerializer.SerializeAll(Runs);

    public SightReadingHistory WithCompletedSession(SightReadingSessionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return new SightReadingHistory(Runs.Prepend(summary));
    }

    /// <summary>
    /// This history plus the sessions it does not have yet, never the same <see cref="SightReadingSessionSummary.SessionId"/>
    /// twice (the copy already here wins).
    /// </summary>
    public SightReadingHistory MergedWith(IEnumerable<SightReadingSessionSummary> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        HashSet<Guid> knownIds = Runs.Select(run => run.SessionId).ToHashSet();
        return new SightReadingHistory(Runs.Concat(sessions.Where(session => knownIds.Add(session.SessionId))));
    }

    /// <summary>
    /// Mastery per note and staff. Data recorded without a staff (older entries) forms a staff-agnostic bucket: it is
    /// merged into every staff of the same pitch, and stands alone (a row with a null staff) when that pitch has no
    /// staff-specific data. Only runs that show how notes are read count (see
    /// <see cref="SightReadingSessionSummaryExtensions.ShowsNoteReading"/>).
    /// </summary>
    public IReadOnlyList<NoteMastery> ComputeNoteMastery()
    {
        Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket> buckets = BuildNoteBuckets();
        var rows = new List<(Pitch Pitch, Staff? Staff, NoteBucket Bucket)>();
        foreach (Pitch pitch in buckets.Keys.Select(key => key.Pitch).Distinct())
        {
            buckets.TryGetValue((pitch, null), out NoteBucket? agnostic);
            var staffRows = buckets
                .Where(pair => pair.Key.Pitch == pitch && pair.Key.Staff is not null)
                .ToArray();
            if (staffRows.Length == 0 && agnostic is not null)
            {
                rows.Add((pitch, null, agnostic));
                continue;
            }

            foreach (var pair in staffRows)
            {
                rows.Add((pitch, pair.Key.Staff, agnostic is null ? pair.Value : pair.Value.MergedWith(agnostic)));
            }
        }

        TimeSpan? learnerMedian = GetLearnerMedianResponse(buckets);
        return rows
            .Select(row => CreateNoteMastery(row.Pitch, row.Staff, row.Bucket, learnerMedian))
            .OrderBy(mastery => mastery.Pitch.MidiNumber)
            .ThenBy(mastery => mastery.Staff)
            .ToArray();
    }

    private Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket> BuildNoteBuckets()
    {
        var buckets = new Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket>();
        foreach (SightReadingSessionSummary entry in NoteReadingRuns)
        {
            if (entry.NoteAttempts is { } noteAttempts)
            {
                foreach (NoteAttemptSummary attempt in noteAttempts)
                {
                    GetBucket(buckets, attempt.Pitch, attempt.Staff).Add(
                        attempt.AttemptCount,
                        attempt.PitchFirstTryCorrectCount,
                        attempt is { ResponseSampleCount: > 0, TotalResponseMilliseconds: { } total }
                            ? total / (double)attempt.ResponseSampleCount
                            : null);
                }

                continue;
            }

            foreach (PitchAttemptSummary pitchAttempt in entry.PitchAttempts.Where(attempt => attempt.AttemptCount > 0))
            {
                GetBucket(buckets, pitchAttempt.Pitch, null).Add(
                    pitchAttempt.AttemptCount,
                    pitchAttempt.CorrectFirstTryCount,
                    null);
            }
        }

        return buckets;
    }

    /// <summary>How long the learner typically takes to find a note, which slow notes are measured against; null when never timed.</summary>
    public TimeSpan? GetTypicalResponseTime() => GetLearnerMedianResponse(BuildNoteBuckets());

    private static TimeSpan? GetLearnerMedianResponse(Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket> buckets) =>
        Median(buckets.Values
            .Select(bucket => bucket.MedianResponseMilliseconds)
            .OfType<double>()
            .ToArray());

    private static NoteMastery CreateNoteMastery(
        Pitch pitch,
        Staff? staff,
        NoteBucket bucket,
        TimeSpan? learnerMedian)
    {
        TimeSpan? median = bucket.MedianResponseMilliseconds is { } milliseconds
            ? TimeSpan.FromMilliseconds(milliseconds)
            : null;
        double accuracy = bucket.Attempts == 0 ? 0 : 100.0 * bucket.Correct / bucket.Attempts;
        return new NoteMastery(
            pitch,
            staff,
            bucket.Attempts,
            bucket.Correct,
            median,
            NoteMastery.CalculateWeakness(accuracy, median, learnerMedian));
    }

    /// <summary>
    /// Notes with at least <see cref="MinimumMasteryAttempts"/> attempts, most in need of work first (highest weakness
    /// score), then by pitch and staff so the order is deterministic.
    /// </summary>
    public IReadOnlyList<NoteMastery> ComputeNoteMasteryWeakestFirst() =>
        ComputeNoteMastery()
            .Where(mastery => mastery.AttemptCount >= MinimumMasteryAttempts)
            .OrderByDescending(mastery => mastery.WeaknessScore)
            .ThenBy(mastery => mastery.Pitch.MidiNumber)
            .ThenBy(mastery => mastery.Staff)
            .ToArray();

    /// <summary>
    /// What is known about a note on a staff: the staff's own data with staff-agnostic data merged in, or just the
    /// staff-agnostic data (reported with a null staff) when the staff has none of its own, or null.
    /// </summary>
    public NoteMastery? GetNoteMastery(Pitch pitch, Staff staff)
    {
        Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket> buckets = BuildNoteBuckets();
        buckets.TryGetValue((pitch, staff), out NoteBucket? own);
        buckets.TryGetValue((pitch, null), out NoteBucket? agnostic);
        NoteBucket? bucket = own is not null && agnostic is not null
            ? own.MergedWith(agnostic)
            : own ?? agnostic;
        return bucket is null
            ? null
            : CreateNoteMastery(pitch, own is null ? null : staff, bucket, GetLearnerMedianResponse(buckets));
    }

    private static NoteBucket GetBucket(
        Dictionary<(Pitch Pitch, Staff? Staff), NoteBucket> buckets,
        Pitch pitch,
        Staff? staff)
    {
        if (!buckets.TryGetValue((pitch, staff), out NoteBucket? bucket))
        {
            bucket = new NoteBucket();
            buckets[(pitch, staff)] = bucket;
        }

        return bucket;
    }

    private static TimeSpan? Median(IReadOnlyList<double> milliseconds)
    {
        if (milliseconds.Count == 0)
        {
            return null;
        }

        double[] ordered = [.. milliseconds.Order()];
        int middle = ordered.Length / 2;
        double median = ordered.Length % 2 == 1 ? ordered[middle] : (ordered[middle - 1] + ordered[middle]) / 2;
        return TimeSpan.FromMilliseconds(median);
    }

    private sealed class NoteBucket
    {
        private readonly List<double> sessionAverages = [];

        internal int Attempts { get; private set; }

        internal int Correct { get; private set; }

        internal double? MedianResponseMilliseconds => Median(sessionAverages)?.TotalMilliseconds;

        internal void Add(int attempts, int correct, double? sessionAverageMilliseconds)
        {
            Attempts += attempts;
            Correct += correct;
            if (sessionAverageMilliseconds is { } average)
            {
                sessionAverages.Add(average);
            }
        }

        internal NoteBucket MergedWith(NoteBucket other)
        {
            var merged = new NoteBucket();
            merged.Add(Attempts, Correct, null);
            merged.Add(other.Attempts, other.Correct, null);
            merged.sessionAverages.AddRange(sessionAverages);
            merged.sessionAverages.AddRange(other.sessionAverages);
            return merged;
        }
    }
}
