namespace PianoMapper.Web.Importing;

/// <summary>
/// The server can't take the file now, or it took too long to arrive, and nothing was converted: the same file can be sent
/// again later. The message is for the learner.
/// </summary>
internal sealed class ImportUnavailableException(string message) : NotSupportedException(message)
{
    /// <summary>
    /// The app's own files are online, but no PianoMapper.Server answers behind them. That can happen on the hosted
    /// site, whose server is a PC at home (docs/deployment.md).
    /// </summary>
    internal const string SwitchedOff =
        "Image and PDF import is switched off right now. Import the score as MusicXML instead, or try again later.";

    /// <summary>The firewall in front of the server refused the request.</summary>
    internal const string Blocked =
        "Too many requests came from your internet address. Wait a few minutes, then try again.";

    /// <summary>For a server that does not say why it is busy. A current one does (ImportLine.cs).</summary>
    internal const string Busy = "The server is busy with other imports. Try again in a few minutes.";
}
