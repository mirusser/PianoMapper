using System.Xml.Linq;

namespace PianoMapper.Music;

// Reading one <measure>: the part-wide state that carries from measure to measure, and the <attributes> content.
public sealed partial class MusicXmlScoreReader
{
    private const string BackupBeforeMeasureStartWarning = "backup before the measure start";
    private const string ImplicitAttributeName = "implicit";
    private const string MissingDivisionsWarning = "missing divisions";
    private const string MidMeasureKeyChangeWarning = "mid-measure key change";
    private const string NonTraditionalKeyWarning = "non-traditional key";

    // What carries from one measure of a part to the next.
    private sealed class PartState
    {
        internal int Divisions { get; set; } = 1;

        internal bool DivisionsSpecified { get; set; }

        internal bool HasReportedMissingDivisions { get; set; }

        /// <summary>The key signature in effect now.</summary>
        internal int KeyFifths { get; set; }

        /// <summary>The key the score opens with: the one given before the first note of the first measure, else C major.</summary>
        internal int InitialKeyFifths { get; set; }

        /// <summary>A key given after a measure's first note, which takes effect from the next measure.</summary>
        internal int? PendingKeyFifths { get; set; }

        internal TimeSignature TimeSignature { get; set; } = new(4, new NoteValue(4));

        /// <summary>The sign the opening <see cref="TimeSignature"/> is printed as.</summary>
        internal ScoreTimeSymbol? TimeSymbol { get; set; }

        internal TimeSignature CurrentTimeSignature { get; set; } = new(4, new NoteValue(4));

        internal bool TimeSpecified { get; set; }

        internal double QuarterNotesPerMinute { get; set; } = DefaultQuarterNotesPerMinute;

        internal double CurrentQuarterNotesPerMinute { get; set; } = DefaultQuarterNotesPerMinute;

        internal bool TempoSpecified { get; set; }

        internal Dictionary<Staff, (int Octaves, int Number)> ActiveOctaveShifts { get; } = [];

        /// <summary>How many staves the part declares (<c>&lt;staves&gt;</c>); one unless it says otherwise.</summary>
        internal int StaveCount { get; set; } = 1;

        /// <summary>The clef in effect on each staff, by its MusicXML staff number.</summary>
        internal Dictionary<int, ClefValue> Clefs { get; } = [];

        /// <summary>The (kind, id) pairs the score defines with <c>&lt;sound segno="..."&gt;</c> and <c>coda</c>.</summary>
        internal HashSet<(string Kind, string Id)> JumpTargets { get; } = [];

        /// <summary>The (target kind, id) pairs its <c>dalsegno</c> and <c>tocoda</c> jumps refer to.</summary>
        internal List<(string Kind, string Id)> JumpReferences { get; } = [];
    }

    private sealed record PartResult(IReadOnlyList<ScoreMeasure> Measures, PartState State);

    // What one measure collects while its children are read.
    private sealed class MeasureBuilder(int measureIndex)
    {
        internal int MeasureIndex { get; } = measureIndex;

        internal List<ScoreNote> Notes { get; } = [];

        internal List<ScoreRest> Rests { get; } = [];

        internal List<ScoreGraceNote> GraceNotes { get; } = [];

        internal int CursorDivisions;

        internal int LastNoteOnsetDivisions;

        internal int MaximumCursorDivisions;

        /// <summary>The key signature that takes effect at this measure's start, when it differs from the measure before.</summary>
        internal int? KeyFifths { get; set; }

        internal TimeSignature? TimeSignature { get; set; }
        internal ScoreTimeSymbol? TimeSymbol { get; set; }
        internal bool HasWrittenTimeSignature { get; set; }

        /// <summary>Whether a key change was given after this measure's first note and not yet followed by a note.</summary>
        internal bool HasKeyChangeAwaitingNote { get; set; }

        internal ScoreBarline? LeftBarline { get; set; }

        internal ScoreBarline? RightBarline { get; set; }

        internal List<ScoreDirection> Directions { get; } = [];
    }

    private static ScoreMeasure ReadMeasure(
        XElement measureElement,
        int measureIndex,
        PartState state,
        MusicXmlImportWarnings warnings)
    {
        var measure = new MeasureBuilder(measureIndex);
        if (state.PendingKeyFifths is { } pendingKeyFifths)
        {
            ApplyKeyAtMeasureStart(pendingKeyFifths, state, measure);
            state.PendingKeyFifths = null;
        }

        foreach (var element in measureElement.Elements())
        {
            string name = element.Name.LocalName;
            if (IgnoredPresentationElements.Contains(name) || IgnoredMeasureElements.Contains(name))
            {
                continue;
            }

            switch (name)
            {
                case "attributes":
                    ParseAttributes(element, state, measure, warnings);
                    break;
                case SoundElementName:
                    int offset = FindChild(element, "offset") is { } soundOffset ? ParseInt(soundOffset, "offset") : 0;
                    double soundBeat = GetDirectionBeatOffset(measure, state, offset);
                    if (ParseSound(element, state, measure, soundBeat, Staff.Treble, warnings) is { } soundTempo)
                    {
                        ApplyTempo(soundTempo, state, measure, warnings, soundBeat, Staff.Treble, measure.Directions.Count);
                    }

                    break;
                case HarmonyElementName:
                    ParseHarmony(element, state, measure, warnings);
                    break;
                case "figured-bass":
                    warnings.Add(name);
                    break;
                case "direction":
                    ParseDirection(element, state, measure, warnings);
                    ApplyOctaveShiftDirective(element, state);
                    break;
                case BarlineElementName:
                    ParseBarline(element, measure, warnings);
                    break;
                case "note":
                    ReportMissingDivisions(state, warnings);
                    if (measure.HasKeyChangeAwaitingNote)
                    {
                        warnings.Add(MidMeasureKeyChangeWarning);
                        measure.HasKeyChangeAwaitingNote = false;
                    }

                    Staff staff = ResolveStaff(element, state);
                    if (FindChild(element, GraceElementName) is { } graceElement)
                    {
                        if (ParseGraceNote(
                                element,
                                graceElement,
                                DivisionsToBeats(measure.CursorDivisions, state.Divisions, state.TimeSignature),
                                staff,
                                state.ActiveOctaveShifts.GetValueOrDefault(staff).Octaves,
                                warnings) is { } graceNote)
                        {
                            measure.GraceNotes.Add(graceNote);
                        }

                        break;
                    }

                    ParseNote(
                        element,
                        measureIndex,
                        state.Divisions,
                        state.DivisionsSpecified,
                        staff,
                        IsInDrawnClef(staff, state),
                        state.TimeSignature,
                        state.ActiveOctaveShifts.GetValueOrDefault(staff).Octaves,
                        ref measure.CursorDivisions,
                        ref measure.LastNoteOnsetDivisions,
                        measure.Notes,
                        measure.Rests,
                        warnings);
                    measure.MaximumCursorDivisions = Math.Max(
                        measure.MaximumCursorDivisions,
                        measure.CursorDivisions);
                    break;
                case "backup":
                    int backupDivisions = ParsePositiveInt(
                        RequiredChild(element, DurationElementName),
                        DurationElementName);
                    if (backupDivisions > measure.CursorDivisions)
                    {
                        // Spec-wise the cursor cannot go before the measure; the notes that follow only make sense
                        // from its first beat, so the move stops there.
                        warnings.Add(BackupBeforeMeasureStartWarning);
                        measure.CursorDivisions = 0;
                    }
                    else
                    {
                        measure.CursorDivisions -= backupDivisions;
                    }

                    break;
                case "forward":
                    measure.CursorDivisions += ParsePositiveInt(
                        RequiredChild(element, DurationElementName),
                        DurationElementName);
                    measure.MaximumCursorDivisions = Math.Max(
                        measure.MaximumCursorDivisions,
                        measure.CursorDivisions);
                    break;
                default:
                    throw Unsupported(name);
            }
        }

        ValidateBeamStemDirections(measure.Notes);
        // A voice identifier only distinguishes simultaneous lines on the same staff. Keep it when the staff has
        // several voices, so their beams stay independent in the practice view.
        var singleVoiceStaves = measure.Notes.Select(note => (note.Staff, note.Voice))
            .Concat(measure.Rests.Select(rest => (rest.Staff, rest.Voice))).GroupBy(item => item.Staff)
            .Where(group => group.Select(item => item.Voice).Distinct(StringComparer.Ordinal).Count() == 1)
            .Select(group => group.Key).ToHashSet();
        for (int index = 0; index < measure.Notes.Count; index++)
        {
            if (singleVoiceStaves.Contains(measure.Notes[index].Staff))
            {
                measure.Notes[index] = measure.Notes[index] with { Voice = null };
            }
        }

        for (int index = 0; index < measure.Rests.Count; index++)
        {
            if (singleVoiceStaves.Contains(measure.Rests[index].Staff))
            {
                measure.Rests[index] = measure.Rests[index] with { Voice = null };
            }
        }

        for (int index = 0; index < measure.GraceNotes.Count; index++)
        {
            if (singleVoiceStaves.Contains(measure.GraceNotes[index].Staff))
            {
                measure.GraceNotes[index] = measure.GraceNotes[index] with { Voice = null };
            }
        }

        return new ScoreMeasure(
            measure.Notes,
            measure.Rests,
            measure.KeyFifths,
            measure.LeftBarline,
            measure.RightBarline,
            measure.Directions.Count == 0 ? null : measure.Directions,
            GetMeasureLength(measureElement, measure, state),
            measure.TimeSignature)
        {
            TimeSymbol = measure.TimeSymbol,
            GraceNotes = measure.GraceNotes,
        };
    }

    private static double? GetMeasureLength(
        XElement measureElement,
        MeasureBuilder measure,
        PartState state)
    {
        string? value = measureElement.Attribute(ImplicitAttributeName)?.Value;
        if (value is not (null or "no" or "yes"))
        {
            throw new InvalidDataException(
                $"Invalid MusicXML <measure> {ImplicitAttributeName} value '{value}'.");
        }

        double lengthInBeats = value == "yes" && measure.MaximumCursorDivisions > 0
            ? DivisionsToBeats(measure.MaximumCursorDivisions, state.Divisions, state.TimeSignature)
            : state.CurrentTimeSignature.Numerator * MusicalTime.GetBeats(state.CurrentTimeSignature.BeatNoteValue, state.TimeSignature);
        return lengthInBeats == state.TimeSignature.Numerator ? null : lengthInBeats;
    }

    // Notes without a <divisions> before them still parse with one division per quarter note, the way a bare
    // fragment is usually written; that is said once instead of staying silent.
    private static void ReportMissingDivisions(PartState state, MusicXmlImportWarnings warnings)
    {
        if (state.DivisionsSpecified || state.HasReportedMissingDivisions)
        {
            return;
        }

        warnings.Add(MissingDivisionsWarning);
        state.HasReportedMissingDivisions = true;
    }

    private static void ApplyTempo(double tempo, PartState state, MeasureBuilder measure, MusicXmlImportWarnings warnings,
        double beatOffset, Staff staff, int firstDirectionIndex)
    {
        if (!double.IsFinite(tempo) || tempo <= 0)
        {
            throw new InvalidDataException("Invalid MusicXML tempo: a positive finite value is required.");
        }

        if (!state.TempoSpecified)
        {
            state.QuarterNotesPerMinute = tempo;
            state.TempoSpecified = true;
        }
        else if (tempo != state.CurrentQuarterNotesPerMinute)
        {
            warnings.Add("tempo change (practice uses opening tempo)");
            int metronomeIndex = measure.Directions.FindIndex(firstDirectionIndex, direction => direction.Kind == ScoreDirectionKind.Metronome);
            if (metronomeIndex >= 0)
            {
                measure.Directions[metronomeIndex] = measure.Directions[metronomeIndex] with { QuarterNotesPerMinute = tempo };
            }
            else
            {
                measure.Directions.Add(new ScoreDirection(ScoreDirectionKind.PlaybackTempo, beatOffset, staff, QuarterNotesPerMinute: tempo));
            }
        }

        state.CurrentQuarterNotesPerMinute = tempo;
    }

    private static void ApplyOctaveShiftDirective(XElement direction, PartState state)
    {
        if (ParseOctaveShiftDirective(direction) is not { } directive)
        {
            return;
        }

        Staff staff = ResolveStaff(direction, state);
        if (directive.IsStart)
        {
            if (state.ActiveOctaveShifts.ContainsKey(staff))
            {
                throw new NotSupportedException(
                    $"Unsupported MusicXML <{OctaveShiftElementName}>: " +
                    "overlapping octave shifts are not supported.");
            }

            state.ActiveOctaveShifts.Add(staff, (directive.Octaves, directive.Number));
            return;
        }

        if (!state.ActiveOctaveShifts.TryGetValue(staff, out var activeShift))
        {
            throw new InvalidDataException(
                $"Invalid MusicXML <{OctaveShiftElementName}>: stop has no active octave shift.");
        }

        if (directive.Number != activeShift.Number)
        {
            throw new InvalidDataException(
                $"Invalid MusicXML <{OctaveShiftElementName}>: stop number " +
                $"'{directive.Number}' does not match active number '{activeShift.Number}'.");
        }

        state.ActiveOctaveShifts.Remove(staff);
    }

    private static void ParseAttributes(
        XElement attributes,
        PartState state,
        MeasureBuilder measure,
        MusicXmlImportWarnings warnings)
    {
        bool hasReadKey = false;
        foreach (var element in attributes.Elements())
        {
            string name = element.Name.LocalName;
            if (IgnoredPresentationElements.Contains(name))
            {
                continue;
            }

            switch (name)
            {
                case "divisions":
                    state.Divisions = ParsePositiveInt(element, "divisions");
                    state.DivisionsSpecified = true;
                    break;
                case "key":
                    if (!hasReadKey)
                    {
                        ParseKeys(attributes, state, measure, warnings);
                        hasReadKey = true;
                    }

                    break;
                case TimeElementName:
                    var parsedTimeSignature = ParseTime(element, warnings);
                    ScoreTimeSymbol? timeSymbol = ParseTimeSymbol(element, warnings);
                    bool isOpeningTime = measure.MeasureIndex == 0 && !state.TimeSpecified;
                    if (isOpeningTime)
                    {
                        state.TimeSymbol = timeSymbol;
                    }

                    if (parsedTimeSignature != state.CurrentTimeSignature)
                    {
                        if (measure.HasWrittenTimeSignature)
                        {
                            throw new NotSupportedException("Unsupported MusicXML <time>: different meters within one measure.");
                        }

                        if (measure.CursorDivisions != 0 || measure.Notes.Count != 0 || measure.Rests.Count != 0)
                        {
                            throw new NotSupportedException("Unsupported MusicXML <time>: mid-measure meter change.");
                        }

                        if (isOpeningTime)
                        {
                            state.TimeSignature = parsedTimeSignature;
                        }
                        else
                        {
                            measure.TimeSignature = parsedTimeSignature;
                            measure.TimeSymbol = timeSymbol;
                            warnings.Add("meter change (count-in uses opening meter)");
                        }
                    }

                    measure.HasWrittenTimeSignature = true;
                    state.CurrentTimeSignature = parsedTimeSignature;
                    state.TimeSpecified = true;
                    break;
                case "staves":
                    int staffCount = ParsePositiveInt(element, "staves");
                    if (staffCount > 2)
                    {
                        throw Unsupported("staves");
                    }

                    state.StaveCount = staffCount;
                    break;
                case "clef":
                    ParseClef(element, state, warnings);
                    break;
                case "staff-details":
                case "part-symbol":
                case "instruments":
                case "directive":
                case "voice-directions":
                    warnings.Add(name);
                    break;
                case "footnote":
                case "level":
                    break;
                case "measure-style":
                    ValidateMeasureStyle(element, warnings);
                    break;
                default:
                    throw Unsupported(name);
            }
        }
    }

    // A <key> may be repeated per staff (number="1", "2"); the grand staff shares one signature, so they must agree.
    // A key without <fifths> lists its accidentals one by one (a non-traditional signature), which has no place in a
    // sharps-or-flats count: it is reported and the key stays what it was.
    private static void ParseKeys(
        XElement attributes,
        PartState state,
        MeasureBuilder measure,
        MusicXmlImportWarnings warnings)
    {
        var keyElements = attributes.Elements().Where(element => element.Name.LocalName == "key").ToArray();
        var fifthsPerKey = new List<int>();
        foreach (var keyElement in keyElements)
        {
            if (FindChild(keyElement, "fifths") is { } fifthsElement)
            {
                fifthsPerKey.Add(ParseInt(fifthsElement, "fifths"));
            }
            else if (FindChild(keyElement, "key-step") is not null)
            {
                warnings.Add(NonTraditionalKeyWarning);
            }
            else
            {
                throw new InvalidDataException("MusicXML element <key> requires <fifths>.");
            }
        }

        if (fifthsPerKey.Distinct().Count() > 1)
        {
            throw new NotSupportedException(
                "Unsupported MusicXML element <key>: different key signatures for the two staves.");
        }

        if (fifthsPerKey.Count == 0)
        {
            return;
        }

        int fifths = fifthsPerKey[0];
        if (measure.CursorDivisions == 0 && measure.Notes.Count == 0 && measure.Rests.Count == 0)
        {
            ApplyKeyAtMeasureStart(fifths, state, measure);
            return;
        }

        state.PendingKeyFifths = fifths;
        measure.HasKeyChangeAwaitingNote = true;
    }

    private static void ApplyKeyAtMeasureStart(int fifths, PartState state, MeasureBuilder measure)
    {
        if (measure.MeasureIndex == 0)
        {
            state.InitialKeyFifths = fifths;
        }
        else if (fifths != state.KeyFifths)
        {
            measure.KeyFifths = fifths;
        }

        state.KeyFifths = fifths;
    }
}
