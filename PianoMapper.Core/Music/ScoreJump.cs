namespace PianoMapper.Music;

/// <summary>A D.C. or D.S. that can be followed.</summary>
/// <param name="Measure">The measure it stands in, which is played to its end first.</param>
/// <param name="Target">The measure it goes back to.</param>
/// <param name="GoesToFine">Whether a Fine then ends the piece.</param>
/// <param name="GoesToCoda">Whether a To Coda then leads on to its coda.</param>
/// <param name="TakesRepeats">Whether repeats are taken again on the way.</param>
public sealed record ScoreJump(int Measure, int Target, bool GoesToFine, bool GoesToCoda, bool TakesRepeats);
