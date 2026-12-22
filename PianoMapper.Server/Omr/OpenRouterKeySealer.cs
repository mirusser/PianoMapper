using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace PianoMapper.Server.Omr;

/// <summary>Protects the learner's key and a random browser binding together for one hour.</summary>
internal sealed class OpenRouterKeySealer(IDataProtectionProvider provider)
{
    /// <summary>Versioned, so a future change of what is sealed cannot open an older sealed key by mistake.</summary>
    internal const string Purpose = "PianoMapper.AiScoreReview.OpenRouterKey.v2";
    internal const int BindingBytes = 32;
    internal static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    /// <summary>Far above an OpenRouter key's 73 characters, and short enough for a request header once sealed.</summary>
    internal const int MaximumKeyLength = 256;

    private const string KeyPrefix = "sk-or-v1-";
    private const int MinimumKeyLength = 20;

    private static readonly SearchValues<char> KeyCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");

    private readonly ITimeLimitedDataProtector protector = provider.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    /// <summary>Whether the text has an OpenRouter key's shape: <c>sk-or-v1-</c>, then letters, digits, '-' and '_'.</summary>
    internal static bool IsWellFormed([NotNullWhen(true)] string? key) =>
        key is { Length: >= MinimumKeyLength and <= MaximumKeyLength } &&
        key.StartsWith(KeyPrefix, StringComparison.Ordinal) &&
        !key.AsSpan().ContainsAnyExcept(KeyCharacters);

    internal string Seal(string key, string binding)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(binding);
        return protector.Protect(binding + key, Lifetime);
    }

    internal string? Unseal(string? sealedKey, string? binding)
    {
        if (sealedKey is not { Length: > 0 and <= 1024 } || binding?.Length != BindingBytes * 2)
        {
            return null;
        }

        try
        {
            string payload = protector.Unprotect(sealedKey);
            if (!payload.StartsWith(binding, StringComparison.Ordinal))
            {
                return null;
            }

            string key = payload[binding.Length..];
            return IsWellFormed(key) ? key : null;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
