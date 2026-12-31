namespace Pianoer.Rendering;

/// <summary>
/// Pure time -> screen-space math for the piano-roll, kept free of any GL
/// dependency so it can be unit tested without a live rendering context.
/// </summary>
public static class PianoRollLayout
{
    public const double RollingWindowSeconds = 8.0;

    // Piano-roll occupies the upper region of the window, leaving the lower region free
    // for the oscilloscope/spectrum bands so the three never visually collide.
    public const float BandY0 = -0.30f;
    public const float BandY1 = 0.95f;

    public static float MapTimeToX(double time, double now)
    {
        double windowStart = now - RollingWindowSeconds;
        double t = (time - windowStart) / RollingWindowSeconds; // 0..1 across the window
        return (float)Math.Clamp(t * 2.0 - 1.0, -1.0, 1.0); // -1..1
    }
}
