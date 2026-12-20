using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Counts the time of one bar in ticks so small that every note value and tuplet in it is a whole number of them.</summary>
internal sealed class BarRhythm
{
    /// <summary>The note types the score reader knows, each half as long as the one before it.</summary>
    internal static readonly string[] Types = ["whole", "half", "quarter", "eighth", "16th", "32nd", "64th", "128th"];

    internal const int EighthTypeIndex = 3;

    private const int QuarterNotesPerWholeNote = 4;

    // A 128th with three dots, in a tuplet of 3, 5, 7 or 9.
    private const long SmallestTicksPerQuarter = 256 * 315;

    internal BarRhythm(RecognizedBar bar)
    {
        TicksPerQuarter = bar.Measure.Descendants()
            .Where(element => element.Name.LocalName == "time-modification")
            .Select(ratio => SmallestTicksPerQuarter * (RecognizedBar.ReadNumber(ratio, "actual-notes") ?? 1))
            .Append(bar.Divisions)
            .Aggregate(SmallestTicksPerQuarter, LeastCommonMultiple);
        Length = (long)bar.Beats * QuarterNotesPerWholeNote * TicksPerQuarter / bar.BeatType;
    }

    internal long TicksPerQuarter { get; }

    /// <summary>What the meter asks for, in ticks.</summary>
    internal long Length { get; }

    internal long ToTicks(int duration, int divisions) => duration * TicksPerQuarter / divisions;

    internal long GetLength(ChordRhythm rhythm)
    {
        long undotted = (QuarterNotesPerWholeNote * TicksPerQuarter) >> rhythm.TypeIndex;
        return ((2 * undotted) - (undotted >> rhythm.Dots)) * rhythm.NormalNotes / rhythm.ActualNotes;
    }

    /// <summary>Counts the same time in divisions that are <paramref name="scale"/> times as small.</summary>
    internal static void ScaleDurations(XContainer container, int scale)
    {
        foreach (var element in container.Descendants().Where(element => element.Name.LocalName is "divisions" or "duration" or "offset"))
        {
            element.Value = (int.Parse(element.Value, CultureInfo.InvariantCulture) * scale).ToString(CultureInfo.InvariantCulture);
        }
    }

    internal static long LeastCommonMultiple(long first, long second) =>
        first / (long)BigInteger.GreatestCommonDivisor(first, second) * second;
}
