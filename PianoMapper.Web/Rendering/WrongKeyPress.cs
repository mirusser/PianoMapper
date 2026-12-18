using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A key note checking judged wrong against <paramref name="GradedNote"/>, the written note of the prompt nearest to it, at
/// that prompt's written beat <paramref name="Beats"/>.
/// </summary>
internal readonly record struct WrongKeyPress(Pitch Key, ScoreNote GradedNote, double Beats);
