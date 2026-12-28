namespace PianoMapper.Web.Importing;

/// <summary>
/// The server stopped the import because it needed too much time or memory. The same file would again, also in the alternate
/// recognizer, so it is discarded. The message is for the learner and says what to import instead.
/// </summary>
internal sealed class ImportStoppedException(string message) : IOException(message);
