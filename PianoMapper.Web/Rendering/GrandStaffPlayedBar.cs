namespace PianoMapper.Web.Rendering;

/// <summary>
/// A segment of a key the learner pressed in timed practice, on the measure's time axis at the pitch's staff position.
/// </summary>
/// <param name="GrowStartBeat">For a key still held: the written beat at <paramref name="X0"/>. The browser grows the bar from
/// there to the cursor, up to <paramref name="GrowEndBeat"/> at <paramref name="X1"/>. Null for a bar that is complete.</param>
/// <param name="IsWrongPitch">The key is not the pitch of the written note it was graded against, or no note was written for
/// it: the bar is drawn in the wrong-pitch colour.</param>
/// <param name="Accidental">The sign drawn before the press when the bar's line or space alone would read as another pitch
/// (see <see cref="GrandStaffPlayedBars"/>); null when none is needed.</param>
public sealed record GrandStaffPlayedBar(
    double X0,
    double X1,
    double Y,
    bool HasStart,
    bool HasEnd,
    double? GrowStartBeat = null,
    double? GrowEndBeat = null,
    bool IsWrongPitch = false,
    string? Accidental = null)
{
    private GrandStaffLedgerLineYs ledgerLineYs = GrandStaffLedgerLineYs.Empty;

    /// <summary>
    /// The ledger lines a key off the staff needs to read its pitch, at its press. They belong to the bar and are drawn in its
    /// colour: notation ledger lines without a head looked like stray marks. Compared by their Ys.
    /// </summary>
    public IReadOnlyList<double> LedgerLineYs
    {
        get => ledgerLineYs;
        init => ledgerLineYs = new GrandStaffLedgerLineYs(value);
    }
}
