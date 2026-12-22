namespace PianoMapper.Server.Omr;

/// <summary>What OpenRouter said about a learner's key.</summary>
internal enum OpenRouterKeyStatus
{
    Accepted,
    Rejected,

    /// <summary>The key works, but nothing is left of its credit limit or the account's credit.</summary>
    CreditUsedUp,

    /// <summary>OpenRouter did not answer, or answered something that confirms nothing.</summary>
    Unreachable,
}
