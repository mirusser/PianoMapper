namespace PianoMapper.Server.Omr;

/// <summary>The <c>ScoreImports</c> settings.</summary>
/// <param name="PerAddress">How many imports one internet address may have at a time, running and waiting ones together.</param>
/// <param name="Waiting">How many imports may wait, on top of the ones that run.</param>
/// <param name="UploadTimeLimit">How long a file may take to arrive.</param>
/// <param name="TimeLimit">
/// How long one import may keep its turn, without the time it waited for it. There is no limit unless one is set: a server
/// that others share needs one (its Dockerfile sets it), but nobody waits for a long PDF on the learner's own computer.
/// </param>
/// <param name="ProxySecret">
/// Null when browsers reach the server directly. With a secret, it only answers requests that carry it.
/// </param>
internal sealed record ScoreImportOptions(
    int PerAddress, int Waiting, TimeSpan UploadTimeLimit, TimeSpan TimeLimit, string? ProxySecret)
{
    private const string SectionName = "ScoreImports";
    private const int DefaultPerAddress = 4;
    private const int DefaultWaiting = 6;

    internal static ScoreImportOptions Read(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        return new ScoreImportOptions(
            ReadLimit(section, nameof(PerAddress), DefaultPerAddress, minimum: 1),
            ReadLimit(section, nameof(Waiting), DefaultWaiting, minimum: 0),
            ReadSeconds(section, nameof(UploadTimeLimit), TimeSpan.FromMinutes(2)),
            ReadSeconds(section, nameof(TimeLimit), Timeout.InfiniteTimeSpan),
            section[nameof(ProxySecret)] is { Length: > 0 } secret ? secret : null);
    }

    private static TimeSpan ReadSeconds(IConfigurationSection section, string name, TimeSpan defaultValue)
    {
        string setting = name + "Seconds";
        return string.IsNullOrEmpty(section[setting])
            ? defaultValue
            : TimeSpan.FromSeconds(ReadLimit(section, setting, defaultValue: 0, minimum: 1));
    }

    private static int ReadLimit(IConfigurationSection section, string name, int defaultValue, int minimum)
    {
        int limit = section.GetValue(name, defaultValue);
        return limit >= minimum
            ? limit
            : throw new InvalidOperationException($"{SectionName}:{name} must be at least {minimum}.");
    }
}
