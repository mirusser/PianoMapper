namespace PianoMapper.Web.Input;

public sealed class BrowserMidiEvent
{
    public string NoteId { get; init; } = string.Empty;

    public int MidiNumber { get; init; }

    public int Velocity { get; init; }

    public bool IsNoteOn { get; init; }

    /// <summary>When it happened on the audio clock, in seconds; null while no audio runs.</summary>
    public double? EventAudioTimeSeconds { get; init; }
}
