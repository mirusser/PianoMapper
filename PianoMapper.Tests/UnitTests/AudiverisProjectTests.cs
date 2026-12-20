using System.Xml;
using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisProjectTests
{
    // What the project files of real readings hold must match the score that was written from them.
    [Theory]
    [InlineData("bach-minuet-bwv-anh120")]
    [InlineData("pathetique-page-1")]
    [InlineData("chopin-prelude-9")]
    [InlineData("Mozart_K331_1st-mov")]
    public void ReadPage_StoredRecognition_HasTheBarsOfItsScore(string name)
    {
        AudiverisReading reading = RecognizedScore.ReadStored(name);
        XElement[] measures = [.. MusicXmlArchive.Open(reading.CompressedMusicXml).Score.Descendants("measure")];
        using var project = new AudiverisProject(reading.Project!);

        ProjectPage page = project.ReadPage(0);

        Assert.Equal(1, project.PageCount);
        Assert.Equal(1, project.GetPageNumber(0));
        Assert.Equal(
            measures.Select(measure => measure.Elements("note").Count(note => note.Element("pitch") is not null)),
            page.Bars.Select(bar => bar.Chords.Where(chord => chord is { IsTimed: true, IsRest: false }).Sum(chord => chord.Symbols.Count)));
    }

    [Fact]
    public void ReadPage_ChordInNoVoice_IsNotTimed()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddChord(0, staff: 1, 0, "eighth", 2, 4).AddDroppedChord(0, staff: 2, 1, "half", 6);

        ProjectBar bar = Assert.Single(page.ReadPage().Bars);

        Assert.Collection(
            bar.Chords,
            chord => Assert.Equal((true, "1", 2, 1, (bool?)true), (chord.IsTimed, chord.Staff, chord.Symbols.Count, chord.Flags, chord.HasStemUp)),
            chord => Assert.Equal((false, "2", 1, 0, (bool?)true), (chord.IsTimed, chord.Staff, chord.Symbols.Count, chord.Flags, chord.HasStemUp)));
        Assert.Equal([1, 2], bar.Staves.Select(staff => staff.Number));
    }

    // Audiveris counts the clef or meter that announces the next line as a bar, but does not write it into the score.
    [Fact]
    public void ReadPage_BarWithoutNotes_IsLeftOut() =>
        Assert.Equal(2, new RecognizedPage(bars: 3).AddGoodBars(0, 2).ReadPage().Bars.Count);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadLayout_TwoPartsWithSharedStacks_ChecksTheirActualBarlines(bool aligned)
    {
        byte[] content = new RecognizedPage(bars: 1).AddGoodBars(0).CreateProject(sheet =>
        {
            XElement system = sheet.Descendants("system").Single();
            XElement upper = system.Element("part")!;
            upper.SetAttributeValue("id", "1");
            system.Element("stack")!.SetAttributeValue("id", "1");
            XElement lower = new XElement(upper);
            lower.SetAttributeValue("id", "2");
            upper.Elements("staff").Last().Remove();
            lower.Elements("staff").First().Remove();
            upper.AddAfterSelf(lower);
            foreach (var (index, part) in new[] { upper, lower }.Index())
            {
                XElement measure = part.Element("measure")!;
                measure.SetAttributeValue("id", "1");
                measure.Element("head-chords")!.Value = string.Join(' ', Enumerable.Range(index * 3, 3).Select(chord => $"c{chord}"));
                measure.Elements("voice").Where((_, voice) => voice / 3 != index).Remove();
                string id = $"right-{index}";
                measure.Add(new XElement("right-barline", new XElement("staff-barlines", id)));
                system.Descendants("inters").Single().Add(new XElement("staff-barline", new XAttribute("id", id), new XAttribute("staff", index + 1),
                    new XElement("bounds", new XAttribute("x", aligned || index == 0 ? 760 : 810),
                        new XAttribute("y", 200 + (index * 240)), new XAttribute("w", 3), new XAttribute("h", 80))));
            }
        });
        using var project = new AudiverisProject(content);

        Assert.Equal(aligned, Assert.Single(project.ReadLayout(0)).HasAlignedParts);
        if (aligned)
        {
            ProjectBar bar = Assert.Single(project.ReadPage(0).Bars);
            Assert.Equal(2, bar.Staves.Count);
            Assert.Equal(6, bar.Chords.Count);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => project.ReadPage(0));
        }
    }

    // Four lines and spaces above the staff, the note below stands 48 pixels from it: 12 for each, and not 10 as on the staff.
    [Fact]
    public void ReadPage_NoteOnALedgerLine_TellsHowFarApartThoseStand()
    {
        byte[] content = new RecognizedPage(bars: 1).AddChord(0, staff: 1, 0, "quarter", 12).CreateProject(sheet =>
        {
            XAttribute top = sheet.Descendants("head").Single().Element("bounds")!.Attribute("y")!;
            top.SetValue((double)top - 8);
        });
        using var project = new AudiverisProject(content);

        ProjectStaff staff = project.ReadPage(0).Bars[0].Staves[0];

        Assert.Equal((12, 10), (staff.StepAbove, staff.StepBelow));
    }

    [Fact]
    public void PageCount_PagesInAnyOrder_AreCountedByTheirNumber()
    {
        using var project = new AudiverisProject(RecognizedPage.CreateArchive(
            ("book.xml", []), ("sheet#10/sheet#10.xml", []), ("sheet#2/sheet#2.xml", []), ("sheet#2/BINARY.png", [])));

        Assert.Equal([2, 10], Enumerable.Range(0, project.PageCount).Select(project.GetPageNumber));
    }

    public static TheoryData<string> UnexpectedPages => ["no staff", "four lines", "two instruments", "no scale", "no place"];

    [Theory]
    [MemberData(nameof(UnexpectedPages))]
    public void ReadPage_UnexpectedStructure_Throws(string difference)
    {
        byte[] content = new RecognizedPage(bars: 1).AddGoodBars(0).CreateProject(sheet =>
        {
            XElement part = sheet.Descendants("part").Single();
            switch (difference)
            {
                case "no staff":
                    part.Elements("staff").Remove();
                    break;
                case "four lines":
                    part.Descendants("line").First().Remove();
                    break;
                case "two instruments":
                    part.AddAfterSelf(new XElement(part));
                    break;
                case "no scale":
                    sheet.Element("scale")!.Remove();
                    break;
                case "no place":
                    sheet.Descendants("head").First().Element("bounds")!.SetAttributeValue("x", "NaN");
                    break;
            }
        });
        using var project = new AudiverisProject(content);

        Assert.Throws<InvalidDataException>(() => project.ReadPage(0));
    }

    [Fact]
    public void ReadPage_DocumentType_Throws()
    {
        using var project = new AudiverisProject(RecognizedPage.CreateArchive(
            ("sheet#1/sheet#1.xml", "<!DOCTYPE sheet [<!ENTITY a \"a\">]><sheet>&a;</sheet>"u8.ToArray())));

        Assert.Throws<XmlException>(() => project.ReadPage(0));
    }

    // A few kilobytes can expand to any size.
    [Fact]
    public void ReadPage_PageExpandsBeyondTheLimit_Throws()
    {
        using var project = new AudiverisProject(RecognizedPage.CreateArchive(("sheet#1/sheet#1.xml", new byte[(32 * 1024 * 1024) + 1])));

        Assert.Throws<InvalidDataException>(() => project.ReadPage(0));
    }
}
