using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Recovery;
using PianoMapper.Web.Components;
using PianoMapper.Web.Storage;

namespace PianoMapper.Tests.UnitTests;

public sealed class StorageSettingsTests
{
    private const long MiB = 1024 * 1024;
    private const string LoadingClass = "score-loading-indicator";
    private static readonly LocalStorageStatus available = new(true, false, 28 * MiB, 10240 * MiB, null);

    [Fact]
    public async Task StorageSettings_StorageStillBeingChecked_HasTheHiddenElementsTheOfflineScriptWritesTo()
    {
        string html = await RenderAsync(new() { ["storageStatus"] = new TaskCompletionSource().Task }, waits: false);

        Assert.Matches("<p[^>]* id=\"offline-status\"[^>]* hidden[^>]*></p>", html);
        Assert.Matches("<button[^>]* id=\"offline-retry\"[^>]* hidden[^>]*>", html);
    }

    [Theory]
    [InlineData(28, 500, "28.0 MiB used of about 500.0 MiB")]
    [InlineData(28, 1023, "28.0 MiB used of about 1,023.0 MiB")]
    [InlineData(28, 1024, "28.0 MiB used of about 1.0 GiB")]
    [InlineData(1536, 10240, "1.5 GiB used of about 10.0 GiB")]
    public async Task StorageSettings_UsageKnown_ShowsGibibytesFrom1024MebibytesUp(long usage, long quota, string expected)
    {
        string html = await RenderAsync(new()
        {
            ["storageStatus"] = available with { Usage = usage * MiB, Quota = quota * MiB },
        });

        Assert.Contains(expected, TextOf(html), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StorageSettings_PersistenceGrantedOrNot_OffersToRequestItOnlyWhileItIsNot(bool isPersistent)
    {
        string html = await RenderAsync(new() { ["storageStatus"] = available with { IsPersistent = isPersistent } });

        Assert.NotEqual(isPersistent, HasButton(html, "Request persistence"));
    }

    [Fact]
    public async Task StorageSettings_StorageUnavailable_AlertsWithTheReasonAndOffersARetry()
    {
        string html = await RenderAsync(new()
        {
            ["storageStatus"] = new LocalStorageStatus(false, false, null, null, "The operation is insecure."),
        });

        Assert.Contains("The operation is insecure.", FindByRole(html, "alert"), StringComparison.Ordinal);
        Assert.True(HasButton(html, "Retry storage"));
        Assert.False(HasButton(html, "Request persistence"));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task StorageSettings_StorageChecked_OpensAndReportsAFailureOnlyWhenItFails(bool isAvailable, int expectedReports)
    {
        int reports = 0;

        string html = await RenderAsync(
            new() { ["storageStatus"] = available with { IsAvailable = isAvailable } },
            storageFailed: () => reports++);

        Assert.Equal(expectedReports, reports);
        Assert.Equal(!isAvailable, Regex.IsMatch(html, "<details[^>]* open[ >]"));
    }

    [Fact]
    public async Task StorageSettings_Rendered_OffersFileBackupsOnly()
    {
        string html = await RenderAsync([]);

        Assert.True(HasButton(html, "Export"));
        Assert.Contains("Restore backup", html, StringComparison.Ordinal);
        Assert.False(HasButton(html, "Back up to server"));
        Assert.False(HasButton(html, "List server snapshots"));
        Assert.False(HasButton(html, "Import existing server data"));
        Assert.DoesNotContain("type=\"password\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_ExportFails_AlertsWithTheReason()
    {
        string html = await RenderAsync(
            new() { ["exportBackup"] = new JSException("The library is locked.") },
            component => component.ExportAsync());

        Assert.Equal("The library is locked.", FindByRole(html, "alert"));
    }

    [Fact]
    public async Task ExportAsync_ExportSucceeds_ReportsAStatusAndNoAlert()
    {
        string html = await RenderAsync(new() { ["exportBackup"] = 28 * MiB }, component => component.ExportAsync());

        Assert.Equal("Exported 28.0 MiB.", FindByRole(html, "status"));
        Assert.DoesNotContain("role=\"alert\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviewFileAsync_BackupStillBeingRead_ShowsProgressWhereThePreviewWillBe()
    {
        string html = await RenderAsync(
            new() { ["cancelRestore"] = new TaskCompletionSource().Task },
            component => component.PreviewFileAsync(SelectBackup()),
            waits: false);

        Assert.True(IsLoading(html, "Reading backup…"));
        Assert.False(HasButton(html, "Confirm restore"));
    }

    [Fact]
    public async Task PreviewFileAsync_BackupRead_ReplacesTheProgressWithThePreview()
    {
        string html = await RenderAsync(
            new() { ["previewBackup"] = new BackupPreview(1, 0, 0, [], 0) },
            component => component.PreviewFileAsync(SelectBackup()));

        Assert.DoesNotContain(LoadingClass, html, StringComparison.Ordinal);
        Assert.True(HasButton(html, "Confirm restore"));
    }

    [Fact]
    public async Task PreviewFileAsync_BackupUnreadable_ReplacesTheProgressWithAnAlert()
    {
        string html = await RenderAsync([], component => component.PreviewFileAsync(SelectFile([1, 2, 3])));

        Assert.DoesNotContain(LoadingClass, html, StringComparison.Ordinal);
        Assert.NotEmpty(FindByRole(html, "alert"));
    }

    [Fact]
    public async Task RestoreAsync_RestoreStillRunning_ShowsProgressBesideThePreview()
    {
        string html = await RenderAsync(
            new()
            {
                ["previewBackup"] = new BackupPreview(1, 0, 0, [], 0),
                ["restoreBackup"] = new TaskCompletionSource().Task,
            },
            async component =>
            {
                await component.PreviewFileAsync(SelectBackup());
                await component.RestoreAsync();
            },
            waits: false);

        Assert.True(IsLoading(html, "Restoring backup…"));
        Assert.Contains("1 addition", TextOf(html), StringComparison.Ordinal);
    }

    private static InputFileChangeEventArgs SelectBackup() => SelectFile(BackupArchive.Write(
        new(BackupArchive.CurrentVersion, [], [], [], new Dictionary<string, string>(), []),
        new Dictionary<Guid, byte[]>()));

    private static InputFileChangeEventArgs SelectFile(byte[] content) => new([new BackupFile(content)]);

    private static bool IsLoading(string html, string text) =>
        Regex.IsMatch(WebUtility.HtmlDecode(html), $"class=\"{LoadingClass}\"[^>]* role=\"status\"(?:(?!</section>).)*{Regex.Escape(text)}", RegexOptions.Singleline);

    private static bool HasButton(string html, string label) =>
        Regex.Matches(html, "<button[^>]*>(?<content>.*?)</button>", RegexOptions.Singleline)
            .Any(match => TextOf(match.Groups["content"].Value) == label);

    private static string TextOf(string html) =>
        Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", string.Empty)), @"\s+", " ").Trim();

    // The text of the card's last message with this role; the heading's own status comes before it.
    private static string FindByRole(string html, string role) =>
        Regex.Matches(html, $"<(?<tag>p|span)[^>]* role=\"{role}\"[^>]*>(?<text>[^<]*)</\\k<tag>>")
            .Select(match => match.Groups["text"].Value.Trim())
            .LastOrDefault(string.Empty);

    private static async Task<string> RenderAsync(
        Dictionary<string, object> answers,
        Func<StorageSettings, Task>? operation = null,
        bool waits = true,
        Action? storageFailed = null)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        answers.TryAdd("storageStatus", available);
        answers.TryAdd("cancelRestore", null!);
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(new LibraryRuntime(answers))
            .AddSingleton<LocalLibrary>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            StorageSettings? component = null;
            var root = renderer.BeginRenderingComponent<StorageHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(StorageHost.Captured)] = (Action<StorageSettings>)(captured => component = captured),
                [nameof(StorageHost.StorageFailed)] = storageFailed,
            }));
            if (waits)
            {
                await root.QuiescenceTask;
            }

            if (operation is not null)
            {
                // Called back like a click, so the component renders the result.
                Task running = EventCallback.Factory.Create(component!, () => operation(component!)).InvokeAsync();
                if (waits)
                {
                    await running;
                }
            }

            return root.ToHtmlString();
        });
    }

    // Renders the card and hands out the instance, so its buttons' handlers can be called.
    private sealed class StorageHost : ComponentBase
    {
        [Parameter]
        public Action<StorageSettings>? Captured { get; set; }

        [Parameter]
        public Action? StorageFailed { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<StorageSettings>(0);
            builder.AddComponentParameter(1, nameof(StorageSettings.StorageFailed), EventCallback.Factory.Create(this, () => StorageFailed?.Invoke()));
            builder.AddComponentReferenceCapture(2, component => Captured?.Invoke((StorageSettings)component));
            builder.CloseComponent();
        }
    }

    private sealed class BackupFile(byte[] content) : IBrowserFile
    {
        public string Name => "backup.pmb";

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public long Size => content.Length;

        public string ContentType => string.Empty;

        public Stream OpenReadStream(long maxAllowedSize, CancellationToken cancellationToken) => new MemoryStream(content);
    }

    // The function's fixed result, failure or unfinished task.
    private static async Task<TValue> AnswerAsync<TValue>(object answer, CancellationToken cancellationToken)
    {
        if (answer is Task unfinished)
        {
            await unfinished.WaitAsync(cancellationToken);
        }

        return answer is Exception failure ? throw failure : (TValue)answer;
    }

    // Imports itself as the library module, which then gives each function its answer.
    private sealed class LibraryRuntime(IReadOnlyDictionary<string, object> answers) : IJSRuntime, IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            new(AnswerAsync<TValue>(identifier == "import" ? this : answers[identifier], cancellationToken));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
