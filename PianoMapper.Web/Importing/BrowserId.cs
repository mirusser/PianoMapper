using Microsoft.JSInterop;

namespace PianoMapper.Web.Importing;

/// <summary>
/// A random ID in browser local storage. It says nothing about the learner; the server tells apart browsers that share an
/// internet address with it, so that each has one import at a time.
/// </summary>
internal static class BrowserId
{
    private const string StorageKey = "pianomapper-browser-id-v1";

    /// <summary>Reads the ID, or makes one up. Without storage it is a new one every time, which only loosens the limit.</summary>
    internal static Guid Load(IJSRuntime runtime)
    {
        if (runtime is not IJSInProcessRuntime browser)
        {
            return Guid.NewGuid();
        }

        try
        {
            if (Guid.TryParse(browser.Invoke<string?>("localStorage.getItem", StorageKey), out Guid id))
            {
                return id;
            }

            id = Guid.NewGuid();
            browser.InvokeVoid("localStorage.setItem", StorageKey, id.ToString());
            return id;
        }
        catch (JSException)
        {
            return Guid.NewGuid();
        }
    }
}
