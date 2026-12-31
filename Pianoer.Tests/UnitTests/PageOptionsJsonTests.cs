using System.Reflection;
using System.Text.Json;
using Pianoer.Practice;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class PageOptionsJsonTests
{
    /// <summary>Plain notation: the learner turns on the hints they want. The fingers of a scale or chord are part of it.</summary>
    [Fact]
    public void NewPage_StaffView_HasOnlyTheMetronomeAndGuidedFingeringOnAtNinetyBeatsPerMinute()
    {
        var options = new PageOptions();

        Assert.True(options.ShowMetronome);
        Assert.False(options.ShowNoteNames);
        Assert.False(options.SimpleNoteNames);
        Assert.False(options.ShowBeatLines);
        Assert.False(options.ShowFingerings);
        Assert.True(options.ShowGuidedFingerings);
        Assert.False(options.SimpleFingerings);
        Assert.False(options.ShowNoteLengths);
        Assert.False(options.FixedStaffHeight);
        Assert.Equal(100, options.StaffSize);
        Assert.Equal(new Music.Tempo(90), options.Tempo);
    }

    /// <summary>
    /// Until 2026-12-29 a new page had note names, beat lines and fingering on, at 120 BPM. Every option is stored once one
    /// is changed, so a learner who has such options keeps them.
    /// </summary>
    [Fact]
    public void Parse_FormerDefaultsStoredByAnEarlierVersion_KeepsThem()
    {
        PageOptions options = PageOptionsJson.Parse(
            """{"ShowNoteNames":true,"ShowBeatLines":true,"ShowFingerings":true,"Tempo":120}""");

        Assert.True(options.ShowNoteNames);
        Assert.True(options.ShowBeatLines);
        Assert.True(options.ShowFingerings);
        Assert.False(options.FixedStaffHeight);
        Assert.Equal(new Music.Tempo(120), options.Tempo);
    }

    /// <summary>Every option was stored with the others, so a stored length or an unticked Fingering says nothing about scales.</summary>
    [Fact]
    public void Parse_OptionsStoredBeforeGuidedFingering_KeepTheLengthAndShowTheFingersOfScalesAndChords()
    {
        PageOptions options = PageOptionsJson.Parse("""{"ShowFingerings":false,"Exercise":{"PromptCount":64}}""");

        Assert.False(options.ShowFingerings);
        Assert.True(options.ShowGuidedFingerings);
        Assert.Equal(64, options.Exercise.PromptCount);
    }

    [Fact]
    public void Parse_SerializedOptions_RestoresEveryChoice() =>
        Assert.Equal(PageOptionsSamples.Changed, PageOptionsJson.Parse(PageOptionsJson.Serialize(PageOptionsSamples.Changed)));

    /// <summary>A new option left out of the sample could be left out of the stored options too, without a failing test.</summary>
    [Fact]
    public void ChangedSample_EveryChoice_DiffersFromANewPages()
    {
        AssertEveryPropertyDiffers(new PageOptions(), PageOptionsSamples.Changed);
        AssertEveryPropertyDiffers(new ExerciseSettings(), PageOptionsSamples.ChangedExerciseSettings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Exercise":[],"Unknown":true}""")]
    public void Parse_NothingReadable_ReturnsTheNewPageDefaults(string? stored) =>
        Assert.Equal(new PageOptions(), PageOptionsJson.Parse(stored));

    [Theory]
    [InlineData("""{"IsLightMode":"no"}""")]
    [InlineData("""{"FixedStaffHeight":"true"}""")]
    [InlineData("""{"StaffSize":25}""")]
    [InlineData("""{"StaffSize":80}""")]
    [InlineData("""{"StaffSize":"50"}""")]
    [InlineData("""{"VisibleMeasureCount":0}""")]
    [InlineData("""{"VisibleMeasureCount":13}""")]
    [InlineData("""{"VisibleMeasureCount":2.5}""")]
    [InlineData("""{"KeyLabels":"Colors"}""")]
    [InlineData("""{"KeyLabels":"3"}""")]
    [InlineData("""{"KeyWidthPercent":175}""")]
    [InlineData("""{"KeyWidthPercent":0}""")]
    [InlineData("""{"KeyWidthPercent":"200"}""")]
    [InlineData("""{"NoteChecking":"RhythmOnly"}""")]
    [InlineData("""{"PracticeStaff":"Alto"}""")]
    [InlineData("""{"OtherStaffVolume":2}""")]
    [InlineData("""{"BeatsPerMeasure":13,"BeatNote":8}""")]
    [InlineData("""{"BeatsPerMeasure":6}""")]
    [InlineData("""{"BeatsPerMeasure":6,"BeatNote":3}""")]
    [InlineData("""{"BeatsPerMeasure":6,"BeatNote":32}""")]
    [InlineData("""{"Tempo":29}""")]
    [InlineData("""{"Tempo":301}""")]
    [InlineData("""{"OnTimeToleranceMilliseconds":61}""")]
    [InlineData("""{"ClickVolume":-1}""")]
    [InlineData("""{"BeatGrouping":5}""")]
    [InlineData("""{"Exercise":{"PromptCount":9}}""")]
    [InlineData("""{"Exercise":{"IntervalSteps":5}}""")]
    [InlineData("""{"Exercise":{"Scale":"HMajorScale"}}""")]
    [InlineData("""{"Exercise":{"ScaleOctaves":3}}""")]
    [InlineData("""{"Exercise":{"ScaleOctavesApart":0}}""")]
    [InlineData("""{"Exercise":{"NoteReadingTiming":{"Mode":"Off"}}}""")]
    [InlineData("""{"Exercise":{"ScaleTiming":{"Mode":"RhythmOnly"}}}""")]
    [InlineData("""{"Exercise":{"ChordTiming":{"Mode":"RhythmOnly","ChosenTempo":201}}}""")]
    [InlineData("""{"Exercise":{"Chords":{"Key":7}}}""")]
    [InlineData("""{"Exercise":{"Metronome":"Loud"}}""")]
    [InlineData("""{"Exercise":{"AutoNextSeconds":0,"AutoRestartSeconds":-5}}""")]
    [InlineData("""{"Exercise":{"AutoNextSeconds":2.5,"AutoRestartSeconds":601}}""")]
    public void Parse_UnsupportedValue_KeepsItsDefault(string stored) =>
        Assert.Equal(new PageOptions(), PageOptionsJson.Parse(stored));

    [Fact]
    public void Parse_OneUnsupportedValue_KeepsTheOtherChoices()
    {
        PageOptions options = PageOptionsJson.Parse(
            """{"IsLightMode":false,"Tempo":"fast","Exercise":{"PromptCount":8,"Motion":"Sideways"}}""");

        Assert.Equal(
            new PageOptions { IsLightMode = false, Exercise = new ExerciseSettings { PromptCount = 8 } },
            options);
    }

    /// <summary>The tempo of an unloaded score stays in the Tempo field, and it can have a fraction.</summary>
    [Fact]
    public void Parse_TempoWithAFraction_RestoresIt()
    {
        var options = new PageOptions { Tempo = new Music.Tempo(92.5) };

        Assert.Equal(options, PageOptionsJson.Parse(PageOptionsJson.Serialize(options)));
    }

    /// <summary>Only one exercise can follow a finished one, so the page never has both on.</summary>
    [Fact]
    public void Parse_BothAutomaticStarts_KeepsTheRestart()
    {
        ExerciseSettings exercise = PageOptionsJson.Parse("""{"Exercise":{"AutoNext":true,"AutoRestart":true}}""").Exercise;

        Assert.True(exercise.AutoRestart);
        Assert.False(exercise.AutoNext);
    }

    /// <summary>The names are what an earlier visit stored, so they must not change with the code.</summary>
    [Fact]
    public void Parse_StoredNames_ReadsThem()
    {
        PageOptions options = PageOptionsJson.Parse(
            """
            {"ShowNoteNames":true,"PlaybackStaff":"Bass","BeatsPerMeasure":6,"BeatNote":8,"Tempo":96,"PracticeKind":"Scales",
             "Exercise":{"Scale":"BFlatMajorScale","ScaleTiming":{"Mode":"PitchAndHold","Pacing":"PlayAlong","ChosenTempo":50}}}
            """);

        Assert.True(options.ShowNoteNames);
        Assert.Equal(Music.Staff.Bass, options.PlaybackStaff);
        Assert.Equal(new Music.TimeSignature(6, new Music.NoteValue(8)), options.TimeSignature);
        Assert.Equal(new Music.Tempo(96), options.Tempo);
        Assert.Equal(PracticeExerciseKind.Scales, options.PracticeKind);
        Assert.Equal("BFlatMajorScale", options.Exercise.Scale.Id);
        Assert.Equal(new PracticeTimingOptions(NoteReadingMode.PitchAndHold, ExercisePacing.PlayAlong, 50), options.Exercise.ScaleTiming);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Parse_ConflictingFormerExerciseHints_KeepsStaffViewChoices(bool staffView, bool exercise)
    {
        string stored = JsonSerializer.Serialize(new
        {
            ShowNoteNames = staffView,
            ShowFingerings = staffView,
            ShowNoteLengths = staffView,
            Exercise = new { RevealNoteNames = exercise, RevealFingering = exercise, ShowNoteLengths = exercise, CoachHints = true },
        });

        PageOptions options = PageOptionsJson.Parse(stored);

        Assert.Equal(staffView, options.ShowNoteNames);
        Assert.Equal(staffView, options.ShowFingerings);
        Assert.Equal(staffView, options.ShowNoteLengths);
        Assert.True(options.Exercise.CoachHints);
        using JsonDocument serialized = JsonDocument.Parse(PageOptionsJson.Serialize(options));
        JsonElement savedExercise = serialized.RootElement.GetProperty("Exercise");
        Assert.False(savedExercise.TryGetProperty("RevealNoteNames", out _));
        Assert.False(savedExercise.TryGetProperty("RevealFingering", out _));
        Assert.False(savedExercise.TryGetProperty("ShowNoteLengths", out _));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Parse_ConflictingFormerExerciseKeyHint_KeepsKeyOptionsChoice(bool keyOptions, bool exercise)
    {
        string stored = JsonSerializer.Serialize(new
        {
            ShowNextKeys = keyOptions,
            Exercise = new { RevealKeys = exercise, CoachHints = true },
        });

        PageOptions options = PageOptionsJson.Parse(stored);

        Assert.Equal(keyOptions, options.ShowNextKeys);
        Assert.True(options.Exercise.CoachHints);
        using JsonDocument serialized = JsonDocument.Parse(PageOptionsJson.Serialize(options));
        Assert.False(serialized.RootElement.GetProperty("Exercise").TryGetProperty("RevealKeys", out _));
    }

    /// <summary>
    /// An earlier version kept a major key with a minor triad. The key that is not among the pattern's own moves to the one
    /// with the same sounding tonic.
    /// </summary>
    [Theory]
    [InlineData("MinorTriad", "DFlatMajorScale", "CSharpHarmonicMinorScale")]
    [InlineData("DiminishedTriad", "CMajorScale", "CHarmonicMinorScale")]
    [InlineData("MajorCadence", "AHarmonicMinorScale", "AMajorScale")]
    [InlineData("MinorCadence", "GSharpHarmonicMinorScale", "GSharpHarmonicMinorScale")]
    public void Parse_ChordKeyOfAnotherPattern_TakesTheSameTonic(string pattern, string key, string expected)
    {
        Music.ChordExerciseOptions chords = PageOptionsJson.Parse(
            $$"""{"Exercise":{"Chords":{"Pattern":"{{pattern}}","Key":"{{key}}"} } }""").Exercise.Chords;

        Assert.Equal(pattern, chords.Pattern.ToString());
        Assert.Equal(expected, chords.Key.Id);
        Assert.Contains(chords.Key, Music.ChordExerciseComposer.GetKeys(chords.Pattern));
    }

    /// <summary>
    /// Until 2026-12-31 the computer keyboard could play notes from a chosen octave. Browsers and backup files still hold
    /// both options.
    /// </summary>
    [Fact]
    public void Parse_OptionsWithTheRemovedComputerPiano_KeepsTheOtherChoicesAndDropsThose()
    {
        string stored = PageOptionsJson.Serialize(PageOptionsSamples.Changed)
            .Replace("{", "{\"IsComputerPianoEnabled\":true,\"Octave\":6,", StringComparison.Ordinal);

        PageOptions options = PageOptionsJson.Parse(stored);

        Assert.Equal(PageOptionsSamples.Changed, options);
        string serialized = PageOptionsJson.Serialize(options);
        Assert.DoesNotContain("IsComputerPianoEnabled", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Octave\"", serialized, StringComparison.Ordinal);
    }

    /// <summary>Until 2026-12-25 chords could be folded into one octave. A choice stored then changes nothing any more.</summary>
    [Fact]
    public void Parse_ChordsStoredAsFoldedIntoOneOctave_KeepsTheOtherChoicesAndDropsThatOne()
    {
        const string stored =
            """{"Exercise":{"Chords":{"Pattern":"PopProgression","Key":"GMajorScale","Hands":"Left","FitsOneOctave":true}}}""";

        PageOptions options = PageOptionsJson.Parse(stored);
        Music.ChordExerciseOptions chords = options.Exercise.Chords;

        Assert.Equal(
            ("PopProgression", "GMajorScale", "Left"),
            (chords.Pattern.ToString(), chords.Key.Id, chords.Hands.ToString()));
        Assert.Equal(
            ["G3 B3 D4", "D3 F#3 A3", "E3 G3 B3", "C3 E3 G3"],
            Music.ChordExerciseComposer.Compose(chords, 60).Measures
                .Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.DoesNotContain("FitsOneOctave", PageOptionsJson.Serialize(options), StringComparison.Ordinal);
    }

    /// <summary>Chords stored before there were arpeggios are still played with all keys together.</summary>
    [Fact]
    public void Parse_ChordsStoredBeforeArpeggios_ArePlayedTogether()
    {
        Music.ChordExerciseOptions chords = PageOptionsJson.Parse(
            """{"Exercise":{"Chords":{"Pattern":"MinorCadence","Key":"AHarmonicMinorScale","Hands":"Both"}}}""").Exercise.Chords;

        Assert.Equal(Music.ChordExercisePattern.MinorCadence, chords.Pattern);
        Assert.False(chords.IsArpeggio);
    }

    /// <summary>
    /// Until 2026-12-28 there was a tick box for the click after the count-in. Unticked, the count-in still clicked.
    /// </summary>
    [Theory]
    [InlineData("""{"Exercise":{"ClickWhilePlaying":true}}""", ExerciseMetronome.On)]
    [InlineData("""{"Exercise":{"ClickWhilePlaying":false}}""", ExerciseMetronome.CountInOnly)]
    [InlineData("""{"Exercise":{"ClickWhilePlaying":false,"Metronome":"On"}}""", ExerciseMetronome.On)]
    public void Parse_ClickStoredByAnEarlierVersion_KeepsWhatItDid(string stored, ExerciseMetronome expected)
    {
        PageOptions options = PageOptionsJson.Parse(stored);

        Assert.Equal(expected, options.Exercise.Metronome);
        Assert.DoesNotContain("ClickWhilePlaying", PageOptionsJson.Serialize(options), StringComparison.Ordinal);
    }

    private static void AssertEveryPropertyDiffers<T>(T defaults, T changed) => Assert.All(
        typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(property => property.Name != "EqualityContract"),
        property => Assert.NotEqual(property.GetValue(defaults), property.GetValue(changed)));
}
