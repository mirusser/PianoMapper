using PianoMapper.Scores;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace PianoMapper.Server.Omr;

internal static class ScoreImagePreprocessor
{
    private const int ClearedEdgeWidthPixels = 2;
    private const int MaximumDimension = 12_000;
    private const long MaximumPixels = 24_000_000;

    // Score uploads are PNG or JPEG only. Registering just those decoders keeps ImageSharp's other
    // decoders (TIFF in particular, see the NuGetAuditSuppress entries in the csproj) unreachable
    // from uploaded content, which is sniffed by magic bytes rather than trusted by file extension.
    private static readonly Configuration DecoderConfiguration = new(
        new PngConfigurationModule(),
        new JpegConfigurationModule());

    static ScoreImagePreprocessor()
    {
        DecoderConfiguration.ImageFormatsManager.SetDecoder(PngFormat.Instance, new PngDecoder { IgnoreMetadata = true });
    }

    /// <summary>Only a fresh, opaque grayscale page can leave the server for review.</summary>
    internal static async Task<byte[]> ScreenPageAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        using var source = new MemoryStream(bytes, writable: false);
        using var page = await DecodeAsync(source, cancellationToken).ConfigureAwait(false);
        if (page.Width < 96 || page.Height < 80 || FindStaffSpace(page, cancellationToken) is not { } staffSpace ||
            HasPictureRegion(page, staffSpace, cancellationToken))
        {
            throw new ScoreUploadRejectedException();
        }

        using var buffer = new MemoryStream();
        await page.SaveAsPngAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (buffer.Length > ScoreImageApi.MaximumImageBytes)
        {
            throw new ScoreUploadRejectedException();
        }

        return buffer.ToArray();
    }

    private static double? FindStaffSpace(Image<L8> page, CancellationToken cancellationToken)
    {
        if (ScorePhotoGeometry.FindStaffSpace(page, cancellationToken) is { } staffSpace) return staffSpace;

        // A second pass at higher contrast recovers faint lines in scans and bars between widely spaced staves.
        using var highContrast = page.Clone(context => context
            .Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(1200, 1800) })
            .BinaryThreshold(0.8f));
        return ScorePhotoGeometry.FindStaffSpace(highContrast, cancellationToken) * page.Height / highContrast.Height;
    }

    // Staff lines alone are insufficient on a page that also contains a photograph. Look for large
    // continuous areas of dark or mid-tone pixels, unlike the sparse ink on a printed page. A clef fills
    // a tile of three staff spaces, so a crop of one line in large print needs larger tiles.
    private static bool HasPictureRegion(Image<L8> page, double staffSpace, CancellationToken cancellationToken)
    {
        int tile = Math.Clamp(Math.Max(Math.Min(page.Width, page.Height) / 8, (int)(staffSpace * 5)), 64, 256);
        for (int top = 0; top + tile <= page.Height; top += tile / 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int left = 0; left + tile <= page.Width; left += tile / 2)
            {
                int ink = 0;
                for (int y = top; y < top + tile; y += 3)
                for (int x = left; x < left + tile; x += 3)
                {
                    if (page[x, y].PackedValue < 190) ink++;
                }

                int side = (tile + 2) / 3;
                if (ink > side * side * 0.55) return true;
            }
        }

        return false;
    }

    internal static async Task PrepareAsync(
        Stream source,
        string outputPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);

        using var page = await DecodeAsync(source, cancellationToken).ConfigureAwait(false);
        await page.SaveAsPngAsync(outputPath, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Image<L8>> DecodeAsync(Stream source, CancellationToken cancellationToken)
    {
        try
        {
            var info = await Image.IdentifyAsync(DecoderConfiguration, source, cancellationToken).ConfigureAwait(false);
            if (info is null)
            {
                throw new InvalidDataException("The score image format could not be decoded.");
            }

            if (info.Width is <= 0 or > MaximumDimension || info.Height is <= 0 or > MaximumDimension ||
                (long)info.Width * info.Height > MaximumPixels)
            {
                throw new InvalidDataException("The score image dimensions are unsupported.");
            }

            source.Position = 0;
            using var image = await Image.LoadAsync<Rgba32>(DecoderConfiguration, source, cancellationToken).ConfigureAwait(false);
            image.Mutate(context => context.AutoOrient().BackgroundColor(Color.White));
            ClearOuterEdge(image);
            // Copy pixels only. Encoder metadata flags alone do not cover every profile and text chunk.
            var page = new Image<L8>(image.Width, image.Height);
            image.ProcessPixelRows(page, (from, to) =>
            {
                for (int y = 0; y < from.Height; y++)
                {
                    var input = from.GetRowSpan(y);
                    var output = to.GetRowSpan(y);
                    for (int x = 0; x < input.Length; x++) output[x].FromRgba32(input[x]);
                }
            });
            return page;
        }
        catch (UnknownImageFormatException exception)
        {
            throw new InvalidDataException("The score image format could not be decoded.", exception);
        }
        catch (Exception exception) when (exception is InvalidImageContentException or ArgumentException or OverflowException or EndOfStreamException)
        {
            throw new InvalidDataException("The score image contains invalid data.", exception);
        }
    }

    private static void ClearOuterEdge(Image<Rgba32> image)
    {
        int edgeWidth = Math.Min(ClearedEdgeWidthPixels, Math.Min(image.Width, image.Height));
        var white = new Rgba32(255, 255, 255);
        for (int offset = 0; offset < edgeWidth; offset++)
        {
            int bottom = image.Height - offset - 1;
            for (int x = 0; x < image.Width; x++)
            {
                image[x, offset] = white;
                image[x, bottom] = white;
            }

            int right = image.Width - offset - 1;
            for (int y = 0; y < image.Height; y++)
            {
                image[offset, y] = white;
                image[right, y] = white;
            }
        }
    }
}
