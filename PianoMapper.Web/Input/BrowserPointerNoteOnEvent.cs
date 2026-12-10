namespace PianoMapper.Web.Input;

public sealed class BrowserPointerNoteOnEvent
{
    public string PointerId { get; init; } = string.Empty;

    public string Pitch { get; init; } = string.Empty;

    /// <summary>When it happened on the audio clock, in seconds; null while no audio runs.</summary>
    public double? EventAudioTimeSeconds { get; init; }
}
