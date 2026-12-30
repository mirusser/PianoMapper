using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class SightReadingExercisePanelTests
{
    private const string ScalesHeadingId = "sight-reading-scales-heading";
    private const string RecommendedLevel = "Five notes · Bass · Pitch only";
    private const string DefaultExercise = "Five notes · Treble · Pitch only · 8 notes · Melodic · Fixed quarter notes";

    private const string PicturePattern = "<div class=\"[^\"]*level-picture\".*?</svg>\\s*</div>\\s*</div>";

    public static TheoryData<SightReadingExercisePresentation, SightReadingExerciseOptions> Setups
    {
        get
        {
            SightReadingExercisePresentation setup = CreatePresentation();
            var fiveNotes = new SightReadingExerciseOptions(
                Staff.Treble,
                SightReadingPresetId.FiveNote,
                setup.PromptCountOption,
                NoteReadingMode.PitchAndOrder);
            return new()
            {
                { setup, fiveNotes },
                { setup with { PresetId = SightReadingPresetId.DMajor }, fiveNotes with { PresetId = SightReadingPresetId.DMajor } },
                { setup with { SelectedStaff = Staff.Bass }, fiveNotes with { Staff = Staff.Bass } },
                { setup with { IsGrandStaff = true }, fiveNotes with { IsGrandStaff = true } },
                {
                    setup with { IsGrandStaff = true, IsHandsTogether = true, IsHandsTogetherAvailable = true },
                    fiveNotes with { IsGrandStaff = true, IsHandsTogether = true }
                },
                // Chords are read on one staff, also with the grand staff ticked.
                {
                    setup with { IsGrandStaff = true, PresetId = SightReadingPresetId.Chords },
                    fiveNotes with { PresetId = SightReadingPresetId.Chords }
                },
                {
                    setup with { Mode = NoteReadingMode.PitchAndRhythm, ChosenRhythmPreset = SightReadingRhythmPreset.Compound },
                    fiveNotes with { Mode = NoteReadingMode.PitchAndRhythm, RhythmPreset = SightReadingRhythmPreset.Compound }
                },
                // The range and the grand staff do not apply to rhythm only.
                {
                    setup with
                    {
                        Mode = NoteReadingMode.RhythmOnly,
                        IsPitchSetupIgnored = true,
                        IsGrandStaff = true,
                        PresetId = SightReadingPresetId.Chords,
                        ChosenRhythmPreset = SightReadingRhythmPreset.ThreeFour,
                    },
                    fiveNotes with { Mode = NoteReadingMode.RhythmOnly, RhythmPreset = SightReadingRhythmPreset.ThreeFour }
                },
            };
        }
    }

    [Fact]
    public async Task Practice_DefaultSelection_OnlyShowsNoteReadingSetup()
    {
        string html = await RenderAsync(CreatePresentation());

        Assert.Contains(">Practice</h2>", html, StringComparison.Ordinal);
        Assert.Equal(
            [$"Start: {DefaultExercise}", $"Start recommended: {RecommendedLevel}", "Drill my weak notes"],
            GetButtonTexts(html[html.IndexOf("id=\"sight-reading-setup-heading\"", StringComparison.Ordinal)..]).Take(3));
        Assert.DoesNotContain($"id=\"{ScalesHeadingId}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"guided-chords-heading\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.Scales, "Scales")]
    [InlineData(PracticeExerciseKind.Chords, "Chords")]
    public async Task Practice_ScalesOrChords_HasTheSameNameOnItsTabAndInItsHeading(PracticeExerciseKind kind, string name)
    {
        string html = await RenderAsync(CreatePresentation() with { SelectedKind = kind });

        Assert.Matches($"name=\"practice-activity\" value=\"{kind}\"[^>]*>\\s*{name}\\s*</label>", html);
        Assert.Matches($"class=\"section-box-kicker\" id=\"[^\"]*-heading\">{name}</span>", html);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, true, false)]
    [InlineData(PracticeExerciseKind.Scales, false, true)]
    [InlineData(PracticeExerciseKind.Chords, false, false)]
    public async Task PracticeFeedback_EveryActivity_OffersTheNextOrTheSameExerciseEachAfterItsOwnSeconds(
        PracticeExerciseKind kind, bool autoNext, bool autoRestart)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = kind,
            AutoNext = autoNext,
            AutoNextSeconds = 3,
            AutoRestart = autoRestart,
            AutoRestartSeconds = 25,
        });

        Assert.Equal(autoNext, IsTicked(html, "Start the next exercise"));
        Assert.Equal(autoRestart, IsTicked(html, "Restart the current exercise"));
        Assert.Equal("3", GetSeconds(html, "Seconds before the next exercise starts"));
        Assert.Equal("25", GetSeconds(html, "Seconds before the current exercise restarts"));

        static bool IsTicked(string html, string label) =>
            Assert.Single(Regex.Matches(html, $"<input type=\"checkbox\"(?<ticked> checked)?[^>]*>\\s*{label}\\s*</label>")).Groups["ticked"].Success;

        // Whole positive numbers only, and also open while the option is off.
        static string GetSeconds(string html, string label)
        {
            string field = Assert.Single(Regex.Matches(html, $"<input type=\"number\"[^>]*aria-label=\"{label}\"[^>]*>")).Value;
            Assert.All(
                ["data-positive-integer", "inputmode=\"numeric\"", "min=\"1\"", "max=\"600\"", "step=\"1\""],
                attribute => Assert.Contains(attribute, field, StringComparison.Ordinal));
            Assert.DoesNotContain("disabled", field, StringComparison.Ordinal);
            return Regex.Match(field, "value=\"([^\"]*)\"").Groups[1].Value;
        }
    }

    /// <summary>Without a count-in, "count-in only" is the same as off.</summary>
    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.RhythmOnly, ExercisePacing.PlayAlong, ExerciseMetronome.On, "[On] Count-in only Off")]
    [InlineData(PracticeExerciseKind.Scales, NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong, ExerciseMetronome.CountInOnly, "On [Count-in only] Off")]
    [InlineData(PracticeExerciseKind.Chords, NoteReadingMode.PitchHoldAndRhythm, ExercisePacing.PlayAlong, ExerciseMetronome.Off, "On Count-in only [Off]")]
    [InlineData(PracticeExerciseKind.Scales, NoteReadingMode.PitchAndHold, ExercisePacing.WaitForMe, ExerciseMetronome.On, "[On] Off")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchHoldAndRhythm, ExercisePacing.WaitForMe, ExerciseMetronome.CountInOnly, "On [Off]")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndHold, ExercisePacing.WaitForMe, ExerciseMetronome.Off, "On [Off]")]
    public async Task Metronome_TimedModes_OffersTheChoicesThatDiffer(
        PracticeExerciseKind kind, NoteReadingMode mode, ExercisePacing pacing, ExerciseMetronome choice, string expected)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = kind,
            Mode = mode,
            Pacing = pacing,
            Metronome = choice,
        });

        IReadOnlyList<Radio> choices = GetRadios(html, "Metronome");

        Assert.Equal(expected, string.Join(' ', choices.Select(radio => radio.IsChecked ? $"[{radio.Text}]" : radio.Text)));
        Assert.All(choices, radio => Assert.False(radio.IsDisabled));
    }

    [Fact]
    public async Task Metronome_PitchOnly_IsLeftOut()
    {
        string html = await RenderAsync(CreatePresentation());

        Assert.DoesNotContain("aria-label=\"Metronome\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Metronome_TurnedOffInStaffView_IsDisabledWithTheReason()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            Mode = NoteReadingMode.PitchAndHold,
            IsMetronomeTurnedOff = true,
        });

        Assert.All(GetRadios(html, "Metronome"), radio => Assert.True(radio.IsDisabled));
        Assert.Matches("<p class=\"control-note\"[^>]*>Metronome is off in Staff view.</p>", html);
    }

    /// <summary>The progress line changes with every key, so a screen reader is told the result alone.</summary>
    [Theory]
    [InlineData(ExercisePacing.WaitForMe, true, "Progress: 1 of 4 chords")]
    [InlineData(ExercisePacing.WaitForMe, false, "Progress: 1 of 4 notes")]
    [InlineData(ExercisePacing.PlayAlong, true, "Progress: 1 of 4 entrances have passed.")]
    public async Task Progress_RunningAndComplete_AnnouncesOnlyTheResult(
        ExercisePacing pacing, bool isCountedInChords, string expectedProgress)
    {
        SightReadingExercisePresentation running = CreatePresentation() with
        {
            SelectedKind = PracticeExerciseKind.Chords,
            RunKind = PracticeExerciseKind.Chords,
            IsCountedInChords = isCountedInChords,
            RunPacing = pacing,
            PromptCount = 4,
            CompletedPromptCount = 1,
        };
        string progress = await RenderAsync(running);
        string complete = await RenderAsync(running with { CompletedPromptCount = 4, FirstTryCorrectCount = 3, IsComplete = true });

        Assert.Contains(expectedProgress, progress, StringComparison.Ordinal);
        Assert.Equal(string.Empty, GetAnnouncement(progress));
        Assert.StartsWith("Complete: 3 of 4 first-try correct", GetAnnouncement(complete), StringComparison.Ordinal);

        static string GetAnnouncement(string html) => Assert.Single(Regex.Matches(
            html, "class=\"exercise-progress-summary\">\\s*<span role=\"status\">(?<text>.*?)</span>", RegexOptions.Singleline))
            .Groups["text"].Value.Trim();
    }

    /// <summary>The drill chooses the settings it needs, so its button never points at the range that is chosen now.</summary>
    [Fact]
    public async Task DrillMyWeakNotes_EnabledAndDisabled_SaysWhatItDoesOrWhyItCannot()
    {
        const string reason = "No weak notes yet. Play a few more exercises first.";
        string enabled = await RenderAsync(CreatePresentation() with { CanDrillWeakNotes = true });
        string disabled = await RenderAsync(CreatePresentation() with { DrillUnavailableReason = reason });

        Assert.Matches("<button type=\"button\" title=\"Practice the notes you miss most\">\\s*Drill my weak notes", enabled);
        Assert.DoesNotContain("Drill my weak notes:", enabled, StringComparison.Ordinal);
        Assert.Matches($"<button type=\"button\" disabled title=\"{reason}\">\\s*Drill my weak notes", disabled);
        Assert.Contains($"Drill my weak notes: {reason}</p>", disabled, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GuidedChords_Selected_ShowsTheStarterProgression()
    {
        string section = await RenderChordsSectionAsync(ChordExerciseOptions.Default);

        Assert.Equal(("Major cadence", false), GetListControl(section, "Chord pattern"));
        Assert.Contains("C major → F major → G major → C major", section, StringComparison.Ordinal);
        Assert.Equal(("Start chords", false), GetButton(section, "<button type=\"button\" class=\"button-primary\""));
        Assert.DoesNotContain("type=\"checkbox\"", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GuidedChords_Inversions_ShowsEachChordWithItsLowestNote()
    {
        string section = await RenderChordsSectionAsync(
            ChordExerciseOptions.Default with { Pattern = ChordExercisePattern.MajorInversions });

        Assert.Equal(("Major inversions", false), GetListControl(section, "Chord pattern"));
        Assert.Contains("C → C/E → C/G → C/E → C", section, StringComparison.Ordinal);
    }

    /// <summary>The list is written by hand, so a new pattern could be left out of it.</summary>
    [Fact]
    public void GuidedChords_Patterns_ListsEachOnce() => Assert.Equal(
        Enum.GetNames<ChordExercisePattern>().Order(),
        GuidedChordExercisePanel.PatternOptions.Select(option => option.Value).Order());

    [Fact]
    public async Task GuidedChords_BothHands_ShowsBothHands()
    {
        string section = await RenderChordsSectionAsync(ChordExerciseOptions.Default with { Hands = ChordExerciseHands.Both });

        Assert.Equal(("Both hands", false), GetSelectedSegment(section, "Hands"));
    }

    [Theory]
    [InlineData(false, "Chords", "Start chords")]
    [InlineData(true, "Arpeggios", "Start arpeggios")]
    public async Task GuidedChords_PlayAs_OffersChordsAndArpeggiosAndStartsTheChosenOne(
        bool isArpeggio, string expected, string expectedStart)
    {
        string section = await RenderChordsSectionAsync(ChordExerciseOptions.Default with { IsArpeggio = isArpeggio });

        Assert.Equal(["Chords", "Arpeggios"], GetRadios(section, "Play as").Select(radio => radio.Text));
        Assert.Equal((expected, false), GetSelectedSegment(section, "Play as"));
        Assert.Equal((expectedStart, false), GetButton(section, "<button type=\"button\" class=\"button-primary\""));
        Assert.Contains("C major → F major → G major → C major", section, StringComparison.Ordinal);
    }

    /// <summary>How to play the chords is in the user guide.</summary>
    [Theory]
    [InlineData(ChordExerciseHands.Right)]
    [InlineData(ChordExerciseHands.Both)]
    public async Task GuidedChords_AnyHands_EndsWithItsStartButton(ChordExerciseHands hands)
    {
        string section = await RenderChordsSectionAsync(ChordExerciseOptions.Default with { Hands = hands });

        Assert.Equal(
            "Start chords",
            GetButtonText(section[section.IndexOf("<button type=\"button\" class=\"button-primary\"", StringComparison.Ordinal)..]));
    }

    [Theory]
    [InlineData("D major", "Major")]
    [InlineData("F♯ harmonic minor", "HarmonicMinor")]
    public async Task GuidedScales_ScaleType_OffersEachTypeWithTheChosenScalesTypeChecked(string scale, string expectedChecked)
    {
        IReadOnlyList<Radio> radios = GetRadios(
            await RenderScalesSectionAsync(CreatePresentation() with { SelectedScale = GetScale(scale) }),
            "Scale");

        Assert.Equal(
            [("Major", "Major"), ("NaturalMinor", "Natural minor"), ("HarmonicMinor", "Harmonic minor"), ("MelodicMinor", "Melodic minor")],
            radios.Select(radio => (radio.Value, radio.Text)));
        Assert.Equal(expectedChecked, Assert.Single(radios, radio => radio.IsChecked).Value);
    }

    [Theory]
    [InlineData("D major", "D 2♯")]
    [InlineData("C major", "C none")]
    [InlineData("E♭ natural minor", "E♭ 6♭")]
    public async Task GuidedScales_Key_OffersTheTwelveKeysOfTheTypeInCircleOfFifthsOrderWithTheirKeySignatures(
        string scale,
        string expectedCheckedText)
    {
        Scale selected = GetScale(scale);
        IReadOnlyList<Radio> radios = GetRadios(
            await RenderScalesSectionAsync(CreatePresentation() with { SelectedScale = selected }),
            "Key");

        Assert.Equal(
            ScaleCatalog.Scales.Where(candidate => candidate.Type == selected.Type).Select(candidate => candidate.Id),
            radios.Select(radio => radio.Value));
        Radio checkedRadio = Assert.Single(radios, radio => radio.IsChecked);
        Assert.Equal((selected.Id, expectedCheckedText), (checkedRadio.Value, checkedRadio.Text));
    }

    [Theory]
    [InlineData(ScaleHands.Together, "Both hands")]
    [InlineData(ScaleHands.Divergent, "Both hands, divergent")]
    [InlineData(ScaleHands.Convergent, "Both hands, convergent")]
    public async Task GuidedScales_Hands_OffersEachHandAndBothInEachMotion(ScaleHands hands, string expectedChecked)
    {
        IReadOnlyList<Radio> radios = GetRadios(
            await RenderScalesSectionAsync(CreatePresentation() with { ScaleHands = hands }),
            "Hands");

        Assert.Equal(Enum.GetNames<ScaleHands>(), radios.Select(radio => radio.Value));
        Assert.Equal(expectedChecked, Assert.Single(radios, radio => radio.IsChecked).Text);
    }

    [Fact]
    public async Task GuidedScales_Octaves_OffersOneAndTwoOctavesWithTheChosenOneChecked()
    {
        IReadOnlyList<Radio> radios = GetRadios(
            await RenderScalesSectionAsync(CreatePresentation() with { ScaleOctaves = 2 }),
            "Octaves");

        Assert.Equal([("1", "1 octave"), ("2", "2 octaves")], radios.Select(radio => (radio.Value, radio.Text)));
        Assert.Equal("2", Assert.Single(radios, radio => radio.IsChecked).Value);
    }

    [Theory]
    [InlineData(ScaleHands.Together, false)]
    [InlineData(ScaleHands.Right, true)]
    [InlineData(ScaleHands.Left, true)]
    [InlineData(ScaleHands.Divergent, true)]
    [InlineData(ScaleHands.Convergent, true)]
    public async Task GuidedScales_HandsApart_OffersOneAndTwoOctavesAndOnlyForBothHandsInSimilarMotion(
        ScaleHands hands,
        bool isDisabled)
    {
        IReadOnlyList<Radio> radios = GetRadios(
            await RenderScalesSectionAsync(CreatePresentation() with { ScaleHands = hands, ScaleOctavesApart = 2 }),
            "Hands apart");

        Assert.Equal([("1", "1 octave"), ("2", "2 octaves")], radios.Select(radio => (radio.Value, radio.Text)));
        Assert.Equal("2", Assert.Single(radios, radio => radio.IsChecked).Value);
        Assert.All(radios, radio => Assert.Equal(isDisabled, radio.IsDisabled));
    }

    /// <summary>A switch of type changes the tonic too (C major becomes A minor), so the box names the whole choice.</summary>
    [Theory]
    [InlineData("B natural minor", ScaleHands.Right, 1, "Selected: B natural minor, right hand, 1 octave")]
    [InlineData("F♯ major", ScaleHands.Divergent, 2, "Selected: F♯ major, both hands, divergent, 2 octaves")]
    public async Task GuidedScales_Summary_NamesTheChosenScaleHandsAndOctaves(
        string scale,
        ScaleHands hands,
        int octaves,
        string expected)
    {
        string section = await RenderScalesSectionAsync(CreatePresentation() with
        {
            SelectedScale = GetScale(scale),
            ScaleHands = hands,
            ScaleOctaves = octaves,
        });

        Match summary = Regex.Match(section, "<p class=\"scale-summary\">(.*?)</p>", RegexOptions.Singleline);
        Assert.True(summary.Success);
        Assert.Equal(expected, Regex.Replace(Regex.Replace(summary.Groups[1].Value, "<[^>]+>", string.Empty), "\\s+", " ").Trim());
    }

    [Fact]
    public async Task GuidedScales_Rendered_HasNoSelectLists()
    {
        string section = await RenderScalesSectionAsync(CreatePresentation());

        Assert.DoesNotContain("<select", section, StringComparison.Ordinal);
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

    [Theory]
    [InlineData(PracticeExerciseKind.Scales, "Start scale", "Start chords")]
    [InlineData(PracticeExerciseKind.Chords, "Start chords", "Start scale")]
    public async Task Practice_GuidedSelection_ShowsOnlyItsOwnSetupAndStart(
        PracticeExerciseKind kind, string start, string otherStart)
    {
        string html = await RenderAsync(CreatePresentation() with { SelectedKind = kind, IsPitchSetupIgnored = true });

        Assert.Contains(start, html, StringComparison.Ordinal);
        Assert.DoesNotContain(otherStart, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Start recommended:", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Rhythm\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoteReadingStart_ChangedSetup_NamesTheSelectedExercise()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedStaff = Staff.Bass,
            PresetId = SightReadingPresetId.OneOctave,
            PromptCountOption = 16,
            Motion = SightReadingMotion.Intervallic,
            IntervalSteps = 2,
            Mode = NoteReadingMode.PitchAndRhythm,
            RhythmPreset = SightReadingRhythmPreset.Basic,
            IsPacingAvailable = true,
            Pacing = ExercisePacing.PlayAlong,
            TempoPulsesPerMinute = 90,
        });

        string setup = html[html.IndexOf("id=\"sight-reading-setup-heading\"", StringComparison.Ordinal)..];
        (string text, bool isDisabled) = GetButton(setup, "<button class=\"button-primary\"");
        Assert.Equal("Start: One octave · Bass · Pitch + rhythm · 16 notes · Same interval (Thirds) · Basic 4/4 · Play along · ♩ = 90", text);
        Assert.False(isDisabled);
        Assert.Equal($"Start recommended: {RecommendedLevel}", GetButtonTexts(setup)[1]);
    }

    [Fact]
    public async Task NoteReadingStart_RhythmOnly_IgnoresPitchSetupInItsLabel()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            IsPitchSetupIgnored = true,
            IsGrandStaff = true,
            IsMotionAvailable = false,
            Mode = NoteReadingMode.RhythmOnly,
            IsPacingAvailable = true,
        });

        string setup = html[html.IndexOf("id=\"sight-reading-setup-heading\"", StringComparison.Ordinal)..];
        Assert.Equal("Start: Treble · Rhythm only · 8 notes · Fixed quarter notes · Wait for me · ♩ = 60", GetButtonTexts(setup)[0]);
    }

    [Fact]
    public async Task NoteReadingStart_GrandStaffWithBothHands_NamesTheHands()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            IsGrandStaff = true,
            IsHandsTogether = true,
            IsHandsTogetherAvailable = true,
            IsRhythmPresetLocked = true,
        });

        string setup = html[html.IndexOf("id=\"sight-reading-setup-heading\"", StringComparison.Ordinal)..];
        Assert.Equal("Start: Five notes · Grand staff · Hands together · Pitch only · 8 notes · Melodic · Fixed quarter notes", GetButtonTexts(setup)[0]);
    }

    [Theory]
    [InlineData($"Next: {RecommendedLevel}", false)]
    [InlineData($"Next: {RecommendedLevel} · 80% over your last 2 sessions", true)]
    public async Task RecommendationNote_IsShownOnlyWhenItSaysMoreThanTheStartButton(string description, bool isShown)
    {
        string html = await RenderAsync(CreatePresentation() with { RecommendedExerciseDescription = description });

        Assert.Equal(isShown, html.Contains($"<p class=\"control-note\">{description}</p>", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, $"Restart: {DefaultExercise}")]
    [InlineData(PracticeExerciseKind.Scales, "Restart scale")]
    [InlineData(PracticeExerciseKind.Chords, "Restart chords")]
    public async Task StartButton_RunOfItsKindWithNotesPlayed_ReadsRestart(PracticeExerciseKind kind, string expected)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = kind,
            RunKind = kind,
            HasProgressToLose = true,
            IsPitchSetupIgnored = kind != PracticeExerciseKind.NoteReading,
        });

        string setup = html[html.IndexOf("class=\"section-pair practice-setup\"", StringComparison.Ordinal)..];
        Assert.Equal(expected, WebUtility.HtmlDecode(GetButton(setup, "class=\"button-primary\"").Text));
    }

    [Fact]
    public async Task StartButton_RunOfAnotherKindWithNotesPlayed_KeepsItsStartLabel()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = PracticeExerciseKind.Scales,
            RunKind = PracticeExerciseKind.NoteReading,
            HasProgressToLose = true,
            IsPitchSetupIgnored = true,
        });

        string setup = html[html.IndexOf("class=\"section-pair practice-setup\"", StringComparison.Ordinal)..];
        Assert.Equal("Start scale", GetButton(setup, "class=\"button-primary\"").Text);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, "Next")]
    [InlineData(PracticeExerciseKind.Scales, "Start")]
    public async Task StartButton_AfterAFinishedRun_SaysNextOnlyForNoteReading(
        PracticeExerciseKind runKind, string expected)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            RunKind = runKind,
            IsComplete = true,
            NextScale = runKind == PracticeExerciseKind.Scales ? GetScale("G major") : null,
        });

        string setup = html[html.IndexOf("id=\"sight-reading-setup-heading\"", StringComparison.Ordinal)..];
        Assert.Equal($"{expected}: {DefaultExercise}", GetButtonTexts(setup)[0]);
        Assert.Equal($"Start recommended: {RecommendedLevel}", GetButtonTexts(setup)[1]);
        if (runKind == PracticeExerciseKind.Scales)
        {
            Assert.Contains("Next scale: G major", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Panel_Rendered_HasNoNativeSelectLists()
    {
        string html = await RenderAsync(CreatePresentation() with { Motion = SightReadingMotion.Intervallic });

        Assert.DoesNotContain("<select", html, StringComparison.Ordinal);
    }

    /// <summary>The closed lists show the short name only; a hint such as "self-paced" is for the open list.</summary>
    [Theory]
    [InlineData("Range", "Five notes")]
    [InlineData("Interval", "Thirds")]
    [InlineData("Length", "16 notes")]
    [InlineData("Mode", "Pitch + rhythm")]
    [InlineData("Rhythm", "3/4 time")]
    public async Task ListControl_Closed_ShowsTheChosenOptionsShortLabel(string label, string expected)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedStaff = Staff.Bass,
            Motion = SightReadingMotion.Intervallic,
            IntervalSteps = 2,
            PromptCountOption = 16,
            Mode = NoteReadingMode.PitchAndRhythm,
            Pacing = ExercisePacing.PlayAlong,
            IsPacingAvailable = true,
            RhythmPreset = SightReadingRhythmPreset.ThreeFour,
        });

        Assert.Equal(expected, GetListControl(html, label).Text);
    }

    [Theory]
    [InlineData(false, false, "Bass", false)]
    [InlineData(true, false, "Both", false)]
    [InlineData(true, true, "Bass", true)]
    public async Task StaffPicker_OffersBothStavesAndKeepsTheSingleStaffForRhythmOnly(
        bool grandStaff, bool rhythmOnly, string selected, bool bothDisabled)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedStaff = Staff.Bass,
            IsGrandStaff = grandStaff,
            IsPitchSetupIgnored = rhythmOnly,
        });

        IReadOnlyList<Radio> choices = GetRadios(html, "Staff");
        Assert.Equal(["Treble", "Bass", "Both"], choices.Select(choice => choice.Text));
        Assert.Equal(selected, Assert.Single(choices, choice => choice.IsChecked).Text);
        Assert.Equal(bothDisabled, choices.Single(choice => choice.Text == "Both").IsDisabled);
        Assert.DoesNotContain("Grand staff (both hands)</label>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SegmentedControls_ShowTheChosenPatternAndPacing()
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            Motion = SightReadingMotion.Intervallic,
            Pacing = ExercisePacing.PlayAlong,
            IsPacingAvailable = true,
        });

        Assert.Equal(("Same interval", false), GetSelectedSegment(html, "Pattern"));
        Assert.Equal(("Play along", false), GetSelectedSegment(html, "Pacing"));
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndOrder, ExercisePacing.WaitForMe, false, "Choose a mode with rhythm to use Play along.")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndHold, ExercisePacing.WaitForMe, false, "Choose a mode with rhythm to use Play along.")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.RhythmOnly, ExercisePacing.WaitForMe, false, "")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndRhythm, ExercisePacing.WaitForMe, false, "")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchHoldAndRhythm, ExercisePacing.PlayAlong, false, "")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong, true, "To change rhythm, use one staff and a range other than Chords.")]
    [InlineData(PracticeExerciseKind.NoteReading, NoteReadingMode.PitchAndOrder, ExercisePacing.WaitForMe, true, "Choose a mode with rhythm to use Play along. To change rhythm, use one staff and a range other than Chords.")]
    [InlineData(PracticeExerciseKind.Scales, NoteReadingMode.PitchAndOrder, ExercisePacing.WaitForMe, true, "Choose a mode with rhythm to use Play along.")]
    [InlineData(PracticeExerciseKind.Scales, NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong, true, "")]
    [InlineData(PracticeExerciseKind.Chords, NoteReadingMode.PitchAndHold, ExercisePacing.WaitForMe, true, "Choose a mode with rhythm to use Play along.")]
    [InlineData(PracticeExerciseKind.Chords, NoteReadingMode.PitchHoldAndRhythm, ExercisePacing.WaitForMe, true, "")]
    public async Task ModeSection_SelectedSettings_ExplainsOnlyDisabledControls(
        PracticeExerciseKind kind, NoteReadingMode mode, ExercisePacing pacing, bool rhythmLocked, string expected)
    {
        var timing = new PracticeTimingOptions(mode, pacing, null);
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = kind,
            Mode = mode,
            Pacing = timing.EffectivePacing,
            IsPacingAvailable = timing.IsOnsetGraded,
            IsRhythmPresetLocked = rhythmLocked,
        });

        int start = html.IndexOf("id=\"sight-reading-mode-heading\"", StringComparison.Ordinal);
        string section = html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
        MatchCollection notes = Regex.Matches(section, "<p class=\"control-note\"[^>]*>(.*?)</p>", RegexOptions.Singleline);

        Assert.Equal(expected, string.Join(" ", notes.Select(note => GetButtonText(note.Groups[1].Value))));
        if (expected.Length == 0)
        {
            Assert.Empty(notes);
        }
    }

    /// <summary>Above Start stands the picture of what it starts, whichever setting it follows from.</summary>
    [Theory]
    [MemberData(nameof(Setups))]
    public async Task Picture_StandsAboveStart_AndShowsTheExerciseItStarts(
        SightReadingExercisePresentation changes,
        SightReadingExerciseOptions expected)
    {
        string html = await RenderAsync(changes);

        Match picture = Assert.Single(Regex.Matches(html, PicturePattern, RegexOptions.Singleline));
        Assert.Equal(await RenderPictureAsync(expected), picture.Value);
        int start = html.IndexOf("class=\"button-primary\"", StringComparison.Ordinal);
        Assert.InRange(picture.Index, html.LastIndexOf("type=\"checkbox\"", start, StringComparison.Ordinal), start);
    }

    /// <summary>
    /// Also from chords, which lock the rhythm and hands-together setting: the other ranges use the learner's choices.
    /// </summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder, SightReadingPresetId.FiveNote, false, false)]
    [InlineData(NoteReadingMode.PitchAndRhythm, SightReadingPresetId.Chords, false, false)]
    [InlineData(NoteReadingMode.PitchAndRhythm, SightReadingPresetId.Chords, true, true)]
    public async Task RangeList_Open_ShowsForEachRangeThePictureThatStandsAboveStartOnceItIsChosen(
        NoteReadingMode mode, SightReadingPresetId chosen, bool grandStaff, bool handsTogether)
    {
        SightReadingExercisePresentation Choose(SightReadingPresetId range) => CreatePresentation() with
        {
            PresetId = range,
            Mode = mode,
            IsGrandStaff = grandStaff,
            IsHandsTogether = grandStaff && handsTogether && range != SightReadingPresetId.Chords,
            ChosenHandsTogether = handsTogether,
            ChosenRhythmPreset = SightReadingRhythmPreset.Basic,
            RhythmPreset = grandStaff || range == SightReadingPresetId.Chords ? SightReadingRhythmPreset.Fixed : SightReadingRhythmPreset.Basic,
        };

        string html = await RenderAsync<PracticeExercisePanel>(
            nameof(PracticeExercisePanel.Presentation),
            Choose(chosen),
            openList: "Range");

        string[] pictures = Regex.Matches(html, $"role=\"option\".*?({PicturePattern})", RegexOptions.Singleline)
            .Select(option => option.Groups[1].Value)
            .ToArray();
        IReadOnlyList<SightReadingPresetId> ranges = SightReadingLabels.LadderPresets;
        Assert.Equal(ranges.Count, pictures.Distinct().Count());
        foreach ((SightReadingPresetId range, string picture) in ranges.Zip(pictures))
        {
            string aboveStart = Regex.Match(await RenderAsync(Choose(range)), PicturePattern, RegexOptions.Singleline).Value;
            Assert.Equal(aboveStart, picture);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Pacing_OnlyForTimedModes_IsDisabledOtherwise(bool isPacingAvailable, bool expectedDisabled)
    {
        string html = await RenderAsync(CreatePresentation() with { IsPacingAvailable = isPacingAvailable });

        Assert.Equal(expectedDisabled, GetSelectedSegment(html, "Pacing").IsDisabled);
    }

    /// <summary>Like the Loaded score card, the panel folds away from its heading and starts open.</summary>
    [Fact]
    public async Task Panel_IsACollapsibleCardThatStartsOpen_WithTheTitleAndHideInItsHeading()
    {
        string html = await RenderAsync(CreatePresentation());

        Match card = Regex.Match(html, "^\\s*<details([^>]*)>\\s*<summary([^>]*)>(.*?)</summary>", RegexOptions.Singleline);
        Assert.True(card.Success, "The panel is not a <details> card with a <summary> heading.");
        Assert.Contains("settings-card", card.Groups[1].Value, StringComparison.Ordinal);
        Assert.Matches("\\sopen[\\s>=]|\\sopen$", card.Groups[1].Value);
        Assert.Contains("control-card-heading", card.Groups[2].Value, StringComparison.Ordinal);
        Assert.Contains("Practice</h2>", card.Groups[3].Value, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Hide Practice\"", card.Groups[3].Value, StringComparison.Ordinal);
        Assert.EndsWith("</details>", html.TrimEnd(), StringComparison.Ordinal);
    }

    /// <summary>The closed list control with this accessible name: its text and whether it is disabled.</summary>
    private static (string Text, bool IsDisabled) GetListControl(string html, string label)
    {
        Match control = Regex.Matches(html, "<div([^>]*role=\"combobox\"[^>]*)>(.*?)</div>", RegexOptions.Singleline)
            .Single(match => match.Groups[1].Value.Contains($"aria-label=\"{label}\"", StringComparison.Ordinal));
        return (
            Regex.Replace(control.Groups[2].Value, "<[^>]+>", string.Empty).Trim(),
            control.Groups[1].Value.Contains("aria-disabled=\"true\"", StringComparison.Ordinal));
    }

    private static Scale GetScale(string name) => ScaleCatalog.Scales.Single(scale => scale.Name == name);

    /// <summary>
    /// The radio buttons of the group labelled <paramref name="label"/>, in page order, up to the next group. Text is
    /// what the button shows, its tags dropped.
    /// </summary>
    private static IReadOnlyList<Radio> GetRadios(string section, string label)
    {
        Match heading = Regex.Match(section, $"role=\"radiogroup\"[^>]*>\\s*<span[^>]*>{Regex.Escape(label)}</span>");
        Assert.True(heading.Success, $"No radio group labelled {label}.");
        int end = section.IndexOf("role=\"radiogroup\"", heading.Index + heading.Length, StringComparison.Ordinal);
        string group = section[heading.Index..(end < 0 ? section.Length : end)];
        return Regex.Matches(group, "<label[^>]*>\\s*(<input[^>]*type=\"radio\"[^>]*>)(.*?)</label>", RegexOptions.Singleline)
            .Select(match => new Radio(
                Regex.Match(match.Groups[1].Value, "value=\"([^\"]*)\"").Groups[1].Value,
                Regex.Replace(Regex.Replace(match.Groups[2].Value, "<[^>]+>", " "), "\\s+", " ").Trim(),
                Regex.IsMatch(match.Groups[1].Value, "\\schecked[\\s>=/]"),
                Regex.IsMatch(match.Groups[1].Value, "\\sdisabled[\\s>=/]")))
            .ToArray();
    }

    private sealed record Radio(string Value, string Text, bool IsChecked, bool IsDisabled);

    private static (string Text, bool IsDisabled) GetSelectedSegment(string html, string label)
    {
        Radio selected = Assert.Single(GetRadios(html, label), radio => radio.IsChecked);
        return (WebUtility.HtmlDecode(selected.Text), selected.IsDisabled);
    }

    private static string[] GetButtonTexts(string html) =>
        Regex.Matches(html, "<button[^>]*>(.*?)</button>", RegexOptions.Singleline)
            .Select(match => GetButtonText(match.Groups[1].Value))
            .ToArray();

    private static (string Text, bool IsDisabled) GetButton(string html, string start = "<button")
    {
        int buttonIndex = html.IndexOf(start, StringComparison.Ordinal);
        Assert.InRange(buttonIndex, 0, int.MaxValue);
        int textStart = html.IndexOf('>', buttonIndex) + 1;
        return (
            GetButtonText(html[textStart..html.IndexOf("</button>", textStart, StringComparison.Ordinal)]),
            html[buttonIndex..textStart].Contains("disabled", StringComparison.Ordinal));
    }

    private static string GetButtonText(string content) =>
        WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(content, "<[^>]+>", string.Empty), @"\s+", " ").Trim());

    private static async Task<string> RenderScalesSectionAsync(SightReadingExercisePresentation presentation)
    {
        string html = await RenderAsync(presentation with { SelectedKind = PracticeExerciseKind.Scales });
        int start = html.IndexOf($"id=\"{ScalesHeadingId}\"", StringComparison.Ordinal);
        Assert.InRange(start, 0, int.MaxValue);
        return html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    private static async Task<string> RenderChordsSectionAsync(ChordExerciseOptions exercise)
    {
        string html = await RenderAsync(CreatePresentation() with
        {
            SelectedKind = PracticeExerciseKind.Chords,
            SelectedChordExercise = exercise,
        });
        int start = html.IndexOf("id=\"guided-chords-heading\"", StringComparison.Ordinal);
        Assert.InRange(start, 0, int.MaxValue);
        return html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    private static Task<string> RenderPictureAsync(SightReadingExerciseOptions exercise) =>
        RenderAsync<LevelPicture>(nameof(LevelPicture.Exercise), exercise);

    private static Task<string> RenderAsync(SightReadingExercisePresentation presentation) =>
        RenderAsync<PracticeExercisePanel>(nameof(PracticeExercisePanel.Presentation), presentation);

    private static async Task<string> RenderAsync<TComponent>(string parameter, object value, string? openList = null)
        where TComponent : IComponent
    {
        var activator = new DropdownCollectingActivator();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .AddSingleton<IComponentActivator>(activator)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { [parameter] = value };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
            if (openList is not null)
            {
                DropdownSelect list = activator.Dropdowns.Single(dropdown => dropdown.Label == openList);
                await ((IHandleEvent)list).HandleEventAsync(new EventCallbackWorkItem((Func<Task>)list.ToggleAsync), null);
            }

            return root.ToHtmlString();
        });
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
        ChosenHandsTogether = false,
        IsHandsTogetherAvailable = false,
        SelectedScale = ScaleCatalog.Scales[0],
        ScaleHands = ScaleHands.Right,
        ScaleOctaves = 1,
        ScaleOctavesApart = 1,
        NextScale = null,
        RhythmPreset = SightReadingRhythmPreset.Fixed,
        ChosenRhythmPreset = SightReadingRhythmPreset.Fixed,
        Mode = NoteReadingMode.PitchAndOrder,
        RunMode = NoteReadingMode.PitchAndOrder,
        TempoPulsesPerMinute = 60,
        IsRhythmPresetLocked = false,
        Pacing = ExercisePacing.WaitForMe,
        RunPacing = ExercisePacing.WaitForMe,
        IsPacingAvailable = false,
        IsPitchSetupIgnored = false,
        Metronome = ExerciseMetronome.On,
        IsMetronomeTurnedOff = false,
        CoachHints = false,
        AutoNext = true,
        AutoNextSeconds = 10,
        AutoRestart = false,
        AutoRestartSeconds = 10,
        AutoNextSecondsRemaining = null,
        ReviewMistakes = null,
        PlayAlongVerdictCounts = null,
        IsComplete = false,
        HasMissedPrompts = false,
        CanDrillWeakNotes = false,
        RecommendedExerciseDescription = "Next: Five notes",
        RecommendedLevelName = RecommendedLevel,
        DrillUnavailableReason = null,
        PromptCount = 0,
        CompletedPromptCount = 0,
        FirstTryCorrectCount = 0,
        WrongAttemptCount = 0,
        PitchFirstTryCorrectCount = 0,
        TimingMistakeCount = 0,
        FirstTryAccuracyPercent = 0,
        ElapsedTime = TimeSpan.Zero,
    };

    /// <summary>Keeps the list controls of a rendered panel, so that a test can open one as a click does.</summary>
    private sealed class DropdownCollectingActivator : IComponentActivator
    {
        internal List<DropdownSelect> Dropdowns { get; } = [];

        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is DropdownSelect dropdown)
            {
                Dropdowns.Add(dropdown);
            }

            return component;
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
