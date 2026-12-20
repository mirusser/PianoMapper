using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>The key signature in force in every measure, for each staff.</summary>
internal sealed class KeySignatures
{
    private const int Staves = 2;

    private readonly List<int[]> measures = [];

    internal KeySignatures(IEnumerable<XElement> measures)
    {
        int[] inForce = new int[Staves];
        foreach (var measure in measures)
        {
            bool hasNotes = false;
            int[] later = [.. inForce];
            foreach (var element in measure.Elements())
            {
                hasNotes |= element.Name.LocalName == "note";
                foreach (var key in element.Name.LocalName == "attributes" ? RecognizedBar.Children(element, "key") : [])
                {
                    int? staff = int.TryParse(key.Attribute("number")?.Value, out int number) ? number : null;
                    for (int index = 0; index < Staves; index++)
                    {
                        if (staff is null || staff == index + 1)
                        {
                            later[index] = RecognizedBar.ReadNumber(key, "fifths") ?? later[index];
                            // A key after the notes is for the next measure.
                            inForce[index] = hasNotes ? inForce[index] : later[index];
                        }
                    }
                }
            }

            this.measures.Add([.. inForce]);
            inForce = later;
        }
    }

    /// <param name="staff">The number of the staff, counted from 1.</param>
    internal int GetFifths(int measure, int staff) => staff <= Staves ? measures[measure][staff - 1] : 0;
}
