namespace PianoMapper.Web.Practice;

internal sealed record ProgressStatus(bool IsCacheAvailable, int UnreadableEntries = 0, bool HasClearFailed = false);
