using Pianoer.Music;
using Pianoer.Rendering;

namespace Pianoer.Web.Rendering;

/// <summary>
/// Caller-owned memo of the live grand staff's <see cref="LiveGrandStaffRenderState"/>. The live staff is refreshed
/// every ~16 ms for as long as audio is on, yet once its cursor line is separated out and the browser grows a held
/// note's tail from the audio clock, the scene depends on the clock only through its start, the visible page and, while a
/// note is held, the measure the clock is in (a held note splits at each barline). Every tick between two key events, two
/// measures or two pages would rebuild and compare exactly the same scenes, at a cost that grows with the notes the
/// timeline still retains. This hands back the previous state for such ticks.
/// </summary>
internal sealed class LiveGrandStaffRenderMemo
{
    // How far past a barline the clock has to be for a scene built then to hold for the
    // rest of the measure. Far above the comparison tolerance the live layout splits notes at.
    private const double SettledBeats = 0.000001;

    private Inputs? rememberedInputs;
    private LiveGrandStaffRenderState rememberedState;

    /// <summary>
    /// Returns the state remembered for these inputs, or calls <paramref name="build"/>, which must build exactly the
    /// state those inputs describe, and remembers its result.
    /// </summary>
    /// <param name="notes">The notes on the audio clock, as played.</param>
    /// <param name="startTime">Where the staff's own time axis starts on the audio clock (<see cref="FreePlayClock"/>).</param>
    /// <param name="currentTime">The time on the staff's axis.</param>
    /// <param name="isTimelineSnapshot">The list is a versioned snapshot from NoteTimeline, whose identity changes on every note mutation.</param>
    internal LiveGrandStaffRenderState GetOrBuild(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan? startTime,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        bool showNoteLabels,
        bool simpleNoteLabels,
        Func<LiveGrandStaffRenderState> build,
        bool isTimelineSnapshot = false,
        bool fixedStaffHeight = false)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(build);

        int firstVisibleMeasure = GrandStaffLayout.GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo);
        // NoteTimeline publishes a new snapshot object whenever a note changes. On idle ticks
        // the same snapshot lets us skip even looking at the individual notes.
        bool hasHeldNotes = isTimelineSnapshot && rememberedInputs is { } previous &&
            ReferenceEquals(previous.TimelineSnapshot, notes)
            ? previous.HasHeldNotes
            : notes.Any(note => note.ReleaseTime is null);
        int? heldNoteMeasure = hasHeldNotes
            ? GrandStaffLayout.GetLiveCurrentMeasure(currentTime, timeSignature, tempo)
            : null;
        if (rememberedInputs is { } remembered &&
            remembered.Matches(
                notes,
                startTime,
                firstVisibleMeasure,
                heldNoteMeasure,
                timeSignature,
                tempo,
                showNoteLabels,
                simpleNoteLabels,
                fixedStaffHeight))
        {
            return rememberedState;
        }

        LiveGrandStaffRenderState state = build();
        // Exactly on a barline a note held from the previous measure still lacks its continuation.
        rememberedInputs = heldNoteMeasure is null ||
            MusicalTime.DurationToBeats(currentTime, tempo) % timeSignature.Numerator > SettledBeats
            ? new Inputs(
                isTimelineSnapshot ? notes : null,
                isTimelineSnapshot ? [] : notes.Select(note => (note.Pitch, note.StartTime, note.ReleaseTime)).ToArray(),
                hasHeldNotes,
                startTime,
                firstVisibleMeasure,
                heldNoteMeasure,
                timeSignature,
                tempo,
                showNoteLabels,
                simpleNoteLabels,
                fixedStaffHeight)
            : null;
        rememberedState = state;
        return state;
    }

    private sealed class Inputs(
        IReadOnlyList<PerformedNote>? timelineSnapshot,
        (Pitch Pitch, TimeSpan StartTime, TimeSpan? ReleaseTime)[] notes,
        bool hasHeldNotes,
        TimeSpan? startTime,
        int firstVisibleMeasure,
        int? heldNoteMeasure,
        TimeSignature timeSignature,
        Tempo tempo,
        bool showNoteLabels,
        bool simpleNoteLabels,
        bool fixedStaffHeight)
    {
        internal IReadOnlyList<PerformedNote>? TimelineSnapshot { get; } = timelineSnapshot;
        internal bool HasHeldNotes { get; } = hasHeldNotes;

        internal bool Matches(
            IReadOnlyList<PerformedNote> otherNotes,
            TimeSpan? otherStartTime,
            int otherFirstVisibleMeasure,
            int? otherHeldNoteMeasure,
            TimeSignature otherTimeSignature,
            Tempo otherTempo,
            bool otherShowNoteLabels,
            bool otherSimpleNoteLabels,
            bool otherFixedStaffHeight)
        {
            if (startTime != otherStartTime ||
                firstVisibleMeasure != otherFirstVisibleMeasure ||
                heldNoteMeasure != otherHeldNoteMeasure ||
                timeSignature != otherTimeSignature ||
                tempo != otherTempo ||
                showNoteLabels != otherShowNoteLabels ||
                simpleNoteLabels != otherSimpleNoteLabels ||
                fixedStaffHeight != otherFixedStaffHeight)
            {
                return false;
            }

            if (TimelineSnapshot is not null)
            {
                return ReferenceEquals(TimelineSnapshot, otherNotes);
            }

            if (notes.Length != otherNotes.Count)
            {
                return false;
            }

            for (int index = 0; index < notes.Length; index++)
            {
                PerformedNote note = otherNotes[index];
                if (notes[index] != (note.Pitch, note.StartTime, note.ReleaseTime))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
