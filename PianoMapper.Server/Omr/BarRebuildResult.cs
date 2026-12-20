using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>What <see cref="BarRebuild"/> found a bar to hold.</summary>
internal sealed record BarRebuildResult(IReadOnlyList<BarChord> Chords, IReadOnlyList<ChordRhythm> Rhythms, BarRhythm Rhythm)
{
    /// <param name="divisions">The divisions of a quarter note in the bar.</param>
    internal void Write(XDocument score, XElement measure, int divisions)
    {
        int scale = BarRhythmWriter.GetRequiredScale(Chords, Rhythms, Rhythm, divisions);
        BarRhythm.ScaleDurations(score, scale);
        // The writer takes what stands between the notes along with them, so the new notes need a place too.
        measure.Add(Chords.SelectMany(chord => chord.Notes).Where(note => note.Parent is null));
        BarRhythmWriter.Write(measure, Chords, Rhythms, Rhythm, divisions * scale);
        foreach (var (chord, rhythm) in Chords.Zip(Rhythms))
        {
            RecognizedBar.Children(chord.Notes[0], "chord").Remove();
            foreach (var note in chord.Notes.Where(_ => !rhythm.IsTuplet))
            {
                BarRhythmWriter.RemoveTuplet(note);
            }
        }
    }
}
