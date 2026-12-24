using System.Text;
using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// The repeat signs of a score: which barlines get one, and the room the notes beside them make.
public sealed partial class GrandStaffSceneBuilderTests
{
    private static readonly ScoreBarline forwardRepeat = new(Repeat: ScoreRepeatDirection.Forward);
    private static readonly ScoreBarline backwardRepeat = new(Repeat: ScoreRepeatDirection.Backward);

    private static ScoreMeasure BarlineMeasure(
        int measureIndex,
        ScoreBarline? left = null,
        ScoreBarline? right = null,
        IReadOnlyList<ScoreNote>? notes = null) =>
        new(
            notes?.Select(note => note with { MeasureIndex = measureIndex }).ToArray()
                ?? [QuarterAt(NoteLetter.C, 0, measureIndex)],
            [],
            LeftBarline: left,
            RightBarline: right);

    private static Score BarlineScore(params ScoreMeasure[] measures) =>
        new("barlines", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

    /// <summary>
    /// The 68 measures of "I Hope You Die" as the reader stores them: six repeated sections, three of them with a first and a
    /// second ending, and the stray styles of the recognized file (a "final" style opens measure 41). Measure numbers count
    /// from 1, as in the printed score.
    /// </summary>
    private static Score ReferenceStructureScore(Func<int, IReadOnlyList<ScoreNote>>? getNotes = null)
    {
        var lefts = new Dictionary<int, ScoreBarline>();
        var rights = new Dictionary<int, ScoreBarline>();
        foreach (int measure in new[] { 11, 18, 37, 42, 54, 59 })
        {
            lefts[measure] = forwardRepeat;
        }

        foreach (int measure in new[] { 14, 21, 40, 45, 57, 62 })
        {
            rights[measure] = backwardRepeat with { Style = ScoreBarlineStyle.Final };
        }

        foreach (int measure in new[] { 14, 40, 57 })
        {
            lefts[measure] = new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start));
            rights[measure] = rights[measure] with { Ending = new ScoreEnding("1", ScoreEndingType.Stop) };
        }

        foreach (int measure in new[] { 15, 41, 58 })
        {
            lefts[measure] = new ScoreBarline(
                measure == 41 ? ScoreBarlineStyle.Final : ScoreBarlineStyle.Regular,
                Ending: new ScoreEnding("2", ScoreEndingType.Start));
            rights[measure] = new ScoreBarline(Ending: new ScoreEnding("2", ScoreEndingType.Discontinue));
        }

        rights[17] = new ScoreBarline();
        rights[36] = new ScoreBarline();
        rights[68] = new ScoreBarline(ScoreBarlineStyle.Final);
        return BarlineScore(Enumerable.Range(1, 68)
            .Select(measure => BarlineMeasure(
                measure - 1,
                lefts.GetValueOrDefault(measure),
                rights.GetValueOrDefault(measure),
                getNotes?.Invoke(measure)))
            .ToArray());
    }

    private static bool IsRepeatSign(GrandStaffLine line) => line.Kind is
        GrandStaffLineKind.RepeatForward or GrandStaffLineKind.RepeatBackward or GrandStaffLineKind.RepeatBoth;

    /// <summary>What stands at each boundary of a window, from its opening barline on (the staves' own left line left out).</summary>
    private static GrandStaffLineKind[] BoundaryKinds(GrandStaffScene scene) =>
        scene.Lines
            .Where(line => line.X0 > -0.9 &&
                (line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline || IsRepeatSign(line)))
            .OrderBy(line => line.X0)
            .Select(line => line.Kind)
            .ToArray();

    [Fact]
    public void BuildScore_RepeatedSection_ReplacesItsBarlinesWithRepeatSigns()
    {
        var score = BarlineScore(
            BarlineMeasure(0),
            BarlineMeasure(1, left: forwardRepeat),
            BarlineMeasure(2, right: backwardRepeat),
            BarlineMeasure(3));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 4);

        Assert.Equal(
            [
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.RepeatForward,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.RepeatBackward,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.FinalBarline,
            ],
            BoundaryKinds(scene));
        var plain = GrandStaffSceneBuilder.BuildScore(
            BarlineScore([.. Enumerable.Range(0, 4).Select(index => BarlineMeasure(index))]),
            firstVisibleMeasure: 0,
            visibleMeasureCount: 4);
        Assert.Equal(
            plain.Lines.Where(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline)
                .Select(line => line with { Kind = GrandStaffLineKind.Barline }),
            scene.Lines.Where(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline || IsRepeatSign(line))
                .Select(line => line with { Kind = GrandStaffLineKind.Barline }));
    }

    [Fact]
    public void BuildScore_SectionEndsWhereTheNextBegins_DrawsOneSignForBoth()
    {
        var score = BarlineScore(
            BarlineMeasure(0, right: backwardRepeat),
            BarlineMeasure(1, left: forwardRepeat));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Equal(
            [
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.RepeatBoth,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.FinalBarline,
            ],
            BoundaryKinds(scene));
    }

    [Fact]
    public void BuildScore_SectionsMeetAtARowBreak_EndsOneRowAndOpensTheNext()
    {
        var score = BarlineScore(
            BarlineMeasure(0, right: backwardRepeat),
            BarlineMeasure(1, left: forwardRepeat));

        var firstRow = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1);
        var secondRow = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1);

        Assert.Equal([GrandStaffLineKind.Barline, GrandStaffLineKind.RepeatBackward], BoundaryKinds(firstRow));
        Assert.Equal(
            [GrandStaffLineKind.RepeatForward, GrandStaffLineKind.Barline, GrandStaffLineKind.FinalBarline],
            BoundaryKinds(secondRow));
    }

    [Fact]
    public void BuildScore_RowOpensAfterABackwardRepeat_OpensWithAPlainBarline()
    {
        var score = BarlineScore(
            BarlineMeasure(0, right: backwardRepeat),
            BarlineMeasure(1),
            BarlineMeasure(2));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1);

        Assert.Equal([GrandStaffLineKind.Barline, GrandStaffLineKind.Barline], BoundaryKinds(scene));
    }

    [Fact]
    public void BuildScore_RowEndsBeforeAForwardRepeat_EndsWithAPlainBarline()
    {
        var score = BarlineScore(BarlineMeasure(0), BarlineMeasure(1, left: forwardRepeat));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1);

        Assert.Equal([GrandStaffLineKind.Barline, GrandStaffLineKind.Barline], BoundaryKinds(scene));
    }

    [Fact]
    public void BuildScore_ScoreEndsWithABackwardRepeat_DrawsItInsteadOfTheFinalDoubleBarline()
    {
        var score = BarlineScore(BarlineMeasure(0, right: backwardRepeat with { Style = ScoreBarlineStyle.Final }));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1);

        Assert.Equal([GrandStaffLineKind.Barline, GrandStaffLineKind.RepeatBackward], BoundaryKinds(scene));
    }

    [Fact]
    public void BuildScore_OpeningRepeatSign_StandsAtTheRowsOpeningBarline()
    {
        var plain = GrandStaffSceneBuilder.BuildScore(BarlineScore(BarlineMeasure(0)), firstVisibleMeasure: 0);
        var repeated = GrandStaffSceneBuilder.BuildScore(
            BarlineScore(BarlineMeasure(0, left: forwardRepeat)),
            firstVisibleMeasure: 0);

        GrandStaffLine sign = repeated.Lines.Single(IsRepeatSign);
        GrandStaffLine barline = plain.Lines.First(line => line.Kind == GrandStaffLineKind.Barline && line.X0 > -0.9);
        Assert.Equal(barline with { Kind = GrandStaffLineKind.RepeatForward }, sign);
    }

    public static TheoryData<ScoreBarline?, ScoreBarline?> BarlinesWithoutARepeatSign() => new()
    {
        { new ScoreBarline(ScoreBarlineStyle.Double), new ScoreBarline(ScoreBarlineStyle.Double) },
        { new ScoreBarline(ScoreBarlineStyle.Final), new ScoreBarline(ScoreBarlineStyle.Final) },
        { new ScoreBarline(Fermata: ScoreFermata.Upright), new ScoreBarline(Fermata: ScoreFermata.Upright) },
        { new ScoreBarline(Mark: ScoreBarlineMark.Segno), new ScoreBarline(Mark: ScoreBarlineMark.Coda) },
        // A repeat on the wrong side of its measure is not one a reader of the score would see.
        { backwardRepeat, forwardRepeat },
    };

    [Theory]
    [MemberData(nameof(BarlinesWithoutARepeatSign))]
    public void BuildScore_BarlineWithoutAProperRepeat_DrawsNothingNew(ScoreBarline? left, ScoreBarline? right)
    {
        ScoreMeasure[] plainMeasures = [.. Enumerable.Range(0, 3).Select(index => BarlineMeasure(index))];
        ScoreMeasure[] measures = [.. plainMeasures.Select(measure => measure with { LeftBarline = left, RightBarline = right })];

        var scene = GrandStaffSceneBuilder.BuildScore(BarlineScore(measures), firstVisibleMeasure: 0, visibleMeasureCount: 3);

        var plain = GrandStaffSceneBuilder.BuildScore(BarlineScore(plainMeasures), firstVisibleMeasure: 0, visibleMeasureCount: 3);
        Assert.Equal(plain.Lines, scene.Lines);
        Assert.Equal(plain.Glyphs, scene.Glyphs);
        Assert.Equal(plain.Notes, scene.Notes);
    }

    [Fact]
    public void BuildScore_ReferenceStructure_DrawsExactlyItsTwelveRepeatSigns()
    {
        var score = ReferenceStructureScore();

        var signs = new List<(int FirstMeasure, GrandStaffLineKind Kind, double Boundary)>();
        for (int first = 0; first < score.Measures.Count; first += GrandStaffLayout.DefaultVisibleMeasureCount)
        {
            var scene = GrandStaffSceneBuilder.BuildScore(score, first);
            double measureWidth = (GrandStaffLayout.ScoreX1 - GrandStaffLayout.ScoreX0) / GrandStaffLayout.DefaultVisibleMeasureCount;
            signs.AddRange(scene.Lines.Where(IsRepeatSign).Select(line =>
                (first, line.Kind, Math.Round((line.X0 - GrandStaffLayout.ScoreX0) / measureWidth))));
            Assert.Equal(
                first + GrandStaffLayout.DefaultVisibleMeasureCount >= score.Measures.Count ? 1 : 0,
                scene.Lines.Count(line => line.Kind == GrandStaffLineKind.FinalBarline));
        }

        // A forward sign stands at the start of its measure, a backward one at the end: boundary n is the end of measure n.
        Assert.Equal(
            new[] { 11, 18, 37, 42, 54, 59 }.Select(measure => measure - 1),
            signs.Where(sign => sign.Kind == GrandStaffLineKind.RepeatForward).Select(sign => sign.FirstMeasure + (int)sign.Boundary));
        Assert.Equal(
            [14, 21, 40, 45, 57, 62],
            signs.Where(sign => sign.Kind == GrandStaffLineKind.RepeatBackward).Select(sign => sign.FirstMeasure + (int)sign.Boundary));
        Assert.Equal(12, signs.Count);
    }

    [Fact]
    public void BuildScore_RecognizedBarlineStyles_DrawsOnlyTheRepeatSigns()
    {
        // Measures 36-42 of the reference piece: the heavy line of each sign is described on both sides of its barline, and
        // what closes the first ending is repeated as a "final" barline that opens the second.
        (string Left, string Right)[] barlines =
        [
            ("", "<bar-style>heavy-light</bar-style>"),
            ("<bar-style>heavy-light</bar-style><repeat direction=\"forward\"/>", ""),
            ("", ""),
            ("", ""),
            ("<bar-style>regular</bar-style><ending number=\"1\" type=\"start\"/>",
                "<bar-style>light-heavy</bar-style><ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/>"),
            ("<bar-style>light-heavy</bar-style><ending number=\"2\" type=\"start\"/>",
                "<bar-style>regular</bar-style><ending number=\"2\" type=\"discontinue\"/>"),
            ("<bar-style>heavy-light</bar-style><repeat direction=\"forward\"/>", ""),
        ];
        string Barline(string location, string content) =>
            content.Length == 0 ? "" : $"<barline location=\"{location}\">{content}</barline>";
        var measures = new StringBuilder();
        for (int index = 0; index < barlines.Length; index++)
        {
            string attributes = index == 0
                ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>"
                : "";
            measures.Append(
                $"<measure number=\"{index + 36}\">{Barline("left", barlines[index].Left)}{attributes}" +
                "<note><pitch><step>C</step><octave>5</octave></pitch><duration>4</duration><type>whole</type></note>" +
                $"{Barline("right", barlines[index].Right)}</measure>");
        }

        string xml =
            "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>" +
            $"<part id=\"P1\">{measures}</part></score-partwise>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        Score score = new MusicXmlScoreReader().Read(stream, "repeats.musicxml");

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 7);

        Assert.Equal(
            [
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.RepeatForward,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.RepeatBackward,
                GrandStaffLineKind.RepeatForward,
                GrandStaffLineKind.Barline,
                GrandStaffLineKind.FinalBarline,
            ],
            BoundaryKinds(scene));
    }

    // The smallest score canvas, 928 x 240, where canvas.js shows 446 px per scene-X unit and a staff space is 7.53 px. The
    // sign's sizes are the engraved ones canvas.js draws (a thin line and a dot never smaller than 1.5 px and 2 px).
    private const double SignCanvasPixelsPerUnit = 446;
    private const double SignStaffSpacePixels = 0.0738 * 102;
    private const double HeadHalfWidthPixels = 0.6 * SignStaffSpacePixels;
    private const double OneSidedSignPixels = ((0.6 + 0.45 + 0.57) * SignStaffSpacePixels) + 1.5 + 2;
    private const double TwoSidedSignPixels = ((0.6 + (2 * (0.45 + 0.57))) * SignStaffSpacePixels) + (2 * (1.5 + 2));
    // What a first head keeps from the sign: its axis starts at the sign's edge, so only the 2 px that a head always stands
    // right of its own beat (0.0146 is half a head and 2 px). The engraved score has 2.2.
    private const double SignAirPixels = (0.0146 * SignCanvasPixelsPerUnit) - HeadHalfWidthPixels;
    private const double SignPixelTolerance = 0.5;

    private static double SignPixelX(double sceneX) => 18 + ((sceneX + 1) * SignCanvasPixelsPerUnit);

    /// <summary>The left and right edge of a drawn repeat sign, in pixels, the way canvas.js places it.</summary>
    private static (double Left, double Right) SignSpan(GrandStaffLine sign)
    {
        double width = sign.Kind == GrandStaffLineKind.RepeatBoth ? TwoSidedSignPixels : OneSidedSignPixels;
        double x = SignPixelX(sign.X0);
        double left = sign.X0 < GrandStaffLayout.ScoreX0 + 1e-6 ? x : x - (width / 2);
        left = Math.Min(left, SignPixelX(0.96) - width);
        return (left, left + width);
    }

    /// <summary>A measure filled with one note value, beamed by the beat when it has flags.</summary>
    private static ScoreNote[] RunNotes(int denominator)
    {
        int perBeat = denominator / 4;
        int beamCount = denominator switch { 8 => 1, 16 => 2, _ => 0 };
        return
        [
            .. Enumerable.Range(0, denominator).Select(index => new ScoreNote(
                new Pitch(NoteLetter.B, 0, 4),
                new NoteValue(denominator),
                0,
                index * 4.0 / denominator,
                Staff.Treble)
            {
                Beams =
                [
                    .. Enumerable.Range(1, beamCount).Select(level => new ScoreBeam(
                        level,
                        index % perBeat == 0
                            ? ScoreBeamKind.Begin
                            : index % perBeat == perBeat - 1 ? ScoreBeamKind.End : ScoreBeamKind.Continue)),
                ],
            }),
        ];
    }

    /// <summary>
    /// Three measures of the same notes, with a repeat sign of the given kind before (1) and after (2) the middle one, in a
    /// window that shows as many measures per row as asked.
    /// </summary>
    private static (GrandStaffScene Scene, GrandStaffScene Plain, GrandStaffNote[] Notes, GrandStaffNote[] PlainNotes) SignedMeasure(
        IReadOnlyList<ScoreNote> notes,
        GrandStaffLineKind? before,
        GrandStaffLineKind? after,
        int perRow = 5,
        int firstVisibleMeasure = 0)
    {
        bool Ends(GrandStaffLineKind? kind) => kind is GrandStaffLineKind.RepeatBackward or GrandStaffLineKind.RepeatBoth;
        bool Starts(GrandStaffLineKind? kind) => kind is GrandStaffLineKind.RepeatForward or GrandStaffLineKind.RepeatBoth;
        var score = BarlineScore(
            BarlineMeasure(0, right: Ends(before) ? backwardRepeat : null, notes: notes),
            BarlineMeasure(1, Starts(before) ? forwardRepeat : null, Ends(after) ? backwardRepeat : null, notes),
            BarlineMeasure(2, left: Starts(after) ? forwardRepeat : null, notes: notes));
        var plainScore = score with
        {
            Measures = [.. score.Measures.Select(measure => measure with { LeftBarline = null, RightBarline = null })],
        };
        GrandStaffScene Build(Score built) => GrandStaffSceneBuilder.BuildScore(
            built, firstVisibleMeasure, visibleMeasureCount: perRow, drawRests: true, drawTies: true);
        GrandStaffNote[] MiddleNotes(GrandStaffScene scene) =>
            [.. scene.Notes.Where(note => note.Address!.Value.MeasureIndex == 1).OrderBy(note => note.ScoreOnsetBeats)];
        var (signed, plain) = (Build(score), Build(plainScore));
        return (signed, plain, MiddleNotes(signed), MiddleNotes(plain));
    }

    [Theory]
    [InlineData(GrandStaffLineKind.RepeatForward)]
    [InlineData(GrandStaffLineKind.RepeatBackward)]
    [InlineData(GrandStaffLineKind.RepeatBoth)]
    public void BuildScore_MeasureAfterARepeatSign_StartsItsNotesClearOfIt(GrandStaffLineKind kind)
    {
        var (scene, _, notes, plainNotes) = SignedMeasure(RunNotes(4), before: kind, after: null);

        double air = SignPixelX(notes[0].X) - HeadHalfWidthPixels - SignSpan(scene.Lines.Single(IsRepeatSign)).Right;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
        Assert.True(notes[0].X > plainNotes[0].X);
    }

    [Fact]
    public void BuildScore_RepeatSignOpensTheRow_FirstNoteStandsClearOfIt()
    {
        var (scene, _, notes, _) = SignedMeasure(
            RunNotes(4), before: GrandStaffLineKind.RepeatForward, after: null, firstVisibleMeasure: 1);

        double air = SignPixelX(notes[0].X) - HeadHalfWidthPixels - SignSpan(scene.Lines.Single(IsRepeatSign)).Right;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BuildScore_FirstNoteAfterARepeatSignPrintsAnAccidental_AccidentalStandsClearOfIt(int firstVisibleMeasure)
    {
        ScoreNote[] notes = RunNotes(4);
        notes[0] = notes[0] with { Pitch = new Pitch(NoteLetter.B, -1, 4), Accidental = ScoreAccidental.Flat };

        var (scene, _, _, _) = SignedMeasure(
            notes, before: GrandStaffLineKind.RepeatForward, after: null, firstVisibleMeasure: firstVisibleMeasure);

        // A sharp's ink, the widest of the single signs, reaches 3.6 px left of its centre on this canvas.
        GrandStaffLine sign = scene.Lines.Single(IsRepeatSign);
        double accidentalLeft = SignPixelX(scene.Glyphs
            .First(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental && glyph.X > sign.X0).X) - 3.6;
        Assert.True(
            accidentalLeft >= SignSpan(sign).Right + 1,
            $"The accidental starts {accidentalLeft - SignSpan(sign).Right:F1} px right of the sign.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void BuildScore_KeyChangesAtARepeatSign_DrawsTheSignThenTheNewSignatureThenTheNotes(int perRow)
    {
        // G is the same note in both keys, so it prints no accidental of its own.
        ScoreNote[] notes = [QuarterAt(NoteLetter.G, 0, 0)];
        ScoreMeasure[] Measures(ScoreBarline? left) =>
        [
            BarlineMeasure(0),
            BarlineMeasure(1, left, notes: notes) with { KeyFifths = 2 },
            BarlineMeasure(2),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(
            BarlineScore(Measures(forwardRepeat)), firstVisibleMeasure: 0, visibleMeasureCount: perRow);

        var plain = GrandStaffSceneBuilder.BuildScore(
            BarlineScore(Measures(null)), firstVisibleMeasure: 0, visibleMeasureCount: perRow);
        double[] keyXs = [.. KeySignatureGlyphs(scene).Select(glyph => glyph.X).Distinct().Order()];
        double[] plainKeyXs = [.. KeySignatureGlyphs(plain).Select(glyph => glyph.X).Distinct().Order()];
        double signRight = SignSpan(scene.Lines.Single(IsRepeatSign)).Right;
        // A sharp of a key signature reaches 3.6 px to each side, and its thickening outline 0.4 px more.
        double air = SignPixelX(keyXs[0]) - 4 - signRight;
        Assert.True(air > 0, $"{perRow} per row: the signature starts {air:F1} px right of the sign.");
        double shift = keyXs[0] - plainKeyXs[0];
        Assert.Equal(plainKeyXs[1] + shift, keyXs[1], precision: 9);
        Assert.Equal(plain.Notes[1].X + shift, scene.Notes[1].X, precision: 6);
    }

    [Theory]
    [InlineData(GrandStaffLineKind.RepeatBackward)]
    [InlineData(GrandStaffLineKind.RepeatForward)]
    [InlineData(GrandStaffLineKind.RepeatBoth)]
    public void BuildScore_SixteenthsBeforeARepeatSign_MoveOnlyAsFarAsTheyLack(GrandStaffLineKind kind)
    {
        var (scene, _, notes, plainNotes) = SignedMeasure(RunNotes(16), before: null, after: kind);

        double air = SignSpan(scene.Lines.Single(IsRepeatSign)).Left - SignPixelX(notes[^1].X) - HeadHalfWidthPixels;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
        Assert.Equal(plainNotes[0].X, notes[0].X);
    }

    [Fact]
    public void BuildScore_SixteenthsBeforeARepeatSignAtTheRowsEnd_StandClearOfItAndOfTheStaffsEnd()
    {
        var score = BarlineScore([
            .. Enumerable.Range(0, 5).Select(index => BarlineMeasure(
                index, right: index == 4 ? backwardRepeat : null, notes: RunNotes(16))),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 5);

        // This sign cannot stand in the middle of its boundary, so it takes twice as much of the measure.
        double air = SignSpan(scene.Lines.Single(IsRepeatSign)).Left - SignPixelX(scene.Notes[^1].X) - HeadHalfWidthPixels;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
    }

    [Fact]
    public void BuildScore_SixteenthsBetweenRepeatSigns_StandClearOfBoth()
    {
        var (scene, _, notes, _) = SignedMeasure(
            RunNotes(16), before: GrandStaffLineKind.RepeatBoth, after: GrandStaffLineKind.RepeatBoth);

        GrandStaffLine[] signs = [.. scene.Lines.Where(IsRepeatSign).OrderBy(line => line.X0)];
        double startAir = SignPixelX(notes[0].X) - HeadHalfWidthPixels - SignSpan(signs[0]).Right;
        double endAir = SignSpan(signs[1]).Left - SignPixelX(notes[^1].X) - HeadHalfWidthPixels;
        Assert.InRange(startAir, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
        Assert.InRange(endAir, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
    }

    [Fact]
    public void BuildScore_RestBeforeARepeatSign_StandsClearOfIt()
    {
        ScoreMeasure measure = BarlineMeasure(4, right: backwardRepeat, notes: RunNotes(16)[..15]) with
        {
            Rests = [new ScoreRest(new NoteValue(16), 4, 3.75, Staff.Treble)],
        };
        var score = BarlineScore([.. Enumerable.Range(0, 4).Select(index => BarlineMeasure(index)), measure]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: true);

        GrandStaffGlyph rest = scene.Glyphs.Single(glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        double air = SignSpan(scene.Lines.Single(IsRepeatSign)).Left - SignPixelX(rest.X) - HeadHalfWidthPixels;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
    }

    [Theory]
    [InlineData(NoteLetter.F, 4, true)]
    [InlineData(NoteLetter.D, 5, false)]
    public void BuildScore_LastNoteHasNoFlagPastItsHead_MovesOnlyAsFarAsItsHeadLacks(NoteLetter letter, int octave, bool isBeamed)
    {
        // A beamed note draws no flag, and the flag of a down stem (canvas.js: 0.51 staff space left of the head's centre, 1 px
        // of stem, then 0.83 staff space of flag) ends 0.32 staff space and 1 px right of the centre, inside the head's 0.6.
        ScoreNote[] notes =
        [
            .. RunNotes(16).Select(note => note with
            {
                Pitch = new Pitch(letter, 0, octave),
                Beams = isBeamed ? note.Beams : [],
            }),
        ];

        var (scene, _, drawn, _) = SignedMeasure(notes, before: null, after: GrandStaffLineKind.RepeatBackward);

        Assert.Equal(isBeamed, drawn[^1].FlagCount == 0);
        Assert.Equal(isBeamed ? StemDirection.Up : StemDirection.Down, drawn[^1].StemDirection);
        double air = SignSpan(scene.Lines.Single(IsRepeatSign)).Left - SignPixelX(drawn[^1].X) - HeadHalfWidthPixels;
        Assert.InRange(air, SignAirPixels - SignPixelTolerance, SignAirPixels + SignPixelTolerance);
    }

    [Fact]
    public void BuildScore_RepeatSignsAroundAKeyChangeWithAnAccidentalInARowOfTwelve_KeepTheNotesInOrderInsideTheMeasure()
    {
        // The signature and the accidental already leave this measure hardly any room for its notes.
        ScoreNote[] notes = [.. RunNotes(4)];
        notes[0] = notes[0] with { Pitch = new Pitch(NoteLetter.C, 0, 5) };
        var score = BarlineScore(
            BarlineMeasure(0, right: backwardRepeat),
            BarlineMeasure(1, forwardRepeat, backwardRepeat, notes) with { KeyFifths = 2 },
            BarlineMeasure(2, left: forwardRepeat));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 12);

        double[] xs = [.. scene.Notes.Where(note => note.Address!.Value.MeasureIndex == 1).Select(note => note.X)];
        Assert.Equal(xs.Order().Distinct(), xs);
        GrandStaffLine[] signs = [.. scene.Lines.Where(IsRepeatSign).OrderBy(line => line.X0)];
        Assert.InRange(xs[0], signs[0].X0, signs[1].X0);
        Assert.InRange(xs[^1], signs[0].X0, signs[1].X0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void BuildScore_LastOnsetAlreadyClearsTheRepeatSign_StandsOnTheAxisThatEndsAtTheSign(int denominator)
    {
        var (_, _, notes, plainNotes) = SignedMeasure(
            RunNotes(denominator), before: null, after: GrandStaffLineKind.RepeatBackward);

        // In a row of five the measure is from -0.40 to -0.06, where half of the sign (0.0176) ends its axis.
        Assert.Equal(denominator, notes.Length);
        for (int index = 0; index < denominator; index++)
        {
            double share = (double)index / denominator;
            Assert.Equal(-0.40 + 0.0146 + (share * 0.34), plainNotes[index].X, precision: 6);
            Assert.Equal(-0.40 + 0.0146 + (share * (0.34 - 0.0176)), notes[index].X, precision: 6);
        }
    }

    [Fact]
    public void BuildScore_DottedNoteBeforeARepeatSign_KeepsItsDotClear()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(2), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(8, 1), 0, 3.25, Staff.Treble),
        ];

        // Twelve measures per row: the dotted eighth stands about 16 px before its barline.
        var (scene, _, drawn, plain) = SignedMeasure(notes, before: null, after: GrandStaffLineKind.RepeatBackward, perRow: 10);

        double signLeft = SignSpan(scene.Lines.Single(IsRepeatSign)).Left;
        // A dot stands 0.4 staff space right of its head and is 4 px wide.
        double dotRight = SignPixelX(drawn[^1].X) + HeadHalfWidthPixels + (0.4 * SignStaffSpacePixels) + 4;
        // It keeps from the sign what a head beside it keeps.
        Assert.True(
            dotRight <= signLeft - SignAirPixels + SignPixelTolerance,
            $"The dot ends {signLeft - dotRight:F1} px before the sign.");
        Assert.True(drawn[^1].X < plain[^1].X);
    }

    [Fact]
    public void BuildScore_SecondBeforeARepeatSign_KeepsItsRightHeadClear()
    {
        ScoreNote[] notes = [.. RunNotes(8)];
        // An up-stemmed 2nd at the last onset: its upper head is drawn right of the stem.
        notes[^1] = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(8), 0, 3.5, Staff.Treble);
        ScoreNote[] withSecond =
        [
            .. notes,
            new ScoreNote(new Pitch(NoteLetter.F, 0, 4), new NoteValue(8), 0, 3.5, Staff.Treble, IsChordContinuation: true),
        ];

        var (scene, _, drawn, _) = SignedMeasure(withSecond, before: null, after: GrandStaffLineKind.RepeatBoth);

        double rightmostHead = SignPixelX(drawn.Max(note => note.X)) + HeadHalfWidthPixels;
        double signLeft = SignSpan(scene.Lines.Single(IsRepeatSign)).Left;
        Assert.True(rightmostHead <= signLeft - SignAirPixels + SignPixelTolerance, $"{signLeft - rightmostHead:F1} px");
    }

    [Fact]
    public void BuildScore_FlaggedNoteBeforeARepeatSign_KeepsItsFlagClear()
    {
        ScoreNote[] notes = [.. RunNotes(16)[..15], new ScoreNote(new Pitch(NoteLetter.F, 0, 4), new NoteValue(16), 0, 3.75, Staff.Treble)];

        var (scene, _, drawn, _) = SignedMeasure(notes, before: null, after: GrandStaffLineKind.RepeatBackward);

        Assert.True(drawn[^1].FlagCount > 0 && drawn[^1].StemDirection == StemDirection.Up);
        // canvas.js: the stem stands 0.51 staff space right of the head's centre and is 2 px wide, and the flag reaches 0.83
        // staff space past its right edge.
        double flagRight = SignPixelX(drawn[^1].X) + (0.51 * SignStaffSpacePixels) + 1 + (0.83 * SignStaffSpacePixels);
        // It keeps from the sign what a head beside it keeps.
        double signLeft = SignSpan(scene.Lines.Single(IsRepeatSign)).Left;
        Assert.True(
            flagRight <= signLeft - SignAirPixels + SignPixelTolerance,
            $"The flag ends {signLeft - flagRight:F1} px before the sign.");
    }

    /// <summary>
    /// Measures 41 and 58 of the reference piece: a dotted half note and a chord with a sharp over sixteenths. The room that
    /// the sharp keeps does not shrink with the measure.
    /// </summary>
    private static ScoreNote[] AccidentalOverSixteenths() =>
    [
        new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(2, 1), 0, 0, Staff.Treble),
        new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 3, Staff.Treble),
        new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 3, Staff.Treble, IsChordContinuation: true),
        new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 3, Staff.Treble, IsChordContinuation: true),
        .. RunNotes(16).Select(note => note with { Pitch = new Pitch(NoteLetter.B, 0, 2), Staff = Staff.Bass }),
    ];

    public static TheoryData<int, GrandStaffLineKind, GrandStaffLineKind> RowsWithTwoSigns()
    {
        var rows = new TheoryData<int, GrandStaffLineKind, GrandStaffLineKind>();
        for (int perRow = 1; perRow <= 12; perRow++)
        {
            rows.Add(perRow, GrandStaffLineKind.RepeatBackward, GrandStaffLineKind.RepeatForward);
            rows.Add(perRow, GrandStaffLineKind.RepeatBoth, GrandStaffLineKind.RepeatBoth);
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(RowsWithTwoSigns))]
    public void BuildScore_AccidentalBetweenRepeatSigns_LeavesEveryGapAFifthOfItsWidth(
        int perRow,
        GrandStaffLineKind before,
        GrandStaffLineKind after)
    {
        var (_, _, notes, plainNotes) = SignedMeasure(
            AccidentalOverSixteenths(),
            before,
            after,
            perRow,
            firstVisibleMeasure: perRow == 1 ? 1 : 0);

        double[] xs = [.. notes.Where(note => note.Label == "B2").Select(note => note.X)];
        double[] plainXs = [.. plainNotes.Where(note => note.Label == "B2").Select(note => note.X)];
        Assert.Equal(16, xs.Length);
        for (int index = 1; index < xs.Length; index++)
        {
            Assert.True(
                xs[index] - xs[index - 1] >= (plainXs[index] - plainXs[index - 1]) / 5,
                $"{perRow} per row: the gap before sixteenth {index} is " +
                $"{(xs[index] - xs[index - 1]) * SignCanvasPixelsPerUnit:F2} px, " +
                $"{(plainXs[index] - plainXs[index - 1]) * SignCanvasPixelsPerUnit:F2} px without the signs.");
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void BuildScore_AccidentalBetweenRepeatSigns_LeavesClearanceOnItsOwnStaff(int perRow)
    {
        ScoreNote[] written = AccidentalOverSixteenths();
        var (scene, _, notes, _) = SignedMeasure(
            written,
            before: GrandStaffLineKind.RepeatBackward,
            after: GrandStaffLineKind.RepeatForward,
            perRow);
        written[2] = written[2] with { Pitch = new Pitch(NoteLetter.F, 0, 4) };
        var (_, _, notesWithoutAccidental, _) = SignedMeasure(
            written,
            before: GrandStaffLineKind.RepeatBackward,
            after: GrandStaffLineKind.RepeatForward,
            perRow);

        Assert.Contains(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental && glyph.Text == "♯");
        double previousTrebleX = Assert.Single(notes, note => note.Label == "B4").X;
        double accidentalNoteX = Assert.Single(notes, note => note.Label == "F#4").X;
        Assert.True((accidentalNoteX - previousTrebleX) * SignCanvasPixelsPerUnit >= 19.5);
        Assert.Equal(
            notesWithoutAccidental.Where(note => note.Label == "B2").Select(note => note.X),
            notes.Where(note => note.Label == "B2").Select(note => note.X));
    }

    public static TheoryData<int, int> CrowdedRows()
    {
        var rows = new TheoryData<int, int>();
        for (int perRow = 1; perRow <= 12; perRow++)
        {
            rows.Add(perRow, 4);
            rows.Add(perRow, 16);
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(CrowdedRows))]
    public void BuildScore_RepeatSignsOnBothSides_LeaveEveryGapAQuarterOfItsWidth(int perRow, int denominator)
    {
        var (_, _, notes, plainNotes) = SignedMeasure(
            RunNotes(denominator),
            before: GrandStaffLineKind.RepeatBoth,
            after: GrandStaffLineKind.RepeatBoth,
            perRow,
            firstVisibleMeasure: perRow == 1 ? 1 : 0);

        for (int index = 1; index < notes.Length; index++)
        {
            double gap = notes[index].X - notes[index - 1].X;
            double plainGap = plainNotes[index].X - plainNotes[index - 1].X;
            Assert.True(
                gap >= plainGap / 4,
                $"{perRow} per row: the gap before note {index} is {gap * SignCanvasPixelsPerUnit:F1} px, " +
                $"{plainGap * SignCanvasPixelsPerUnit:F1} px without the signs.");
        }
    }

    [Theory]
    [MemberData(nameof(CrowdedRows))]
    public void BuildScore_RepeatSign_NeverTouchesTheHeadsBesideIt(int perRow, int denominator)
    {
        foreach (var kind in new[] { GrandStaffLineKind.RepeatForward, GrandStaffLineKind.RepeatBackward, GrandStaffLineKind.RepeatBoth })
        {
            var after = SignedMeasure(RunNotes(denominator), before: kind, after: null, perRow, firstVisibleMeasure: perRow == 1 ? 1 : 0);
            foreach (GrandStaffLine sign in after.Scene.Lines.Where(IsRepeatSign))
            {
                Assert.True(
                    SignPixelX(after.Notes[0].X) - HeadHalfWidthPixels > SignSpan(sign).Right,
                    $"{kind}, {perRow} per row: the first head touches the sign.");
            }

            var before = SignedMeasure(RunNotes(denominator), before: null, after: kind, perRow, firstVisibleMeasure: perRow == 1 ? 1 : 0);
            foreach (GrandStaffLine sign in before.Scene.Lines.Where(IsRepeatSign))
            {
                Assert.True(
                    SignPixelX(before.Notes[^1].X) + HeadHalfWidthPixels < SignSpan(sign).Left,
                    $"{kind}, {perRow} per row: the last head touches the sign.");
            }
        }
    }

    [Fact]
    public void BuildScore_ReferenceStructure_MovesNotesOnlyInMeasuresBesideASign()
    {
        Score signed = ReferenceStructureScore(_ => RunNotes(16));
        Score plain = signed with
        {
            Measures = [.. signed.Measures.Select(measure => measure with { LeftBarline = null, RightBarline = null })],
        };

        for (int perRow = 1; perRow <= 12; perRow++)
        {
            for (int first = 0; first < signed.Measures.Count; first += perRow)
            {
                var scene = GrandStaffSceneBuilder.BuildScore(signed, first, visibleMeasureCount: perRow);
                var plainScene = GrandStaffSceneBuilder.BuildScore(plain, first, visibleMeasureCount: perRow);
                int last = Math.Min(signed.Measures.Count, first + perRow);
                HashSet<int> besideASign =
                [
                    .. Enumerable.Range(first, last - first + 1)
                        .Where(boundary => GrandStaffBarlineSigns.GetRepeatSign(signed, boundary, first, last) is not null)
                        .SelectMany(boundary => new[] { boundary - 1, boundary }),
                ];
                foreach (var (note, plainNote) in scene.Notes.Zip(plainScene.Notes))
                {
                    if (!besideASign.Contains(note.Address!.Value.MeasureIndex))
                    {
                        Assert.Equal(plainNote.X, note.X);
                    }
                }
            }
        }
    }
}
