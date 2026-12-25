namespace PianoMapper.Music;

/// <summary>
/// The scales of the guided scale exercises: all 12 major, natural, harmonic and melodic minor keys, each type in
/// circle-of-fifths order from the key without sharps or flats. They are fixed music theory, so they live in code and are
/// composed on demand (<see cref="ScaleExerciseComposer"/>) instead of being stored with the learner's saved scores.
/// <para>Sources, checked 2026-12-14:</para>
/// <list type="bullet">
/// <item>The keys and their spelling (F♯ and D♭ major; G♯, E♭ and B♭ minor): ABRSM Piano Practical Grades syllabus
/// 2025 and 2026, whose scale requirements cover exactly these 12 major and 12 minor keys.</item>
/// <item>The step patterns and the order of sharps and flats: Open Music Theory, 2nd edition, chapters 1.12 and 1.13.</item>
/// <item>The fingerings of the major and harmonic minor scales: the Utah Valley University group piano proficiency packets
/// and the Arkansas Tech University piano proficiency packet, which agree on every one of them. Those charts run two
/// octaves; one octave here is their first seven notes and their last one, and two octaves repeat those seven, as the
/// charts do.</item>
/// <item>The natural minor scales take the harmonic minor fingering, since only the seventh note differs. The exception is
/// the left hand of G♯, whose seventh becomes a black key the thumb should not land on; its fingering is from
/// Robert T. Kelley's scale fingering chart.</item>
/// <item>The melodic minor scales, added 2026-12-25: notes from Hutchinson, "Music Theory for the 21st-Century Classroom",
/// p. 11 and 13; fingering up from Kelley's chart, checked against the piano fingering chart of the University of Miami, which
/// names the key the fourth finger plays in each direction.</item>
/// </list>
/// </summary>
public static class ScaleCatalog
{
    private const string WhiteKeyRightHand = "12312345";
    private const string WhiteKeyLeftHand = "54321321";

    public static IReadOnlyList<Scale> Scales { get; } =
    [
        new(ScaleType.Major, NoteLetter.C, 0, 0, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.Major, NoteLetter.G, 0, 1, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.Major, NoteLetter.D, 0, 2, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.Major, NoteLetter.A, 0, 3, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.Major, NoteLetter.E, 0, 4, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.Major, NoteLetter.B, 0, 5, WhiteKeyRightHand, "43214321"),
        new(ScaleType.Major, NoteLetter.F, 1, 6, "23412312", "43213214"),
        new(ScaleType.Major, NoteLetter.D, -1, -5, "23123412", "32143213"),
        new(ScaleType.Major, NoteLetter.A, -1, -4, "34123123", "32143213"),
        new(ScaleType.Major, NoteLetter.E, -1, -3, "31234123", "32143213"),
        new(ScaleType.Major, NoteLetter.B, -1, -2, "41231234", "32143213"),
        new(ScaleType.Major, NoteLetter.F, 0, -1, "12341234", WhiteKeyLeftHand),

        new(ScaleType.NaturalMinor, NoteLetter.A, 0, 0, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.NaturalMinor, NoteLetter.E, 0, 1, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.NaturalMinor, NoteLetter.B, 0, 2, WhiteKeyRightHand, "43214321"),
        new(ScaleType.NaturalMinor, NoteLetter.F, 1, 3, "34123123", "43213214"),
        new(ScaleType.NaturalMinor, NoteLetter.C, 1, 4, "34123123", "32143213"),
        new(ScaleType.NaturalMinor, NoteLetter.G, 1, 5, "34123123", "32132143"),
        new(ScaleType.NaturalMinor, NoteLetter.E, -1, -6, "31234123", "21432132"),
        new(ScaleType.NaturalMinor, NoteLetter.B, -1, -5, "41231234", "21321432"),
        new(ScaleType.NaturalMinor, NoteLetter.F, 0, -4, "12341234", WhiteKeyLeftHand),
        new(ScaleType.NaturalMinor, NoteLetter.C, 0, -3, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.NaturalMinor, NoteLetter.G, 0, -2, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.NaturalMinor, NoteLetter.D, 0, -1, WhiteKeyRightHand, WhiteKeyLeftHand),

        new(ScaleType.HarmonicMinor, NoteLetter.A, 0, 0, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.HarmonicMinor, NoteLetter.E, 0, 1, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.HarmonicMinor, NoteLetter.B, 0, 2, WhiteKeyRightHand, "43214321"),
        new(ScaleType.HarmonicMinor, NoteLetter.F, 1, 3, "34123123", "43213214"),
        new(ScaleType.HarmonicMinor, NoteLetter.C, 1, 4, "34123123", "32143213"),
        new(ScaleType.HarmonicMinor, NoteLetter.G, 1, 5, "34123123", "32143213"),
        new(ScaleType.HarmonicMinor, NoteLetter.E, -1, -6, "31234123", "21432132"),
        new(ScaleType.HarmonicMinor, NoteLetter.B, -1, -5, "41231234", "21321432"),
        new(ScaleType.HarmonicMinor, NoteLetter.F, 0, -4, "12341234", WhiteKeyLeftHand),
        new(ScaleType.HarmonicMinor, NoteLetter.C, 0, -3, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.HarmonicMinor, NoteLetter.G, 0, -2, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.HarmonicMinor, NoteLetter.D, 0, -1, WhiteKeyRightHand, WhiteKeyLeftHand),

        new(ScaleType.MelodicMinor, NoteLetter.A, 0, 0, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.MelodicMinor, NoteLetter.E, 0, 1, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.MelodicMinor, NoteLetter.B, 0, 2, WhiteKeyRightHand, "43214321"),
        new(ScaleType.MelodicMinor, NoteLetter.F, 1, 3, "23123412", "43213214"),
        new(ScaleType.MelodicMinor, NoteLetter.C, 1, 4, "23123412", "32143213"),
        new(ScaleType.MelodicMinor, NoteLetter.G, 1, 5, "34123123", "32143213"),
        new(ScaleType.MelodicMinor, NoteLetter.E, -1, -6, "31234123", "21432132"),
        new(ScaleType.MelodicMinor, NoteLetter.B, -1, -5, "41231234", "21321432"),
        new(ScaleType.MelodicMinor, NoteLetter.F, 0, -4, "12341234", WhiteKeyLeftHand),
        new(ScaleType.MelodicMinor, NoteLetter.C, 0, -3, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.MelodicMinor, NoteLetter.G, 0, -2, WhiteKeyRightHand, WhiteKeyLeftHand),
        new(ScaleType.MelodicMinor, NoteLetter.D, 0, -1, WhiteKeyRightHand, WhiteKeyLeftHand),
    ];

    private static readonly Dictionary<string, Scale> ScalesById = Scales.ToDictionary(scale => scale.Id);

    /// <summary>The scale with this <see cref="Scale.Id"/>, or null when there is none.</summary>
    public static Scale? Find(string id) => ScalesById.GetValueOrDefault(id);

    /// <summary>
    /// The scale of <paramref name="type"/> written with the key signature of <paramref name="scale"/>: its relative
    /// major or minor, or between two minors the same tonic. Six sharps and six flats sound the same, and the catalog
    /// writes F♯ major and E♭ minor, so each of those two gets the other.
    /// </summary>
    public static Scale GetSameKeySignature(Scale scale, ScaleType type)
    {
        ArgumentNullException.ThrowIfNull(scale);
        int enharmonicFifths = scale.KeyFifths > 0 ? scale.KeyFifths - 12 : scale.KeyFifths + 12;
        Scale[] sameType = Scales.Where(candidate => candidate.Type == type).ToArray();
        return sameType.FirstOrDefault(candidate => candidate.KeyFifths == scale.KeyFifths)
            ?? sameType.First(candidate => candidate.KeyFifths == enharmonicFifths);
    }

    /// <summary>
    /// The scale whose notes and fingers the way down takes: the natural minor for a melodic minor, itself for the others.
    /// </summary>
    public static Scale GetWayDown(Scale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return scale.Type == ScaleType.MelodicMinor ? GetSameKeySignature(scale, ScaleType.NaturalMinor) : scale;
    }

    /// <summary>The next key of the same type; the last one is followed by the first.</summary>
    public static Scale GetNext(Scale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        Scale[] sameType = Scales.Where(candidate => candidate.Type == scale.Type).ToArray();
        return sameType[(Array.IndexOf(sameType, scale) + 1) % sameType.Length];
    }
}
