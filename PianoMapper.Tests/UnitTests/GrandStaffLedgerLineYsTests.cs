using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffLedgerLineYsTests
{
    [Fact]
    public void Equals_SameYsInSeparateLists_IsEqualWithTheSameHashCode()
    {
        var left = new GrandStaffLedgerLineYs([0.25, 0.5]);
        var right = new GrandStaffLedgerLineYs([0.25, 0.5]);

        Assert.True(left.Equals(right));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Theory]
    [InlineData(new[] { 0.25, 0.75 })]
    [InlineData(new[] { 0.25 })]
    [InlineData(new[] { 0.5, 0.25 })]
    public void Equals_OtherYs_IsNotEqual(double[] otherYs)
    {
        var ledgerLineYs = new GrandStaffLedgerLineYs([0.25, 0.5]);

        Assert.False(ledgerLineYs.Equals(new GrandStaffLedgerLineYs(otherYs)));
    }

    [Fact]
    public void Constructor_SourceChangedAfterwards_KeepsTheYsItWasGiven()
    {
        double[] source = [0.25, 0.5];

        var ledgerLineYs = new GrandStaffLedgerLineYs(source);
        source[0] = 1;

        Assert.Equal([0.25, 0.5], ledgerLineYs);
    }
}
