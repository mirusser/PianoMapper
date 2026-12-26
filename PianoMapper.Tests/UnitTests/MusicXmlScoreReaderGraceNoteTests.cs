using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

// Grace notes and tremolos: both are drawn, and neither changes what is played, counted or practised.
public sealed partial class MusicXmlScoreReaderTests
{
    private static string GraceNote(string step, string grace = "<grace/>", string extra = "<type>eighth</type>", int octave = 5) =>
        $"<note>{grace}<pitch><step>{step}</step><octave>{octave}</octave></pitch>{extra}</note>";

    [Fact]
    public void Read_GraceNoteWithASlash_IsKeptBesideTheNotesAtItsMainNote()
    {
        var result = ReadMeasure(
            QuarterNote("C") +
            GraceNote("D", "<grace slash=\"yes\"/>", "<type>eighth</type><accidental>sharp</accidental><stem>up</stem>") +
            QuarterNote("E"));

        ScoreMeasure measure = Assert.Single(result.Score.Measures);
        Assert.Equal([NoteLetter.C, NoteLetter.E], measure.Notes.Select(note => note.Pitch.Letter));
        Assert.Equal([0, 1], measure.Notes.Select(note => note.BeatOffset));
        ScoreGraceNote grace = Assert.Single(measure.GraceNotes);
        Assert.Equal(new Pitch(NoteLetter.D, 0, 5), grace.Pitch);
        Assert.Equal(new NoteValue(8), grace.NoteValue);
        Assert.Equal(1, grace.BeatOffset);
        Assert.True(grace.HasSlash);
        Assert.Equal(ScoreAccidental.Sharp, grace.Accidental);
        Assert.Equal(ScoreStemDirection.Up, grace.StemDirection);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Read_BeamedGraceNotes_KeepTheirOrderBeamsAndSlur()
    {
        string Beamed(string step, string kind, string notations = "") => GraceNote(
            step,
            extra: $"<type>16th</type><beam number=\"1\">{kind}</beam><beam number=\"2\">{kind}</beam>{notations}");

        var result = ReadMeasure(
            Beamed("D", "begin", "<notations><slur type=\"start\" number=\"1\"/></notations>") +
            Beamed("E", "continue") +
            Beamed("F", "end") +
            QuarterNote("G", notations: "<slur type=\"stop\" number=\"1\"/>"));

        ScoreMeasure measure = Assert.Single(result.Score.Measures);
        Assert.Equal([NoteLetter.D, NoteLetter.E, NoteLetter.F], measure.GraceNotes.Select(note => note.Pitch.Letter));
        Assert.All(measure.GraceNotes, note => Assert.False(note.HasSlash));
        Assert.Equal(
            [ScoreBeamKind.Begin, ScoreBeamKind.Continue, ScoreBeamKind.End],
            measure.GraceNotes.Select(note => note.Beams[1].Kind));
        Assert.Equal(new ScoreSlur(true, 1), measure.GraceNotes[0].Slur);
        Assert.Equal(new ScoreSlur(false, 1), Assert.Single(measure.Notes).Slur);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Read_GraceChord_StacksItsNotesAndLeavesTheNextChordAlone()
    {
        var result = ReadMeasure(
            QuarterNote("C") +
            GraceNote("D") + GraceNote("F", "<grace/><chord/>") +
            QuarterNote("E") +
            "<note><chord/><pitch><step>G</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>");

        ScoreMeasure measure = Assert.Single(result.Score.Measures);
        Assert.Equal([false, true], measure.GraceNotes.Select(note => note.IsChordContinuation));
        Assert.Equal([1, 1], measure.GraceNotes.Select(note => note.BeatOffset));
        Assert.Equal([0, 1, 1], measure.Notes.Select(note => note.BeatOffset));
    }

    [Fact]
    public void Read_GraceNotesAfterTheLastNote_StandAtTheMeasuresEndWithoutMakingItLonger()
    {
        var result = ReadMeasures(
            $"<measure number=\"0\" implicit=\"yes\">{CommonAttributes}{QuarterNote("C")}{GraceNote("D")}</measure>" +
            $"<measure number=\"1\">{QuarterNote("E")}</measure>");

        Assert.Equal(1, result.Score.Measures[0].LengthInBeats);
        Assert.Equal(1, Assert.Single(result.Score.Measures[0].GraceNotes).BeatOffset);
        Assert.Empty(result.Score.Measures[1].GraceNotes);
    }

    [Fact]
    public void Read_GraceNoteOfASecondVoiceAndStaff_KeepsItsVoiceOnlyWhereTheStaffHasSeveral()
    {
        const string twoStaves =
            "<attributes><divisions>2</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves></attributes>";
        static string OnStaff(string note, int voice, int staff) =>
            note.Replace("</note>", $"<voice>{voice}</voice><staff>{staff}</staff></note>", StringComparison.Ordinal);

        var result = ReadMeasures(
            $"<measure number=\"1\">{twoStaves}" +
            OnStaff(QuarterNote("C"), 1, 1) + "<backup><duration>2</duration></backup>" +
            OnStaff(GraceNote("D"), 2, 1) + OnStaff(QuarterNote("E"), 2, 1) + "<backup><duration>2</duration></backup>" +
            OnStaff(GraceNote("F", octave: 2), 5, 2) + OnStaff(QuarterNote("G"), 5, 2) + "</measure>");

        Assert.Equal(
            [(Staff.Treble, "2"), (Staff.Bass, null)],
            Assert.Single(result.Score.Measures).GraceNotes.Select(note => (note.Staff, note.Voice)));
    }

    [Theory]
    [InlineData("<notations><articulations><staccato/></articulations></notations>")]
    [InlineData("<notations><technical><fingering>2</fingering></technical></notations>")]
    [InlineData("<notations><ornaments><trill-mark/></ornaments></notations>")]
    [InlineData("<notations><fermata/></notations>")]
    [InlineData("<notations><arpeggiate/></notations>")]
    [InlineData("<notations><tied type=\"start\"/></notations>")]
    [InlineData("<dot/>")]
    public void Read_MarkOnAGraceNote_IsAcceptedAndReported(string mark)
    {
        var result = ReadMeasure(GraceNote("D", extra: $"<type>eighth</type>{mark}") + QuarterNote("E"));

        Assert.Single(Assert.Single(result.Score.Measures).GraceNotes);
        Assert.Equal(1, WarningCount(result, "mark on a grace note"));
    }

    [Fact]
    public void Read_GraceNoteWithoutAType_IsAnEighth()
    {
        var result = ReadMeasure(GraceNote("D", extra: string.Empty) + QuarterNote("E"));

        Assert.Equal(new NoteValue(8), Assert.Single(Assert.Single(result.Score.Measures).GraceNotes).NoteValue);
    }

    [Fact]
    public void Read_HiddenGraceNote_IsReportedAndLeftOut()
    {
        string hidden = GraceNote("D").Replace("<note>", "<note print-object=\"no\">", StringComparison.Ordinal);

        var result = ReadMeasure(hidden + QuarterNote("E"));

        Assert.Empty(Assert.Single(result.Score.Measures).GraceNotes);
        Assert.Equal(1, WarningCount(result, "hidden note"));
    }

    [Theory]
    [InlineData("<tremolo type=\"single\">2</tremolo>", 2, ScoreTremoloKind.Single)]
    [InlineData("<tremolo type=\"start\">3</tremolo>", 3, ScoreTremoloKind.Start)]
    [InlineData("<tremolo type=\"stop\">3</tremolo>", 3, ScoreTremoloKind.Stop)]
    [InlineData("<tremolo>1</tremolo>", 1, ScoreTremoloKind.Single)]
    [InlineData("<tremolo/>", 3, ScoreTremoloKind.Single)] // MusicXML's own default
    public void Read_Tremolo_ImportsItsStrokes(string element, int marks, ScoreTremoloKind kind)
    {
        var result = ReadMeasure(QuarterNote(notations: $"<ornaments>{element}</ornaments>"));

        ScoreNote note = Assert.Single(Assert.Single(result.Score.Measures).Notes);
        Assert.Equal(new ScoreTremolo(marks, kind), note.Tremolo);
        Assert.Null(note.Ornament);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("<tremolo type=\"unmeasured\">0</tremolo>")]
    [InlineData("<tremolo type=\"single\">0</tremolo>")]
    public void Read_TremoloWithoutStrokes_IsAcceptedAndReported(string element)
    {
        var result = ReadMeasure(QuarterNote(notations: $"<ornaments>{element}</ornaments>"));

        Assert.Null(Assert.Single(Assert.Single(result.Score.Measures).Notes).Tremolo);
        Assert.Equal(1, WarningCount(result, "tremolo"));
    }

    [Theory]
    [InlineData("<tremolo type=\"single\">9</tremolo>")]
    [InlineData("<tremolo type=\"single\">two</tremolo>")]
    [InlineData("<tremolo type=\"double\">2</tremolo>")]
    public void Read_InvalidTremolo_ThrowsReadableError(string element)
    {
        var exception = Assert.Throws<InvalidDataException>(() =>
            ReadMeasure(QuarterNote(notations: $"<ornaments>{element}</ornaments>")));

        Assert.Contains("tremolo", exception.Message);
    }
}
