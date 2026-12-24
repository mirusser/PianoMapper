using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Reads the two drawings back: the one for wide windows, 9 px from line to line, and the one for upright phones, 8 px. The
/// notes are those of Mutopia's edition of "Für Elise" (piece 931, after Breitkopf &amp; Härtel, 1888).
/// </summary>
public sealed class HeaderStaffTests
{
    private const int Wide = 0;
    private const int Narrow = 1;
    private const double TopLine = 16.5;

    [Theory]
    [InlineData(Wide, 9, "E5 D5 E5 D5 E5 B4 D5 C5 A4 C4 E4 A4")]
    [InlineData(Narrow, 8, "E5 D5 E5 D5 E5 B4 D5 C5 A4")]
    public async Task Heads_AreTheOpeningOfFurElise(int drawing, double space, string expected)
    {
        XElement staff = (await RenderAsync())[drawing];

        Assert.Equal(expected, string.Join(' ', Heads(staff).Select(head => GetNoteName(head.Y, space))));
    }

    /// <summary>D sharp in the pickup and again after the barline, then the natural that takes it back in the same measure.</summary>
    [Theory]
    [InlineData(Wide, 9)]
    [InlineData(Narrow, 8)]
    public async Task Signs_StandInFrontOfTheirNotes(int drawing, double space)
    {
        XElement staff = (await RenderAsync())[drawing];
        (double X, double Y)[] heads = Heads(staff);

        (StaffGlyph Glyph, int Head)[] expected = [(CanvasOutline.Sharp, 1), (CanvasOutline.Sharp, 3), (CanvasOutline.Natural, 6)];
        Glyph[] signs = Glyphs(staff, CanvasOutline.Sharp).Concat(Glyphs(staff, CanvasOutline.Natural)).ToArray();
        Assert.Equal(expected.Select(sign => sign.Glyph.Outline), signs.Select(sign => sign.Source.Outline));
        Assert.All(expected.Zip(signs), pair =>
        {
            ((_, int head), Glyph sign) = pair;
            Assert.InRange(heads[head].X - sign.Right, 0.6 * space, 1.2 * space);
            Assert.InRange(sign.Left - heads[head - 1].X, 0.8 * space, 3 * space);
            Assert.Equal(heads[head].Y, (sign.Top + sign.Bottom) / 2, 0.1 * space);
        });
    }

    /// <summary>The third measure has an eighth note, a sixteenth rest and three sixteenths. A phone stops at the eighth note.</summary>
    [Fact]
    public async Task ThirdMeasure_HasItsRest_OnlyInTheWideDrawing()
    {
        XElement[] drawings = await RenderAsync();
        (double X, double Y)[] heads = Heads(drawings[Wide]);

        Glyph rest = Assert.Single(Glyphs(drawings[Wide], StaffGlyph.SixteenthRest));
        Assert.InRange(rest.Left, heads[8].X, heads[9].X);
        Assert.InRange(rest.Right, heads[8].X, heads[9].X);
        Assert.Empty(Glyphs(drawings[Narrow], StaffGlyph.SixteenthRest));
        Assert.All(drawings, drawing => Assert.Single(Glyphs(drawing, CanvasOutline.Flag)));
    }

    /// <summary>The clef and the meter, whose numbers are 3 over 8.</summary>
    [Fact]
    public async Task Signature_IsATrebleClefAndThreeEight()
    {
        Assert.All(await RenderAsync(), drawing =>
        {
            Glyph clef = Assert.Single(Glyphs(drawing, CanvasOutline.Treble));
            Glyph upper = Assert.Single(Glyphs(drawing, CanvasOutline.Digits[3]));
            Glyph lower = Assert.Single(Glyphs(drawing, CanvasOutline.Digits[8]));
            Assert.True(clef.Right < Math.Min(upper.Left, lower.Left));
            Assert.True(upper.Bottom <= lower.Top);
            Assert.True(Math.Max(upper.Right, lower.Right) < Heads(drawing)[0].X);
        });
    }

    /// <summary>With a pixel to spare: the drawing can start at a fraction of one, and Firefox then trims the clef's tail.</summary>
    [Fact]
    public async Task Drawing_CutsNothingOffAboveOrBelow()
    {
        Assert.All(await RenderAsync(), drawing =>
        {
            double height = double.Parse(drawing.Attribute("height")!.Value, CultureInfo.InvariantCulture);
            Assert.All(Glyphs(drawing), glyph =>
            {
                Assert.InRange(glyph.Top, 1, height - 1);
                Assert.InRange(glyph.Bottom, 1, height - 1);
            });
            Assert.All(Heads(drawing), head => Assert.InRange(head.Y, 5, height - 5));
        });
    }

    /// <summary>Decoration: a screen reader and the keyboard pass it by.</summary>
    [Fact]
    public async Task HeaderStaff_Rendered_IsDecoration()
    {
        XElement host = await RenderHostAsync();

        Assert.Equal("true", host.Attribute("aria-hidden")?.Value);
        Assert.All(host.Elements(), drawing => Assert.Equal("false", drawing.Attribute("focusable")?.Value));
        Assert.All(host.DescendantsAndSelf(), element => Assert.Null(element.Attribute("tabindex")));
        Assert.Equal(["ellipse", "path"], host.Elements().Elements().Select(element => element.Name.LocalName).Distinct().Order());
    }

    [Fact]
    public async Task ANumberInTheDrawing_NeverUsesTheLearnersDecimalComma()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        string expected = (await RenderHostAsync()).ToString();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.Equal(expected, (await RenderHostAsync()).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private sealed record Glyph(StaffGlyph Source, double Left, double Top, double Right, double Bottom);

    private static string GetNoteName(double y, double space)
    {
        const int BottomLineE4 = 4 * 7 + 2;
        double steps = 8 - 2 * (y - TopLine) / space;
        Assert.Equal(Math.Round(steps), steps, 6);
        int index = BottomLineE4 + (int)Math.Round(steps);
        return $"{"CDEFGAB"[index % 7]}{index / 7}";
    }

    private static (double X, double Y)[] Heads(XElement drawing) => drawing.Elements("ellipse")
        .Select(head => (Value(head, "cx"), Value(head, "cy")))
        .ToArray();

    private static Glyph[] Glyphs(XElement drawing) =>
        new[] { CanvasOutline.Treble, CanvasOutline.Digits[3], CanvasOutline.Digits[8], CanvasOutline.Sharp, CanvasOutline.Natural, StaffGlyph.SixteenthRest }
            .SelectMany(source => Glyphs(drawing, source))
            .ToArray();

    private static Glyph[] Glyphs(XElement drawing, StaffGlyph source) => drawing.Elements("path")
        .Where(path => path.Attribute("d")!.Value == source.Outline)
        .Select(path =>
        {
            Match place = Regex.Match(path.Attribute("transform")!.Value, @"^translate\(([-\d.]+) ([-\d.]+)\) scale\(([\d.]+)\)$");
            Assert.True(place.Success, path.Attribute("transform")!.Value);
            double[] numbers = place.Groups.Values.Skip(1).Select(group => double.Parse(group.Value, CultureInfo.InvariantCulture)).ToArray();
            double left = numbers[0] + source.Left * numbers[2];
            double top = numbers[1] + source.Top * numbers[2];
            return new Glyph(source, left, top, left + source.Width * numbers[2], top + source.Height * numbers[2]);
        })
        .ToArray();

    private static double Value(XElement element, string name) =>
        double.Parse(element.Attribute(name)!.Value, CultureInfo.InvariantCulture);

    private static async Task<XElement[]> RenderAsync() => (await RenderHostAsync()).Elements("svg").ToArray();

    private static async Task<XElement> RenderHostAsync()
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<HeaderStaff>()).ToHtmlString());
        // Blazor writes onmousedown:preventDefault as an attribute without a value, which is not XML.
        return XElement.Parse(html.Replace(" __internal_preventDefault_onmousedown", string.Empty, StringComparison.Ordinal));
    }
}
