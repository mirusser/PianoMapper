using System.Text.Json;
using System.Text.Json.Serialization;
using PianoMapper.Music;

namespace PianoMapper.Scores;

public static class ScoreDocumentSerializer
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var document = new ScoreDocument(
            score.TimeSignature.Numerator,
            ToDocument(score.TimeSignature.BeatNoteValue),
            score.Tempo.BeatsPerMinute,
            score.KeyFifths,
            score.Measures.Select(ToDocument).ToArray(),
            score.WorkNumber,
            score.TimeSymbol,
            score.KeepsWrittenStaves);
        return JsonSerializer.Serialize(document, JsonOptions);
    }

    public static Score Deserialize(string title, string json, int documentVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        if (documentVersion != CurrentVersion)
        {
            throw new NotSupportedException($"Unsupported saved-score document version {documentVersion}.");
        }

        ScoreDocument document;
        try
        {
            document = JsonSerializer.Deserialize<ScoreDocument>(json, JsonOptions) ??
                throw new InvalidDataException("The saved-score document is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The saved-score document is invalid.", exception);
        }

        return new Score(
            title,
            new TimeSignature(document.TimeSignatureNumerator, FromDocument(document.BeatNoteValue)),
            new Tempo(document.TempoBeatsPerMinute),
            document.KeyFifths,
            document.Measures.Select(FromDocument).ToArray())
        {
            WorkNumber = document.WorkNumber,
            TimeSymbol = document.TimeSymbol,
            KeepsWrittenStaves = document.KeepsWrittenStaves,
        };
    }

    private static ScoreMeasureDocument ToDocument(ScoreMeasure measure) =>
        new(
            measure.Notes.Select(ToDocument).ToArray(),
            measure.Rests.Select(ToDocument).ToArray(),
            measure.KeyFifths,
            ToDocument(measure.LeftBarline),
            ToDocument(measure.RightBarline),
            measure.Directions?.Select(ToDocument).ToArray(),
            measure.LengthInBeats,
            measure.TimeSignature?.Numerator,
            measure.TimeSignature is { } signature ? ToDocument(signature.BeatNoteValue) : null,
            measure.TimeSymbol,
            measure.GraceNotes.Count == 0 ? null : measure.GraceNotes.Select(ToDocument).ToArray());

    private static ScoreNoteDocument ToDocument(ScoreNote note) =>
        new(
            new PitchDocument(note.Pitch.Letter, note.Pitch.Alter, note.Pitch.Octave),
            ToDocument(note.NoteValue),
            note.MeasureIndex,
            note.BeatOffset,
            note.Staff,
            note.TiesToNext,
            note.IsChordContinuation,
            note.BeamState,
            note.StemDirection,
            note.Fingering is null
                ? null
                : new ScoreFingeringDocument(note.Fingering.Number, note.Fingering.Placement),
            note.Accidental,
            note.Fermata,
            note.Articulation,
            note.Ornament,
            note.AccidentalMark,
            note.Slur is null ? null : ToDocument(note.Slur),
            note.Arpeggio,
            note.Glissando is null
                ? null
                : new ScoreGlissandoDocument(note.Glissando.IsStart, note.Glissando.Number, note.Glissando.Kind),
            note.SoundingOctavesAboveNotated,
            note.Beams.Select(beam => new ScoreBeamDocument(beam.Number, beam.Kind)).ToArray(),
            note.StemEndYInTenths,
            note.Voice,
            note.Tremolo is null ? null : new ScoreTremoloDocument(note.Tremolo.Marks, note.Tremolo.Kind));

    private static ScoreGraceNoteDocument ToDocument(ScoreGraceNote note) =>
        new(
            new PitchDocument(note.Pitch.Letter, note.Pitch.Alter, note.Pitch.Octave),
            ToDocument(note.NoteValue),
            note.BeatOffset,
            note.Staff,
            note.HasSlash,
            note.IsChordContinuation,
            note.StemDirection,
            note.Accidental,
            note.Slur is null ? null : ToDocument(note.Slur),
            note.SoundingOctavesAboveNotated,
            note.Beams.Select(beam => new ScoreBeamDocument(beam.Number, beam.Kind)).ToArray(),
            note.Voice);

    private static ScoreDirectionDocument ToDocument(ScoreDirection direction) =>
        new(direction.Kind, direction.BeatOffset, direction.Staff, direction.Text, direction.IsBelow, direction.Number, direction.QuarterNotesPerMinute);

    private static ScoreDirection FromDocument(ScoreDirectionDocument direction) =>
        new(direction.Kind, direction.BeatOffset, direction.Staff, direction.Text, direction.IsBelow, direction.Number, direction.QuarterNotesPerMinute);

    private static ScoreBarlineDocument? ToDocument(ScoreBarline? barline) =>
        barline is null
            ? null
            : new ScoreBarlineDocument(
                barline.Style,
                barline.Repeat,
                barline.RepeatTimes,
                barline.Ending is null ? null : new ScoreEndingDocument(barline.Ending.Numbers, barline.Ending.Type),
                barline.Fermata,
                barline.Mark,
                barline.MarkCount);

    private static ScoreBarline? FromDocument(ScoreBarlineDocument? barline) =>
        barline is null
            ? null
            : new ScoreBarline(
                barline.Style,
                barline.Repeat,
                barline.RepeatTimes,
                barline.Ending is null ? null : new ScoreEnding(barline.Ending.Numbers, barline.Ending.Type),
                barline.Fermata,
                barline.Mark,
                barline.MarkCount);

    private static ScoreSlurDocument ToDocument(ScoreSlur slur) =>
        new(slur.IsStart, slur.Number, slur.Next is null ? null : ToDocument(slur.Next));

    private static ScoreSlur FromDocument(ScoreSlurDocument slur) =>
        new(slur.IsStart, slur.Number, slur.Next is null ? null : FromDocument(slur.Next));

    private static ScoreRestDocument ToDocument(ScoreRest rest) =>
        new(
            ToDocument(rest.NoteValue),
            rest.MeasureIndex,
            rest.BeatOffset,
            rest.Staff,
            rest.IsMeasureRest,
            rest.Voice);

    private static ScoreMeasure FromDocument(ScoreMeasureDocument measure) =>
        new(
            measure.Notes.Select(FromDocument).ToArray(),
            measure.Rests.Select(FromDocument).ToArray(),
            measure.KeyFifths,
            FromDocument(measure.LeftBarline),
            FromDocument(measure.RightBarline),
            measure.Directions?.Select(FromDocument).ToArray(),
            measure.LengthInBeats,
            measure.TimeSignatureNumerator is { } numerator && measure.TimeSignatureBeatNoteValue is { } beat
                ? new TimeSignature(numerator, FromDocument(beat)) : null)
        {
            TimeSymbol = measure.TimeSymbol,
            GraceNotes = measure.GraceNotes?.Select(FromDocument).ToArray() ?? [],
        };

    private static ScoreNote FromDocument(ScoreNoteDocument note) =>
        new(
            new Pitch(note.Pitch.Letter, note.Pitch.Alter, note.Pitch.Octave),
            FromDocument(note.NoteValue),
            note.MeasureIndex,
            note.BeatOffset,
            note.Staff,
            note.TiesToNext,
            note.IsChordContinuation,
            note.BeamState,
            note.StemDirection,
            note.Fingering is null
                ? null
                : new ScoreFingering(note.Fingering.Number, note.Fingering.Placement),
            note.Accidental,
            note.Fermata,
            note.Articulation,
            note.Ornament,
            note.AccidentalMark,
            note.Slur is null ? null : FromDocument(note.Slur),
            note.Arpeggio,
            note.Glissando is null
                ? null
                : new ScoreGlissando(note.Glissando.IsStart, note.Glissando.Number, note.Glissando.Kind),
            note.SoundingOctavesAboveNotated)
        {
            Beams = note.Beams?.Select(beam => new ScoreBeam(beam.Number, beam.Kind)).ToArray() ?? [],
            StemEndYInTenths = note.StemEndYInTenths,
            Voice = note.Voice,
            Tremolo = note.Tremolo is null ? null : new ScoreTremolo(note.Tremolo.Marks, note.Tremolo.Kind),
        };

    private static ScoreGraceNote FromDocument(ScoreGraceNoteDocument note) =>
        new(
            new Pitch(note.Pitch.Letter, note.Pitch.Alter, note.Pitch.Octave),
            FromDocument(note.NoteValue),
            note.BeatOffset,
            note.Staff,
            note.HasSlash,
            note.IsChordContinuation,
            note.StemDirection,
            note.Accidental,
            note.Slur is null ? null : FromDocument(note.Slur),
            note.SoundingOctavesAboveNotated)
        {
            Beams = note.Beams.Select(beam => new ScoreBeam(beam.Number, beam.Kind)).ToArray(),
            Voice = note.Voice,
        };

    private static ScoreRest FromDocument(ScoreRestDocument rest) =>
        new(
            FromDocument(rest.NoteValue),
            rest.MeasureIndex,
            rest.BeatOffset,
            rest.Staff,
            rest.IsMeasureRest) { Voice = rest.Voice };

    private static NoteValue FromDocument(NoteValueDocument noteValue) =>
        new(noteValue.Denominator, noteValue.Dots, noteValue.TupletActualNotes, noteValue.TupletNormalNotes);

    private static NoteValueDocument ToDocument(NoteValue noteValue) =>
        new(noteValue.Denominator, noteValue.Dots, noteValue.TupletActualNotes, noteValue.TupletNormalNotes);

    private sealed record ScoreDocument(
        int TimeSignatureNumerator,
        NoteValueDocument BeatNoteValue,
        double TempoBeatsPerMinute,
        int KeyFifths,
        IReadOnlyList<ScoreMeasureDocument> Measures,
        string? WorkNumber = null,
        ScoreTimeSymbol? TimeSymbol = null,
        bool KeepsWrittenStaves = false);

    private sealed record ScoreMeasureDocument(
        IReadOnlyList<ScoreNoteDocument> Notes,
        IReadOnlyList<ScoreRestDocument> Rests,
        int? KeyFifths = null,
        ScoreBarlineDocument? LeftBarline = null,
        ScoreBarlineDocument? RightBarline = null,
        IReadOnlyList<ScoreDirectionDocument>? Directions = null,
        double? LengthInBeats = null,
        int? TimeSignatureNumerator = null,
        NoteValueDocument? TimeSignatureBeatNoteValue = null,
        ScoreTimeSymbol? TimeSymbol = null,
        IReadOnlyList<ScoreGraceNoteDocument>? GraceNotes = null);

    private sealed record ScoreNoteDocument(
        PitchDocument Pitch,
        NoteValueDocument NoteValue,
        int MeasureIndex,
        double BeatOffset,
        Staff Staff,
        bool TiesToNext,
        bool IsChordContinuation,
        BeamState BeamState,
        ScoreStemDirection? StemDirection,
        ScoreFingeringDocument? Fingering,
        ScoreAccidental? Accidental,
        ScoreFermata? Fermata,
        ScoreArticulation? Articulation = null,
        ScoreOrnament? Ornament = null,
        ScoreAccidental? AccidentalMark = null,
        ScoreSlurDocument? Slur = null,
        ScoreArpeggio? Arpeggio = null,
        ScoreGlissandoDocument? Glissando = null,
        int SoundingOctavesAboveNotated = 0,
        IReadOnlyList<ScoreBeamDocument>? Beams = null,
        double? StemEndYInTenths = null,
        string? Voice = null,
        ScoreTremoloDocument? Tremolo = null);

    private sealed record ScoreGraceNoteDocument(
        PitchDocument Pitch,
        NoteValueDocument NoteValue,
        double BeatOffset,
        Staff Staff,
        bool HasSlash,
        bool IsChordContinuation,
        ScoreStemDirection? StemDirection,
        ScoreAccidental? Accidental,
        ScoreSlurDocument? Slur,
        int SoundingOctavesAboveNotated,
        IReadOnlyList<ScoreBeamDocument> Beams,
        string? Voice);

    private sealed record ScoreTremoloDocument(int Marks, ScoreTremoloKind Kind);

    private sealed record ScoreRestDocument(
        NoteValueDocument NoteValue,
        int MeasureIndex,
        double BeatOffset,
        Staff Staff,
        bool IsMeasureRest = false,
        string? Voice = null);

    private sealed record PitchDocument(NoteLetter Letter, int Alter, int Octave);

    private sealed record NoteValueDocument(
        int Denominator,
        int Dots,
        int TupletActualNotes = 1,
        int TupletNormalNotes = 1);

    private sealed record ScoreFingeringDocument(
        int Number,
        ScoreFingeringPlacement? Placement);

    private sealed record ScoreBeamDocument(int Number, ScoreBeamKind Kind);

    private sealed record ScoreBarlineDocument(
        ScoreBarlineStyle Style = ScoreBarlineStyle.Regular,
        ScoreRepeatDirection? Repeat = null,
        int RepeatTimes = 2,
        ScoreEndingDocument? Ending = null,
        ScoreFermata? Fermata = null,
        ScoreBarlineMark? Mark = null,
        int MarkCount = 1);

    private sealed record ScoreDirectionDocument(
        ScoreDirectionKind Kind,
        double BeatOffset,
        Staff Staff,
        string Text = "",
        bool IsBelow = false,
        int Number = 1,
        double? QuarterNotesPerMinute = null);

    private sealed record ScoreEndingDocument(string Numbers, ScoreEndingType Type);

    private sealed record ScoreSlurDocument(bool IsStart, int Number, ScoreSlurDocument? Next = null);

    private sealed record ScoreGlissandoDocument(bool IsStart, int Number, ScoreGlissandoKind Kind);
}
