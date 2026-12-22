using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>The recommended level, what passes it, and how its latest runs went, oldest first.</summary>
/// <param name="Detail">Its place in the guided path and, when timed, the tempo to play it at.</param>
public sealed record NextStepView(ExerciseLevel Level, string Detail, string Rule, IReadOnlyList<NextStepRun> Runs);
