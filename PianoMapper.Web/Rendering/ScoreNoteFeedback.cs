using PianoMapper.Practice;

namespace PianoMapper.Web.Rendering;

public readonly record struct ScoreNoteFeedback(int NoteIndex, int? AccidentalGlyphIndex, bool IsActive, Verdict? Verdict);
