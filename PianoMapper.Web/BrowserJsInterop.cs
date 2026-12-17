using Microsoft.JSInterop;

namespace PianoMapper.Web;

internal static class BrowserJsInterop
{
    internal static async ValueTask<IJSObjectReference> ImportModuleAsync(
        this IJSRuntime runtime,
        string path,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await runtime.InvokeAsync<IJSObjectReference>("import", cancellationToken, path);
        }
        catch (JSException exception)
        {
            throw new JSException($"Could not load browser module '{path}': {exception.Message}", exception);
        }
    }

    internal static ValueTask<T> InvokeModuleAsync<T>(
        this IJSObjectReference module,
        string operation,
        params object?[] arguments) =>
        module.InvokeModuleAsync<T>(operation, CancellationToken.None, arguments);

    internal static async ValueTask<T> InvokeModuleAsync<T>(
        this IJSObjectReference module,
        string operation,
        CancellationToken cancellationToken,
        params object?[] arguments)
    {
        try
        {
            return await module.InvokeAsync<T>(operation, cancellationToken, arguments);
        }
        catch (JSException exception)
        {
            throw DescribeFailure(operation, exception);
        }
    }

    internal static ValueTask InvokeModuleVoidAsync(
        this IJSObjectReference module,
        string operation,
        params object?[] arguments) =>
        module.InvokeModuleVoidAsync(operation, CancellationToken.None, arguments);

    internal static async ValueTask InvokeModuleVoidAsync(
        this IJSObjectReference module,
        string operation,
        CancellationToken cancellationToken,
        params object?[] arguments)
    {
        try
        {
            await module.InvokeVoidAsync(operation, cancellationToken, arguments);
        }
        catch (JSException exception)
        {
            throw DescribeFailure(operation, exception);
        }
    }

    private static JSException DescribeFailure(string operation, JSException exception) =>
        new($"Browser operation '{operation}' failed: {exception.Message}", exception);
}
