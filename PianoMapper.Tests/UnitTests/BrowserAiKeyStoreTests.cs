using Microsoft.JSInterop;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class BrowserAiKeyStoreTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RemoveLegacyKey_Startup_RemovesOnlyTheOldKeyWhenStorageIsAvailable(bool available)
    {
        var runtime = new StorageRuntime { IsStorageAvailable = available };
        runtime.Items["pianomapper-openrouter-key-v1"] = "previous-token";
        runtime.Items["preference"] = "kept";

        BrowserAiKeyStore.RemoveLegacyKey(runtime);

        Assert.Equal(!available, runtime.Items.ContainsKey("pianomapper-openrouter-key-v1"));
        Assert.Equal("kept", runtime.Items["preference"]);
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
}
