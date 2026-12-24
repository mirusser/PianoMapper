using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace PianoMapper.Server.Omr;

/// <summary>Traces five-line staves across narrow image strips. The traces give a conservative coverage estimate and
/// a vertical displacement field for a deskewed, flattened retry.</summary>
internal sealed class ScorePhotoGeometry
{
    private const int StripCount = 15;
    private const int MinimumStaffSamples = 6;
    private const int MaximumAnalysisWidth = 1800;
    private const int MaximumAnalysisHeight = 2400;
    private const int MaximumRetryPixels = 40_000_000;
    private const byte Dark = 160;
    private static readonly double[] BarlineSlopes = [0, -0.06, 0.06];

    private readonly int width;
    private readonly int height;
    private readonly StaffTrace[] traces;
    private readonly int stripWidth;
    private readonly bool hasBars;

    private ScorePhotoGeometry(int width, int height, int stripWidth, double staffSpace, StaffTrace[] traces, Image<L8> image,
        CancellationToken cancellationToken)
    {
        this.width = width;
        this.height = height;
        this.stripWidth = stripWidth;
        this.traces = traces;
        StaffSpace = staffSpace;
        MinimumBars = CountBars(image, cancellationToken);
        hasBars = MinimumBars > 0 || traces.Any(trace => HasOwnBarlines(trace, image, cancellationToken));
    }

    internal int StaffCount => traces.Length;
    internal double StaffSpace { get; }

    /// <summary>The bars of paired staves, whose barlines run from one staff to the other. Zero for a melody.</summary>
    internal int MinimumBars { get; }

    internal bool HasDistortion => traces.Any(trace => trace.Displacement(width / 2.0) > Math.Max(2, StaffSpace * 0.35));

    internal static ScorePhotoGeometry? Analyze(Image<L8> source, CancellationToken cancellationToken) =>
        TraceStaves(source, cancellationToken) is { StaffCount: > 1 } geometry ? geometry : null;

    /// <summary>The staff space, in pixels, of a page with a staff divided into bars, paired with another or alone like a
    /// line of a melody. Null when there is no such staff.</summary>
    internal static double? FindStaffSpace(Image<L8> source, CancellationToken cancellationToken) =>
        TraceStaves(source, cancellationToken) is { hasBars: true } geometry
            ? geometry.StaffSpace * source.Height / geometry.height : null;

    private static ScorePhotoGeometry? TraceStaves(Image<L8> source, CancellationToken cancellationToken)
    {
        if (source.Width < 96 || source.Height < 80)
        {
            return null;
        }

        double scale = Math.Min(1, Math.Min((double)MaximumAnalysisWidth / source.Width, (double)MaximumAnalysisHeight / source.Height));
        using Image<L8> image = source.Clone(context => context.Resize(
            Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale))));
        int stripWidth = Math.Max(30, (int)Math.Round(image.Width * 0.04));
        int[] columns = [.. Enumerable.Range(1, StripCount).Select(index => image.Width * index / (StripCount + 1))];
        var candidates = new List<StaffBand>[columns.Length];
        foreach (var (index, x) in columns.Index())
        {
            cancellationToken.ThrowIfCancellationRequested();
            candidates[index] = ReadBands(image, x, stripWidth);
        }

        StaffBand[] strong = [.. candidates.SelectMany(bands => bands).Where(band => band.Confidence > 0.45)];
        if (strong.Length == 0)
        {
            return null;
        }

        int space = Enumerable.Range(4, 37).MaxBy(size => strong.Where(band => Math.Abs(band.Space - size) < 1.5).Sum(band => band.Confidence));
        StaffBand[][] bandsByColumn = [.. candidates.Select(bands => SelectBands(bands, space))];
        // Avoid anchoring on a page edge; a middle strip usually crosses both hands of every system.
        int anchor = Enumerable.Range(3, columns.Length - 6).MaxBy(index =>
            (bandsByColumn[index].Length, -Math.Abs(index - (columns.Length / 2))));
        StaffTrace[] traces = [.. bandsByColumn[anchor].Select(band => Trace(band, anchor, bandsByColumn, columns, space, image.Width))
            .OfType<StaffTrace>().OrderBy(trace => trace.At(image.Width / 2.0))];
        return traces.Length > 0 ? new ScorePhotoGeometry(image.Width, image.Height, stripWidth, space, traces, image, cancellationToken) : null;
    }

    internal Image<L8> CreateRetry(Image<L8> source, bool straighten, CancellationToken cancellationToken)
    {
        double scaleX = (double)source.Width / width;
        double scaleY = (double)source.Height / height;
        int left = straighten ? (int)Math.Round(Math.Clamp(traces.Min(trace => trace.Start) - (width * 0.10), 0, width * 0.16) * scaleX) : 0;
        int right = straighten ? (int)Math.Round(Math.Clamp(traces.Max(trace => trace.End) + (width * 0.10), width * 0.84, width) * scaleX) : source.Width;
        // A small border crop can remove the edge of a photographed sheet while preserving staff starts and ends.
        if (straighten && traces.Min(trace => trace.Start) > width * 0.06)
        {
            left = Math.Max(left, (int)(source.Width * 0.02));
        }

        if (straighten && traces.Max(trace => trace.End) < width * 0.94)
        {
            right = Math.Min(right, (int)(source.Width * 0.98));
        }

        var result = new Image<L8>(right - left, source.Height, new L8(255));
        try
        {
            if (straighten)
            {
                Flatten(source, result, left, scaleX, scaleY, cancellationToken);
            }
            else
            {
                source.ProcessPixelRows(result, (input, output) =>
                {
                    for (int y = 0; y < source.Height; y++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        input.GetRowSpan(y).CopyTo(output.GetRowSpan(y));
                    }
                });
            }

            double actualSpace = StaffSpace * scaleY;
            double target = straighten || actualSpace < 18 ? 22 : 15;
            double scale = Math.Min(Math.Clamp(target / actualSpace, 0.7, 2),
                Math.Sqrt((double)MaximumRetryPixels / ((long)result.Width * result.Height)));
            result.Mutate(context => context.Resize(Math.Max(1, (int)Math.Round(result.Width * scale)),
                Math.Max(1, (int)Math.Round(result.Height * scale)), KnownResamplers.Lanczos3));
            ClearEdge(result);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private void Flatten(Image<L8> source, Image<L8> result, int left, double scaleX, double scaleY, CancellationToken cancellationToken)
    {
        double[] target = [0, .. traces.Select(trace => trace.At(width / 2.0) * scaleY), source.Height - 1];
        // Reject crossing or degenerate traces rather than folding the page.
        if (target.Zip(target.Skip(1)).Any(pair => pair.First >= pair.Second))
        {
            throw new InvalidDataException("The photo's staff traces cross.");
        }

        double[][] mapping = [.. Enumerable.Range(0, result.Width).Select(x => (double[])[
            0, .. traces.Select(trace => trace.At((x + left) / scaleX) * scaleY), source.Height - 1])];
        if (mapping.Any(at => at.Zip(at.Skip(1)).Any(pair => pair.First >= pair.Second)))
        {
            throw new InvalidDataException("The photo's staff traces cross.");
        }
        result.ProcessPixelRows(rows =>
        {
            int segment = 0;
            for (int y = 0; y < result.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                while (segment < target.Length - 2 && y > target[segment + 1]) segment++;
                double fraction = (y - target[segment]) / (target[segment + 1] - target[segment]);
                Span<L8> row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                {
                    double[] at = mapping[x];
                    double from = Math.Clamp(at[segment] + ((at[segment + 1] - at[segment]) * fraction), 0, source.Height - 1);
                    int top = (int)from;
                    int bottom = Math.Min(top + 1, source.Height - 1);
                    double blend = from - top;
                    row[x] = new L8((byte)Math.Round((source[x + left, top].PackedValue * (1 - blend)) +
                        (source[x + left, bottom].PackedValue * blend)));
                }
            }
        });
    }

    private static List<StaffBand> ReadBands(Image<L8> image, int x, int stripWidth)
    {
        int left = Math.Max(0, x - (stripWidth / 2));
        int right = Math.Min(image.Width, x + (stripWidth / 2));
        var profile = new double[image.Height];
        image.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < rows.Height; y++)
            {
                int black = 0;
                foreach (L8 pixel in rows.GetRowSpan(y)[left..right]) black += pixel.PackedValue < Dark ? 1 : 0;
                profile[y] = (double)black / (right - left);
            }
        });

        var peaks = new List<(double Y, double Strength)>();
        for (int y = 1; y < profile.Length - 1; y++)
        {
            if (profile[y] < 0.26 || profile[y] < profile[y - 1] || profile[y] < profile[y + 1]) continue;
            int start = y;
            while (y < profile.Length - 2 && profile[y + 1] == profile[y]) y++;
            peaks.Add(((start + y) / 2.0, profile[y]));
        }

        var bands = new List<StaffBand>();
        double[] positions = [.. peaks.Select(peak => peak.Y)];
        for (int i = 0; i < peaks.Count; i++)
        {
            for (int j = i + 1; j < peaks.Count; j++)
            {
                double distance = positions[j] - positions[i];
                if (distance < 4) continue;
                if (distance > Math.Min(40, image.Width / 30.0)) break;
                var match = new int[5] { i, j, -1, -1, -1 };
                for (int line = 2; line < match.Length; line++)
                {
                    double expected = positions[i] + (line * distance);
                    double tolerance = Math.Max(1.5, distance * 0.23);
                    int nearest = LowerBound(positions, expected - tolerance);
                    double best = double.MaxValue;
                    for (int k = nearest; k < peaks.Count && positions[k] <= expected + tolerance; k++)
                    {
                        double difference = Math.Abs(positions[k] - expected) - (peaks[k].Strength * 0.6);
                        if (difference < best) (best, match[line]) = (difference, k);
                    }

                    if (match[line] < 0) break;
                }

                if (match[^1] < 0) continue;
                double space = (positions[match[^1]] - positions[i]) / 4;
                double error = match.Select((index, line) => Math.Abs(positions[index] - positions[i] - (line * space))).Sum() / distance;
                if (error <= 0.75)
                {
                    bands.Add(new StaffBand(positions[i], positions[match[^1]], space,
                        match.Average(index => peaks[index].Strength) - (error * 0.18)));
                }
            }
        }

        return bands;
    }

    private static StaffBand[] SelectBands(List<StaffBand> candidates, double space)
    {
        var selected = new List<StaffBand>();
        foreach (StaffBand band in candidates.OrderByDescending(band => band.Confidence))
        {
            if (band.Confidence >= 0.37 && Math.Abs(band.Space - space) <= space * 0.25 &&
                !selected.Any(other => band.Top < other.Bottom + space && band.Bottom > other.Top - space))
            {
                selected.Add(band);
            }
        }

        return [.. selected.OrderBy(band => band.Top)];
    }

    private static StaffTrace? Trace(StaffBand anchor, int anchorIndex, StaffBand[][] columns, int[] x, double space, int width)
    {
        var points = new List<(double X, double Y)> { (x[anchorIndex], anchor.Center) };
        foreach (int direction in new[] { -1, 1 })
        {
            double previous = anchor.Center;
            for (int i = anchorIndex + direction; i >= 0 && i < columns.Length; i += direction)
            {
                StaffBand? band = columns[i].MinBy(band => Math.Abs(band.Center - previous));
                if (band is not null && Math.Abs(band.Center - previous) < space * 2.7)
                {
                    points.Add((x[i], band.Center));
                    previous = band.Center;
                }
            }
        }

        return points.Count >= MinimumStaffSamples ? StaffTrace.Fit([.. points.OrderBy(point => point.X)], width, space) : null;
    }

    private int CountBars(Image<L8> image, CancellationToken cancellationToken)
    {
        var pairedBars = new List<(int Upper, int Bars)>();
        for (int i = 0; i < traces.Length - 1; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StaffTrace upper = traces[i];
            StaffTrace lower = traces[i + 1];
            double separation = lower.At(width / 2.0) - upper.At(width / 2.0);
            if (separation < StaffSpace * 7 || separation > StaffSpace * 25) continue;
            int start = Math.Max(2, (int)Math.Max(upper.Start, lower.Start) - stripWidth);
            int end = Math.Min(width - 2, (int)Math.Min(upper.End, lower.End) + stripWidth + 1);
            int last = -width;
            int crossings = 0;
            for (int x = start; x < end; x++)
            {
                int top = (int)Math.Clamp(upper.At(x), 0, height - 1);
                int bottom = (int)Math.Clamp(lower.At(x), top, height - 1);
                if (bottom - top < StaffSpace * 7) continue;
                if (BarlineSlopes.Any(slope => IsStroke(image, x, top, top, bottom, slope)))
                {
                    if (x - last > StaffSpace * 1.5) crossings++;
                    last = x;
                }
            }

            // The first crossing may be the system's left edge; count only the bars between crossings.
            if (crossings > 1) pairedBars.Add((i, crossings - 1));
        }

        int bars = 0;
        var paired = new HashSet<int>();
        foreach (var pair in pairedBars.OrderByDescending(pair => pair.Bars))
        {
            if (paired.Contains(pair.Upper) || paired.Contains(pair.Upper + 1)) continue;
            paired.Add(pair.Upper);
            paired.Add(pair.Upper + 1);
            bars += pair.Bars;
        }

        return bars;
    }

    /// <summary>Whether a staff has barlines that stop at its outer lines. The upright rules of a table or of ruled paper
    /// run on past any five of the lines.</summary>
    private bool HasOwnBarlines(StaffTrace staff, Image<L8> image, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int start = Math.Max(2, (int)staff.Start - stripWidth);
        int end = Math.Min(width - 2, (int)staff.End + stripWidth + 1);
        int last = -width;
        var stops = new List<bool>();
        for (int x = start; x < end; x++)
        {
            double top = staff.At(x) - (StaffSpace * 2);
            double bottom = top + (StaffSpace * 4);
            if (!BarlineSlopes.Any(slope => IsStroke(image, x, top, top, bottom, slope))) continue;
            // A stroke covers a few columns, and at its edge a slanted sample can leave a rule that runs on.
            if (x - last > StaffSpace * 1.5) stops.Add(true);
            stops[^1] &= !BarlineSlopes.Any(slope =>
                IsStroke(image, x, top, top - (StaffSpace * 0.75), top - (StaffSpace * 0.25), slope) ||
                IsStroke(image, x, top, bottom + (StaffSpace * 0.25), bottom + (StaffSpace * 0.75), slope));
            last = x;
        }

        return stops.Count(stop => stop) > 1;
    }

    /// <summary>Whether ink runs from one height to another along a line that crosses <paramref name="top"/> at
    /// <paramref name="x"/>.</summary>
    private bool IsStroke(Image<L8> image, int x, double top, double from, double to, double slope)
    {
        int black = 0;
        int samples = 0;
        for (int y = (int)from; y < to; y += 2)
        {
            samples++;
            int at = (int)Math.Round(x + ((y - top) * slope));
            if (at >= 1 && at < width - 1 && y >= 0 && y < height && (image[at, y].PackedValue < Dark ||
                image[at - 1, y].PackedValue < Dark || image[at + 1, y].PackedValue < Dark)) black++;
        }

        return black >= samples * 0.85;
    }

    private static int LowerBound(double[] positions, double value)
    {
        int index = Array.BinarySearch(positions, value);
        return index >= 0 ? index : ~index;
    }

    private static void ClearEdge(Image<L8> image)
    {
        int edge = Math.Min(2, Math.Min(image.Width, image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < edge; x++)
            {
                image[x, y] = new L8(255);
                image[image.Width - 1 - x, y] = new L8(255);
            }
        }

        for (int x = 0; x < image.Width; x++)
        for (int y = 0; y < edge; y++)
        {
            image[x, y] = new L8(255);
            image[x, image.Height - 1 - y] = new L8(255);
        }
    }

    private sealed record StaffBand(double Top, double Bottom, double Space, double Confidence)
    {
        internal double Center => (Top + Bottom) / 2;
    }

    private sealed class StaffTrace(double slope, double origin, double[] x, double[] residual)
    {
        internal double Start => x[0];
        internal double End => x[^1];

        internal double Displacement(double middle)
        {
            double left = At(Start);
            double center = At(middle);
            double right = At(End);
            return Math.Max(left, Math.Max(center, right)) - Math.Min(left, Math.Min(center, right));
        }

        internal double At(double position)
        {
            double within = Math.Clamp(position, Start, End);
            int index = Math.Clamp(LowerBound(x, within) - 1, 0, x.Length - 2);
            double fraction = (within - x[index]) / (x[index + 1] - x[index]);
            return origin + (slope * position) + residual[index] + ((residual[index + 1] - residual[index]) * fraction);
        }

        internal static StaffTrace Fit((double X, double Y)[] points, int width, double space)
        {
            double[] slopes = [.. points.Index().SelectMany(first => points.Skip(first.Index + 1)
                .Where(second => second.X - first.Item.X > width * 0.17)
                .Select(second => (second.Y - first.Item.Y) / (second.X - first.Item.X)))];
            double slope = slopes.Length == 0 ? 0 : Median(slopes);
            double origin = Median([.. points.Select(point => point.Y - (slope * point.X))]);
            (double X, double Y)[] inliers = [.. points.Where(point => Math.Abs(point.Y - origin - (slope * point.X)) < space * 0.8)];
            if (inliers.Length < 3) inliers = points;
            double[] residuals = [.. inliers.Select(point => point.Y - origin - (slope * point.X))];
            double[] smooth = [.. Enumerable.Range(0, residuals.Length).Select(i =>
                Median(residuals[Math.Max(0, i - 1)..Math.Min(residuals.Length, i + 2)]))];
            return new StaffTrace(slope, origin, [.. inliers.Select(point => point.X)], smooth);
        }

        private static double Median(double[] values)
        {
            Array.Sort(values);
            int middle = values.Length / 2;
            return values.Length % 2 == 0 ? (values[middle - 1] + values[middle]) / 2 : values[middle];
        }
    }
}
