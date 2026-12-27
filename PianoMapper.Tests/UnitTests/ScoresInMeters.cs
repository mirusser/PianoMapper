using System.Globalization;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

internal static class ScoresInMeters
{
    /// <summary>Measures as "meter" or "meter=length in quarters", at 60 quarters a minute.</summary>
    internal static Score Create(string measures)
    {
        (TimeSignature Meter, double Quarters)[] parsed =
        [
            .. measures.Split(' ').Select(measure =>
            {
                string[] parts = measure.Split('/', '=');
                int numerator = int.Parse(parts[0], CultureInfo.InvariantCulture);
                int denominator = int.Parse(parts[1], CultureInfo.InvariantCulture);
                double quarters = parts.Length > 2
                    ? double.Parse(parts[2], CultureInfo.InvariantCulture)
                    : numerator * 4.0 / denominator;
                return (new TimeSignature(numerator, new NoteValue(denominator)), quarters);
            }),
        ];
        TimeSignature opening = parsed[0].Meter;
        double beatsPerQuarter = MusicalTime.GetBeats(new NoteValue(4), opening);
        return new Score(
            "Meters",
            opening,
            new Tempo(60 * beatsPerQuarter),
            0,
            [
                .. parsed.Select((measure, index) => new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), index, 0, Staff.Treble)],
                    [],
                    LengthInBeats: measure.Quarters * beatsPerQuarter,
                    TimeSignature: index > 0 && measure.Meter != parsed[index - 1].Meter ? measure.Meter : null)),
            ]);
    }
}
