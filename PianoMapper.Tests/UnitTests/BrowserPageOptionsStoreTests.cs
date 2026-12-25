using Microsoft.JSInterop;
using PianoMapper.Web.Components;
using PianoMapper.Web.Storage;

namespace PianoMapper.Tests.UnitTests;

public sealed class BrowserPageOptionsStoreTests
{
    [Fact]
    public async Task LoadLocalAsync_AfterSave_RestoresTheOptions()
    {
        var browser = new FakeBrowser();
        await new BrowserPageOptionsStore(browser).SaveLocalAsync(PageOptionsSamples.Changed, new LocalLibrary(browser));

        PageOptions loaded = await new BrowserPageOptionsStore(browser).LoadLocalAsync(new LocalLibrary(browser));

        Assert.Equal(PageOptionsSamples.Changed, loaded);
    }

    /// <summary>The first render cannot wait for the database, so it takes the copy in local storage.</summary>
    [Fact]
    public async Task Load_AfterSave_RestoresTheOptionsWithoutWaiting()
    {
        var browser = new FakeBrowser();
        await new BrowserPageOptionsStore(browser).SaveLocalAsync(PageOptionsSamples.Changed, new LocalLibrary(browser));

        Assert.Equal(PageOptionsSamples.Changed, new BrowserPageOptionsStore(browser).Load());
    }

    [Fact]
    public async Task Load_NothingStored_ReturnsTheNewPageDefaults()
    {
        var browser = new FakeBrowser();
        var store = new BrowserPageOptionsStore(browser);

        Assert.Equal(new PageOptions(), store.Load());
        Assert.Equal(new PageOptions(), await store.LoadLocalAsync(new LocalLibrary(browser)));
    }

    [Fact]
    public async Task LoadLocalAsync_DatabaseUnavailable_ReturnsTheCopyInLocalStorage()
    {
        var browser = new FakeBrowser();
        await new BrowserPageOptionsStore(browser).SaveLocalAsync(PageOptionsSamples.Changed, new LocalLibrary(browser));
        browser.IsDatabaseAvailable = false;

        PageOptions loaded = await new BrowserPageOptionsStore(browser).LoadLocalAsync(new LocalLibrary(browser));

        Assert.Equal(PageOptionsSamples.Changed, loaded);
    }

    [Fact]
    public async Task Store_StorageUnavailable_KeepsTheDefaultsAndDoesNotThrow()
    {
        var browser = new FakeBrowser { IsDatabaseAvailable = false, IsLocalStorageAvailable = false };
        var store = new BrowserPageOptionsStore(browser);

        await store.SaveLocalAsync(PageOptionsSamples.Changed, new LocalLibrary(browser));

        Assert.Equal(new PageOptions(), store.Load());
        Assert.Equal(new PageOptions(), await store.LoadLocalAsync(new LocalLibrary(browser)));
    }

    /// <summary>
    /// The browser with <c>local-library.js</c>, which writes a preference to its database and then copies the options to
    /// local storage. The browser script <c>local-library.mjs</c> tests the real one.
    /// </summary>
    private sealed class FakeBrowser : IJSInProcessRuntime, IJSObjectReference
    {
        private readonly Dictionary<string, string> preferences = [];
        private readonly Dictionary<string, string> localStorage = [];

        internal bool IsDatabaseAvailable { get; set; } = true;

        internal bool IsLocalStorageAvailable { get; init; } = true;

        public TResult Invoke<TResult>(string identifier, params object?[]? args)
        {
            Assert.Equal("localStorage.getItem", identifier);
            return IsLocalStorageAvailable
                ? (TResult)(object?)localStorage.GetValueOrDefault((string)args![0]!)!
                : throw new JSException("SecurityError: The operation is insecure.");
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier != "import" && !IsDatabaseAvailable)
            {
                throw new JSException("A mutation operation was attempted on a database that did not allow mutations.");
            }

            return ValueTask.FromResult((TValue)(identifier switch
            {
                "import" => this,
                "readPreference" => preferences.GetValueOrDefault((string)args![0]!),
                "writePreference" => Write((string)args![0]!, (string)args[1]!),
                _ => throw new InvalidOperationException($"Unexpected call to {identifier}."),
            })!);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private object? Write(string key, string value)
        {
            Assert.Equal("options", key);
            preferences[key] = value;
            localStorage["pianomapper-options-v1"] = value;
            return null;
        }
    }
}
