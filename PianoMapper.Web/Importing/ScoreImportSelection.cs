using PianoMapper.Music;

namespace PianoMapper.Web.Importing;

public sealed record ScoreImportSelection(Score Score, Guid? SavedScoreId);
