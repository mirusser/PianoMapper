using System.IO.Compression;
using System.Text;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisMusicXmlNormalizerTests
{
    [Fact]
    public void Normalize_ExcessiveExpandedXml_RejectsBeforeNormalization()
    {
        string score = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "single-staff.musicxml"));
        byte[] source = CreateCompressedMusicXml(score + new string(' ', 10 * 1024 * 1024));

        Assert.Throws<InvalidDataException>(() => new AudiverisMusicXmlNormalizer().Normalize(source));
    }

    [Fact]
    public void Normalize_RecognizedDirectionsAndOrnaments_PreservesTheirLocations()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1"><measure number="1">
                <attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
                <direction><direction-type><words>Largo</words></direction-type></direction>
                <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>half</type></note>
                <direction placement="below"><direction-type><dynamics><f/></dynamics></direction-type><sound dynamics="100"/></direction>
                <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>half</type>
                  <notations><ornaments><trill-mark/></ornaments></notations></note>
              </measure></part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var measure = Assert.Single(new MusicXmlScoreReader().Read(stream, "recognized.mxl").Measures);

        Assert.Collection(measure.Directions!,
            direction => { Assert.Equal(ScoreDirectionKind.Words, direction.Kind); Assert.Equal(0, direction.BeatOffset); },
            direction => { Assert.Equal(ScoreDirectionKind.Dynamics, direction.Kind); Assert.Equal(2, direction.BeatOffset); });
        Assert.Equal(ScoreOrnament.TrillMark, measure.Notes[1].Ornament);
    }

    [Fact]
    public void Normalize_RecognizedTextWithoutLettersOrDigits_RemovesOnlyThatText()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1"><measure number="1">
                <attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
                <direction><direction-type><words>_</words></direction-type></direction>
                <direction><direction-type><words>Grave</words></direction-type></direction>
                <direction><direction-type><words>.</words></direction-type><direction-type><dynamics><p/></dynamics></direction-type></direction>
                <note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>
              </measure></part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var measure = Assert.Single(new MusicXmlScoreReader().Read(stream, "recognized.mxl").Measures);

        Assert.Collection(measure.Directions!,
            direction => { Assert.Equal(ScoreDirectionKind.Words, direction.Kind); Assert.Equal("Grave", direction.Text); },
            direction => Assert.Equal(ScoreDirectionKind.Dynamics, direction.Kind));
    }

    [Fact]
    public void Normalize_QuarterNoteTripletThatFillsTheBar_PreservesTuplet()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1"><measure number="1">
                <attributes><divisions>3</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
                <note default-x="10"><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type>
                  <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification><notations><tuplet type="start"/></notations></note>
                <note default-x="20"><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type>
                  <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification></note>
                <note default-x="30"><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type>
                  <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification><notations><tuplet type="stop"/></notations></note>
                <note default-x="40"><pitch><step>F</step><octave>4</octave></pitch><duration>6</duration><type>half</type></note>
              </measure></part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var notes = Assert.Single(new MusicXmlScoreReader().Read(stream, "recognized.mxl").Measures).Notes;

        Assert.All(notes.Take(3), note => Assert.Equal(3, note.NoteValue.TupletActualNotes));
        Assert.Equal(2, notes[3].BeatOffset);
        Assert.All(notes, note => Assert.Null(note.Fingering));
    }

    [Fact]
    public void Normalize_ZeroFingeringFromRecognition_RemovesItAndPreservesValidFingerings()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1"><measure number="1">
                <attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
                <note default-x="10"><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>
                  <notations><technical><fingering>0</fingering></technical></notations></note>
                <note default-x="20"><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>
                  <notations><technical><fingering placement="above">3</fingering></technical></notations></note>
              </measure></part>
            </score-partwise>
            """);
        using var original = new MemoryStream(source);
        Assert.Throws<InvalidDataException>(() => new MusicXmlScoreReader().Read(original, "source.mxl"));

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var notes = Assert.Single(new MusicXmlScoreReader().Read(stream, "recognized.mxl").Measures).Notes;

        Assert.Equal(2, notes.Count);
        Assert.Null(notes[0].Fingering);
        Assert.Equal(new ScoreFingering(3, ScoreFingeringPlacement.Above), notes[1].Fingering);
    }

    [Fact]
    public void Normalize_AudiverisMistakesFingeringThreesForTuplets_ReturnsStraightNotesWithFingerings()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes>
                    <divisions>6</divisions>
                    <time><beats>4</beats><beat-type>4</beat-type></time>
                    <staves>2</staves>
                    <staff-details print-object="yes" />
                  </attributes>
                  <note default-x="10">
                    <rest /><duration>4</duration><voice>1</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>1</staff><notations><tuplet type="start" number="1" placement="above" /></notations>
                  </note>
                  <note default-x="20">
                    <pitch><step>G</step><octave>4</octave></pitch>
                    <duration>4</duration><voice>1</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>1</staff>
                  </note>
                  <note default-x="40">
                    <pitch><step>G</step><octave>4</octave></pitch>
                    <duration>6</duration><voice>1</voice><type>quarter</type><staff>1</staff>
                  </note>
                  <backup><duration>14</duration></backup>
                  <forward><duration>6</duration><voice>2</voice><staff>1</staff></forward>
                  <note default-x="30">
                    <rest /><duration>4</duration><voice>2</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>1</staff><notations><tuplet type="stop" number="1" /></notations>
                  </note>
                  <backup><duration>10</duration></backup>
                  <note default-x="10">
                    <pitch><step>C</step><octave>4</octave></pitch>
                    <duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff><notations><tuplet type="start" number="1" placement="below" /></notations>
                  </note>
                  <note default-x="20">
                    <pitch><step>D</step><octave>4</octave></pitch>
                    <duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff>
                  </note>
                  <note default-x="30">
                    <rest /><duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff><notations><tuplet type="stop" number="1" /></notations>
                  </note>
                  <note default-x="40">
                    <pitch><step>E</step><octave>4</octave></pitch>
                    <duration>6</duration><voice>5</voice><type>quarter</type><staff>2</staff>
                  </note>
                  <direction placement="below">
                    <direction-type><dynamics><f /></dynamics></direction-type>
                    <staff>2</staff><sound dynamics="100" />
                  </direction>
                </measure>
              </part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var score = new MusicXmlScoreReader().Read(stream, "recognized.mxl");

        var measure = Assert.Single(score.Measures);
        Assert.Equal(5, measure.Notes.Count);
        Assert.Equal(3, measure.Rests.Count);
        var upperFingering = Assert.Single(
            measure.Notes,
            note => note.Staff == Staff.Treble && note.Fingering is not null).Fingering;
        var lowerFingering = Assert.Single(
            measure.Notes,
            note => note.Staff == Staff.Bass && note.Fingering is not null).Fingering;
        Assert.Equal(new ScoreFingering(3, ScoreFingeringPlacement.Above), upperFingering);
        Assert.Equal(new ScoreFingering(3, ScoreFingeringPlacement.Below), lowerFingering);
        Assert.All(measure.Notes, note => Assert.Equal(Math.Floor(note.BeatOffset), note.BeatOffset));
        Assert.Contains(measure.Notes, note => note.Staff == Staff.Treble && note.BeatOffset == 3);
        Assert.Contains(measure.Notes, note => note.Staff == Staff.Bass && note.BeatOffset == 3);
    }

    [Fact]
    public void Normalize_MeasureHasOnlyAnOrphanedBackup_RemovesItInsteadOfThrowing()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes>
                    <divisions>1</divisions>
                    <time><beats>4</beats><beat-type>4</beat-type></time>
                  </attributes>
                  <note default-x="10">
                    <pitch><step>C</step><octave>4</octave></pitch>
                    <duration>4</duration><type>whole</type>
                  </note>
                </measure>
                <measure number="2" width="83">
                  <backup><duration>12</duration></backup>
                </measure>
              </part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var score = new MusicXmlScoreReader().Read(stream, "recognized.mxl");

        Assert.Equal(2, score.Measures.Count);
        var phantomMeasure = score.Measures[1];
        Assert.Empty(phantomMeasure.Notes);
        Assert.Empty(phantomMeasure.Rests);
    }

    // Audiveris gives a whole-measure rest no default-x (it has no horizontal position: it fills the
    // measure), unlike every pitched note and ordinary rest it exports.
    [Fact]
    public void Normalize_WholeMeasureRestHasNoDefaultX_KeepsTheRestInsteadOfThrowing()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes>
                    <divisions>6</divisions>
                    <time><beats>4</beats><beat-type>4</beat-type></time>
                  </attributes>
                  <note>
                    <rest measure="yes" /><duration>24</duration><voice>1</voice>
                  </note>
                </measure>
                <measure number="2">
                  <note default-x="10">
                    <pitch><step>C</step><octave>4</octave></pitch>
                    <duration>24</duration><voice>1</voice><type>whole</type>
                  </note>
                </measure>
              </part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var score = new MusicXmlScoreReader().Read(stream, "recognized.mxl");

        Assert.Equal(2, score.Measures.Count);
        Assert.Empty(score.Measures[0].Notes);
        Assert.Single(score.Measures[0].Rests);
        Assert.Single(score.Measures[1].Notes);
    }

    [Fact]
    public void Normalize_WholeMeasureRestSharesMeasureWithFingeringTuplets_KeepsTheRestAndRebuildsTheTuplets()
    {
        byte[] source = CreateCompressedMusicXml("""
            <score-partwise>
              <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes>
                    <divisions>6</divisions>
                    <time><beats>4</beats><beat-type>4</beat-type></time>
                    <staves>2</staves>
                  </attributes>
                  <note>
                    <rest measure="yes" /><duration>24</duration><voice>1</voice><staff>1</staff>
                  </note>
                  <backup><duration>24</duration></backup>
                  <note default-x="10">
                    <pitch><step>C</step><octave>3</octave></pitch>
                    <duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff><notations><tuplet type="start" number="1" placement="below" /></notations>
                  </note>
                  <note default-x="20">
                    <pitch><step>D</step><octave>3</octave></pitch>
                    <duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff>
                  </note>
                  <note default-x="30">
                    <rest /><duration>4</duration><voice>5</voice><type>quarter</type>
                    <time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>
                    <staff>2</staff><notations><tuplet type="stop" number="1" /></notations>
                  </note>
                  <note default-x="40">
                    <pitch><step>E</step><octave>3</octave></pitch>
                    <duration>6</duration><voice>5</voice><type>quarter</type><staff>2</staff>
                  </note>
                </measure>
              </part>
            </score-partwise>
            """);

        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(source);
        using var stream = new MemoryStream(normalized);
        var score = new MusicXmlScoreReader().Read(stream, "recognized.mxl");

        var measure = Assert.Single(score.Measures);
        Assert.Single(measure.Rests, rest => rest.Staff == Staff.Treble);
        Assert.Single(measure.Rests, rest => rest.Staff == Staff.Bass);
        Assert.Equal(3, measure.Notes.Count(note => note.Staff == Staff.Bass));
        Assert.All(measure.Notes, note => Assert.Equal(Math.Floor(note.BeatOffset), note.BeatOffset));
        Assert.Single(measure.Notes, note => note.Fingering is not null);
    }

    private const string NewLine = "<print new-system=\"yes\"/>";

    // A misread key signature lowers every G of the staff until the next key: here bars 2 and 3 of the upper staff.
    [Fact]
    public void Normalize_KeyChangeAtALineStartOnOneStaff_RemovesItAndRestoresItsPitches()
    {
        Score score = NormalizeKeys(3,
            Bar(),
            Bar(start: NewLine + Key(2, staff: 1), upper: "G4 C5 G5", lower: "G3# D3"),
            Bar(start: NewLine, upper: "G4 F4"),
            Bar(start: NewLine + Key(3), upper: "G4#"));

        Assert.Equal([3, 3, 3, 3], ScoreKeys.GetKeyFifthsByMeasure(score));
        Assert.Equal(["G#4", "C5", "G#5", "G#3", "D3"], score.Measures[1].Notes.Select(note => note.Pitch.ToString()));
        Assert.Equal(["G#4", "F4"], score.Measures[2].Notes.Select(note => note.Pitch.ToString()));
        Assert.Equal(["G#4"], score.Measures[3].Notes.Select(note => note.Pitch.ToString()));
    }

    // A printed accidental holds for its whole bar on its own line or space, but for no other octave.
    [Fact]
    public void Normalize_FalseKeyChange_LeavesNotesWithAPrintedAccidental()
    {
        Score score = NormalizeKeys(-3, Bar(), Bar(start: NewLine + Key(-2, staff: 2), lower: "A2n A2 A3 B2b"));

        Assert.Equal([-3, -3], ScoreKeys.GetKeyFifthsByMeasure(score));
        Assert.Equal(["A2", "A2", "Ab3", "Bb2"], score.Measures[1].Notes.Select(note => note.Pitch.ToString()));
    }

    public static TheoryData<string, string[], int[]> RealKeyChanges => new()
    {
        { "both staves", [Bar(), Bar(start: NewLine + Key(2), upper: "G4")], [3, 2] },
        { "each staff", [Bar(), Bar(start: NewLine + Key(2, staff: 1) + Key(2, staff: 2), upper: "G4")], [3, 2] },
        { "other staff read a line later", [Bar(), Bar(start: NewLine + Key(2, staff: 1), upper: "G4"), Bar(start: NewLine + Key(2, staff: 2))], [3, 2, 2] },
        { "not at a line start", [Bar(), Bar(start: Key(2, staff: 1), upper: "G4")], [3, 2] },
        { "back to the opening key", [Bar(), Bar(start: NewLine + Key(0), upper: "G4"), Bar(start: NewLine + Key(3, staff: 1), upper: "G4#")], [3, 0, 3] },
    };

    [Theory]
    [MemberData(nameof(RealKeyChanges))]
    public void Normalize_KeyChangeThatIsNotClearlyFalse_KeepsIt(string change, string[] bars, int[] expectedKeys)
    {
        Score score = NormalizeKeys(3, bars);

        Assert.Equal(expectedKeys, ScoreKeys.GetKeyFifthsByMeasure(score));
        Assert.True(score.Measures[1].Notes.Single(note => note.Staff == Staff.Treble).Pitch == new Pitch(NoteLetter.G, 0, 4), change);
    }

    private static string Key(int fifths, int? staff = null) =>
        $"<attributes><key{(staff is null ? string.Empty : $" number=\"{staff}\"")}><fifths>{fifths}</fifths></key></attributes>";

    /// <summary>One bar for two staves. "G4#" sounds sharp without a printed sharp, and "A2n" has a printed natural.</summary>
    private static string Bar(string start = "", string upper = "", string lower = "")
    {
        string[] upperNotes = upper.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return $"<measure>{start}{string.Concat(upperNotes.Select(note => KeyNote(note, 1)))}" +
            $"{(upperNotes.Length == 0 ? string.Empty : $"<backup><duration>{upperNotes.Length}</duration></backup>")}" +
            $"{string.Concat(lower.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(note => KeyNote(note, 2)))}</measure>";
    }

    private static string KeyNote(string note, int staff)
    {
        string alter = note[^1] switch { '#' => "<alter>1</alter>", 'b' => "<alter>-1</alter>", _ => string.Empty };
        return $"<note><pitch><step>{note[0]}</step>{alter}<octave>{note[1]}</octave></pitch><duration>1</duration>" +
            $"<type>quarter</type>{(note[^1] == 'n' ? "<accidental>natural</accidental>" : string.Empty)}<staff>{staff}</staff></note>";
    }

    /// <summary>The bars as the app reads them, after an opening bar attribute block with the given key on both staves.</summary>
    private static Score NormalizeKeys(int openingFifths, params string[] bars)
    {
        string opening = $"<attributes><divisions>1</divisions><key><fifths>{openingFifths}</fifths></key>" +
            "<time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves></attributes>";
        string measures = string.Concat(bars);
        byte[] source = CreateCompressedMusicXml("<score-partwise><part-list><score-part id=\"P1\"><part-name>Piano</part-name>" +
            $"</score-part></part-list><part id=\"P1\">{measures.Insert("<measure>".Length, opening)}</part></score-partwise>");
        using var stream = new MemoryStream(new AudiverisMusicXmlNormalizer().Normalize(source));
        return new MusicXmlScoreReader().Read(stream, "recognized.mxl");
    }

    private static byte[] CreateCompressedMusicXml(string scoreXml)
    {
        const string containerXml = """
            <container>
              <rootfiles>
                <rootfile full-path="score.xml" media-type="application/vnd.recordare.musicxml+xml" />
              </rootfiles>
            </container>
            """;
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "META-INF/container.xml", containerXml);
            WriteEntry(archive, "score.xml", scoreXml);
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string contents)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(contents);
    }
}
