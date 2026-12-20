using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Reads and writes the pitch of a MusicXML note as a white key, counted from C0, and what an accidental adds to it.</summary>
internal static class MusicXmlPitch
{
    /// <summary>The steps in the order sharp keys add them; flat keys add them from the end.</summary>
    private const string StepsBySharps = "FCGDAEB";

    private const string Steps = "CDEFGAB";

    internal const int KeysPerOctave = 7;

    internal static string GetStep(int key) => Steps.Substring(key % Steps.Length, 1);

    /// <returns>What a key signature does to a step, in semitones.</returns>
    internal static int GetKeyAlter(string step, int fifths)
    {
        int order = StepsBySharps.IndexOf(step, StringComparison.Ordinal);
        return order < fifths ? 1 : order >= StepsBySharps.Length + fifths ? -1 : 0;
    }

    /// <returns>The pitch of the note, or null for a rest.</returns>
    internal static (int Key, int Alter)? Read(XElement note) =>
        RecognizedBar.Children(note, "pitch").FirstOrDefault() is { } pitch &&
        RecognizedBar.Children(pitch, "step").FirstOrDefault()?.Value.Trim() is { Length: 1 } step &&
        RecognizedBar.ReadNumber(pitch, "octave") is { } octave
            ? ((octave * Steps.Length) + Steps.IndexOf(step, StringComparison.Ordinal), RecognizedBar.ReadNumber(pitch, "alter") ?? 0)
            : null;

    internal static XElement Create(XNamespace ns, int key, int alter) => new(
        ns + "pitch",
        new XElement(ns + "step", GetStep(key)),
        alter == 0 ? null : new XElement(ns + "alter", alter.ToString(CultureInfo.InvariantCulture)),
        new XElement(ns + "octave", (key / Steps.Length).ToString(CultureInfo.InvariantCulture)));
}
