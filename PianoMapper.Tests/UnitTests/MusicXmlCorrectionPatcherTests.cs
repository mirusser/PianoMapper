using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;
using PianoMapper.Tests.IntegrationTests;

namespace PianoMapper.Tests.UnitTests;

public sealed partial class MusicXmlCorrectionPatcherTests
{
    private const string FourFour =
        "<attributes><divisions>2</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";

    [Fact]
    public void Apply_ChordPitchAndFingering_ChangesOnlyTheTargetAndPreservesOriginal()
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");
        byte[] before = (byte[])baseline.Clone();
        string review = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Pitch"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":1,"new":3,"explanation":"Finger"}
            """);

        byte[] improved = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        using var stream = new MemoryStream(improved);
        var score = new MusicXmlScoreReader().Read(stream, "Example - AI-improved.mxl");

        Assert.Equal(before, baseline);
        Assert.Equal("Example - AI-improved", score.Title);
        Assert.Contains(score.Measures[0].Notes, note => note.Pitch == new Pitch(NoteLetter.F, 0, 4));
        Assert.DoesNotContain(score.Measures[0].Notes, note => note.Pitch == new Pitch(NoteLetter.E, 0, 4));
        Assert.Contains(score.Measures[1].Notes, note => note.Pitch == new Pitch(NoteLetter.E, 0, 4));
        var modified = MusicXmlArchive.Open(improved).Score.Descendants("measure").First().Elements("note").ElementAt(1);
        var root = modified.Document!.Root!;
        Assert.Equal("Example - AI-improved", root.Element("work")?.Element("work-title")?.Value);
        Assert.Equal("Example - AI-improved", root.Element("movement-title")?.Value);
        Assert.Equal("3", modified.Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Equal("above", modified.Element("notations")?.Element("technical")?.Element("fingering")?.Attribute("placement")?.Value);
    }

    [Fact]
    public void Apply_RepeatedPitch_ChangesOnlyTheAddressedNote()
    {
        byte[] baseline = WrapFixture("clean.musicxml");
        string review = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"step":"C","alter":0,"octave":4},"new":{"step":"D","alter":0,"octave":4},"explanation":"Repeated C4"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement[] before = FirstMeasureNotes(baseline);
        XElement[] after = FirstMeasureNotes(result);

        Assert.Equal(Serialize(before[0]), Serialize(after[0]));
        Assert.Equal("C", after[0].Element("pitch")?.Element("step")?.Value);
        Assert.Equal("D", after[2].Element("pitch")?.Element("step")?.Value);
        Assert.Equal(
            Serialize(before[2]).Replace("<step>C</step>", "<step>D</step>", StringComparison.Ordinal),
            Serialize(after[2]));
    }

    [Theory]
    [InlineData("F", 1, nameof(ScoreCorrectionRejection.StaleValue))]
    [InlineData("E", 99, nameof(ScoreCorrectionRejection.MissingTarget))]
    public void Apply_StaleOrMissingTarget_RejectsWholeReview(string oldStep, int index, string reason)
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");
        byte[] before = (byte[])baseline.Clone();
        string review = Review($$"""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":{{index}}},
             "old":{"step":"{{oldStep}}","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Pitch"}
            """);

        AssertRejected(baseline, review, Enum.Parse<ScoreCorrectionRejection>(reason));
        Assert.Equal(before, baseline);
    }

    [Theory]
    [InlineData("P2", 0, nameof(ScoreCorrectionRejection.MissingTarget))]
    [InlineData("P1", 9, nameof(ScoreCorrectionRejection.MissingTarget))]
    public void Apply_MissingPartOrMeasure_RejectsWholeReview(string partId, int measureIndex, string reason)
    {
        string review = Review($$"""
            {"kind":"fingering","target":{"partId":"{{partId}}","measureIndex":{{measureIndex}},"noteIndex":0},
             "old":null,"new":1,"explanation":"Missing"}
            """);

        AssertRejected(Fixture("clean-audiveris.mxl"), review, Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    [Theory]
    [InlineData("""{"version":2,"coverage":"incomplete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"Partial"}""", nameof(ScoreCorrectionRejection.IncompleteReview))]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":true,"operations":[],"unsupportedChanges":[],"summary":"Unsure"}""", nameof(ScoreCorrectionRejection.IncompleteReview))]
    [InlineData("""{"version":1,"coverage":"complete","uncertain":false,"unsupported":false,"operations":[],"summary":"Version 1"}""", nameof(ScoreCorrectionRejection.MalformedReview))]
    [InlineData("""{"version":3,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"Later"}""", nameof(ScoreCorrectionRejection.MalformedReview))]
    [InlineData("""{"version":2,"coverage":"complete","uncertain":false,"operations":[""", nameof(ScoreCorrectionRejection.MalformedReview))]
    public void Apply_IncompleteOrMalformedReview_RejectsBeforeReadingTheScore(string review, string reason) =>
        AssertRejected(Fixture("clean-audiveris.mxl"), review, Enum.Parse<ScoreCorrectionRejection>(reason));

    [Fact]
    public void Apply_EmptyCompleteReview_CreatesDistinctReadableVersion()
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(""));

        using var stream = new MemoryStream(result);
        Assert.Equal("Example - AI-improved", new MusicXmlScoreReader().Read(stream, "Example - AI-improved.mxl").Title);
    }

    [Fact]
    public void Apply_UntouchedMeasureWithMidMeasureAttributes_AcceptsNoChangeAndOtherMeasureEdits()
    {
        byte[] baseline = WithMidMeasureClef(Fixture("clean-audiveris.mxl"));
        using (var stream = new MemoryStream(baseline))
        {
            Assert.Equal(4, new MusicXmlScoreReader().Read(stream, "baseline.mxl").Measures.Count);
        }

        string fingering = Review("""
            {"kind":"fingering","target":{"partId":"P1","measureIndex":1,"noteIndex":0},
             "old":null,"new":3,"explanation":"Another measure"}
            """);
        string pitch = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":{"step":"G","alter":0,"octave":4},"new":{"step":"A","alter":0,"octave":4},"explanation":"Same measure"}
            """);

        Assert.NotEmpty(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review("")));
        Assert.NotEmpty(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", fingering));
        Assert.NotEmpty(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", pitch));
    }

    [Fact]
    public void Apply_RhythmEditInMeasureWithMidMeasureAttributes_RejectsAsUnsupportedMeasure()
    {
        byte[] baseline = WithMidMeasureClef(Fixture("clean-audiveris.mxl"));
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":{"duration":1,"type":"quarter","dots":0},"new":{"duration":2,"type":"half","dots":0},"explanation":"Example"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.UnsupportedMeasure);
    }

    [Fact]
    public void Apply_CompatibleRhythmChanges_RepairsChordAndFollowingNote()
    {
        byte[] baseline = WrapFixture("synthetic-errors.musicxml");
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Chord"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Chord"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"duration":3,"type":"quarter","dots":1},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Following note"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        var notes = FirstMeasureNotes(result);

        Assert.All(notes.Take(3), note => Assert.Equal("2", note.Element("duration")?.Value));
        Assert.All(notes.Take(3), note => Assert.Equal("quarter", note.Element("type")?.Value));
        Assert.Empty(notes[2].Elements("dot"));
    }

    [Fact]
    public void Apply_RhythmChangeWithSameDotCount_PreservesDotPositioning()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour.Replace(">2<", ">4<", StringComparison.Ordinal)}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>6</duration><type>quarter</type><dot default-x="5" /></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>8</duration><type>half</type></note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":6,"type":"quarter","dots":1},"new":{"duration":12,"type":"half","dots":1},"explanation":"First"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":8,"type":"half","dots":0},"new":{"duration":2,"type":"eighth","dots":0},"explanation":"Second"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        var note = MusicXmlArchive.Open(result).Score.Descendants("note").First();

        Assert.Equal("5", note.Element("dot")?.Attribute("default-x")?.Value);
    }

    [Fact]
    public void Apply_RhythmEditAddingADot_InsertsTheDotAfterTheType()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type><stem>up</stem></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":3,"type":"quarter","dots":1},"explanation":"Dotted"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":1,"type":"eighth","dots":0},"explanation":"Shorter"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement first = FirstMeasureNotes(result)[0];

        Assert.Equal(["pitch", "duration", "type", "dot", "stem"], first.Elements().Select(element => element.Name.LocalName));
        Assert.Equal("3", first.Element("duration")?.Value);
    }

    [Fact]
    public void Apply_InconsistentChordRhythm_RejectsAsInvalidTiming()
    {
        byte[] baseline = WrapFixture("synthetic-errors.musicxml");
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Chord"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_RhythmTypeContradictsDuration_RejectsAsUnreadableResult()
    {
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":{"duration":1,"type":"quarter","dots":0},"new":{"duration":1,"type":"half","dots":0},"explanation":"Type only"}
            """);

        AssertRejected(Fixture("clean-audiveris.mxl"), review, ScoreCorrectionRejection.UnreadableResult);
    }

    [Fact]
    public void Apply_RhythmEditBeforeABackup_ResizesTheBackupSoTheOtherVoiceKeepsItsOnsets()
    {
        // Voice 1 is a beat short; filling it must not shift voice 2, which starts after a backup of the old length.
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type></note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type></note>
            <backup><duration>6</duration></backup>
            <note><pitch><step>C</step><octave>3</octave></pitch><duration>4</duration><voice>2</voice><type>half</type></note>
            <note><pitch><step>D</step><octave>3</octave></pitch><duration>2</duration><voice>2</voice><type>quarter</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":4,"type":"half","dots":0},"explanation":"Fill"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);

        Assert.Equal("8", MusicXmlArchive.Open(result).Score.Descendants("backup").Single().Element("duration")?.Value);
        var bass = ReadScore(result).Measures[0].Notes.Where(note => note.Pitch.Octave == 3).Select(note => note.BeatOffset);
        Assert.Equal([0.0, 2.0], bass);
    }

    [Fact]
    public void Apply_TimingEditMovingAForward_RejectsAsInvalidTiming()
    {
        // The forward could be a hidden rest of voice 1 or a move to voice 2; neither can be resized safely.
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type></note>
            <forward><duration>2</duration><voice>1</voice></forward>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":4,"type":"half","dots":0},"explanation":"Longer"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":4,"type":"half","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Shorter"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_TimingEditMovingADirection_RejectsAsInvalidTiming()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <direction><direction-type><dynamics><p /></dynamics></direction-type></direction>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":3,"type":"quarter","dots":1},"explanation":"Longer"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"duration":4,"type":"half","dots":0},"new":{"duration":3,"type":"quarter","dots":1},"explanation":"Shorter"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_OperationsWithUnsupportedChanges_AppliesTheOperations()
    {
        string review = Review(
            """
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Add"}
            """,
            """
            {"target":{"partId":"P1","measureIndex":2,"noteIndex":5},"description":"The staccato is not in the image."},
            {"target":{"partId":"P1","measureIndex":3,"noteIndex":null},"description":"Something else in this measure."}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(Fixture("clean-blurred-audiveris.mxl"), "Example", review);

        Assert.Equal("1", FirstMeasureNotes(result)[0].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
    }

    [Theory]
    [InlineData("P2", 0, "null")]
    [InlineData("P1", 4, "null")]
    [InlineData("P1", 0, "7")]
    public void Apply_UnsupportedChangeWithMissingTarget_RejectsAsMissingTarget(string partId, int measureIndex, string noteIndex)
    {
        string review = Review("", $$"""
            {"target":{"partId":"{{partId}}","measureIndex":{{measureIndex}},"noteIndex":{{noteIndex}}},"description":"Somewhere"}
            """);

        AssertRejected(Fixture("clean-blurred-audiveris.mxl"), review, ScoreCorrectionRejection.MissingTarget);
    }

    [Fact]
    public void Apply_FingeringAddAndDelete_PreservesOtherEvents()
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");
        string review = Review("""
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":null,"new":1,"explanation":"Add"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":1,"new":null,"explanation":"Delete"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        var notes = FirstMeasureNotes(result);

        Assert.Equal("1", notes[0].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Null(notes[1].Element("notations"));
        Assert.Equal("C", notes[0].Element("pitch")?.Element("step")?.Value);
        Assert.Equal("E", notes[1].Element("pitch")?.Element("step")?.Value);
    }

    [Fact]
    public void Apply_DeleteFingeringBesideOtherTechnicalNotation_KeepsTheOtherNotation()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type>
            <notations><technical><fingering>2</fingering><string>1</string></technical></notations></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":2,"new":null,"explanation":"Delete"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement? technical = FirstMeasureNotes(result)[0].Element("notations")?.Element("technical");

        Assert.Null(technical?.Element("fingering"));
        Assert.Equal("1", technical?.Element("string")?.Value);
    }

    [Fact]
    public void Apply_BassPitchChange_LeavesTrebleNotesUntouched()
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");
        string review = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":5},
             "old":{"step":"C","alter":0,"octave":3},"new":{"step":"D","alter":0,"octave":3},"explanation":"Bass"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        var before = FirstMeasureNotes(baseline).Take(5).ToArray();
        var after = FirstMeasureNotes(result);

        Assert.All(before.Zip(after), pair => Assert.True(XNode.DeepEquals(pair.First, pair.Second)));
        Assert.Equal("D", after[5].Element("pitch")?.Element("step")?.Value);
        Assert.Equal("2", after[5].Element("staff")?.Value);
    }

    [Theory]
    [InlineData("pitch", """{"step":"B","alter":0,"octave":4}""", """{"step":"C","alter":0,"octave":5}""", nameof(ScoreCorrectionRejection.ProtectedPitch))]
    [InlineData("fingering", "null", "1", nameof(ScoreCorrectionRejection.ProtectedFingering))]
    public void Apply_PitchOrFingeringOnARest_Rejects(string kind, string oldValue, string newValue, string reason)
    {
        string review = Review($$"""
            {"kind":"{{kind}}","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{{oldValue}},"new":{{newValue}},"explanation":"Rest"}
            """);

        AssertRejected(Fixture("clean-audiveris.mxl"), review, Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    [Theory]
    [InlineData("<tie type=\"start\" />", "<notations><tied type=\"start\" /></notations>")]
    [InlineData("<accidental>natural</accidental>", "")]
    [InlineData("", "<notations><glissando type=\"start\" /></notations>")]
    public void Apply_PitchEditOnTiedOrMarkedNote_RejectsAsProtectedPitch(string noteChild, string notations)
    {
        byte[] baseline = WholeNote(noteChild, notations);
        string review = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"step":"C","alter":0,"octave":4},"new":{"step":"D","alter":0,"octave":4},"explanation":"Example"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedPitch);
    }

    [Fact]
    public void Apply_PitchEditChangingTheAlteration_RejectsAsAlterationChange()
    {
        string review = Review("""
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"step":"C","alter":0,"octave":4},"new":{"step":"C","alter":1,"octave":4},"explanation":"Sharp"}
            """);

        AssertRejected(WholeNote("", ""), review, ScoreCorrectionRejection.AlterationChange);
    }

    [Theory]
    [InlineData("pitch", """{"step":"C","alter":0,"octave":4}""", """{"step":"C","alter":0,"octave":4}""")]
    [InlineData("rhythm", """{"duration":8,"type":"whole","dots":0}""", """{"duration":8,"type":"whole","dots":0}""")]
    [InlineData("fingering", "2", "2")]
    public void Apply_OperationThatChangesNothing_RejectsAsNoChange(string kind, string oldValue, string newValue)
    {
        string review = Review($$"""
            {"kind":"{{kind}}","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{{oldValue}},"new":{{newValue}},"explanation":"Same"}
            """);

        AssertRejected(WholeNote("", "<notations><technical><fingering>2</fingering></technical></notations>"), review,
            ScoreCorrectionRejection.NoChange);
    }

    [Theory]
    [InlineData("<notations><technical><fingering>2</fingering><fingering>3</fingering></technical></notations>")]
    [InlineData("<notations><technical><fingering substitution=\"yes\">2</fingering></technical></notations>")]
    [InlineData("<notations><technical><fingering alternate=\"yes\">2</fingering></technical></notations>")]
    [InlineData("<notations><technical><fingering>2</fingering></technical></notations><notations><slur type=\"start\" /></notations>")]
    public void Apply_FingeringThatCannotBePreserved_RejectsAsProtectedFingering(string notations)
    {
        string review = Review("""
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":2,"new":4,"explanation":"Example"}
            """);

        AssertRejected(WholeNote("", notations), review, ScoreCorrectionRejection.ProtectedFingering);
    }

    [Fact]
    public void Apply_BeamedChordMissingDots_UpdatesBothNotesAndPreservesBeams()
    {
        byte[] baseline = Score("""
            <measure number="1">
              <attributes><divisions>4</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>
              <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type><beam number="1">begin</beam></note>
              <note><chord/><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type></note>
              <note><pitch><step>F</step><octave>4</octave></pitch><duration>1</duration><type>16th</type><beam number="1">end</beam></note>
              <note><rest/><duration>4</duration><type>quarter</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":2,"type":"eighth","dots":0},"new":{"duration":3,"type":"eighth","dots":1},"explanation":"Dot"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":2,"type":"eighth","dots":0},"new":{"duration":3,"type":"eighth","dots":1},"explanation":"Dot"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);

        XElement[] notes = FirstMeasureNotes(result);
        Assert.All(notes.Take(2), note => Assert.NotNull(note.Element("dot")));
        Assert.Equal(["begin", "end"], notes.SelectMany(note => note.Elements("beam")).Select(beam => beam.Value));
        Score score = ReadScore(result);
        Assert.Equal(0.75, score.Measures[0].Notes[2].BeatOffset);
    }

    [Theory]
    [InlineData("<beam number=\"1\">begin</beam>", "")]
    [InlineData("<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>", "")]
    [InlineData("", "<notations><slur type=\"start\" /></notations>")]
    [InlineData("<tie type=\"start\" />", "")]
    public void Apply_RhythmEditOnBeamedTupletSlurredOrTiedNote_RejectsAsProtectedRhythm(string noteChild, string notations)
    {
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":8,"type":"whole","dots":0},"new":{"duration":4,"type":"half","dots":0},"explanation":"Example"}
            """);

        AssertRejected(WholeNote(noteChild, notations), review, ScoreCorrectionRejection.ProtectedRhythm);
    }

    [Fact]
    public void Apply_RhythmEditOnGraceNote_RejectsAsProtectedRhythm()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><grace /><pitch><step>D</step><octave>4</octave></pitch><type>eighth</type></note>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Grace"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedRhythm);
    }

    [Fact]
    public void Apply_RhythmEditOnWholeMeasureRest_RejectsAsProtectedRhythm()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<note><rest measure="yes" /><duration>8</duration><type>whole</type></note></measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":8,"type":"whole","dots":0},"new":{"duration":4,"type":"half","dots":0},"explanation":"Rest"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedRhythm);
    }

    [Fact]
    public void Apply_RhythmEditInImplicitMeasure_RejectsAsUnsupportedMeasure()
    {
        byte[] baseline = Score($"""
            <measure number="0" implicit="yes">{FourFour}
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note></measure>
            <measure number="1"><note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note></measure>
            """);
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":1,"type":"eighth","dots":0},"explanation":"Pickup"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.UnsupportedMeasure);
    }

    [Fact]
    public void Apply_OverlongMeasure_RejectsAsInvalidTiming()
    {
        byte[] baseline = Fixture("clean-audiveris.mxl");
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":{"duration":1,"type":"quarter","dots":0},"new":{"duration":2,"type":"half","dots":0},"explanation":"Example"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_ShortensLastNoteAndLeavesVoiceIncomplete_RejectsAsInvalidTiming()
    {
        byte[] baseline = WrapFixture("clean.musicxml");
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":6},
             "old":{"duration":4,"type":"half","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Example"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_DuplicatePartIds_RejectsAsAmbiguousScore()
    {
        byte[] baseline = WrapXml(Encoding.UTF8.GetBytes("""
            <score-partwise><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
            <part id="P1"><measure number="1"><note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure></part>
            <part id="P1"><measure number="1"><note><pitch><step>C</step><octave>3</octave></pitch><duration>4</duration><type>whole</type></note></measure></part>
            </score-partwise>
            """));

        AssertRejected(baseline, Review(""), ScoreCorrectionRejection.AmbiguousScore);
    }

    [Fact]
    public void Apply_SwapsAndFingering_PutTheRestAndTheNoteOfTheSyntheticScoreInTheirPlaces()
    {
        // Synthetic measure 0 has an A4 where the image has the quarter rest, and the rest where it has G4 with finger 5.
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"A","alter":0,"octave":4},"new":null,"explanation":"A rest"},
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":null,"new":{"step":"G","alter":0,"octave":4},"explanation":"A note"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":null,"new":5,"explanation":"Its fingering"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(WrapFixture("synthetic-errors.musicxml"), "Example", review);
        var notes = FirstMeasureNotes(result);
        var measure = ReadScore(result).Measures[0];

        Assert.Equal(["rest", "duration", "voice", "type", "staff"], notes[3].Elements().Select(element => element.Name.LocalName));
        Assert.Equal("G", notes[4].Element("pitch")?.Element("step")?.Value);
        Assert.Equal("5", notes[4].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Contains(measure.Rests, rest => rest.Staff == Staff.Treble && rest.BeatOffset == 2);
        Assert.Contains(measure.Notes, note => note.Pitch == new Pitch(NoteLetter.G, 0, 4) && note.BeatOffset == 3 &&
            note.Fingering?.Number == 5);
    }

    [Fact]
    public void Apply_SwapNoteToRest_DropsNoteOnlyMarksAndKeepsDurationAndTuplet()
    {
        // In the blurred clean score, notes 2 and 3 of measure 0 are a false C4–G4 triplet; G4 alone becomes a rest.
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"G","alter":0,"octave":4},"new":null,"explanation":"A rest"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(Fixture("clean-blurred-audiveris.mxl"), "Example", review);
        XElement rest = FirstMeasureNotes(result)[3];

        Assert.NotNull(rest.Element("rest"));
        Assert.Null(rest.Element("pitch"));
        Assert.Null(rest.Element("stem"));
        Assert.Equal("4", rest.Element("duration")?.Value);
        Assert.Equal("half", rest.Element("type")?.Value);
        Assert.NotNull(rest.Element("time-modification"));
        Assert.Equal("stop", rest.Element("notations")?.Element("tuplet")?.Attribute("type")?.Value);
    }

    [Fact]
    public void Apply_SwapNoteToRest_RemovesAccidentalFingeringAndArticulations()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>F</step><alter>1</alter><octave>4</octave></pitch><duration>8</duration><type>whole</type>
            <accidental>sharp</accidental><stem>up</stem>
            <notations><technical><fingering>2</fingering></technical><articulations><accent /></articulations></notations></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"step":"F","alter":1,"octave":4},"new":null,"explanation":"A rest"}
            """);

        XElement rest = FirstMeasureNotes(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review))[0];

        Assert.Equal(["rest", "duration", "type"], rest.Elements().Select(element => element.Name.LocalName));
    }

    [Theory]
    [InlineData("", "<beam number=\"1\">begin</beam>")]
    [InlineData("<tie type=\"start\" />", "")]
    [InlineData("", "<notations><slur type=\"start\" /></notations>")]
    [InlineData("", "<notations><fermata /></notations>")]
    [InlineData("", "<notations><glissando type=\"start\" /></notations>")]
    [InlineData("", "<lyric><text>la</text></lyric>")]
    public void Apply_SwapNoteToRestThatCannotBePreserved_RejectsAsProtectedSwap(string afterDuration, string afterType)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration>{afterDuration}<type>whole</type>{afterType}</note>
            </measure>
            """);
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"step":"C","alter":0,"octave":4},"new":null,"explanation":"A rest"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedSwap);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Apply_SwapOnAChordNote_RejectsAsProtectedSwap(int noteIndex)
    {
        string review = Review($$"""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},
             "old":{"step":"{{(noteIndex == 0 ? "C" : "E")}}","alter":0,"octave":4},"new":null,"explanation":"A rest"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.ProtectedSwap);
    }

    [Fact]
    public void Apply_SwapOnAGraceNote_RejectsAsProtectedSwap()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><grace /><pitch><step>D</step><octave>4</octave></pitch><type>eighth</type></note>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"step":"D","alter":0,"octave":4},"new":null,"explanation":"A rest"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedSwap);
    }

    [Fact]
    public void Apply_SwapWholeMeasureRestToNote_RejectsAsProtectedSwap()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<note><rest measure="yes" /><duration>8</duration><type>whole</type></note></measure>
            """);
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":null,"new":{"step":"C","alter":0,"octave":4},"explanation":"A note"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedSwap);
    }

    [Theory]
    [InlineData(2, """{"step":"D","alter":0,"octave":4}""", "null")]
    [InlineData(2, "null", """{"step":"D","alter":0,"octave":4}""")]
    [InlineData(3, """{"step":"G","alter":0,"octave":4}""", "null")]
    public void Apply_SwapWithStaleOldValue_RejectsAsStaleValue(int noteIndex, string oldValue, string newValue)
    {
        // Clean measure 0: note 2 is a C4, note 3 the rest.
        string review = Review($$"""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},
             "old":{{oldValue}},"new":{{newValue}},"explanation":"Stale"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.StaleValue);
    }

    [Fact]
    public void Apply_SwapAndPitchOnOneNote_RejectsAsConflictingOperations()
    {
        string review = Review("""
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"A","alter":0,"octave":4},"new":null,"explanation":"A rest"},
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"A","alter":0,"octave":4},"new":{"step":"G","alter":0,"octave":4},"explanation":"Or G4"}
            """);

        AssertRejected(WrapFixture("synthetic-errors.musicxml"), review, ScoreCorrectionRejection.ConflictingOperations);
    }

    [Fact]
    public void Apply_DeleteExtraChordMembers_RemovesTheFalseB3sAndKeepsEveryOnset()
    {
        // The blurred clean score's measures 2 and 3 have a spurious B3 in the bass chord with C3 (note 6 of each).
        byte[] baseline = Fixture("clean-blurred-audiveris.mxl");
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":2,"noteIndex":6},
             "old":{"pitch":{"step":"B","alter":0,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Extra"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":3,"noteIndex":6},
             "old":{"pitch":{"step":"B","alter":0,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Extra"}
            """);

        var before = ReadScore(baseline);
        var after = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review));

        foreach (int measure in new[] { 2, 3 })
        {
            Assert.DoesNotContain(after.Measures[measure].Notes, note => note.Pitch == new Pitch(NoteLetter.B, 0, 3));
            var expected = before.Measures[measure].Notes.Where(note => note.Pitch != new Pitch(NoteLetter.B, 0, 3))
                .Select(note => (note.Pitch, note.BeatOffset));
            Assert.Equal(expected, after.Measures[measure].Notes.Select(note => (note.Pitch, note.BeatOffset)));
        }
    }

    [Theory]
    [InlineData("<tie type=\"start\" />", "")]
    [InlineData("", "<beam number=\"1\">begin</beam>")]
    [InlineData("", "<notations><slur type=\"start\" /></notations>")]
    [InlineData("", "<notations><glissando type=\"start\" /></notations>")]
    public void Apply_DeletePairedNote_RejectsAsProtectedDeletion(string afterDuration, string afterType)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration>{afterDuration}<type>whole</type>{afterType}</note>
            </measure>
            """);
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":{"step":"C","alter":0,"octave":4},"duration":8,"type":"whole","dots":0},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedDeletion);
    }

    [Fact]
    public void Apply_DeleteTupletMember_RejectsAsProtectedDeletion()
    {
        // Dense measure 0, note 2: E4, the middle of a false triplet.
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"pitch":{"step":"E","alter":0,"octave":4},"duration":2,"type":"eighth","dots":0},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(Fixture("dense-audiveris.mxl"), review, ScoreCorrectionRejection.ProtectedDeletion);
    }

    [Fact]
    public void Apply_DeleteGraceNoteOrWholeMeasureRest_RejectsAsProtectedDeletion()
    {
        byte[] grace = Score($"""
            <measure number="1">{FourFour}
            <note><grace /><pitch><step>D</step><octave>4</octave></pitch><type>eighth</type></note>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            """);
        byte[] rest = Score($"""
            <measure number="1">{FourFour}<note><rest measure="yes" /><duration>8</duration><type>whole</type></note></measure>
            """);

        AssertRejected(grace, Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":{"step":"D","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0},"new":null,"explanation":"Gone"}
            """), ScoreCorrectionRejection.ProtectedDeletion);
        AssertRejected(rest, Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":null,"duration":8,"type":"whole","dots":0},"new":null,"explanation":"Gone"}
            """), ScoreCorrectionRejection.ProtectedDeletion);
    }

    [Fact]
    public void Apply_DeleteChordHeadAlone_RejectsAsProtectedDeletion()
    {
        // Clean measure 0: note 0 is C4, the first note of the C4/E4 chord.
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":{"step":"C","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.ProtectedDeletion);
    }

    [Theory]
    [InlineData("""{"pitch":{"step":"D","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0}""")]
    [InlineData("""{"pitch":null,"duration":2,"type":"quarter","dots":0}""")]
    [InlineData("""{"pitch":{"step":"C","alter":0,"octave":4},"duration":4,"type":"half","dots":0}""")]
    public void Apply_DeleteWithStaleOldEvent_RejectsAsStaleValue(string oldValue)
    {
        // Clean measure 0, note 2: the repeated C4 quarter note.
        string review = Review($$"""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":{{oldValue}},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.StaleValue);
    }

    [Fact]
    public void Apply_DeleteEventWithoutFillingItsVoice_RejectsAsInvalidTiming()
    {
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"pitch":{"step":"C","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_DeleteAndFingeringOnOneNote_RejectsAsConflictingOperations()
    {
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":2,"noteIndex":6},
             "old":{"pitch":{"step":"B","alter":0,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Extra"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":2,"noteIndex":6},"old":null,"new":2,"explanation":"Finger"}
            """);

        AssertRejected(Fixture("clean-blurred-audiveris.mxl"), review, ScoreCorrectionRejection.ConflictingOperations);
    }

    [Fact]
    public void Apply_DeletionLeavingABackupNoRoomToReturn_RejectsAsInvalidTiming()
    {
        // Voice 2 starts half way through the bar; with voice 1 gone, its backup would have to move forward.
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
            <backup><duration>4</duration></backup>
            <note><pitch><step>E</step><octave>3</octave></pitch><duration>4</duration><voice>2</voice><type>half</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":{"step":"C","alter":0,"octave":4},"duration":4,"type":"half","dots":0},"new":null,"explanation":"Gone"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"pitch":{"step":"D","alter":0,"octave":4},"duration":4,"type":"half","dots":0},"new":null,"explanation":"Gone"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_DeleteAndInsert_MoveTheDisplacedBassNoteIntoItsVoiceAndResizeTheBackup()
    {
        // Blurred clean measure 0: G2 (note 6) sits alone in voice 6 at 5/3 beats; the image has it after C3 in voice 5.
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":6},
             "old":{"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Displaced"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":null,
             "new":{"position":"after","pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0,"fingering":1},
             "explanation":"G2 on beat 3"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(Fixture("clean-blurred-audiveris.mxl"), "Example", review);
        XElement measure = MusicXmlArchive.Open(result).Score.Descendants("measure").First();
        XElement inserted = measure.Elements("note").ElementAt(6);
        var bass = ReadScore(result).Measures[0].Notes.Where(note => note.Staff == Staff.Bass);

        Assert.Equal(["pitch", "duration", "voice", "type", "staff", "notations"], inserted.Elements().Select(element => element.Name.LocalName));
        Assert.Equal(("5", "2", "1"), (inserted.Element("voice")?.Value, inserted.Element("staff")?.Value,
            inserted.Element("notations")?.Element("technical")?.Element("fingering")?.Value));
        Assert.Equal(["12", "12"], measure.Elements("backup").Select(backup => backup.Element("duration")!.Value));
        Assert.Equal("5", measure.Element("forward")?.Element("duration")?.Value);
        Assert.Equal([(new Pitch(NoteLetter.C, 0, 3), 0.0), (new Pitch(NoteLetter.G, 0, 2), 2.0)],
            bass.Select(note => (note.Pitch, note.BeatOffset)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Apply_InsertionsAtOneGap_PutAfterBeforeBeforeWhateverTheirOrder(bool isBeforeListedFirst)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <note><chord /><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            </measure>
            """);
        const string after = """
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,
             "new":{"position":"after","pitch":{"step":"F","alter":1,"octave":4},"duration":1,"type":"eighth","dots":0,"fingering":null},
             "explanation":"After the chord"}
            """;
        const string before = """
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":null,
             "new":{"position":"before","pitch":null,"duration":1,"type":"eighth","dots":0,"fingering":null},
             "explanation":"Before D4"}
            """;

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(isBeforeListedFirst ? before + "," + after : after + "," + before));
        var notes = FirstMeasureNotes(result);

        Assert.Equal(["C", "E", "F", "rest", "D", "G"], notes.Select(note => note.Element("pitch")?.Element("step")?.Value ?? "rest"));
        Assert.Equal("1", notes[2].Element("pitch")?.Element("alter")?.Value);
        Assert.Equal(["rest", "duration", "type"], notes[3].Elements().Select(element => element.Name.LocalName));
    }

    [Fact]
    public void Apply_InsertionsAfterOneAnchor_KeepTheirListedOrder()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":null,
             "new":{"position":"after","pitch":{"step":"E","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0,"fingering":3},
             "explanation":"First"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":null,
             "new":{"position":"after","pitch":{"step":"F","alter":0,"octave":4},"duration":1,"type":"eighth","dots":0,"fingering":4},
             "explanation":"Second"}
            """);

        var notes = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review)).Measures[0].Notes;

        Assert.Equal([("C", 0.0), ("D", 2.0), ("E", 3.0), ("F", 3.5)],
            notes.Select(note => (note.Pitch.Letter.ToString(), note.BeatOffset)));
        Assert.Equal([3, 4], notes.Skip(2).Select(note => note.Fingering?.Number));
    }

    [Fact]
    public void Apply_DeleteChordAndInsertRestAtItsPlace_PutsTheRestOnTheFirstBeat()
    {
        string review = Review("""
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"pitch":{"step":"C","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Gone"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"pitch":{"step":"E","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Gone"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,
             "new":{"position":"before","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"A rest"}
            """);

        var measure = ReadScore(new MusicXmlCorrectionPatcher().Apply(WrapFixture("clean.musicxml"), "Example", review)).Measures[0];

        Assert.Contains(measure.Rests, rest => rest.Staff == Staff.Treble && rest.BeatOffset == 0);
        Assert.DoesNotContain(measure.Notes, note => note.Staff == Staff.Treble && note.BeatOffset == 0);
    }

    [Theory]
    [InlineData(1, "after")]
    [InlineData(1, "before")]
    public void Apply_InsertAtAChordMember_RejectsAsProtectedInsertion(int noteIndex, string position)
    {
        string review = Review($$"""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},"old":null,
             "new":{"position":"{{position}}","pitch":null,"duration":1,"type":"eighth","dots":0,"fingering":null},"explanation":"Chord"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.ProtectedInsertion);
    }

    [Theory]
    [InlineData(0, "after")]
    [InlineData(1, "before")]
    public void Apply_InsertBesideAGraceNote_RejectsAsProtectedInsertion(int noteIndex, string position)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><grace /><pitch><step>D</step><octave>4</octave></pitch><type>eighth</type></note>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>6</duration><type>half</type><dot /></note>
            </measure>
            """);
        string review = Review($$"""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},"old":null,
             "new":{"position":"{{position}}","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Grace"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedInsertion);
    }

    [Theory]
    [InlineData("<beam number=\"1\">begin</beam>", "<beam number=\"1\">end</beam>", "", "", 0, "after")]
    [InlineData("<beam number=\"1\">begin</beam>", "<beam number=\"1\">end</beam>", "", "", 1, "before")]
    [InlineData("", "", "<tie type=\"start\" />", "<tie type=\"stop\" />", 0, "after")]
    [InlineData("", "", "<tie type=\"start\" />", "<tie type=\"stop\" />", 1, "before")]
    public void Apply_InsertInsideABeamOrTie_RejectsAsProtectedInsertion(
        string firstBeam, string secondBeam, string firstTie, string secondTie, int noteIndex, string position)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration>{firstTie}<type>eighth</type>{firstBeam}</note>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration>{secondTie}<type>eighth</type>{secondBeam}</note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note>
            </measure>
            """);
        string review = Review($$"""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},"old":null,
             "new":{"position":"{{position}}","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Inside"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedInsertion);
    }

    [Theory]
    [InlineData(1, "after")]
    [InlineData(2, "before")]
    [InlineData(2, "after")]
    [InlineData(3, "before")]
    public void Apply_InsertInsideATuplet_RejectsAsProtectedInsertion(int noteIndex, string position)
    {
        // Dense measure 0: notes 1-3 are a (false) triplet.
        string review = Review($$"""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},"old":null,
             "new":{"position":"{{position}}","pitch":null,"duration":3,"type":"eighth","dots":0,"fingering":null},"explanation":"Inside"}
            """);

        AssertRejected(Fixture("dense-audiveris.mxl"), review, ScoreCorrectionRejection.ProtectedInsertion);
    }

    [Fact]
    public void Apply_InsertOverfillingTheVoice_RejectsAsInvalidTiming()
    {
        string review = Review("""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,
             "new":{"position":"after","pitch":{"step":"A","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0,"fingering":null},
             "explanation":"Extra"}
            """);

        AssertRejected(WrapFixture("clean.musicxml"), review, ScoreCorrectionRejection.InvalidTiming);
    }

    [Fact]
    public void Apply_InsertInImplicitMeasure_RejectsAsUnsupportedMeasure()
    {
        byte[] baseline = Score($"""
            <measure number="0" implicit="yes">{FourFour}
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note></measure>
            <measure number="1"><note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note></measure>
            """);
        string review = Review("""
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,
             "new":{"position":"before","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Pickup"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.UnsupportedMeasure);
    }

    [Fact]
    public void Apply_RemoveTupletAndSwap_RepairTheBlurredFirstMeasure()
    {
        // Blurred clean measure 0: C4 (note 2) and G4 (note 3) are a false triplet; the image has C4 and a quarter rest.
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],
             "new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"No triplet"},
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"G","alter":0,"octave":4},"new":null,"explanation":"A rest"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(Fixture("clean-blurred-audiveris.mxl"), "Example", review);
        var notes = FirstMeasureNotes(result);
        var treble = ReadScore(result).Measures[0];

        Assert.All(notes.Skip(2).Take(2), note =>
        {
            Assert.Equal(("3", "quarter"), (note.Element("duration")?.Value, note.Element("type")?.Value));
            Assert.Null(note.Element("time-modification"));
            Assert.Empty(note.Descendants("tuplet"));
        });
        Assert.Equal([0.0, 0.0, 1.0, 3.0], treble.Notes.Where(note => note.Staff == Staff.Treble).Select(note => note.BeatOffset));
        Assert.Equal(2.0, Assert.Single(treble.Rests, rest => rest.Staff == Staff.Treble).BeatOffset);
    }

    [Fact]
    public void Apply_RemoveBothFalseTriplets_FillTheDenseFirstMeasureResizeTheBackupAndKeepSlurs()
    {
        // Dense measure 0 holds eight eighth notes, read as C4, a triplet, A4 and a triplet: 18 of 24 divisions.
        byte[] baseline = Fixture("dense-audiveris.mxl");
        const string eighths = """[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0}]""";
        const string plain = """[{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0}]""";
        string review = Review($$"""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{{eighths}},"new":{{plain}},"explanation":"Plain"},
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":{{eighths}},"new":{{plain}},"explanation":"Plain"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement measure = MusicXmlArchive.Open(result).Score.Descendants("measure").First();
        var before = ReadScore(baseline).Measures[0].Notes;
        var after = ReadScore(result).Measures[0].Notes;

        Assert.Equal([0.0, 0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5], after.Where(note => note.Staff == Staff.Treble).Select(note => note.BeatOffset));
        Assert.Equal(before.Where(note => note.Staff == Staff.Bass).Select(note => (note.Pitch, note.BeatOffset)),
            after.Where(note => note.Staff == Staff.Bass).Select(note => (note.Pitch, note.BeatOffset)));
        Assert.Equal("24", measure.Elements("backup").First().Element("duration")?.Value);
        Assert.Empty(measure.Descendants("tuplet"));
        Assert.Empty(measure.Descendants("time-modification"));
        Assert.Equal(2, measure.Descendants("slur").Count());
    }

    [Fact]
    public void Apply_RemoveBeamedTupletKeepingTypes_KeepsTheBeams()
    {
        byte[] baseline = SixDivisions($"""
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<beam number="1">begin</beam><notations><tuplet type="start" /></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<beam number="1">continue</beam></note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<beam number="1">end</beam><notations><tuplet type="stop" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>6</duration><type>quarter</type></note>
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>9</duration><type>quarter</type><dot /></note>
            """);

        var notes = FirstMeasureNotes(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(RemoveTriplet(0))));

        Assert.Equal(["begin", "continue", "end"], notes.Take(3).Select(note => note.Element("beam")?.Value));
        Assert.All(notes.Take(3), note => Assert.Null(note.Element("notations")));
        Assert.All(notes.Take(3), note => Assert.Equal("3", note.Element("duration")?.Value));
    }

    [Fact]
    public void Apply_InsertBesideATupletRemovedByTheSameReview_IsNoLongerInsideTheTuplet()
    {
        // Twelve divisions: the triplet's eighths (4 each) become sixteenths (3 each), with a sixteenth rest after C4.
        const string tm = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";
        byte[] baseline = Score($"""
            <measure number="1"><attributes><divisions>12</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>eighth</type>{tm}<notations><tuplet type="start" /></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><type>eighth</type>{tm}</note>
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>eighth</type>{tm}<notations><tuplet type="stop" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>36</duration><type>half</type><dot /></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{"duration":4,"type":"eighth","dots":0},{"duration":4,"type":"eighth","dots":0},{"duration":4,"type":"eighth","dots":0}],
             "new":[{"duration":3,"type":"16th","dots":0},{"duration":3,"type":"16th","dots":0},{"duration":3,"type":"16th","dots":0}],
             "explanation":"Sixteenths"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,
             "new":{"position":"after","pitch":null,"duration":3,"type":"16th","dots":0,"fingering":null},"explanation":"A rest"}
            """);

        var measure = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review)).Measures[0];

        Assert.Equal(0.25, Assert.Single(measure.Rests).BeatOffset);
        Assert.Equal([0.0, 0.5, 0.75, 1.0], measure.Notes.Select(note => note.BeatOffset));
    }

    [Fact]
    public void Apply_RemoveTupletFromTheUnalteredTripletMeasure_FillsTheBar()
    {
        byte[] baseline = TripletMeasure("<notations><tuplet type=\"start\" /></notations>", "", "<notations><tuplet type=\"stop\" /></notations>");

        var notes = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", Review(RemoveTriplet(0)))).Measures[0].Notes;

        Assert.Equal([0.0, 0.5, 1.0, 1.5, 2.5], notes.Select(note => note.BeatOffset));
    }

    [Theory]
    [InlineData("", "", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "", "")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<notations><tuplet type=\"start\" number=\"2\" /></notations>", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /><tuplet type=\"start\" number=\"2\" /></notations>", "", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<voice>2</voice>", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<no-tm />", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<ratio>5:4</ratio>", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<normal-type />", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<backup />", "<notations><tuplet type=\"stop\" /></notations>")]
    [InlineData("<notations><tuplet type=\"start\" /></notations>", "<grace />", "<notations><tuplet type=\"stop\" /></notations>")]
    public void Apply_RemoveTupletFromAGroupThatCannotBeRemoved_RejectsAsProtectedTuplet(string first, string second, string third) =>
        AssertRejected(TripletMeasure(first, second, third), Review(RemoveTriplet(0)), ScoreCorrectionRejection.ProtectedTuplet);

    [Fact]
    public void Apply_RemoveTupletAtANoteWithoutTuplet_RejectsAsProtectedTuplet()
    {
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{"duration":3,"type":"quarter","dots":0}],"new":[{"duration":2,"type":"quarter","dots":0}],"explanation":"None"}
            """);

        AssertRejected(Fixture("clean-blurred-audiveris.mxl"), review, ScoreCorrectionRejection.ProtectedTuplet);
    }

    [Theory]
    [InlineData("""[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}]""", """[{"duration":3,"type":"quarter","dots":0}]""", nameof(ScoreCorrectionRejection.ProtectedTuplet))]
    [InlineData("""[{"duration":2,"type":"quarter","dots":0}]""", """[{"duration":3,"type":"quarter","dots":0}]""", nameof(ScoreCorrectionRejection.StaleValue))]
    [InlineData("""[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"quarter","dots":0}]""", """[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}]""", nameof(ScoreCorrectionRejection.StaleValue))]
    [InlineData("""[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}]""", """[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}]""", nameof(ScoreCorrectionRejection.NoChange))]
    [InlineData("""[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}]""", """[{"duration":3,"type":"quarter","dots":0},{"duration":6,"type":"half","dots":0}]""", nameof(ScoreCorrectionRejection.InvalidTiming))]
    public void Apply_RemoveTupletWithValuesThatDoNotFit_RejectsWithTheReason(string oldValues, string newValues, string reason)
    {
        // Blurred clean measure 0, notes 2 and 3: a two-note false triplet.
        string review = Review($$"""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":{{oldValues}},"new":{{newValues}},"explanation":"Fit"}
            """);

        AssertRejected(Fixture("clean-blurred-audiveris.mxl"), review, Enum.Parse<ScoreCorrectionRejection>(reason));
    }

    [Fact]
    public void Apply_RemoveTupletChangingABeamedType_RejectsAsProtectedTuplet()
    {
        byte[] baseline = SixDivisions($"""
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<beam number="1">begin</beam><notations><tuplet type="start" /></notations></note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<beam number="1">end</beam><notations><tuplet type="stop" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>18</duration><type>half</type><dot /></note>
            """);
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0}],
             "new":[{"duration":3,"type":"eighth","dots":0},{"duration":1,"type":"16th","dots":0}],"explanation":"Beamed"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedTuplet);
    }

    [Fact]
    public void Apply_RemoveTupletWithChordMemberOutOfStep_RejectsAsProtectedTuplet()
    {
        byte[] baseline = SixDivisions($"""
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}<notations><tuplet type="start" /></notations></note>
            <note><chord /><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}</note>
            <note><pitch><step>D</step><octave>4</octave></pitch><duration>4</duration><type>quarter</type>{Triplet}<notations><tuplet type="stop" /></notations></note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>18</duration><type>half</type><dot /></note>
            """);
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0},{"duration":4,"type":"quarter","dots":0}],
             "new":[{"duration":3,"type":"eighth","dots":0},{"duration":6,"type":"quarter","dots":0},{"duration":3,"type":"eighth","dots":0}],
             "explanation":"Chord"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.ProtectedTuplet);
    }

    [Fact]
    public void Apply_RemoveTupletAndRhythmOnAMember_RejectsAsConflictingOperations()
    {
        string review = Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],
             "new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"No triplet"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"duration":4,"type":"half","dots":0},"new":{"duration":3,"type":"quarter","dots":0},"explanation":"Again"}
            """);

        AssertRejected(Fixture("clean-blurred-audiveris.mxl"), review, ScoreCorrectionRejection.ConflictingOperations);
    }

    [Fact]
    public void Apply_RemoveOneOfTheDenseTripletsOnly_RejectsAsInvalidTiming() =>
        AssertRejected(Fixture("dense-audiveris.mxl"), Review("""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0}],
             "new":[{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0}],
             "explanation":"Only one"}
            """), ScoreCorrectionRejection.InvalidTiming);

    [Fact]
    public void Apply_EveryKindOfFixInTheSyntheticMeasure_RestoresTheReference()
    {
        string review = Review("""
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Chord"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"duration":1,"type":"eighth","dots":0},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Chord"},
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"step":"F","alter":0,"octave":4},"new":{"step":"E","alter":0,"octave":4},"explanation":"E4"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"duration":3,"type":"quarter","dots":1},"new":{"duration":2,"type":"quarter","dots":0},"explanation":"Quarter"},
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
             "old":{"step":"D","alter":0,"octave":4},"new":{"step":"C","alter":0,"octave":4},"explanation":"C4"},
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
             "old":{"step":"A","alter":0,"octave":4},"new":null,"explanation":"Rest"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":5,"explanation":"Finger"},
            {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":4},
             "old":null,"new":{"step":"G","alter":0,"octave":4},"explanation":"G4"},
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":5},
             "old":{"step":"D","alter":0,"octave":3},"new":{"step":"C","alter":0,"octave":3},"explanation":"C3"}
            """);

        byte[] baseline = WrapFixture("synthetic-errors.musicxml");
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        Score reference = ReadScore(WrapFixture("clean.musicxml"));

        Assert.NotEmpty(RemainingErrors(reference, baseline, measureIndex: 0));
        Assert.Empty(RemainingErrors(reference, result, measureIndex: 0));
    }

    [Fact]
    public void Apply_TupletSwapFingeringsAndMovedBassNote_RestoreTheBlurredFirstMeasure()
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
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":6},
             "old":{"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Displaced"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":null,
             "new":{"position":"after","pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"half","dots":0,"fingering":1},
             "explanation":"G2 on beat 3"}
            """);

        byte[] baseline = Fixture("clean-blurred-audiveris.mxl");
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        Score reference = ReadScore(WrapFixture("clean.musicxml"));

        Assert.NotEmpty(RemainingErrors(reference, baseline, measureIndex: 0));
        Assert.Empty(RemainingErrors(reference, result, measureIndex: 0));
    }

    [Fact]
    public void Apply_TwoTupletsMarksFingeringsAndThreeMovedBassNotes_RestoreTheDenseFirstMeasure()
    {
        const string eighths = """[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0}]""";
        const string plain = """[{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0}]""";
        string review = Review($$"""
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{{eighths}},"new":{{plain}},"explanation":"Plain"},
            {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":5},"old":{{eighths}},"new":{{plain}},"explanation":"Plain"},
            {{RemoveSlur(0, 3, 0, 5)}},
            {{RemoveArticulation(0, 4, "strong-accent")}},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":null,"new":2,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":null,"new":3,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":5,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":6},"old":null,"new":2,"explanation":"Finger"},
            {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":7},"old":null,"new":3,"explanation":"Finger"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":9},
             "old":{"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0},"new":null,"explanation":"Moved"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":10},
             "old":{"pitch":{"step":"E","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0},"new":null,"explanation":"Moved"},
            {"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":11},
             "old":{"pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0},"new":null,"explanation":"Moved"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":null,
             "new":{"position":"after","pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0,"fingering":null},"explanation":"Beat 2"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":null,
             "new":{"position":"after","pitch":{"step":"E","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0,"fingering":null},"explanation":"Beat 3"},
            {"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":null,
             "new":{"position":"after","pitch":{"step":"G","alter":0,"octave":2},"duration":6,"type":"quarter","dots":0,"fingering":null},"explanation":"Beat 4"}
            """);

        byte[] baseline = Fixture("dense-audiveris.mxl");
        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        Score reference = ReadScore(WrapFixture("dense.musicxml"));

        Assert.NotEmpty(RemainingErrors(reference, baseline, measureIndex: 0));
        Assert.Empty(RemainingErrors(reference, result, measureIndex: 0));
    }

    /// <summary>The comparison's errors that remain in one measure of the corrected score.</summary>
    private static IEnumerable<string> RemainingErrors(Score reference, byte[] corrected, int measureIndex) =>
        AiScoreErrorComparison.Compare(reference, ReadScore(corrected), null).Errors
            .Where(error => error.Contains($"measure {measureIndex + 1},", StringComparison.Ordinal));

    private const string Triplet =
        "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";

    /// <summary>A removal of a three-note triplet of eighths (2 of 6 divisions each) into plain eighths.</summary>
    private static string RemoveTriplet(int noteIndex) => $$"""
        {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":{{noteIndex}}},
         "old":[{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0},{"duration":2,"type":"eighth","dots":0}],
         "new":[{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0},{"duration":3,"type":"eighth","dots":0}],
         "explanation":"Plain eighths"}
        """;

    /// <summary>One 4/4 measure of six divisions per quarter note.</summary>
    private static byte[] SixDivisions(string notes) => Score($"""
        <measure number="1"><attributes><divisions>6</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
        {notes}</measure>
        """);

    /// <summary>
    /// A triplet C4–D4–E4 of eighths, then F4 and G4 filling the bar once it is plain eighths. Each member takes the given
    /// extra markup; the middle one's can also be a stand-in: <c>&lt;no-tm /&gt;</c> drops its time modification,
    /// <c>&lt;ratio&gt;5:4&lt;/ratio&gt;</c> changes it, <c>&lt;normal-type /&gt;</c> counts it in sixteenths, <c>&lt;backup /&gt;</c> puts
    /// a zero-length step back before it and <c>&lt;grace /&gt;</c> puts a grace note before it.
    /// </summary>
    private static byte[] TripletMeasure(string first, string second, string third)
    {
        string middle = second switch
        {
            "<no-tm />" => "<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type></note>",
            "<ratio>5:4</ratio>" => "<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>" +
                "<time-modification><actual-notes>5</actual-notes><normal-notes>4</normal-notes></time-modification></note>",
            "<normal-type />" => "<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>" +
                "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes><normal-type>16th</normal-type></time-modification></note>",
            "<backup />" => "<backup><duration>1</duration></backup><forward><duration>1</duration></forward>" +
                $"<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}</note>",
            "<grace />" => "<note><grace /><pitch><step>B</step><octave>3</octave></pitch><type>16th</type></note>" +
                $"<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}</note>",
            "<voice>2</voice>" => "<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><voice>2</voice>" +
                $"<type>eighth</type>{Triplet}</note>",
            _ => $"<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}{second}</note>",
        };
        return SixDivisions($"""
            <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}{first}</note>
            {middle}
            <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>eighth</type>{Triplet}{third}</note>
            <note><pitch><step>F</step><octave>4</octave></pitch><duration>6</duration><type>quarter</type></note>
            <note><pitch><step>G</step><octave>4</octave></pitch><duration>9</duration><type>quarter</type><dot /></note>
            """);
    }

    private static void AssertRejected(byte[] baseline, string review, ScoreCorrectionRejection reason)
    {
        var exception = Assert.Throws<ScoreCorrectionException>(() =>
            new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review));
        Assert.Equal(reason, exception.Reason);
    }

    private static string Review(string operations, string unsupportedChanges = "") => $$"""
        {"version":2,"coverage":"complete","uncertain":false,
         "operations":[{{operations}}],"unsupportedChanges":[{{unsupportedChanges}}],"summary":"Example review"}
        """;

    private static Score ReadScore(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return new MusicXmlScoreReader().Read(stream, "result.mxl");
    }

    private static XElement[] FirstMeasureNotes(byte[] archive) =>
        MusicXmlArchive.Open(archive).Score.Descendants("measure").First().Elements("note").ToArray();

    private static string Serialize(XElement element) => element.ToString(SaveOptions.DisableFormatting);

    /// <summary>One measure of 4/4 holding a single whole-note C4 with the given extra children.</summary>
    private static byte[] WholeNote(string noteChild, string notations) => Score($"""
        <measure number="1">{FourFour}
        <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration>{noteChild}<type>whole</type>{notations}</note>
        </measure>
        """);

    private static byte[] Score(string measures) => WrapXml(Encoding.UTF8.GetBytes($"""
        <score-partwise><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
        <part id="P1">{measures}</part></score-partwise>
        """));

    private static byte[] Fixture(string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));

    private static byte[] WrapFixture(string name) => WrapXml(Fixture(name));

    /// <summary>
    /// The real Audiveris baseline with a bass clef change before the second bass note of measure 0: valid MusicXML that
    /// the reader accepts, but an attributes element after timed content.
    /// </summary>
    private static byte[] WithMidMeasureClef(byte[] mxl)
    {
        var archive = MusicXmlArchive.Open(mxl);
        XElement measure = archive.Score.Root!.Elements("part").First().Elements("measure").First();
        measure.Elements("note").ElementAt(6).AddBeforeSelf(new XElement("attributes",
            new XElement("clef", new XAttribute("number", "2"), new XElement("sign", "G"), new XElement("line", "2"))));
        return archive.Save();
    }

    private static byte[] WrapXml(byte[] xml)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("META-INF/container.xml").Open(), Encoding.UTF8))
            {
                writer.Write("<container><rootfiles><rootfile full-path=\"score.xml\" /></rootfiles></container>");
            }

            using var score = archive.CreateEntry("score.xml").Open();
            score.Write(xml);
        }

        return stream.ToArray();
    }
}
