using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// The bars below are in 3/4, with the bass on three quarters at 10, 110 and 210 tenths of a staff space. What is printed
/// at the same place starts at the same time.
/// </summary>
public sealed class AudiverisRhythmRepairTests
{
    private const int Divisions = 8;
    private const string TreblePitch = "E5";

    private static readonly string Bass = string.Concat(
        $"<backup><duration>{3 * Divisions}</duration></backup>",
        Note("quarter", 10, staff: 2), Note("quarter", 110, staff: 2), Note("quarter", 210, staff: 2));

    private static readonly string GoodBar = string.Concat(Note("quarter", 10), Note("quarter", 110), Note("quarter", 210), Bass);

    /// <summary>Evenly spaced, so any two of the four can be the eighths.</summary>
    private static readonly string AmbiguousBar = string.Concat(
        Note("quarter", 10), Note("quarter", 60), Note("quarter", 110), Note("quarter", 160));

    /// <summary>The same bar, read right.</summary>
    private static readonly string AmbiguousBarReadRight = string.Concat(
        Note("eighth", 10), Note("eighth", 60), Note("quarter", 110), Note("quarter", 160));

    // The two pickups of the Bach minuet, each with the two-beat bar that completes it.
    [Fact]
    public void NormalizeAndRepair_ShortBarsThatAPickupCompletes_BecomePartial()
    {
        byte[] recognized = RecognizedScore.CreateThreeFour(("0", 1), ("1", 3), ("12", 2), ("X12", 1), ("13", 3), ("28", 2));

        byte[] repaired = Repair(recognized);

        Assert.Equal([1, 3, 2, 1, 3, 2], Read(repaired).Measures.Select(measure => measure.LengthInBeats ?? 3));
        Assert.Empty(AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    [Fact]
    public void NormalizeAndRepair_MissingDot_IsRestoredAndTheBarIsListed()
    {
        byte[] recognized = CreateScore(GoodBar, Note("quarter", 10) + Note("eighth", 160) + Note("quarter", 210) + Bass);

        byte[] repaired = Repair(recognized);

        Assert.Equal([(0, "1/4."), (1.5, "1/8"), (2, "1/4")], GetTreble(repaired, 1));
        AudiverisReadingProblems problems = AudiverisReadingCheck.Find(repaired, string.Empty);
        Assert.Equal(0, problems.Count);
        Assert.Equal([2], problems.SuspectMeasures);
    }

    [Fact]
    public void NormalizeAndRepair_RepairedBar_KeepsWhatIsWrittenOnItsNotes()
    {
        const string slurAndFinger =
            "<notations><slur type=\"start\" number=\"1\"/><technical><fingering>3</fingering></technical></notations>";
        const string slurEndAndStaccato =
            "<notations><slur type=\"stop\" number=\"1\"/><articulations><staccato/></articulations></notations>";
        byte[] recognized = CreateScore(GoodBar, string.Concat(
            Note("eighth", 10, beams: ["begin"], notations: slurAndFinger),
            Note("16th", 85, beams: ["end", "backward hook"], notations: slurEndAndStaccato),
            Note("quarter", 110, tie: "start"),
            Note("quarter", 210, tie: "stop"),
            Bass));

        ScoreNote[] notes = [.. Read(Repair(recognized)).Measures[1].Notes.Where(note => note.Staff == Staff.Treble)];

        Assert.Equal([0, 0.75, 1, 2], notes.Select(note => note.BeatOffset));
        Assert.All(notes, note => Assert.Equal(ScoreStemDirection.Down, note.StemDirection));
        Assert.Equal([BeamState.Begin, BeamState.End, BeamState.None, BeamState.None], notes.Select(note => note.BeamState));
        Assert.Equal([ScoreBeamKind.End, ScoreBeamKind.BackwardHook], notes[1].Beams.Select(beam => beam.Kind));
        Assert.Equal([true, false], notes.Take(2).Select(note => note.Slur!.IsStart));
        Assert.Equal(3, notes[0].Fingering!.Number);
        Assert.Equal(ScoreArticulation.Staccato, notes[1].Articulation);
        Assert.Equal([false, false, true, false], notes.Select(note => note.TiesToNext));
    }

    // Audiveris writes a mark right before the note it stands at, so here they are first read a quarter of a beat early.
    [Fact]
    public void NormalizeAndRepair_RepairedBar_KeepsDynamicsAndPedalAtTheirNotes()
    {
        const string forte = "<direction><direction-type><dynamics><f/></dynamics></direction-type><staff>1</staff></direction>";
        const string pedal = "<direction><direction-type><pedal type=\"stop\"/></direction-type><staff>2</staff></direction>";
        byte[] recognized = CreateScore(GoodBar, string.Concat(
            Note("eighth", 10), Note("16th", 85), forte, Note("quarter", 110), Note("quarter", 210),
            Bass.Replace("<note default-x=\"210\">", pedal + "<note default-x=\"210\">", StringComparison.Ordinal)));

        ScoreMeasure repaired = Read(Repair(recognized)).Measures[1];

        Assert.Equal(
            [(ScoreDirectionKind.Dynamics, 1), (ScoreDirectionKind.PedalStop, 2)],
            repaired.Directions!.Select(direction => (direction.Kind, direction.BeatOffset)));
    }

    [Fact]
    public void NormalizeAndRepair_BeamMissedOverSeveralNotes_IsAddedAsOneSymbol()
    {
        byte[] recognized = CreateScore(GoodBar, string.Concat(
            Note("eighth", 10, beams: ["begin"]), Note("eighth", 35, beams: ["continue"]),
            Note("eighth", 60, beams: ["continue"]), Note("eighth", 85, beams: ["end"]),
            Note("quarter", 110), Note("quarter", 210), Bass));

        byte[] repaired = Repair(recognized);

        Assert.Equal([(0, "1/16"), (0.25, "1/16"), (0.5, "1/16"), (0.75, "1/16"), (1, "1/4"), (2, "1/4")], GetTreble(repaired, 1));
        ScoreBeamKind[] expected = [ScoreBeamKind.Begin, ScoreBeamKind.Continue, ScoreBeamKind.Continue, ScoreBeamKind.End];
        Assert.Equal(expected.SelectMany(kind => new[] { (1, kind), (2, kind) }), Read(repaired).Measures[1].Notes.Take(4)
            .SelectMany(note => note.Beams.Select(beam => (beam.Number, beam.Kind))));
    }

    // Eight divisions do not divide by five, and the reader refuses a duration that does not match its note exactly.
    [Fact]
    public void NormalizeAndRepair_TupletWithoutItsNumber_IsMarkedAndCountedExactly()
    {
        byte[] recognized = CreateScore(GoodBar, string.Concat(
            Note("16th", 10, beams: ["begin", "begin"]), Note("16th", 30, beams: ["continue", "continue"]),
            Note("16th", 50, beams: ["continue", "continue"]), Note("16th", 70, beams: ["continue", "continue"]),
            Note("16th", 90, beams: ["end", "end"]), Note("quarter", 110), Note("quarter", 210), Bass));

        byte[] repaired = Repair(recognized);

        Assert.Equal(
            [(0, "1/16(5:4)"), (0.2, "1/16(5:4)"), (0.4, "1/16(5:4)"), (0.6, "1/16(5:4)"), (0.8, "1/16(5:4)"), (1, "1/4"), (2, "1/4")],
            GetTreble(repaired, 1));
        Assert.Equal(["start", "stop"], MusicXmlArchive.Open(repaired).Score.Descendants("tuplet").Select(mark => mark.Attribute("type")!.Value));
        Assert.Equal([(0, "1/4"), (1, "1/4"), (2, "1/4")], GetTreble(repaired, 0));
    }

    // Audiveris starts a voice of its own for notes it cannot place in a bar that is too short.
    [Fact]
    public void NormalizeAndRepair_VoiceSplitByTheMisreading_IsJoinedAgain()
    {
        byte[] recognized = CreateScore(GoodBar, string.Concat(
            Note("quarter", 10), Note("eighth", 160),
            $"<backup><duration>4</duration></backup><forward><duration>{Divisions / 2}</duration></forward>",
            Note("quarter", 210, voice: "2"), Bass));

        byte[] repaired = Repair(recognized);

        Assert.Equal([(0, "1/4."), (1.5, "1/8"), (2, "1/4")], GetTreble(repaired, 1));
        Assert.All(Read(repaired).Measures[1].Notes, note => Assert.Null(note.Voice));
    }

    [Fact]
    public void NormalizeAndRepair_SeveralRhythmsFitEquallyWell_LeavesTheBarAsRead()
    {
        byte[] recognized = CreateScore(GoodBar, AmbiguousBar);

        byte[] repaired = Repair(recognized);

        AssertSameContents(Normalize(recognized), repaired);
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).OverfullMeasures);
    }

    // Every bar misses the same dot here. A real score where most bars are wrong has a misread meter.
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void NormalizeAndRepair_MostBarsDoNotAddUp_LeavesThemAll(int goodBars, bool staysAsRead)
    {
        string missingDot = Note("quarter", 10) + Note("eighth", 160) + Note("quarter", 210) + Bass;
        byte[] recognized = CreateScore([.. Enumerable.Repeat(GoodBar, goodBars), missingDot, missingDot]);

        byte[] repaired = Repair(recognized);

        Assert.Equal(staysAsRead, ReadEntries(Normalize(recognized)).SequenceEqual(ReadEntries(repaired)));
    }

    [Fact]
    public void NormalizeAndRepair_NotesWithoutPositions_LeavesTheBarAsRead()
    {
        byte[] recognized = RecognizedScore.CreateThreeFour(("1", 3), ("2", 4), ("3", 2), ("4", 3));

        AssertSameContents(Normalize(recognized), Repair(recognized));
    }

    // Two beams that never end and never begin, in two voices: joined, the score reader sees one beam with stems both ways.
    [Fact]
    public void NormalizeAndRepair_RepairedScoreCannotBeLoaded_KeepsTheReading()
    {
        string bar = string.Concat(
            Note("eighth", 10, beams: ["begin"], stem: "up"),
            Note("eighth", 85, voice: "2", beams: ["end"]),
            Note("quarter", 110), Note("quarter", 210), Bass);
        byte[] recognized = CreateScore(GoodBar, bar.Replace("eighth</type>", "16th</type>", StringComparison.Ordinal)
            .Replace("<duration>4</duration>", "<duration>2</duration>", StringComparison.Ordinal));

        AssertSameContents(Normalize(recognized), Repair(recognized));
    }

    [Fact]
    public void NormalizeAndRepair_NoRepairButAnotherReadingHasTheBar_BorrowsItsNotesOnly()
    {
        const string repeat = "<barline location=\"left\"><repeat direction=\"forward\"/></barline>";
        const string end = "<barline location=\"right\"><bar-style>light-heavy</bar-style></barline>";
        const string piano = "<direction><direction-type><dynamics><p/></dynamics></direction-type></direction>";
        byte[] recognized = CreateScore(GoodBar, repeat + AmbiguousBar + end);
        byte[] other = CreateScore(GoodBar, piano + AmbiguousBarReadRight);

        byte[] repaired = Repair(recognized, Scale(other, 3));

        Assert.Equal([(0, "1/8"), (0.5, "1/8"), (1, "1/4"), (2, "1/4")], GetTreble(repaired, 1));
        ScoreMeasure measure = Read(repaired).Measures[1];
        Assert.Equal(ScoreDirectionKind.Dynamics, Assert.Single(measure.Directions!).Kind);
        Assert.Equal(ScoreRepeatDirection.Forward, measure.LeftBarline!.Repeat);
        Assert.Equal(ScoreBarlineStyle.Final, measure.RightBarline!.Style);
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    [Fact]
    public void NormalizeAndRepair_AlternativeScanDisagreesAboutPitch_ListsTheBarAndPreservesTheReading()
    {
        AudiverisReading reading = new RecognizedPage(bars: 1).AddGoodBars(0).CreateReading(isScan: true);
        AudiverisReading other = new RecognizedPage(bars: 1)
            .AddChord(0, staff: 1, 0, "quarter", 6).AddQuarters(0, staff: 1, 1, 2)
            .AddQuarters(0, staff: 2, 0, 1, 2).CreateReading(isScan: true);

        byte[] repaired = Repair(reading with { OtherReadings = [other] });

        Assert.Equal("B4", Read(repaired).Measures[0].Notes.First().Pitch.ToString());
        Assert.Equal([1], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    [Fact]
    public void NormalizeAndRepair_UncertainExtraHeadAndAlignedAlternative_RemovesOnlyTheUncertainPitch()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddQuarters(1, staff: 1, 0).AddChord(1, staff: 1, 0.5, "quarter", 6).AddQuarters(1, staff: 1, 1, 2)
            .AddQuarters(1, staff: 2, 0, 1, 2);
        AudiverisReading reading = page.CreateReading(isScan: true) with
        {
            Project = page.CreateProject(sheet => sheet.Descendants("head").Single(head => head.Attribute("id")?.Value == "c7-6").SetAttributeValue("grade", "0.33")),
            OtherReadings = [new RecognizedPage(bars: 2).AddGoodBars(0, 1).CreateReading(isScan: true)],
        };

        byte[] repaired = Repair(reading);

        Assert.Equal(["B4", "B4", "B4"], Read(repaired).Measures[1].Notes.Where(note => note.Staff == Staff.Treble).Select(note => note.Pitch.ToString()));
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    public static TheoryData<string> UnusableReadings => ["adds up but not lined up", "key", "clef", "clef until mid-bar", "meter", "bars"];

    [Theory]
    [MemberData(nameof(UnusableReadings))]
    public void NormalizeAndRepair_OtherReadingCannotBeTrusted_LeavesTheBarAsRead(string difference)
    {
        byte[] recognized = CreateScore(GoodBar, AmbiguousBar, GoodBar);
        byte[] other = difference switch
        {
            // The second treble note is printed over the second bass note, but starts before it.
            "adds up but not lined up" => CreateScore(
                GoodBar, Note("eighth", 10) + Note("eighth", 110) + Note("half", 210) + Bass, GoodBar),
            "key" => CreateScore(GoodBar.Insert(0, "<attributes><key><fifths>2</fifths></key></attributes>"), AmbiguousBarReadRight, GoodBar),
            "clef" => CreateScore(
                GoodBar, CreateBassClef("G", 2) + AmbiguousBarReadRight, GoodBar),
            "clef until mid-bar" => CreateScore(
                GoodBar + CreateBassClef("G", 2), AmbiguousBarReadRight + CreateBassClef("F", 4), GoodBar),
            "meter" => CreateScore(
                GoodBar, "<attributes><time><beats>6</beats><beat-type>8</beat-type></time></attributes>" + AmbiguousBarReadRight, GoodBar),
            "bars" => CreateScore(GoodBar, AmbiguousBarReadRight),
            _ => throw new ArgumentOutOfRangeException(nameof(difference), difference, null),
        };

        AssertSameContents(Normalize(recognized), Repair(recognized, other));
    }

    // The first quarter lost its dot. Audiveris keeps the eighth in its place, so the bar is as long as it should be.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NormalizeAndRepair_SilentStaffOnAComparedPage_GetsARhythmWithoutSilence(bool isScan)
    {
        RecognizedPage page = CreatePageWithASilentStaff();

        byte[] repaired = Repair(page.CreateReading(isScan));

        Assert.Equal([(0, "1/4."), (1.5, "1/8"), (2, "1/4")], GetTreble(repaired, 1));
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    // Nothing tells then whether a note is missing in the silence.
    [Fact]
    public void NormalizeAndRepair_SilentStaffWithoutAProject_IsListedOnly()
    {
        byte[] repaired = Repair(CreatePageWithASilentStaff().CreateReading(isScan: true) with { Project = null });

        Assert.Equal([(0, "1/4"), (1.5, "1/8"), (2, "1/4")], GetTreble(repaired, 1));
        AudiverisReadingProblems problems = AudiverisReadingCheck.Find(repaired, string.Empty);
        Assert.Equal([2], problems.SuspectMeasures);
        Assert.Equal(0, problems.Count);
    }

    // The missed note stands between the quarter and the eighth, where no single note fits the silence.
    [Fact]
    public void NormalizeAndRepair_SilentStaffWithAMissedNote_IsNotStretchedOverIt()
    {
        RecognizedPage page = CreatePageWithASilentStaff().AddMissedNote(1, staff: 1, 1.25, position: 4);

        byte[] repaired = Repair(page.CreateReading(isScan: true));

        Assert.Equal([(0, "1/4"), (1.5, "1/8"), (2, "1/4")], GetTreble(repaired, 1));
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    // A dot would make the half note fill the bar, but then it would sound on under the eighth that is printed after it.
    [Fact]
    public void NormalizeAndRepair_SilentStaffThatOnlyALongerNoteUnderLaterOnesFills_IsListedOnly()
    {
        AudiverisReading reading = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddChord(1, staff: 1, 0, "half", 4).AddChord(1, staff: 1, 1.5, "eighth", 4)
            .AddQuarters(1, staff: 2, 0).AddChord(1, staff: 2, 1, "eighth", 4).AddChord(1, staff: 2, 1.5, "eighth", 4).AddQuarters(1, staff: 2, 2)
            .CreateReading(isScan: true);
        var archive = MusicXmlArchive.Open(reading.CompressedMusicXml);
        XElement eighth = archive.Score.Descendants("note").First(note => note.Element("type")!.Value == "eighth");
        eighth.ElementsAfterSelf("backup").First().SetElementValue("duration", 2 * Divisions);
        eighth.AddBeforeSelf(new XElement("backup", new XElement("duration", Divisions / 2)));

        byte[] repaired = Repair(reading with { CompressedMusicXml = archive.Save() });

        Assert.Equal([(0, "1/2"), (1.5, "1/8")], GetTreble(repaired, 1));
        Assert.Equal([2], AudiverisReadingCheck.Find(repaired, string.Empty).SuspectMeasures);
    }

    public static TheoryData<string> UnusableProjects => ["empty", "no zip", "no page", "no xml", "doctype", "other bars", "other picture"];

    [Theory]
    [MemberData(nameof(UnusableProjects))]
    public void NormalizeAndRepair_ProjectCannotBeUsed_RepairsTheReadingWithoutIt(string problem)
    {
        RecognizedPage page = CreatePageWithASilentStaff().AddMissedNote(1, staff: 1, 1.25, position: 4);
        AudiverisReading reading = page.CreateReading(isScan: true) with { Project = null };
        byte[] project = problem switch
        {
            "empty" => [],
            "no zip" => [1, 2, 3],
            "no page" => RecognizedPage.CreateArchive(),
            "no xml" => RecognizedPage.CreateArchive(("sheet#1/sheet#1.xml", "<sheet>"u8.ToArray())),
            "doctype" => RecognizedPage.CreateArchive(("sheet#1/sheet#1.xml", "<!DOCTYPE sheet [<!ENTITY a \"a\">]><sheet>&a;</sheet>"u8.ToArray())),
            "other bars" => new RecognizedPage(bars: 3).AddGoodBars(0, 1, 2).CreateProject(),
            "other picture" => page.CreateProject(sheet => sheet.Element("picture")!.SetAttributeValue("width", 500)),
            _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
        };

        AssertSameContents(Repair(reading), Repair(reading with { Project = project }));
    }

    // The page of the other reading shows that one of its notes is misread too.
    [Fact]
    public void NormalizeAndRepair_BorrowedBar_HasThePitchesItsPagePrints()
    {
        RecognizedPage page = new RecognizedPage(bars: 2).AddGoodBars(0)
            .AddChord(1, staff: 1, 0, "eighth", 4).AddChord(1, staff: 1, 0.5, "eighth", 4).AddChord(1, staff: 1, 1, "quarter", 4)
            .AddMisreadNote(1, staff: 1, 2, position: 6, steps: 2).AddQuarters(1, staff: 2, 0, 1, 2);
        byte[] recognized = CreateScore(GoodBar.Replace(TreblePitch[..1], "B", StringComparison.Ordinal), AmbiguousBar);

        byte[] repaired = Repair(new AudiverisReading(recognized, string.Empty) { OtherReadings = [page.CreateReading(isScan: false)] });

        Assert.Equal([(0, "1/8"), (0.5, "1/8"), (1, "1/4"), (2, "1/4")], GetTreble(repaired, 1));
        Assert.Equal("D5", $"{Read(repaired).Measures[1].Notes.Where(note => note.Staff == Staff.Treble).MaxBy(note => note.BeatOffset)!.Pitch}");
    }

    [Fact]
    public void NormalizeAndRepair_Cancelled_Stops()
    {
        byte[] recognized = CreateScore(GoodBar, AmbiguousBar);

        Assert.Throws<OperationCanceledException>(() => CreateRepair()
            .NormalizeAndRepair(new AudiverisReading(recognized, string.Empty), new CancellationToken(canceled: true)));
    }

    private static AudiverisRhythmRepair CreateRepair() =>
        new(new AudiverisMusicXmlNormalizer(), NullLogger<AudiverisRhythmRepair>.Instance);

    private static RecognizedPage CreatePageWithASilentStaff() => new RecognizedPage(bars: 2).AddGoodBars(0)
        .AddChord(1, staff: 1, 0, "quarter", 4).AddChord(1, staff: 1, 1.5, "eighth", 4).AddChord(1, staff: 1, 2, "quarter", 4)
        .AddQuarters(1, staff: 2, 0, 1, 2);

    private static byte[] Repair(byte[] recognized, params byte[][] otherReadings) => Repair(new AudiverisReading(recognized, string.Empty)
    {
        OtherReadings = [.. otherReadings.Select(other => new AudiverisReading(other, string.Empty))],
    });

    private static byte[] Repair(AudiverisReading reading) => CreateRepair().NormalizeAndRepair(reading, CancellationToken.None);

    private static byte[] Normalize(byte[] recognized) => new AudiverisMusicXmlNormalizer().Normalize(recognized);

    // A zip also stores when each entry was written, so two equal archives can differ in their raw bytes.
    private static void AssertSameContents(byte[] expected, byte[] actual) =>
        Assert.Equal(ReadEntries(expected), ReadEntries(actual));

    private static (string Name, string Content)[] ReadEntries(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive, writable: false), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return (entry.FullName, reader.ReadToEnd());
        })];
    }

    private static Score Read(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return new MusicXmlScoreReader().Read(stream, "repaired.mxl");
    }

    /// <returns>The beat and the value of every upper-staff note, such as (1.5, "1/8.") or (0.2, "1/16(5:4)").</returns>
    private static IEnumerable<(double Beat, string Value)> GetTreble(byte[] archive, int measure) =>
        Read(archive).Measures[measure].Notes.Where(note => note.Staff == Staff.Treble).Select(note =>
        {
            NoteValue value = note.NoteValue;
            string tuplet = value.TupletActualNotes == value.TupletNormalNotes
                ? string.Empty
                : $"({value.TupletActualNotes}:{value.TupletNormalNotes})";
            return (Math.Round(note.BeatOffset, 6), $"1/{value.Denominator}{new string('.', value.Dots)}{tuplet}");
        });

    /// <param name="bars">What each bar holds, in eight divisions of a quarter.</param>
    private static byte[] CreateScore(params string[] bars)
    {
        string attributes = $"""
            <attributes>
              <divisions>{Divisions}</divisions>
              <time><beats>3</beats><beat-type>4</beat-type></time>
              <staves>2</staves>
              <clef number="1"><sign>G</sign><line>2</line></clef>
              <clef number="2"><sign>F</sign><line>4</line></clef>
            </attributes>
            """;
        return RecognizedScore.Create(string.Concat(bars.Select((bar, index) =>
            $"<measure number=\"{index + 1}\">{(index == 0 ? attributes : string.Empty)}{bar}</measure>")));
    }

    private static string CreateBassClef(string sign, int line) =>
        $"<attributes><clef number=\"2\"><sign>{sign}</sign><line>{line}</line></clef></attributes>";

    private static byte[] Scale(byte[] recognized, int scale)
    {
        var archive = MusicXmlArchive.Open(recognized);
        foreach (var element in archive.Score.Descendants().Where(element => element.Name.LocalName is "divisions" or "duration"))
        {
            element.Value = $"{int.Parse(element.Value) * scale}";
        }

        return archive.Save();
    }

    private static string Note(
        string type, int x, int staff = 1, string voice = "1", string stem = "down", string[]? beams = null, string tie = "",
        string notations = "")
    {
        int duration = type switch { "half" => 16, "quarter" => 8, "eighth" => 4, "16th" => 2, _ => throw new ArgumentOutOfRangeException(nameof(type)) };
        string pitch = staff == 1 ? TreblePitch : "C3";
        return $"<note default-x=\"{x}\"><pitch><step>{pitch[0]}</step><octave>{pitch[1]}</octave></pitch><duration>{duration}</duration>" +
            (tie.Length == 0 ? string.Empty : $"<tie type=\"{tie}\"/>") +
            $"<voice>{(staff == 1 ? voice : "5")}</voice><type>{type}</type><stem>{stem}</stem><staff>{staff}</staff>" +
            string.Concat((beams ?? []).Select((beam, index) => $"<beam number=\"{index + 1}\">{beam}</beam>")) +
            $"{notations}</note>";
    }
}
