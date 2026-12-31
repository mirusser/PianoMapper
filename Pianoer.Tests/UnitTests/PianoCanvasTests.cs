using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Pianoer.Practice;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class PianoCanvasTests
{
    private const string KeyboardHeading = "id=\"full-piano-keyboard-heading\"";
    private const string HiddenWaveform = "<details[^>]*id=\"waveform-analysis-panel\"[^>]*\\shidden";
    private const string HiddenSpectrum = "<details[^>]*id=\"spectrum-analysis-panel\"[^>]*\\shidden";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PianoCanvas_ShowsKeyboard_RendersThe88KeyPianoOnlyWhenShown(bool showsKeyboard)
    {
        string html = await RenderCanvasAsync(showsKeyboard: showsKeyboard);

        Assert.Equal(showsKeyboard, html.Contains(KeyboardHeading, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task PianoCanvas_AnalysisPanels_ShowOnlyThePanelsThePageShows(bool showsWaveform, bool showsSpectrum)
    {
        string html = await RenderCanvasAsync(showsWaveform: showsWaveform, showsFrequencySpectrum: showsSpectrum);

        Assert.Equal(!showsWaveform, Regex.IsMatch(html, HiddenWaveform));
        Assert.Equal(!showsSpectrum, Regex.IsMatch(html, HiddenSpectrum));
    }

    /// <summary>
    /// Like the Practice card, each of these folds away from its heading and starts open. The piano also puts its
    /// key navigation and options in its heading, and a sound view its info.
    /// </summary>
    [Theory]
    [InlineData("88-key piano")]
    [InlineData("Waveform")]
    [InlineData("Frequency spectrum")]
    public async Task PianoCanvas_PanelBelowTheStaff_IsACollapsibleCardThatStartsOpenWithHideInItsHeading(string title)
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, showsWaveform: true, showsFrequencySpectrum: true);

        Match card = Assert.Single(
            Regex.Matches(html, "<details([^>]*)>\\s*<summary([^>]*)>(.*?)</summary>", RegexOptions.Singleline),
            match => match.Groups[3].Value.Contains($"{title}</h2>", StringComparison.Ordinal));
        Assert.Contains("control-card settings-card", card.Groups[1].Value, StringComparison.Ordinal);
        Assert.Matches("\\sopen(\\s|=|$)", card.Groups[1].Value);
        Assert.Contains("control-card-heading", card.Groups[2].Value, StringComparison.Ordinal);
        MatchCollection buttons = Regex.Matches(card.Groups[3].Value, "<button([^>]*)>\\s*(.*?)\\s*</button>", RegexOptions.Singleline);
        Match hide = Assert.Single(buttons, button => button.Groups[1].Value.Contains("panel-hide-button", StringComparison.Ordinal));
        Assert.Contains($"aria-label=\"Hide {title}\"", hide.Groups[1].Value, StringComparison.Ordinal);
        Assert.Equal(title == "88-key piano" ? 4 : 2, buttons.Count);
    }

    /// <summary>What the graph shows waits behind the info button, left of Hide, so the card has just the graph and its axis labels.</summary>
    [Theory]
    [InlineData("waveform", "Waveform")]
    [InlineData("spectrum", "Frequency spectrum")]
    public async Task PianoCanvas_SoundPanel_ShowsOnlyTheGraphAndKeepsItsDescriptionBehindTheInfoButton(string id, string title)
    {
        string html = await RenderCanvasAsync(showsWaveform: true, showsFrequencySpectrum: true);

        Match card = Regex.Match(
            html,
            $"<details id=\"{id}-analysis-panel\"[^>]*>\\s*<summary[^>]*>(?<heading>.*?)</summary>(?<body>.*?)</details>",
            RegexOptions.Singleline);
        Assert.StartsWith($"{title}</h2>", card.Groups["heading"].Value[(card.Groups["heading"].Value.IndexOf('>') + 1)..], StringComparison.Ordinal);
        Assert.Equal(
            [$"{title} info", $"Hide {title}"],
            Regex.Matches(card.Groups["heading"].Value, "<button[^>]*aria-label=\"([^\"]*)\"").Select(button => button.Groups[1].Value));
        Assert.Matches($"aria-expanded=\"false\" aria-controls=\"{id}-info\"", card.Groups["heading"].Value);
        Assert.Matches(
            new Regex("^\\s*<canvas[^>]*>[^<]*</canvas>\\s*<div class=\"axis-legend\"[^>]*>(\\s*<span>[^<]*</span>){3}\\s*</div>\\s*$"),
            card.Groups["body"].Value);
    }

    [Fact]
    public async Task PianoCanvas_Rendered_OmitsNotationAndSoundHelp()
    {
        string html = await RenderCanvasAsync();

        Assert.DoesNotContain("Read the notation and sound views", html, StringComparison.Ordinal);
        Assert.DoesNotContain("visualization-help", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, null, "Free play")]
    [InlineData(true, null, "Loaded score")]
    [InlineData(true, PracticeExerciseKind.NoteReading, "Note reading")]
    [InlineData(true, PracticeExerciseKind.Scales, "Scales")]
    [InlineData(true, PracticeExerciseKind.Chords, "Chords")]
    public async Task PianoCanvas_Rendered_KeepsStaffViewClosedBesideTheColorKey(
        bool isScoreView, PracticeExerciseKind? exerciseKind, string context)
    {
        string html = await RenderCanvasAsync(isScoreView: isScoreView, exerciseKind: exerciseKind);

        Assert.Contains($"<span class=\"panel-context\">{context}", html, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"false\" aria-controls=\"grand-staff-view-options\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"grand-staff-view-options\"", html, StringComparison.Ordinal);
        Assert.Contains("Staff view", html, StringComparison.Ordinal);
        Assert.Contains("Color key", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Light mode", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Next exercise in 7 s")]
    [InlineData(true, "Restart in 7 s")]
    public async Task PianoCanvas_CountingDown_SaysWhatStartsByItself(bool autoRestart, string expected)
    {
        string html = await RenderCanvasAsync(isScoreView: true, autoNextSecondsRemaining: 7, autoRestart: autoRestart);

        Assert.Contains($"<span aria-hidden=\"true\">{expected}</span>", html, StringComparison.Ordinal);
    }

    /// <summary>The countdown changes every second, so a screen reader is told once what starts, and not each second.</summary>
    [Theory]
    [InlineData(false, 25, "Next exercise in 25 seconds")]
    [InlineData(true, 10, "Restart in 10 seconds")]
    [InlineData(true, 1, "Restart in 1 second")]
    public async Task PianoCanvas_CountingDown_AnnouncesItOnce(bool autoRestart, int seconds, string expected)
    {
        string first = await RenderCanvasAsync(
            isScoreView: true, autoNextSecondsRemaining: seconds, autoNextSeconds: seconds, autoRestart: autoRestart);
        string later = await RenderCanvasAsync(
            isScoreView: true, autoNextSecondsRemaining: 1, autoNextSeconds: seconds, autoRestart: autoRestart);
        string idle = await RenderCanvasAsync(isScoreView: true, autoRestart: autoRestart);

        Assert.Equal([expected, expected, string.Empty], new[] { first, later, idle }.Select(GetAnnouncement));
        string button = Regex.Match(later, "<button type=\"button\" class=\"score-sheet-pill score-auto-next-countdown\".*?</button>", RegexOptions.Singleline).Value;
        Assert.Equal("Stay here", Regex.Replace(Regex.Replace(button, "<span aria-hidden=\"true\">.*?</span>|<span class=\"[^\"]*\" aria-hidden=\"true\">.*?</span>", string.Empty), "<[^>]+>", string.Empty).Trim());

        static string GetAnnouncement(string html) =>
            Assert.Single(Regex.Matches(html, "class=\"score-auto-next-announcement\" role=\"status\">(?<text>[^<]*)<")).Groups["text"].Value;
    }

    /// <summary>The offer stands where an exercise counts down, in place of the row's status.</summary>
    [Theory]
    [InlineData("Practice measures 3–4", true)]
    [InlineData(null, false)]
    public async Task PianoCanvas_MeasuresWentWrong_OffersToPracticeThem(string? label, bool isOffered)
    {
        string html = await RenderCanvasAsync(
            isScoreView: true, rowStatuses: ("Current", "Look ahead"), practiceMeasuresLabel: label);

        Assert.Equal(
            isOffered ? [label!] : [],
            Regex.Matches(html, "<button type=\"button\" class=\"score-sheet-pill\"[^>]*>(?<text>[^<]*)</button>")
                .Select(button => System.Net.WebUtility.HtmlDecode(button.Groups["text"].Value)));
        Assert.Equal(!isOffered, html.Contains(">Current<", StringComparison.Ordinal));
    }

    /// <summary>Both rows stand on one sheet of paper. Those of a score have a label; free play has nothing to put in one.</summary>
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    public async Task PianoCanvas_Rendered_PutsBothRowsOnOneSheet(bool isScoreView, int expectedLabels)
    {
        string html = await RenderCanvasAsync(isScoreView: isScoreView, rowStatuses: isScoreView ? ("Current", "Look ahead") : null);

        Match sheet = Assert.Single(Regex.Matches(
            html, "<div class=\"score-sheet score-sheet-light\"[^>]*>.*</canvas>.*</canvas>", RegexOptions.Singleline));
        Assert.Equal(expectedLabels, Regex.Count(sheet.Value, "<div class=\"score-row-label"));
    }

    /// <summary>An upright phone's sheet is wider than the screen, and app.css makes it narrower with the staff.</summary>
    [Theory]
    [InlineData(100, "1")]
    [InlineData(75, "0.75")]
    public async Task PianoCanvas_StaffSize_GivesTheSheetItsScale(int staffSize, string expectedScale)
    {
        string html = await RenderCanvasAsync(staffSize: staffSize);

        Assert.Contains($"style=\"--staff-scale: {expectedScale}\"", html, StringComparison.Ordinal);
    }

    /// <summary>The page remembers the choice, so the staff opens with it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PianoCanvas_IsLightMode_PutsTheStaffOnTheChosenPaper(bool isLightMode)
    {
        string html = await RenderCanvasAsync(isLightMode: isLightMode);

        Assert.Equal(isLightMode, html.Contains("score-sheet score-sheet-light", StringComparison.Ordinal));
        Assert.Equal(isLightMode, html.Contains("score-playback-cursor-light", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PianoCanvas_KeyLabels_ShowsTheChosenNoteNamesOnThePiano()
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, keyLabels: KeyLabelMode.CNotes);

        Assert.Equal(8, Regex.Count(html, "class=\"piano-key-label\""));
    }

    [Fact]
    public async Task PianoCanvas_KeyWidth_WidensThePianosKeys()
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, keyWidthPercent: 200);

        Assert.Contains("style=\"--key-width: 2\"", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// The piano's keys stand right under the staff, so both are in view during a run. The page's other panels follow, and
    /// this is the order in the document, which the Tab key and screen readers go by.
    /// </summary>
    [Fact]
    public async Task PianoCanvas_Rendered_HasThePianoRightUnderTheStaffAndThePagesPanelsBeforeTheSoundViews()
    {
        string html = await RenderCanvasAsync(
            showsKeyboard: true, showsWaveform: true, showsFrequencySpectrum: true, panelContent: "<p>The page's panels</p>");

        int[] positions = new[]
        {
            "id=\"piano-view-heading\"", KeyboardHeading, "The page's panels", "id=\"waveform-heading\"", "id=\"spectrum-heading\"",
        }.Select(part => html.IndexOf(part, StringComparison.Ordinal)).ToArray();
        Assert.All(positions, position => Assert.InRange(position, 0, int.MaxValue));
        Assert.Equal(positions.Order(), positions);
    }

    /// <summary>The mark follows the status: during a run the lower row can be the current one.</summary>
    [Theory]
    [InlineData("Current", "Look ahead")]
    [InlineData("Look ahead", "Current")]
    [InlineData("Previous", "Current")]
    public async Task PianoCanvas_ScoreRows_MarkOnlyTheCurrentRowsLabel(string upperStatus, string lowerStatus)
    {
        string html = await RenderCanvasAsync(isScoreView: true, rowStatuses: (upperStatus, lowerStatus));

        Match label = Assert.Single(Regex.Matches(
            html, "<div class=\"score-row-label score-row-label-current\">.*?</div>", RegexOptions.Singleline));
        Assert.Contains("<span class=\"score-row-status\">Current</span>", label.Value, StringComparison.Ordinal);
    }

    /// <summary>Only the numbers are in sight, and bare numbers say nothing to a screen reader, so it is told what they count.</summary>
    [Fact]
    public async Task PianoCanvas_ScoreRows_ShowTheMeasureNumbersAndSpeakTheWord()
    {
        string html = System.Net.WebUtility.HtmlDecode(
            await RenderCanvasAsync(isScoreView: true, rowStatuses: ("Current", "Look ahead")));

        Assert.Equal(
            ["1–5", "6–10"],
            Regex.Matches(html, "<span><span class=\"score-row-label-spoken\">Measures </span>(?<shown>[^<]*)</span>")
                .Select(label => label.Groups["shown"].Value));
        Assert.Contains("aria-label=\"Grand staff for the loaded score, Measures 1–5, Current\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Grand staff for the loaded score, Measures 6–10, Look ahead\"", html, StringComparison.Ordinal);
    }

    /// <summary>The countdown stands where the first row's status was, which would show past its round ends.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(7, false)]
    public async Task PianoCanvas_CountingDown_TakesThePlaceOfTheFirstRowsStatus(int? secondsRemaining, bool showsStatus)
    {
        string html = await RenderCanvasAsync(
            isScoreView: true, autoNextSecondsRemaining: secondsRemaining, rowStatuses: ("Current", "Look ahead"));

        Assert.Equal(showsStatus, html.Contains("<span class=\"score-row-status\">Current</span>", StringComparison.Ordinal));
        Assert.Contains("<span class=\"score-row-status\">Look ahead</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PianoCanvas_Rendered_MarksOnlyTheGrandStaffsHeaderForItsPhoneLayout()
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, showsWaveform: true, showsFrequencySpectrum: true);

        int header = html.IndexOf("class=\"visualization-panel-header grand-staff-header\"", StringComparison.Ordinal);
        Assert.InRange(header, 0, html.IndexOf("Grand staff</h2>", StringComparison.Ordinal));
        Assert.Equal(header, html.LastIndexOf("class=\"visualization-panel-header grand-staff-header\"", StringComparison.Ordinal));
    }

    /// <summary>The page shows no title over the staff's buttons, but screen readers still find and name the panel by it.</summary>
    [Fact]
    public async Task PianoCanvas_Rendered_NamesTheStaffsPanelByItsHeading()
    {
        string html = await RenderCanvasAsync();

        Assert.Contains("aria-labelledby=\"piano-view-heading\"", html, StringComparison.Ordinal);
        Assert.Contains("<h2 id=\"piano-view-heading\">Grand staff</h2>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PianoCanvas_Rendered_LeavesShowingPanelsToThePanelMenu()
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, showsWaveform: true, showsFrequencySpectrum: true);

        Assert.DoesNotContain("Additional views", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show waveform", html, StringComparison.Ordinal);
    }

    /// <summary>A start goes on without the scroll to the staff when the browser cannot load it or has an older script.</summary>
    [Fact]
    public async Task ShowStaffAsync_ScriptFails_DoesNotThrow()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, FailingJsRuntime>()
            .AddSingleton<PianoCanvasScript>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            PianoCanvas? canvas = null;
            await renderer.RenderComponentAsync<CanvasHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(CanvasHost.Captured)] = (Action<PianoCanvas>)(captured => canvas = captured),
            }));

            await canvas!.ShowStaffAsync();
        });
    }

    private static async Task<string> RenderCanvasAsync(
        bool showsKeyboard = false,
        bool showsWaveform = false,
        bool showsFrequencySpectrum = false,
        bool isScoreView = false,
        PracticeExerciseKind? exerciseKind = null,
        int? autoNextSecondsRemaining = null,
        int autoNextSeconds = 10,
        bool autoRestart = false,
        (string Upper, string Lower)? rowStatuses = null,
        string? practiceMeasuresLabel = null,
        string? panelContent = null,
        bool isLightMode = true,
        KeyLabelMode keyLabels = KeyLabelMode.None,
        int staffSize = 100,
        int keyWidthPercent = FullPianoKeyboard.NormalKeyWidthPercent)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .AddSingleton<PianoCanvasScript>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PianoCanvas>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PianoCanvas.ShowsKeyboard)] = showsKeyboard,
                [nameof(PianoCanvas.IsLightMode)] = isLightMode,
                [nameof(PianoCanvas.StaffSize)] = staffSize,
                [nameof(PianoCanvas.KeyLabels)] = keyLabels,
                [nameof(PianoCanvas.KeyWidthPercent)] = keyWidthPercent,
                [nameof(PianoCanvas.ShowsWaveform)] = showsWaveform,
                [nameof(PianoCanvas.ShowsFrequencySpectrum)] = showsFrequencySpectrum,
                [nameof(PianoCanvas.IsScoreView)] = isScoreView,
                [nameof(PianoCanvas.ExerciseKind)] = exerciseKind,
                [nameof(PianoCanvas.AutoNextSecondsRemaining)] = autoNextSecondsRemaining,
                [nameof(PianoCanvas.AutoNextSeconds)] = autoNextSeconds,
                [nameof(PianoCanvas.AutoRestart)] = autoRestart,
                [nameof(PianoCanvas.PracticeMeasuresLabel)] = practiceMeasuresLabel,
                [nameof(PianoCanvas.PrimaryScoreRangeLabel)] = rowStatuses is null ? null : "1–5",
                [nameof(PianoCanvas.SecondaryScoreRangeLabel)] = rowStatuses is null ? null : "6–10",
                [nameof(PianoCanvas.PrimaryScoreRowStatus)] = rowStatuses?.Upper,
                [nameof(PianoCanvas.SecondaryScoreRowStatus)] = rowStatuses?.Lower,
                [nameof(PianoCanvas.PanelContent)] = (RenderFragment)(builder => builder.AddMarkupContent(0, panelContent)),
            }))).ToHtmlString());
    }

    private sealed class CanvasHost : ComponentBase
    {
        [Parameter]
        public Action<PianoCanvas>? Captured { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<PianoCanvas>(0);
            builder.AddComponentReferenceCapture(1, canvas => Captured?.Invoke((PianoCanvas)canvas));
            builder.CloseComponent();
        }
    }

    private sealed class FailingJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new JSException("The script has no such function.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
