namespace PianoMapper.Practice;

/// <summary>How many of a run's notes were right on one of the things it graded, e.g. 7 of 8 on time.</summary>
public readonly record struct SessionScore(int Correct, int Total)
{
    public double Percent => 100.0 * Correct / Total;
}
