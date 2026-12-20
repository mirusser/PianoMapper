using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PianoMapper.Server.Omr;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// A page with one line of music in 3/4 for two staves, and what Audiveris makes of it: its MusicXML, its project file with
/// the picture of the page, and the PDF. Places within a bar are given in beats and, up and down, in lines and spaces above
/// the bottom line of the staff.
/// </summary>
internal sealed class RecognizedPage
{
    internal const int StaffSpace = 20;
    internal const int HeadWidth = 26;
    internal const int HeadHeight = 22;

    private const int Height = 700;
    private const int FirstBarLeft = 100;
    private const int BarWidth = 420;
    private const int ClefRoom = 240;
    private const int BeatWidth = 120;
    private const int NoteOffset = 60;
    private const int StaffHeight = 4 * StaffSpace;
    private const int DivisionsPerBeat = 8;
    private const int PixelsPerPoint = 2;
    private const int KnownFontSize = 1000;
    private const double MiddleOfClef = 4;

    // Any character can stand for a symbol, as long as it is always the same one.
    private const char HeadCharacter = 'o';
    private const char TrebleClefCharacter = '8';
    private const char BassClefCharacter = '6';
    private const char SharpCharacter = '#';

    private static readonly int[] StaffTops = [200, 440];
    private static readonly int[] BottomLineKeys = [30, 18];

    private readonly int bars;
    private readonly List<Chord> chords = [];
    private readonly List<(string Kind, string Shape, int? Staff, PageBox Box)> symbols = [];
    private readonly List<(char Character, PageBox Box)> characters = [];
    private readonly List<(PageBox Box, bool IsOval)> ink = [];

    internal RecognizedPage(int bars)
    {
        this.bars = bars;
        AddClef("G_CLEF", TrebleClefCharacter, staff: 1);
        AddClef("F_CLEF", BassClefCharacter, staff: 2);
    }

    private int Width => GetBarLeft(bars) + FirstBarLeft;

    /// <summary>Fills the bars with three quarters in each staff, so that nothing is missing in them.</summary>
    internal RecognizedPage AddGoodBars(params int[] indexes)
    {
        foreach (int bar in indexes)
        {
            AddQuarters(bar, staff: 1, 0, 1, 2);
            AddQuarters(bar, staff: 2, 0, 1, 2);
        }

        return this;
    }

    internal RecognizedPage AddQuarters(int bar, int staff, params double[] beats)
    {
        foreach (double beat in beats)
        {
            AddChord(bar, staff, beat, "quarter", 4);
        }

        return this;
    }

    /// <summary>Adds a chord that is printed and recognized.</summary>
    internal RecognizedPage AddChord(int bar, int staff, double beat, string type, params int[] positions) =>
        Add(new Chord(bar, staff, beat, type, positions), isPrinted: true);

    /// <summary>Adds a chord that Audiveris found no time for, so it is in the project file only.</summary>
    internal RecognizedPage AddDroppedChord(int bar, int staff, double beat, string type, params int[] positions) =>
        Add(new Chord(bar, staff, beat, type, positions) { IsTimed = false }, isPrinted: true);

    /// <summary>Adds a printed note that Audiveris took for another one.</summary>
    /// <param name="steps">How many lines and spaces too high.</param>
    internal RecognizedPage AddMisreadNote(int bar, int staff, double beat, int position, int steps, string notations = "") =>
        Add(new Chord(bar, staff, beat, "quarter", [position]) { MisreadBy = steps, Notations = notations }, isPrinted: true);

    /// <summary>Adds a note that Audiveris recognized in a piece of a beam.</summary>
    internal RecognizedPage AddInventedNote(int bar, int staff, double beat, int position, bool isTimed = true, string notations = "")
    {
        PageBox head = GetHeadBox(bar, staff, beat, position);
        ink.Add((head with { Width = head.Width + StaffSpace }, IsOval: false));
        return Add(new Chord(bar, staff, beat, "quarter", [position]) { IsTimed = isTimed, Notations = notations }, isPrinted: false);
    }

    /// <summary>Adds a printed note that Audiveris missed.</summary>
    internal RecognizedPage AddMissedNote(int bar, int staff, double beat, int position)
    {
        Print(HeadCharacter, GetHeadBox(bar, staff, beat, position));
        return this;
    }

    /// <summary>Adds a sharp right before a note.</summary>
    internal RecognizedPage AddSharp(int bar, int staff, double beat, int position, bool isRecognized = true)
    {
        PageBox head = GetHeadBox(bar, staff, beat, position);
        var box = new PageBox(head.Left - 24, head.CenterY - 24, 20, 48);
        characters.Add((SharpCharacter, box));
        ink.Add((box with { Width = 5 }, IsOval: false));
        ink.Add((box with { Left = box.Left + 14, Width = 5 }, IsOval: false));
        if (isRecognized)
        {
            symbols.Add(("alter", "SHARP", staff, box));
        }

        return this;
    }

    internal PageBox GetHeadBox(int bar, int staff, double beat, int position) => new(
        GetX(bar, beat),
        StaffTops[staff - 1] + StaffHeight - (position * StaffSpace / 2.0) - (HeadHeight / 2.0),
        HeadWidth,
        HeadHeight);

    internal ProjectPage ReadPage()
    {
        using var project = new AudiverisProject(CreateProject());
        return project.ReadPage(0);
    }

    internal AudiverisReading CreateReading(bool isScan) => new(CreateMusicXml(), string.Empty)
    {
        Project = CreateProject(),
        Pdf = isScan ? null : CreatePdf(),
    };

    /// <returns>The reading of a scan with these pages.</returns>
    internal static AudiverisReading CreateScan(params RecognizedPage[] pages) => new(
        RecognizedScore.Create(string.Concat(pages.Select((page, index) => page.CreateMeasures(isNewPage: index > 0)))), string.Empty)
    {
        Project = CreateArchive([.. pages.SelectMany((page, index) => new[]
        {
            ($"sheet#{index + 1}/sheet#{index + 1}.xml", page.CreateSheet()), ($"sheet#{index + 1}/BINARY.png", page.CreatePicture()),
        })]),
    };

    internal byte[] CreateMusicXml() => RecognizedScore.Create(CreateMeasures(isNewPage: false));

    private string CreateMeasures(bool isNewPage)
    {
        const string attributes = """
            <attributes>
              <divisions>8</divisions>
              <time><beats>3</beats><beat-type>4</beat-type></time>
              <staves>2</staves>
              <clef number="1"><sign>G</sign><line>2</line></clef>
              <clef number="2"><sign>F</sign><line>4</line></clef>
            </attributes>
            """;
        string start = (isNewPage ? "<print new-page=\"yes\"/>" : string.Empty) + attributes;
        return string.Concat(Enumerable.Range(0, bars).Select(bar =>
            $"<measure number=\"{bar + 1}\">{(bar == 0 ? start : string.Empty)}{CreateNotes(bar)}</measure>"));
    }

    /// <param name="change">Changes the XML of the page before it is written.</param>
    internal byte[] CreateProject(Action<XElement>? change = null) =>
        CreateArchive(("sheet#1/sheet#1.xml", CreateSheet(change)), ("sheet#1/BINARY.png", CreatePicture()));

    private byte[] CreateSheet(Action<XElement>? change = null)
    {
        var inters = new XElement("inters");
        var relations = new XElement("relations");
        foreach (var (index, symbol) in symbols.Index())
        {
            inters.Add(CreateSymbol($"s{index}", symbol.Kind, symbol.Shape, symbol.Staff, symbol.Box));
        }

        foreach (var (index, chord) in chords.Index())
        {
            AddTo(inters, relations, $"c{index}", chord);
        }

        var system = new XElement("system", Enumerable.Range(0, bars).Select(bar => new XElement(
            "stack", new XAttribute("left", GetBarLeft(bar)), new XAttribute("right", GetBarLeft(bar + 1)))));
        system.Add(
            new XElement("part",
                StaffTops.Select((top, index) => CreateStaff(index + 1, top)),
                Enumerable.Range(0, bars).Select(CreateMeasure)),
            new XElement("sig", inters, relations));
        var sheet = new XElement("sheet",
            new XElement("picture", new XAttribute("width", Width), new XAttribute("height", Height)),
            new XElement("scale", new XElement("interline", new XAttribute("main", StaffSpace))),
            new XElement("page", system));
        change?.Invoke(sheet);
        return Encoding.UTF8.GetBytes(sheet.ToString());
    }

    internal static byte[] CreateArchive(params (string Name, byte[] Content)[] files)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return output.ToArray();
    }

    internal byte[] CreatePdf()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(Width / PixelsPerPoint, Height / PixelsPerPoint);
        foreach (var (character, box) in characters)
        {
            // This tells how large the character is at a known size, and how far off its writing position.
            PdfRectangle unit = page.MeasureText($"{character}", KnownFontSize, new PdfPoint(0, 0), font)[0].BoundingBox;
            double size = box.Height / PixelsPerPoint / unit.Height;
            page.AddText($"{character}", KnownFontSize * size, new PdfPoint(
                (box.CenterX / PixelsPerPoint) - (size * (unit.Left + unit.Right) / 2),
                ((Height - box.CenterY) / PixelsPerPoint) - (size * (unit.Bottom + unit.Top) / 2)), font);
        }

        return builder.Build();
    }

    private static int GetBarLeft(int bar) => FirstBarLeft + (bar * BarWidth) + (bar > 0 ? ClefRoom : 0);

    private static double GetX(int bar, double beat) => GetBarLeft(bar) + (bar == 0 ? ClefRoom : 0) + NoteOffset + (beat * BeatWidth);

    private void AddClef(string shape, char character, int staff)
    {
        var box = new PageBox(
            FirstBarLeft + StaffSpace, StaffTops[staff - 1] + StaffHeight - (MiddleOfClef * StaffSpace / 2) - 60, 80, 120);
        symbols.Add(("clef", shape, staff, box));
        characters.Add((character, box));
    }

    private RecognizedPage Add(Chord chord, bool isPrinted)
    {
        chords.Add(chord);
        foreach (int position in isPrinted ? chord.Positions : [])
        {
            Print(HeadCharacter, GetHeadBox(chord.Bar, chord.Staff, chord.Beat, position));
        }

        return this;
    }

    private void Print(char character, PageBox box)
    {
        characters.Add((character, box));
        ink.Add((box, IsOval: true));
    }

    private string CreateNotes(int bar)
    {
        var xml = new StringBuilder();
        int cursor = 0;
        foreach (int staff in new[] { 1, 2 })
        {
            xml.Append(cursor == 0 ? string.Empty : $"<backup><duration>{cursor}</duration></backup>");
            cursor = 0;
            foreach (var chord in chords.Where(chord => chord.IsTimed && chord.Bar == bar && chord.Staff == staff))
            {
                int start = (int)(chord.Beat * DivisionsPerBeat);
                if (start > cursor)
                {
                    xml.Append($"<forward><duration>{start - cursor}</duration></forward>");
                    cursor = start;
                }

                foreach (var (index, position) in chord.Positions.Index())
                {
                    xml.Append(CreateNote(chord, position, isFirst: index == 0));
                }

                cursor += GetDuration(chord.Type);
            }
        }

        return xml.ToString();
    }

    private static string CreateNote(Chord chord, int position, bool isFirst)
    {
        double tenths = (GetX(chord.Bar, chord.Beat) - GetBarLeft(chord.Bar)) * 10 / StaffSpace;
        XElement pitch = MusicXmlPitch.Create(XNamespace.None, BottomLineKeys[chord.Staff - 1] + position + chord.MisreadBy, 0);
        return $"<note default-x=\"{tenths}\">{(isFirst ? string.Empty : "<chord/>")}{pitch}<duration>{GetDuration(chord.Type)}</duration>" +
            $"<voice>{(chord.Staff == 1 ? 1 : 5)}</voice><type>{chord.Type}</type><staff>{chord.Staff}</staff>{chord.Notations}</note>";
    }

    private static int GetDuration(string type) => type switch
    {
        "half" => 16,
        "quarter" => 8,
        "eighth" => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    private void AddTo(XElement inters, XElement relations, string id, Chord chord)
    {
        inters.Add(new XElement("head-chord", new XAttribute("id", id)));
        PageBox first = GetHeadBox(chord.Bar, chord.Staff, chord.Beat, chord.Positions[0]);
        inters.Add(CreateSymbol($"{id}-stem", "stem", string.Empty, chord.Staff, new PageBox(first.Right - 2, first.Top - 60, 3, 70)));
        relations.Add(CreateLink(id, $"{id}-stem", "chord-stem"));
        if (chord.Type == "eighth")
        {
            inters.Add(CreateSymbol($"{id}-flag", "flag", "FLAG_1", chord.Staff, new PageBox(first.Right, first.Top - 60, 20, 40)));
            relations.Add(CreateLink($"{id}-flag", $"{id}-stem", "flag-stem"));
        }

        foreach (int position in chord.Positions)
        {
            string shape = chord.Type == "half" ? PrintedSymbol.VoidNotehead : PrintedSymbol.BlackNotehead;
            XElement head = CreateSymbol(
                $"{id}-{position}", ProjectPage.HeadKind, shape, chord.Staff, GetHeadBox(chord.Bar, chord.Staff, chord.Beat, position));
            head.Add(new XAttribute("pitch", (ProjectStaff.TopLinePosition / 2) - position));
            inters.Add(head);
            relations.Add(CreateLink(id, $"{id}-{position}", "containment"));
        }
    }

    private static XElement CreateSymbol(string id, string kind, string shape, int? staff, PageBox box) => new(
        kind,
        new XAttribute("id", id),
        shape.Length == 0 ? null : new XAttribute("shape", shape),
        staff is null ? null : new XAttribute("staff", staff),
        new XAttribute("grade", "0.8"),
        new XElement("bounds",
            new XAttribute("x", box.Left), new XAttribute("y", box.Top), new XAttribute("w", box.Width), new XAttribute("h", box.Height)));

    private static XElement CreateLink(string source, string target, string kind) =>
        new("relation", new XAttribute("source", source), new XAttribute("target", target), new XElement(kind));

    private XElement CreateStaff(int number, int top) => new(
        "staff",
        new XAttribute("id", number),
        new XElement("lines", Enumerable.Range(0, 5).Select(line => new XElement(
            "line",
            new XElement("point", new XAttribute("x", FirstBarLeft), new XAttribute("y", top + (line * StaffSpace))),
            new XElement("point", new XAttribute("x", GetBarLeft(bars)), new XAttribute("y", top + (line * StaffSpace)))))));

    private XElement CreateMeasure(int bar)
    {
        (int Index, Chord Chord)[] own = [.. chords.Index().Where(chord => chord.Item.Bar == bar)];
        return new XElement(
            "measure",
            own.Length == 0 ? null : new XElement("head-chords", string.Join(' ', own.Select(chord => $"c{chord.Index}"))),
            own.Where(chord => chord.Chord.IsTimed).Select(chord => new XElement(
                "voice",
                new XElement("slots", new XElement("entry", new XElement("value", new XAttribute("chord", $"c{chord.Index}")))))));
    }

    private byte[] CreatePicture()
    {
        using var image = new Image<L8>(Width, Height, new L8(byte.MaxValue));
        foreach (int y in StaffTops.SelectMany(top => Enumerable.Range(0, 5).Select(line => top + (line * StaffSpace))))
        {
            Fill(image, new PageBox(FirstBarLeft, y, GetBarLeft(bars) - FirstBarLeft, 2), isOval: false);
        }

        foreach (var (box, isOval) in ink)
        {
            Fill(image, box, isOval);
        }

        using var output = new MemoryStream();
        image.SaveAsPng(output);
        return output.ToArray();
    }

    private static void Fill(Image<L8> image, PageBox box, bool isOval)
    {
        for (int y = (int)box.Top; y < box.Bottom; y++)
        {
            for (int x = (int)box.Left; x < box.Right; x++)
            {
                double across = (x + 0.5 - box.CenterX) * 2 / box.Width;
                double down = (y + 0.5 - box.CenterY) * 2 / box.Height;
                if (!isOval || (across * across) + (down * down) <= 1)
                {
                    image[x, y] = new L8(0);
                }
            }
        }
    }

    /// <param name="Beat">Where it is printed. In the MusicXML it starts there too, or as soon as the one before it ends.</param>
    private sealed record Chord(int Bar, int Staff, double Beat, string Type, int[] Positions)
    {
        internal bool IsTimed { get; init; } = true;

        internal int MisreadBy { get; init; }

        internal string Notations { get; init; } = string.Empty;
    }
}
