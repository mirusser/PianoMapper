using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace PianoMapper.Server.Omr;

/// <summary>
/// The ink of a page, and what of it Audiveris left unexplained. It shows what a scan prints where nothing was recognized.
/// All sizes are in staff spaces.
/// </summary>
internal sealed class PageInk
{
    // What remains of a filled notehead, and of little else, when only the ink counts that this large a square fits in.
    private const double SquareSize = 0.6;
    private const double MinimumCoreSize = 0.3;
    private const double MaximumCoreSize = 0.85;
    private const double MinimumCoreArea = 0.05;

    private const double HeadWidth = 1.3;
    private const double HeadHeight = 1.05;

    /// <summary>How far from a staff to look for notes.</summary>
    private const double StaffReach = 5.5;

    /// <summary>A very dense head may be a piece of a beam, or a genuine filled notehead on a scan.</summary>
    private const double BeamFill = 0.96;
    private const double BeamContinuation = 0.5;
    private const double ContinuationFill = 0.7;

    // Where an accidental would be, and how much ink it has in strokes too long for a staff line or slur.
    private const double AccidentalReach = 1.35;
    private const double AccidentalGap = 0.12;
    private const double MinimumStroke = 0.32;
    private const double MinimumAccidentalInk = 0.5;
    private const double MinimumAccidentalHeight = 0.9;

    /// <summary>How far ink can run over the edge of what it was recognized as, in pixels.</summary>
    private const int Blur = 2;

    /// <summary>Audiveris reads no larger page.</summary>
    private const int MaximumPixels = 40_000_000;

    private const byte BlackThreshold = 128;

    // These are groups of other symbols, or lines whose boxes are mostly empty.
    private static readonly HashSet<string> Uncovering =
    [
        "slur", "ledger", "wedge", "key", "ending", "sentence", "staff-barline", "beam-group", "head-chord", "rest-chord",
    ];

    private static readonly Configuration DecoderConfiguration = new(new PngConfigurationModule());

    private readonly ProjectPage page;
    private readonly bool[] isUnexplained;

    /// <summary>The number of black pixels above and to the left of each corner between pixels.</summary>
    private readonly int[] blackBefore;

    private PageInk(ProjectPage page, Image<L8> image)
    {
        this.page = page;
        isUnexplained = new bool[page.Width * page.Height];
        blackBefore = new int[(page.Width + 1) * (page.Height + 1)];
        image.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < page.Height; y++)
            {
                Span<L8> row = rows.GetRowSpan(y);
                int black = 0;
                for (int x = 0; x < page.Width; x++)
                {
                    bool isBlack = row[x].PackedValue < BlackThreshold;
                    black += isBlack ? 1 : 0;
                    isUnexplained[(y * page.Width) + x] = isBlack;
                    blackBefore[((y + 1) * (page.Width + 1)) + x + 1] = blackBefore[(y * (page.Width + 1)) + x + 1] + black;
                }
            }
        });
        foreach (var symbol in page.Symbols.Where(symbol => !Uncovering.Contains(symbol.Kind)))
        {
            var (left, top, right, bottom) = Clip(
                symbol.Box.Left - Blur, symbol.Box.Top - Blur, symbol.Box.Right + Blur, symbol.Box.Bottom + Blur);
            for (int y = top; y < bottom; y++)
            {
                isUnexplained.AsSpan((y * page.Width) + left, right - left).Clear();
            }
        }
    }

    /// <returns>The ink, or null when the project has no picture of the page.</returns>
    internal static PageInk? Read(ProjectPage page)
    {
        if (page.Image is null)
        {
            return null;
        }

        using var stream = new MemoryStream(page.Image, writable: false);
        IImageInfo? size = Image.Identify(DecoderConfiguration, stream);
        if (size is null || size.Width != page.Width || size.Height != page.Height || (long)size.Width * size.Height > MaximumPixels)
        {
            throw new InvalidDataException("The Audiveris project has an unusable picture of a page.");
        }

        stream.Position = 0;
        using var image = Image.Load<L8>(DecoderConfiguration, stream);
        return new PageInk(page, image);
    }

    /// <returns>A filled notehead wherever unexplained ink is as large as one.</returns>
    internal List<PrintedSymbol> FindLostHeads()
    {
        int reach = (int)(SquareSize * page.StaffSpace) / 2;
        var found = new List<PrintedSymbol>();
        bool[] isVisited = new bool[isUnexplained.Length];
        foreach (var bar in page.Bars)
        {
            foreach (var staff in bar.Staves)
            {
                double center = (bar.Left + bar.Right) / 2;
                var (left, top, right, bottom) = Clip(
                    bar.Left + (2 * Blur),
                    staff.GetTop(center) - (StaffReach * page.StaffSpace),
                    bar.Right - (2 * Blur),
                    staff.GetBottom(center) + (StaffReach * page.StaffSpace));
                for (int y = top; y < bottom; y++)
                {
                    for (int x = left; x < right; x++)
                    {
                        if (IsCore(x, y, reach, isVisited) && MeasureCore(x, y, reach, isVisited) is { } box)
                        {
                            found.Add(new PrintedSymbol(PrintedSymbol.BlackNotehead, box));
                        }
                    }
                }
            }
        }

        return found;
    }

    internal bool HasDenseHead(ProjectSymbol head)
    {
        var (left, top, right, bottom) = Clip(head.Box.Left, head.Box.Top, head.Box.Right, head.Box.Bottom);
        return head.Shape == PrintedSymbol.BlackNotehead &&
            CountBlack(left, top, right, bottom) > BeamFill * (right - left) * (bottom - top);
    }

    /// <summary>Dense ink that continues beyond the head at beam thickness. A staff line or stem alone is too thin.</summary>
    internal bool IsPieceOfBeam(ProjectSymbol head)
    {
        if (!HasDenseHead(head))
        {
            return false;
        }

        double reach = BeamContinuation * page.StaffSpace;
        double top = head.Box.Top + (head.Box.Height / 4);
        double bottom = head.Box.Bottom - (head.Box.Height / 4);
        return HasContinuation(head.Box.Left - reach, head.Box.Left) || HasContinuation(head.Box.Right, head.Box.Right + reach);

        bool HasContinuation(double start, double end)
        {
            var (left, y1, right, y2) = Clip(start, top, end, bottom);
            return right > left && right - left >= reach - 1 && y2 > y1 &&
                CountBlack(left, y1, right, y2) >= ContinuationFill * (right - left) * (y2 - y1);
        }
    }

    /// <summary>Whether something as large as an accidental stands right before a notehead and was not read.</summary>
    internal bool HasUnreadAccidental(ProjectBar bar, ProjectSymbol head)
    {
        double space = page.StaffSpace;
        var (left, top, right, bottom) = Clip(
            Math.Max(bar.Left + (3 * Blur), head.Box.Left - (AccidentalReach * space)),
            head.Box.CenterY - (AccidentalReach * space),
            head.Box.Left - (AccidentalGap * space),
            head.Box.CenterY + (AccidentalReach * space));
        int ink = 0;
        int highest = bottom;
        int lowest = top;
        for (int x = left; x < right; x++)
        {
            int start = top;
            for (int y = top; y <= bottom; y++)
            {
                if (y < bottom && isUnexplained[(y * page.Width) + x])
                {
                    continue;
                }

                if (y - start >= MinimumStroke * space)
                {
                    ink += y - start;
                    highest = Math.Min(highest, start);
                    lowest = Math.Max(lowest, y);
                }

                start = y + 1;
            }
        }

        return ink >= MinimumAccidentalInk * space * space && lowest - highest >= MinimumAccidentalHeight * space;
    }

    /// <returns>The place of the notehead whose middle holds this pixel, or null when the ink is too small or too large for one.</returns>
    private PageBox? MeasureCore(int startX, int startY, int reach, bool[] isVisited)
    {
        var (left, top, right, bottom, area) = (startX, startY, startX, startY, 0);
        var pending = new Stack<(int X, int Y)>([(startX, startY)]);
        isVisited[(startY * page.Width) + startX] = true;
        while (pending.TryPop(out var pixel))
        {
            (left, top, right, bottom, area) =
                (Math.Min(left, pixel.X), Math.Min(top, pixel.Y), Math.Max(right, pixel.X), Math.Max(bottom, pixel.Y), area + 1);
            foreach (var (x, y) in new[] { (pixel.X + 1, pixel.Y), (pixel.X - 1, pixel.Y), (pixel.X, pixel.Y + 1), (pixel.X, pixel.Y - 1) })
            {
                if (IsCore(x, y, reach, isVisited))
                {
                    isVisited[(y * page.Width) + x] = true;
                    pending.Push((x, y));
                }
            }
        }

        double width = (right - left + 1) / page.StaffSpace;
        double height = (bottom - top + 1) / page.StaffSpace;
        return width is >= MinimumCoreSize and <= MaximumCoreSize && height is >= MinimumCoreSize and <= MaximumCoreSize &&
            area >= MinimumCoreArea * page.StaffSpace * page.StaffSpace
                ? new PageBox(
                    ((left + right) / 2.0) - (HeadWidth * page.StaffSpace / 2),
                    ((top + bottom) / 2.0) - (HeadHeight * page.StaffSpace / 2),
                    HeadWidth * page.StaffSpace,
                    HeadHeight * page.StaffSpace)
                : null;
    }

    /// <summary>Whether the square around an unexplained pixel is all ink.</summary>
    private bool IsCore(int x, int y, int reach, bool[] isVisited) =>
        x >= reach && y >= reach && x + reach < page.Width && y + reach < page.Height &&
        isUnexplained[(y * page.Width) + x] && !isVisited[(y * page.Width) + x] &&
        CountBlack(x - reach, y - reach, x + reach + 1, y + reach + 1) == ((2 * reach) + 1) * ((2 * reach) + 1);

    private int CountBlack(int left, int top, int right, int bottom)
    {
        int stride = page.Width + 1;
        return blackBefore[(bottom * stride) + right] - blackBefore[(top * stride) + right] -
            blackBefore[(bottom * stride) + left] + blackBefore[(top * stride) + left];
    }

    private (int Left, int Top, int Right, int Bottom) Clip(double left, double top, double right, double bottom)
    {
        int clippedLeft = (int)Math.Clamp(left, 0, page.Width);
        int clippedTop = (int)Math.Clamp(top, 0, page.Height);
        return (clippedLeft, clippedTop,
            (int)Math.Clamp(right, clippedLeft, page.Width), (int)Math.Clamp(bottom, clippedTop, page.Height));
    }
}
