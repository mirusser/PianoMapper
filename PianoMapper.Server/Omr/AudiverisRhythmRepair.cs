using System.Numerics;
using PianoMapper.Music;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Makes a reading importable and mends its bars that must be wrong: what their pages show to be missing is put back, and a
/// bar that does not add up, or has a silent staff, gets the rhythm closest to the one read that fits, or else the same bar
/// from another reading. A short bar that a pickup completes becomes a partial bar. The other wrong bars stay as read.
/// </summary>
internal sealed class AudiverisRhythmRepair(AudiverisMusicXmlNormalizer normalizer, ILogger<AudiverisRhythmRepair> logger)
{
    internal byte[] NormalizeAndRepair(AudiverisReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);

        byte[] normalized = normalizer.Normalize(reading.CompressedMusicXml);
        if (TryWithPages(reading, RepairCompared) is { } completed)
        {
            return completed;
        }

        var archive = MusicXmlArchive.Open(normalized);
        return Repair(archive, new PageFindings(), reading, cancellationToken) ? Save(archive) ?? normalized : normalized;

        byte[]? RepairCompared()
        {
            var (compared, findings) = CompareWithPages(reading, normalized, cancellationToken);
            Repair(compared, findings, reading, cancellationToken);
            return Save(compared);
        }
    }

    /// <summary>
    /// The project file and the PDF can hold anything, and the reading is good enough without them, so nothing that goes wrong
    /// with them may fail the import.
    /// </summary>
    private T? TryWithPages<T>(AudiverisReading reading, Func<T?> repair)
        where T : class
    {
        if (reading.Project is null)
        {
            return null;
        }

        try
        {
            return repair();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "A reading is not compared with its pages");
            return null;
        }
    }

    private (MusicXmlArchive Archive, PageFindings Findings) CompareWithPages(
        AudiverisReading reading, byte[] normalized, CancellationToken cancellationToken)
    {
        var archive = MusicXmlArchive.Open(normalized);
        bool canChangeRhythm = !IsMeterMisread(RecognizedBar.ReadAll(archive.Score));
        return (archive, AudiverisPageRepair.Apply(archive.Score, reading, canChangeRhythm, logger, cancellationToken));
    }

    private RecognizedBar[] ReadOther(AudiverisReading reading, CancellationToken cancellationToken)
    {
        byte[] normalized = normalizer.Normalize(reading.CompressedMusicXml);
        return RecognizedBar.ReadAll((TryWithPages(reading, () => CompareWithPages(reading, normalized, cancellationToken).Archive) ??
            MusicXmlArchive.Open(normalized)).Score);
    }

    /// <returns>Whether the score is changed.</returns>
    private bool Repair(
        MusicXmlArchive archive, PageFindings findings, AudiverisReading reading, CancellationToken cancellationToken)
    {
        RecognizedBar[] bars = RecognizedBar.ReadAll(archive.Score);
        if (IsMeterMisread(bars))
        {
            logger.LogInformation("Most bars do not add up, so their meter is probably misread; none is repaired");
            return WriteSuspects(archive, findings.Suspect);
        }

        int[] partial = [.. Enumerable.Range(0, bars.Length)
            .Where(index => bars[index].IsShort && RecognizedBar.CompletesPickup(bars, index))];
        int[] wrong = [.. FindWrong(bars).Except(partial)];
        int[] silent = [.. Enumerable.Range(0, bars.Length).Except(partial).Except(wrong)
            .Where(index => bars[index].FindSilentGaps(findings.Staves.TryGetValue(index, out int staves) ? staves : null).Count > 0)];
        // Only the page can tell that nothing else is missing where a staff is silent.
        int[] repairable = [.. wrong.Concat(silent.Where(findings.Staves.ContainsKey))];
        var otherReadings = new Lazy<RecognizedBar[][]>(() => [.. reading.OtherReadings.Select(other => ReadOther(other, cancellationToken))]);
        if (reading.OtherReadings.Count > 0)
        {
            foreach (int index in findings.Scanned)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (otherReadings.Value.Any(other => BarBorrowing.CanCompare(bars, other, index) &&
                    !other[index].IsOverfull && !other[index].IsShort && ScanBarCheck.Disagrees(bars[index], other[index])))
                {
                    findings.Doubtful.Add(index);
                }
            }
        }

        var repairs = new List<BarRepair>();
        foreach (int index in repairable)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FindRepair(bars, index, silent.Contains(index), findings.Incomplete.Contains(index), otherReadings,
                reading.Pdf is null && findings.Scanned.Contains(index), findings.UncertainPitches.GetValueOrDefault(index) ?? []) is { } repair)
            {
                repairs.Add(repair);
            }
        }

        logger.LogInformation(
            "{Partial} short bar(s) complete a pickup; {Completed} bar(s) repaired using page evidence; {Repaired} of {Wrong} bar(s) with a wrong rhythm are repaired",
            partial.Length, findings.Completed.Count, repairs.Count, wrong.Length + silent.Length);
        foreach (int index in partial)
        {
            bars[index].Measure.SetAttributeValue("implicit", "yes");
        }

        int scale = (int)repairs.Aggregate(1L, (common, repair) => BarRhythm.LeastCommonMultiple(common, repair.Scale));
        BarRhythm.ScaleDurations(archive.Score, scale);
        foreach (BarRepair repair in repairs)
        {
            repair.Write(bars[repair.Index].Divisions * scale);
        }

        return WriteSuspects(archive, findings.Suspect.Concat(silent).Concat(repairs.Select(repair => repair.Index))) | partial.Length > 0;
    }

    private static IEnumerable<int> FindWrong(RecognizedBar[] bars) => Enumerable.Range(0, bars.Length)
        .Where(index => bars[index].IsShort || (bars[index].IsOverfull && !bars[index].IsPickup));

    private static bool IsMeterMisread(RecognizedBar[] bars) =>
        FindWrong(bars).Count(index => !bars[index].IsShort || !RecognizedBar.CompletesPickup(bars, index)) * 2 > bars.Length;

    /// <returns>Whether there are any.</returns>
    private static bool WriteSuspects(MusicXmlArchive archive, IEnumerable<int> indexes)
    {
        int[] positions = [.. indexes.Distinct().Order().Select(index => index + 1)];
        if (positions.Length > 0)
        {
            SuspectMeasures.Write(archive.Score, positions);
        }

        return positions.Length > 0;
    }

    /// <param name="isSilent">Whether a silent staff is all that is wrong with the bar.</param>
    /// <param name="lacksNotes">Whether a printed note is known to be missing.</param>
    private static BarRepair? FindRepair(
        RecognizedBar[] bars, int index, bool isSilent, bool lacksNotes, Lazy<RecognizedBar[][]> otherReadings, bool preferOther,
        IReadOnlyList<(int Staff, int Key, int Alter)> uncertainPitches)
    {
        RecognizedBar bar = bars[index];
        Func<RecognizedBar, bool>? canBorrow = preferOther
            ? alternative => ScanBarCheck.PreservesConfidentPitches(bar, alternative, uncertainPitches, lacksNotes) : null;
        if (preferOther && BarBorrowing.Find(bars, index, otherReadings.Value, canBorrow) is { } alternative)
        {
            return Borrow(alternative);
        }

        var rhythm = new BarRhythm(bar);
        // Stretching other notes over a silence only hides what is missing there.
        if (!(isSilent && lacksNotes) && BarChord.ReadAll(bar, rhythm) is { } chords &&
            BarRhythmSearch.FindRepair(chords, rhythm) is { } found && !(isSilent && IsStretchedOverLaterNotes(chords, found, rhythm)))
        {
            return new BarRepair(
                index,
                BarRhythmWriter.GetRequiredScale(chords, found, rhythm, bar.Divisions),
                divisions => BarRhythmWriter.Write(bar.Measure, chords, found, rhythm, divisions));
        }

        return BarBorrowing.Find(bars, index, otherReadings.Value, canBorrow) is { } borrowed ? Borrow(borrowed) : null;

        BarRepair Borrow(RecognizedBar borrowed) => new(
            index,
            borrowed.Divisions / (int)BigInteger.GreatestCommonDivisor(borrowed.Divisions, bar.Divisions),
            divisions => BarBorrowing.Write(bar.Measure, borrowed, divisions / borrowed.Divisions));
    }

    /// <summary>Whether a note that got longer now sounds on when the next one of its staff starts.</summary>
    private static bool IsStretchedOverLaterNotes(BarChord[] chords, ChordRhythm[] found, BarRhythm rhythm) =>
        chords.Zip(found).Any(stretched => !stretched.First.FillsBar &&
            rhythm.GetLength(stretched.Second) > rhythm.GetLength(stretched.First.Written) &&
            chords.Zip(found).Any(later => later.First.Staff == stretched.First.Staff &&
                later.Second.Onset > stretched.Second.Onset &&
                later.Second.Onset < stretched.Second.Onset + rhythm.GetLength(stretched.Second)));

    /// <returns>The score, or null when it cannot be loaded: an import without repairs is better than none.</returns>
    private byte[]? Save(MusicXmlArchive archive)
    {
        byte[] repaired = archive.Save();
        try
        {
            using var stream = new MemoryStream(repaired, writable: false);
            _ = new MusicXmlScoreReader().Read(stream, "repaired.mxl");
            return repaired;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            logger.LogWarning("The repaired score cannot be loaded, so the bars stay as read: {Reason}", exception.Message);
            return null;
        }
    }

    /// <param name="Scale">What the score's divisions have to be multiplied by for it.</param>
    /// <param name="Write">Changes the bar, given its scaled divisions.</param>
    private sealed record BarRepair(int Index, int Scale, Action<int> Write);
}
