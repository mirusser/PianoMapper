using PianoMapper.Music;

namespace PianoMapper.Web.Playback;

/// <summary>A section of a score's beats for the audio engine to click, with the beats of its measure that get an accent.</summary>
internal sealed record MetronomeClickSection(MetronomeSection Section, IReadOnlyList<int> GroupStartBeatIndices);
