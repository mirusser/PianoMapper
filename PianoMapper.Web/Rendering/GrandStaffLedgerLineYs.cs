namespace PianoMapper.Web.Rendering;

/// <summary>
/// The ledger lines of a played bar, equal by their Ys: a bar's record equality must hold for a bar rebuilt the same, or the
/// overlay rebuilt on every practice tick never matches the one on screen and the whole page redraws each time.
/// </summary>
internal sealed class GrandStaffLedgerLineYs : IReadOnlyList<double>, IEquatable<GrandStaffLedgerLineYs>
{
    private readonly double[] values;

    public static GrandStaffLedgerLineYs Empty { get; } = new([]);

    public GrandStaffLedgerLineYs(IEnumerable<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        this.values = values.ToArray();
    }

    public int Count => values.Length;

    public double this[int index] => values[index];

    public bool Equals(GrandStaffLedgerLineYs? other) =>
        ReferenceEquals(this, other) || (other is not null && values.AsSpan().SequenceEqual(other.values));

    public override bool Equals(object? obj) => Equals(obj as GrandStaffLedgerLineYs);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (double value in values)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    public IEnumerator<double> GetEnumerator() => ((IEnumerable<double>)values).GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => values.GetEnumerator();
}
