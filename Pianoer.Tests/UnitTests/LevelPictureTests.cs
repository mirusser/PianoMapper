using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

/// <summary>
/// Reads the drawing back. The five lines are 6 px apart with the top one at 20.5, so the middle line is at 32.5 and the
/// bottom one at 44.5; on a grand staff they are 4 px apart, from 8.5 and from 40.5.
/// </summary>
public sealed class LevelPictureTests
{
    private const double Space = 6;

    /// <summary>
    /// The shortest a staff is drawn. A column is at least 109 px wide and up to 134 px its picture is drawn at five sixths, so
    /// as if on paper of 130.8 px or more, less 6 px at each end (`.progress-path` in the stylesheet).
    /// </summary>
    private const double ShortestStaff = 118.8;

    public static TheoryData<int> LevelNumbers => [.. ExerciseLevelCatalog.NoteReadingLevels.Select(level => level.Number)];

    public static TheoryData<SightReadingPresetId> Ranges => [.. Enum.GetValues<SightReadingPresetId>()];

    [Theory]
    [InlineData(1, "50.5 47.5 44.5 41.5 38.5")]
    [InlineData(2, "35.5 32.5 29.5 26.5 23.5")]
    [InlineData(3, "28.5 26.5 24.5 22.5 20.5 50.5 48.5 46.5 44.5 42.5")]
    [InlineData(7, "32.5 32.5 32.5 32.5")]
    [InlineData(27, "56.5 50.5 14.5 8.5")]
    [InlineData(34, "50.5 44.5 38.5 35.5 29.5 20.5 47.5 38.5 32.5")]
    public async Task Head_SitsOnItsLineOrSpace(int number, string expected)
    {
        XElement picture = await RenderAsync(number);

        Assert.Equal(expected, string.Join(' ', Heads(picture).Select(head => Text(head.Y))));
    }

    [Theory]
    [InlineData(1, "50.5")]
    [InlineData(4, "50.5")]
    [InlineData(5, "14.5")]
    [InlineData(27, "50.5 56.5 50.5 14.5 14.5 8.5")]
    [InlineData(25, "14.5 14.5")]
    public async Task HeadOffTheStaff_HasItsLedgerLines(int number, string expected)
    {
        XElement picture = await RenderAsync(number);

        Assert.Equal(expected, string.Join(' ', Prompts(picture).SelectMany(prompt => prompt.Elements("line")).Select(line => Text(Value(line, "y1")))));
    }

    [Theory]
    [MemberData(nameof(LevelNumbers))]
    public async Task Picture_HasTheClefsKeyAndMeterOfItsLevel(int number)
    {
        NoteReadingLevel level = GetLevel(number);
        Score example = SightReadingExerciseComposer.ComposeExample(level.CreateOptions());
        XElement picture = await RenderAsync(number);
        string[] signatures = Signatures(picture).Select(path => path.Attribute("d")!.Value).ToArray();

        StaffGlyph[] clefs = level.IsGrandStaff ? [CanvasOutline.Treble, CanvasOutline.Bass]
            : level.Staff == Staff.Treble ? [CanvasOutline.Treble] : [CanvasOutline.Bass];
        Assert.Equal(clefs.Length * 5, picture.Descendants("svg").First().Elements("line").Count());
        Assert.Equal(level.IsGrandStaff, signatures.Contains(CanvasOutline.Brace.Outline));
        Assert.Equal(clefs.Select(clef => clef.Outline), signatures.Where(outline => outline == CanvasOutline.Treble.Outline || outline == CanvasOutline.Bass.Outline));
        Assert.Equal(clefs.Length * Math.Max(0, example.KeyFifths), signatures.Count(outline => outline == CanvasOutline.Sharp.Outline));
        Assert.Equal(clefs.Length * Math.Max(0, -example.KeyFifths), signatures.Count(outline => outline == CanvasOutline.Flat.Outline));
        // At your own pace there is nothing to count, so no meter and no stems.
        int[] meter = level.IsTimed ? [example.TimeSignature.Numerator, example.TimeSignature.BeatNoteValue.Denominator] : [];
        Assert.Equal(
            clefs.SelectMany(_ => meter).Select(digit => CanvasOutline.Digits[digit].Outline),
            signatures.Where(outline => CanvasOutline.Digits.Values.Any(digit => digit.Outline == outline)));
        Assert.Equal(level.IsTimed ? example.Measures[0].Notes.Count : 0, Prompts(picture).Count(prompt => prompt.Element("rect") is not null));
    }

    /// <summary>
    /// As on the grand staff: the treble clef's curl is on the G line, 1.68 staff spaces of it over the staff and 1.76 under
    /// it, and the bass clef hangs from the top line. Each number of a meter fills two spaces.
    /// </summary>
    [Theory]
    [InlineData(3, 4, 8.5, 40.5)]
    [InlineData(7, 6, 20.5, null)]
    public async Task ClefsAndMeter_StandInTheStaffAsOnTheGrandStaff(int number, double space, double trebleTop, double? bassTop)
    {
        XElement picture = await RenderAsync(number);
        Box GetSign(StaffGlyph sign) => GetBox(Signatures(picture).First(path => path.Attribute("d")!.Value == sign.Outline));

        Assert.Equal(trebleTop - 1.68 * space, GetSign(CanvasOutline.Treble).Top, 2);
        Assert.Equal(trebleTop + 5.76 * space, GetSign(CanvasOutline.Treble).Bottom, 2);
        if (bassTop is { } top)
        {
            Assert.Equal(top, GetSign(CanvasOutline.Bass).Top, 2);
            Assert.Equal(top + 3.344 * space, GetSign(CanvasOutline.Bass).Bottom, 2);
        }

        if (GetLevel(number).IsTimed)
        {
            Assert.Equal(trebleTop, GetSign(CanvasOutline.Digits[4]).Top, 0.05 * space);
            Assert.Equal(trebleTop + 2 * space, GetSign(CanvasOutline.Digits[4]).Bottom, 0.05 * space);
        }
    }

    /// <summary>The first sharp is on the top line and the second in the third space; flats start on the middle line.</summary>
    [Theory]
    [InlineData(13, "20.5")]
    [InlineData(22, "20.5 29.5")]
    [InlineData(15, "32.5")]
    [InlineData(25, "32.5 23.5")]
    public async Task KeySignature_StandsWhereItIsPrinted(int number, string expected)
    {
        XElement picture = await RenderAsync(number);

        Assert.Equal(expected, string.Join(' ', Signatures(picture).Where(IsAccidental).Select(sign => Text(Math.Round(GetAccidentalY(sign), 1)))));
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(10, true)]
    [InlineData(21, false)]
    public async Task Stem_GoesTowardsTheMiddleLine_OnTheRightWhenItGoesUp(int number, bool isUp)
    {
        XElement picture = await RenderAsync(number);

        Assert.All(Prompts(picture), prompt =>
        {
            XElement stem = Assert.Single(prompt.Elements("rect"));
            double head = Assert.Single(Heads(prompt)).Y;
            (double x, double top, double length) = (Value(stem, "x"), Value(stem, "y"), Value(stem, "height"));
            Assert.Equal(isUp, x > 0);
            Assert.Equal(head, isUp ? top + length : top, 6);
            Assert.True(length >= 3 * Space, $"The stem is {length} px long.");
        });
    }

    [Theory]
    [InlineData(8, 1, 0)]
    [InlineData(10, 1, 0)]
    [InlineData(29, 1, 0)]
    [InlineData(21, 0, 1)]
    [InlineData(36, 0, 2)]
    public async Task EighthNotes_AreBeamedByTheBeat_AndOnlyLoneOnesHaveAFlag(int number, int expectedBeams, int expectedFlags)
    {
        XElement picture = await RenderAsync(number);

        Assert.Equal(expectedBeams, Beams(picture).Length);
        Assert.Equal(expectedFlags, picture.Descendants("path").Count(path => path.Attribute("d")!.Value == CanvasOutline.Flag.Outline));
    }

    /// <summary>A beam joins stems: every stem of its group ends on the beam's outer edge, whatever the slope.</summary>
    [Theory]
    [InlineData(8, 2)]
    [InlineData(10, 2)]
    [InlineData(29, 3)]
    [InlineData(30, 3)]
    public async Task Beam_JoinsTheStemsOfItsGroup(int number, int expectedStems)
    {
        XElement picture = await RenderAsync(number);
        XElement beam = Assert.Single(Beams(picture));
        (double x1, double x2, double y1, double y2) = (Percent(beam, "x1"), Percent(beam, "x2"), Value(beam, "y1"), Value(beam, "y2"));
        double half = Value(beam, "stroke-width") / 2;

        XElement[] group = Prompts(picture).Where(prompt => Percent(prompt, "x") >= x1 && Percent(prompt, "x") <= x2).ToArray();
        Assert.Equal(expectedStems, group.Length);
        Assert.All(group, prompt =>
        {
            XElement stem = prompt.Element("rect")!;
            double beamY = y1 + (y2 - y1) * (Percent(prompt, "x") - x1) / (x2 - x1);
            double end = Value(stem, "x") > 0 ? Value(stem, "y") : Value(stem, "y") + Value(stem, "height");
            Assert.Equal(half, Math.Abs(end - beamY), 2);
        });
    }

    /// <summary>A dot on a line is barely visible, so it moves up into the space, clear of the head.</summary>
    [Theory]
    [InlineData(29, 29.5)]
    [InlineData(30, 41.5)]
    [InlineData(21, 29.5)]
    public async Task Dot_IsInASpaceClearOfItsHead(int number, double expectedY)
    {
        XElement dot = Assert.Single((await RenderAsync(number)).Descendants("circle"));

        Assert.Equal(expectedY, Value(dot, "cy"));
        Assert.True(Value(dot, "cx") - Value(dot, "r") >= HeadHalfWidth + 0.4 * Space);
    }

    [Fact]
    public async Task HalfNote_IsHollow()
    {
        XElement[] prompts = Prompts(await RenderAsync(19));

        Assert.Equal([1, 0, 0], prompts.Select(prompt => prompt.Elements("path").Count(path => path.Attribute("d")!.Value == StaffGlyph.HalfHead.Outline)));
        Assert.Equal([0, 1, 1], prompts.Select(prompt => prompt.Elements("ellipse").Count()));
    }

    /// <summary>The chords on a steady beat are whole notes, which have no stem.</summary>
    [Fact]
    public async Task WholeNotes_AreHollowWithoutAStem()
    {
        XElement[] prompts = Prompts(await RenderAsync(ExerciseLevelCatalog.ChordLevels.First(level => level.IsTimed)));

        Assert.Equal(8, prompts.Length);
        Assert.Equal(16, prompts.Elements("path").Count(path => path.Attribute("d")!.Value == StaffGlyph.WholeHead.Outline));
        Assert.Empty(prompts.Elements("ellipse"));
        Assert.Empty(prompts.Elements("rect"));
    }

    /// <summary>Alternating hands have separate positions; simultaneous hands share each position.</summary>
    [Theory]
    [InlineData(3, false)]
    [InlineData(24, true)]
    public async Task GrandStaff_OnlyAlignsTheNotesOfBothStavesWhenHandsTogether(int level, bool together)
    {
        double[] positions = Prompts(await RenderAsync(level)).Select(prompt => Percent(prompt, "x")).ToArray();

        Assert.Equal(together ? 5 : 10, positions.Distinct().Count());
        double[] treble = positions[..5];
        double[] bass = positions[5..];
        if (together)
        {
            Assert.Equal(treble, bass);
        }
        else
        {
            Assert.All(treble.Zip(bass), pair => Assert.True(pair.First < pair.Second));
            Assert.All(bass.Zip(treble.Skip(1)), pair => Assert.True(pair.First < pair.Second));
        }
    }

    /// <summary>
    /// In every level's picture at its narrowest: all ink stays on the paper, and heads, ledger lines, accidentals, dots and
    /// flags of one note keep clear of the note beside it and of the signatures.
    /// </summary>
    [Theory]
    [MemberData(nameof(LevelNumbers))]
    public async Task NarrowestPicture_NothingTouchesOrRunsOff(int number)
    {
        AssertNothingTouchesOrRunsOff(await RenderAsync(number), GetLevel(number).IsGrandStaff, ShortestStaff, margin: 0);
    }

    /// <summary>
    /// Practice combines any range with any rhythm and staff, such as two sharps with a syncopated measure, so its pictures are
    /// wider and have a margin of 5 px above and below for notes far off a grand staff.
    /// </summary>
    [Theory]
    [MemberData(nameof(Ranges))]
    public async Task NarrowestPictureInPractice_NothingTouchesOrRunsOff(SightReadingPresetId range)
    {
        const double ShortestStaffInPractice = 136;
        const double Margin = 5;
        SightReadingExerciseOptions[] exercises =
        [
            .. from rhythm in Enum.GetValues<SightReadingRhythmPreset>()
               from mode in SightReadingLabels.LadderModes
               from staff in Enum.GetValues<Staff>()
               from isGrandStaff in new[] { false, true }
               from handsTogether in new[] { false, true }
               where !isGrandStaff || (range != SightReadingPresetId.Chords && mode != NoteReadingMode.RhythmOnly)
               where !handsTogether || isGrandStaff
               where mode != NoteReadingMode.RhythmOnly || range == SightReadingPresetId.FiveNote
               select new SightReadingExerciseOptions(staff, range, 8, mode, isGrandStaff, rhythm, IsHandsTogether: handsTogether),
        ];

        Assert.NotEmpty(exercises);
        foreach (SightReadingExerciseOptions exercise in exercises)
        {
            AssertNothingTouchesOrRunsOff(await RenderAsync(exercise), exercise.IsGrandStaff, ShortestStaffInPractice, Margin, exercise.ToString());
        }
    }

    [Fact]
    public async Task Accidental_IsClearOfItsHeadAndLedgerLine()
    {
        XElement picture = await RenderAsync(32);

        Assert.Equal(
            [CanvasOutline.Sharp.Outline, CanvasOutline.Flat.Outline, CanvasOutline.Sharp.Outline, CanvasOutline.Flat.Outline],
            Prompts(picture).Select(prompt => Assert.Single(prompt.Elements("path")).Attribute("d")!.Value));
        Assert.All(Prompts(picture), prompt =>
        {
            Box sign = GetBox(prompt.Element("path")!);
            double nearest = prompt.Elements().Where(element => element.Name != "path").Min(element => GetBox(element).Left);
            Assert.InRange(nearest - sign.Right, 0.1 * Space, 0.5 * Space);
        });
    }

    /// <summary>
    /// A level can combine any of these, so one added later cannot break the page. A range or rhythm that cannot be drawn fails
    /// here as soon as it exists, for example one in a meter whose numbers have no outline.
    /// </summary>
    [Fact]
    public void Layout_EveryKindOfLevel_CanBeEngraved()
    {
        NoteReadingLevel[] levels =
        [
            .. from preset in Enum.GetValues<SightReadingPresetId>()
               from rhythm in Enum.GetValues<SightReadingRhythmPreset>()
               from mode in Enum.GetValues<NoteReadingMode>()
               from staff in Enum.GetValues<Staff>()
               from isGrandStaff in new[] { false, true }
               where mode != NoteReadingMode.Off
               where mode != NoteReadingMode.RhythmOnly || (!isGrandStaff && preset != SightReadingPresetId.Chords)
               select new NoteReadingLevel(1, "Any", staff, isGrandStaff, preset, mode, rhythm, 8, null, null),
        ];

        Assert.NotEmpty(levels);
        Assert.All(levels, level =>
        {
            LevelPictureLayout layout = new(level.CreateOptions());
            Assert.NotEmpty(layout.Signatures);
            Assert.NotEmpty(layout.Notes);
            Assert.All(layout.Notes, note => Assert.InRange(note.Position, 0, 1));
        });
    }

    /// <summary>
    /// A scale is pictured on its way up, or out and in, a progression as its four chords and arpeggios as the first two, over
    /// the left hand's notes with both hands. All of them have no stems.
    /// </summary>
    [Theory]
    [InlineData(PracticeExerciseKind.Scales, 1, "50.5 47.5 44.5 41.5 38.5 35.5 32.5 29.5")]
    [InlineData(PracticeExerciseKind.Scales, 3, "28.5 26.5 24.5 22.5 20.5 18.5 16.5 14.5 36.5 38.5 40.5 42.5 44.5 46.5 48.5 50.5")]
    [InlineData(PracticeExerciseKind.Chords, 1, "50.5 44.5 38.5 41.5 35.5 29.5 38.5 32.5 26.5 50.5 44.5 38.5")]
    [InlineData(PracticeExerciseKind.Chords, 17, "50.5 44.5 38.5 44.5 41.5 35.5 29.5 35.5")]
    [InlineData(PracticeExerciseKind.Chords, 19, "28.5 24.5 20.5 24.5 22.5 18.5 14.5 18.5 50.5 44.5")]
    public async Task ScalesAndChords_ShowTheirNotes(PracticeExerciseKind path, int number, string expected)
    {
        XElement picture = await RenderAsync(ExerciseLevelCatalog.GetLevels(path)[number - 1]);

        Assert.Equal(expected, string.Join(' ', Heads(picture).Select(head => Text(head.Y))));
        Assert.All(Prompts(picture), prompt => Assert.Empty(prompt.Elements("rect")));
    }

    /// <summary>The left hand holds a note under four of the right hand's, so it stands under the first of them.</summary>
    [Fact]
    public async Task ArpeggiosWithBothHands_AlignTheHeldNotesWithTheFirstNoteOfTheirMeasure()
    {
        double[] positions = Prompts(await RenderAsync(ExerciseLevelCatalog.ChordLevels[18])).Select(prompt => Percent(prompt, "x")).ToArray();

        Assert.Equal([positions[0], positions[4]], positions[8..]);
    }

    [Fact]
    public async Task ScalesAndChords_FitTheirPicture()
    {
        foreach (ExerciseLevel level in ExerciseLevelCatalog.ScaleLevels.Concat<ExerciseLevel>(ExerciseLevelCatalog.ChordLevels))
        {
            XElement picture = await RenderAsync(level);
            bool isGrandStaff = Signatures(picture).Any(path => path.Attribute("d")!.Value == CanvasOutline.Brace.Outline);

            AssertNothingTouchesOrRunsOff(picture, isGrandStaff, ShortestStaff, margin: 0);
        }
    }

    [Fact]
    public async Task Picture_IsAlwaysTheSame_AndNeverUsesTheLearnersDecimalComma()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        string first = (await RenderAsync(23)).ToString();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.Equal(first, (await RenderAsync(23)).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>In Practice the exercise under a picture changes with every setting.</summary>
    [Fact]
    public async Task Picture_OtherExercise_IsDrawnAnew()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            PictureHost? host = null;
            var root = await renderer.RenderComponentAsync<PictureHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PictureHost.Captured)] = (Action<PictureHost>)(captured => host = captured),
            }));
            Assert.Equal(await RenderAsync(GetLevel(1).CreateOptions()), XElement.Parse(root.ToHtmlString()), XNode.EqualityComparer);

            host!.Show(GetLevel(3).CreateOptions());

            Assert.Equal(await RenderAsync(GetLevel(3).CreateOptions()), XElement.Parse(root.ToHtmlString()), XNode.EqualityComparer);
        });
    }

    /// <summary>The words beside it say what the level is.</summary>
    [Fact]
    public async Task Picture_IsDecorationForScreenReaders()
    {
        XElement picture = await RenderAsync(1);

        Assert.Equal("true", picture.Attribute("aria-hidden")?.Value);
        Assert.Empty(picture.Descendants("text"));
    }

    /// <summary>Half the width of the tilted ellipse that is a notehead.</summary>
    private static readonly double HeadHalfWidth = Space * Math.Sqrt(
        Math.Pow(0.62 * Math.Cos(Math.PI / 8), 2) + Math.Pow(0.42 * Math.Sin(Math.PI / 8), 2));

    private static void AssertNothingTouchesOrRunsOff(XElement picture, bool isGrandStaff, double shortestStaff, double margin, string? setup = null)
    {
        const double Air = 0.75;
        double signaturesEnd = Signatures(picture).Max(path => GetBox(path).Right);
        XElement[] prompts = Prompts(picture);

        Assert.All(Signatures(picture).Concat(picture.Descendants("path")).Select(GetBox), box => Assert.InRange(box.Top, -margin, 64 + margin));
        Assert.All(prompts.SelectMany(prompt => prompt.Elements()).Select(GetBox), box =>
        {
            Assert.InRange(box.Top, 1 - margin, 63 + margin);
            Assert.InRange(box.Bottom, 1 - margin, 63 + margin);
        });
        // The upper staff's prompts come first; the lower staff's start where the positions go back to the left.
        int upperCount = isGrandStaff
            ? Enumerable.Range(1, prompts.Length - 1).First(index => Percent(prompts[index], "x") < Percent(prompts[index - 1], "x"))
            : prompts.Length;
        foreach (XElement[] staff in new[] { prompts[..upperCount], prompts[upperCount..] })
        {
            double end = signaturesEnd;
            foreach (XElement prompt in staff)
            {
                double x = GetX(picture, prompt, shortestStaff);
                Box[] boxes = prompt.Elements().Select(GetBox).ToArray();
                Assert.True(x + boxes.Min(box => box.Left) >= end + Air, $"{x + boxes.Min(box => box.Left)} runs into {end}. {setup}");
                end = x + boxes.Max(box => box.Right);
            }

            Assert.True(end <= shortestStaff, $"{end} runs off the staff. {setup}");
        }
    }

    private readonly record struct Box(double Left, double Top, double Right, double Bottom);

    private static NoteReadingLevel GetLevel(int number) => ExerciseLevelCatalog.NoteReadingLevels.Single(level => level.Number == number);

    private static XElement[] Signatures(XElement picture) => picture.Descendants("svg").First().Elements("path").ToArray();

    private static XElement Notes(XElement picture) => picture.Descendants("svg").ElementAt(1);

    private static XElement[] Prompts(XElement picture) => Notes(picture).Elements("svg").ToArray();

    private static XElement[] Beams(XElement picture) => Notes(picture).Descendants("line").Where(line => line.Attribute("stroke-width") is not null).ToArray();

    private static (XElement Element, double Y)[] Heads(XElement parent) => parent
        .DescendantsAndSelf("svg")
        .SelectMany(svg => svg.Elements())
        .Where(element => element.Name == "ellipse" || element.Attribute("d")?.Value == StaffGlyph.HalfHead.Outline)
        .Select(element => (element, element.Name == "ellipse" ? Value(element, "cy") : (GetBox(element).Top + GetBox(element).Bottom) / 2))
        .ToArray();

    private static bool IsAccidental(XElement path) =>
        path.Attribute("d")!.Value is var outline && (outline == CanvasOutline.Sharp.Outline || outline == CanvasOutline.Flat.Outline);

    /// <summary>The line or space a sign stands for: near the middle of a sharp, on the belly of a flat.</summary>
    private static double GetAccidentalY(XElement sign) =>
        GetBox(sign).Top + Space * (sign.Attribute("d")!.Value == CanvasOutline.Sharp.Outline ? 1.376 : 1.732);

    /// <summary>Where a note's middle is on a staff of this width.</summary>
    private static double GetX(XElement picture, XElement prompt, double staffWidth)
    {
        Match place = Regex.Match(Notes(picture).Attribute("style")!.Value, @"^left:([\d.]+)px;width:calc\(100% - ([\d.]+)px\)$");
        Assert.True(place.Success, Notes(picture).Attribute("style")!.Value);
        return Parse(place.Groups[1].Value) + Percent(prompt, "x") / 100 * (staffWidth - Parse(place.Groups[2].Value));
    }

    private static Box GetBox(XElement element)
    {
        switch (element.Name.LocalName)
        {
            case "ellipse":
                double halfHeight = Space * 0.42;
                return new Box(-HeadHalfWidth, Value(element, "cy") - halfHeight, HeadHalfWidth, Value(element, "cy") + halfHeight);
            case "circle":
                double radius = Value(element, "r");
                return new Box(Value(element, "cx") - radius, Value(element, "cy") - radius, Value(element, "cx") + radius, Value(element, "cy") + radius);
            case "line":
                return new Box(Value(element, "x1"), Value(element, "y1"), Value(element, "x2"), Value(element, "y2"));
            case "rect":
                return new Box(Value(element, "x"), Value(element, "y"), Value(element, "x") + Value(element, "width"), Value(element, "y") + Value(element, "height"));
            case "path":
                Match placed = Regex.Match(element.Attribute("transform")!.Value, @"^translate\((\S+) (\S+)\) scale\((\S+?)(?: (\S+))?\)$");
                Assert.True(placed.Success, element.Attribute("transform")!.Value);
                double[] numbers = Regex.Matches(element.Attribute("d")!.Value, @"-?\d+(\.\d+)?").Select(match => Parse(match.Value)).ToArray();
                double scaleX = Parse(placed.Groups[3].Value);
                double scaleY = placed.Groups[4].Success ? Parse(placed.Groups[4].Value) : scaleX;
                double[] xs = numbers.Where((_, index) => index % 2 == 0).Select(x => Parse(placed.Groups[1].Value) + x * scaleX).ToArray();
                double[] ys = numbers.Where((_, index) => index % 2 == 1).Select(y => Parse(placed.Groups[2].Value) + y * scaleY).ToArray();
                return new Box(xs.Min(), ys.Min(), xs.Max(), ys.Max());
            default:
                throw new InvalidOperationException($"Unexpected <{element.Name}> in a picture.");
        }
    }

    private static double Value(XElement element, string attribute) => Parse(element.Attribute(attribute)!.Value);

    private static double Percent(XElement element, string attribute) => Parse(element.Attribute(attribute)!.Value.TrimEnd('%'));

    private static double Parse(string number) => double.Parse(number, CultureInfo.InvariantCulture);

    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static Task<XElement> RenderAsync(int number) => RenderAsync(GetLevel(number).CreateOptions());

    private static Task<XElement> RenderAsync(SightReadingExerciseOptions exercise) => RenderAsync(nameof(LevelPicture.Exercise), exercise);

    private static Task<XElement> RenderAsync(ExerciseLevel level) => RenderAsync(nameof(LevelPicture.Level), level);

    private static async Task<XElement> RenderAsync(string parameter, object value)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { [parameter] = value };
        return XElement.Parse(await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<LevelPicture>(ParameterView.FromDictionary(parameters))).ToHtmlString()));
    }

    private sealed class PictureHost : ComponentBase
    {
        private SightReadingExerciseOptions exercise = GetLevel(1).CreateOptions();

        [Parameter]
        public Action<PictureHost>? Captured { get; set; }

        internal void Show(SightReadingExerciseOptions other)
        {
            exercise = other;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            Captured?.Invoke(this);
            builder.OpenComponent<LevelPicture>(0);
            builder.AddComponentParameter(1, nameof(LevelPicture.Exercise), exercise);
            builder.CloseComponent();
        }
    }
}
