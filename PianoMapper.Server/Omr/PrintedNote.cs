namespace PianoMapper.Server.Omr;

/// <summary>A notehead printed on a page and the pitch it stands for.</summary>
/// <param name="Position">How many lines and spaces it stands above the bottom line of its staff.</param>
/// <param name="Key">
/// Its white key, counted from C0, or null when its clef or an accidental before it cannot be told.
/// </param>
/// <param name="Alter">What its accidental, an earlier one in the bar or the key signature adds to it, in semitones.</param>
/// <param name="Accidental">The accidental printed before it, or null.</param>
/// <param name="Head">The head of a chord that Audiveris recognized there, or null when it missed the note.</param>
internal sealed record PrintedNote(
    PrintedSymbol Symbol, ProjectStaff Staff, int Position, int? Key, int Alter, PrintedSymbol? Accidental, ProjectSymbol? Head);
