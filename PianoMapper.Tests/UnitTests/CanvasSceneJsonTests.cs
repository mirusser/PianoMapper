using System.Text.Json;
using System.Runtime.InteropServices;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class CanvasSceneJsonTests
{
    [Fact]
    public void Serialize_PackedLiveUpdate_TransfersGeometryOutsideJson()
    {
        var rowBase = new GrandStaffScene([], [], [], ShouldClipNotesAtClefs: true);
        var first = new GrandStaffScene([], [], [new GrandStaffNote("C4", -0.5, 0.2, 0.1, false)]);
        var second = new GrandStaffScene([], [], [new GrandStaffNote("D#4", 0.1, 0.3, 0.08, true, DurationGrowthLimitX: 0.3)]);
        GrandStaffScene current = new LiveGrandStaffRowParts(rowBase, [first, second]).Compose();
        GrandStaffScene previous = new LiveGrandStaffRowParts(rowBase, [first, new GrandStaffScene([], [], [])]).Compose();

        var update = new CanvasSceneJson(current, previous, PackLive: true);
        string json = JsonSerializer.Serialize(update, JsonSerializerOptions.Web);
        Assert.Equal("{\"livePacked\":true}", json);
        byte[] packet = Assert.IsType<byte[]>(update.PackedScene);
        // Header, base scene, unchanged first measure marker, then the second measure's count and label.
        double[] values = MemoryMarshal.Cast<byte, double>(packet).ToArray();
        Assert.Equal([1d, 2, 1, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 1, 0, 0, 0, 3, 'D', '#', '4'], values.Take(22));
    }

    [Fact]
    public void Serialize_LiveRowUpdate_OnlySerializesChangedMeasureGeometry()
    {
        var rowBase = new GrandStaffScene([], [], []);
        var first = new GrandStaffScene([], [], [new GrandStaffNote("C4", -0.5, 0, 0.1, false)]);
        var second = new GrandStaffScene([], [], [new GrandStaffNote("D4", 0, 0, 0.1, false)]);
        GrandStaffScene previous = new LiveGrandStaffRowParts(rowBase, [first, second]).Compose();
        var updatedSecond = second with { Notes = [.. second.Notes, new GrandStaffNote("E4", 0.1, 0, 0.1, false)] };
        GrandStaffScene current = new LiveGrandStaffRowParts(rowBase, [first, updatedSecond]).Compose();

        using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(
            new CanvasSceneJson(current, previous), JsonSerializerOptions.Web));
        JsonElement measures = document.RootElement.GetProperty("liveMeasures");
        Assert.Equal(JsonValueKind.Null, measures[0].ValueKind);
        Assert.Equal(2, measures[1].GetProperty("notes").GetArrayLength());
    }

    // canvas.js reads the names and numbers that Blazor's own options give.
    [Fact]
    public void Serialize_SceneWithEveryKindOfPart_GivesWhatBlazorsOptionsGive()
    {
        var scene = new GrandStaffScene(
            [new GrandStaffLine(-1, 0.5, 1, 0.5, GrandStaffLineKind.Staff)],
            [new GrandStaffGlyph("♯", 0.1, 0.2, GrandStaffGlyphKind.Accidental, 0.3, NoteX: 0.4)],
            [new GrandStaffNote("C#4", 0.1, 0.2, 1.5, IsActive: true, HasStem: true, Address: new ScoreNoteAddress(1, 2), Tremolo: new GrandStaffTremolo(3, 0.3))],
            ShouldClipNotesAtClefs: true)
        {
            Beams = [new GrandStaffBeam(0, 0.1, 0.2, 0.3, 2, StemDirection.Down)],
            Ties = [new GrandStaffTie(0, 0.1, 0.2, 0.3, StemDirection.Up, false, 0.4, 0.5, 0.6)],
            Bands = [new GrandStaffBand(0, 0.1, 0.2, 0.3)],
            Slurs = [new GrandStaffSlur(0, 0.1, 0.2, 0.3, StemDirection.Down, new GrandStaffGraceSlurEnd(0, 0, true))],
            ArpeggioMarks = [new GrandStaffArpeggioMark(0, 0.1, 0.2, true)],
            EndingBrackets = [new GrandStaffEndingBracket(0, 0.1, 0.2, "1.", true, false)],
            TupletBrackets = [new GrandStaffTupletBracket(0, 0.1, 0.2, "3")],
            Directions = [new GrandStaffDirection(GrandStaffDirectionKind.Dynamics, "mf", 0.1, 0.2)],
            LengthBars = [new GrandStaffLengthBar(0, 0.1, 0.2, true, false, 3, true, 0.4, 0.5)],
            HeadShifts = [new GrandStaffHeadShift(0.1, 0.2, 1.15, 0.3)],
            GraceGroups =
            [
                new GrandStaffGraceGroup(
                    0.1,
                    false,
                    [new GrandStaffGraceChord([new GrandStaffGraceHead(0.1, false, "♯")], [0.2], StemDirection.Up, 0.3, 2, false, true)]),
            ],
            VerticalFitScale = 0.8,
        };

        string json = JsonSerializer.Serialize(new CanvasSceneJson(scene), JsonSerializerOptions.Web);

        Assert.Equal(JsonSerializer.Serialize(scene, JsonSerializerOptions.Web), json);
        Assert.DoesNotContain(":[]", json, StringComparison.Ordinal);
    }
}
