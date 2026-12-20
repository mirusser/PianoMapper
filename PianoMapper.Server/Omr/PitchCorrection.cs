using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Gives the notes of a reading the pitches the page prints for them.</summary>
internal sealed class PitchCorrection
{
    /// <summary>What was last added to each white key of each staff, for the notes tied to it.</summary>
    private readonly Dictionary<(int Staff, int Key), int> lastAlters = [];

    /// <param name="find">The printed note of a notehead, or null when none is printed there.</param>
    /// <param name="hasOctaveShift">Whether notes may sound in another octave than the one they are printed in.</param>
    internal void Apply(PlacedBar bar, Func<ProjectSymbol, PrintedNote?> find, bool hasOctaveShift)
    {
        foreach (var note in bar.Notes)
        {
            (int Key, int Alter) pitch = MusicXmlPitch.Read(note.Element)!.Value;
            if (find(note.Head) is { Key: { } key } printed)
            {
                // The step is certain then, and the octave as read is the best guess.
                key += hasOctaveShift ? MusicXmlPitch.KeysPerOctave * (int)Math.Round((pitch.Key - key) / (double)MusicXmlPitch.KeysPerOctave) : 0;
                int alter = printed.Accidental is null && IsTiedToEarlier(note.Element) &&
                    lastAlters.TryGetValue((note.Staff.Number, key), out int tied) ? tied : printed.Alter;
                if (pitch != (key, alter))
                {
                    pitch = (key, alter);
                    Write(note.Element, key, alter, printed.Accidental);
                }
            }

            lastAlters[(note.Staff.Number, pitch.Key)] = pitch.Alter;
        }
    }

    private static void Write(XElement note, int key, int alter, PrintedSymbol? accidental)
    {
        RecognizedBar.Children(note, "pitch").First().ReplaceWith(MusicXmlPitch.Create(note.Name.Namespace, key, alter));
        RecognizedBar.Children(note, "accidental").Remove();
        if (MusicXmlNote.CreateAccidental(note.Name.Namespace, accidental) is { } element)
        {
            BarRhythmWriter.Insert(note, element);
        }
    }

    private static bool IsTiedToEarlier(XElement note) =>
        RecognizedBar.Children(note, "tie").Any(tie => tie.Attribute("type")?.Value == "stop");
}
