using Microsoft.JSInterop;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class BrowserAiKeyStoreTests
{
    private const string SealedKey = "CfDJ8-sealed-key";

    [Fact]
    public void Load_NothingRemembered_ReturnsNothing() =>
        Assert.Null(new BrowserAiKeyStore(new StorageRuntime()).Load());

    [Fact]
    public void Remember_SealedKey_IsThereOnTheNextVisitInLocalStorageOnly()
    {
        var runtime = new StorageRuntime();

        new BrowserAiKeyStore(runtime).Remember(SealedKey);

        Assert.Equal(SealedKey, new BrowserAiKeyStore(runtime).Load());
        Assert.Equal(SealedKey, Assert.Single(runtime.Items).Value);
        Assert.Equal(BrowserAiKeyStore.StorageKey, Assert.Single(runtime.Items).Key);
    }

    [Fact]
    public void Forget_RememberedKey_RemovesIt()
    {
        var runtime = new StorageRuntime();
        var store = new BrowserAiKeyStore(runtime);
        store.Remember(SealedKey);

        store.Forget();

        Assert.Empty(runtime.Items);
        Assert.Null(store.Load());
    }

    [Fact]
    public void Store_StorageUnavailable_NeverThrows()
    {
        var store = new BrowserAiKeyStore(new StorageRuntime { IsStorageAvailable = false });

        store.Remember(SealedKey);
        store.Forget();

        Assert.Null(store.Load());
    }

    [Fact]
    public void Store_RuntimeThatCannotAnswerSynchronously_RemembersNothing()
    {
        var store = new BrowserAiKeyStore(new AsyncOnlyRuntime());

        store.Remember(SealedKey);
        store.Forget();

        Assert.Null(store.Load());
    }

    private sealed class StorageRuntime : IJSInProcessRuntime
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
                case "localStorage.removeItem":
                    Items.Remove(key);
                    return default!;
                default:
                    throw new InvalidOperationException($"Unexpected call to {identifier}.");
            }
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("The store reads and writes storage synchronously.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("The store reads and writes storage synchronously.");
    }

    private sealed class AsyncOnlyRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("The store should not wait on JavaScript.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("The store should not wait on JavaScript.");
    }
}
