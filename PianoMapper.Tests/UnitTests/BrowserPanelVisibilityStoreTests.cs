using System.Text.Json;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class BrowserPanelVisibilityStoreTests
{
    private const string StorageKey = "pianomapper-panel-visibility-v1";

    [Fact]
    public void Load_NothingStored_ReturnsTheNewPageDefaults()
    {
        var store = new BrowserPanelVisibilityStore(new FakeStorageRuntime());

        AssertSameVisibility(new PagePanelVisibility(), store.Load());
    }

    [Fact]
    public void Load_AfterSave_RestoresEveryPanel()
    {
        var runtime = new FakeStorageRuntime();
        var saved = new PagePanelVisibility();
        saved.Hide(PagePanel.TimingAndMetronome);
        saved.SetVisible(PagePanel.DeviceStorage, isVisible: true);
        saved.SetVisible(PagePanel.Notation, isVisible: true);

        new BrowserPanelVisibilityStore(runtime).Save(saved);

        AssertSameVisibility(saved, new BrowserPanelVisibilityStore(runtime).Load());
    }

    [Fact]
    public void Save_Visibility_StoresEachPanelByNameUnderItsKey()
    {
        var runtime = new FakeStorageRuntime();
        var visibility = new PagePanelVisibility();
        visibility.Hide(PagePanel.FreePlay);
        visibility.SetVisible(PagePanel.Progress, isVisible: true);

        new BrowserPanelVisibilityStore(runtime).Save(visibility);

        using JsonDocument stored = JsonDocument.Parse(runtime.Items[StorageKey]);
        Assert.False(stored.RootElement.GetProperty("FreePlay").GetBoolean());
        Assert.True(stored.RootElement.GetProperty("Progress").GetBoolean());
        Assert.True(stored.RootElement.GetProperty("ImportedScore").GetBoolean());
    }

    [Fact]
    public void Load_StoredChoiceHidingPracticeAndThePiano_KeepsThemHidden()
    {
        var runtime = new FakeStorageRuntime();
        runtime.Items[StorageKey] = """{"NoteReadingExercise":false,"PianoKeyboard":false}""";

        PagePanelVisibility loaded = new BrowserPanelVisibilityStore(runtime).Load();

        Assert.False(loaded.IsVisible(PagePanel.NoteReadingExercise));
        Assert.False(loaded.IsVisible(PagePanel.PianoKeyboard));
    }

    [Theory]
    [InlineData(PagePanel.DeviceStorage)]
    [InlineData(PagePanel.FreePlay)]
    [InlineData(PagePanel.Notation)]
    public void Load_StoredChoiceShowingAPanelHiddenOnTheFirstVisit_KeepsItShown(PagePanel panel)
    {
        var runtime = new FakeStorageRuntime();
        runtime.Items[StorageKey] = $$"""{"{{panel}}":true}""";

        Assert.True(new BrowserPanelVisibilityStore(runtime).Load().IsVisible(panel));
    }

    [Fact]
    public void Load_RetiredNotationHelpChoice_KeepsOtherChoicesAndOmitsTheOldKeyOnSave()
    {
        var runtime = new FakeStorageRuntime();
        runtime.Items[StorageKey] = """{"NotationHelp":true,"DeviceStorage":true,"PianoKeyboard":false}""";
        var store = new BrowserPanelVisibilityStore(runtime);

        PagePanelVisibility loaded = store.Load();

        Assert.True(loaded.IsVisible(PagePanel.DeviceStorage));
        Assert.False(loaded.IsVisible(PagePanel.PianoKeyboard));
        store.Save(loaded);
        using JsonDocument stored = JsonDocument.Parse(runtime.Items[StorageKey]);
        Assert.False(stored.RootElement.TryGetProperty("NotationHelp", out _));
    }

    [Fact]
    public void Load_StoredPanels_AppliesThemAndKeepsTheDefaultsForTheRest()
    {
        var runtime = new FakeStorageRuntime();
        runtime.Items[StorageKey] = """{"Waveform":true,"TimingAndMetronome":false,"Unknown":true}""";

        PagePanelVisibility loaded = new BrowserPanelVisibilityStore(runtime).Load();

        Assert.True(loaded.IsVisible(PagePanel.Waveform));
        Assert.False(loaded.IsVisible(PagePanel.TimingAndMetronome));
        Assert.False(loaded.IsVisible(PagePanel.DeviceStorage));
        Assert.True(loaded.IsVisible(PagePanel.ImportedScore));
        Assert.False(loaded.IsVisible(PagePanel.Progress));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"Notation":"no","Waveform":1}""")]
    public void Load_UnreadableValue_ReturnsTheNewPageDefaults(string stored)
    {
        var runtime = new FakeStorageRuntime();
        runtime.Items[StorageKey] = stored;

        AssertSameVisibility(new PagePanelVisibility(), new BrowserPanelVisibilityStore(runtime).Load());
    }

    [Fact]
    public void Load_StorageUnavailable_ReturnsTheNewPageDefaults()
    {
        var store = new BrowserPanelVisibilityStore(new FakeStorageRuntime { IsStorageAvailable = false });

        AssertSameVisibility(new PagePanelVisibility(), store.Load());
    }

    [Fact]
    public void Save_StorageUnavailable_DoesNotThrow()
    {
        var store = new BrowserPanelVisibilityStore(new FakeStorageRuntime { IsStorageAvailable = false });

        Exception? error = Record.Exception(() => store.Save(new PagePanelVisibility()));

        Assert.Null(error);
    }

    [Fact]
    public void Load_RuntimeWithoutSynchronousCalls_ReturnsTheNewPageDefaults()
    {
        var store = new BrowserPanelVisibilityStore(new AsyncOnlyRuntime());

        AssertSameVisibility(new PagePanelVisibility(), store.Load());
        store.Save(new PagePanelVisibility());
    }

    private static void AssertSameVisibility(PagePanelVisibility expected, PagePanelVisibility actual) =>
        Assert.All(Enum.GetValues<PagePanel>(), panel => Assert.Equal(expected.IsVisible(panel), actual.IsVisible(panel)));

    /// <summary>The browser's synchronous runtime over an in-memory <c>localStorage</c>.</summary>
    private sealed class FakeStorageRuntime : IJSInProcessRuntime
    {
        internal Dictionary<string, string> Items { get; } = [];

        internal bool IsStorageAvailable { get; init; } = true;

        public TResult Invoke<TResult>(string identifier, params object?[]? args)
        {
            if (!IsStorageAvailable)
            {
                throw new JSException("SecurityError: The operation is insecure.");
            }

            string key = (string)args![0]!;
            switch (identifier)
            {
                case "localStorage.getItem":
                    return (TResult)(object?)Items.GetValueOrDefault(key)!;
                case "localStorage.setItem":
                    Items[key] = (string)args[1]!;
                    return default!;
                default:
                    throw new InvalidOperationException($"Unexpected call to {identifier}.");
            }
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(Invoke<TValue>(identifier, args));
    }

    /// <summary>A runtime such as static rendering's, which cannot answer synchronously.</summary>
    private sealed class AsyncOnlyRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("The store should not wait on JavaScript.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("The store should not wait on JavaScript.");
    }
}
