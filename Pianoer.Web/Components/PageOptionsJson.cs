using System.Text.Json;
using System.Text.Json.Nodes;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Audio;
using Pianoer.Web.Input;
using Pianoer.Web.Pages;
using Pianoer.Web.Practice;

namespace Pianoer.Web.Components;

/// <summary>
/// The browser-storage format of <see cref="PageOptions"/>. <see cref="Parse"/> never throws: a missing, unreadable or
/// unsupported value keeps its default, so older or damaged stored options stay usable. Names from <c>nameof</c> and the
/// enum members are stored, so renaming one forgets its choice.
/// </summary>
internal static class PageOptionsJson
{
    private const string BeatsPerMeasureName = "BeatsPerMeasure";
    private const string BeatNoteName = "BeatNote";
    private const string FormerClickName = "ClickWhilePlaying";

    internal static PageOptions Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new PageOptions();
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return ReadPage(document.RootElement);
        }
        catch (JsonException)
        {
            return new PageOptions();
        }
    }

    internal static string Serialize(PageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new JsonObject
        {
            [nameof(PageOptions.IsLightMode)] = options.IsLightMode,
            [nameof(PageOptions.ShowNoteNames)] = options.ShowNoteNames,
            [nameof(PageOptions.SimpleNoteNames)] = options.SimpleNoteNames,
            [nameof(PageOptions.ShowBeatLines)] = options.ShowBeatLines,
            [nameof(PageOptions.ShowFingerings)] = options.ShowFingerings,
            [nameof(PageOptions.SimpleFingerings)] = options.SimpleFingerings,
            [nameof(PageOptions.ShowNoteLengths)] = options.ShowNoteLengths,
            [nameof(PageOptions.ShowMetronome)] = options.ShowMetronome,
            [nameof(PageOptions.FixedStaffHeight)] = options.FixedStaffHeight,
            [nameof(PageOptions.StaffSize)] = options.StaffSize,
            [nameof(PageOptions.VisibleMeasureCount)] = options.VisibleMeasureCount,
            [nameof(PageOptions.Octave)] = options.Octave,
            [nameof(PageOptions.KeyLabels)] = options.KeyLabels.ToString(),
            [nameof(PageOptions.ShowNextKeys)] = options.ShowNextKeys,
            [nameof(PageOptions.ShowKeyColors)] = options.ShowKeyColors,
            [nameof(PageOptions.KeyWidthPercent)] = options.KeyWidthPercent,
            [nameof(PageOptions.PlaybackStaff)] = options.PlaybackStaff?.ToString(),
            [nameof(PageOptions.PlayWithClick)] = options.PlayWithClick,
            [nameof(PageOptions.PedalThroughout)] = options.PedalThroughout,
            [nameof(PageOptions.PlayRepeats)] = options.PlayRepeats,
            [nameof(PageOptions.NoteChecking)] = options.NoteChecking.ToString(),
            [nameof(PageOptions.PracticeStaff)] = options.PracticeStaff?.ToString(),
            [nameof(PageOptions.PlayOtherStaff)] = options.PlayOtherStaff,
            [nameof(PageOptions.OtherStaffVolume)] = options.OtherStaffVolume,
            [nameof(PageOptions.RepeatPassage)] = options.RepeatPassage,
            [nameof(PageOptions.IsComputerPianoEnabled)] = options.IsComputerPianoEnabled,
            [BeatsPerMeasureName] = options.TimeSignature.Numerator,
            [BeatNoteName] = options.TimeSignature.BeatNoteValue.Denominator,
            [nameof(PageOptions.Tempo)] = options.Tempo.BeatsPerMinute,
            [nameof(PageOptions.OnTimeToleranceMilliseconds)] = options.OnTimeToleranceMilliseconds,
            [nameof(PageOptions.ClickVolume)] = options.ClickVolume,
            [nameof(PageOptions.ClickTimbre)] = options.ClickTimbre.ToString(),
            [nameof(PageOptions.BeatGrouping)] = options.BeatGrouping,
            [nameof(PageOptions.PracticeKind)] = options.PracticeKind.ToString(),
            [nameof(PageOptions.Exercise)] = WriteExercise(options.Exercise),
        }.ToJsonString();
    }

    private static JsonObject WriteExercise(ExerciseSettings settings) => new()
    {
        [nameof(ExerciseSettings.Staff)] = settings.Staff.ToString(),
        [nameof(ExerciseSettings.PresetId)] = settings.PresetId.ToString(),
        [nameof(ExerciseSettings.PromptCount)] = settings.PromptCount,
        [nameof(ExerciseSettings.IsGrandStaff)] = settings.IsGrandStaff,
        [nameof(ExerciseSettings.IsHandsTogether)] = settings.IsHandsTogether,
        [nameof(ExerciseSettings.RhythmPreset)] = settings.RhythmPreset.ToString(),
        [nameof(ExerciseSettings.Motion)] = settings.Motion.ToString(),
        [nameof(ExerciseSettings.IntervalSteps)] = settings.IntervalSteps,
        [nameof(ExerciseSettings.Scale)] = settings.Scale.Id,
        [nameof(ExerciseSettings.ScaleHands)] = settings.ScaleHands.ToString(),
        [nameof(ExerciseSettings.ScaleOctaves)] = settings.ScaleOctaves,
        [nameof(ExerciseSettings.ScaleOctavesApart)] = settings.ScaleOctavesApart,
        [nameof(ExerciseSettings.Chords)] = new JsonObject
        {
            [nameof(ChordExerciseOptions.Pattern)] = settings.Chords.Pattern.ToString(),
            [nameof(ChordExerciseOptions.Key)] = settings.Chords.Key.Id,
            [nameof(ChordExerciseOptions.Hands)] = settings.Chords.Hands.ToString(),
            [nameof(ChordExerciseOptions.IsArpeggio)] = settings.Chords.IsArpeggio,
        },
        [nameof(ExerciseSettings.NoteReadingTiming)] = WriteTiming(settings.NoteReadingTiming),
        [nameof(ExerciseSettings.ScaleTiming)] = WriteTiming(settings.ScaleTiming),
        [nameof(ExerciseSettings.ChordTiming)] = WriteTiming(settings.ChordTiming),
        [nameof(ExerciseSettings.Metronome)] = settings.Metronome.ToString(),
        [nameof(ExerciseSettings.CoachHints)] = settings.CoachHints,
        [nameof(ExerciseSettings.AutoNext)] = settings.AutoNext,
        [nameof(ExerciseSettings.AutoNextSeconds)] = settings.AutoNextSeconds,
        [nameof(ExerciseSettings.AutoRestart)] = settings.AutoRestart,
        [nameof(ExerciseSettings.AutoRestartSeconds)] = settings.AutoRestartSeconds,
    };

    private static JsonObject WriteTiming(PracticeTimingOptions timing) => new()
    {
        [nameof(PracticeTimingOptions.Mode)] = timing.Mode.ToString(),
        [nameof(PracticeTimingOptions.Pacing)] = timing.Pacing.ToString(),
        [nameof(PracticeTimingOptions.ChosenTempo)] = timing.ChosenTempo,
    };

    private static PageOptions ReadPage(JsonElement stored)
    {
        var defaults = new PageOptions();
        return new PageOptions
        {
            IsLightMode = Read(stored, nameof(PageOptions.IsLightMode), defaults.IsLightMode),
            ShowNoteNames = Read(stored, nameof(PageOptions.ShowNoteNames), defaults.ShowNoteNames),
            SimpleNoteNames = Read(stored, nameof(PageOptions.SimpleNoteNames), defaults.SimpleNoteNames),
            ShowBeatLines = Read(stored, nameof(PageOptions.ShowBeatLines), defaults.ShowBeatLines),
            ShowFingerings = Read(stored, nameof(PageOptions.ShowFingerings), defaults.ShowFingerings),
            SimpleFingerings = Read(stored, nameof(PageOptions.SimpleFingerings), defaults.SimpleFingerings),
            ShowNoteLengths = Read(stored, nameof(PageOptions.ShowNoteLengths), defaults.ShowNoteLengths),
            ShowMetronome = Read(stored, nameof(PageOptions.ShowMetronome), defaults.ShowMetronome),
            FixedStaffHeight = Read(stored, nameof(PageOptions.FixedStaffHeight), defaults.FixedStaffHeight),
            StaffSize = ReadInteger(stored, nameof(PageOptions.StaffSize), StaffSizePicker.Sizes.Contains) ?? defaults.StaffSize,
            VisibleMeasureCount = ReadInteger(
                stored,
                nameof(PageOptions.VisibleMeasureCount),
                count => count is >= Piano.MinimumVisibleMeasureCount and <= Piano.MaximumVisibleMeasureCount)
                ?? defaults.VisibleMeasureCount,
            Octave = ReadInteger(
                stored,
                nameof(PageOptions.Octave),
                octave => octave is >= BrowserKeyboardState.MinimumOctave and <= BrowserKeyboardState.MaximumOctave)
                ?? defaults.Octave,
            KeyLabels = ReadName<KeyLabelMode>(stored, nameof(PageOptions.KeyLabels)) ?? defaults.KeyLabels,
            ShowNextKeys = Read(stored, nameof(PageOptions.ShowNextKeys), defaults.ShowNextKeys),
            ShowKeyColors = Read(stored, nameof(PageOptions.ShowKeyColors), defaults.ShowKeyColors),
            KeyWidthPercent = ReadInteger(stored, nameof(PageOptions.KeyWidthPercent), FullPianoKeyboard.KeyWidthPercents.Contains)
                ?? defaults.KeyWidthPercent,
            PlaybackStaff = ReadName<Staff>(stored, nameof(PageOptions.PlaybackStaff)),
            PlayWithClick = Read(stored, nameof(PageOptions.PlayWithClick), defaults.PlayWithClick),
            PedalThroughout = Read(stored, nameof(PageOptions.PedalThroughout), defaults.PedalThroughout),
            PlayRepeats = Read(stored, nameof(PageOptions.PlayRepeats), defaults.PlayRepeats),
            NoteChecking = ReadName<NoteReadingMode>(stored, nameof(PageOptions.NoteChecking), PracticePanel.NoteCheckingModes.Contains)
                ?? defaults.NoteChecking,
            PracticeStaff = ReadName<Staff>(stored, nameof(PageOptions.PracticeStaff)),
            PlayOtherStaff = Read(stored, nameof(PageOptions.PlayOtherStaff), defaults.PlayOtherStaff),
            OtherStaffVolume = ReadNumber(stored, nameof(PageOptions.OtherStaffVolume), defaults.OtherStaffVolume, 0, 1),
            RepeatPassage = Read(stored, nameof(PageOptions.RepeatPassage), defaults.RepeatPassage),
            IsComputerPianoEnabled = Read(stored, nameof(PageOptions.IsComputerPianoEnabled), defaults.IsComputerPianoEnabled),
            TimeSignature = ReadTimeSignature(stored) ?? defaults.TimeSignature,
            Tempo = new Tempo(ReadNumber(
                stored,
                nameof(PageOptions.Tempo),
                defaults.Tempo.BeatsPerMinute,
                Piano.MinimumTempoBeatsPerMinute,
                Piano.MaximumTempoBeatsPerMinute)),
            OnTimeToleranceMilliseconds = ReadInteger(
                stored,
                nameof(PageOptions.OnTimeToleranceMilliseconds),
                tolerance => tolerance is Piano.StrictToleranceMilliseconds or Piano.NormalToleranceMilliseconds
                    or Piano.RelaxedToleranceMilliseconds)
                ?? defaults.OnTimeToleranceMilliseconds,
            ClickVolume = ReadNumber(stored, nameof(PageOptions.ClickVolume), defaults.ClickVolume, 0, 1),
            ClickTimbre = ReadName<MetronomeTimbre>(stored, nameof(PageOptions.ClickTimbre)) ?? defaults.ClickTimbre,
            BeatGrouping = ReadText(stored, nameof(PageOptions.BeatGrouping)) ?? defaults.BeatGrouping,
            PracticeKind = ReadName<PracticeExerciseKind>(stored, nameof(PageOptions.PracticeKind)) ?? defaults.PracticeKind,
            Exercise = ReadExercise(Get(stored, nameof(PageOptions.Exercise)), defaults.Exercise),
        };
    }

    private static ExerciseSettings ReadExercise(JsonElement stored, ExerciseSettings defaults)
    {
        JsonElement chords = Get(stored, nameof(ExerciseSettings.Chords));
        ChordExercisePattern chordPattern =
            ReadName<ChordExercisePattern>(chords, nameof(ChordExerciseOptions.Pattern)) ?? defaults.Chords.Pattern;
        bool isAutoRestart = Read(stored, nameof(ExerciseSettings.AutoRestart), defaults.AutoRestart);
        return new ExerciseSettings
        {
            Staff = ReadName<Staff>(stored, nameof(ExerciseSettings.Staff)) ?? defaults.Staff,
            PresetId = ReadName<SightReadingPresetId>(stored, nameof(ExerciseSettings.PresetId)) ?? defaults.PresetId,
            PromptCount = ReadInteger(stored, nameof(ExerciseSettings.PromptCount), SightReadingLabels.PromptCountChoices.Contains)
                ?? defaults.PromptCount,
            IsGrandStaff = Read(stored, nameof(ExerciseSettings.IsGrandStaff), defaults.IsGrandStaff),
            IsHandsTogether = Read(stored, nameof(ExerciseSettings.IsHandsTogether), defaults.IsHandsTogether),
            RhythmPreset = ReadName<SightReadingRhythmPreset>(stored, nameof(ExerciseSettings.RhythmPreset)) ?? defaults.RhythmPreset,
            Motion = ReadName<SightReadingMotion>(stored, nameof(ExerciseSettings.Motion)) ?? defaults.Motion,
            IntervalSteps = ReadInteger(
                stored,
                nameof(ExerciseSettings.IntervalSteps),
                steps => steps is >= SightReadingExerciseOptions.MinimumIntervalSteps and <= SightReadingExerciseOptions.MaximumIntervalSteps)
                ?? defaults.IntervalSteps,
            Scale = ReadScale(stored, nameof(ExerciseSettings.Scale)) ?? defaults.Scale,
            ScaleHands = ReadName<ScaleHands>(stored, nameof(ExerciseSettings.ScaleHands)) ?? defaults.ScaleHands,
            ScaleOctaves = ReadInteger(
                stored,
                nameof(ExerciseSettings.ScaleOctaves),
                octaves => octaves is >= 1 and <= ScaleExerciseComposer.MaximumOctaves)
                ?? defaults.ScaleOctaves,
            ScaleOctavesApart = ReadInteger(
                stored,
                nameof(ExerciseSettings.ScaleOctavesApart),
                octaves => octaves is >= 1 and <= ScaleExerciseComposer.MaximumOctavesApart)
                ?? defaults.ScaleOctavesApart,
            Chords = new ChordExerciseOptions(
                chordPattern,
                // Minor and diminished triads were stored with major keys until 2026-12-25.
                ChordExerciseComposer.GetKey(
                    chordPattern, ReadScale(chords, nameof(ChordExerciseOptions.Key)) ?? defaults.Chords.Key),
                ReadName<ChordExerciseHands>(chords, nameof(ChordExerciseOptions.Hands)) ?? defaults.Chords.Hands,
                Read(chords, nameof(ChordExerciseOptions.IsArpeggio), defaults.Chords.IsArpeggio)),
            NoteReadingTiming = ReadTiming(stored, nameof(ExerciseSettings.NoteReadingTiming), isGuided: false),
            ScaleTiming = ReadTiming(stored, nameof(ExerciseSettings.ScaleTiming), isGuided: true),
            ChordTiming = ReadTiming(stored, nameof(ExerciseSettings.ChordTiming), isGuided: true),
            Metronome = ReadName<ExerciseMetronome>(stored, nameof(ExerciseSettings.Metronome))
                // Until 2026-12-28 there was only a choice for the click after the count-in.
                ?? (Read(stored, FormerClickName, true) ? defaults.Metronome : ExerciseMetronome.CountInOnly),
            CoachHints = Read(stored, nameof(ExerciseSettings.CoachHints), defaults.CoachHints),
            // Only one of the two can follow an exercise.
            AutoNext = Read(stored, nameof(ExerciseSettings.AutoNext), defaults.AutoNext) && !isAutoRestart,
            AutoNextSeconds = ReadAutomaticStartSeconds(stored, nameof(ExerciseSettings.AutoNextSeconds)),
            AutoRestart = isAutoRestart,
            AutoRestartSeconds = ReadAutomaticStartSeconds(stored, nameof(ExerciseSettings.AutoRestartSeconds)),
        };
    }

    private static int ReadAutomaticStartSeconds(JsonElement stored, string name) =>
        ReadInteger(
            stored,
            name,
            seconds => seconds is >= ExerciseSettings.MinimumAutomaticStartSeconds and <= ExerciseSettings.MaximumAutomaticStartSeconds)
        ?? ExerciseSettings.DefaultAutomaticStartSeconds;

    private static TimeSignature? ReadTimeSignature(JsonElement stored)
    {
        int? beats = ReadInteger(
            stored, BeatsPerMeasureName, count => count is >= Piano.MinimumMeterNumerator and <= Piano.MaximumMeterNumerator);
        int? beatNote = ReadInteger(stored, BeatNoteName, note => note is 1 or 2 or 4 or 8 or 16);
        return beats is not null && beatNote is not null
            ? new TimeSignature(beats.Value, new NoteValue(beatNote.Value))
            : null;
    }

    // Guided scales and chords always check pitch.
    private static PracticeTimingOptions ReadTiming(JsonElement stored, string name, bool isGuided)
    {
        JsonElement timing = Get(stored, name);
        PracticeTimingOptions defaults = PracticeTimingOptions.Default;
        return new PracticeTimingOptions(
            ReadName<NoteReadingMode>(
                timing,
                nameof(PracticeTimingOptions.Mode),
                mode => SightReadingLabels.LadderModes.Contains(mode) && !(isGuided && mode == NoteReadingMode.RhythmOnly))
                ?? defaults.Mode,
            ReadName<ExercisePacing>(timing, nameof(PracticeTimingOptions.Pacing)) ?? defaults.Pacing,
            ReadInteger(
                timing,
                nameof(PracticeTimingOptions.ChosenTempo),
                tempo => tempo is >= SightReadingExerciseOptions.MinimumTempoPulsesPerMinute
                    and <= SightReadingExerciseOptions.MaximumTempoPulsesPerMinute));
    }

    private static JsonElement Get(JsonElement stored, string name) =>
        stored.ValueKind == JsonValueKind.Object && stored.TryGetProperty(name, out JsonElement value) ? value : default;

    private static bool Read(JsonElement stored, string name, bool fallback) => Get(stored, name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => fallback,
    };

    private static int? ReadInteger(JsonElement stored, string name, Func<int, bool> isSupported) =>
        Get(stored, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out int number) && isSupported(number)
            ? number
            : null;

    private static double ReadNumber(JsonElement stored, string name, double fallback, double minimum, double maximum) =>
        Get(stored, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out double number) &&
        number >= minimum && number <= maximum
            ? number
            : fallback;

    private static string? ReadText(JsonElement stored, string name) =>
        Get(stored, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static TEnum? ReadName<TEnum>(JsonElement stored, string name, Func<TEnum, bool>? isSupported = null)
        where TEnum : struct, Enum =>
        ReadText(stored, name) is { } text && Enum.IsDefined(typeof(TEnum), text) && Enum.Parse<TEnum>(text) is var value &&
        isSupported?.Invoke(value) != false
            ? value
            : null;

    private static Scale? ReadScale(JsonElement stored, string name) =>
        ReadText(stored, name) is { } id ? ScaleCatalog.Find(id) : null;
}
