using Microsoft.JSInterop;

namespace PianoMapper.Web.Storage;

internal sealed class LocalLibrary(IJSRuntime jsRuntime)
{
    private Task<IJSObjectReference>? module;

    internal async ValueTask<T> InvokeAsync<T>(string function, CancellationToken cancellationToken = default,
        params object?[] arguments)
    {
        IJSObjectReference loadedModule;
        try
        {
            loadedModule = await (module ??= jsRuntime.ImportModuleAsync("./js/local-library.js").AsTask());
        }
        catch
        {
            module = null;
            throw;
        }

        try
        {
            return await loadedModule.InvokeAsync<T>(function, cancellationToken, arguments);
        }
        catch (JSException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }
}
