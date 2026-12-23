using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class DropdownSelectTests
{
    private static readonly DropdownOption[] Pacings =
    [
        new("WaitForMe", "Wait for me", "waits for the right key"),
        new("PlayAlong", "Play along", "keeps going, grades missed and extra notes"),
        new("Later", "Later"),
    ];

    [Fact]
    public async Task Render_Closed_ShowsOnlyTheChosenLabelOnACollapsedCombobox()
    {
        await RenderAsync("PlayAlong", isDisabled: false, (_, html) =>
        {
            string control = GetControl(html());
            Assert.Contains("role=\"combobox\"", control, StringComparison.Ordinal);
            Assert.Contains("aria-haspopup=\"listbox\"", control, StringComparison.Ordinal);
            Assert.Contains("aria-expanded=\"false\"", control, StringComparison.Ordinal);
            Assert.Contains("aria-label=\"Pacing\"", control, StringComparison.Ordinal);
            Assert.Contains("tabindex=\"0\"", control, StringComparison.Ordinal);
            Assert.DoesNotContain("aria-activedescendant", control, StringComparison.Ordinal);
            Assert.Equal("Play along", GetControlText(html()));
            Assert.DoesNotContain("role=\"option\"", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("keeps going", html(), StringComparison.Ordinal);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Render_Disabled_IsMarkedDisabledAndCannotTakeFocus()
    {
        await RenderAsync("PlayAlong", isDisabled: true, (_, html) =>
        {
            string control = GetControl(html());
            Assert.Contains("aria-disabled=\"true\"", control, StringComparison.Ordinal);
            // No tabindex at all: a disabled native select takes no focus, not even from a click, and a focused list
            // control would keep the computer-keyboard piano keys from playing.
            Assert.DoesNotContain("tabindex", control, StringComparison.Ordinal);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task HandleKeyDownAsync_ArrowDown_ListsEveryOptionWithItsHintAndPointsAtTheChosenOne()
    {
        await RenderAsync("PlayAlong", isDisabled: false, async (host, html) =>
        {
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            host.Render();

            string control = GetControl(html());
            IReadOnlyList<Option> options = GetOptions(html());
            Assert.Contains("aria-expanded=\"true\"", control, StringComparison.Ordinal);
            Assert.Equal(
                [
                    ("Wait for me", "waits for the right key", false),
                    ("Play along", "keeps going, grades missed and extra notes", true),
                    ("Later", null, false),
                ],
                options.Select(option => (option.Label, option.Hint, option.IsSelected)));
            Assert.Equal(options[1].Id, Regex.Match(control, "aria-activedescendant=\"([^\"]+)\"").Groups[1].Value);
            Assert.Contains($"aria-controls=\"{GetListboxId(html())}\"", control, StringComparison.Ordinal);
        });
    }

    /// <summary>The closed control stays one line of text; what an option looks like is for the open list.</summary>
    [Fact]
    public async Task OptionPicture_ListOpen_StandsInEachOptionBesideItsText()
    {
        await RenderAsync("PlayAlong", isDisabled: false, async (host, html) =>
        {
            Assert.DoesNotContain("<svg", html(), StringComparison.Ordinal);

            await host.Dropdown.ToggleAsync();
            host.Render();

            Assert.DoesNotContain("<svg", GetControlHtml(html()), StringComparison.Ordinal);
            IReadOnlyList<Option> options = GetOptions(html());
            Assert.Equal(["Wait for me", "Play along", "Later"], options.Select(option => option.Label));
            Assert.Equal(["WaitForMe", "PlayAlong", "Later"], options.Select(option => option.Picture));
        }, hasPictures: true);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public async Task HandleKeyDownAsync_EnterOrSpaceOnAnotherOption_ReportsItsValueAndCloses(string key)
    {
        await RenderAsync("WaitForMe", isDisabled: false, async (host, html) =>
        {
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = key });
            host.Render();

            Assert.Equal(["PlayAlong"], host.Changes);
            Assert.Contains("aria-expanded=\"false\"", GetControl(html()), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task HandleKeyDownAsync_EnterOnTheChosenOption_ReportsNoChange()
    {
        await RenderAsync("PlayAlong", isDisabled: false, async (host, _) =>
        {
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

            Assert.Empty(host.Changes);
        });
    }

    [Fact]
    public async Task HandleKeyDownAsync_Escape_ClosesWithoutAChange()
    {
        await RenderAsync("WaitForMe", isDisabled: false, async (host, html) =>
        {
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
            host.Render();

            Assert.Empty(host.Changes);
            Assert.Contains("aria-expanded=\"false\"", GetControl(html()), StringComparison.Ordinal);
        });
    }

    /// <summary>Ctrl+L, Ctrl+R and the like belong to the browser, not to the list's type-to-search.</summary>
    [Fact]
    public async Task HandleKeyDownAsync_LetterWithControlKey_LeavesTheListClosed()
    {
        await RenderAsync("WaitForMe", isDisabled: false, async (host, html) =>
        {
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "l", CtrlKey = true });
            host.Render();

            Assert.Contains("aria-expanded=\"false\"", GetControl(html()), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ChooseAsync_ClickedOption_ReportsItsValueAndCloses()
    {
        await RenderAsync("WaitForMe", isDisabled: false, async (host, html) =>
        {
            await host.Dropdown.ToggleAsync();
            await host.Dropdown.ChooseAsync(2);
            host.Render();

            Assert.Equal(["Later"], host.Changes);
            Assert.Contains("aria-expanded=\"false\"", GetControl(html()), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ToggleAsync_Disabled_StaysClosed()
    {
        await RenderAsync("WaitForMe", isDisabled: true, async (host, html) =>
        {
            await host.Dropdown.ToggleAsync();
            await host.Dropdown.HandleKeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
            host.Render();

            Assert.Contains("aria-expanded=\"false\"", GetControl(html()), StringComparison.Ordinal);
        });
    }

    private static async Task RenderAsync(
        string value,
        bool isDisabled,
        Func<DropdownHost, Func<string>, Task> test,
        bool hasPictures = false)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DropdownHost? host = null;
            var root = await renderer.RenderComponentAsync<DropdownHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(DropdownHost.Value)] = value,
                [nameof(DropdownHost.IsDisabled)] = isDisabled,
                [nameof(DropdownHost.HasPictures)] = hasPictures,
                [nameof(DropdownHost.Captured)] = (Action<DropdownHost>)(captured => host = captured),
            }));
            await test(host!, () => WebUtility.HtmlDecode(root.ToHtmlString()));
        });
    }

    private static string GetControl(string html) => Regex.Match(html, "<div[^>]*role=\"combobox\"[^>]*>").Value;

    private static string GetControlHtml(string html) =>
        Regex.Match(html, "role=\"combobox\"[^>]*>(.*?)</div>", RegexOptions.Singleline).Groups[1].Value;

    private static string GetControlText(string html) => Regex.Replace(GetControlHtml(html), "<[^>]+>", string.Empty).Trim();

    private static string GetListboxId(string html) =>
        Regex.Match(Regex.Match(html, "<div[^>]*role=\"listbox\"[^>]*>").Value, "id=\"([^\"]+)\"").Groups[1].Value;

    private static IReadOnlyList<Option> GetOptions(string html) =>
        Regex.Matches(html, "<div([^>]*role=\"option\"[^>]*)>(.*?)</div>", RegexOptions.Singleline)
            .Select(match =>
            {
                string[] lines = Regex.Matches(match.Groups[2].Value, "<span[^>]*>([^<]*)</span>")
                    .Select(line => line.Groups[1].Value.Trim())
                    .ToArray();
                return new Option(
                    Regex.Match(match.Groups[1].Value, "id=\"([^\"]+)\"").Groups[1].Value,
                    lines[0],
                    lines.Length > 1 ? lines[1] : null,
                    match.Groups[1].Value.Contains("aria-selected=\"true\"", StringComparison.Ordinal),
                    Regex.Match(match.Groups[2].Value, "<svg data-of=\"([^\"]+)\"").Groups[1].Value);
            })
            .ToArray();

    private sealed record Option(string Id, string Label, string? Hint, bool IsSelected, string Picture);

    private sealed class DropdownHost : ComponentBase
    {
        [Parameter]
        public string? Value { get; set; }

        [Parameter]
        public bool IsDisabled { get; set; }

        [Parameter]
        public bool HasPictures { get; set; }

        [Parameter]
        public Action<DropdownHost>? Captured { get; set; }

        public List<string?> Changes { get; } = [];

        public DropdownSelect Dropdown { get; private set; } = null!;

        public void Render() => StateHasChanged();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            Captured?.Invoke(this);
            builder.OpenComponent<DropdownSelect>(0);
            builder.AddComponentParameter(1, nameof(DropdownSelect.Label), "Pacing");
            builder.AddComponentParameter(2, nameof(DropdownSelect.Options), Pacings);
            builder.AddComponentParameter(3, nameof(DropdownSelect.Value), Value);
            builder.AddComponentParameter(4, nameof(DropdownSelect.Disabled), IsDisabled);
            builder.AddComponentParameter(
                5,
                nameof(DropdownSelect.OnChange),
                EventCallback.Factory.Create<ChangeEventArgs>(this, args => Changes.Add(args.Value?.ToString())));
            if (HasPictures)
            {
                builder.AddComponentParameter(6, nameof(DropdownSelect.OptionPicture), (RenderFragment<DropdownOption>)(option =>
                    picture => picture.AddMarkupContent(0, $"<svg data-of=\"{option.Value}\"></svg>")));
            }

            builder.AddComponentReferenceCapture(7, dropdown => Dropdown = (DropdownSelect)dropdown);
            builder.CloseComponent();
        }
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
