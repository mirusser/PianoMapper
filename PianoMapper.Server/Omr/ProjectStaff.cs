namespace PianoMapper.Server.Omr;

/// <summary>One staff of one system, as Audiveris traced it.</summary>
/// <param name="Number">Its number within the system, 1 for the upper one.</param>
/// <param name="TopLine">The points its top line runs through, from left to right.</param>
/// <param name="BottomLine">The same for its bottom line.</param>
internal sealed record ProjectStaff(
    string Id, int Number, IReadOnlyList<(double X, double Y)> TopLine, IReadOnlyList<(double X, double Y)> BottomLine)
{
    /// <summary>The steps from the bottom line to the top one, counting lines and spaces.</summary>
    internal const int TopLinePosition = 8;

    /// <summary>How far apart two ledger steps are, in pixels; scans often print ledger lines wider apart than staff lines.</summary>
    internal double StepAbove { get; init; } = GetStep(TopLine, BottomLine);

    internal double StepBelow { get; init; } = GetStep(TopLine, BottomLine);

    /// <summary>The height of a step on the page, in lines and spaces above the bottom line; a line is even, a space odd.</summary>
    internal double GetPosition(double x, double y)
    {
        double top = GetY(TopLine, x);
        double bottom = GetY(BottomLine, x);
        return y < top ? TopLinePosition + ((top - y) / StepAbove)
            : y > bottom ? (bottom - y) / StepBelow
            : (bottom - y) * TopLinePosition / (bottom - top);
    }

    internal double GetTop(double x) => GetY(TopLine, x);

    internal double GetBottom(double x) => GetY(BottomLine, x);

    private static double GetStep(IReadOnlyList<(double X, double Y)> top, IReadOnlyList<(double X, double Y)> bottom) =>
        (bottom[0].Y - top[0].Y) / TopLinePosition;

    private static double GetY(IReadOnlyList<(double X, double Y)> line, double x)
    {
        if (x <= line[0].X)
        {
            return line[0].Y;
        }

        for (int index = 1; index < line.Count; index++)
        {
            if (x <= line[index].X)
            {
                var (startX, startY) = line[index - 1];
                var (endX, endY) = line[index];
                return endX == startX ? endY : startY + ((endY - startY) * (x - startX) / (endX - startX));
            }
        }

        return line[^1].Y;
    }
}
