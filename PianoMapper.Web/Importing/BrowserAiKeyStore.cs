using Microsoft.JSInterop;

namespace PianoMapper.Web.Importing;

/// <summary>Remove the pre-session key on startup, even when the score picker is hidden.</summary>
internal static class BrowserAiKeyStore
{
    internal static void RemoveLegacyKey(IJSRuntime runtime)
    {
        if (runtime is IJSInProcessRuntime browser)
        {
            try
            {
                browser.InvokeVoid("localStorage.removeItem", "pianomapper-openrouter-key-v1");
            }
            catch (JSException)
            {
                // Storage may be disabled. The server also refuses all legacy keys.
            }
        }
    }
}
