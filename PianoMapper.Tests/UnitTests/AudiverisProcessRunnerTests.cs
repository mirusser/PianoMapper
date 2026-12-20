using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_ChildEnvironment_RemovesReviewAndDatabaseSettings()
    {
        const string reviewKey = "AiScoreReview__TestSecret";
        const string databaseKey = "ConnectionStrings__TestSecret";
        const string colonKey = "aIsCoReReViEw:TestSecret";
        string? previousReview = Environment.GetEnvironmentVariable(reviewKey);
        string? previousDatabase = Environment.GetEnvironmentVariable(databaseKey);
        string? previousColon = Environment.GetEnvironmentVariable(colonKey);
        Environment.SetEnvironmentVariable(reviewKey, "review-secret");
        Environment.SetEnvironmentVariable(databaseKey, "database-secret");
        Environment.SetEnvironmentVariable(colonKey, "colon-secret");
        try
        {
            var runner = new AudiverisProcessRunner();
            var result = await runner.RunAsync(
                new AudiverisCommand("/bin/sh", ["-c", "env >&2"]), TimeSpan.FromSeconds(10), CancellationToken.None);

            Assert.Equal(0, result.ExitCode);
            Assert.False(result.StandardError.Contains(reviewKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains(databaseKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains(colonKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.True(result.StandardError.Contains("PATH=", StringComparison.Ordinal));
            Assert.True(result.StandardError.Contains("HOME=", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(reviewKey, previousReview);
            Environment.SetEnvironmentVariable(databaseKey, previousDatabase);
            Environment.SetEnvironmentVariable(colonKey, previousColon);
        }
    }

    // Audiveris writes its log, with the bars and clefs it could not read, to standard output.
    [Fact]
    public async Task RunAsync_ProcessWritesToBothStreams_ReturnsThemApart()
    {
        var result = await new AudiverisProcessRunner().RunAsync(
            new AudiverisCommand("/bin/sh", ["-c", "echo log; echo problem >&2"]), TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal("log\n", result.StandardOutput);
        Assert.Equal("problem\n", result.StandardError);
    }
}
