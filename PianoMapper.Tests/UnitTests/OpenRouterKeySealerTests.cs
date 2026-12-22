using Microsoft.AspNetCore.DataProtection;
using PianoMapper.Server.Omr;
using PianoMapper.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class OpenRouterKeySealerTests
{
    private static readonly string Binding = new('B', 64);

    // Not a real key: shaped to pass the sealer's check but too short to look like one to secret scanners.
    private const string Key = "sk-or-v1-test-0123456789abcdef";

    [Fact]
    public void ToString_KeyMessages_RedactsCredentials()
    {
        Assert.DoesNotContain(Key, new ScoreImageAiKeyRequest(Key).ToString());
        Assert.DoesNotContain("sealed-token", new ScoreImageAiKey("sealed-token", 1).ToString());
    }

    [Fact]
    public void Unseal_SealedKey_ReturnsTheKeyThatTheSealedFormDoesNotShow()
    {
        var sealer = new OpenRouterKeySealer(new EphemeralDataProtectionProvider());

        string sealedKey = sealer.Seal(Key, Binding);

        Assert.DoesNotContain("sk-or", sealedKey, StringComparison.Ordinal);
        Assert.DoesNotContain("0123456789abcdef", sealedKey, StringComparison.Ordinal);
        Assert.Equal(Key, sealer.Unseal(sealedKey, Binding));
    }

    [Theory]
    [InlineData("tampered")]
    [InlineData("truncated")]
    [InlineData("not base64 !")]
    [InlineData("")]
    [InlineData(null)]
    public void Unseal_UnreadableSealedKey_ReturnsNothing(string? sealedKey)
    {
        var sealer = new OpenRouterKeySealer(new EphemeralDataProtectionProvider());
        string sealedForm = sealer.Seal(Key, Binding);
        string? sent = sealedKey switch
        {
            "tampered" => sealedForm[..^2] + (sealedForm[^2] == 'A' ? 'B' : 'A') + sealedForm[^1],
            "truncated" => sealedForm[..(sealedForm.Length / 2)],
            _ => sealedKey,
        };

        Assert.Null(sealer.Unseal(sent, Binding));
    }

    [Fact]
    public void Unseal_SealedForAnotherPurposeOrServer_ReturnsNothing()
    {
        var provider = new EphemeralDataProtectionProvider();
        string otherPurpose = provider.CreateProtector("PianoMapper.Other").Protect(Key);
        string otherServer = new OpenRouterKeySealer(new EphemeralDataProtectionProvider()).Seal(Key, Binding);
        var sealer = new OpenRouterKeySealer(provider);

        Assert.Null(sealer.Unseal(otherPurpose, Binding));
        Assert.Null(sealer.Unseal(otherServer, Binding));
    }

    [Theory]
    [InlineData("sk-or-other-0123456789abcdef", false)]
    [InlineData(Key, true)]
    [InlineData("sk-or-v1-abcdefghijklmnop_-XYZ", true)]
    [InlineData("sk-or-v1-short", false)]
    [InlineData("sk-ant-0123456789abcdef0123456789abcdef", false)]
    [InlineData("SK-OR-v1-0123456789abcdef0123456789abcdef", false)]
    [InlineData("sk-or-v1-0123456789abcdef 0123456789abcdef", false)]
    [InlineData("sk-or-v1-0123456789abcdef\n0123456789abcdef", false)]
    [InlineData("sk-or-v1-0123456789abcdef\"0123456789abcdef", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsWellFormed_Key_AcceptsOnlyTheOpenRouterKeyShape(string? key, bool expected) =>
        Assert.Equal(expected, OpenRouterKeySealer.IsWellFormed(key));

    [Fact]
    public void Unseal_LegacyNonExpiringToken_ReturnsNothing()
    {
        var provider = new EphemeralDataProtectionProvider();
        string legacy = provider.CreateProtector("PianoMapper.AiScoreReview.OpenRouterKey.v1").Protect(Key);
        Assert.Null(new OpenRouterKeySealer(provider).Unseal(legacy, Binding));
    }

    [Fact]
    public void Unseal_ExpiredOrDifferentBrowser_ReturnsNothing()
    {
        var provider = new EphemeralDataProtectionProvider();
        var sealer = new OpenRouterKeySealer(provider);
        var protector = provider.CreateProtector(OpenRouterKeySealer.Purpose).ToTimeLimitedDataProtector();
        string expired = protector.Protect(Binding + Key, DateTimeOffset.UnixEpoch);

        Assert.Null(sealer.Unseal(expired, Binding));
        Assert.Null(sealer.Unseal(sealer.Seal(Key, Binding), new string('A', 64)));
    }

    [Fact]
    public void IsWellFormed_OverlongKey_IsRejected() =>
        Assert.False(OpenRouterKeySealer.IsWellFormed("sk-or-v1-" + new string('a', OpenRouterKeySealer.MaximumKeyLength)));
}
