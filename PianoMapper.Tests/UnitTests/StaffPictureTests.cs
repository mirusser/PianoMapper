using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Music;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class StaffPictureTests
{
    // One staff space is 8 px and the usual top line is at 34, so the bottom line is at 66.
    [Theory]
    [InlineData(Staff.Treble, "E4", 66, 0)]
    [InlineData(Staff.Treble, "C4", 74, 1)]
    [InlineData(Staff.Treble, "A5", 26, 1)]
    [InlineData(Staff.Bass, "G2", 66, 0)]
    [InlineData(Staff.Bass, "E3", 46, 0)]
    [InlineData(Staff.Bass, "E4", 18, 2)]
    public async Task Note_SitsOnItsLineOrSpaceWithTheLedgerLinesItNeeds(Staff staff, string note, double expectedY, int expectedLedgerLines)
    {
        string html = await RenderAsync(staff, note);

        Assert.Equal(expectedY, GetHeadY(html));
        Assert.Equal(expectedLedgerLines, Regex.Count(html, "<line x1=\"-8.4\""));
    }

    /// <summary>Two-octave scales reach far above the staff; the staff then moves down instead of losing the note.</summary>
    [Theory]
    [InlineData(Staff.Treble, "B6")]
    [InlineData(Staff.Treble, "D3")]
    [InlineData(Staff.Bass, "C1")]
    public async Task Note_FarOffTheStaff_StaysInsideThePicture(Staff staff, string note)
    {
        Assert.InRange(GetHeadY(await RenderAsync(staff, note)), 5, 94);
    }

    [Theory]
    [InlineData("F#4", 1)]
    [InlineData("Bb4", 1)]
    [InlineData("Fx4", 1)]
    [InlineData("F4", 0)]
    public async Task Accidental_IsDrawnBesideTheNote(string note, int expectedCount)
    {
        // The clef is the other outline.
        Assert.Equal(expectedCount + 1, Regex.Count(await RenderAsync(Staff.Treble, note), "<path "));
    }

    [Fact]
    public async Task ANumberInThePicture_NeverUsesTheLearnersDecimalComma()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.DoesNotMatch("=\"[^\"]*\\d,\\d", await RenderAsync(Staff.Treble, "F#4"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static double GetHeadY(string html) =>
        double.Parse(Regex.Match(html, "<ellipse cy=\"([^\"]+)\"").Groups[1].Value, CultureInfo.InvariantCulture);

    private static async Task<string> RenderAsync(Staff staff, string note)
    {
        Assert.True(Pitch.TryParse(note, out Pitch pitch));
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?>
        {
            [nameof(StaffPicture.Staff)] = staff,
            [nameof(StaffPicture.Notes)] = new[] { pitch },
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<StaffPicture>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
