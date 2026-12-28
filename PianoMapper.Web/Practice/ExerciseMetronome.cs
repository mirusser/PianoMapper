namespace PianoMapper.Web.Practice;

/// <summary>
/// When the metronome of a timing-graded exercise is heard. Its beats go on unheard, as the run is timed and graded by them.
/// The member names are stored in the browser (see <c>PageOptionsJson</c>).
/// </summary>
public enum ExerciseMetronome
{
    On,

    /// <summary>Only a play-along run is counted in, so for a run that waits for the learner this is the same as off.</summary>
    CountInOnly,

    Off,
}
