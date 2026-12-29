using Pianoer.Practice;

namespace Pianoer.Web.Rendering;

public readonly record struct ScoreNoteFeedback(int NoteIndex, int? AccidentalGlyphIndex, bool IsActive, Verdict? Verdict);
