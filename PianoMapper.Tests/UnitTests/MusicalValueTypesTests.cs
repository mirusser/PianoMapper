using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class MusicalValueTypesTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(256)]
    public void NoteValueConstructor_UnsupportedDenominator_Throws(int denominator)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteValue(denominator));
    }

    [Theory]
    [InlineData(32, 0.125)]
    [InlineData(64, 0.0625)]
    [InlineData(128, 0.03125)]
    public void NoteValue_ShortValues_LastTheirFractionOfABeat(int denominator, double expectedBeats)
    {
        var noteValue = new NoteValue(denominator);

        Assert.Equal(expectedBeats, MusicalTime.GetBeats(noteValue, new TimeSignature(4, new NoteValue(4))), 12);
    }

    [Fact]
    public void NoteValueConstructor_NegativeDots_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteValue(4, -1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    public void NoteValueConstructor_NonPositiveTupletRatio_Throws(int tupletActualNotes, int tupletNormalNotes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteValue(
            8,
            tupletActualNotes: tupletActualNotes,
            tupletNormalNotes: tupletNormalNotes));
    }

    [Fact]
    public void NoteValueConstructor_NoTupletArguments_DefaultsToIdentityRatio()
    {
        var noteValue = new NoteValue(8);

        Assert.Equal(1, noteValue.TupletActualNotes);
        Assert.Equal(1, noteValue.TupletNormalNotes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void TempoConstructor_NonPositiveBeatsPerMinute_Throws(double beatsPerMinute)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Tempo(beatsPerMinute));
    }

    [Fact]
    public void TimeSignatureConstructor_NonPositiveNumerator_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeSignature(0, new NoteValue(4)));
    }

    [Fact]
    public void ScoreNoteConstructor_NoOctaveShift_DefaultsToZeroAndSupportsRecordCopy()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            MeasureIndex: 0,
            BeatOffset: 0,
            Staff.Treble);

        Assert.Equal(0, note.SoundingOctavesAboveNotated);

        var shiftedNote = note with { SoundingOctavesAboveNotated = 1 };

        Assert.Equal(1, shiftedNote.SoundingOctavesAboveNotated);
    }
}
