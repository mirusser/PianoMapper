using Pianoer.Music;

namespace Pianoer.Web.Input;

/// <summary>
/// Tracks active notes by a stable, source-specific ID (e.g. <c>"midi:roland:0:60"</c>, <c>"pointer:3"</c>,
/// <c>"key:KeyA"</c>) so MIDI, pointer/touch, and computer-key input can all drive the same timeline and command
/// pipeline without any of them pretending to be a MIDI device. Two different sources holding the same pitch are
/// tracked independently — each with its own note-on/off lifecycle — so releasing one never affects the other.
/// The sustain pedal is one for all of them, as on a piano: it holds every note that is let go while it is down.
/// <see cref="BrowserMidiInputState"/> is a thin adapter that parses MIDI-specific events into calls on this type.
/// </summary>
internal sealed class BrowserNoteInputState(NoteTimeline timeline)
{
    private readonly Dictionary<string, PerformedNote> activeNotes = new(StringComparer.Ordinal);
    // Notes whose key is up and that only the pedal still holds.
    private readonly List<PerformedNote> pedalHeldNotes = [];
    private readonly HashSet<BrowserSustainPedalSource> downPedals = [];

    internal bool IsPedalDown => downPedals.Count > 0;

    internal bool IsVirtualPedalDown => downPedals.Contains(BrowserSustainPedalSource.VirtualControl);

    internal int ActiveNoteCount => activeNotes.Count;

    /// <summary>Whether a key or the pedal holds a note.</summary>
    internal bool HasSoundingNotes => activeNotes.Count > 0 || pedalHeldNotes.Count > 0;

    internal IReadOnlyCollection<PerformedNote> ActiveNotes => activeNotes.Values;

    /// <summary>
    /// Starts a note for <paramref name="sourceNoteId"/>. A duplicate start for an ID that's already active is a
    /// no-op (<see cref="BrowserInputCommandKind.None"/>), not a retrigger — this is the same semantics
    /// <see cref="BrowserMidiInputState"/> already had for a repeated MIDI note-on.
    /// </summary>
    internal BrowserInputCommand StartNote(string sourceNoteId, Pitch pitch, TimeSpan eventTime, int velocity)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceNoteId);
        ArgumentOutOfRangeException.ThrowIfNegative(velocity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(velocity, 127);

        if (activeNotes.ContainsKey(sourceNoteId))
        {
            return new BrowserInputCommand(BrowserInputCommandKind.None, IsHandled: true);
        }

        foreach (PerformedNote struckAgain in pedalHeldNotes.FindAll(held => held.Pitch.MidiNumber == pitch.MidiNumber))
        {
            timeline.EndPedalSound(struckAgain, eventTime);
            pedalHeldNotes.Remove(struckAgain);
        }

        PerformedNote note = timeline.Start(pitch, eventTime, velocity);
        activeNotes.Add(sourceNoteId, note);
        return new BrowserInputCommand(
            BrowserInputCommandKind.NoteOn,
            IsHandled: true,
            sourceNoteId,
            pitch,
            note,
            eventTime,
            velocity);
    }

    /// <summary>
    /// Releases the note for <paramref name="sourceNoteId"/>. An unknown ID is a no-op, not an error. While the pedal is
    /// down the note is <see cref="PerformedNote.IsHeldByPedal"/> and sounds on.
    /// </summary>
    internal BrowserInputCommand ReleaseNote(string sourceNoteId, TimeSpan eventTime)
    {
        if (!activeNotes.Remove(sourceNoteId, out PerformedNote? note))
        {
            return new BrowserInputCommand(BrowserInputCommandKind.None, IsHandled: true);
        }

        timeline.Complete(note, eventTime, IsPedalDown);
        if (IsPedalDown)
        {
            pedalHeldNotes.Add(note);
        }

        return new BrowserInputCommand(
            BrowserInputCommandKind.NoteOff,
            IsHandled: true,
            sourceNoteId,
            note.Pitch,
            note,
            eventTime);
    }

    /// <summary>
    /// Moves the sustain pedal. Coming up, it ends every note it still held (<see cref="BrowserInputCommandKind.PedalUp"/>);
    /// going down it changes nothing yet. All the inputs share one pedal, so it only comes up when the last input releases it.
    /// </summary>
    internal BrowserInputCommand SetPedal(bool isDown, TimeSpan eventTime, BrowserSustainPedalSource source = BrowserSustainPedalSource.Midi)
    {
        bool wasDown = IsPedalDown;
        if (isDown)
        {
            downPedals.Add(source);
        }
        else
        {
            downPedals.Remove(source);
        }

        if (!wasDown || IsPedalDown)
        {
            return new BrowserInputCommand(BrowserInputCommandKind.None, IsHandled: true);
        }

        EndPedalHeldNotes(eventTime);
        return new BrowserInputCommand(BrowserInputCommandKind.PedalUp, IsHandled: true, EventTime: eventTime);
    }

    /// <summary>
    /// Drops every active note from the timeline without completing it (e.g. a hard "clear notes") and ends those the pedal
    /// holds. The pedal stays as it is: a foot on it is still there.
    /// </summary>
    internal BrowserInputCommand Clear(TimeSpan eventTime)
    {
        EndPedalHeldNotes(eventTime);
        timeline.Remove(activeNotes.Values.ToArray());
        activeNotes.Clear();
        return new BrowserInputCommand(BrowserInputCommandKind.Clear, IsHandled: true, EventTime: eventTime);
    }

    /// <summary>
    /// Completes every active note at <paramref name="eventTime"/> (e.g. a source disconnecting) and ends those the pedal
    /// holds. The pedal stays as it is.
    /// </summary>
    internal BrowserInputCommand ReleaseAll(TimeSpan eventTime)
    {
        if (activeNotes.Count == 0 && pedalHeldNotes.Count == 0)
        {
            return new BrowserInputCommand(BrowserInputCommandKind.None, IsHandled: true);
        }

        EndPedalHeldNotes(eventTime);
        foreach (PerformedNote note in activeNotes.Values)
        {
            timeline.Complete(note, eventTime);
        }

        activeNotes.Clear();
        return new BrowserInputCommand(BrowserInputCommandKind.ReleaseHeldNotes, IsHandled: true, EventTime: eventTime);
    }

    private void EndPedalHeldNotes(TimeSpan eventTime)
    {
        foreach (PerformedNote note in pedalHeldNotes)
        {
            timeline.EndPedalSound(note, eventTime);
        }

        pedalHeldNotes.Clear();
    }
}
