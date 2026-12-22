using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace PianoMapper.Server.Persistence;

/// <summary>Only the digest of the random device cookie reaches PostgreSQL. Each ciphertext is bound to that row.</summary>
internal sealed class RememberedOpenRouterKeys(PostgresDatabase database, TimeProvider clock, IConfiguration configuration)
{
    internal static readonly TimeSpan MaximumLifetime = TimeSpan.FromDays(365);
    private static readonly TimeSpan IdleLifetime = TimeSpan.FromDays(90);

    // Keep temporary sessions and offline use independent of the persistent key ring.
    // PublicationOnly retries initialization after an operator repairs an unavailable directory.
    private readonly Lazy<IDataProtector> protector = new(() =>
    {
        try
        {
            return CreateProtector(configuration["AiScoreReview:KeyDirectory"]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new CryptographicException("Could not open the remembered key directory.", exception);
        }
    }, LazyThreadSafetyMode.PublicationOnly);

    internal async Task SaveAsync(string device, string key, string? previous, CancellationToken cancellationToken)
    {
        string encrypted = DeviceProtector(device).Protect(key, MaximumLifetime);
        var source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        // Retirement and insertion are one statement. A failed replacement leaves the old credential usable.
        await using var command = source.CreateCommand("""
            WITH retired AS (
                DELETE FROM remembered_openrouter_keys WHERE device_hash = @previous OR expires_at <= @now
            )
            INSERT INTO remembered_openrouter_keys (device_hash, protected_key, expires_at, absolute_expiry)
            VALUES (@device, @encrypted, @idle, @absolute);
            """);
        var now = clock.GetUtcNow();
        command.Parameters.AddWithValue("previous", previous ?? string.Empty);
        command.Parameters.AddWithValue("device", device);
        command.Parameters.AddWithValue("encrypted", encrypted);
        command.Parameters.AddWithValue("now", now);
        command.Parameters.AddWithValue("idle", now + IdleLifetime);
        command.Parameters.AddWithValue("absolute", now + MaximumLifetime);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task<string?> FindAsync(string device, CancellationToken cancellationToken)
    {
        var source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = source.CreateCommand("""
            WITH expired AS (
                DELETE FROM remembered_openrouter_keys WHERE expires_at <= @now
            )
            SELECT protected_key FROM remembered_openrouter_keys
            WHERE device_hash = @device AND expires_at > @now;
            """);
        command.Parameters.AddWithValue("device", device);
        command.Parameters.AddWithValue("now", clock.GetUtcNow());
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string encrypted
            ? DeviceProtector(device).Unprotect(encrypted)
            : null;
    }

    // Recheck after the provider round trip. A concurrent Forget or replacement must still win.
    internal async Task<bool> RenewAsync(string device, CancellationToken cancellationToken)
    {
        var source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = source.CreateCommand("""
            UPDATE remembered_openrouter_keys SET expires_at = LEAST(@idle, absolute_expiry)
            WHERE device_hash = @device AND expires_at > @now;
            """);
        var now = clock.GetUtcNow();
        command.Parameters.AddWithValue("device", device);
        command.Parameters.AddWithValue("now", now);
        command.Parameters.AddWithValue("idle", now + IdleLifetime);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    internal async Task ForgetAsync(string device, CancellationToken cancellationToken)
    {
        var source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = source.CreateCommand("DELETE FROM remembered_openrouter_keys WHERE device_hash = @device;");
        command.Parameters.AddWithValue("device", device);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private ITimeLimitedDataProtector DeviceProtector(string device) =>
        protector.Value.CreateProtector(device).ToTimeLimitedDataProtector();

    private static IDataProtector CreateProtector(string? path)
    {
        path ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "PianoMapper", "openrouter-keys");
        if (!Path.IsPathFullyQualified(path))
        {
            throw new IOException("A persistent, absolute key directory is required.");
        }

        DirectoryInfo directory;
        if (OperatingSystem.IsWindows())
        {
            directory = Directory.CreateDirectory(path);
        }
        else
        {
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            directory = Directory.CreateDirectory(path, ownerOnly);
            if (directory.LinkTarget is not null || (directory.UnixFileMode & ~ownerOnly) != 0)
            {
                throw new UnauthorizedAccessException("The key directory must be private to the server user.");
            }
        }

        var provider = DataProtectionProvider.Create(directory, builder =>
        {
            builder.SetApplicationName("PianoMapper");
            if (OperatingSystem.IsWindows())
            {
                builder.ProtectKeysWithDpapi();
            }
        });
        return provider.CreateProtector("PianoMapper.RememberedOpenRouterKey.v1");
    }
}
