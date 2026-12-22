using Microsoft.JSInterop;

namespace PianoMapper.Web.Importing;

/// <summary>
/// Remembers the learner's sealed OpenRouter key in browser local storage, never the key itself. Local storage, not the
/// IndexedDB preferences, so backups never carry it. A storage failure never throws out of this type: the key then
/// holds for this visit only.
/// </summary>
internal sealed class BrowserAiKeyStore(IJSRuntime jsRuntime)
{
    internal const string StorageKey = "pianomapper-openrouter-key-v1";

    private const string GetItemFunction = "localStorage.getItem";
    private const string SetItemFunction = "localStorage.setItem";
    private const string RemoveItemFunction = "localStorage.removeItem";

    /// <summary>The remembered sealed key, or null when there is none or storage cannot be read.</summary>
    internal string? Load()
    {
        if (jsRuntime is not IJSInProcessRuntime inProcessRuntime)
        {
            return null;
        }

        try
        {
            string? sealedKey = inProcessRuntime.Invoke<string?>(GetItemFunction, StorageKey);
            return string.IsNullOrWhiteSpace(sealedKey) ? null : sealedKey;
        }
        catch (JSException)
        {
            return null;
        }
    }

    internal void Remember(string sealedKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sealedKey);
        Invoke(SetItemFunction, StorageKey, sealedKey);
    }

    internal void Forget() => Invoke(RemoveItemFunction, StorageKey);

    private void Invoke(string identifier, params object?[] args)
    {
        if (jsRuntime is not IJSInProcessRuntime inProcessRuntime)
        {
            return;
        }

        try
        {
            inProcessRuntime.InvokeVoid(identifier, args);
        }
        catch (JSException)
        {
            // Storage is disabled or full: the key holds for this visit only.
        }
    }
}
