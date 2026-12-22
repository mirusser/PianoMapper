using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Seals a learner's OpenRouter key with ASP.NET Core Data Protection, so the browser keeps only an opaque string that
/// this server, and nothing else, can open again. The key ring is the host's (by default
/// <c>~/.aspnet/DataProtection-Keys</c> when run on a machine); losing it makes every sealed key unreadable, and the
/// learner then enters the key again.
/// </summary>
internal sealed class OpenRouterKeySealer(IDataProtectionProvider provider)
{
    /// <summary>Versioned, so a future change of what is sealed cannot open an older sealed key by mistake.</summary>
    internal const string Purpose = "PianoMapper.AiScoreReview.OpenRouterKey.v1";

    /// <summary>Far above an OpenRouter key's 73 characters, and short enough for a request header once sealed.</summary>
    internal const int MaximumKeyLength = 256;

    private const string KeyPrefix = "sk-or-";
    private const int MinimumKeyLength = 20;

    private static readonly SearchValues<char> KeyCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    /// <summary>Whether the text has an OpenRouter key's shape: <c>sk-or-</c>, then letters, digits, '-' and '_'.</summary>
    internal static bool IsWellFormed([NotNullWhen(true)] string? key) =>
        key is { Length: >= MinimumKeyLength and <= MaximumKeyLength } &&
        key.StartsWith(KeyPrefix, StringComparison.Ordinal) &&
        !key.AsSpan().ContainsAnyExcept(KeyCharacters);

    internal string Seal(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return protector.Protect(key);
    }

    /// <summary>The key inside, or null when the sealed key is missing, altered, or sealed by another server.</summary>
    internal string? Unseal(string? sealedKey)
    {
        if (string.IsNullOrEmpty(sealedKey))
        {
            return null;
        }

        try
        {
            return protector.Unprotect(sealedKey);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
