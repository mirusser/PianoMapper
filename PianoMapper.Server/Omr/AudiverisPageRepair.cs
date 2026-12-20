using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Compares a reading with the pages it was read from. Where the page tells how, it corrects pitches and puts back notes that
/// Audiveris missed or left out; elsewhere it tells which bars are wrong. A PDF made by notation software holds every symbol
/// with its exact place. On a scan, only ink that nothing explains shows that something was missed.
/// </summary>
internal sealed class AudiverisPageRepair
{
    /// <summary>In staff spaces; a grace note is smaller.</summary>
    private const double MinimumHeadHeight = 0.9;

    private readonly XDocument score;
    private readonly bool canChangeRhythm;
    private readonly ILogger logger;
    private readonly XElement[] measures;
    private readonly KeySignatures keys;
    private readonly bool[] hasOctaveShift;
    private readonly PitchCorrection pitches = new();
    private readonly PageFindings findings = new();

    private AudiverisPageRepair(XDocument score, bool canChangeRhythm, ILogger logger)
    {
        this.score = score;
        this.canChangeRhythm = canChangeRhythm;
        this.logger = logger;
        measures = [.. score.Descendants().Where(element => element.Name.LocalName == "measure")];
        keys = new KeySignatures(measures);
        hasOctaveShift = FindOctaveShifts(measures);
    }

    /// <param name="score">The normalized reading, which is changed.</param>
    /// <param name="canChangeRhythm">Whether the meter was read well enough to tell where a bar lacks something.</param>
    /// <returns>What was found; nothing when the pages cannot be matched with the score.</returns>
    internal static PageFindings Apply(
        XDocument score, AudiverisReading reading, bool canChangeRhythm, ILogger logger, CancellationToken cancellationToken)
    {
        var repair = new AudiverisPageRepair(score, canChangeRhythm, logger);
        using var project = new AudiverisProject(reading.Project!);
        Range[] pages = repair.FindPages();
        if (pages.Length != project.PageCount)
        {
            return repair.findings;
        }

        foreach (var (index, measuresOfPage) in pages.Index())
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProjectPage page = project.ReadPage(index);
            if (page.Bars.Count == repair.measures[measuresOfPage].Length)
            {
                repair.Repair(page, measuresOfPage.Start.Value, repair.ReadSymbols(reading.Pdf, project.GetPageNumber(index), page));
            }
        }

        return repair.findings;
    }

    /// <returns>The symbols the PDF prints, or none when it is a scan or cannot be read.</returns>
    private IReadOnlyList<PrintedSymbol> ReadSymbols(byte[]? pdf, int number, ProjectPage page)
    {
        if (pdf is null)
        {
            return [];
        }

        try
        {
            return PdfSymbolReader.Read(PdfCharacters.Read(pdf, number, page.Width, page.Height), page);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any PDF can be uploaded, and one that cannot be read is as good as a scan.
            logger.LogWarning(exception, "The symbols of page {Page} of the PDF cannot be read", number);
            return [];
        }
    }

    /// <param name="symbols">The symbols the PDF prints, or none when it does not tell.</param>
    private void Repair(ProjectPage page, int firstMeasure, IReadOnlyList<PrintedSymbol> symbols)
    {
        PageInk? ink = symbols.Count > 0 ? null : PageInk.Read(page);
        if (symbols.Count == 0 && ink is null)
        {
            return;
        }

        PrintedNote[][] printed = new PrintedNoteReader(page, ink is null ? symbols : [.. GetRecognized(page), .. ink.FindLostHeads()])
            .Read((bar, staff) => keys.GetFifths(firstMeasure + bar, staff));
        foreach (var (index, bar) in page.Bars.Index())
        {
            int measure = firstMeasure + index;
            findings.Staves[measure] = bar.Staves.Count;
            PlacedBar placed = PlacedBar.Create(measures[measure], page, bar);
            if (ink is null)
            {
                pitches.Apply(placed, FindPrinted, hasOctaveShift[measure]);
            }
            else
            {
                findings.Scanned.Add(measure);
                findings.UncertainPitches[measure] = ScanBarCheck.GetUncertainPitches(placed);
                if (ScanBarCheck.HasDoubtfulSymbols(placed) || ScanBarCheck.HasDoubtfulRhythm(placed)) findings.Doubtful.Add(measure);
            }

            bool canDelete = true;
            if (ink is not null && bar.Chords.SelectMany(chord => chord.Symbols).Any(ink.HasDenseHead))
            {
                findings.Doubtful.Add(measure);
                RecognizedBar recognized = ReadBar(measure);
                canDelete = recognized.IsOverfull || recognized.IsShort || bar.Chords.Any(chord => !chord.IsTimed);
            }

            RebuildBar(measure, placed, IsInvented, FindPrinted);
            RestoreLostNotes(measure, placed, printed[index]);
            if (ink is not null)
            {
                RepairFalseTriplets(measure, placed);
            }
            // An unnamed symbol before a note, or a clef that nothing names, also leaves its pitch a guess.
            if (ink is null
                ? printed[index].Any(note => note is { Head: not null, Key: null })
                : bar.Chords.SelectMany(chord => chord.Symbols)
                    .Any(symbol => symbol.Kind == ProjectPage.HeadKind && ink.HasUnreadAccidental(bar, symbol)))
            {
                findings.Doubtful.Add(measure);
            }

            // Audiveris has two heads in one place when two voices share a note, so this compares places.
            PrintedNote? FindPrinted(ProjectSymbol head) => printed[index].FirstOrDefault(note =>
                note.Head is { } own && own.Staff == head.Staff &&
                Math.Abs(own.Box.CenterX - head.Box.CenterX) < page.StaffSpace / 4 &&
                Math.Abs(own.Box.CenterY - head.Box.CenterY) < page.StaffSpace / 4);

            bool IsInvented(ProjectSymbol symbol) =>
                symbol.Kind == ProjectPage.HeadKind && (ink is null ? FindPrinted(symbol) is null : canDelete && ink.IsPieceOfBeam(symbol));
        }
    }

    /// <summary>A weak triplet digit can be a fingering. Restore ordinary values only if every such group is uncertain
    /// and the resulting unchanged note types fill both staves with their columns aligned.</summary>
    private void RepairFalseTriplets(int measure, PlacedBar placed)
    {
        if (!CanAddNotes(measure)) return;
        int uncertain = ScanBarCheck.UncertainTriplets(placed).Count;
        if (uncertain == 0) return;

        RecognizedBar[] bars = RecognizedBar.ReadAll(score);
        RecognizedBar bar = bars[measure];
        if (bar.IsPickup || (bar.IsShort && RecognizedBar.CompletesPickup(bars, measure)) || bar.Measure.Descendants("grace").Any() ||
            (!bar.IsOverfull && !bar.IsShort && bar.FindSilentGaps(placed.Bar.Staves.Count).Count == 0 && !ScanBarCheck.HasDoubtfulRhythm(placed))) return;
        XElement[] marks = [.. bar.Measure.Descendants("tuplet")];
        if (marks.Count(mark => mark.Attribute("type")?.Value == "start") != uncertain ||
            marks.Count(mark => mark.Attribute("type")?.Value == "stop") != uncertain) return;

        var rhythm = new BarRhythm(bar);
        if (BarChord.ReadAll(bar, rhythm) is not { } chords) return;
        BarChord[] tupletted = [.. chords.Where(chord => chord.Written.IsTuplet)];
        if (tupletted.Length != uncertain * 3 || tupletted.Any(chord => chord.BeamGroup is not null ||
            chord.Written.ActualNotes != 3 || chord.Written.NormalNotes != 2 || chord.Written.TypeIndex != BarRhythm.EighthTypeIndex ||
            chord.Written.Dots != 0)) return;

        BarChord[] ordinary = [.. chords.Select(chord => chord with { Written = chord.Written with { ActualNotes = 1, NormalNotes = 1 } })];
        IReadOnlyList<ChordRhythm[]> alternatives = BarRhythmSearch.FindCheapest(ordinary, rhythm, maximumCost: 0);
        if (alternatives.Count != 1 || ordinary.Zip(alternatives[0]).Any(pair => pair.First.Written.TypeIndex != pair.Second.TypeIndex ||
            pair.First.Written.Dots != pair.Second.Dots || pair.Second.IsTuplet)) return;

        new BarRebuildResult(chords, alternatives[0], rhythm).Write(score, bar.Measure, bar.Divisions);
        findings.Completed.Add(measure);
    }

    /// <summary>Mends a bar in which Audiveris invented notes, or which it left notes out of.</summary>
    private void RebuildBar(int measure, PlacedBar bar, Predicate<ProjectSymbol> isInvented, Func<ProjectSymbol, PrintedNote?> find)
    {
        bool hasDropped = bar.Bar.Chords.Any(chord => !chord.IsTimed);
        if (!hasDropped && !bar.Bar.Chords.Any(chord => chord.Symbols.Any(isInvented.Invoke)))
        {
            return;
        }

        RecognizedBar recognized = ReadBar(measure);
        if (CanAddNotes(measure) && BarRebuild.Find(bar, recognized, isInvented, find) is { } rebuilt)
        {
            rebuilt.Write(score, measures[measure], recognized.Divisions);
            findings.Completed.Add(measure);
        }
        else
        {
            (hasDropped ? findings.Incomplete : findings.Doubtful).Add(measure);
        }
    }

    private void RestoreLostNotes(int measure, PlacedBar bar, PrintedNote[] notes)
    {
        PrintedNote[] lost = [.. notes.Where(note => note.Head is null && note.Symbol.Box.Height > MinimumHeadHeight * bar.Page.StaffSpace)];
        if (lost.Length > 0)
        {
            bool isComplete = CanAddNotes(measure) && LostChords.TryRestore(bar, lost, () => ReadBar(measure));
            (isComplete ? findings.Completed : findings.Incomplete).Add(measure);
        }
    }

    /// <summary>Under an octave shift a note sounds elsewhere than where it is printed.</summary>
    private bool CanAddNotes(int measure) => canChangeRhythm && !hasOctaveShift[measure];

    private RecognizedBar ReadBar(int measure) => RecognizedBar.ReadAll(score)[measure];

    /// <summary>What Audiveris recognized, without the heads it found no chord for.</summary>
    private static IEnumerable<PrintedSymbol> GetRecognized(ProjectPage page) => page.Symbols
        .Where(symbol => symbol.Kind != ProjectPage.HeadKind && symbol.Shape.Length > 0)
        .Concat(page.Bars.SelectMany(bar => bar.Chords).Where(chord => !chord.IsRest).SelectMany(chord => chord.Symbols))
        .Select(symbol => new PrintedSymbol(symbol.Shape, symbol.Box));

    /// <returns>The measures of each page.</returns>
    private Range[] FindPages()
    {
        int[] starts = [0, .. Enumerable.Range(1, measures.Length - 1).Where(index =>
            RecognizedBar.Children(measures[index], "print").Any(print => print.Attribute("new-page")?.Value == "yes"))];
        return [.. starts.Select((start, index) => start..(index + 1 < starts.Length ? starts[index + 1] : measures.Length))];
    }

    private static bool[] FindOctaveShifts(XElement[] measures)
    {
        bool[] found = new bool[measures.Length];
        bool isOpen = false;
        for (int index = 0; index < measures.Length; index++)
        {
            foreach (var shift in measures[index].Descendants().Where(element => element.Name.LocalName == "octave-shift"))
            {
                isOpen = shift.Attribute("type")?.Value != "stop";
                found[index] = true;
            }

            found[index] |= isOpen;
        }

        return found;
    }
}
