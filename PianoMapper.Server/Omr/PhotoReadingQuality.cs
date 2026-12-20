using System.Xml;

namespace PianoMapper.Server.Omr;

/// <summary>Compares an image recognition with independently traced staff and barline coverage and its own symbols.</summary>
internal sealed record PhotoReadingQuality(
    AudiverisReading Reading, int Staves, int Bars, int LayoutIssues, int DoubtfulBars, AudiverisReadingProblems Problems, PhotoCoverage Coverage)
{
    internal bool NeedsRetry => Coverage.IsIncomplete || LayoutIssues > 0 || DoubtfulBars > 0 || Problems.Count > 0;

    internal double ProblemRate => (double)(Problems.Count + DoubtfulBars) / Math.Max(1, Bars);

    internal static PhotoReadingQuality Measure(AudiverisReading reading, ScorePhotoGeometry? geometry,
        AudiverisMusicXmlNormalizer normalizer, CancellationToken cancellationToken)
    {
        IReadOnlyList<ProjectSystemLayout> layout = [];
        ProjectPage? page = null;
        if (reading.Project is not null)
        {
            try
            {
                using var project = new AudiverisProject(reading.Project);
                if (project.PageCount == 1)
                {
                    layout = project.ReadLayout(0);
                    reading = AudiverisGrandStaffRepair.TryJoin(reading, layout) ?? reading;
                    page = project.ReadPage(0);
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or XmlException or ArgumentException or OverflowException)
            {
                // A failed project comparison does not invalidate a loadable reading.
            }
        }

        byte[] normalized = normalizer.Normalize(reading.CompressedMusicXml);
        var archive = MusicXmlArchive.Open(normalized);
        RecognizedBar[] measures = RecognizedBar.ReadAll(archive.Score);
        int bars = archive.Score.Root!.Elements("part").First().Elements("measure").Count();
        int staves = layout.Sum(system => system.StaffCount);
        int doubtful = 0;
        if (page is not null && page.Bars.Count == measures.Length && page.Bars.Count == bars)
        {
            foreach (var (index, bar) in page.Bars.Index())
            {
                cancellationToken.ThrowIfCancellationRequested();
                PlacedBar placed = PlacedBar.Create(measures[index].Measure, page, bar);
                if (ScanBarCheck.HasDoubtfulSymbols(placed) || ScanBarCheck.HasDoubtfulRhythm(placed)) doubtful++;
            }
        }

        int expectedStaves = geometry?.StaffCount ?? 0;
        int expectedBars = Math.Max(geometry?.MinimumBars ?? 0, page?.Bars.Count ?? 0);
        int layoutIssues = geometry is { MinimumBars: > 0 }
            ? layout.Count(system => system.StaffCount != 2 || (system.PartIds.Count > 1 && !system.HasAlignedParts)) : 0;
        AudiverisReadingProblems problems = AudiverisReadingCheck.Find(normalized, reading.Log);
        bool uncertainGeometry = (geometry is null || geometry.StaffCount < staves) &&
            (problems.OverfullMeasures.Count + problems.ShortMeasures.Count) * 2 > bars;
        return new PhotoReadingQuality(reading, staves, bars, layoutIssues, doubtful,
            problems,
            new PhotoCoverage(layout.Count == 0 ? 0 : Math.Max(0, expectedStaves - staves), Math.Max(0, expectedBars - bars),
                uncertainGeometry || (geometry is not null && layout.Count == 0)));
    }
}
