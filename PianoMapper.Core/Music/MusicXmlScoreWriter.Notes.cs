using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Music;

// The notes and rests of a measure, with the notations they carry.
public sealed partial class MusicXmlScoreWriter
{
    private const int TrebleFirstVoice = 1;
    private const int BassFirstVoice = 5;

    private static readonly (ScoreArticulation Articulation, string ElementName)[] ArticulationElements =
    [
        (ScoreArticulation.Staccato, "staccato"),
        (ScoreArticulation.Tenuto, "tenuto"),
        (ScoreArticulation.Accent, "accent"),
        (ScoreArticulation.Staccatissimo, "staccatissimo"),
        (ScoreArticulation.StrongAccent, "strong-accent"),
        (ScoreArticulation.BreathMark, "breath-mark"),
        (ScoreArticulation.Caesura, "caesura"),
    ];

    private static readonly (ScoreOrnament Ornament, string ElementName)[] OrnamentElements =
    [
        (ScoreOrnament.TrillMark, "trill-mark"),
        (ScoreOrnament.Turn, "turn"),
        (ScoreOrnament.InvertedTurn, "inverted-turn"),
        (ScoreOrnament.Mordent, "mordent"),
        (ScoreOrnament.InvertedMordent, "inverted-mordent"),
        (ScoreOrnament.Shake, "shake"),
    ];

    /// <summary>
    /// One thing written at one time on one staff: a note with the chord notes stacked on it, or a rest. Its duration is
    /// how far it moves the reader's cursor: the first note's, or a whole-measure rest's measure.
    /// </summary>
    private sealed record MeasureEvent(IReadOnlyList<ScoreNote> Notes, ScoreRest? Rest, Staff Staff, int Onset, int Duration);

    // Each event is written at its own onset: the cursor moves there with <forward> or <backup> first. The notes keep the
    // measure's order, and so do the rests, so the reader lists them as they were.
    private static void WriteEvents(XElement measureElement, ScoreMeasure measure, PartState state, bool isLastMeasure)
    {
        IReadOnlyList<MeasureEvent> events = GetEvents(measure, state);
        string[] voices = AssignVoices(events);
        List<ScoreGraceNote> graceNotes = [.. measure.GraceNotes];
        int cursor = 0;
        int furthest = 0;
        for (int index = 0; index < events.Count; index++)
        {
            MeasureEvent measureEvent = events[index];
            MoveCursor(measureElement, ref cursor, measureEvent.Onset, voices[index], measureEvent.Staff);
            foreach (ScoreGraceNote graceNote in TakeGraceNotes(graceNotes, measureEvent, voices[index], state))
            {
                WriteGraceNote(measureElement, graceNote, voices[index], state);
            }

            if (measureEvent.Rest is { } rest)
            {
                measureElement.Add(WriteRest(rest, measureEvent.Duration, voices[index], state));
            }

            for (int position = 0; position < measureEvent.Notes.Count; position++)
            {
                ScoreNote note = measureEvent.Notes[position];
                if (note.SoundingOctavesAboveNotated != state.ActiveOctaveShifts.GetValueOrDefault(note.Staff))
                {
                    ChangeOctaveShift(measureElement, note.SoundingOctavesAboveNotated, note.Staff, state);
                }

                measureElement.Add(WriteNote(note, isChord: position > 0, voices[index], state));
            }

            cursor += measureEvent.Duration;
            furthest = Math.Max(furthest, cursor);
            foreach (ScoreNote note in measureEvent.Notes.Where(state.OctaveShiftEnds.Contains))
            {
                ChangeOctaveShift(measureElement, 0, note.Staff, state);
            }
        }

        // What stands before the closing barline has no note after it.
        foreach (ScoreGraceNote graceNote in graceNotes)
        {
            string voice = graceNote.Voice ?? GetFirstVoice(graceNote.Staff).ToString(CultureInfo.InvariantCulture);
            MoveCursor(measureElement, ref cursor, state.ToDivisions(graceNote.BeatOffset), voice, graceNote.Staff);
            WriteGraceNote(measureElement, graceNote, voice, state);
            furthest = Math.Max(furthest, cursor);
        }

        // An implicit (pickup) measure is as long as the reader's cursor gets, so a short one is filled out.
        if (measure.LengthInBeats is not null && state.GetLengthInDivisions(measure) is var length && furthest < length)
        {
            MoveCursor(measureElement, ref cursor, length, TrebleFirstVoice.ToString(CultureInfo.InvariantCulture), Staff.Treble);
        }

        if (isLastMeasure && state.ActiveOctaveShifts.Count > 0)
        {
            MoveCursor(measureElement, ref cursor, Math.Max(furthest, state.GetLengthInDivisions(measure)),
                TrebleFirstVoice.ToString(CultureInfo.InvariantCulture), Staff.Treble);
            foreach (Staff staff in state.ActiveOctaveShifts.Keys.ToArray())
            {
                ChangeOctaveShift(measureElement, 0, staff, state);
            }
        }
    }

    /// <summary>Takes the grace notes that stand before an event: those of its staff, its onset and its voice.</summary>
    private static ScoreGraceNote[] TakeGraceNotes(
        List<ScoreGraceNote> graceNotes, MeasureEvent measureEvent, string voice, PartState state)
    {
        ScoreGraceNote[] taken =
        [
            .. graceNotes.Where(note =>
                note.Staff == measureEvent.Staff &&
                state.ToDivisions(note.BeatOffset) == measureEvent.Onset &&
                (note.Voice is null || note.Voice == voice)),
        ];
        graceNotes.RemoveAll(taken.Contains);
        return taken;
    }

    private static void WriteGraceNote(XElement measureElement, ScoreGraceNote note, string voice, PartState state)
    {
        if (note.SoundingOctavesAboveNotated != state.ActiveOctaveShifts.GetValueOrDefault(note.Staff))
        {
            ChangeOctaveShift(measureElement, note.SoundingOctavesAboveNotated, note.Staff, state);
        }

        var element = new XElement("note", new XElement("grace", note.HasSlash ? new XAttribute("slash", "yes") : null));
        if (note.IsChordContinuation)
        {
            element.Add(new XElement("chord"));
        }

        element.Add(WritePitch(note.Pitch), new XElement(VoiceElementName, voice));
        AddNoteType(element, note.NoteValue);
        AddAccidental(element, note.Accidental);
        AddStem(element, note.StemDirection, endYInTenths: null);
        element.Add(new XElement(StaffElementName, GetStaffNumber(note.Staff)));
        AddBeams(element, note.Beams);
        if (note.Slur is { } slur)
        {
            element.Add(new XElement("notations", WriteSlurs(slur)));
        }

        measureElement.Add(element);
    }

    private static List<MeasureEvent> GetEvents(ScoreMeasure measure, PartState state)
    {
        var chords = new List<MeasureEvent>();
        List<ScoreNote>? chord = null;
        foreach (var note in measure.Notes)
        {
            int onset = state.ToDivisions(note.BeatOffset);
            if (note.IsChordContinuation && chord is not null && chords[^1].Onset == onset)
            {
                chord.Add(note);
                continue;
            }

            // A chord note with nothing to stack on at its onset is written as a note of its own.
            chord = [note];
            chords.Add(new MeasureEvent(chord, null, note.Staff, onset, state.ToDivisions(note.NoteValue)));
        }

        int measureLength = state.GetLengthInDivisions(measure);
        var rests = measure.Rests
            .Select(rest => new MeasureEvent(
                [],
                rest,
                rest.Staff,
                state.ToDivisions(rest.BeatOffset),
                rest.IsMeasureRest ? measureLength : state.ToDivisions(rest.NoteValue)))
            .ToList();

        // Merged by staff and onset, without reordering either list.
        var events = new List<MeasureEvent>(chords.Count + rests.Count);
        int chordIndex = 0;
        int restIndex = 0;
        while (chordIndex < chords.Count || restIndex < rests.Count)
        {
            bool isRestNext = chordIndex == chords.Count ||
                (restIndex < rests.Count && IsBefore(rests[restIndex], chords[chordIndex]));
            events.Add(isRestNext ? rests[restIndex++] : chords[chordIndex++]);
        }

        return events;
    }

    private static bool IsBefore(MeasureEvent first, MeasureEvent second) =>
        first.Staff != second.Staff ? first.Staff < second.Staff : first.Onset < second.Onset;

    // Notation programs expect the notes that overlap on one staff in voices of their own: each event takes the lowest
    // voice that is free by its onset. The treble staff's voices start at 1 and the bass staff's at 5.
    private static string[] AssignVoices(IReadOnlyList<MeasureEvent> events)
    {
        string[] voices = new string[events.Count];
        foreach (var staffEvents in Enumerable.Range(0, events.Count).GroupBy(index => events[index].Staff))
        {
            var writtenVoices = staffEvents.Select(index => GetWrittenVoice(events[index])).OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            var voiceEnds = new List<int>();
            var generatedVoices = new List<string>();
            int nextVoice = GetFirstVoice(staffEvents.Key);
            foreach (int index in staffEvents.OrderBy(index => events[index].Onset))
            {
                MeasureEvent measureEvent = events[index];
                if (GetWrittenVoice(measureEvent) is { } writtenVoice)
                {
                    voices[index] = writtenVoice;
                    continue;
                }

                int voice = voiceEnds.FindIndex(end => end <= measureEvent.Onset);
                if (voice < 0)
                {
                    voice = voiceEnds.Count;
                    voiceEnds.Add(0);
                    string generated;
                    do
                    {
                        generated = (nextVoice++).ToString(CultureInfo.InvariantCulture);
                    }
                    while (writtenVoices.Contains(generated));

                    generatedVoices.Add(generated);
                }

                voiceEnds[voice] = measureEvent.Onset + measureEvent.Duration;
                voices[index] = generatedVoices[voice];
            }
        }

        return voices;
    }

    private static int GetFirstVoice(Staff staff) => staff == Staff.Bass ? BassFirstVoice : TrebleFirstVoice;

    private static string? GetWrittenVoice(MeasureEvent measureEvent) =>
        measureEvent.Rest?.Voice ?? measureEvent.Notes.FirstOrDefault()?.Voice;

    private static void MoveCursor(XElement measureElement, ref int cursor, int target, string voice, Staff staff)
    {
        if (target > cursor)
        {
            measureElement.Add(new XElement(
                "forward",
                new XElement(DurationElementName, target - cursor),
                new XElement(VoiceElementName, voice),
                new XElement(StaffElementName, GetStaffNumber(staff))));
        }
        else if (target < cursor)
        {
            measureElement.Add(new XElement("backup", new XElement(DurationElementName, cursor - target)));
        }

        cursor = target;
    }

    // An octave shift belongs to its own staff; a change takes a stop and, when needed, a new start.
    private static void ChangeOctaveShift(XElement measureElement, int octaves, Staff staff, PartState state)
    {
        if (state.ActiveOctaveShifts.Remove(staff, out int previousOctaves))
        {
            measureElement.Add(WriteOctaveShift("stop", previousOctaves, staff));
        }

        if (octaves != 0)
        {
            measureElement.Add(WriteOctaveShift(octaves > 0 ? "down" : "up", octaves, staff));
            state.ActiveOctaveShifts.Add(staff, octaves);
        }
    }

    private static XElement WriteOctaveShift(string type, int octaves, Staff staff) =>
        new(
            "direction",
            new XAttribute(PlacementAttributeName, octaves > 0 ? AbovePlacement : BelowPlacement),
            new XElement(
                DirectionTypeElementName,
                new XElement(
                    "octave-shift",
                    new XAttribute(TypeAttributeName, type),
                    new XAttribute(NumberAttributeName, GetStaffNumber(staff)),
                    new XAttribute("size", Math.Abs(octaves) switch
                    {
                        1 => "8",
                        2 => "15",
                        3 => "22",
                        _ => throw new NotSupportedException($"An octave shift of {octaves} octaves cannot be written as MusicXML."),
                    }))),
            new XElement(StaffElementName, GetStaffNumber(staff)));

    private static XElement WriteNote(ScoreNote note, bool isChord, string voice, PartState state)
    {
        var element = new XElement("note");
        if (isChord)
        {
            element.Add(new XElement("chord"));
        }

        element.Add(WritePitch(note.Pitch), new XElement(DurationElementName, state.ToDivisions(note.NoteValue)));
        bool isTieStop = state.TieStops.Contains(note);
        if (isTieStop)
        {
            element.Add(new XElement("tie", new XAttribute(TypeAttributeName, "stop")));
        }

        if (note.TiesToNext)
        {
            element.Add(new XElement("tie", new XAttribute(TypeAttributeName, "start")));
        }

        element.Add(new XElement(VoiceElementName, voice));
        AddNoteType(element, note.NoteValue);
        AddAccidental(element, note.Accidental);
        AddTimeModification(element, note.NoteValue);
        AddStem(element, note.StemDirection, note.StemEndYInTenths);
        element.Add(new XElement(StaffElementName, GetStaffNumber(note.Staff)));
        AddBeams(element, GetBeams(note));
        var notations = WriteNotations(note, isTieStop);
        if (notations.HasElements)
        {
            element.Add(notations);
        }

        return element;
    }

    private static XElement WritePitch(Pitch pitch) => new(
        "pitch",
        new XElement("step", pitch.Letter.ToString()),
        pitch.Alter == 0 ? null : new XElement("alter", pitch.Alter),
        new XElement("octave", pitch.Octave));

    private static void AddAccidental(XElement element, ScoreAccidental? accidental)
    {
        if (accidental is { } value)
        {
            element.Add(new XElement("accidental", GetAccidentalValue(value)));
        }
    }

    private static void AddStem(XElement element, ScoreStemDirection? direction, double? endYInTenths)
    {
        if (direction is null)
        {
            return;
        }

        var stem = new XElement("stem", direction == ScoreStemDirection.Up ? "up" : "down");
        if (endYInTenths is { } endY)
        {
            stem.Add(new XAttribute("default-y", Format(endY)));
        }

        element.Add(stem);
    }

    private static XElement WriteRest(ScoreRest rest, int duration, string voice, PartState state)
    {
        var restElement = new XElement("rest");
        if (rest.IsMeasureRest)
        {
            restElement.Add(new XAttribute("measure", "yes"));
        }

        var element = new XElement(
            "note",
            restElement,
            new XElement(DurationElementName, rest.IsMeasureRest ? duration : state.ToDivisions(rest.NoteValue)),
            new XElement(VoiceElementName, voice));
        if (!rest.IsMeasureRest)
        {
            AddNoteType(element, rest.NoteValue);
            AddTimeModification(element, rest.NoteValue);
        }

        element.Add(new XElement(StaffElementName, GetStaffNumber(rest.Staff)));
        return element;
    }

    private static void AddNoteType(XElement element, NoteValue value)
    {
        element.Add(new XElement("type", value.Denominator switch
        {
            1 => "whole",
            2 => "half",
            4 => "quarter",
            8 => "eighth",
            16 => "16th",
            32 => "32nd",
            64 => "64th",
            128 => "128th",
            _ => throw new NotSupportedException($"A 1/{value.Denominator} note cannot be written as MusicXML."),
        }));
        for (int dot = 0; dot < value.Dots; dot++)
        {
            element.Add(new XElement("dot"));
        }
    }

    private static void AddTimeModification(XElement element, NoteValue value)
    {
        if (value is { TupletActualNotes: 1, TupletNormalNotes: 1 })
        {
            return;
        }

        element.Add(new XElement(
            "time-modification",
            new XElement("actual-notes", value.TupletActualNotes),
            new XElement("normal-notes", value.TupletNormalNotes)));
    }

    // A note from before beam levels were kept has only its primary beam's state, which is written as beam level 1.
    private static IReadOnlyList<ScoreBeam> GetBeams(ScoreNote note) => note.Beams.Count > 0
        ? note.Beams
        : note.BeamState switch
        {
            BeamState.Begin => [new ScoreBeam(1, ScoreBeamKind.Begin)],
            BeamState.Continue => [new ScoreBeam(1, ScoreBeamKind.Continue)],
            BeamState.End => [new ScoreBeam(1, ScoreBeamKind.End)],
            _ => [],
        };

    private static void AddBeams(XElement element, IReadOnlyList<ScoreBeam> beams)
    {
        foreach (var beam in beams)
        {
            element.Add(new XElement(
                "beam",
                new XAttribute(NumberAttributeName, beam.Number),
                beam.Kind switch
                {
                    ScoreBeamKind.Begin => "begin",
                    ScoreBeamKind.Continue => "continue",
                    ScoreBeamKind.End => "end",
                    ScoreBeamKind.ForwardHook => "forward hook",
                    ScoreBeamKind.BackwardHook => "backward hook",
                    _ => throw new ArgumentOutOfRangeException(nameof(beams), beam.Kind, "Unknown beam kind."),
                }));
        }
    }

    private static XElement WriteNotations(ScoreNote note, bool isTieStop)
    {
        var notations = new XElement("notations");
        if (isTieStop)
        {
            notations.Add(new XElement("tied", new XAttribute(TypeAttributeName, "stop")));
        }

        if (note.TiesToNext)
        {
            notations.Add(new XElement("tied", new XAttribute(TypeAttributeName, "start")));
        }

        if (note.Slur is { } slur)
        {
            notations.Add(WriteSlurs(slur));
        }

        if (note.Glissando is { } glissando)
        {
            string name = glissando.Kind == ScoreGlissandoKind.Slide ? "slide" : "glissando";
            notations.Add(WritePairing(name, glissando.IsStart, glissando.Number));
        }

        if (note.Ornament is not null || note.Tremolo is not null)
        {
            notations.Add(new XElement(
                "ornaments",
                OrnamentElements.Where(pair => note.Ornament?.HasFlag(pair.Ornament) == true).Select(pair => new XElement(pair.ElementName)),
                note.Tremolo is { } tremolo ? WriteTremolo(tremolo) : null));
        }

        if (note.Fingering is { } fingering)
        {
            var finger = new XElement("fingering", fingering.Number);
            if (fingering.Placement is { } placement)
            {
                finger.Add(new XAttribute("placement", placement == ScoreFingeringPlacement.Above ? "above" : "below"));
            }

            notations.Add(new XElement("technical", finger));
        }

        if (note.Articulation is { } articulation)
        {
            notations.Add(new XElement(
                "articulations",
                ArticulationElements
                    .Where(pair => articulation.HasFlag(pair.Articulation))
                    .Select(pair => new XElement(pair.ElementName))));
        }

        if (note.Fermata is { } fermata)
        {
            notations.Add(WriteFermata(fermata));
        }

        if (note.Arpeggio is { } arpeggio)
        {
            notations.Add(arpeggio == ScoreArpeggio.Arpeggiate
                ? new XElement("arpeggiate")
                : new XElement("non-arpeggiate", new XAttribute(TypeAttributeName, "bottom")));
        }

        if (note.AccidentalMark is { } accidentalMark)
        {
            notations.Add(new XElement("accidental-mark", GetAccidentalValue(accidentalMark)));
        }

        return notations;
    }

    private static IEnumerable<XElement> WriteSlurs(ScoreSlur slur) =>
        slur.Chain().Select(end => WritePairing("slur", end.IsStart, end.Number));

    private static XElement WriteTremolo(ScoreTremolo tremolo) =>
        new(
            "tremolo",
            new XAttribute(TypeAttributeName, tremolo.Kind switch
            {
                ScoreTremoloKind.Single => "single",
                ScoreTremoloKind.Start => "start",
                ScoreTremoloKind.Stop => "stop",
                _ => throw new ArgumentOutOfRangeException(nameof(tremolo), tremolo.Kind, "Unknown tremolo kind."),
            }),
            tremolo.Marks);

    private static XElement WritePairing(string name, bool isStart, int number) =>
        new(
            name,
            new XAttribute(TypeAttributeName, isStart ? "start" : "stop"),
            new XAttribute(NumberAttributeName, number));

    private static XElement WriteFermata(ScoreFermata fermata) =>
        new("fermata", new XAttribute(TypeAttributeName, fermata == ScoreFermata.Inverted ? "inverted" : "upright"));

    private static string GetAccidentalValue(ScoreAccidental accidental) => accidental switch
    {
        ScoreAccidental.Natural => "natural",
        ScoreAccidental.Sharp => "sharp",
        ScoreAccidental.Flat => "flat",
        ScoreAccidental.DoubleSharp => "double-sharp",
        ScoreAccidental.SharpSharp => "sharp-sharp",
        ScoreAccidental.DoubleFlat => "flat-flat",
        _ => throw new ArgumentOutOfRangeException(nameof(accidental), accidental, "Unknown accidental."),
    };
}
