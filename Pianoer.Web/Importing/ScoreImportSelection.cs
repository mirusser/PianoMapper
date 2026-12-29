using Pianoer.Music;

namespace Pianoer.Web.Importing;

public sealed record ScoreImportSelection(Score Score, Guid? SavedScoreId, int Revision = 0, byte[]? Source = null, ReceivedScoreIdentity? ReceivedIdentity = null);
