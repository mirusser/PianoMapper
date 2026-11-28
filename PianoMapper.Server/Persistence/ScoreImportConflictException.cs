namespace PianoMapper.Server.Persistence;

internal sealed class ScoreImportConflictException() : Exception("The import identifier was already used for another image.");
