namespace PianoMapper.Server.Omr;

/// <summary>An import that may not join the line now. The message is for the learner.</summary>
internal sealed class ImportRefusedException(string message) : Exception(message);
