using Microsoft.JSInterop;
using PianoMapper.Web.Storage;

namespace PianoMapper.Web.Components;

/// <summary>
/// Remembers the page's options in the browser, as <see cref="BrowserPanelVisibilityStore"/> does its panels: in the
/// library's database, with a copy in local storage that the page reads before its first render, so that it never shows
/// the defaults first. A storage failure never throws out of this type: the options then hold for this visit only.
/// </summary>
internal sealed class BrowserPageOptionsStore(IJSRuntime jsRuntime)
{
    private const string PreferenceName = "options";
    private const string StorageKey = "pianomapper-options-v1"; // local-library.js writes the copy.

    internal PageOptions Load()
    {
        if (jsRuntime is not IJSInProcessRuntime inProcessRuntime)
        {
            return new PageOptions();
        }

        try
        {
            return PageOptionsJson.Parse(inProcessRuntime.Invoke<string?>("localStorage.getItem", StorageKey));
        }
        catch (JSException)
        {
            return new PageOptions();
        }
    }

    internal async Task<PageOptions> LoadLocalAsync(LocalLibrary library)
    {
        try
        {
            return PageOptionsJson.Parse(await library.InvokeAsync<string?>("readPreference", default, PreferenceName));
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            return Load();
        }
    }

    internal async Task SaveLocalAsync(PageOptions options, LocalLibrary library)
    {
        try
        {
            await library.InvokeAsync<object?>("writePreference", default, PreferenceName, PageOptionsJson.Serialize(options));
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            // The learner can still use the options for this visit.
        }
    }
}
