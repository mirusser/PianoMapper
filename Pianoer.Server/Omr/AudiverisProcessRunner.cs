using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Pianoer.Server.Omr;

internal sealed class AudiverisProcessRunner : IAudiverisProcessRunner
{
    /// <summary>A killed process is gone within milliseconds, unless the disk or the system is in trouble.</summary>
    private static readonly TimeSpan MaximumFarewell = TimeSpan.FromSeconds(10);

    /// <summary>For a process that the launcher left behind and that is about to end by itself, with its last output.</summary>
    private static readonly TimeSpan LeftoverGrace = TimeSpan.FromSeconds(1);

    public async Task<AudiverisProcessResult> RunAsync(
        AudiverisCommand command,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo
        {
            FileName = command.ExecutablePath,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (string argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in startInfo.Environment.Keys.Where(IsPrivateSetting).ToArray())
        {
            startInfo.Environment.Remove(name);
        }

        if (command.JavaOptions is not null)
        {
            startInfo.Environment["_JAVA_OPTIONS"] = command.JavaOptions;
        }

        if (OperatingSystem.IsLinux())
        {
            // A session of its own, for StopLeftoversAsync. Ctrl+C and a closed terminal no longer reach the process there,
            // so it ends with the server instead.
            startInfo.StartDetached = true;
            startInfo.KillOnParentExit = true;
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new AudiverisUnavailableException(
                $"Could not start Audiveris at '{command.ExecutablePath}'. Install Audiveris or configure Omr:AudiverisExecutable.",
                exception);
        }

        Task<string> standardOutput = ReadLogAsync(process.StandardOutput);
        Task<string> standardError = ReadLogAsync(process.StandardError);
        Task output = Task.WhenAll(standardOutput, standardError);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
            try
            {
                await output.WaitAsync(LeftoverGrace, timeoutSource.Token);
            }
            catch (TimeoutException)
            {
                // Most likely a leftover process still has the pipes.
            }

            await StopLeftoversAsync(process);
            await output.WaitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await StopAsync();
            throw new TimeoutException($"Audiveris did not finish within {timeout.TotalSeconds:F0} seconds.");
        }
        catch (OperationCanceledException)
        {
            await StopAsync();
            throw;
        }

        return new AudiverisProcessResult(process.ExitCode, await standardError, await standardOutput);

        // The next import must not start while this one's processes still have the memory. They share the pipes, which
        // end with the last of them.
        async Task StopAsync()
        {
            TryKill(process);
            await StopLeftoversAsync(process);
            await Task.WhenAny(output, Task.Delay(MaximumFarewell, CancellationToken.None));
        }
    }

    // Keep draining both pipes after the limit so a noisy recognizer cannot block on a full pipe.
    private static async Task<string> ReadLogAsync(StreamReader reader)
    {
        const int maximumCharacters = 1024 * 1024;
        var log = new StringBuilder();
        char[] buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            log.Append(buffer, 0, Math.Min(read, maximumCharacters - log.Length));
        }

        return log.ToString();
    }

    private static bool IsPrivateSetting(string name) =>
        name.StartsWith("OPENROUTER_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AiScoreReview__", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AiScoreReview:", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ScoreImports__", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ScoreImports:", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ConnectionStrings:", StringComparison.OrdinalIgnoreCase);

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited between HasExited and Kill.
        }
    }

    /// <summary>
    /// Stops the processes of a run whose parent is gone. Killing the process tree misses them, but they are still in the
    /// launcher's session.
    /// </summary>
    private static async Task StopLeftoversAsync(Process launcher)
    {
        long start = Stopwatch.GetTimestamp();
        while (OperatingSystem.IsLinux() &&
            FindSession(launcher) is { Length: > 0 } leftovers &&
            Stopwatch.GetElapsedTime(start) < MaximumFarewell)
        {
            foreach (Process leftover in leftovers)
            {
                leftover.Kill();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }

    private static Process[] FindSession(Process launcher)
    {
        bool hasExited = launcher.HasExited;
        Process[] processes = Process.GetProcesses();

        // Linux does not reuse the launcher's id while its session has a process. If another process has that id, none is
        // left, and the session is a stranger's.
        if (hasExited && processes.Any(process => process.Id == launcher.Id))
        {
            return [];
        }

        // A process that has ended but is still listed has no memory.
        return [.. processes.Where(process => process.SessionId == launcher.Id && process.VirtualMemorySize64 > 0)];
    }
}
