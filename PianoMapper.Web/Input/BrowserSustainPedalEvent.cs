namespace PianoMapper.Web.Input;

/// <summary>The sustain pedal of a connected MIDI piano going down or coming up.</summary>
public sealed class BrowserSustainPedalEvent
{
    public bool IsDown { get; init; }

    /// <summary>When it happened on the audio clock, in seconds; null while no audio runs.</summary>
    public double? EventAudioTimeSeconds { get; init; }
}
