using PianoMapper.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiImportRefusedExceptionTests
{
    [Fact]
    public void Message_EveryRefusal_HasItsOwnLine()
    {
        string[] messages = Enum.GetValues<ScoreImageAiRefusal>().Select(refusal => new AiImportRefusedException(refusal).Message).ToArray();

        Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message)));
        Assert.Equal(messages.Length, messages.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(ScoreImageAiRefusal.KeyMalformed, true)]
    [InlineData(ScoreImageAiRefusal.KeyNeeded, true)]
    [InlineData(ScoreImageAiRefusal.KeyRejected, true)]
    [InlineData(ScoreImageAiRefusal.CreditUsedUp, false)]
    [InlineData(ScoreImageAiRefusal.NotSetUp, false)]
    [InlineData(ScoreImageAiRefusal.InsecureConnection, false)]
    [InlineData(ScoreImageAiRefusal.ProviderUnreachable, false)]
    public void NeedsKey_Refusal_IsTrueOnlyWhenTheKeyItselfMustBeEnteredAgain(ScoreImageAiRefusal refusal, bool expected) =>
        Assert.Equal(expected, new AiImportRefusedException(refusal).NeedsKey);
}
