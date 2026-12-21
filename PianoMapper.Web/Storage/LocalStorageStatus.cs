namespace PianoMapper.Web.Storage;

internal sealed record LocalStorageStatus(bool IsAvailable, bool IsPersistent, long? Usage, long? Quota, string? Error, bool HasLegacyData = false);
