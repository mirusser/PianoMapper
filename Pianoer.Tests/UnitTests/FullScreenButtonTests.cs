using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Pianoer.Web.Components;

namespace Pianoer.Tests.UnitTests;

/// <summary>JavaScript/full-screen.test.mjs presses the button, and Browser/full-screen.mjs does it in the app.</summary>
public sealed class FullScreenButtonTests
{
    [Fact]
    public async Task HandleChanged_EnteredAndLeft_NamesTheButtonAfterWhatAPressDoes()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            FullScreenButton button = null!;
            HtmlRootComponent page = await renderer.RenderComponentAsync<ButtonHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(ButtonHost.Created)] = (Action<FullScreenButton>)(created => button = created) }));
            string enter = page.ToHtmlString();
            AssertIsNamed("Full screen", enter);

            button.HandleChanged(true);
            string leave = page.ToHtmlString();
            AssertIsNamed("Exit full screen", leave);

            button.HandleChanged(false);
            Assert.Equal(enter, page.ToHtmlString());
            Assert.NotEqual(GetIcon(enter), GetIcon(leave));
        });
    }

    private static void AssertIsNamed(string name, string html)
    {
        Assert.Contains("type=\"button\"", html, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"{name}\"", html, StringComparison.Ordinal);
        Assert.Contains($"title=\"{name}\"", html, StringComparison.Ordinal);
    }

    private static string GetIcon(string html) => html[html.IndexOf("<path", StringComparison.Ordinal)..];

    private sealed class ButtonHost : ComponentBase
    {
        [Parameter, EditorRequired]
        public Action<FullScreenButton> Created { get; set; } = null!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<FullScreenButton>(0);
            builder.AddComponentReferenceCapture(1, button => Created((FullScreenButton)button));
            builder.CloseComponent();
        }
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new NotSupportedException("The button is only rendered here.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new NotSupportedException("The button is only rendered here.");
    }
}
