using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>A MusicXML note and the notehead it was written from.</summary>
internal sealed record PlacedNote(XElement Element, ProjectStaff Staff, ProjectSymbol Head);
