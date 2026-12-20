namespace PianoMapper.Server.Omr;

/// <summary>Works out the pitch of every notehead of a page from its place, its clef, the key and the accidentals before it.</summary>
/// <param name="page">Where the staves and bars are.</param>
/// <param name="symbols">What is printed on the page.</param>
internal sealed class PrintedNoteReader(ProjectPage page, IReadOnlyList<PrintedSymbol> symbols)
{
    /// <summary>How far apart, in staff spaces, the middle of a notehead and of what Audiveris recognized there may be.</summary>
    private const double SameHeadDistance = 0.4;

    /// <summary>How far left of its notehead an accidental can stand when a chord has several, in staff spaces.</summary>
    private const double AccidentalReach = 2.6;

    /// <summary>No note is printed further from its staff, in lines and spaces.</summary>
    private const int MaximumLedgerSteps = 16;

    /// <summary>The height of an accidental of a key signature in staff spaces; the digits of a meter are lower.</summary>
    private const double MinimumSignatureHeight = 2.3;

    // What is as large as a clef change and stands on a staff, in staff spaces.
    private const double MinimumClefHeight = 2;
    private const double MinimumClefWidth = 1.7;

    private readonly ProjectSymbol[] heads = [.. page.Bars.SelectMany(bar => bar.Chords).Where(chord => !chord.IsRest).SelectMany(chord => chord.Symbols)];

    private readonly ProjectStaff[] staves = [.. page.Bars.SelectMany(bar => bar.Staves).DistinctBy(staff => staff.Id)];

    /// <param name="getFifths">The key signature by the index of the bar and the number of the staff.</param>
    /// <returns>The notes of each bar, from left to right.</returns>
    internal PrintedNote[][] Read(Func<int, int, int> getFifths)
    {
        var notes = page.Bars.Select(_ => new List<PrintedNote>()).ToArray();
        foreach (var line in page.Bars.Index().GroupBy(bar => bar.Item.Staves[0].Id))
        {
            (int Index, ProjectBar Bar)[] bars = [.. line];
            ILookup<string, PrintedSymbol> byStaff = symbols.ToLookup(symbol => FindStaff(symbol, bars)?.Id ?? string.Empty);
            var printed = bars[0].Bar.Staves.ToDictionary(
                staff => staff, staff => byStaff[staff.Id].OrderBy(symbol => symbol.Box.Left).ToArray());
            // Audiveris can miss an accidental of the key signature at the start of a line. Every staff prints the same one.
            int?[] signatures = [.. printed.Select(staff => ReadSignature(staff.Key, staff.Value)).Distinct()];
            int? signature = signatures.Length == 1 ? signatures[0] : null;
            int first = bars[0].Index;
            foreach (var (staff, staffSymbols) in printed)
            {
                int read = getFifths(first, staff.Number);
                ReadStaff(staff, bars, staffSymbols, GetFifths, notes);

                int GetFifths(int bar) => getFifths(bar, staff.Number) is var fifths && fifths == read ? signature ?? fifths : fifths;
            }
        }

        return [.. notes.Select(bar => bar.OrderBy(note => note.Symbol.Box.Left).ToArray())];
    }

    private void ReadStaff(
        ProjectStaff staff, (int Index, ProjectBar Bar)[] bars, PrintedSymbol[] printed, Func<int, int> getFifths, List<PrintedNote>[] notes)
    {
        foreach (var (index, bar) in bars)
        {
            // The accidentals in force on each line and space; null where one cannot be told.
            var inForce = new Dictionary<int, int?>();
            foreach (var head in printed.Where(symbol => symbol.IsNotehead && symbol.Box.CenterX > bar.Left && symbol.Box.CenterX <= bar.Right))
            {
                int position = GetPosition(staff, head);
                if (position is < -MaximumLedgerSteps or > ProjectStaff.TopLinePosition + MaximumLedgerSteps)
                {
                    continue;
                }

                PrintedSymbol? mark = FindAccidental(staff, printed, head, position);
                if (mark is not null)
                {
                    inForce[position] = mark.Alteration;
                }

                int? key = FindClef(staff, printed, head)?.BottomLineNote + position;
                int? alter = inForce.TryGetValue(position, out int? accidental)
                    ? accidental
                    : key is null ? null : GetKeyAlter(key.Value, getFifths(index));
                notes[index].Add(new PrintedNote(head, staff, position, alter is null ? null : key, alter ?? 0, mark, FindHead(head)));
            }
        }
    }

    /// <returns>The sharps or flats, as a negative number, after the clef that starts the line; null when they cannot be told.</returns>
    private int? ReadSignature(ProjectStaff staff, PrintedSymbol[] printed)
    {
        double firstNote = printed.FirstOrDefault(symbol => symbol.IsNotehead)?.Box.Left ?? 0;
        PrintedSymbol[] header = [.. printed.TakeWhile(symbol => symbol.Box.Left < firstNote)];
        if (header.FirstOrDefault(symbol => symbol.IsClef)?.BottomLineNote is not { } bottomLine || header.Any(symbol => MayBeAccidental(staff, symbol)))
        {
            return null;
        }

        int fifths = 0;
        foreach (var mark in header.SkipWhile(symbol => !symbol.IsClef).Where(symbol => symbol.Alteration is 1 or -1))
        {
            int next = fifths + mark.Alteration!.Value;
            string step = MusicXmlPitch.GetStep(bottomLine + GetPosition(staff, mark));
            // The next accidental of a signature is the one step that its key alters and the key before does not.
            if (Math.Abs(next) != Math.Abs(fifths) + 1 ||
                MusicXmlPitch.GetKeyAlter(step, next) == 0 || MusicXmlPitch.GetKeyAlter(step, fifths) != 0)
            {
                break;
            }

            fifths = next;
        }

        return fifths;
    }

    /// <summary>The staff a symbol belongs to: that of the notehead Audiveris read there, else the nearest.</summary>
    /// <returns>The staff, or null when it is on another line of music.</returns>
    private ProjectStaff? FindStaff(PrintedSymbol symbol, (int Index, ProjectBar Bar)[] bars)
    {
        double x = symbol.Box.CenterX;
        string? nearest = symbol.IsNotehead && FindHead(symbol) is { } head
            ? head.Staff
            : x < bars[0].Bar.Left - page.StaffSpace || x > bars[^1].Bar.Right + page.StaffSpace
                ? null
                : staves.MinBy(staff => Math.Max(staff.GetTop(x) - symbol.Box.CenterY, symbol.Box.CenterY - staff.GetBottom(x)))?.Id;
        return bars[0].Bar.Staves.FirstOrDefault(staff => staff.Id == nearest);
    }

    private ProjectSymbol? FindHead(PrintedSymbol symbol) => heads
        .Where(head => Math.Abs(head.Box.CenterX - symbol.Box.CenterX) < SameHeadDistance * page.StaffSpace &&
            Math.Abs(head.Box.CenterY - symbol.Box.CenterY) < SameHeadDistance * page.StaffSpace)
        .MinBy(head => Math.Abs(head.Box.CenterX - symbol.Box.CenterX) + Math.Abs(head.Box.CenterY - symbol.Box.CenterY));

    /// <returns>The last clef before the note, or something that may be an unknown one.</returns>
    private PrintedSymbol? FindClef(ProjectStaff staff, PrintedSymbol[] printed, PrintedSymbol head) => printed
        .LastOrDefault(symbol => symbol.Box.Left < head.Box.Left && (symbol.IsClef || (symbol.Shape is null && IsAsLargeAsClef(staff, symbol))));

    private bool MayBeAccidental(ProjectStaff staff, PrintedSymbol symbol) =>
        symbol.Shape is null && symbol.Box.Height > MinimumSignatureHeight * page.StaffSpace && IsOnStaff(staff, symbol);

    private bool IsAsLargeAsClef(ProjectStaff staff, PrintedSymbol symbol) =>
        symbol.Box.Height > MinimumClefHeight * page.StaffSpace && symbol.Box.Width > MinimumClefWidth * page.StaffSpace &&
        IsOnStaff(staff, symbol);

    private static bool IsOnStaff(ProjectStaff staff, PrintedSymbol symbol) =>
        staff.GetPosition(symbol.Box.CenterX, symbol.Box.CenterY) is >= 0 and <= ProjectStaff.TopLinePosition;

    /// <returns>The accidental right before the note, or something that may be an unknown one.</returns>
    private PrintedSymbol? FindAccidental(ProjectStaff staff, PrintedSymbol[] printed, PrintedSymbol head, int position) => printed
        .Where(symbol => (symbol.Alteration is not null || symbol.Shape is null) &&
            head.Box.Left - symbol.Box.Right is var gap && gap > -0.1 * page.StaffSpace && gap < AccidentalReach * page.StaffSpace &&
            GetPosition(staff, symbol) == position)
        .MaxBy(symbol => symbol.Box.Right);

    private int GetPosition(ProjectStaff staff, PrintedSymbol symbol)
    {
        // The line or space a flat is for runs through its bowl, not through its middle.
        double y = symbol.Alteration is < 0 ? symbol.Box.Bottom - (page.StaffSpace / 2) : symbol.Box.CenterY;
        return (int)Math.Round(staff.GetPosition(symbol.Box.CenterX, y));
    }

    private static int GetKeyAlter(int key, int fifths) => MusicXmlPitch.GetKeyAlter(MusicXmlPitch.GetStep(key), fifths);
}
