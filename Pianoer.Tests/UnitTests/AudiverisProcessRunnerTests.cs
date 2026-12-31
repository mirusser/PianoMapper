using Pianoer.Server.Omr;

namespace Pianoer.Tests.UnitTests;

public sealed class AudiverisProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_ChildEnvironment_RemovesReviewDatabaseAndImportSettings()
    {
        const string apiKey = "OPENROUTER_API_KEY";
        string? previousApiKey = Environment.GetEnvironmentVariable(apiKey);
        const string reviewKey = "AiScoreReview__TestSecret";
        const string databaseKey = "ConnectionStrings__TestSecret";
        const string colonKey = "aIsCoReReViEw:TestSecret";
        const string importKey = "ScoreImports__TestSecret";
        const string colonImportKey = "sCoReImPoRtS:TestSecret";
        string? previousReview = Environment.GetEnvironmentVariable(reviewKey);
        string? previousDatabase = Environment.GetEnvironmentVariable(databaseKey);
        string? previousColon = Environment.GetEnvironmentVariable(colonKey);
        string? previousImport = Environment.GetEnvironmentVariable(importKey);
        string? previousColonImport = Environment.GetEnvironmentVariable(colonImportKey);
        Environment.SetEnvironmentVariable(apiKey, "test-secret");
        Environment.SetEnvironmentVariable(reviewKey, "review-secret");
        Environment.SetEnvironmentVariable(databaseKey, "database-secret");
        Environment.SetEnvironmentVariable(colonKey, "colon-secret");
        Environment.SetEnvironmentVariable(importKey, "import-secret");
        Environment.SetEnvironmentVariable(colonImportKey, "import-secret");
        try
        {
            var runner = new AudiverisProcessRunner();
            var result = await runner.RunAsync(
                new AudiverisCommand("/bin/sh", ["-c", "env >&2"]), TimeSpan.FromSeconds(10), CancellationToken.None);

            Assert.Equal(0, result.ExitCode);
            Assert.False(result.StandardError.Contains(apiKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains(reviewKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains(databaseKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains(colonKey + "=", StringComparison.OrdinalIgnoreCase));
            Assert.False(result.StandardError.Contains("import-secret", StringComparison.Ordinal));
            Assert.True(result.StandardError.Contains("PATH=", StringComparison.Ordinal));
            Assert.True(result.StandardError.Contains("HOME=", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(apiKey, previousApiKey);
            Environment.SetEnvironmentVariable(reviewKey, previousReview);
            Environment.SetEnvironmentVariable(databaseKey, previousDatabase);
            Environment.SetEnvironmentVariable(colonKey, previousColon);
            Environment.SetEnvironmentVariable(importKey, previousImport);
            Environment.SetEnvironmentVariable(colonImportKey, previousColonImport);
        }
    }

    [Fact]
    public async Task RunAsync_JavaOptions_ReachTheProcess()
    {
        var result = await new AudiverisProcessRunner().RunAsync(
            new AudiverisCommand("/bin/sh", ["-c", "echo $_JAVA_OPTIONS"], "-Xmx1g"), TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal("-Xmx1g\n", result.StandardOutput);
    }

    [Fact]
    public async Task RunAsync_VerboseChild_DrainsBothPipesWithBoundedMemory()
    {
        var result = await new AudiverisProcessRunner().RunAsync(
            new AudiverisCommand("/bin/sh", ["-c", "head -c 1200000 /dev/zero; head -c 1200000 /dev/zero >&2"]),
            TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(1024 * 1024, result.StandardOutput.Length);
        Assert.Equal(1024 * 1024, result.StandardError.Length);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RunAsync_Stopped_EndsTheWholeProcessTree(bool isTimeout, bool isParentGone)
    {
        string directory = Directory.CreateTempSubdirectory("pianomapper-runner-").FullName;
        try
        {
            string started = Path.Combine(directory, "started");
            using var cancellation = new CancellationTokenSource();
            string child = $"sleep 1234 & echo $! >{started}.part";
            // In parentheses it is the child of a shell of its own, which exits at once.
            var command = new AudiverisCommand("/bin/sh",
                ["-c", $"{(isParentGone ? $"({child})" : child)}; mv {started}.part {started}; sleep 1234"]);
            var run = new AudiverisProcessRunner().RunAsync(
                command, isTimeout ? TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(1), cancellation.Token);
            while (!File.Exists(started))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10));
            }

            if (!isTimeout)
            {
                await cancellation.CancelAsync();
            }

            var exception = await Assert.ThrowsAnyAsync<Exception>(() => run);
            Assert.Equal(isTimeout, exception is TimeoutException);
            Assert.False(HoldsMemory((await File.ReadAllTextAsync(started)).Trim()));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // The launcher of Audiveris 5.10.2 cannot do this, because Java runs in the launcher itself. A script could.
    [Theory]
    [InlineData("")]
    [InlineData(">/dev/null 2>&1")]
    public async Task RunAsync_LauncherLeavesAChildBehind_StopsItAndReturnsTheResult(string childOutput)
    {
        // The child outlasts the timeout, so waiting for it would fail.
        var result = await new AudiverisProcessRunner().RunAsync(
            new AudiverisCommand("/bin/sh", ["-c", $"sleep 1234 {childOutput} & echo $!; echo problem >&2; exit 3"]),
            TimeSpan.FromSeconds(30), CancellationToken.None);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("problem\n", result.StandardError);
        Assert.False(HoldsMemory(result.StandardOutput.Trim()));
    }

    [Fact]
    public async Task RunAsync_CancelledAfterTheLauncherExited_EndsItsChild()
    {
        string directory = Directory.CreateTempSubdirectory("pianomapper-runner-").FullName;
        try
        {
            string started = Path.Combine(directory, "started");
            using var cancellation = new CancellationTokenSource();
            var run = new AudiverisProcessRunner().RunAsync(
                new AudiverisCommand("/bin/sh", ["-c", $"sleep 1234 & echo $$ $! >{started}.part; mv {started}.part {started}"]),
                TimeSpan.FromMinutes(1), cancellation.Token);
            while (!File.Exists(started))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10));
            }

            string[] processIds = (await File.ReadAllTextAsync(started)).Split();
            while (HoldsMemory(processIds[0]))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10));
            }

            await cancellation.CancelAsync();

            // On a slow machine the run may have ended just before the cancellation.
            await Record.ExceptionAsync(() => run);
            Assert.False(HoldsMemory(processIds[1]));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_AlreadyCancelled_StartsNothing()
    {
        // Starting this program would fail in another way.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AudiverisProcessRunner().RunAsync(
            new AudiverisCommand("/missing/pianomapper-program", []), TimeSpan.FromSeconds(10), new CancellationToken(canceled: true)));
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

    // Linux frees the memory of a killed process, then closes its pipes, and only then stops listing it as running.
    private static bool HoldsMemory(string processId)
    {
        try
        {
            return !File.ReadAllText($"/proc/{processId}/statm").StartsWith("0 ", StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
    }
}
