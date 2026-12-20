using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>The treble notes below stand on the middle line, a B4, unless a test says otherwise.</summary>
public sealed class AudiverisPageRepairTests
{
    private const string Tie = "<notations><tied type=\"start\"/></notations>";

    [Fact]
    public void Apply_PdfPrintsOtherPitches_CorrectsThemWithoutListingTheBar()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddQuarters(1, staff: 1, 0, 1).AddMisreadNote(1, staff: 1, 2, position: 6, steps: 2).AddQuarters(1, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan: false);

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 D5 1/4"], GetTreble(score, 1));
        Assert.Empty(findings.Suspect);
    }

    // On a scan, the place of a note is no more certain than what Audiveris read there.
    [Fact]
    public void Apply_Scan_KeepsThePitches()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 1).AddMisreadNote(0, staff: 1, 2, position: 6, steps: 2).AddQuarters(0, staff: 2, 0, 1, 2);

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 F5 1/4"], GetTreble(Apply(page, isScan: true).Score, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_MissedChordWhereItsStaffIsSilent_IsPutBack(bool isScan)
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddQuarters(1, staff: 1, 0, 2).AddMissedNote(1, staff: 1, 1, position: 2).AddMissedNote(1, staff: 1, 1, position: 6)
            .AddQuarters(1, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan);

        Assert.Equal(["0 B4 1/4", "1 G4 1/4", "1 D5 1/4", "2 B4 1/4"], GetTreble(score, 1));
        Assert.Equal([1], findings.Completed);
        Assert.Empty(findings.Incomplete);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_MissedNoteWhereItsStaffIsNotSilent_OnlyMarksTheBar(bool isScan)
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0, 1).AddMissedNote(1, staff: 1, 1.5, position: 4);

        var (score, findings) = Apply(page, isScan);

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 B4 1/4"], GetTreble(score, 1));
        Assert.Equal([1], findings.Incomplete);
    }

    // Without a meter to count on, nothing tells how long a silence is.
    [Fact]
    public void Apply_RhythmMustStay_OnlyMarksTheBarWithAMissedNote()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 2).AddMissedNote(0, staff: 1, 1, position: 4).AddQuarters(0, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan: true, canChangeRhythm: false);

        Assert.Equal(["0 B4 1/4", "2 B4 1/4"], GetTreble(score, 0));
        Assert.Equal([0], findings.Incomplete);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_ChordThatAudiverisLeftOut_IsTimedByTheRhythmSearch(bool isScan)
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddChord(1, staff: 1, 0, "quarter", 4).AddDroppedChord(1, staff: 1, 1, "quarter", 2, 6).AddChord(1, staff: 1, 2, "quarter", 4)
            .AddQuarters(1, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan);

        Assert.Equal(["0 B4 1/4", "1 G4 1/4", "1 D5 1/4", "2 B4 1/4"], GetTreble(score, 1));
        Assert.Equal([1], findings.Completed);
    }

    // The flags in the project tell how long such a chord is.
    [Fact]
    public void Apply_EighthsThatAudiverisLeftOut_KeepTheirValue()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddChord(1, staff: 1, 0, "quarter", 4).AddDroppedChord(1, staff: 1, 1, "eighth", 2).AddDroppedChord(1, staff: 1, 1.5, "eighth", 6)
            .AddChord(1, staff: 1, 2, "quarter", 4).AddQuarters(1, staff: 2, 0, 1, 2);

        Assert.Equal(["0 B4 1/4", "1 G4 1/8", "1.5 D5 1/8", "2 B4 1/4"], GetTreble(Apply(page, isScan: true).Score, 1));
    }

    [Fact]
    public void Apply_NoRhythmFitsTheChordThatWasLeftOut_OnlyMarksTheBar()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0, 1).AddDroppedChord(1, staff: 1, 2.5, "half", 6);

        var (score, findings) = Apply(page, isScan: true);

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 B4 1/4"], GetTreble(score, 1));
        Assert.Equal([1], findings.Incomplete);
    }

    // The invented note is why the bar does not add up, and why Audiveris left the last one out.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_InventedNote_IsTakenOut(bool isScan)
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddChord(1, staff: 1, 0, "quarter", 4).AddInventedNote(1, staff: 1, 0.5, position: 12).AddChord(1, staff: 1, 1, "quarter", 4)
            .AddDroppedChord(1, staff: 1, 2, "quarter", 4).AddQuarters(1, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan);

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 B4 1/4"], GetTreble(score, 1));
        Assert.Equal([1], findings.Completed);
    }

    // Taking the note out would leave the other end of the tie alone.
    [Fact]
    public void Apply_InventedNoteWithATie_StaysAndMarksTheBar()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0).AddInventedNote(0, staff: 1, 1, position: 12, notations: Tie).AddQuarters(0, staff: 1, 2)
            .AddQuarters(0, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan: true);

        Assert.Equal(3, GetTreble(score, 0).Length);
        Assert.Equal([0], findings.Doubtful);
    }

    [Fact]
    public void Apply_UnreadAccidentalOnAScan_MarksTheBar()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0, 1).AddSharp(1, staff: 1, 1, position: 4, isRecognized: false);

        Assert.Equal([1], Apply(page, isScan: true).Findings.Doubtful);
    }

    [Fact]
    public void Apply_UnnamedCharacterBeforeANote_KeepsItsPitchAndMarksTheBar()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 1).AddSharp(0, staff: 1, 2, position: 6, isRecognized: false)
            .AddMisreadNote(0, staff: 1, 2, position: 6, steps: 2).AddQuarters(0, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page, isScan: false);

        Assert.Equal("2 F5 1/4", GetTreble(score, 0)[2]);
        Assert.Equal([0], findings.Doubtful);
    }

    // Audiveris numbers the bars of its score and of its project itself, so they can only be matched by their order.
    [Fact]
    public void Apply_PageHasAnotherNumberOfBars_FindsNothing()
    {
        RecognizedPage page = new RecognizedPage(bars: 1).AddGoodBars(0).AddMissedNote(0, staff: 1, 1.5, position: 4);
        AudiverisReading reading = page.CreateReading(isScan: true) with
        {
            CompressedMusicXml = new RecognizedPage(bars: 2).AddGoodBars(0, 1).CreateMusicXml(),
        };

        var (_, findings) = Apply(reading);

        Assert.Empty(findings.Staves);
        Assert.Empty(findings.Suspect);
    }

    [Fact]
    public void Apply_SeveralPages_ComparesEachBarWithItsOwn()
    {
        RecognizedPage first = new RecognizedPage(bars: 2).AddGoodBars(0, 1);
        RecognizedPage second = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 2).AddMissedNote(0, staff: 1, 1, position: 2).AddQuarters(0, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(RecognizedPage.CreateScan(first, second));

        Assert.Equal(["0 B4 1/4", "1 G4 1/4", "2 B4 1/4"], GetTreble(score, 2));
        Assert.Equal([2], findings.Suspect);
        Assert.Equal([0, 1, 2], findings.Staves.Keys);
    }

    [Fact]
    public void Apply_PageMissingFromTheScore_FindsNothing()
    {
        RecognizedPage page = new RecognizedPage(bars: 1).AddGoodBars(0).AddMissedNote(0, staff: 1, 1.5, position: 4);
        AudiverisReading reading = RecognizedPage.CreateScan(page, page) with { CompressedMusicXml = page.CreateMusicXml() };

        Assert.Empty(Apply(reading).Findings.Staves);
    }

    // There a note sounds in another octave than where it stands.
    [Fact]
    public void Apply_MissedNoteUnderAnOctaveShift_OnlyMarksTheBar()
    {
        AudiverisReading reading = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 2).AddMissedNote(0, staff: 1, 1, position: 4).AddQuarters(0, staff: 2, 0, 1, 2)
            .CreateReading(isScan: true);
        var archive = MusicXmlArchive.Open(reading.CompressedMusicXml);
        archive.Score.Descendants("note").First().AddBeforeSelf(XElement.Parse(
            "<direction><direction-type><octave-shift type=\"down\" size=\"8\"/></direction-type><staff>1</staff></direction>"));

        var (score, findings) = Apply(reading with { CompressedMusicXml = archive.Save() });

        Assert.Equal(2, GetTreble(score, 0).Length);
        Assert.Equal([0], findings.Incomplete);
    }

    [Fact]
    public void Apply_PdfCannotBeRead_IsTreatedAsAScan()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0, 2).AddMissedNote(0, staff: 1, 1, position: 4).AddQuarters(0, staff: 2, 0, 1, 2);

        var (score, findings) = Apply(page.CreateReading(isScan: true) with { Pdf = "%PDF-1.7 nonsense"u8.ToArray() });

        Assert.Equal(["0 B4 1/4", "1 B4 1/4", "2 B4 1/4"], GetTreble(score, 0));
        Assert.Equal([0], findings.Completed);
    }

    [Fact]
    public void Apply_Cancelled_Stops()
    {
        AudiverisReading reading = new RecognizedPage(bars: 1).AddGoodBars(0).CreateReading(isScan: true);

        Assert.Throws<OperationCanceledException>(() => AudiverisPageRepair.Apply(
            Open(reading).Score, reading, canChangeRhythm: true, NullLogger.Instance, new CancellationToken(canceled: true)));
    }

    private static (MusicXmlArchive Score, PageFindings Findings) Apply(RecognizedPage page, bool isScan, bool canChangeRhythm = true) =>
        Apply(page.CreateReading(isScan), canChangeRhythm);

    private static (MusicXmlArchive Score, PageFindings Findings) Apply(AudiverisReading reading, bool canChangeRhythm = true)
    {
        MusicXmlArchive score = Open(reading);
        return (score, AudiverisPageRepair.Apply(score.Score, reading, canChangeRhythm, NullLogger.Instance, CancellationToken.None));
    }

    private static MusicXmlArchive Open(AudiverisReading reading) =>
        MusicXmlArchive.Open(new AudiverisMusicXmlNormalizer().Normalize(reading.CompressedMusicXml));

    /// <returns>The beat, pitch and value of each upper-staff note, such as "1 G4 1/4".</returns>
    private static string[] GetTreble(MusicXmlArchive score, int measure)
    {
        using var stream = new MemoryStream(score.Save(), writable: false);
        return [.. new MusicXmlScoreReader().Read(stream, "repaired.mxl").Measures[measure].Notes
            .Where(note => note.Staff == Staff.Treble)
            .OrderBy(note => note.BeatOffset).ThenBy(note => note.Pitch.MidiNumber)
            .Select(note => $"{note.BeatOffset} {note.Pitch} 1/{note.NoteValue.Denominator}{new string('.', note.NoteValue.Dots)}")];
    }
}
