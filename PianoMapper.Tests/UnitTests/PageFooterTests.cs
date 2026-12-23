using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PageFooterTests
{
    [Fact]
    public async Task PageFooter_Rendered_IsAFooterWhoseOnlyContentIsTheBackToTopButton()
    {
        string html = await RenderFooterAsync();

        Assert.StartsWith("<footer", html, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*type=\"button\"", html);
        // The page's base address would make a "#" link leave the page's own address.
        Assert.DoesNotContain("<a", html, StringComparison.Ordinal);
        Assert.Equal("Back to top", Regex.Replace(html, "<!--.*?-->|<[^>]*>", string.Empty).Trim());
    }

    [Fact]
    public async Task PageFooter_Staff_IsHiddenFromScreenReaders()
    {
        Assert.Matches("<div class=\"footer-staff\" aria-hidden=\"true\">", await RenderFooterAsync());
    }

    private static async Task<string> RenderFooterAsync()
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<PageFooter>()).ToHtmlString());
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new NotSupportedException("The footer calls the page's script only when its button is used.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new NotSupportedException("The footer calls the page's script only when its button is used.");
    }
}
