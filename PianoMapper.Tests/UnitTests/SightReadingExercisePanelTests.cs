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

    [Theory]
    [InlineData(ScaleHands.Together, "Both hands")]
    [InlineData(ScaleHands.Divergent, "Both hands, divergent")]
    [InlineData(ScaleHands.Convergent, "Both hands, convergent")]
    public async Task GuidedScales_HandSelect_OffersEachHandAndBothInEachMotion(ScaleHands hands, string expectedSelected)
    {
        string select = GetSelect(await RenderScalesSectionAsync(CreatePresentation() with { ScaleHands = hands }), "Hands");

        Assert.Equal(
            Enum.GetNames<ScaleHands>(),
            Regex.Matches(select, "<option value=\"(\\w+)\"").Select(match => match.Groups[1].Value));
        Assert.Matches($"<option[^>]*selected[^>]*>{expectedSelected}</option>", select);
    }

    [Fact]
    public async Task GuidedScales_OctaveSelect_OffersOneAndTwoOctavesWithTheChosenOneSelected()
    {
        string select = GetSelect(await RenderScalesSectionAsync(CreatePresentation() with { ScaleOctaves = 2 }), "Octaves");

        Assert.Equal(
            [("1", "1 octave"), ("2", "2 octaves")],
            Regex.Matches(select, "<option value=\"(\\d)\"[^>]*>([^<]+)</option>")
                .Select(match => (match.Groups[1].Value, match.Groups[2].Value)));
        Assert.Matches("<option[^>]*selected[^>]*>2 octaves</option>", select);
    }

    [Theory]
    [InlineData(ScaleHands.Together, false)]
    [InlineData(ScaleHands.Right, true)]
    [InlineData(ScaleHands.Left, true)]
    [InlineData(ScaleHands.Divergent, true)]
    [InlineData(ScaleHands.Convergent, true)]
    public async Task GuidedScales_HandsApartSelect_OffersOneAndTwoOctavesAndOnlyForBothHandsInSimilarMotion(
        ScaleHands hands,
        bool isDisabled)
    {
        string select = GetSelect(
            await RenderScalesSectionAsync(CreatePresentation() with { ScaleHands = hands, ScaleOctavesApart = 2 }),
            "Hands apart");

        Assert.Equal(
            [("1", "1 octave"), ("2", "2 octaves")],
            Regex.Matches(select, "<option value=\"(\\d)\"[^>]*>([^<]+)</option>")
                .Select(match => (match.Groups[1].Value, match.Groups[2].Value)));
        Assert.Matches("<option[^>]*selected[^>]*>2 octaves</option>", select);
        Assert.Equal(isDisabled, Regex.IsMatch(select, "<select[^>]*disabled"));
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

    /// <summary>A labelled select of the section, from its label text to the end of its options.</summary>
    private static string GetSelect(string section, string label)
    {
        int start = section.IndexOf($"<span>{label}</span>", StringComparison.Ordinal);
        Assert.InRange(start, 0, int.MaxValue);
        return section[start..section.IndexOf("</select>", start, StringComparison.Ordinal)];
    }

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
        ScaleOctaves = 1,
        ScaleOctavesApart = 1,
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
