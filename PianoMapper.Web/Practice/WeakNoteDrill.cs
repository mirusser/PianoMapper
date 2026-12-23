using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>
/// Which staff and range a weak-note drill plays. The learner's own staff and range stay as long as they hold a weak note,
/// so a drill only changes what stands in its way. Weak notes come worst first, and one recorded without a staff counts on
/// either staff.
/// </summary>
internal static class WeakNoteDrill
{
    /// <summary>
    /// The ranges whose notes a drill picks by weakness, the easiest first: few notes before many, then few sharps and flats
    /// before many.
    /// </summary>
    private static readonly SightReadingPresetId[] DrillRanges =
    [
        SightReadingPresetId.FiveNote,
        SightReadingPresetId.OneOctave,
        SightReadingPresetId.AMinor,
        SightReadingPresetId.GMajor,
        SightReadingPresetId.FMajor,
        SightReadingPresetId.DMajor,
        SightReadingPresetId.BFlatMajor,
        SightReadingPresetId.LedgerLines,
    ];

    /// <summary>
    /// Accidental exercises follow their own spelling rules and only lean toward the weak notes, so they are used just for the
    /// notes no other range has (C sharp 4 and E flat 4 on the treble staff).
    /// </summary>
    private static readonly SightReadingPresetId[] LastResort = [SightReadingPresetId.Accidentals];

    /// <summary>
    /// Any weak note is enough, except the bass staff's F4: only chord exercises ask for it, and those play whole chords.
    /// </summary>
    internal static DrillAvailability GetAvailability(IReadOnlyList<NoteMastery> weakNotes)
    {
        ArgumentNullException.ThrowIfNull(weakNotes);
        if (weakNotes.Count == 0)
        {
            return DrillAvailability.Unavailable("No weak notes yet. Play a few more exercises first.");
        }

        return Choose(weakNotes, Staff.Treble, isGrandStaff: true, SightReadingPresetId.FiveNote) is null
            ? DrillAvailability.Unavailable("Your weak notes are not in any range that can be drilled.")
            : DrillAvailability.Available;
    }

    /// <summary>The staff and range for a drill, starting from the learner's own; null when no range has any of the notes.</summary>
    internal static (Staff Staff, SightReadingPresetId PresetId)? Choose(
        IReadOnlyList<NoteMastery> weakNotes,
        Staff staff,
        bool isGrandStaff,
        SightReadingPresetId presetId) =>
        Choose(DrillRanges, weakNotes, staff, isGrandStaff, presetId) ??
        Choose(LastResort, weakNotes, staff, isGrandStaff, presetId);

    private static (Staff Staff, SightReadingPresetId PresetId)? Choose(
        SightReadingPresetId[] ranges,
        IReadOnlyList<NoteMastery> weakNotes,
        Staff chosenStaff,
        bool isGrandStaff,
        SightReadingPresetId chosenRange)
    {
        Staff otherStaff = chosenStaff == Staff.Treble ? Staff.Bass : Staff.Treble;
        foreach (Staff staff in new[] { chosenStaff, otherStaff })
        {
            Staff[] staves = isGrandStaff ? [chosenStaff, otherStaff] : [staff];
            NoteMastery[] drillable = weakNotes.Where(note => ranges.Any(range => HasNote(range, staves, note))).ToArray();
            if (drillable.Length > 0)
            {
                bool isRangeKept = ranges.Contains(chosenRange) && drillable.Any(note => HasNote(chosenRange, staves, note));
                return (staff, isRangeKept ? chosenRange : ChooseRange(ranges, staves, drillable));
            }
        }

        return null;
    }

    /// <summary>
    /// The range with the weakest note and, among several, with the next weakest ones too, as far as a drill is sure to bring
    /// them back; the easiest of those that are left.
    /// </summary>
    private static SightReadingPresetId ChooseRange(SightReadingPresetId[] ranges, Staff[] staves, NoteMastery[] weakestFirst)
    {
        foreach (NoteMastery note in weakestFirst.Take(SightReadingExerciseComposer.DrilledWeakNoteCount))
        {
            SightReadingPresetId[] rangesWithNote = ranges.Where(range => HasNote(range, staves, note)).ToArray();
            if (rangesWithNote.Length > 0)
            {
                ranges = rangesWithNote;
            }
        }

        return ranges[0];
    }

    private static bool HasNote(SightReadingPresetId range, Staff[] staves, NoteMastery note) =>
        staves.Any(staff => (note.Staff ?? staff) == staff &&
            SightReadingExerciseComposer.GetRangePitches(staff, range).Contains(note.Pitch));
}
