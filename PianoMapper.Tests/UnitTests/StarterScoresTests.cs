using System.Text.Json;
using System.Text.Json.Nodes;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;
using PianoMapper.Scores;
using PianoMapper.Web.Rendering;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Checks PianoMapper.Web/wwwroot/scores/starter-scores.json, which local-library.js copies into a new library: every score
/// in it must open like one the app saved itself.
/// </summary>
public sealed class StarterScoresTests
{
    private static readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task StarterScores_Opened_RunFromVeryEasyToVeryHard()
    {
        StarterScore[] starters = await ReadAsync();

        Assert.Equal(
            [
                ("Ode to Joy (very easy)", 8, 39),
                ("Beyer Op. 101 No. 38 (very easy)", 16, 88),
                ("Burgmüller Arabesque (medium)", 33, 285),
                ("Czerny Op. 299 No. 1 (hard)", 22, 392),
                ("Chopin Revolutionary Étude (very hard)", 84, 2105),
            ],
            starters.Select(starter => (starter.Title, starter.MeasureCount,
                starter.Open().Measures.Sum(measure => measure.Notes.Count))));
        Assert.All(starters, starter => Assert.Equal(starter.MeasureCount, starter.Open().Measures.Count));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task StarterScores_Rendered_KeepWrittenStaffAndPitch(int starterIndex)
    {
        Score score = (await ReadAsync())[starterIndex].Open();
        Assert.True(score.KeepsWrittenStaves);

        for (int first = 0; first < score.Measures.Count; first += 3)
        {
            GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
                score, first, visibleMeasureCount: 3, showNoteLabels: false, showFingerings: false,
                drawRests: true, drawTies: true);
            GrandStaffLine[] staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
            Assert.Equal(10, staffLines.Length);
            Assert.Equal(score.Measures.Skip(first).Take(3).Sum(measure => measure.Notes.Count), scene.Notes.Count);
            foreach (GrandStaffNote head in scene.Notes)
            {
                ScoreNoteAddress address = Assert.IsType<ScoreNoteAddress>(head.Address);
                ScoreNote written = score.Measures[address.MeasureIndex].Notes[address.NoteIndex];
                double[] lines = (written.Staff == Staff.Treble ? staffLines.Take(5) : staffLines.Skip(5))
                    .Select(line => line.Y0).Order().ToArray();
                double halfSpace = (lines[1] - lines[0]) / 2;
                int offset = GrandStaffLayout.GetStaffPosition(GrandStaffLayout.GetNotatedPitch(written), written.Staff)
                    .DiatonicOffset;
                double expected = lines[0] + offset * halfSpace;
                Assert.True(Math.Abs(expected - head.Y) < 0.00001,
                    $"{score.Title}, measure {address.MeasureIndex + 1}, {head.Label}: expected Y {expected}, got {head.Y}");
                if (written.Beams.Any(beam => beam.Number == 1) && head.HasStem)
                {
                    Assert.True(head.FlagCount == 0,
                        $"{score.Title}, measure {address.MeasureIndex + 1}, {head.Label}: a beamed stem retains a flag");
                }
            }
        }
    }

    [Fact]
    public async Task StarterScores_CzernyMeasureThirteen_UsesCompactTrebleStems()
    {
        Score score = (await ReadAsync())[3].Open();
        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 12, visibleMeasureCount: 3, showNoteLabels: false, showFingerings: false);
        double[] trebleLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Take(5).Select(line => line.Y0).Order().ToArray();
        double staffSpace = trebleLines[1] - trebleLines[0];
        GrandStaffNote[] group = scene.Notes.Where(head => head.Address is { MeasureIndex: 12, NoteIndex: < 4 }).ToArray();

        Assert.Equal(4, group.Length);
        Assert.All(group, head =>
        {
            Assert.True(head.HasStem);
            double stemEndY = Assert.IsType<double>(head.StemEndY);
            Assert.InRange((stemEndY - head.Y) / staffSpace, 2, 8);
        });
    }

    [Fact]
    public async Task StarterScores_Czerny_TrebleOctaveShiftsNeverApplyToBass()
    {
        StarterScore starter = (await ReadAsync())[3];
        Score score = starter.Open();
        Assert.All(score.Measures.SelectMany(measure => measure.Notes).Where(note => note.Staff == Staff.Bass),
            note => Assert.Equal(0, note.SoundingOctavesAboveNotated));

        var oldDocument = JsonNode.Parse(starter.Document.GetRawText())!.AsObject();
        oldDocument.Remove("keepsWrittenStaves");
        foreach (int measureIndex in new[] { 7, 8, 9, 17 })
        {
            foreach (JsonNode? note in oldDocument["measures"]![measureIndex]!["notes"]!.AsArray())
            {
                if (note!["staff"]!.GetValue<string>() == "bass")
                {
                    note["soundingOctavesAboveNotated"] = 1;
                }
            }
        }

        var record = new LocalScoreRecord(starter.Id, starter.Title, starter.MeasureCount, starter.UpdatedAt,
            starter.UpdatedAt, starter.DocumentVersion, oldDocument.ToJsonString(), 1);
        Assert.All(record.ToDetails().Score.Measures.SelectMany(measure => measure.Notes),
            note => Assert.Equal(score.Measures[note.MeasureIndex].Notes.First(written =>
                written.Pitch == note.Pitch && written.Staff == note.Staff && written.BeatOffset == note.BeatOffset)
                .SoundingOctavesAboveNotated, note.SoundingOctavesAboveNotated));
    }

    [Theory]
    [InlineData(3, ScoreTimeSymbol.Cut)]
    [InlineData(4, ScoreTimeSymbol.Common)]
    public async Task StarterScores_OpeningTimeSymbol_MatchesSource(int starterIndex, ScoreTimeSymbol symbol)
    {
        StarterScore starter = (await ReadAsync())[starterIndex];
        Assert.Equal(symbol, starter.Open().TimeSymbol);

        JsonObject legacyDocument = JsonNode.Parse(starter.Document.GetRawText())!.AsObject();
        legacyDocument.Remove("timeSymbol");
        var record = new LocalScoreRecord(starter.Id, starter.Title, starter.MeasureCount, starter.UpdatedAt,
            starter.UpdatedAt, starter.DocumentVersion, legacyDocument.ToJsonString(), 1);
        Assert.Equal(symbol, record.ToDetails().Score.TimeSymbol);
    }

    [Fact]
    public async Task StarterScores_ExistingLibraryRecords_KeepWrittenStaves()
    {
        foreach (StarterScore starter in await ReadAsync())
        {
            var legacyDocument = JsonNode.Parse(starter.Document.GetRawText())!.AsObject();
            legacyDocument.Remove("keepsWrittenStaves");
            var record = new LocalScoreRecord(starter.Id, starter.Title, starter.MeasureCount, starter.UpdatedAt,
                starter.UpdatedAt, starter.DocumentVersion, legacyDocument.ToJsonString(), 1);
            Assert.True((record with { Title = "Renamed" }).ToDetails().Score.KeepsWrittenStaves, starter.Title);
            Assert.False((record with { Id = Guid.Empty }).ToDetails().Score.KeepsWrittenStaves);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task StarterScores_ExportedToMusicXml_PreservePitchesOnsetsDurationsAndStaves(int starterIndex)
    {
        Score original = (await ReadAsync())[starterIndex].Open();
        using var stream = new MemoryStream(new MusicXmlScoreWriter().Write(original));
        MusicXmlReadResult result = new MusicXmlScoreReader().ReadWithWarnings(stream, original.Title + ".mxl");

        // The app supports printing tempo changes, but practice uses the opening tempo.
        Assert.All(result.Warnings, warning => Assert.Equal("tempo change (practice uses opening tempo)", warning.Construct));
        Assert.Equal(original.TimeSignature, result.Score.TimeSignature);
        Assert.Equal(original.KeyFifths, result.Score.KeyFifths);
        Assert.Equal(original.Measures.Count, result.Score.Measures.Count);
        for (int index = 0; index < original.Measures.Count; index++)
        {
            ScoreMeasure written = original.Measures[index];
            ScoreMeasure readBack = result.Score.Measures[index];
            static IEnumerable<(Pitch, NoteValue, double, Staff, bool, bool, BeamState, int)> Notes(ScoreMeasure measure) =>
                measure.Notes.OrderBy(note => note.Staff).ThenBy(note => note.BeatOffset)
                    .ThenBy(note => note.Pitch.MidiNumber)
                    .Select(note => (note.Pitch, note.NoteValue, Math.Round(note.BeatOffset, 6), note.Staff,
                        note.TiesToNext, note.IsChordContinuation, note.BeamState, note.SoundingOctavesAboveNotated));
            static IEnumerable<(NoteValue, double, Staff, bool)> Rests(ScoreMeasure measure) =>
                measure.Rests.OrderBy(rest => rest.Staff).ThenBy(rest => rest.BeatOffset)
                    .Select(rest => (rest.NoteValue, Math.Round(rest.BeatOffset, 6), rest.Staff, rest.IsMeasureRest));
            Assert.Equal(Notes(written), Notes(readBack));
            Assert.Equal(Rests(written), Rests(readBack));
            Assert.Equal(written.LeftBarline, readBack.LeftBarline);
            Assert.Equal(written.RightBarline, readBack.RightBarline);
        }
    }

    [Fact]
    public async Task StarterScores_ListedNewestFirst_KeepTheEasiestOnTop()
    {
        StarterScore[] starters = await ReadAsync();

        Assert.Equal(starters, starters.OrderByDescending(starter => starter.UpdatedAt));
        Assert.Equal(starters.Length, starters.DistinctBy(starter => starter.UpdatedAt).Count());
        Assert.Equal(starters.Length, starters.DistinctBy(starter => starter.Id).Count());
    }

    [Fact]
    public async Task StarterScores_Arabesque_RepeatsBothSectionsWithTheirEndings()
    {
        Score score = (await ReadAsync())[2].Open();

        IReadOnlyList<int> played = ScorePerformance.Create(score, score, 0, score.Measures.Count - 1).WrittenMeasures;

        Assert.Equal(
            [.. Enumerable.Range(1, 10), .. Enumerable.Range(3, 7), 11,
                .. Enumerable.Range(12, 16), .. Enumerable.Range(12, 15), .. Enumerable.Range(28, 6)],
            played.Select(measure => measure + 1));
    }

    /// <summary>What stands under the title above the staff. A work number the title has already is not stored once more.</summary>
    [Fact]
    public async Task StarterScores_Opened_HaveTheirWorkNumbersAndTheKeysTheyEndIn()
    {
        Assert.Equal(
            [
                (null, "C major"),
                (null, null),
                ("Op. 100 No. 2", "A minor"),
                (null, "C major"),
                ("Op. 10 No. 12", "C minor"),
            ],
            (await ReadAsync()).Select(starter => starter.Open()).Select(score => (score.WorkNumber, ScoreKey.FindName(score))));
    }

    /// <summary>
    /// Every starter score played right, but behind or ahead of the cursor the whole way: where the timing isn't graded each
    /// note is right, and where it is each one is late or early and nothing else.
    /// </summary>
    [Theory]
    [InlineData(0, Verdict.Correct)]
    [InlineData(0.4, Verdict.Late)]
    [InlineData(-0.45, Verdict.Early)]
    public async Task StarterScores_PlayedRightOffTheBeat_LoseOnlyTheirTiming(double beatsOff, Verdict expectedVerdict)
    {
        foreach (StarterScore starter in await ReadAsync())
        {
            Score score = starter.Open();
            TimeSpan anchor = TimeSpan.FromSeconds(10);
            IReadOnlyList<ScoreEvent> events = ScoreDerivation.Flatten(score);
            PerformedNote[] performed = [.. PlayEachKeyOnce(events, score.Tempo, anchor, beatsOff)];

            GradingResult Grade(NoteReadingMode mode) => Grader.Grade(
                events,
                score.Tempo,
                performed,
                anchor,
                TimeSpan.FromHours(1),
                GradingOptions.ForMode(mode, TimeSpan.FromMilliseconds(60)));

            Assert.All(Grade(NoteReadingMode.PitchAndHold).Events, graded => Assert.Equal(Verdict.Correct, graded.Verdict));
            Assert.All(Grade(NoteReadingMode.Off).Events, graded => Assert.Equal(expectedVerdict, graded.Verdict));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task StarterScores_Rendered_SlursClearTheNotesTheyCover(int starterIndex)
    {
        Score score = (await ReadAsync())[starterIndex].Open();
        for (int first = 0; first < score.Measures.Count; first += 5)
        {
            GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
                score, first, visibleMeasureCount: 5, showNoteLabels: false, showFingerings: false, drawRests: true, drawTies: true);
            double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble) * scene.VerticalFitScale;
            Staff GetStaff(GrandStaffNote note) =>
                score.Measures[note.Address!.Value.MeasureIndex].Notes[note.Address.Value.NoteIndex].Staff;
            foreach (GrandStaffSlur slur in scene.Slurs.Where(slur => slur.StartGrace is null && slur.StopGrace is null))
            {
                // One between two staves joins them, and does not keep to a side of the notes.
                Staff[] staves =
                [
                    .. new[] { (X: slur.X0, Y: slur.Y0), (X: slur.X1, Y: slur.Y1) }
                        .Select(end => scene.Notes.Where(note => note.X == end.X).MinBy(note => Math.Abs(note.Y - end.Y)))
                        .OfType<GrandStaffNote>()
                        .Select(GetStaff)
                        .Distinct(),
                ];
                foreach (GrandStaffNote note in scene.Notes.Where(note =>
                    staves.Length == 1 && GetStaff(note) == staves[0] && note.X > slur.X0 && note.X < slur.X1))
                {
                    double share = (note.X - slur.X0) / (slur.X1 - slur.X0);
                    int sign = slur.CurveDirection == StemDirection.Up ? 1 : -1;
                    double slurY = (sign * double.Lerp(slur.Y0, slur.Y1, share)) +
                        (staffSpace * (1 + (3 * share * (1 - share) * Math.Max(0.6, slur.HeightInStaffSpaces))));
                    Assert.True(
                        slurY > (sign * note.Y) + (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * staffSpace),
                        $"A slur runs through {note.Label} in measure {note.Address!.Value.MeasureIndex + 1}.");
                }
            }
        }
    }

    // As a piano is played: one press for a unison, and a key goes up just before it is struck again.
    private static IEnumerable<PerformedNote> PlayEachKeyOnce(
        IReadOnlyList<ScoreEvent> events,
        Tempo tempo,
        TimeSpan anchor,
        double beatsOff)
    {
        foreach (IGrouping<int, ScoreEvent> key in events.GroupBy(scoreEvent => scoreEvent.Pitch.MidiNumber))
        {
            ScoreEvent[] presses =
            [
                .. key.GroupBy(scoreEvent => Math.Round(scoreEvent.OnsetBeats, 6))
                    .OrderBy(unison => unison.Key)
                    .Select(unison => unison.MaxBy(scoreEvent => scoreEvent.DurationBeats)!),
            ];
            for (int index = 0; index < presses.Length; index++)
            {
                double end = presses[index].OnsetBeats + presses[index].DurationBeats;
                double nextOnset = index + 1 < presses.Length ? presses[index + 1].OnsetBeats : double.MaxValue;
                yield return PerformedNote.Completed(
                    presses[index].Pitch,
                    anchor + MusicalTime.BeatsToDuration(presses[index].OnsetBeats + beatsOff, tempo),
                    anchor + MusicalTime.BeatsToDuration(Math.Min(end, nextOnset - 0.05) + beatsOff, tempo));
            }
        }
    }

    private static async Task<StarterScore[]> ReadAsync()
    {
        await using FileStream file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "starter-scores.json"));
        return (await JsonSerializer.DeserializeAsync<StarterScore[]>(file, jsonOptions))!;
    }

    private sealed record StarterScore(
        Guid Id, string Title, int MeasureCount, DateTimeOffset UpdatedAt, int DocumentVersion, JsonElement Document)
    {
        internal Score Open() => ScoreDocumentSerializer.Deserialize(Title, Document.GetRawText(), DocumentVersion);
    }
}
