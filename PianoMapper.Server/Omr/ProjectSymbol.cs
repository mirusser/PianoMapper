namespace PianoMapper.Server.Omr;

/// <summary>Something Audiveris recognized on a page.</summary>
/// <param name="Kind">The kind Audiveris gives it, such as <c>head</c>, <c>alter</c> or <c>head-chord</c>.</param>
/// <param name="Shape">Its exact shape, such as <c>NOTEHEAD_BLACK</c>; empty for what has none, such as a chord.</param>
/// <param name="Staff">The staff it belongs to, or null.</param>
/// <param name="Pitch">How many lines and spaces it stands below the middle line of its staff, or null.</param>
/// <param name="Grade">How sure Audiveris is of it, from 0 to 1.</param>
internal sealed record ProjectSymbol(string Id, string Kind, string Shape, string? Staff, double? Pitch, double Grade, PageBox Box);
