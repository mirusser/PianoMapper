namespace PianoMapper.Music;

/// <summary>One scale of <see cref="ScaleCatalog"/>: its key and the conventional fingering of one octave.</summary>
/// <param name="TonicAlter">-1 for a flat tonic, 1 for a sharp one, 0 for a white key.</param>
/// <param name="KeyFifths">The key signature: sharps positive, flats negative.</param>
/// <param name="RightHandFingering">
/// One digit per note from the tonic up to the tonic above. The way down mirrors it, except in a melodic minor, which comes
/// down as the natural minor (<see cref="ScaleCatalog.GetWayDown"/>).
/// </param>
/// <param name="LeftHandFingering">The same for the left hand, also from the lowest note up.</param>
public sealed record Scale(
    ScaleType Type,
    NoteLetter TonicLetter,
    int TonicAlter,
    int KeyFifths,
    string RightHandFingering,
    string LeftHandFingering)
{
    /// <summary>
    /// The identity stored with a finished exercise, e.g. "FSharpHarmonicMinorScale". Persisted in the practice history, so
    /// it must not change.
    /// </summary>
    public string Id => $"{TonicLetter}{TonicAlter switch { > 0 => "Sharp", < 0 => "Flat", _ => string.Empty }}{Type}Scale";

    /// <summary>The tonic as the learner reads it, e.g. "F♯".</summary>
    public string TonicName => $"{TonicLetter}{TonicAlter switch { > 0 => "♯", < 0 => "♭", _ => string.Empty }}";

    /// <summary>The learner-facing name, e.g. "F♯ harmonic minor".</summary>
    public string Name
    {
        get
        {
            string type = Type switch
            {
                ScaleType.Major => "major",
                ScaleType.NaturalMinor => "natural minor",
                ScaleType.HarmonicMinor => "harmonic minor",
                ScaleType.MelodicMinor => "melodic minor",
                _ => throw new InvalidOperationException($"Unsupported scale type: {Type}."),
            };
            return $"{TonicName} {type}";
        }
    }
}
