using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

internal static class GrandStaffPlayedBars
{
    /// <summary>
    /// Places the played bars of a row's measures on their time axes. A key of its written note's pitch shares that note's
    /// height, so the two can be compared; a wrong key stands at its own pitch on the staff of the note it was graded against,
    /// and an extra key at its own pitch (at the octave an octave-shift line over its staff writes it in), each with the
    /// ledger lines that tell it and, at its press, the sign its line or space needs to read as its own pitch. A grace note's
    /// key is a right one, where its grace note is written.
    /// </summary>
    internal static IReadOnlyList<GrandStaffPlayedBar> Build(
        IReadOnlyList<PlayedBarSpan> spans,
        Score score,
        GrandStaffStaticScoreParts staticParts,
        int firstVisibleMeasure,
        int visibleMeasureCount)
    {
        if (spans.Count == 0)
        {
            return [];
        }

        Dictionary<ScoreNote, double> noteYs = GetVisibleNoteYs(score, staticParts);
        int lastMeasureExclusive = Math.Min(score.Measures.Count, firstVisibleMeasure + visibleMeasureCount);
        var bars = new List<GrandStaffPlayedBar>();
        foreach (PlayedBarSpan span in spans)
        {
            int measure = span.WrittenMeasureIndex;
            if (measure < firstVisibleMeasure || measure >= lastMeasureExclusive ||
                !staticParts.NotationMeasureLayouts.TryGetValue(measure, out ScoreNotationMeasureLayout layout))
            {
                continue;
            }

            double measureStartBeat = staticParts.Timing.GetMeasureStartBeats(measure);
            ScoreNote? writtenNote = span.WrittenNote;
            bool isWrongPitch = span.GraceNote is null &&
                (writtenNote is null || span.Pitch.MidiNumber != writtenNote.Pitch.MidiNumber);
            string? accidental = isWrongPitch && span.HasStart
                ? GetAccidental(span.Pitch, writtenNote, staticParts.Timing.KeyFifthsByMeasure[measure])
                : null;
            double y;
            IReadOnlyList<double> ledgerLineYs = [];
            if (writtenNote is null || isWrongPitch || !noteYs.TryGetValue(writtenNote, out y))
            {
                StaffPlacement position = span.GraceNote is { } graceNote
                    ? GrandStaffLayout.GetPosition(GrandStaffGraceNoteBuilder.GetNotatedPitch(graceNote), graceNote.Staff)
                    : writtenNote is not null
                        ? GetWrongKeyPosition(span.Pitch, writtenNote, score)
                        : GetExtraKeyPosition(span.Pitch, measureStartBeat + span.StartBeat, staticParts.OctaveShifts);
                y = staticParts.VerticalFit.Map(
                    GrandStaffLayout.SeparateStaffY(position.Y, position.Staff, staticParts.TrebleLift));
                ledgerLineYs = [.. position.LedgerLineYs.Select(ledgerY => staticParts.VerticalFit.Map(
                    GrandStaffLayout.SeparateStaffY(ledgerY, position.Staff, staticParts.TrebleLift)))];
            }

            bars.Add(new GrandStaffPlayedBar(
                layout.GetTimeX(span.StartBeat),
                layout.GetTimeX(span.EndBeat),
                y,
                span.HasStart,
                span.HasEnd,
                span.IsHeld ? measureStartBeat + span.StartBeat : null,
                span.IsHeld ? measureStartBeat + span.EndBeat : null,
                isWrongPitch,
                accidental)
            {
                LedgerLineYs = ledgerLineYs,
            });
        }

        return bars;
    }

    // A wrong key reads at the octave its note is written in (under an octave-shift line too), on the staff that needs fewer
    // ledger lines for it. Keys pressed together are paired with notes by time alone, so only around middle C, where both
    // staves need the same, does the staff of its note decide.
    internal static StaffPlacement GetWrongKeyPosition(Pitch key, ScoreNote gradedNote, Score score)
    {
        var notated = new Pitch(key.Letter, key.Alter, key.Octave - gradedNote.SoundingOctavesAboveNotated);
        StaffPlacement treble = GrandStaffLayout.GetPosition(notated, Staff.Treble);
        StaffPlacement bass = GrandStaffLayout.GetPosition(notated, Staff.Bass);
        int trebleLedgerLines = treble.LedgerLineYs.Count;
        int bassLedgerLines = bass.LedgerLineYs.Count;
        if (trebleLedgerLines != bassLedgerLines)
        {
            return trebleLedgerLines < bassLedgerLines ? treble : bass;
        }

        return GrandStaffSceneBuilder.GetNotationStaff(score, gradedNote) == Staff.Treble ? treble : bass;
    }

    // The sign a wrong or extra key needs before its press so its line or space reads as its own pitch. Input spells every
    // black key as a sharp, so a black key always shows its sign (where the key signature has it too, that only repeats it).
    // A white key shows a natural where the key signature, or the altered note it was graded against on that same line or
    // space, would make it read altered; other accidentals earlier in the measure are not followed.
    internal static string? GetAccidental(Pitch key, ScoreNote? gradedNote, int keyFifths)
    {
        if (key.Alter != 0)
        {
            return GrandStaffSceneBuilder.GetAccidentalGlyph(key.Alter);
        }

        return gradedNote is { Pitch.Alter: not 0 } && gradedNote.Pitch.DiatonicIndex == key.DiatonicIndex
            ? GrandStaffSceneBuilder.GetAccidentalGlyph(ScoreAccidental.Natural)
            : GrandStaffSceneBuilder.GetScoreAccidentalGlyph(key, keyFifths);
    }

    /// <summary>
    /// Places the wrong keys note checking shows, each at the column of the note it was graded against, at its own pitch on
    /// the staff that reads it best, with the ledger lines and the sign its line or space needs (as a played bar's press).
    /// A key whose note is outside the row is left out.
    /// </summary>
    internal static IReadOnlyList<GrandStaffWrongKey> BuildWrongKeys(
        IReadOnlyList<WrongKeyPress> wrongKeys,
        Score score,
        GrandStaffStaticScoreParts staticParts,
        Func<double, double?> getColumnX)
    {
        if (wrongKeys.Count == 0)
        {
            return [];
        }

        var ghosts = new List<GrandStaffWrongKey>(wrongKeys.Count);
        foreach (WrongKeyPress wrongKey in wrongKeys)
        {
            if (getColumnX(wrongKey.Beats) is not double x)
            {
                continue;
            }

            StaffPlacement position = GetWrongKeyPosition(wrongKey.Key, wrongKey.GradedNote, score);
            ghosts.Add(new GrandStaffWrongKey(
                x,
                staticParts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, position.Staff, staticParts.TrebleLift)),
                GetAccidental(
                    wrongKey.Key,
                    wrongKey.GradedNote,
                    staticParts.Timing.KeyFifthsByMeasure[wrongKey.GradedNote.MeasureIndex]),
                IsBesideWholeNote: wrongKey.GradedNote.NoteValue.Denominator == 1)
            {
                LedgerLineYs = [.. position.LedgerLineYs.Select(ledgerY => staticParts.VerticalFit.Map(
                    GrandStaffLayout.SeparateStaffY(ledgerY, position.Staff, staticParts.TrebleLift)))],
            });
        }

        return ghosts;
    }

    // A key nobody wrote stands on the staff its pitch falls on, at the octave that staff's octave-shift line, if one is in
    // force at the beat, writes it in, as a written note there would be.
    private static StaffPlacement GetExtraKeyPosition(Pitch key, double beat, IReadOnlyList<GrandStaffOctaveShift> octaveShifts)
    {
        StaffPlacement position = GrandStaffLayout.GetLivePosition(key);
        foreach (GrandStaffOctaveShift octaveShift in octaveShifts)
        {
            if (octaveShift.Staff == position.Staff && octaveShift.StartBeat <= beat && beat < octaveShift.EndBeat)
            {
                var notated = new Pitch(key.Letter, key.Alter, key.Octave - octaveShift.SoundingOctavesAboveNotated);
                return GrandStaffLayout.GetPosition(notated, position.Staff);
            }
        }

        return position;
    }

    private static Dictionary<ScoreNote, double> GetVisibleNoteYs(Score score, GrandStaffStaticScoreParts staticParts)
    {
        var noteYs = new Dictionary<ScoreNote, double>(ReferenceEqualityComparer.Instance);
        foreach (GrandStaffNote note in staticParts.Notes)
        {
            if (note.Address is { } address)
            {
                noteYs.TryAdd(score.Measures[address.MeasureIndex].Notes[address.NoteIndex], note.Y);
            }
        }

        return noteYs;
    }
}
