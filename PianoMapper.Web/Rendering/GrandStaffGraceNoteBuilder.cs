using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// What grace notes look like, as in the music-theory book (p. 145): everything of them has 0.6 of its usual size, and their
/// stems point up unless the file says otherwise or their staff has two voices.
/// </summary>
internal static class GrandStaffGraceNoteBuilder
{
    /// <summary>The size of a grace note beside a main note's, as in canvas.js.</summary>
    internal const double Scale = 0.6;

    private const double StemLengthInStaffSpaces = 3.5 * Scale;
    private const double ExtraStemLengthPerBeam = 0.75 * Scale;
    // As many beams as leave the shortest stem enough of itself.
    private const int BeamsThatFit = 2;
    private const double MaximumBeamRiseInStaffSpaces = 0.35;

    // The room that one is given in a row, in scene X, for its size in staff spaces: between what one is on a phone (0.022)
    // and on a 928 px canvas (0.017). canvas.js spreads or squeezes the notes to the room there is.
    private const double SceneXPerStaffSpace = 0.0185;
    private const double GapBefore = 0.35;
    private const double HeadWidth = 1.2 * Scale;
    private const double ChordDistance = 1;
    private const double AccidentalRoom = 0.7;
    private const double FlagRoom = 0.5;
    private const double GapAfter = 0.4;

    /// <summary>How much room, in scene X, grace notes need between what is before them and their main note.</summary>
    internal static double GetRoom(ScoreMeasure measure, ScoreGraceSequence sequence, int keyFifths)
    {
        ScoreGraceNote[][] chords = GetChords(measure, sequence);
        int accidentalChords = chords.Count(chord => chord.Any(note => GetAccidental(note, keyFifths) is not null));
        bool[] isBeamedToNext = GetBeams(chords);
        int flaggedChords = chords.Where((chord, index) =>
            GetStrokeCount(chord[0].NoteValue) > 0 && !isBeamedToNext[index] && (index == 0 || !isBeamedToNext[index - 1])).Count();
        return SceneXPerStaffSpace * (GapBefore + HeadWidth + ((sequence.Chords.Count - 1) * ChordDistance) +
            (accidentalChords * AccidentalRoom) + (flaggedChords * FlagRoom) + GapAfter);
    }

    /// <summary>About where canvas.js draws one of a group's chords, for a slur that must keep clear of it.</summary>
    internal static double EstimateX(GrandStaffGraceGroup group, int chordIndex) =>
        group.AnchorX - (SceneXPerStaffSpace * (GapAfter + HeadWidth + ((group.Chords.Count - 1 - chordIndex) * ChordDistance)));

    /// <summary>The chords of a sequence on the staff that its main note is drawn on.</summary>
    /// <param name="voiceDirection">Where its voice's stems point when its staff has several voices.</param>
    internal static IReadOnlyList<GrandStaffGraceChord> BuildChords(
        ScoreMeasure measure,
        ScoreGraceSequence sequence,
        Staff staff,
        StemDirection? voiceDirection,
        int keyFifths,
        double trebleLift)
    {
        ScoreGraceNote[][] chords = GetChords(measure, sequence);
        StemDirection direction = chords.SelectMany(chord => chord).Select(note => note.StemDirection).OfType<ScoreStemDirection>()
            .Select(written => written == ScoreStemDirection.Up ? StemDirection.Up : StemDirection.Down)
            .Cast<StemDirection?>()
            .FirstOrDefault() ?? voiceDirection ?? StemDirection.Up;
        int sign = direction == StemDirection.Up ? 1 : -1;
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        bool[] isBeamedToNext = GetBeams(chords);
        (ScoreGraceNote Note, StaffPlacement Position)[][] placed =
        [
            .. chords.Select(chord => chord
                .Select(note => (Note: note, Position: GrandStaffLayout.GetPosition(GetNotatedPitch(note), staff)))
                .OrderBy(item => sign * item.Position.DiatonicPosition.DiatonicOffset)
                .ToArray()),
        ];
        double GetY(float y) => GrandStaffLayout.SeparateStaffY(y, staff, trebleLift);

        var stemEndYs = new double[chords.Length];
        var hasSlash = new bool[chords.Length];
        for (int start = 0, end; start < chords.Length; start = end + 1)
        {
            end = start;
            while (isBeamedToNext[end])
            {
                end++;
            }

            // Heights are counted along the stems, so the outermost one is the highest whichever way they point.
            double[] heads = [.. placed[start..(end + 1)].Select(chord => sign * GetY(chord[^1].Position.Y) / staffSpace)];
            int beamCount = end == start ? 0 : chords[start..(end + 1)].Max(chord => GetStrokeCount(chord[0].NoteValue));
            double length = StemLengthInStaffSpaces + (Math.Max(0, beamCount - BeamsThatFit) * ExtraStemLengthPerBeam);
            double rise = Math.Clamp(heads[^1] - heads[0], -MaximumBeamRiseInStaffSpaces, MaximumBeamRiseInStaffSpaces);
            double[] line = [.. heads.Select((_, index) => heads.Length == 1 ? 0 : rise * index / (heads.Length - 1))];
            double lowest = heads.Zip(line, (head, y) => head + length - y).Max();
            // One slash is for all the notes of a beam.
            hasSlash[start] = chords[start..(end + 1)].Any(chord => chord.Any(note => note.HasSlash));
            for (int index = start; index <= end; index++)
            {
                stemEndYs[index] = sign * (lowest + line[index - start]) * staffSpace;
            }
        }

        return
        [
            .. placed.Select((chord, index) =>
            {
                var heads = new List<GrandStaffGraceHead>(chord.Length);
                for (int headIndex = 0; headIndex < chord.Length; headIndex++)
                {
                    var (note, position) = chord[headIndex];
                    bool isBesideASecond = headIndex > 0 && !heads[^1].IsDisplaced && Math.Abs(
                        position.DiatonicPosition.DiatonicOffset -
                        chord[headIndex - 1].Position.DiatonicPosition.DiatonicOffset) == 1;
                    heads.Add(new GrandStaffGraceHead(GetY(position.Y), isBesideASecond, GetAccidental(note, keyFifths)));
                }

                return new GrandStaffGraceChord(
                    heads,
                    [.. chord.SelectMany(item => item.Position.LedgerLineYs).Distinct().Select(y => GetY(y))],
                    direction,
                    stemEndYs[index],
                    GetStrokeCount(chord[0].Note.NoteValue),
                    isBeamedToNext[index],
                    HasSlash: hasSlash[index]);
            }),
        ];
    }

    /// <summary>The highest and the lowest Y that a chord draws at: its stem's end, its heads and their accidentals.</summary>
    internal static (double Top, double Bottom) GetInk(GrandStaffGraceChord chord, double staffSpace)
    {
        double headReach = GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * Scale * staffSpace;
        double[] ys =
        [
            chord.StemEndY,
            .. chord.Heads.SelectMany(head => new[] { head.Y + headReach, head.Y - headReach }),
            .. chord.Heads.SelectMany(head => head.Accidental is { } accidental ? GetAccidentalYs(head.Y, accidental) : []),
        ];
        return (ys.Max(), ys.Min());

        double[] GetAccidentalYs(double headY, string accidental)
        {
            var (above, below, _) = GrandStaffSceneBuilder.GetAccidentalInk(accidental);
            return [headY + (above * Scale * staffSpace), headY - (below * Scale * staffSpace)];
        }
    }

    private static ScoreGraceNote[][] GetChords(ScoreMeasure measure, ScoreGraceSequence sequence) =>
        [.. sequence.Chords.Select(chord => chord.Select(index => measure.GraceNotes[index]).ToArray())];

    // A file may leave its beams out. Two or more grace notes before one note are beamed together then.
    private static bool[] GetBeams(ScoreGraceNote[][] chords)
    {
        bool hasWrittenBeams = chords.Any(chord => chord.Any(note => note.Beams.Count > 0));
        bool haveAllFlags = chords.All(chord => GetStrokeCount(chord[0].NoteValue) > 0);
        ScoreBeamKind? GetPrimaryBeam(ScoreGraceNote[] chord) =>
            chord.SelectMany(note => note.Beams).FirstOrDefault(beam => beam.Number == 1)?.Kind;
        return
        [
            .. chords.Select((chord, index) => index + 1 < chords.Length && (hasWrittenBeams
                ? GetPrimaryBeam(chord) is ScoreBeamKind.Begin or ScoreBeamKind.Continue &&
                    GetPrimaryBeam(chords[index + 1]) is ScoreBeamKind.Continue or ScoreBeamKind.End
                : haveAllFlags)),
        ];
    }

    private static int GetStrokeCount(NoteValue value) => Math.Max(0, (int)Math.Log2(value.Denominator) - 2);

    private static string? GetAccidental(ScoreGraceNote note, int keyFifths) => note.Accidental is { } accidental
        ? GrandStaffSceneBuilder.GetAccidentalGlyph(accidental)
        : GrandStaffSceneBuilder.GetScoreAccidentalGlyph(GetNotatedPitch(note), keyFifths);

    internal static Pitch GetNotatedPitch(ScoreGraceNote note) =>
        new(note.Pitch.Letter, note.Pitch.Alter, note.Pitch.Octave - note.SoundingOctavesAboveNotated);
}
