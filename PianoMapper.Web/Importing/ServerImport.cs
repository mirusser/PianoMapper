using Microsoft.JSInterop;

namespace PianoMapper.Web.Importing;

/// <summary>
/// The import that the server does for this page, one at a time: its place in the server's line, which the learner sees, and
/// the ways out of it. The server gives the place away when it hears nothing from the page.
/// </summary>
/// <param name="changed">Called when <see cref="Ahead"/> or <see cref="CanCancel"/> changes.</param>
internal sealed class ServerImport(ScoreFileImporter importer, IJSRuntime browser, TimeProvider time, Action changed) : IAsyncDisposable
{
    /// <summary>Most files have arrived by then, and an import that has a free turn needs longer.</summary>
    internal static readonly TimeSpan FirstQuestion = TimeSpan.FromSeconds(1);

    internal static readonly TimeSpan QuestionInterval = TimeSpan.FromSeconds(5);

    // The connection to a server that is gone can take minutes to fail.
    private static readonly TimeSpan MaximumGoodbye = TimeSpan.FromSeconds(3);

    private CancellationTokenSource? cancellation;
    private IJSObjectReference? module;

    /// <summary>How many imports have their turn before this one, or null when it isn't waiting.</summary>
    internal int? Ahead { get; private set; }

    internal bool IsRunning => cancellation is not null;

    internal bool CanCancel => cancellation is { IsCancellationRequested: false };

    /// <summary>Runs <paramref name="import"/>, which sends the ticket to the server.</summary>
    /// <returns>False when the learner cancelled.</returns>
    internal async Task<bool> RunAsync(Func<ImportTicket, CancellationToken, Task> import)
    {
        using var source = new CancellationTokenSource();
        var ticket = new ImportTicket(Guid.NewGuid(), BrowserId.Load(browser));
        cancellation = source;
        changed();
        await LeaveOnPageHideAsync(ScoreFileImporter.GetLeaveRoute(ticket));
        Task questions = AskForPlaceAsync(ticket, source.Token);
        try
        {
            await import(ticket, source.Token);
            return true;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            await SayGoodbyeAsync(ticket);
            return false;
        }
        finally
        {
            cancellation = null;
            Ahead = null;
            await source.CancelAsync();
            await questions;
            await LeaveOnPageHideAsync(null);
        }
    }

    internal void Cancel()
    {
        cancellation?.Cancel();
        changed();
    }

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            try
            {
                await module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The page is going away with the import.
            }
        }
    }

    private async Task AskForPlaceAsync(ImportTicket ticket, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(FirstQuestion, time, cancellationToken);
            using var timer = new PeriodicTimer(QuestionInterval, time);
            do
            {
                await AskOnceAsync(ticket, cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The import is over.
        }
    }

    private async Task AskOnceAsync(ImportTicket ticket, CancellationToken cancellationToken)
    {
        try
        {
            int? ahead = await importer.FindPlaceInLineAsync(ticket, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Ahead = ahead;
            changed();
        }
        catch (Exception exception) when (ScoreImportFailure.IsExpected(exception))
        {
            // The import goes on without the question, as it does on a server that does not know the line.
        }
    }

    // Closing the connection is not enough: a proxy may not pass that on.
    private async Task SayGoodbyeAsync(ImportTicket ticket)
    {
        try
        {
            using var patience = new CancellationTokenSource(MaximumGoodbye, time);
            await importer.LeaveLineAsync(ticket, patience.Token);
        }
        catch (Exception exception) when (ScoreImportFailure.IsExpected(exception))
        {
            // The server then notices the silence.
        }
    }

    private async Task LeaveOnPageHideAsync(string? address)
    {
        try
        {
            module ??= await browser.ImportModuleAsync("./js/import-line.js");
            await module.InvokeModuleVoidAsync("leaveOnPageHide", address);
        }
        catch (JSException)
        {
            // The server then notices the silence.
        }
    }
}
