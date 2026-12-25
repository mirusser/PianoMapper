using PianoMapper.Recovery;
using PianoMapper.Scores;
using PianoMapper.Tests.IntegrationTests;
using System.Security.Cryptography;

namespace PianoMapper.Tests.UnitTests;

public sealed class BackupArchiveTests
{
    [Fact]
    public void Validate_ValidArchive_ReturnsManifest()
    {
        var manifest = new BackupManifest(BackupArchive.CurrentVersion, [], [], [],
            new Dictionary<string, string> { ["sound"] = "synth" }, []);
        byte[] archive = BackupArchive.Write(manifest, new Dictionary<Guid, byte[]>());
        Assert.Equal("synth", BackupArchive.Validate(archive).Preferences["sound"]);
    }

    [Theory]
    [InlineData("panels")]
    [InlineData("options")]
    [InlineData("fingering")]
    public void Validate_StoredChoices_KeepsThem(string preference)
    {
        var manifest = new BackupManifest(BackupArchive.CurrentVersion, [], [], [],
            new Dictionary<string, string> { [preference] = """{"IsLightMode":false}""" }, []);

        byte[] archive = BackupArchive.Write(manifest, new Dictionary<Guid, byte[]>());

        Assert.Equal("""{"IsLightMode":false}""", BackupArchive.Validate(archive).Preferences[preference]);
    }

    [Fact]
    public void Validate_UnknownPreference_RejectsIt()
    {
        var manifest = new BackupManifest(BackupArchive.CurrentVersion, [], [], [],
            new Dictionary<string, string> { ["unknown"] = "{}" }, []);

        Assert.Throws<InvalidDataException>(() => BackupArchive.Write(manifest, new Dictionary<Guid, byte[]>()));
    }

    [Fact]
    public void Validate_TruncatedArchive_RejectsIt()
    {
        byte[] archive = BackupArchive.Write(new(1, [], [], [], new Dictionary<string, string>(), []), new Dictionary<Guid, byte[]>());
        Assert.Throws<InvalidDataException>(() => BackupArchive.Validate(archive.AsSpan(0, archive.Length - 1)));
    }

    [Fact]
    public void Validate_MissingRecordCounts_RejectsIncompleteManifest()
    {
        byte[] archive = BackupArchive.Write(new(1, [], [], [], new Dictionary<string, string>(), []), new Dictionary<Guid, byte[]>());
        int position = archive.AsSpan().IndexOf("\"counts\""u8);
        Assert.True(position >= 0);
        archive[position + 1] = (byte)'x';
        Assert.Throws<InvalidDataException>(() => BackupArchive.Validate(archive));
    }

    [Fact]
    public void Validate_OversizedArchive_RejectsBeforeReadingManifest()
    {
        byte[] archive = new byte[BackupArchive.MaximumBytes + 1];
        Assert.Throws<InvalidDataException>(() => BackupArchive.Validate(archive));
    }

    [Fact]
    public void Write_UnknownVersion_RejectsIt()
    {
        Assert.Throws<InvalidDataException>(() => BackupArchive.Write(new(99, [], [], [], new Dictionary<string, string>(), []),
            new Dictionary<Guid, byte[]>()));
    }
    [Fact]
    public void Validate_CorruptedSourceBytes_RejectsArchive()
    {
        var score = SavedScoreSamples.Create("Source");
        Guid id = Guid.NewGuid();
        byte[] source = [1, 2, 3];
        var record = new BackupScore(id, score.Title, score.Measures.Count, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            ScoreDocumentSerializer.CurrentVersion, ScoreDocumentSerializer.Serialize(score), 1, true);
        byte[] archive = BackupArchive.Write(new(1, [record], [], [], new Dictionary<string, string>(),
            [new BackupSource(id, source.Length, Convert.ToHexStringLower(SHA256.HashData(source)))]),
            new Dictionary<Guid, byte[]> { [id] = source });
        archive[^1] ^= 0xFF;
        Assert.Throws<InvalidDataException>(() => BackupArchive.Validate(archive));
    }
}
