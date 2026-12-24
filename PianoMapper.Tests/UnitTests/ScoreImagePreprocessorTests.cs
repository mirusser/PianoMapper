using PianoMapper.Scores;
using PianoMapper.Server.Omr;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.Processing;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreImagePreprocessorTests
{
    [Fact]
    public async Task PrepareAsync_FramedPng_WhitensOuterEdgeAndPreservesInterior()
    {
        var black = new Rgba32(0, 0, 0);
        var white = new Rgba32(255, 255, 255);
        await using var source = new MemoryStream();
        using (var image = new Image<Rgba32>(10, 10, white))
        {
            for (int index = 0; index < image.Width; index++)
            {
                image[index, 0] = black;
                image[index, image.Height - 1] = black;
                image[0, index] = black;
                image[image.Width - 1, index] = black;
            }

            image[5, 5] = black;
            await image.SaveAsPngAsync(source);
        }

        source.Position = 0;
        string outputPath = Path.Combine(Path.GetTempPath(), $"pianomapper-test-{Guid.NewGuid():N}.png");
        try
        {
            await ScoreImagePreprocessor.PrepareAsync(source, outputPath, CancellationToken.None);

            using var result = await Image.LoadAsync<Rgba32>(outputPath);
            for (int index = 0; index < result.Width; index++)
            {
                Assert.Equal(white, result[index, 0]);
                Assert.Equal(white, result[index, result.Height - 1]);
                Assert.Equal(white, result[0, index]);
                Assert.Equal(white, result[result.Width - 1, index]);
            }

            Assert.Equal(black, result[5, 5]);
        }
        finally
        {
            File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task ScreenPageAsync_JpegWithExif_RemovesMetadataBeforeReview()
    {
        using var image = ScorePhotoGeometryTests.CreatePage(false);
        image.Metadata.ExifProfile = new ExifProfile();
        image.Metadata.ExifProfile.SetValue(ExifTag.ImageDescription, "private description");
        using var input = new MemoryStream();
        await image.SaveAsJpegAsync(input);

        byte[] page = await ScoreImagePreprocessor.ScreenPageAsync(input.ToArray(), CancellationToken.None);

        using var decoded = Image.Load<L8>(page, out var format);
        Assert.Equal("image/png", format.DefaultMimeType);
        Assert.Null(decoded.Metadata.ExifProfile);
        Assert.Equal(-1, page.AsSpan().IndexOf("private description"u8));
    }

    [Fact]
    public async Task ScreenPageAsync_LargePrintWithClef_AcceptsPage()
    {
        // Two by three staff spaces, about the dense lower half of a treble clef.
        byte[] page = await CreateLargePrintAsync(new Rectangle(128, 160, 64, 96));

        Assert.NotEmpty(await ScoreImagePreprocessor.ScreenPageAsync(page, CancellationToken.None));
    }

    [Fact]
    public async Task ScreenPageAsync_LargePrintWithPicture_RejectsPage()
    {
        byte[] page = await CreateLargePrintAsync(new Rectangle(1400, 40, 320, 320));

        await Assert.ThrowsAsync<ScoreUploadRejectedException>(
            () => ScoreImagePreprocessor.ScreenPageAsync(page, CancellationToken.None));
    }

    /// <summary>One line of a melody with 32-pixel staff spaces and one dark area.</summary>
    private static async Task<byte[]> CreateLargePrintAsync(Rectangle darkArea)
    {
        using var image = ScorePhotoGeometryTests.CreateMelody(1);
        image.Mutate(context => context.Resize(image.Width * 4, image.Height * 4, KnownResamplers.NearestNeighbor));
        for (int y = darkArea.Top; y < darkArea.Bottom; y++)
        for (int x = darkArea.Left; x < darkArea.Right; x++) image[x, y] = new L8(0);

        using var buffer = new MemoryStream();
        await image.SaveAsPngAsync(buffer);
        return buffer.ToArray();
    }

    [Fact]
    public async Task PrepareAsync_TiffContent_ThrowsUndecodableFormat()
    {
        await using var source = new MemoryStream();
        using (var image = new Image<Rgba32>(10, 10, new Rgba32(255, 255, 255)))
        {
            await image.SaveAsTiffAsync(source);
        }

        source.Position = 0;
        string outputPath = Path.Combine(Path.GetTempPath(), $"pianomapper-test-{Guid.NewGuid():N}.png");
        try
        {
            var exception = await Assert.ThrowsAsync<InvalidDataException>(
                () => ScoreImagePreprocessor.PrepareAsync(source, outputPath, CancellationToken.None));

            Assert.Equal("The score image format could not be decoded.", exception.Message);
            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task PrepareAsync_PhonePhotoWithOrientation_RotatesBeforeRecognition()
    {
        await using var source = new MemoryStream();
        using (var image = new Image<Rgba32>(30, 20, new Rgba32(255, 255, 255)))
        {
            image.Metadata.ExifProfile = new ExifProfile();
            image.Metadata.ExifProfile.SetValue(ExifTag.Orientation, (ushort)6);
            await image.SaveAsJpegAsync(source);
        }

        source.Position = 0;
        string outputPath = Path.Combine(Path.GetTempPath(), $"pianomapper-test-{Guid.NewGuid():N}.png");
        try
        {
            await ScoreImagePreprocessor.PrepareAsync(source, outputPath, CancellationToken.None);
            using var result = await Image.LoadAsync<Rgba32>(outputPath);
            Assert.Equal((20, 30), (result.Width, result.Height));
        }
        finally
        {
            File.Delete(outputPath);
        }
    }
}
