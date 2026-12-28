using Microsoft.Extensions.DependencyInjection;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.IntegrationTests;

public sealed class OmrSettingsTests
{
    private const string MemoryLimitSetting = "Omr:MemoryLimitMegabytes";

    // Without a limit, a PDF on the learner's own computer may use what Audiveris is installed with.
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("1024", 1024)]
    public async Task Start_MemoryLimit_ReachesTheRecognizer(string? setting, int? expected)
    {
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=pianomapper");
        await using var server = factory.WithWebHostBuilder(builder => builder.UseSetting(MemoryLimitSetting, setting));

        Assert.Equal(expected, server.Services.GetRequiredService<AudiverisOptions>().MemoryLimitMegabytes);
    }

    [Theory]
    [InlineData("511")]
    [InlineData("0")]
    public async Task Start_TooLittleMemoryForAudiveris_NamesTheSetting(string setting)
    {
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=pianomapper");
        await using var server = factory.WithWebHostBuilder(builder => builder.UseSetting(MemoryLimitSetting, setting));

        var exception = Assert.Throws<InvalidOperationException>(() => server.Services);

        Assert.Contains(MemoryLimitSetting, exception.Message, StringComparison.Ordinal);
    }
}
