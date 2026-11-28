namespace PianoMapper.Tests.IntegrationTests;

public sealed class LiveAiFactAttribute : FactAttribute
{
    public LiveAiFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PIANOMAPPER_LIVE_AI_EVALUATION") != "1")
        {
            Skip = "Live AI evaluation requires explicit opt-in and incurs provider charges.";
        }
    }
}
