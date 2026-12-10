namespace PianoMapper.Web.Input;

public sealed class BrowserKeyboardEvent
{
    public string Code { get; init; } = string.Empty;

    public bool IsRepeat { get; init; }

    /// <summary>When it happened on the audio clock, in seconds; null while no audio runs.</summary>
    public double? EventAudioTimeSeconds { get; init; }
}
