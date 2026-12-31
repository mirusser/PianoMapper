using System.Buffers.Binary;
using System.Net.Http.Headers;
using Pianoer.Scores;

namespace Pianoer.Server.Omr;

internal sealed class ScoreUpload(string name, string mediaType, byte[] bytes)
{
    internal const int MaximumPages = 20;
    internal const int MaximumPageBytes = 32 * 1024 * 1024;
    private const int MaximumSourceNameLength = 255;

    internal string Name { get; } = name;
    internal string MediaType { get; } = mediaType;
    internal byte[] Bytes { get; } = bytes;

    /// <summary>What the request says before its file is there. <see cref="ReadAsync"/> refuses a file that is something else.</summary>
    internal static bool IsPdf(HttpRequest request) =>
        MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) &&
        string.Equals(mediaType.MediaType, ScoreImageApi.PdfMediaType, StringComparison.OrdinalIgnoreCase);

    internal static async Task<ScoreUpload> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var names = request.Headers[ScoreImageApi.SourceNameHeader];
        // The checks judge the real name. One that a page cached by the browser still sends unescaped passes through.
        string name = Uri.UnescapeDataString(names.ToString());
        if (names.Count != 1 || name.Length is 0 or > MaximumSourceNameLength ||
            name.IndexOfAny(['/', '\\', ':']) >= 0 || name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name).Trim('.')) ||
            !ScoreImageApi.RecognizedMediaTypes.TryGetValue(Path.GetExtension(name), out string? type) ||
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) ||
            !string.Equals(mediaType.MediaType, type, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadHttpRequestException("Invalid score file name or content type.");
        }

        byte[] bytes = await ReadBoundedAsync(request, ScoreImageApi.MaximumImageBytes, cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0)
        {
            throw new BadHttpRequestException("Empty score file.");
        }

        bool matches = type switch
        {
            "image/png" => IsStaticPng(bytes),
            "image/jpeg" => bytes is [0xff, 0xd8, 0xff, .., 0xff, 0xd9],
            ScoreImageApi.PdfMediaType => bytes.AsSpan().StartsWith("%PDF-"u8) &&
                bytes.AsSpan().TrimEnd(" \t\r\n"u8).EndsWith("%%EOF"u8),
            _ => false,
        };
        if (!matches)
        {
            throw new ScoreUploadRejectedException();
        }

        return new ScoreUpload(name, type, bytes);
    }

    internal async Task<(byte[] Source, IReadOnlyList<ScoreReviewImage> Pages)> PrepareAsync(
        IPdfPageRenderer renderer, CancellationToken cancellationToken)
    {
        bool isPdf = MediaType == ScoreImageApi.PdfMediaType;
        IReadOnlyList<byte[]> pages = isPdf
            ? await renderer.RenderAsync(Bytes, cancellationToken).ConfigureAwait(false)
            : [Bytes];
        if (pages.Count is 0 or > MaximumPages)
        {
            throw new ScoreUploadRejectedException();
        }

        var screened = new List<ScoreReviewImage>(pages.Count);
        int remaining = MaximumPageBytes;
        foreach (byte[] page in pages)
        {
            byte[] png;
            try
            {
                png = await ScoreImagePreprocessor.ScreenPageAsync(page, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                throw new ScoreUploadRejectedException();
            }

            remaining -= png.Length;
            if (remaining < 0)
            {
                throw new ScoreUploadRejectedException();
            }

            screened.Add(new ScoreReviewImage(png, "image/png"));
        }

        // Audiveris and its repair pass also read printed symbols from the PDF itself.
        return (isPdf ? Bytes : screened[0].Content, screened);
    }

    internal static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    // Check chunk boundaries before decoding. A static decoder might otherwise silently accept
    // extra frames, another file after IEND or a chunk length larger than the upload.
    private static bool IsStaticPng(ReadOnlySpan<byte> bytes)
    {
        if (!bytes.StartsWith(PngSignature)) return false;
        bytes = bytes[PngSignature.Length..];
        const int overhead = 12; // Length, type and CRC.
        while (bytes.Length >= overhead)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(bytes);
            if (length < 0 || length > bytes.Length - overhead) return false;
            var type = bytes.Slice(4, 4);
            if (type.SequenceEqual("acTL"u8)) return false;
            if (type.SequenceEqual("IEND"u8)) return length == 0 && bytes.Length == overhead;
            bytes = bytes[(length + overhead)..];
        }

        return false;
    }

    internal static async Task<byte[]> ReadBoundedAsync(HttpRequest request, int limit, CancellationToken cancellationToken)
    {
        if (request.ContentLength > limit)
        {
            throw TooLarge();
        }

        using var output = new MemoryStream((int)(request.ContentLength ?? 0));
        byte[] buffer = new byte[Math.Min(81920, limit + 1)];
        int count;
        while ((count = await request.Body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > limit)
            {
                throw TooLarge();
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();

        static BadHttpRequestException TooLarge() => new("Request body too large.", StatusCodes.Status413PayloadTooLarge);
    }
}
