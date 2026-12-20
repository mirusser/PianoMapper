namespace PianoMapper.Server.Omr;

/// <summary>One character a PDF prints with a font. Notation software prints noteheads, clefs and accidentals this way.</summary>
/// <param name="Key">What it shares with every other print of the same character.</param>
/// <param name="Box">Where its ink is, in the pixels Audiveris read the page at.</param>
internal sealed record PdfCharacter(PdfCharacterKey Key, PageBox Box);
