using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreJumpInstructionTests
{
    [Theory]
    [InlineData("D.C.", ScoreJumpKind.DaCapo, null)]
    [InlineData("D. C.", ScoreJumpKind.DaCapo, null)]
    [InlineData("DC", ScoreJumpKind.DaCapo, null)]
    [InlineData("Da Capo", ScoreJumpKind.DaCapo, null)]
    [InlineData("D.C. al Fine", ScoreJumpKind.DaCapo, ScoreJumpKind.Fine)]
    [InlineData("D.C.al Fine", ScoreJumpKind.DaCapo, ScoreJumpKind.Fine)]
    [InlineData("da capo al fine", ScoreJumpKind.DaCapo, ScoreJumpKind.Fine)]
    [InlineData("D.C. al Coda", ScoreJumpKind.DaCapo, ScoreJumpKind.ToCoda)]
    [InlineData("D.C. al 𝄌", ScoreJumpKind.DaCapo, ScoreJumpKind.ToCoda)]
    [InlineData("D.S.", ScoreJumpKind.DalSegno, null)]
    [InlineData("Dal Segno", ScoreJumpKind.DalSegno, null)]
    [InlineData("Dal 𝄋 al Fine", ScoreJumpKind.DalSegno, ScoreJumpKind.Fine)]
    [InlineData("D.S. 𝄋 al Coda 𝄌", ScoreJumpKind.DalSegno, ScoreJumpKind.ToCoda)]
    [InlineData("D.S. AL CODA", ScoreJumpKind.DalSegno, ScoreJumpKind.ToCoda)]
    [InlineData("To Coda", ScoreJumpKind.ToCoda, null)]
    [InlineData("to coda 𝄌", ScoreJumpKind.ToCoda, null)]
    [InlineData("To 𝄌", ScoreJumpKind.ToCoda, null)]
    [InlineData("Fine", ScoreJumpKind.Fine, null)]
    [InlineData("FINE.", ScoreJumpKind.Fine, null)]
    [InlineData("𝄋", ScoreJumpKind.Segno, null)]
    [InlineData("𝄌", ScoreJumpKind.Coda, null)]
    [InlineData("𝄌 Coda", ScoreJumpKind.Coda, null)]
    [InlineData("CODA", ScoreJumpKind.Coda, null)]
    public void Read_JumpWords_SaysWhereToGoAndWhereToStop(string text, ScoreJumpKind kind, ScoreJumpKind? destination) =>
        Assert.Equal(new ScoreJumpInstruction(kind, destination), ScoreJumpInstruction.Read(text));

    [Theory]
    [InlineData("D.C. al Fine con repetizione", true)]
    [InlineData("D.C. al Fine, con rep.", true)]
    [InlineData("D.C. al Fine (with repeats)", true)]
    [InlineData("D.C. al Fine senza repetizione", false)]
    [InlineData("D.C. al Fine senza rep.", false)]
    [InlineData("D.C. al Fine without repeats", false)]
    [InlineData("D.C. al Fine (no repeats)", false)]
    public void Read_WordsAboutTheRepeats_SaysWhetherTheyAreTakenAgain(string text, bool takesRepeats) =>
        Assert.Equal(
            new ScoreJumpInstruction(ScoreJumpKind.DaCapo, ScoreJumpKind.Fine, takesRepeats),
            ScoreJumpInstruction.Read(text));

    // A wrong order is worse than none, so nothing is guessed from a longer sentence.
    [Theory]
    [InlineData("")]
    [InlineData("Allegro")]
    [InlineData("tacet on D.C.")]
    [InlineData("D.C. al Fine and then the trio")]
    [InlineData("al Fine")]
    [InlineData("al Coda")]
    [InlineData("Finely")]
    [InlineData("Codetta")]
    [InlineData("Dolce")]
    [InlineData("D")]
    public void Read_OtherWords_SaysNothing(string text) => Assert.Null(ScoreJumpInstruction.Read(text));
}
