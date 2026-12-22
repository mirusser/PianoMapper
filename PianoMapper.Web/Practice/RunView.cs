using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>One row of the recent runs. A score is null when the run did not grade that, or is too old to say.</summary>
/// <param name="Day">Null when the row above is from the same day.</param>
public sealed record RunView(
    string? Day,
    string Time,
    string Name,
    string Details,
    SessionScore? Pitch,
    SessionScore? OnTime,
    SessionScore? Held,
    string Elapsed);
