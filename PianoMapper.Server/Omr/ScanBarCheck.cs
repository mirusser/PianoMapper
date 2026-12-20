namespace PianoMapper.Server.Omr;

/// <summary>Independent reasons to review a reading where only the recognized ink and its position are available.</summary>
internal static class ScanBarCheck
{
    private const double MinimumHeadGrade = 0.55;
    private const double MinimumTupletGrade = 0.65;
    private const double LedgerPositionTolerance = 0.7;
    private const double ColumnTolerance = 0.35;

    internal static bool HasDoubtfulSymbols(PlacedBar bar)
    {
        if (bar.Bar.Chords.SelectMany(chord => chord.Symbols).Any(symbol => symbol.Grade < MinimumHeadGrade))
        {
            return true;
        }

        if (bar.Notes.Any(note => note.Head.Pitch is { } pitch && Math.Abs(pitch) > ProjectStaff.TopLinePosition / 2 &&
            Math.Abs(note.Staff.GetPosition(note.Head.Box.CenterX, note.Head.Box.CenterY) - (ProjectStaff.TopLinePosition / 2 - pitch)) > LedgerPositionTolerance))
        {
            return true;
        }

        return Tuplets(bar).Any(symbol => symbol.Grade < MinimumTupletGrade);
    }

    internal static IReadOnlyList<ProjectSymbol> UncertainTriplets(PlacedBar bar) =>
        [.. Tuplets(bar).Where(symbol => symbol.Shape == "TUPLET_THREE" && symbol.Grade < MinimumTupletGrade)];

    private static IEnumerable<ProjectSymbol> Tuplets(PlacedBar bar) => bar.Page.Symbols.Where(symbol => symbol.Kind == "tuplet" &&
            symbol.Box.CenterX >= bar.Bar.Left && symbol.Box.CenterX < bar.Bar.Right &&
            bar.Bar.Staves.Any(staff => symbol.Box.CenterY >= staff.GetTop(symbol.Box.CenterX) - (4 * bar.Page.StaffSpace) &&
                symbol.Box.CenterY <= staff.GetBottom(symbol.Box.CenterX) + (4 * bar.Page.StaffSpace)));

    internal static bool HasDoubtfulRhythm(PlacedBar bar)
    {
        var columns = TimedChord.ReadAll(bar.Measure)
            .Select(chord => (Chord: chord, X: chord.Notes.Select(bar.GetX).OfType<double>().Order().ToArray()))
            .Where(item => item.X.Length > 0)
            .Select(item => (item.Chord, X: item.X[item.X.Length / 2]))
            .ToArray();
        double tolerance = ColumnTolerance * bar.Page.StaffSpace;
        if (columns.Any(first => columns.Any(second => first.Chord.Staff != second.Chord.Staff &&
            first.Chord.Start != second.Chord.Start && Math.Abs(first.X - second.X) <= tolerance)))
        {
            return true;
        }

        // A missing flag can split an evenly spaced melody across overlapping voices, while the bar still adds up.
        foreach (var staff in columns.GroupBy(column => column.Chord.Staff))
        {
            var ordered = staff.OrderBy(column => column.X).ToArray();
            if (ordered.Length < 5) continue;
            double[] gaps = [.. ordered.Zip(ordered.Skip(1), (a, b) => b.X - a.X).Order()];
            double spacing = gaps[gaps.Length / 2];
            if (spacing <= tolerance || gaps.Count(gap => Math.Abs(gap - spacing) <= spacing * 0.3) * 4 < gaps.Length * 3) continue;
            int[] lengths = [.. ordered.Select(column => column.Chord.End - column.Chord.Start).Order()];
            int normal = lengths[lengths.Length / 2];
            if (ordered.Zip(ordered.Skip(1)).Any(pair => pair.First.Chord.End > pair.Second.Chord.Start &&
                pair.First.Chord.End - pair.First.Chord.Start > normal * 1.5 && pair.First.Chord.Start < pair.Second.Chord.Start)) return true;
        }

        var withFlags = bar.Bar.Chords.Where(chord => !chord.IsRest && (chord.Flags > 0 || chord.Beams.Count > 0))
            .SelectMany(chord => chord.Symbols.Select(head => (head.Id, TypeIndex: BarRebuild.GetTypeIndex(bar, chord))))
            .DistinctBy(item => item.Id)
            .ToDictionary(item => item.Id, item => item.TypeIndex);
        return bar.Notes.Any(note => withFlags.TryGetValue(note.Head.Id, out int type) && type >= 0 &&
            RecognizedBar.Children(note.Element, "type").FirstOrDefault() is { } written &&
            written.Value != BarRhythm.Types[type]);
    }

    internal static bool Disagrees(RecognizedBar first, RecognizedBar second) => !Events(first).SequenceEqual(Events(second));

    internal static IReadOnlyList<(int Staff, int Key, int Alter)> GetUncertainPitches(PlacedBar bar) =>
        [.. bar.Notes.Where(note => note.Head.Grade < MinimumHeadGrade && !note.Element.Descendants().Any(element =>
            element.Name.LocalName is "tie" or "tied" or "slur" or "glissando" or "slide" or "wavy-line"))
            .Select(note => (note.Staff.Number, Pitch: MusicXmlPitch.Read(note.Element)))
            .Where(item => item.Pitch is not null).Select(item => (item.Number, item.Pitch!.Value.Key, item.Pitch.Value.Alter))];

    internal static bool PreservesConfidentPitches(RecognizedBar original, RecognizedBar alternative,
        IReadOnlyList<(int Staff, int Key, int Alter)> uncertain, bool lacksNotes)
    {
        var source = Pitches(original).CountBy(pitch => pitch).ToDictionary();
        var candidate = Pitches(alternative).CountBy(pitch => pitch).ToDictionary();
        if (!lacksNotes && candidate.Values.Sum() > source.Values.Sum()) return false;
        foreach (var pitch in uncertain)
        {
            if (source.TryGetValue(pitch, out int count) && count > 0) source[pitch] = count - 1;
        }

        return source.All(item => candidate.GetValueOrDefault(item.Key) >= item.Value);
    }

    private static IEnumerable<(int Staff, double Onset, double Length, int Key, int Alter)> Events(RecognizedBar bar) =>
        TimedChord.ReadAll(bar.Measure).SelectMany(chord => chord.Notes.Select(note =>
        {
            var pitch = MusicXmlPitch.Read(note);
            return (chord.Staff, Math.Round((double)chord.Start / bar.Divisions, 6),
                Math.Round((double)(chord.End - chord.Start) / bar.Divisions, 6), pitch?.Key ?? -1, pitch?.Alter ?? 0);
        })).Order();

    private static IEnumerable<(int Staff, int Key, int Alter)> Pitches(RecognizedBar bar) =>
        TimedChord.ReadAll(bar.Measure).SelectMany(chord => chord.Notes.Select(note => (chord.Staff, Pitch: MusicXmlPitch.Read(note))))
            .Where(item => item.Pitch is not null).Select(item => (item.Staff, item.Pitch!.Value.Key, item.Pitch.Value.Alter)).Order();
}
