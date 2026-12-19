using System.Text.Json;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>The contract examples of docs/ai-score-import-contract.md, checked against the validator directly.</summary>
public sealed class ScoreReviewResponseValidatorTests
{
    private const string PitchOperation = """
        {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
         "old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Example"}
        """;

    private const string UnsupportedChange = """
        {"target":{"partId":"P1","measureIndex":2,"noteIndex":null},"description":"A slur is not in the image."}
        """;

    [Fact]
    public void IsValid_OrnamentSetWithRepeatedMark_Rejects()
    {
        Assert.False(IsValid(Envelope("""
            {"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":[],"new":["trill-mark","trill-mark"],"explanation":"Duplicate"}
            """)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(PitchOperation)]
    [InlineData("""{"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":7,"type":"64th","dots":3},"explanation":"Most dots"}""")]
    [InlineData("""{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":5,"explanation":"Add"}""")]
    [InlineData("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],"new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"No triplet"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"after","pitch":{"step":"G","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0,"fingering":5},"explanation":"Missing note"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"before","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Missing rest"}""")]
    [InlineData("""{"kind":"delete","target":{"partId":"P1","measureIndex":2,"noteIndex":6},"old":{"pitch":{"step":"B","alter":0,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Extra chord note"}""")]
    [InlineData("""{"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"pitch":null,"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Extra rest"}""")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"step":"A","alter":0,"octave":4},"new":null,"explanation":"A rest"}""")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":{"step":"G","alter":0,"octave":4},"explanation":"A note"}""")]
    public void IsValid_ContractExample_Accepts(string operations) =>
        Assert.True(IsValid(Envelope(operations)));

    [Theory]
    [InlineData("")]
    [InlineData(UnsupportedChange)]
    [InlineData(UnsupportedChange + "," + UnsupportedChange)]
    [InlineData("""{"target":{"partId":"P1","measureIndex":0,"noteIndex":3},"description":"A rest stands for this note."}""")]
    public void IsValid_UnsupportedChanges_Accepts(string changes) =>
        Assert.True(IsValid(Envelope(PitchOperation, changes: changes)));

    [Theory]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":true,"operations":[],"unsupportedChanges":[],"summary":"Unsure"}""")]
    [InlineData("""{"version":2,"coverage":"incomplete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"Partial"}""")]
    public void IsValid_UncertaintyAndCoverage_AreValidEnvelopesThatTheCallerRefuses(string review) =>
        Assert.True(IsValid(review));

    [Theory]
    [InlineData("""{"version":1,"coverage":"complete","uncertain":false,"unsupported":false,"operations":[],"summary":"Version 1"}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"unsupported":false,"operations":[],"unsupportedChanges":[],"summary":"Old flag"}""")]
    [InlineData("""{"version":3,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"Later"}""")]
    [InlineData("""{"version":2,"coverage":"partial","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"Other"}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":"no","operations":[],"unsupportedChanges":[],"summary":"Text flag"}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":" "}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[]}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"operations":[],"summary":"No list"}""")]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"ok","extra":1}""")]
    [InlineData("""{"version":2,"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"ok"}""")]
    public void IsValid_InvalidEnvelope_Rejects(string review) => Assert.False(IsValid(review));

    [Theory]
    [InlineData("""{"target":{"partId":"P1","measureIndex":0},"description":"No note index"}""")]
    [InlineData("""{"target":{"partId":"P1","measureIndex":-1,"noteIndex":null},"description":"Negative measure"}""")]
    [InlineData("""{"target":{"partId":"","measureIndex":0,"noteIndex":null},"description":"Blank part"}""")]
    [InlineData("""{"target":{"partId":"P1","measureIndex":0,"noteIndex":null},"description":" "}""")]
    [InlineData("""{"target":{"partId":"P1","measureIndex":0,"noteIndex":null}}""")]
    [InlineData("""{"target":{"partId":"P1","measureIndex":0,"noteIndex":null},"description":"Extra","kind":"slur"}""")]
    public void IsValid_InvalidUnsupportedChange_Rejects(string change) =>
        Assert.False(IsValid(Envelope("", changes: change)));

    [Theory]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"No note index"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1,"staff":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Extra target field"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","partId":"P2","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Duplicate target field"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4,"clef":"G"},"new":{"step":"F","alter":0,"octave":4},"explanation":"Extra value field"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","step":"D","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Duplicate value field"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Extra operation field","confidence":1}""")]
    [InlineData("""{"kind":"pitch","kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Duplicate operation field"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":3,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Alter out of range"}""")]
    [InlineData("""{"kind":"pitch","target":{"partId":"P1","measureIndex":-1,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Negative index"}""")]
    [InlineData("""{"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":1,"type":"256th","dots":0},"explanation":"Unread type"}""")]
    [InlineData("""{"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":4,"type":"quarter","dots":4},"explanation":"Too many dots"}""")]
    [InlineData("""{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":6,"explanation":"No sixth finger"}""")]
    [InlineData("""{"kind":"tie","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Unknown kind"}""")]
    [InlineData("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":[],"new":[],"explanation":"No members"}""")]
    [InlineData("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":3,"type":"quarter","dots":0},"explanation":"Not arrays"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"instead","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Unknown position"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"after","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":3},"explanation":"Fingered rest"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"pitch":null,"duration":2,"type":"quarter","dots":0},"new":{"position":"after","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Old value"}""")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"after","pitch":null,"duration":2,"type":"quarter","dots":0},"explanation":"No fingering field"}""")]
    [InlineData("""{"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"pitch":null,"duration":2,"type":"quarter","dots":0},"new":{"pitch":null,"duration":2,"type":"quarter","dots":0},"explanation":"New value"}""")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":null,"explanation":"Rest to rest"}""")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"step":"A","alter":0,"octave":4},"new":{"step":"G","alter":0,"octave":4},"explanation":"Note to note"}""")]
    public void IsValid_InvalidOperation_Rejects(string operation) => Assert.False(IsValid(Envelope(operation)));

    [Fact]
    public void IsValid_TwoChangesOfTheSameKindOnOneTarget_Rejects() =>
        Assert.False(IsValid(Envelope(PitchOperation + "," + PitchOperation)));

    [Fact]
    public void IsValid_TwoInsertionsAtOneAnchor_Accepts()
    {
        const string insertion = """
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,
             "new":{"position":"after","pitch":null,"duration":1,"type":"eighth","dots":0,"fingering":null},"explanation":"Rest"}
            """;

        Assert.True(IsValid(Envelope(insertion + "," + insertion)));
    }

    [Fact]
    public void IsValid_ResponseEndingAfterTheOperationsArrayOpens_IsNotJson() =>
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(
            """{"version":2,"coverage":"complete","uncertain":false,"operations": ["""));

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumSummaryLength, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumSummaryLength + 1, false)]
    public void IsValid_SummaryLength_IsBounded(int length, bool expected) =>
        Assert.Equal(expected, IsValid(Envelope("", summary: new string('s', length))));

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumExplanationLength, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumExplanationLength + 1, false)]
    public void IsValid_ExplanationLength_IsBounded(int length, bool expected) =>
        Assert.Equal(expected, IsValid(Envelope(PitchOperation.Replace("\"Example\"", $"\"{new string('e', length)}\"", StringComparison.Ordinal))));

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumDescriptionLength, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumDescriptionLength + 1, false)]
    public void IsValid_DescriptionLength_IsBounded(int length, bool expected) =>
        Assert.Equal(expected, IsValid(Envelope("", changes: UnsupportedChange.Replace(
            "\"A slur is not in the image.\"", $"\"{new string('d', length)}\"", StringComparison.Ordinal))));

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumOperations, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumOperations + 1, false)]
    public void IsValid_OperationCount_IsBounded(int count, bool expected)
    {
        var operations = Enumerable.Range(0, count).Select(index =>
            $$"""{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":{{index}}},"old":null,"new":1,"explanation":"Add"}""");

        Assert.Equal(expected, IsValid(Envelope(string.Join(",", operations))));
    }

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumUnsupportedChanges, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumUnsupportedChanges + 1, false)]
    public void IsValid_UnsupportedChangeCount_IsBounded(int count, bool expected) =>
        Assert.Equal(expected, IsValid(Envelope("", changes: string.Join(",", Enumerable.Repeat(UnsupportedChange, count)))));

    [Theory]
    [InlineData(ScoreReviewResponseValidator.MaximumTupletNotes, true)]
    [InlineData(ScoreReviewResponseValidator.MaximumTupletNotes + 1, false)]
    public void IsValid_TupletMemberCount_IsBounded(int count, bool expected)
    {
        string members = string.Join(",", Enumerable.Repeat("""{"duration":2,"type":"eighth","dots":0}""", count));
        string operation = $$"""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{{members}}],"new":[{{members.Replace("2", "3", StringComparison.Ordinal)}}],"explanation":"Members"}
            """;

        Assert.Equal(expected, IsValid(Envelope(operation)));
    }

    private static string Envelope(string operations, string summary = "Example review", string changes = "") => $$"""
        {"version":2,"coverage":"complete","uncertain":false,
         "operations":[{{operations}}],"unsupportedChanges":[{{changes}}],"summary":"{{summary}}"}
        """;

    private static bool IsValid(string review)
    {
        using var document = JsonDocument.Parse(review);
        return ScoreReviewResponseValidator.IsValid(document.RootElement);
    }
}
