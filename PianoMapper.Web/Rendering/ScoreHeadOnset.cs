namespace PianoMapper.Web.Rendering;

/// <summary>
/// One moment of a staff in a measure, and how far its notation has to stay from that of the moments before and after it on
/// the same staff (scene-X units, 0 for no more than the usual gap).
/// </summary>
internal readonly record struct ScoreHeadOnset(double Beat, double RoomBefore = 0, double RoomAfter = 0);
