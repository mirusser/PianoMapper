using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class SightReadingExercisePanelTests
{
    private const string ScalesHeadingId = "sight-reading-scales-heading";

    [Fact]
    public async Task GuidedScales_OffersEveryScaleGroupedByTypeWithTheChosenOneSelected()
    {
        string section = await RenderScalesSectionAsync(CreatePresentation() with { SelectedScale = GetScale("D major") });

        Assert.Equal(
            ["Major", "Natural minor", "Harmonic minor"],
            Regex.Matches(section, "<optgroup label=\"([^\"]+)\"").Select(match => match.Groups[1].Value));
        Assert.Equal(ScaleCatalog.Scales.Count, Regex.Count(section, "<option[^>]*Scale\""));
        Assert.Matches("<option[^>]*selected[^>]*>D major \\(2 sharps\\)</option>", section);
    }

    [Fact]
    public async Task GuidedScales_HandSelect_OffersEachHandAndBoth()
    {
        string section = await RenderScalesSectionAsync(CreatePresentation() with { ScaleHands = ScaleHands.Together });

        Assert.Equal(
            Enum.GetNames<ScaleHands>(),
            Regex.Matches(section, "<option value=\"(Right|Left|Together)\"").Select(match => match.Groups[1].Value));
        Assert.Matches("<option[^>]*selected[^>]*>Both hands</option>", section);
    }

    [Theory]
    [InlineData(null, "Start scale")]
    [InlineData("G major", "Next scale: G major")]
    public async Task GuidedScales_Button_NamesTheScaleThatFollowsAFinishedOne(string? nextScale, string expected)
    {
        string section = await RenderScalesSectionAsync(CreatePresentation() with
        {
            NextScale = nextScale is null ? null : GetScale(nextScale),
        });

        Assert.Equal(expected, GetButton(section).Text);
        Assert.False(GetButton(section).IsDisabled);
    }

    [Fact]
    public async Task GuidedScales_RhythmOnly_DisablesTheButtonAndSaysWhy()
    {
        string section = await RenderScalesSectionAsync(CreatePresentation() with { IsScaleAvailable = false });

        Assert.True(GetButton(section).IsDisabled);
        Assert.Contains("pick another mode", section, StringComparison.Ordinal);
    }

    /// <summary>After a scale, "Next exercise" would promise another scale but generate random notes.</summary>
    [Theory]
    [InlineData(null, "Next exercise")]
    [InlineData("G major", "Generate new exercise")]
    public async Task GenerateButton_AfterAFinishedRun_SaysNextOnlyWhenItContinuesTheSameKindOfExercise(
        string? nextScale,
        string expected)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            IsActive = true,
            IsComplete = true,
            NextScale = nextScale is null ? null : GetScale(nextScale),
        });

        Assert.Equal(expected, GetButton(html[html.IndexOf("button-primary", StringComparison.Ordinal)..], "").Text);
    }

    private static Scale GetScale(string name) => ScaleCatalog.Scales.Single(scale => scale.Name == name);

    private static (string Text, bool IsDisabled) GetButton(string html, string start = "<button")
    {
        int buttonIndex = html.IndexOf(start, StringComparison.Ordinal);
        Assert.InRange(buttonIndex, 0, int.MaxValue);
        int textStart = html.IndexOf('>', buttonIndex) + 1;
        return (
            html[textStart..html.IndexOf('<', textStart)].Trim(),
            html[buttonIndex..textStart].Contains("disabled", StringComparison.Ordinal));
    }

    private static async Task<string> RenderScalesSectionAsync(SightReadingExercisePresentation presentation)
    {
        string html = await RenderAsync(presentation);
        int start = html.IndexOf($"id=\"{ScalesHeadingId}\"", StringComparison.Ordinal);
        Assert.InRange(start, 0, int.MaxValue);
        return html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    private static async Task<string> RenderAsync(SightReadingExercisePresentation presentation)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?>
        {
            [nameof(SightReadingExercisePanel.Presentation)] = presentation,
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SightReadingExercisePanel>(
                ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    private static SightReadingExercisePresentation CreatePresentation() => new()
    {
        SelectedStaff = Staff.Treble,
        PresetId = SightReadingPresetId.FiveNote,
        PromptCountOption = 8,
        Motion = SightReadingMotion.Melodic,
        IntervalSteps = SightReadingExerciseOptions.DefaultIntervalSteps,
        IsMotionAvailable = true,
        IsGrandStaff = false,
        IsHandsTogether = false,
        IsHandsTogetherAvailable = false,
        SelectedScale = ScaleCatalog.Scales[0],
        ScaleHands = ScaleHands.Right,
        IsScaleAvailable = true,
        NextScale = null,
        RhythmPreset = SightReadingRhythmPreset.Fixed,
        Mode = NoteReadingMode.PitchAndOrder,
        RunMode = NoteReadingMode.PitchAndOrder,
        TempoPulsesPerMinute = 60,
        IsRhythmPresetLocked = false,
        Pacing = ExercisePacing.WaitForMe,
        RunPacing = ExercisePacing.WaitForMe,
        IsPacingAvailable = false,
        IsPitchSetupIgnored = false,
        RevealNoteNamesWhileActive = false,
        RevealFingeringWhileActive = false,
        RevealKeysWhileActive = false,
        ShowNoteLengths = false,
        ClickWhilePlaying = true,
        CanChangeClickWhilePlaying = true,
        CoachHints = false,
        AutoNext = true,
        AutoNextSecondsRemaining = null,
        ScorePageCount = 0,
        CanShowPreviousMeasures = false,
        CanShowNextMeasures = false,
        IsClickRunning = false,
        ReviewMistakes = null,
        PlayAlongVerdictCounts = null,
        IsActive = false,
        IsComplete = false,
        HasMissedPrompts = false,
        CanDrillWeakNotes = false,
        RecommendedExerciseDescription = "Next: Five notes",
        DrillUnavailableReason = null,
        IsMidiInputConnected = false,
        IsComputerPianoEnabled = false,
        PromptCount = 0,
        CompletedPromptCount = 0,
        FirstTryCorrectCount = 0,
        WrongAttemptCount = 0,
        PitchFirstTryCorrectCount = 0,
        TimingMistakeCount = 0,
        FirstTryAccuracyPercent = 0,
        ElapsedTime = TimeSpan.Zero,
    };
}
