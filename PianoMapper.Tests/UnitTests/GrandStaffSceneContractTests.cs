using PianoMapper.Practice;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Pins the ordinals of every enum that crosses the JS interop seam in
/// PianoMapper.Web/wwwroot/js/canvas.js. Canvas.js has no access to these C# types — it matches
/// scene fields by raw ordinal, duplicating the mapping by hand (see the "Scene contract" header
/// comment in canvas.js). If either side's ordinals change without the other, one of these tests
/// or the matching assertions in PianoMapper.Tests/JavaScript/scene-contract.test.mjs will fail.
/// </summary>
public sealed class GrandStaffSceneContractTests
{
    [Fact]
    public void PianoCanvasSceneKind_MatchesCanvasJsSceneKindConstants()
    {
        Assert.Equal(0, (int)PianoCanvasSceneKind.GrandStaff);
        Assert.Single(Enum.GetValues<PianoCanvasSceneKind>());
    }

    [Fact]
    public void GrandStaffDirectionKind_MatchesCanvasJsDirectionKindConstants()
    {
        Assert.Equal(0, (int)GrandStaffDirectionKind.Text);
        Assert.Equal(1, (int)GrandStaffDirectionKind.Expression);
        Assert.Equal(2, (int)GrandStaffDirectionKind.BoxedText);
        Assert.Equal(3, (int)GrandStaffDirectionKind.Dynamics);
        Assert.Equal(4, (int)GrandStaffDirectionKind.Pedal);
        Assert.Equal(5, (int)GrandStaffDirectionKind.Hairpin);
        Assert.Equal(6, Enum.GetValues<GrandStaffDirectionKind>().Length);
    }

    [Fact]
    public void GrandStaffTremoloSpan_MatchesCanvasJsTremoloSpans()
    {
        Assert.Equal(0, (int)GrandStaffTremoloSpan.None);
        Assert.Equal(1, (int)GrandStaffTremoloSpan.BetweenStems);
        Assert.Equal(2, (int)GrandStaffTremoloSpan.BetweenHeads);
        Assert.Equal(3, Enum.GetValues<GrandStaffTremoloSpan>().Length);
    }

    [Fact]
    public void GrandStaffLineKind_MatchesCanvasJsLineKindConstants()
    {
        Assert.Equal(0, (int)GrandStaffLineKind.Staff);
        Assert.Equal(1, (int)GrandStaffLineKind.Ledger);
        Assert.Equal(2, (int)GrandStaffLineKind.Barline);
        Assert.Equal(3, (int)GrandStaffLineKind.Cursor);
        Assert.Equal(4, (int)GrandStaffLineKind.Beat);
        Assert.Equal(5, (int)GrandStaffLineKind.Glissando);
        Assert.Equal(6, (int)GrandStaffLineKind.OctaveShift);
        Assert.Equal(7, (int)GrandStaffLineKind.Brace);
        Assert.Equal(8, (int)GrandStaffLineKind.FinalBarline);
        Assert.Equal(9, (int)GrandStaffLineKind.RepeatForward);
        Assert.Equal(10, (int)GrandStaffLineKind.RepeatBackward);
        Assert.Equal(11, (int)GrandStaffLineKind.RepeatBoth);
    }

    [Fact]
    public void GrandStaffGlyphKind_ClefMatchesCanvasJsClefGlyphKindConstant()
    {
        Assert.Equal(0, (int)GrandStaffGlyphKind.Clef);
    }

    [Fact]
    public void GrandStaffGlyphKind_AccidentalMatchesCanvasJsAccidentalGlyphKindConstant()
    {
        Assert.Equal(1, (int)GrandStaffGlyphKind.Accidental);
    }

    [Fact]
    public void GrandStaffGlyphKind_SignatureAndAccidentalMarkOrdinalsMatchCanvasJsConstants()
    {
        Assert.Equal(2, (int)GrandStaffGlyphKind.KeySignature);
        Assert.Equal(3, (int)GrandStaffGlyphKind.TimeSignature);
        Assert.Equal(8, (int)GrandStaffGlyphKind.AccidentalMark);
    }

    // scene-contract.test.mjs pins the same numbers on the outlines that canvas.js draws (wwwroot/js/grand-staff-signs.js).
    [Theory]
    [InlineData("♯", 1.376, 1.356, 0.952)]
    [InlineData("♭", 1.732, 0.632, 0.84)]
    [InlineData("♮", 1.524, 1.5, 0.66)]
    [InlineData("𝄪", 0.516, 0.488, 1.008)]
    [InlineData("𝄫", 1.732, 0.632, 1.74)]
    public void AccidentalInk_MatchesTheOutlinesThatCanvasJsDraws(string accidental, double above, double below, double width)
    {
        Assert.Equal((above, below, width), GrandStaffSceneBuilder.GetAccidentalInk(accidental));
    }

    [Theory]
    [InlineData("𝄞", 4.68, 2.76)]
    [InlineData("𝄢", 1, 2.344)]
    public void ClefInk_MatchesTheOutlinesThatCanvasJsDraws(string clef, double above, double below)
    {
        Assert.Equal((above, below), GrandStaffSceneBuilder.GetClefInk(clef));
    }

    // scene-contract.test.mjs pins the same numbers on the outlines that canvas.js draws (wwwroot/js/grand-staff-marks.js).
    [Theory]
    [InlineData("●", 0.4)]
    [InlineData("–", 0.14)]
    [InlineData(">", 0.92)]
    [InlineData("^", 1.3)]
    [InlineData("▾", 0.92)]
    [InlineData("𝄒", 1.06)]
    [InlineData("𝄓", 2.03)]
    [InlineData("tr", 1.54)]
    [InlineData("𝆗", 1.19)]
    [InlineData("𝆘", 1.19)]
    [InlineData("𝆜𝆠𝆝", 1.69)]
    [InlineData("𝆜𝆝", 1)]
    [InlineData("𝆜𝆜𝆝", 1.01)]
    [InlineData("𝄐", 1.6)]
    [InlineData("𝄑", 1.6)]
    public void MarkHeight_MatchesTheOutlinesThatCanvasJsDraws(string mark, double height)
    {
        Assert.Equal(height, GrandStaffSceneBuilder.GetMarkHeight(mark));
    }

    [Theory]
    [InlineData("𝄻", 0.25, 0.33)]
    [InlineData("𝄼", 0.26, 0.25)]
    [InlineData("𝄽", 1.55, 1.44)]
    [InlineData("𝄾", 0.86, 0.99)]
    [InlineData("𝄿", 0.86, 2.04)]
    [InlineData("𝅀", 1.87, 2.02)]
    [InlineData("𝅁", 1.86, 3.04)]
    [InlineData("𝅂", 2.87, 3.05)]
    public void RestInk_MatchesTheOutlinesThatCanvasJsDraws(string rest, double above, double below)
    {
        Assert.Equal((above, below), GrandStaffSceneBuilder.GetRestInk(rest));
    }

    [Fact]
    public void GrandStaffGlyphKind_OctaveShiftNumeralMatchesCanvasJsConstant()
    {
        Assert.Equal(9, (int)GrandStaffGlyphKind.OctaveShiftNumeral);
    }

    [Fact]
    public void GrandStaffGlyphKind_RestMatchesCanvasJsConstantAndIsAppendedLast()
    {
        Assert.Equal(10, (int)GrandStaffGlyphKind.Rest);
        Assert.Equal(11, Enum.GetValues<GrandStaffGlyphKind>().Length);
    }

    [Fact]
    public void ReviewMark_OrdinalsMatchCanvasJsReviewMarkConstantsAndAreAppendedOnly()
    {
        Assert.Equal(0, (int)ReviewMark.Clean);
        Assert.Equal(1, (int)ReviewMark.Timing);
        Assert.Equal(2, (int)ReviewMark.Pitch);
        Assert.Equal(3, (int)ReviewMark.Missed);

        // A new ReviewMark value needs a matching constant and drawing style in canvas.js.
        Assert.Equal(4, Enum.GetValues<ReviewMark>().Length);
    }

    [Fact]
    public void ReviewMarks_AreTheirOwnChannel_VerdictAndItsColorTableAreNotExtended()
    {
        // D3: review marks never reuse Verdict, so the verdictColors indexing contract keeps its exact size and the
        // scene note carries both channels side by side.
        Assert.Equal(8, Enum.GetValues<Verdict>().Length);
        var properties = typeof(GrandStaffNote).GetProperties().Select(property => property.Name).ToArray();
        Assert.Contains(nameof(GrandStaffNote.Verdict), properties);
        Assert.Contains(nameof(GrandStaffNote.ReviewMark), properties);
        Assert.Contains(nameof(GrandStaffNote.ReviewMarkGroup), properties);
    }

    [Fact]
    public void StemDirection_UpMatchesCanvasJsStemDirectionUpConstant()
    {
        Assert.Equal(0, (int)StemDirection.Up);
    }

    [Fact]
    public void Verdict_OrdinalsMatchCanvasJsVerdictColorsArrayOrder()
    {
        Assert.Equal(0, (int)Verdict.Correct);
        Assert.Equal(1, (int)Verdict.WrongPitch);
        Assert.Equal(2, (int)Verdict.Early);
        Assert.Equal(3, (int)Verdict.Late);
        Assert.Equal(4, (int)Verdict.TooShort);
        Assert.Equal(5, (int)Verdict.TooLong);
        Assert.Equal(6, (int)Verdict.Missed);
        Assert.Equal(7, (int)Verdict.Extra);

        // A new Verdict value needs a matching entry appended to canvas.js's verdictColors and verdictMarks arrays,
        // or verdictColors[note.verdict] resolves to undefined for that verdict at draw time and its head gets no mark.
        Assert.Equal(8, Enum.GetValues<Verdict>().Length);
    }
}
