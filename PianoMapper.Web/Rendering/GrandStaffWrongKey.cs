namespace PianoMapper.Web.Rendering;

/// <summary>
/// A wrong key note checking is showing on the staff until the next key: a head of its own pitch, in the wrong-pitch style,
/// beside the column of the note it was graded against. The browser moves it clear of that note's head in staff spaces.
/// </summary>
/// <param name="X">The column of the note it was graded against.</param>
/// <param name="Y">The key's own line or space.</param>
/// <param name="Accidental">The sign its line or space needs to read as its pitch; null when none is needed.</param>
/// <param name="IsBesideWholeNote">Whether the note it was graded against is a whole note, whose head reaches further right.</param>
public sealed record GrandStaffWrongKey(double X, double Y, string? Accidental, bool IsBesideWholeNote = false)
{
    private GrandStaffLedgerLineYs ledgerLineYs = GrandStaffLedgerLineYs.Empty;

    /// <summary>The ledger lines a key off the staff needs to read its pitch. Compared by their Ys.</summary>
    public IReadOnlyList<double> LedgerLineYs
    {
        get => ledgerLineYs;
        init => ledgerLineYs = new GrandStaffLedgerLineYs(value);
    }
}
