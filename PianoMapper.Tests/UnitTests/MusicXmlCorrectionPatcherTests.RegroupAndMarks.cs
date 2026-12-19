using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Removing spurious slurs and articulations, and regrouping events Audiveris split over several voices.</summary>
public sealed partial class MusicXmlCorrectionPatcherTests
{
    [Fact]
    public void Apply_OrnamentCorrection_PreservesOtherMarksAndTiming()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><ornaments><mordent/><turn placement="above"/></ornaments><articulations><accent/></articulations></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":["mordent","turn"],"new":["turn","trill-mark"],"explanation":"Trill and turn"},
            {"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":[],"new":["inverted-mordent"],"explanation":"Missing ornament"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);

        var notes = ReadScore(result).Measures[0].Notes;
        Assert.Equal(ScoreOrnament.Turn | ScoreOrnament.TrillMark, notes[0].Ornament);
        Assert.Equal(ScoreOrnament.InvertedMordent, notes[1].Ornament);
        Assert.Equal(ScoreArticulation.Accent, notes[0].Articulation);
        Assert.Equal(2, notes[1].BeatOffset);
        Assert.Equal("above", MusicXmlArchive.Open(result).Score.Descendants("turn").Single().Attribute("placement")?.Value);
        Assert.Single(MusicXmlArchive.Open(baseline).Score.Descendants("mordent"));
    }

    [Theory]
    [InlineData("<mordent/>", "[]", nameof(ScoreCorrectionRejection.StaleValue))]
    [InlineData("<trill-mark/><wavy-line type=\"start\"/>", "[\"trill-mark\"]", nameof(ScoreCorrectionRejection.ProtectedMark))]
    public void Apply_StaleOrSpanningOrnament_RejectsReview(string ornaments, string old, string reason)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type><notations><ornaments>{ornaments}</ornaments></notations></note>
            </measure>
            """);
        string review = Review($$"""
            {"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{{old}},"new":["turn"],"explanation":"Turn"}
            """);

        AssertRejected(baseline, review, Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    private const string StaccatoAndAccent = "<notations><articulations><staccato placement=\"above\" /><accent /></articulations></notations>";

    [Fact]
    public void Apply_RemoveStaccato_RemovesOnlyThatArticulation()
    {
        byte[] baseline = WholeNote(string.Empty, StaccatoAndAccent);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(RemoveArticulation(0, 0, "staccato")));
        var articulations = FirstMeasureNotes(result)[0].Element("notations")?.Element("articulations");

        Assert.Null(articulations?.Element("staccato"));
        Assert.NotNull(articulations?.Element("accent"));
        Assert.Equal(ScoreArticulation.Accent, ReadScore(result).Measures[0].Notes[0].Articulation);
    }

    [Fact]
    public void Apply_RemoveOnlyArticulation_RemovesItsEmptiedContainerAndKeepsTheFingering()
    {
        byte[] baseline = WholeNote(string.Empty,
            "<notations><articulations><strong-accent type=\"up\" /></articulations><technical><fingering>2</fingering></technical></notations>");

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(RemoveArticulation(0, 0, "strong-accent")));
        var notations = FirstMeasureNotes(result)[0].Element("notations");

        Assert.Null(notations?.Element("articulations"));
        Assert.Equal("2", notations?.Element("technical")?.Element("fingering")?.Value);
    }

    [Fact]
    public void Apply_RemoveSlurAcrossMeasures_RemovesItsStartContinueAndStop()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="start" number="1" /></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="continue" number="1" /><slur type="start" number="2" /></notations></note>
            </measure>
            <measure number="2">
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="stop" number="2" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="stop" number="1" /></notations></note>
            </measure>
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(RemoveSlur(0, 0, 1, 1)));
        var notes = MusicXmlArchive.Open(result).Score.Descendants("note").ToArray();

        Assert.Null(notes[0].Element("notations"));
        Assert.Equal(["start:2"], SlurMarks(notes[1]));
        Assert.Equal(["stop:2"], SlurMarks(notes[2]));
        Assert.Null(notes[3].Element("notations"));
    }

    [Fact]
    public void Apply_RemovedSlur_LetsTheSameReviewSwapTheFormerlySlurredNote()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="start" /></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><slur type="stop" /></notations></note>
            </measure>
            """);
        string swap = """
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"step":"C","alter":0,"octave":4},"new":null,"explanation":"Rest"}
            """;

        AssertRejected(baseline, Review(swap), ScoreCorrectionRejection.ProtectedSwap);
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(swap + "," + RemoveSlur(0, 0, 0, 1)));

        Assert.Single(ReadScore(result).Measures[0].Rests);
        Assert.Empty(MusicXmlArchive.Open(result).Score.Descendants("slur"));
    }

    public static TheoryData<string, string> InvalidMarkRemovals => new()
    {
        { RemoveArticulation(0, 0, "tenuto"), nameof(ScoreCorrectionRejection.StaleValue) },
        { RemoveSlur(0, 0, 0, 1), nameof(ScoreCorrectionRejection.StaleValue) },
        { RemoveSlur(0, 1, 0, 2), nameof(ScoreCorrectionRejection.StaleValue) },
        { RemoveSlur(0, 1, 0, 9), nameof(ScoreCorrectionRejection.MissingTarget) },
        { RemoveSlur(0, 2, 0, 3), nameof(ScoreCorrectionRejection.ProtectedMark) },
        { RemoveArticulation(0, 4, "staccato"), nameof(ScoreCorrectionRejection.ProtectedMark) },
    };

    [Theory]
    [MemberData(nameof(InvalidMarkRemovals))]
    public void Apply_InvalidMarkRemoval_RejectsWholeReview(string operation, string reason)
    {
        // Note 0 has a staccato; a slur runs from note 1 to note 3; note 2 starts a slur of the same number before note 3
        // stops one; note 4 has its staccato twice.
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>eighth</type>{StaccatoAndAccent}</note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><type>eighth</type><notations><slur type="start" number="1" /></notations></note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>1</duration><type>eighth</type><notations><slur type="start" number="3" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>1</duration><type>eighth</type><notations><slur type="start" number="3" /><slur type="stop" number="1" /></notations></note>
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>4</duration><type>half</type><notations><articulations><staccato /><staccato /></articulations><slur type="stop" number="3" /></notations></note>
            </measure>
            """);

        AssertRejected(baseline, Review(operation), Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    [Fact]
    public void Apply_RegroupDenseBass_PutsTheFourQuartersInOneVoiceAtTheirBeats()
    {
        string review = Review(DenseBassRegroup);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(Fixture("dense-audiveris.mxl"), "Example", review);
        XElement measure = MusicXmlArchive.Open(result).Score.Descendants("measure").First();
        var bass = ReadScore(result).Measures[0].Notes.Where(note => note.Staff == Staff.Bass).OrderBy(note => note.BeatOffset).ToArray();

        Assert.Equal([0d, 1d, 2d, 3d], bass.Select(note => note.BeatOffset));
        Assert.Equal(["C3", "G2", "E3", "G2"], bass.Select(note => note.Pitch.ToString()));
        Assert.All(measure.Elements("note").Skip(8), note => Assert.Equal("5", note.Element("voice")?.Value));
        Assert.Empty(measure.Elements("forward"));
        Assert.Single(measure.Elements("backup"));
    }

    [Fact]
    public void Apply_RegroupAndFingering_RestoreTheBlurredFirstMeasureKeepingTheMovedNote()
    {
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],
             "new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"No triplet"},
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"G","alter":0,"octave":4},"new":null,"explanation":"A rest"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":null,"new":3,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":null,"new":1,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":5,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":null,"new":5,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":6},"old":null,"new":1,"explanation":"Finger"},
            {"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":5},
             "old":[{"noteIndex":5,"pitch":{"step":"C","alter":0,"octave":3},"duration":6,"type":"half","dots":0},
                    {"noteIndex":6,"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0}],
             "new":[{"duration":6,"type":"half","dots":0},{"duration":6,"type":"half","dots":0}],"explanation":"One bass voice"}
            """);

        byte[] baseline = Fixture("clean-blurred-audiveris.mxl");
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        Score reference = ReadScore(WrapFixture("clean.musicxml"));
        XElement moved = FirstMeasureNotes(result).Single(note => note.Element("pitch")?.Element("octave")?.Value == "2");

        Assert.NotEmpty(RemainingErrors(reference, baseline, measureIndex: 0));
        Assert.Empty(RemainingErrors(reference, result, measureIndex: 0));
        // The regrouped note is the original element, not a new one: an inserted note never has a stem.
        Assert.NotNull(moved.Element("stem"));
        Assert.Equal("5", moved.Element("voice")?.Value);
    }

    [Fact]
    public void Apply_RemovedSlursAndOutOfOrderRegroup_RestoreTheDenseBlurredSeventhMeasure()
    {
        const string eighth = """{"duration":1,"type":"eighth","dots":0}""";
        string review = Review($$"""
            {{RemoveSlur(6, 1, 6, 7)}},
            {{RemoveSlur(6, 4, 6, 6)}},
            {"kind":"regroup","target":{"partId":"P1","measureIndex":6,"noteIndex":0},
             "old":[{"noteIndex":0,"pitch":{"step":"E","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},
                    {"noteIndex":1,"pitch":{"step":"D","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},
                    {"noteIndex":2,"pitch":{"step":"C","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},
                    {"noteIndex":3,"pitch":{"step":"D","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},
                    {"noteIndex":4,"pitch":{"step":"E","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},
                    {"noteIndex":5,"pitch":{"step":"G","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},
                    {"noteIndex":7,"pitch":{"step":"A","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},
                    {"noteIndex":6,"pitch":{"step":"G","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0}],
             "new":[{{eighth}},{{eighth}},{{eighth}},{{eighth}},{{eighth}},{{eighth}},{{eighth}},{{eighth}}],"explanation":"One voice"}
            """);

        byte[] baseline = Fixture("dense-blurred-audiveris.mxl");
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        Score reference = ReadScore(WrapFixture("dense.musicxml"));

        Assert.NotEmpty(RemainingErrors(reference, baseline, measureIndex: 6));
        Assert.Empty(RemainingErrors(reference, result, measureIndex: 6));
    }

    [Fact]
    public void Apply_RegroupChord_MovesItsMembersWithItAndGivesThemItsRhythm()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
            <backup><duration>4</duration></backup>
            <forward><duration>4</duration><voice>2</voice></forward>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><voice>2</voice><type>half</type></note>
            <note><chord /><pitch><step>G</step><octave>4</octave></pitch><duration>4</duration><voice>2</voice><type>half</type><notations><technical><fingering>5</fingering></technical></notations></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{"noteIndex":0,"pitch":{"step":"C","alter":0,"octave":4},"duration":4,"type":"half","dots":0},
                    {"noteIndex":1,"pitch":{"step":"E","alter":0,"octave":4},"duration":4,"type":"half","dots":0}],
             "new":[{"duration":4,"type":"half","dots":0},{"duration":4,"type":"half","dots":0}],"explanation":"One voice"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement measure = MusicXmlArchive.Open(result).Score.Descendants("measure").First();
        var notes = measure.Elements("note").ToArray();

        Assert.Empty(measure.Elements("backup"));
        Assert.Empty(measure.Elements("forward"));
        Assert.Equal(["C", "E", "G"], notes.Select(note => note.Element("pitch")!.Element("step")!.Value));
        Assert.All(notes, note => Assert.Equal("1", note.Element("voice")?.Value));
        Assert.Equal("5", notes[2].Descendants("fingering").Single().Value);
        Assert.Equal([0d, 2d, 2d], ReadScore(result).Measures[0].Notes.Select(note => note.BeatOffset));
    }

    [Fact]
    public void Apply_RegroupCompleteBeamGroups_PreservesBeamsAndMakesOneContinuousVoice()
    {
        byte[] baseline = BeamedRegroupScore();
        string review = Review(Regroup(0,
            (0, "C", 4, 1, "eighth"), (1, "D", 4, 1, "eighth"),
            (2, "E", 4, 1, "eighth"), (3, "F", 4, 1, "eighth"),
            (4, "G", 4, 1, "eighth"), (5, "A", 4, 1, "eighth"),
            (6, "B", 4, 1, "eighth"), (7, "C", 5, 1, "eighth")));

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement measure = MusicXmlArchive.Open(result).Score.Descendants("measure").First();
        var notes = measure.Elements("note").ToArray();

        Assert.Empty(measure.Elements("backup"));
        Assert.Empty(measure.Elements("forward"));
        Assert.All(notes, note => Assert.Equal("1", note.Element("voice")?.Value));
        Assert.Equal(["begin", "continue", "continue", "end", "begin", "continue", "continue", "end"],
            notes.Select(note => note.Element("beam")?.Value));
        Assert.Equal([0d, .5, 1, 1.5, 2, 2.5, 3, 3.5], ReadScore(result).Measures[0].Notes.Select(note => note.BeatOffset));
    }

    [Fact]
    public void Apply_RegroupPartOfBeamGroup_RejectsTheReview()
    {
        string review = Review(Regroup(0,
            (0, "C", 4, 1, "eighth"), (1, "D", 4, 1, "eighth"),
            (2, "E", 4, 1, "eighth"), (3, "F", 4, 1, "eighth"),
            (4, "G", 4, 1, "eighth"), (5, "A", 4, 1, "eighth"),
            (6, "B", 4, 1, "eighth")));

        AssertRejected(BeamedRegroupScore(), review, ScoreCorrectionRejection.ProtectedRegroup);
    }

    [Fact]
    public void Apply_RegroupReordersNotesWithinBeamGroup_RejectsTheReview()
    {
        string review = Review(Regroup(0,
            (0, "C", 4, 1, "eighth"), (2, "E", 4, 1, "eighth"),
            (1, "D", 4, 1, "eighth"), (3, "F", 4, 1, "eighth"),
            (4, "G", 4, 1, "eighth"), (5, "A", 4, 1, "eighth"),
            (6, "B", 4, 1, "eighth"), (7, "C", 5, 1, "eighth")));

        AssertRejected(BeamedRegroupScore(), review, ScoreCorrectionRejection.ProtectedRegroup);
    }

    [Fact]
    public void Apply_RegroupChangesBeamedNoteType_RejectsTheReview()
    {
        string operation = Regroup(0,
            (0, "C", 4, 1, "eighth"), (1, "D", 4, 1, "eighth"),
            (2, "E", 4, 1, "eighth"), (3, "F", 4, 1, "eighth"),
            (4, "G", 4, 1, "eighth"), (5, "A", 4, 1, "eighth"),
            (6, "B", 4, 1, "eighth"), (7, "C", 5, 1, "eighth"));
        operation = operation.Replace("\"new\":[{\"duration\":1,\"type\":\"eighth\"",
            "\"new\":[{\"duration\":1,\"type\":\"quarter\"", StringComparison.Ordinal);

        AssertRejected(BeamedRegroupScore(), Review(operation), ScoreCorrectionRejection.ProtectedRegroup);
    }

    [Fact]
    public void Apply_RegroupTwoLevelBeams_PreservesBothLevels()
    {
        string[] pitches = ["C", "D", "E", "F", "G", "A", "B", "C"];
        string[] beams = ["begin", "continue", "continue", "end", "begin", "continue", "continue", "end"];
        string[] notes = Enumerable.Range(0, pitches.Length).Select(index => $$"""
            <note><pitch><step>{{pitches[index]}}</step><octave>{{(index == 7 ? 5 : 4)}}</octave></pitch>
            <duration>1</duration><voice>{{(index < 4 ? 1 : 2)}}</voice><type>16th</type>
            <beam number="1">{{beams[index]}}</beam><beam number="2">{{beams[index]}}</beam></note>
            """).ToArray();
        byte[] baseline = Score($$"""
            <measure number="1"><attributes><divisions>4</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>
            {{string.Join(string.Empty, notes.Take(4))}}
            <backup><duration>4</duration></backup><forward><duration>3</duration><voice>2</voice></forward>
            {{string.Join(string.Empty, notes.Skip(4))}}
            </measure>
            """);
        string review = Review(Regroup(0,
            (0, "C", 4, 1, "16th"), (1, "D", 4, 1, "16th"),
            (2, "E", 4, 1, "16th"), (3, "F", 4, 1, "16th"),
            (4, "G", 4, 1, "16th"), (5, "A", 4, 1, "16th"),
            (6, "B", 4, 1, "16th"), (7, "C", 5, 1, "16th")));

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement[] resultNotes = FirstMeasureNotes(result);

        Assert.Equal(beams, resultNotes.Select(note => note.Elements("beam").First().Value));
        Assert.Equal(beams, resultNotes.Select(note => note.Elements("beam").Last().Value));
        Assert.Equal([0d, .25, .5, .75, 1, 1.25, 1.5, 1.75], ReadScore(result).Measures[0].Notes.Select(note => note.BeatOffset));
    }

    private static byte[] BeamedRegroupScore() => Score($"""
        <measure number="1">{FourFour}
        <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">begin</beam></note>
        <note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">continue</beam></note>
        <note><pitch><step>E</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">continue</beam></note>
        <note><pitch><step>F</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">end</beam></note>
        <backup><duration>4</duration></backup><forward><duration>3</duration><voice>2</voice></forward>
        <note><pitch><step>G</step><octave>4</octave></pitch><duration>1</duration><voice>2</voice><type>eighth</type><beam number="1">begin</beam></note>
        <note><pitch><step>A</step><octave>4</octave></pitch><duration>1</duration><voice>2</voice><type>eighth</type><beam number="1">continue</beam></note>
        <note><pitch><step>B</step><octave>4</octave></pitch><duration>1</duration><voice>2</voice><type>eighth</type><beam number="1">continue</beam></note>
        <note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>2</voice><type>eighth</type><beam number="1">end</beam></note>
        </measure>
        """);

    public static TheoryData<string, string> InvalidRegroups => new()
    {
        // Note 2 is a chord member of note 1.
        { Regroup(0, (0, "C", 4, 4, "half"), (2, "G", 4, 4, "half")), nameof(ScoreCorrectionRejection.ProtectedRegroup) },
        // Note 3 is beamed.
        { Regroup(0, (0, "C", 4, 4, "half"), (3, "A", 4, 2, "quarter")), nameof(ScoreCorrectionRejection.ProtectedRegroup) },
        // Note 5 belongs to the target's voice but is not listed.
        { Regroup(4, (4, "B", 4, 2, "quarter"), (1, "E", 4, 4, "half")), nameof(ScoreCorrectionRejection.ProtectedRegroup) },
        { Regroup(0, (0, "D", 4, 4, "half"), (1, "E", 4, 4, "half")), nameof(ScoreCorrectionRejection.StaleValue) },
        // Emptying the first segment would leave the backup after it nowhere to return from.
        { Regroup(1, (1, "E", 4, 4, "half"), (0, "C", 4, 4, "half")), nameof(ScoreCorrectionRejection.ProtectedRegroup) },
        { Regroup(1, (0, "C", 4, 4, "half"), (1, "E", 4, 4, "half")), nameof(ScoreCorrectionRejection.MalformedReview) },
        { Regroup(0, (0, "C", 4, 4, "half"), (0, "C", 4, 4, "half")), nameof(ScoreCorrectionRejection.MalformedReview) },
        {
            Regroup(0, (0, "C", 4, 4, "half"), (1, "E", 4, 4, "half")) + "," + """
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"duration":4,"type":"half","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Clash"}
            """,
            nameof(ScoreCorrectionRejection.ConflictingOperations)
        },
        {
            Regroup(0, (0, "C", 4, 4, "half"), (1, "E", 4, 4, "half")) + "," + """
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":null,"new":{"position":"after","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Clash"}
            """,
            nameof(ScoreCorrectionRejection.ConflictingOperations)
        },
    };

    [Theory]
    [MemberData(nameof(InvalidRegroups))]
    public void Apply_InvalidRegroup_RejectsWholeReview(string operations, string reason)
    {
        // Voice 1: C4 half; voice 2 after a forward: the E4–G4 chord (notes 1 and 2); voice 3: a beamed A4 quarter (3);
        // voice 4: B4 and C5 quarters (4, 5).
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
            <backup><duration>4</duration></backup>
            <forward><duration>4</duration><voice>2</voice></forward>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><voice>2</voice><type>half</type></note>
            <note><chord /><pitch><step>G</step><octave>4</octave></pitch><duration>4</duration><voice>2</voice><type>half</type></note>
            <backup><duration>8</duration></backup>
            <forward><duration>4</duration><voice>3</voice></forward>
            <note><pitch><step>A</step><octave>4</octave></pitch><duration>2</duration><voice>3</voice><type>quarter</type><beam number="1">begin</beam></note>
            <backup><duration>6</duration></backup>
            <note><pitch><step>B</step><octave>4</octave></pitch><duration>2</duration><voice>4</voice><type>quarter</type></note>
            <note><pitch><step>C</step><octave>5</octave></pitch><duration>2</duration><voice>4</voice><type>quarter</type></note>
            </measure>
            """);

        AssertRejected(baseline, Review(operations), Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    [Fact]
    public void Apply_RegroupLeavingTheVoiceShort_RejectsAsInvalidTiming()
    {
        string review = Review(DenseBassRegroupWithLast("""{"duration":3,"type":"eighth","dots":0}"""));

        AssertRejected(Fixture("dense-audiveris.mxl"), review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_RegroupOfSlurredNotesWithoutRemovingTheSlurs_RejectsAsProtected()
    {
        string review = Review("""
            {"kind":"regroup","target":{"partId":"P1","measureIndex":6,"noteIndex":3},
             "old":[{"noteIndex":3,"pitch":{"step":"D","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},
                    {"noteIndex":4,"pitch":{"step":"E","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0}],
             "new":[{"duration":2,"type":"quarter","dots":0},{"duration":2,"type":"quarter","dots":0}],"explanation":"Slurred"}
            """);

        AssertRejected(Fixture("dense-blurred-audiveris.mxl"), review, ScoreCorrectionRejection.ProtectedRegroup);
    }

    private const string DottedFreeQuarter = """{"duration":6,"type":"quarter","dots":0}""";

    /// <summary>The dense fixture's four bass quarters, split over voices 5–8 at 0, 5, 9 and 14, regrouped into voice 5.</summary>
    private static readonly string DenseBassRegroup = DenseBassRegroupWithLast(DottedFreeQuarter);

    /// <summary>The dense bass regroup, with the given rhythm for the last of the four notes.</summary>
    private static string DenseBassRegroupWithLast(string lastRhythm) => $$"""
        {"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":8},
         "old":[{"noteIndex":8,"pitch":{"step":"C","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0},
                {"noteIndex":9,"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0},
                {"noteIndex":10,"pitch":{"step":"E","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0},
                {"noteIndex":11,"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0}],
         "new":[{{DottedFreeQuarter}},{{DottedFreeQuarter}},{{DottedFreeQuarter}},{{lastRhythm}}],"explanation":"One bass voice"}
        """;

    private static string RemoveArticulation(int measureIndex, int noteIndex, string mark) => $$"""
        {"kind":"removeMark","target":{"partId":"P1","measureIndex":{{measureIndex}},"noteIndex":{{noteIndex}}},
         "old":{"mark":"{{mark}}","end":null},"new":null,"explanation":"Spurious {{mark}}"}
        """;

    private static string RemoveSlur(int measureIndex, int noteIndex, int endMeasureIndex, int endNoteIndex) => $$$"""
        {"kind":"removeMark","target":{"partId":"P1","measureIndex":{{{measureIndex}}},"noteIndex":{{{noteIndex}}}},
         "old":{"mark":"slur","end":{"measureIndex":{{{endMeasureIndex}}},"noteIndex":{{{endNoteIndex}}}}},"new":null,"explanation":"Spurious slur"}
        """;

    /// <summary>A regroup in measure 0 of the given events (index, step, octave, duration, type), each keeping its rhythm.</summary>
    private static string Regroup(int target, params (int Index, string Step, int Octave, int Duration, string Type)[] events)
    {
        string old = string.Join(",", events.Select(item =>
            $$"""{"noteIndex":{{item.Index}},"pitch":{"step":"{{item.Step}}","alter":0,"octave":{{item.Octave}}},"duration":{{item.Duration}},"type":"{{item.Type}}","dots":0}"""));
        string rhythms = string.Join(",", events.Select(item => $$"""{"duration":{{item.Duration}},"type":"{{item.Type}}","dots":0}"""));
        return $$"""
            {"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":{{target}}},"old":[{{old}}],"new":[{{rhythms}}],"explanation":"Regroup"}
            """;
    }

    private static string[] SlurMarks(XElement note) =>
        [.. note.Descendants("slur").Select(slur => $"{slur.Attribute("type")?.Value}:{slur.Attribute("number")?.Value ?? "1"}")];
}
