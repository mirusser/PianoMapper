using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>A right key of a note reading run: the note it plays, with the notes tied to it, and how long it was held.</summary>
/// <param name="Notes">
/// The notes in the order they are held. They are the score's the session runs on;
/// <see cref="PerformanceMarkMapper.MapPresses"/> gives the written ones.
/// </param>
/// <param name="PressedAt">When the key went down, on the clock of the <c>eventTime</c> given to <see cref="NoteReadingSession"/>.</param>
/// <param name="ReleasedAt">When it came up, on the same clock; null while it is held.</param>
public sealed record NoteReadingPress(
    IReadOnlyList<ScoreNote> Notes,
    TimeSpan PressedAt,
    TimeSpan? ReleasedAt = null);
