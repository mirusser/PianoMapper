namespace Pianoer.Web.Practice;

public sealed record ProgressStatus(bool IsCacheAvailable, int UnreadableEntries = 0, bool HasClearFailed = false);
