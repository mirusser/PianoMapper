using System.Text.Json;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreReviewSummaryTests
{
    [Fact]
    public void Create_Operations_DescribesTheActualTargetsAndValues()
    {
        using var document = JsonDocument.Parse("""
            [{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":1,"new":3,"explanation":"Finger"},
             {"kind":"pitch","target":{"partId":"P1","measureIndex":2,"noteIndex":4},"old":{"step":"C","alter":0,"octave":3},"new":{"step":"D","alter":0,"octave":3},"explanation":"Pitch"}]
            """);

        string summary = ScoreReviewSummary.Create(document.RootElement);

        Assert.Contains("measure 1, event 2", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("fingering 1 → 3", summary, StringComparison.Ordinal);
        Assert.Contains("measure 3, event 5", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pitch C3 → D3", summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],"new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"Tuplet"}""",
        "Part P1, measure 1, event 3: removed a tuplet of 2 notes.")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":null,"new":{"position":"after","pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0,"fingering":1},"explanation":"Note"}""",
        "Part P1, measure 1, after event 6: inserted G2 half (duration 6), fingering 1.")]
    [InlineData("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":{"position":"before","pitch":null,"duration":3,"type":"quarter","dots":1,"fingering":null},"explanation":"Rest"}""",
        "Part P1, measure 1, before event 1: inserted rest quarter. (duration 3).")]
    [InlineData("""{"kind":"delete","target":{"partId":"P1","measureIndex":2,"noteIndex":6},"old":{"pitch":{"step":"B","alter":-1,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Note"}""",
        "Part P1, measure 3, event 7: deleted Bb3 half (duration 6).")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"step":"G","alter":0,"octave":4},"new":null,"explanation":"Rest"}""",
        "Part P1, measure 1, event 4: G4 → rest.")]
    [InlineData("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":{"step":"G","alter":1,"octave":4},"explanation":"Note"}""",
        "Part P1, measure 1, event 5: rest → G#4.")]
    [InlineData("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"slur","end":{"measureIndex":1,"noteIndex":5}},"new":null,"explanation":"Slur"}""",
        "Part P1, measure 1, event 4: removed a slur to measure 2, event 6.")]
    [InlineData("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":2,"noteIndex":5},"old":{"mark":"strong-accent","end":null},"new":null,"explanation":"Accent"}""",
        "Part P1, measure 3, event 6: removed a strong-accent.")]
    [InlineData("""{"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":[{"noteIndex":8,"pitch":{"step":"C","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0},{"noteIndex":9,"pitch":null,"duration":6,"type":"quarter","dots":0}],"new":[{"duration":6,"type":"quarter","dots":0},{"duration":3,"type":"eighth","dots":0}],"explanation":"Voice"}""",
        "Part P1, measure 1, event 9: regrouped C3 quarter (duration 6), rest eighth (duration 3) into one voice.")]
    [InlineData("""{"kind":"openingTempo","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":80,"explanation":"Tempo"}""",
        "Part P1, measure 1, event 1: added quarter-note tempo 80.")]
    [InlineData("""{"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":2,"explanation":"Pedal"}""",
        "Part P1, measure 1, event 1: added an opening pedal mark on staff 2.")]
    [InlineData("""{"kind":"ending","target":{"partId":"P1","measureIndex":14,"noteIndex":0},"old":{"number":1,"endMeasureIndex":15},"new":2,"explanation":"Ending"}""",
        "Part P1, measure 15, event 1: changed ending 1 to 2.")]
    public void Create_NewOperationKind_DescribesTheChange(string operation, string expected)
    {
        using var document = JsonDocument.Parse($"[{operation}]");

        Assert.Equal(expected, ScoreReviewSummary.Create(document.RootElement));
    }

    [Fact]
    public void Create_ManyOperations_BoundsSummaryAndReportsOmittedCount()
    {
        var operations = Enumerable.Range(0, 128).Select(index => new
        {
            kind = "fingering", target = new { partId = "P1", measureIndex = index, noteIndex = 1 },
            old = 1, @new = 2, explanation = "Finger",
        });
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(operations));

        string summary = ScoreReviewSummary.Create(document.RootElement);

        Assert.True(summary.Length <= 512);
        Assert.Contains("more", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ManualFixes_UnsupportedChanges_NameTheirPlaceAndKeepTheDescription()
    {
        using var document = JsonDocument.Parse("""
            [{"target":{"partId":"P1","measureIndex":2,"noteIndex":5},"description":"Remove the staccato."},
             {"target":{"partId":"P1","measureIndex":6,"noteIndex":null},"description":"Remove the slurs."}]
            """);

        IReadOnlyList<string> fixes = ScoreReviewSummary.ManualFixes(document.RootElement);

        Assert.Equal(["Part P1, measure 3, event 6: Remove the staccato.", "Part P1, measure 7: Remove the slurs."], fixes);
    }

    [Fact]
    public void ManualFixes_LongestAllowedValues_StayWithinTheStoredBound()
    {
        var changes = Enumerable.Range(0, ScoreReviewResponseValidator.MaximumUnsupportedChanges).Select(index => new
        {
            target = new { partId = new string('p', ScoreReviewResponseValidator.MaximumPartIdLength), measureIndex = int.MaxValue - 1, noteIndex = int.MaxValue - 1 },
            description = new string('d', ScoreReviewResponseValidator.MaximumDescriptionLength),
        });
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(changes));

        IReadOnlyList<string> fixes = ScoreReviewSummary.ManualFixes(document.RootElement);

        Assert.Equal(ScoreReviewResponseValidator.MaximumUnsupportedChanges, fixes.Count);
        Assert.All(fixes, fix => Assert.True(fix.Length <= ScoreReviewSummary.MaximumManualFixLength));
    }
}
