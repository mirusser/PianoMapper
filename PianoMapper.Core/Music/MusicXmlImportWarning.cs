namespace PianoMapper.Music;

/// <summary>
/// A MusicXML construct the reader accepted with a presentation or practice limitation, counted
/// across the whole file. For example, imported tempo changes are retained while practice uses the opening tempo.
/// </summary>
public sealed record MusicXmlImportWarning(string Construct, int Count);
