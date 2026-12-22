namespace PianoMapper.Scores;

/// <summary>A rejected file should be discarded, including any pending alternate or AI retry.</summary>
public sealed class ScoreUploadRejectedException()
    : IOException("Choose a clear page of piano sheet music without illustrations, cover pages or blank pages.");
