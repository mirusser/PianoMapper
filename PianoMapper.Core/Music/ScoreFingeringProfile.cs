namespace PianoMapper.Music;

/// <summary>Independent right- and left-hand reach profiles used by fingering generation.</summary>
public sealed class ScoreFingeringProfile
{
    // Relative upper spans from Parncutt et al. (1997), Table 1, normalized to the 1–5 pair.
    // These are estimates for the learner's hand, in the generator's white-key distance units.
    private const double ReferenceComfortableSpan = 13;
    private const double ReferenceMaximumSpan = 15;
    private static readonly (int First, int Second, double Comfortable, double Maximum)[] PairSpans =
    [
        (1, 2, 8, 10), (1, 3, 10, 12), (1, 4, 12, 14),
        (2, 3, 3, 5), (2, 4, 5, 7), (2, 5, 8, 10),
        (3, 4, 2, 4), (3, 5, 5, 7), (4, 5, 3, 5),
    ];

    public ScoreFingeringProfile(FingeringHandProfile rightHand, FingeringHandProfile leftHand)
    {
        ArgumentNullException.ThrowIfNull(rightHand);
        ArgumentNullException.ThrowIfNull(leftHand);
        RightHand = rightHand;
        LeftHand = leftHand;
    }

    /// <summary>
    /// The generic thumb-to-little-finger reach of <see cref="Default"/>: comfortable up to 6.5 and at most 9
    /// white-key centre spacings (a tenth, C4 to E5; C4 to D5 is 8). The maximum was chosen so that the W3C
    /// <c>accidentals</c> sample's four-note G3 to B4 chord generates. It is not a personal measurement.
    /// </summary>
    public static FingeringReach DefaultThumbToLittleFingerReach { get; } = new(6.5, 9);

    /// <summary>Generic, unmeasured defaults for both hands.</summary>
    public static ScoreFingeringProfile Default { get; } = new(
        CreateHandWithThumbToLittleFingerReach(DefaultThumbToLittleFingerReach),
        CreateHandWithThumbToLittleFingerReach(DefaultThumbToLittleFingerReach));

    public FingeringHandProfile RightHand { get; }

    public FingeringHandProfile LeftHand { get; }

    /// <summary>
    /// Estimates pair-specific spans from each hand's measured thumb-to-little-finger reach.
    /// </summary>
    public static ScoreFingeringProfile CreateWithThumbToLittleFingerReach(
        FingeringReach rightHandReach,
        FingeringReach leftHandReach)
    {
        ArgumentNullException.ThrowIfNull(rightHandReach);
        ArgumentNullException.ThrowIfNull(leftHandReach);
        return new ScoreFingeringProfile(
            CreateHandWithThumbToLittleFingerReach(rightHandReach),
            CreateHandWithThumbToLittleFingerReach(leftHandReach));
    }

    public FingeringHandProfile GetHand(Staff hand) => hand switch
    {
        Staff.Treble => RightHand,
        Staff.Bass => LeftHand,
        _ => throw new ArgumentOutOfRangeException(nameof(hand)),
    };

    private static FingeringHandProfile CreateHandWithThumbToLittleFingerReach(FingeringReach thumbToLittleFingerReach) =>
        new(
            thumbToLittleFingerReach,
            PairSpans.Select(pair => new FingeringFingerPairLimit(pair.First, pair.Second,
                new FingeringReach(
                    thumbToLittleFingerReach.ComfortableWhiteKeySpan * pair.Comfortable / ReferenceComfortableSpan,
                    thumbToLittleFingerReach.MaximumWhiteKeySpan * pair.Maximum / ReferenceMaximumSpan))));
}
