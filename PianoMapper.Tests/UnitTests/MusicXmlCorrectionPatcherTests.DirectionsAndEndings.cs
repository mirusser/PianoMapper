using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed partial class MusicXmlCorrectionPatcherTests
{
    [Fact]
    public void Apply_MissingMeterAndPickup_RepairsMeasureLengthsWithoutChangingNotes()
    {
        byte[] baseline = Score("""
            <measure number="1"><attributes><divisions>2</divisions></attributes>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note></measure>
            <measure number="2"><note><pitch><step>D</step><octave>4</octave></pitch><duration>6</duration><type>half</type><dot/></note></measure>
            """);
        string review = Review("""
            {"kind":"measureTiming","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"beats":null,"beatType":null,"implicit":false},"new":{"beats":3,"beatType":4,"implicit":true},"explanation":"Printed 3/4 and quarter-note pickup"}
            """);

        Score result = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review));

        Assert.Equal(new TimeSignature(3, new NoteValue(4)), result.TimeSignature);
        Assert.Equal(1d, result.Measures[0].LengthInBeats);
        Assert.Equal(1d, ScoreDerivation.Flatten(result)[1].OnsetBeats);
        Assert.Equal(3d, ScoreDerivation.Flatten(result)[1].DurationBeats);
    }

    [Fact]
    public void Apply_MeterTooShortForFollowingMeasure_RejectsReview()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>half</type></note></measure>
            <measure number="2"><note><pitch><step>D</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note></measure>
            """);
        string review = Review("""
            {"kind":"measureTiming","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"beats":4,"beatType":4,"implicit":false},"new":{"beats":3,"beatType":4,"implicit":false},"explanation":"Wrong meter"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.InvalidTiming);
    }
    [Fact]
    public void Apply_OpeningDirectionsAndRhythmChanges_AppliesBothWithoutMovingOriginalDirections()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
              <direction><direction-type><words>Allegro</words></direction-type></direction>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
              <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
              <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
              <note><pitch><step>F</step><octave>4</octave></pitch><duration>2</duration><type>quarter</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"openingTempo","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":80,"explanation":"Tempo"},
            {"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Pedal"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":1,"type":"eighth","dots":0},"explanation":"Eighth"},
            {"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":3,"type":"quarter","dots":1},"explanation":"Dotted quarter"}
            """);

        Score score = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review));

        Assert.Equal(80, score.Tempo.BeatsPerMinute);
        Assert.Equal(0.5, score.Measures[0].Notes[1].BeatOffset);
        Assert.Equal(0, Assert.Single(score.Measures[0].Directions!, direction => direction.Kind == ScoreDirectionKind.Words).BeatOffset);
        Assert.Contains(score.Measures[0].Directions!, direction => direction.Kind == ScoreDirectionKind.PedalStart && direction.BeatOffset == 0);
    }

    [Fact]
    public void Apply_OpeningTempoAndPedal_AddsPlayableTempoAndPrintedDirections()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            """);
        string review = Review("""
            {"kind":"openingTempo","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":80,"explanation":"Tempo"},
            {"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Pedal"}
            """);

        Score score = ReadScore(new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review));

        Assert.Equal(80, score.Tempo.BeatsPerMinute);
        Assert.Contains(score.Measures[0].Directions!, direction => direction.Kind == ScoreDirectionKind.Metronome && direction.BeatOffset == 0);
        Assert.Contains(score.Measures[0].Directions!, direction => direction.Kind == ScoreDirectionKind.PedalStart && direction.BeatOffset == 0);
    }

    [Fact]
    public void Apply_EndingNumber_UpdatesMatchingStartAndStop()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<barline location="left"><ending number="1" type="start"/></barline>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            <measure number="2"><note><pitch><step>D</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
              <barline location="right"><ending number="1" type="discontinue"/></barline>
            </measure>
            """);
        string review = Review("""
            {"kind":"ending","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"number":1,"endMeasureIndex":1},"new":2,"explanation":"Second ending"}
            """);

        byte[] result = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review);
        XElement[] endings = MusicXmlArchive.Open(result).Score.Descendants("ending").ToArray();

        Assert.Equal(["2", "2"], endings.Select(ending => ending.Attribute("number")!.Value));
        Assert.Equal(["start", "discontinue"], endings.Select(ending => ending.Attribute("type")!.Value));
        Assert.Equal("2", ReadScore(result).Measures[0].LeftBarline!.Ending!.Numbers);
    }

    [Theory]
    [InlineData("<direction><sound tempo=\"120\"/></direction>", "openingTempo", "80")]
    [InlineData("<direction><direction-type><pedal type=\"start\"/></direction-type></direction>", "openingPedal", "1")]
    public void Apply_ExistingOpeningDirection_RejectsRatherThanDuplicating(string existing, string kind, string value)
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}{existing}
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
            </measure>
            """);
        string review = Review($$"""
            {"kind":"{{kind}}","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":{{value}},"explanation":"Add mark"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.StaleValue);
    }

    [Fact]
    public void Apply_StaleEndingStop_RejectsWholeReview()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<barline location="left"><ending number="1" type="start"/></barline>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
              <barline location="right"><ending number="2" type="stop"/></barline>
            </measure>
            """);
        string review = Review("""
            {"kind":"ending","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"number":1,"endMeasureIndex":0},"new":2,"explanation":"Second ending"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.StaleValue);
    }

    [Fact]
    public void Apply_DuplicateEndingStop_RejectsWholeReview()
    {
        byte[] baseline = Score($"""
            <measure number="1">{FourFour}<barline location="left"><ending number="1" type="start"/></barline>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>8</duration><type>whole</type></note>
              <barline location="right"><ending number="1" type="stop"/><ending number="1" type="stop"/></barline>
            </measure>
            """);
        string review = Review("""
            {"kind":"ending","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"number":1,"endMeasureIndex":0},"new":2,"explanation":"Second ending"}
            """);

        AssertRejected(baseline, review, ScoreCorrectionRejection.StaleValue);
    }
}
