using Microsoft.Extensions.Configuration;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreImportOptionsTests
{
    [Fact]
    public void Read_NoSettings_UsesTheDefaults() => Assert.Equal(
        new ScoreImportOptions(
            PerAddress: 4, Waiting: 6, UploadTimeLimit: TimeSpan.FromMinutes(2), TimeLimit: Timeout.InfiniteTimeSpan, ProxySecret: null),
        Read([]));

    [Fact]
    public void Read_Settings_OverrideTheDefaults() =>
        Assert.Equal(new ScoreImportOptions(20, 18, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5), "secret"), Read(new()
        {
            ["ScoreImports:PerAddress"] = "20",
            ["ScoreImports:Waiting"] = "18",
            ["ScoreImports:UploadTimeLimitSeconds"] = "30",
            ["ScoreImports:TimeLimitSeconds"] = "300",
            ["ScoreImports:ProxySecret"] = "secret",
        }));

    [Theory]
    [InlineData("ScoreImports:PerAddress", "0")]
    [InlineData("ScoreImports:Waiting", "-1")]
    [InlineData("ScoreImports:UploadTimeLimitSeconds", "0")]
    [InlineData("ScoreImports:TimeLimitSeconds", "0")]
    public void Read_ImpossibleLimit_NamesTheSetting(string setting, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Read(new() { [setting] = value }));

        Assert.Contains(setting, exception.Message, StringComparison.Ordinal);
    }

    private static ScoreImportOptions Read(Dictionary<string, string?> settings) =>
        ScoreImportOptions.Read(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
}
