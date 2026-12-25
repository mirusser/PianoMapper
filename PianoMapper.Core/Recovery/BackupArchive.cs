using System.Buffers.Binary;
using System.Text.Json;
using System.Security.Cryptography;
using PianoMapper.Practice;
using PianoMapper.Scores;

namespace PianoMapper.Recovery;

/// <summary>A bounded, versioned UTF-8 manifest followed by the original source bytes in manifest order.</summary>
public static class BackupArchive
{
    public const int CurrentVersion = 1;
    public const int MaximumBytes = 128 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static ReadOnlySpan<byte> Magic => "PMBACKUP"u8;
    private const int HeaderSize = 12;

    public static byte[] Write(BackupManifest manifest, IReadOnlyDictionary<Guid, byte[]> sources)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(manifest with { Counts = manifest.CountRecords() }, JsonOptions);
        long length = HeaderSize + (long)json.Length + manifest.Sources.Sum(source => (long)source.Size);
        if (length > MaximumBytes)
        {
            throw new InvalidDataException("The backup exceeds the 128 MiB limit.");
        }

        byte[] archive = new byte[checked((int)length)];
        Magic.CopyTo(archive);
        BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(8), json.Length);
        json.CopyTo(archive, HeaderSize);
        int offset = HeaderSize + json.Length;
        foreach (BackupSource source in manifest.Sources)
        {
            byte[] content = sources[source.Id];
            if (content.Length != source.Size)
            {
                throw new InvalidDataException("The source length is inconsistent.");
            }

            content.CopyTo(archive, offset);
            offset += content.Length;
        }

        Validate(archive);
        return archive;
    }

    public static BackupManifest Validate(ReadOnlySpan<byte> archive)
    {
        if (archive.Length < HeaderSize || archive.Length > MaximumBytes || !archive[..8].SequenceEqual(Magic))
        {
            throw new InvalidDataException("Invalid backup archive or size.");
        }

        int manifestSize = BinaryPrimitives.ReadInt32LittleEndian(archive[8..]);
        if (manifestSize <= 0 || manifestSize > archive.Length - HeaderSize)
        {
            throw new InvalidDataException("Invalid backup manifest length.");
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<BackupManifest>(archive.Slice(HeaderSize, manifestSize), JsonOptions)
                ?? throw new InvalidDataException("The backup manifest is empty.");
            ReadOnlySpan<byte> payload = archive[(HeaderSize + manifestSize)..];
            ValidateManifest(manifest, payload.Length);
            int offset = 0;
            foreach (BackupSource source in manifest.Sources)
            {
                string hash = Convert.ToHexStringLower(SHA256.HashData(payload.Slice(offset, source.Size)));
                if (!string.Equals(source.Sha256, hash, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("A backup source file failed its integrity check.");
                }
                offset += source.Size;
            }
            return manifest with { Counts = manifest.CountRecords() };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or NullReferenceException or NotSupportedException)
        {
            throw new InvalidDataException("The backup contains an invalid or unsupported record.", exception);
        }
    }

    private static void ValidateManifest(BackupManifest manifest, int payloadBytes)
    {
        if (manifest.Version != CurrentVersion || manifest.Scores is null || manifest.Sessions is null ||
            manifest.Imports is null || manifest.Sources is null || manifest.Preferences is null ||
            manifest.Counts != manifest.CountRecords())
        {
            throw new InvalidDataException("Unsupported or incomplete backup manifest.");
        }

        var scoreIds = new HashSet<Guid>();
        var sourceIds = new HashSet<Guid>();
        long total = 0;
        foreach (BackupSource source in manifest.Sources)
        {
            if (source.Id == Guid.Empty || !sourceIds.Add(source.Id) || source.Size is <= 0 or > 10 * 1024 * 1024)
            {
                throw new InvalidDataException("Invalid backup source.");
            }
            total += source.Size;
        }

        foreach (BackupScore record in manifest.Scores)
        {
            if (record.Id == Guid.Empty || !scoreIds.Add(record.Id) || record.Revision < 1 ||
                record.HasSource != sourceIds.Contains(record.Id) || record.CreatedAt == default || record.UpdatedAt < record.CreatedAt)
            {
                throw new InvalidDataException("Invalid backup score.");
            }

            if (ScoreDocumentSerializer.Deserialize(record.Title, record.Document, record.DocumentVersion).Measures.Count != record.MeasureCount)
            {
                throw new InvalidDataException("The score measure count is inconsistent.");
            }
        }

        if (total != payloadBytes || !sourceIds.IsSubsetOf(scoreIds))
        {
            throw new InvalidDataException("Invalid backup source associations.");
        }

        var sessionIds = new HashSet<Guid>();
        foreach (BackupSession record in manifest.Sessions)
        {
            var session = SightReadingSessionSerializer.TryParse(record.Document);
            if (session is null || record.SessionId == Guid.Empty || session.SessionId != record.SessionId ||
                !sessionIds.Add(record.SessionId) || session.CompletedAt.ToUnixTimeMilliseconds() != record.CompletedAt)
            {
                throw new InvalidDataException("Invalid backup session.");
            }
        }

        var importIds = new HashSet<Guid>();
        foreach (BackupImport import in manifest.Imports)
        {
            if (import.Id == Guid.Empty || !importIds.Add(import.Id) || import.OriginalId == Guid.Empty ||
                import.ImprovedId == Guid.Empty || (import.OriginalId.HasValue && import.OriginalId == import.ImprovedId))
            {
                throw new InvalidDataException("Invalid backup import identity.");
            }
        }

        foreach ((string key, string value) in manifest.Preferences)
        {
            if (key == "sound" && value is "synth" or "piano" or "external-midi")
            {
                continue;
            }

            if (key is not ("panels" or "options" or "fingering"))
            {
                throw new InvalidDataException("Unsupported backup preference.");
            }

            using var preference = JsonDocument.Parse(value);
            if (preference.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Invalid backup preference.");
            }
        }
    }
}
