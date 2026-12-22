using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PianoMapper.Server.Omr;

internal sealed class AudiverisProcessRunner : IAudiverisProcessRunner
{
    public async Task<AudiverisProcessResult> RunAsync(
        AudiverisCommand command,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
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

        Task<string> standardOutput = ReadLogAsync(process.StandardOutput, cancellationToken);
        Task<string> standardError = ReadLogAsync(process.StandardError, cancellationToken);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new TimeoutException($"Audiveris did not finish within {timeout.TotalSeconds:F0} seconds.");
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        return new AudiverisProcessResult(process.ExitCode, await standardError, await standardOutput);
    }

    // Keep draining both pipes after the limit so a noisy recognizer cannot block on a full pipe.
    private static async Task<string> ReadLogAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        const int maximumCharacters = 1024 * 1024;
        var log = new StringBuilder();
        char[] buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) != 0)
        {
            log.Append(buffer, 0, Math.Min(read, maximumCharacters - log.Length));
        }

        return log.ToString();
    }

    private static bool IsPrivateSetting(string name) =>
        name.StartsWith("OPENROUTER_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AiScoreReview__", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AiScoreReview:", StringComparison.OrdinalIgnoreCase) ||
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
}
