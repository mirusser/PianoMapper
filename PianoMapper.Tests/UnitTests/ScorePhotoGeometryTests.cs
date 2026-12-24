using PianoMapper.Server.Omr;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePhotoGeometryTests
{
    [Fact]
    public void Analyze_CurvedGrandStaff_RecoversStavesAndFlattensThem()
    {
        using Image<L8> image = CreatePage(curved: true);
        ScorePhotoGeometry geometry = Assert.IsType<ScorePhotoGeometry>(ScorePhotoGeometry.Analyze(image, CancellationToken.None));

        Assert.Equal(4, geometry.StaffCount);
        Assert.True(geometry.HasDistortion);
        Assert.True(geometry.MinimumBars >= 6);
        using Image<L8> flattened = geometry.CreateRetry(image, straighten: true, CancellationToken.None);
        ScorePhotoGeometry corrected = Assert.IsType<ScorePhotoGeometry>(ScorePhotoGeometry.Analyze(flattened, CancellationToken.None));
        Assert.Equal(4, corrected.StaffCount);
        Assert.False(corrected.HasDistortion);
    }

    [Fact]
    public void Analyze_BlankImage_ReturnsNoGeometry()
    {
        using var image = new Image<L8>(640, 520, new L8(255));

        Assert.Null(ScorePhotoGeometry.Analyze(image, CancellationToken.None));
    }

    [Fact]
    public void Analyze_StraightGrandStaff_RecognizesCoverageWithoutDistortion()
    {
        using Image<L8> image = CreatePage(curved: false);

        ScorePhotoGeometry geometry = Assert.IsType<ScorePhotoGeometry>(ScorePhotoGeometry.Analyze(image, CancellationToken.None));
        Assert.Equal(4, geometry.StaffCount);
        Assert.False(geometry.HasDistortion);
        Assert.True(geometry.MinimumBars >= 6);
    }

    [Fact]
    public void Analyze_OneStaffMissingStillCountsTheOtherPairedSystem()
    {
        using Image<L8> image = CreatePage(curved: false);
        for (int y = 165; y <= 215; y++)
        for (int x = 0; x < image.Width; x++) image[x, y] = new L8(255);

        ScorePhotoGeometry geometry = Assert.IsType<ScorePhotoGeometry>(ScorePhotoGeometry.Analyze(image, CancellationToken.None));
        Assert.Equal(3, geometry.StaffCount);
        Assert.True(geometry.MinimumBars >= 3);
    }

    internal static Image<L8> CreatePage(bool curved)
    {
        var image = new Image<L8>(640, 520, new L8(255));
        int[] tops = [60, 170, 310, 420];
        for (int x = 50; x <= 590; x++)
        {
            int offset = curved ? (int)Math.Round((12 * Math.Sin(Math.PI * x / image.Width)) + (0.03 * x)) : 0;
            foreach (int top in tops)
            {
                for (int line = 0; line < 5; line++)
                {
                    int y = top + (line * 10) + offset;
                    image[x, y] = new L8(0);
                    image[x, y + 1] = new L8(0);
                }
            }

            if (new[] { 50, 220, 420, 590 }.Any(barline => Math.Abs(barline - x) <= 1))
            {
                for (int y = tops[0] + offset; y <= tops[1] + 40 + offset; y++) image[x, y] = new L8(0);
                for (int y = tops[2] + offset; y <= tops[3] + 40 + offset; y++) image[x, y] = new L8(0);
            }
        }

        return image;
    }

    /// <summary>Lines of a melody the size of a small screenshot. Unlike a grand staff, nothing joins one line to the next.</summary>
    internal static Image<L8> CreateMelody(int lines)
    {
        var image = new Image<L8>(754, 100 * lines, new L8(255));
        for (int top = 40; top < image.Height; top += 100)
        {
            for (int x = 23; x <= 734; x++)
            {
                for (int line = 0; line < 5; line++) image[x, top + (line * 8)] = new L8(0);
                if (new[] { 165, 320, 480, 734 }.Contains(x))
                {
                    for (int y = top; y <= top + 32; y++) image[x, y] = new L8(0);
                }
            }
        }

        return image;
    }
}
