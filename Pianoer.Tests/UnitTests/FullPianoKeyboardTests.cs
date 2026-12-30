using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Web.Components;
using Pianoer.Web.Input;
using Pianoer.Web.Pages;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed class FullPianoKeyboardTests
{
    [Fact]
    public async Task Keyboard_NoteLabelOptions_UpdatesLabelsAfterBrowserInitialization()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));
            var keyboard = host!.Keyboard!;
            string html = root.ToHtmlString();
            Assert.Contains("aria-expanded=\"false\"", html, StringComparison.Ordinal);
            string summary = html[html.IndexOf("<summary", StringComparison.Ordinal)..html.IndexOf("</summary>", StringComparison.Ordinal)];
            Assert.Contains("aria-controls=\"piano-key-options\"", summary, StringComparison.Ordinal);
            Assert.Contains("<span>Options</span>", summary, StringComparison.Ordinal);
            Assert.Contains("M3 5h14M3 10h14M3 15h14M7 3v4M13 8v4M9 13v4", summary, StringComparison.Ordinal);
            Assert.Contains("aria-label=\"Hide 88-key piano\"", summary, StringComparison.Ordinal);
            Assert.DoesNotContain("panel-description", html, StringComparison.Ordinal);
            Assert.DoesNotContain("piano-key-label", html, StringComparison.Ordinal);

            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(keyboard, [true])!;
            void Invoke(string method, params object[] args)
            {
                typeof(FullPianoKeyboard).GetMethod(method, flags)!.Invoke(keyboard, args);
                typeof(ComponentBase).GetMethod("StateHasChanged", flags)!.Invoke(keyboard, null);
            }

            Invoke("ToggleKeyOptions");
            Assert.Contains("aria-expanded=\"true\"", root.ToHtmlString(), StringComparison.Ordinal);
            Invoke("SelectKeyLabelsAsync", new ChangeEventArgs { Value = "Names" });
            html = root.ToHtmlString();
            Assert.Equal(88, System.Text.RegularExpressions.Regex.Matches(html, "class=\"piano-key-label\"").Count);
            Assert.Contains(">C#</span>", html, StringComparison.Ordinal);
            Assert.DoesNotContain(">C4</span>", html, StringComparison.Ordinal);

            Invoke("SelectKeyLabelsAsync", new ChangeEventArgs { Value = "NamesWithOctaves" });
            html = root.ToHtmlString();
            Assert.Equal(88, System.Text.RegularExpressions.Regex.Matches(html, "class=\"piano-key-label\"").Count);
            Assert.Contains(">A0</span>", html, StringComparison.Ordinal);
            Assert.Contains(">C#4</span>", html, StringComparison.Ordinal);
            Assert.Contains(">C8</span>", html, StringComparison.Ordinal);

            Invoke("SelectKeyLabelsAsync", new ChangeEventArgs { Value = "CNotes" });
            html = root.ToHtmlString();
            Assert.Equal(8, System.Text.RegularExpressions.Regex.Matches(html, "class=\"piano-key-label\"").Count);
            Assert.Contains(">C1</span>", html, StringComparison.Ordinal);
            Assert.Contains(">C8</span>", html, StringComparison.Ordinal);
            Assert.DoesNotContain(">C#4</span>", html, StringComparison.Ordinal);
            Invoke("ToggleKeyOptions");
            Assert.Contains("aria-expanded=\"false\"", root.ToHtmlString(), StringComparison.Ordinal);
            Assert.Contains(">C4</span>", root.ToHtmlString(), StringComparison.Ordinal);
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(keyboard, [false])!;
            runtime.Module.Calls.Clear();
            await keyboard.UpdateNotesAsync(new HashSet<int> { 60 }, new HashSet<int>());
            Assert.Equal("updateNotes", Assert.Single(runtime.Module.Calls).Name);
            Assert.Contains(">C4</span>", root.ToHtmlString(), StringComparison.Ordinal);
            Invoke("SelectKeyLabelsAsync", new ChangeEventArgs { Value = "None" });
            Assert.DoesNotContain("piano-key-label", root.ToHtmlString(), StringComparison.Ordinal);
        });
    }

    /// <summary>The stylesheet shows one of the two: the heading's, or on a phone the one under the keys.</summary>
    [Fact]
    public async Task Keyboard_Rendered_HasItsRangeAndArrowsInTheHeadingAndOnceMoreUnderTheKeys()
    {
        string html = await RenderKeyboardAsync([]);

        string[] rows = html.Split("<div class=\"piano-key-navigation\">");
        Assert.Equal(3, rows.Length);
        Assert.DoesNotContain("</summary>", rows[0], StringComparison.Ordinal);
        Assert.Contains("data-pitch=\"C8\"", rows[1], StringComparison.Ordinal);
        Assert.All(rows[1..], row => Assert.Matches(
            "^\\s*<span class=\"piano-key-range\">A0–C8</span>\\s*<div class=\"piano-key-arrows\"[^>]*hidden[^>]*>\\s*<button[^>]*aria-label=\"Lower keys\"(?s:.*?)<button[^>]*aria-label=\"Higher keys\"",
            row));
        Assert.DoesNotContain("Sustain", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keyboard_NoteLabelOptionsOpened_OffersTheModesInTheAppsListControl()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(FullPianoKeyboard).GetMethod("ToggleKeyOptions", flags)!.Invoke(host!.Keyboard, null);
            host.Render();

            string html = root.ToHtmlString();
            Assert.DoesNotContain("<select", html, StringComparison.Ordinal);
            Assert.Contains("role=\"group\" aria-label=\"88-key piano options\"", html, StringComparison.Ordinal);
            Assert.Matches("role=\"combobox\"[^>]*aria-label=\"Show note names\"[^>]*>\\s*<span[^>]*>Off</span>", html);
            Assert.Matches("<input type=\"checkbox\"[^>]*>\\s*Highlight next keys\\s*</label>", html);
            Assert.Matches("<label class=\"control-checkbox\">\\s*<input type=\"checkbox\"[^>]*>\\s*Sustain\\s*</label>", html);
            Assert.DoesNotContain("Highlight next keys during exercises", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Keyboard_KeyOptionsOpen_HighlightChoiceChanges_RendersTheSharedCheckbox()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? capturedHost = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => capturedHost = captured),
            }));
            var host = capturedHost!;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(host.Keyboard, [true])!;
            typeof(FullPianoKeyboard).GetMethod("ToggleKeyOptions", flags)!.Invoke(host.Keyboard, null);
            host.ShowNextKeyHints = true;
            host.Render();
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(host.Keyboard, [false])!;
            Assert.Matches("<input type=\"checkbox\" checked[^>]*>\\s*Highlight next keys\\s*</label>", root.ToHtmlString());

            host.ShowNextKeyHints = false;
            host.Render();

            string html = root.ToHtmlString();
            Assert.Matches("<input type=\"checkbox\"[^>]*>\\s*Highlight next keys\\s*</label>", html);
            Assert.DoesNotContain("<input type=\"checkbox\" checked", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Highlight next keys during exercises", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Keyboard_KeyColorsTurnedOn_MarksThePianoAlsoWhileItsOptionsAreClosed()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? capturedHost = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => capturedHost = captured),
            }));
            var host = capturedHost!;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(host.Keyboard, [true])!;
            Assert.DoesNotContain("full-piano-keyboard-colored", root.ToHtmlString(), StringComparison.Ordinal);

            host.ShowKeyColors = true;
            host.Render();
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(host.Keyboard, [false])!;
            Assert.Contains("full-piano-keyboard-colored", root.ToHtmlString(), StringComparison.Ordinal);
            typeof(FullPianoKeyboard).GetMethod("ToggleKeyOptions", flags)!.Invoke(host.Keyboard, null);
            host.Render();
            await (Task)typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync", flags)!.Invoke(host.Keyboard, [false])!;
            Assert.Matches("<input type=\"checkbox\" checked[^>]*>\\s*Color keys by note\\s*</label>", root.ToHtmlString());

            host.ShowKeyColors = false;
            host.Render();

            string html = root.ToHtmlString();
            Assert.DoesNotContain("full-piano-keyboard-colored", html, StringComparison.Ordinal);
            Assert.Matches("<input type=\"checkbox\"[^>]*>\\s*Color keys by note\\s*</label>", html);
            Assert.DoesNotContain("<input type=\"checkbox\" checked", html, StringComparison.Ordinal);
        });
    }

    /// <summary>Like Staff view: the switches first, then the settings with more than two choices.</summary>
    [Fact]
    public async Task Keyboard_OptionsOpened_HasStaffViewsLayoutWithTheSwitchesFirst()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(FullPianoKeyboard).GetMethod("ToggleKeyOptions", flags)!.Invoke(host!.Keyboard, null);
            host.Render();

            string html = root.ToHtmlString();
            Assert.Contains("class=\"controls view-option-controls staff-view-options\"", html, StringComparison.Ordinal);
            int[] positions = new[] { "Highlight next keys", "Color keys by note", "aria-label=\"Key width\"", "aria-label=\"Show note names\"" }
                .Select(option => html.IndexOf(option, StringComparison.Ordinal)).ToArray();
            Assert.All(positions, position => Assert.InRange(position, 0, int.MaxValue));
            Assert.Equal(positions.Order(), positions);
        });
    }

    [Fact]
    public async Task Keyboard_KeyWidthChosen_WidensThePianoAlsoOnceItsOptionsAreClosed()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? capturedHost = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => capturedHost = captured),
            }));
            var host = capturedHost!;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            async Task InvokeAsync(string method, params object[] args)
            {
                if (typeof(FullPianoKeyboard).GetMethod(method, flags)!.Invoke(host.Keyboard, args) is Task task)
                {
                    await task;
                }
                host.Render();
            }

            await InvokeAsync("OnAfterRenderAsync", true);
            await InvokeAsync("ToggleKeyOptions");
            string html = System.Net.WebUtility.HtmlDecode(root.ToHtmlString());
            Assert.Contains("style=\"--key-width: 1\"", html, StringComparison.Ordinal);
            Assert.Matches("<input type=\"radio\"[^>]*value=\"100\" checked[^>]*>\\s*1×", html);

            await InvokeAsync("SelectKeyWidthAsync", new ChangeEventArgs { Value = "250" });
            html = System.Net.WebUtility.HtmlDecode(root.ToHtmlString());
            Assert.Equal(250, host.KeyWidthPercent);
            Assert.Contains("style=\"--key-width: 2.5\"", html, StringComparison.Ordinal);
            Assert.Matches("<input type=\"radio\"[^>]*value=\"250\" checked[^>]*>\\s*2.5×", html);

            await InvokeAsync("SelectKeyWidthAsync", new ChangeEventArgs { Value = "175" });
            Assert.Equal(250, host.KeyWidthPercent);

            await InvokeAsync("ToggleKeyOptions");
            await InvokeAsync("OnAfterRenderAsync", false);
            host.KeyWidthPercent = 150;
            host.Render();
            Assert.Contains("style=\"--key-width: 1.5\"", root.ToHtmlString(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Keyboard_InteractiveNoteChanges_UpdateBrowserWithoutRenderingTheKeyTree()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));
            string initialHtml = root.ToHtmlString();
            var afterRender = typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            await (Task)afterRender.Invoke(host!.Keyboard, [true])!;
            runtime.Module.Calls.Clear();

            await host.Keyboard!.UpdateNotesAsync(new HashSet<int> { 60 }, new HashSet<int> { 61 });
            Assert.Equal(initialHtml, root.ToHtmlString());
            var directUpdate = Assert.Single(runtime.Module.Calls);
            Assert.Equal("updateNotes", directUpdate.Name);
            Assert.Equal([60], Assert.IsType<int[]>(directUpdate.Args[1]));
            Assert.Equal([61], Assert.IsType<int[]>(directUpdate.Args[2]));

            runtime.Module.Calls.Clear();
            await host.Keyboard.PulseNotesAsync([61]);
            var pulse = Assert.Single(runtime.Module.Calls);
            Assert.Equal("pulseNotes", pulse.Name);
            Assert.Equal([61], Assert.IsType<int[]>(pulse.Args[1]));

            runtime.Module.Calls.Clear();
            host.Active.Add(64);
            host.Render();
            Assert.Equal(initialHtml, root.ToHtmlString());
            var parameterUpdate = Assert.Single(runtime.Module.Calls);
            Assert.Equal([64], Assert.IsType<int[]>(parameterUpdate.Args[1]));
        });
    }

    /// <summary>The keys to play next light up on the piano and are in its name for a screen reader, without a note on the card.</summary>
    [Fact]
    public async Task Keyboard_NextKeys_ChangeOnlyTheKeysAndTheirSpokenName()
    {
        string without = await RenderKeyboardAsync([]);
        string with = await RenderKeyboardAsync([60, 64]);

        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(with, "piano-key-next"));
        Assert.Contains("Next to play: C4, E4.", with, StringComparison.Ordinal);
        Assert.Equal(without, with
            .Replace(" piano-key-next", string.Empty, StringComparison.Ordinal)
            .Replace(" Next to play: C4, E4.", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Keyboard_ShownKeys_AreGivenToTheBrowserOncePerRange()
    {
        var runtime = new RecordingJsRuntime();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime>(runtime)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? capturedHost = null;
            await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => capturedHost = captured),
            }));
            KeyboardHost host = capturedHost!;
            // The page can render while the browser's side is still being attached.
            runtime.Module.OnCall = name =>
            {
                if (name == "attach")
                {
                    host.Shown = new PianoKeyRange(48, 55);
                    host.Render();
                }
            };
            var afterRender = typeof(FullPianoKeyboard).GetMethod("OnAfterRenderAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            await (Task)afterRender.Invoke(host.Keyboard, [true])!;
            string[] names = [.. runtime.Module.Calls.Select(call => call.Name)];
            Assert.True(Array.IndexOf(names, "attachView") < Array.IndexOf(names, "showKeys"));
            AssertShown(48, 55, isFreePlay: false);

            // Notes and unrelated renders leave the piano where it is.
            host.Active.Add(60);
            host.Next.Add(62);
            host.Render();
            Assert.DoesNotContain(runtime.Module.Calls, call => call.Name == "showKeys");

            // The next exercise counts, also when its range is the same.
            host.Shown = new PianoKeyRange(48, 55);
            host.Render();
            AssertShown(48, 55, isFreePlay: false);

            host.Shown = PianoKeyRange.MiddleC;
            host.Render();
            AssertShown(60, 60, isFreePlay: true);
        });

        void AssertShown(int lowest, int highest, bool isFreePlay)
        {
            var call = Assert.Single(runtime.Module.Calls, call => call.Name == "showKeys");
            Assert.Equal([lowest, highest, isFreePlay], call.Args[1..]);
            runtime.Module.Calls.Clear();
        }
    }

    [Fact]
    public async Task Keyboard_NoteAndHintChanges_UpdatesHighlightsAfterUnchangedParameters()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));

            host!.Render();
            host.Active.Add(60);
            host.Next.Add(61);
            host.Render();
            string activeHtml = root.ToHtmlString();
            Assert.Contains("piano-key-white piano-key-active\"", activeHtml, StringComparison.Ordinal);
            Assert.Contains("piano-key-black piano-key-next\"", activeHtml, StringComparison.Ordinal);

            host.Active.Clear();
            host.Next.Clear();
            host.Render();
            string releasedHtml = root.ToHtmlString();
            Assert.DoesNotContain("piano-key-active", releasedHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("piano-key-next", releasedHtml, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task UpdateNotesAsync_MidiNoteOnAndOff_UpdatesOnlyTheKeyboardAndTheMatchingPitch()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            KeyboardHost? host = null;
            var root = await renderer.RenderComponentAsync<KeyboardHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(KeyboardHost.Captured)] = (Action<KeyboardHost>)(captured => host = captured),
            }));
            var timeline = new NoteTimeline();
            var noteInput = new BrowserNoteInputState(timeline);
            var input = new BrowserMidiInputState(noteInput);
            var noteOn = new BrowserMidiEvent { NoteId = "midi:test:0:60", MidiNumber = 60, Velocity = 80, IsNoteOn = true };
            var noteOff = new BrowserMidiEvent { NoteId = noteOn.NoteId, MidiNumber = 60, IsNoteOn = false };
            int parentRenders = host!.RenderCount;

            async Task ApplyAsync(BrowserMidiEvent message, int seconds)
            {
                TimeSpan time = TimeSpan.FromSeconds(seconds);
                input.Handle(message, time);
                IReadOnlySet<int> active = Piano.GetActiveKeyboardMidiNumbers(timeline.Snapshot(time), [], time, null);
                await host.Keyboard!.UpdateNotesAsync(active, new HashSet<int> { 61 });
            }

            await ApplyAsync(noteOn, 1);
            string activeHtml = root.ToHtmlString();
            Assert.Matches("class=\"piano-key piano-key-white piano-key-active\"[^>]*data-pitch=\"C4\"", activeHtml);
            Assert.Matches("class=\"piano-key piano-key-black piano-key-next\"[^>]*data-pitch=\"C#4\"", activeHtml);
            Assert.Equal(parentRenders, host.RenderCount);

            noteInput.StartNote("pointer:1", new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1), 80);
            await ApplyAsync(noteOff, 2);
            Assert.Matches("class=\"piano-key piano-key-white piano-key-active\"[^>]*data-pitch=\"C4\"", root.ToHtmlString());

            TimeSpan pointerReleaseTime = TimeSpan.FromSeconds(3);
            noteInput.ReleaseNote("pointer:1", pointerReleaseTime);
            await host.Keyboard!.UpdateNotesAsync(
                Piano.GetActiveKeyboardMidiNumbers(timeline.Snapshot(pointerReleaseTime), [], pointerReleaseTime, null),
                new HashSet<int> { 61 });
            string releasedHtml = root.ToHtmlString();
            Assert.Matches("class=\"piano-key piano-key-white\"[^>]*data-pitch=\"C4\"", releasedHtml);
            Assert.DoesNotContain("piano-key-active", releasedHtml, StringComparison.Ordinal);
            Assert.Equal(parentRenders, host.RenderCount);
        });
    }

    /// <summary>The page remembers the choice, so the piano opens with it, also after it was hidden.</summary>
    [Theory]
    [InlineData(KeyLabelMode.None, 0, "full-piano-keyboard ")]
    [InlineData(KeyLabelMode.CNotes, 8, "full-piano-keyboard ")]
    [InlineData(KeyLabelMode.Names, 88, "full-piano-keyboard full-piano-keyboard-name-labels")]
    [InlineData(KeyLabelMode.NamesWithOctaves, 88, "full-piano-keyboard full-piano-keyboard-octave-labels")]
    public async Task Keyboard_FirstRender_ShowsTheChosenNoteNames(KeyLabelMode labels, int expectedLabels, string expectedClass)
    {
        string html = await RenderKeyboardAsync([], labels);

        Assert.Equal(expectedLabels, System.Text.RegularExpressions.Regex.Count(html, "class=\"piano-key-label\""));
        Assert.Contains($"class=\"{expectedClass}\"", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderKeyboardAsync(HashSet<int> nextMidiNumbers, KeyLabelMode labels = KeyLabelMode.None)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<FullPianoKeyboard>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(FullPianoKeyboard.ActiveMidiNumbers)] = new HashSet<int>(),
                [nameof(FullPianoKeyboard.NextMidiNumbers)] = nextMidiNumbers,
                [nameof(FullPianoKeyboard.KeyLabels)] = labels,
            }))).ToHtmlString());
    }

    private sealed class KeyboardHost : ComponentBase
    {
        [Parameter]
        public Action<KeyboardHost>? Captured { get; set; }

        public HashSet<int> Active { get; } = [];
        public HashSet<int> Next { get; } = [];
        public bool ShowNextKeyHints { get; set; }
        public bool ShowKeyColors { get; set; }
        public int KeyWidthPercent { get; set; } = FullPianoKeyboard.NormalKeyWidthPercent;
        public PianoKeyRange Shown { get; set; } = PianoKeyRange.MiddleC;
        public KeyLabelMode Labels { get; private set; }
        public FullPianoKeyboard? Keyboard { get; private set; }
        public int RenderCount { get; private set; }

        public void Render() => StateHasChanged();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            RenderCount++;
            Captured?.Invoke(this);
            builder.OpenComponent<FullPianoKeyboard>(0);
            builder.AddComponentParameter(1, nameof(FullPianoKeyboard.ActiveMidiNumbers), Active);
            builder.AddComponentParameter(2, nameof(FullPianoKeyboard.NextMidiNumbers), Next);
            builder.AddComponentParameter(3, nameof(FullPianoKeyboard.ShowNextKeyHints), ShowNextKeyHints);
            builder.AddComponentParameter(4, nameof(FullPianoKeyboard.ShownKeys), Shown);
            builder.AddComponentParameter(5, nameof(FullPianoKeyboard.KeyLabels), Labels);
            builder.AddComponentParameter(
                6,
                nameof(FullPianoKeyboard.KeyLabelsChanged),
                EventCallback.Factory.Create<KeyLabelMode>(this, labels => Labels = labels));
            builder.AddComponentParameter(7, nameof(FullPianoKeyboard.ShowKeyColors), ShowKeyColors);
            builder.AddComponentParameter(8, nameof(FullPianoKeyboard.KeyWidthPercent), KeyWidthPercent);
            builder.AddComponentParameter(
                9,
                nameof(FullPianoKeyboard.KeyWidthPercentChanged),
                EventCallback.Factory.Create<int>(this, percent => KeyWidthPercent = percent));
            builder.AddComponentReferenceCapture(10, keyboard => Keyboard = (FullPianoKeyboard)keyboard);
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

    private sealed class RecordingJsRuntime : IJSRuntime
    {
        public RecordingJsModule Module { get; } = new();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            ValueTask.FromResult((TValue)(object)Module);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class RecordingJsModule : IJSObjectReference
    {
        public List<(string Name, object?[] Args)> Calls { get; } = [];
        public Action<string>? OnCall { get; set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Calls.Add((identifier, args ?? []));
            OnCall?.Invoke(identifier);
            return ValueTask.FromResult(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
