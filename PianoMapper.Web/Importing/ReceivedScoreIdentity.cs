namespace PianoMapper.Web.Importing;

/// <summary>The identity to retain if a returned version must be saved manually before the complete import can be saved.</summary>
public sealed record ReceivedScoreIdentity(Guid ImportId, Guid ScoreId, bool IsImproved);
