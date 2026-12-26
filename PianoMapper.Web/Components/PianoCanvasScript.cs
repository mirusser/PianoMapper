using Microsoft.JSInterop;

namespace PianoMapper.Web.Components;

/// <summary>
/// The script that draws the staff. The app loads it before it first renders the page: a browser that still has to load it then
/// shows the page with an empty staff first.
/// </summary>
internal sealed class PianoCanvasScript(IJSRuntime js)
{
    private IJSObjectReference? module;

    internal async ValueTask<IJSObjectReference> GetAsync() => module ??= await js.ImportModuleAsync("./js/canvas.js");

    /// <summary>Loads the script. When that fails, the app goes on: the canvas asks for it again and logs the failure.</summary>
    internal async Task PreloadAsync()
    {
        try
        {
            await GetAsync();
        }
        catch (JSException)
        {
        }
    }
}
