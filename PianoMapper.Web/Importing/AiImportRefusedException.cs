using PianoMapper.Scores;

namespace PianoMapper.Web.Importing;

/// <summary>
/// An AI key or import the server refused, or that the app did not send, before anything was converted or saved: the
/// file is still ready to import without AI, or with AI again once the cause is fixed. The message is for the learner.
/// </summary>
internal sealed class AiImportRefusedException(ScoreImageAiRefusal refusal) : Exception(Describe(refusal))
{
    internal ScoreImageAiRefusal Refusal { get; } = refusal;

    /// <summary>Whether the learner has to enter the key again: none was given, or it was unreadable or not accepted.</summary>
    internal bool NeedsKey => Refusal is ScoreImageAiRefusal.KeyMalformed or ScoreImageAiRefusal.KeyNeeded or
        ScoreImageAiRefusal.KeyRejected;

    private static string Describe(ScoreImageAiRefusal refusal) => refusal switch
    {
        ScoreImageAiRefusal.NotSetUp => "AI review is not set up on this server.",
        ScoreImageAiRefusal.InsecureConnection => "AI review needs a secure (HTTPS) connection to the server.",
        ScoreImageAiRefusal.KeyMalformed => "That isn't an OpenRouter key. OpenRouter keys start with sk-or-v1-.",
        ScoreImageAiRefusal.KeyNeeded => "Enter your OpenRouter key to import with AI.",
        ScoreImageAiRefusal.KeyRejected => "OpenRouter did not accept your key. Enter it again.",
        ScoreImageAiRefusal.CreditUsedUp => "Your OpenRouter key has no credit left. Add credit or raise its limit at openrouter.ai.",
        ScoreImageAiRefusal.StorageUnavailable => "Remembered key storage is unavailable. Try again later.",
        _ => "OpenRouter could not be reached to check your key. Try again in a moment.",
    };
}
