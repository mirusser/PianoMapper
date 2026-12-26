using System.Xml.Linq;

namespace PianoMapper.Music;

// Grace notes take no time, so they are read beside the measure's notes instead of among them.
public sealed partial class MusicXmlScoreReader
{
    private const int DefaultGraceNoteDenominator = 8;
    private const string GraceElementName = "grace";
    private const string MarkOnGraceNoteWarning = "mark on a grace note";

    private static readonly string[] GraceNoteMarkElements =
    [
        TechnicalElementName, FermataElementName, ArticulationsElementName, OrnamentsElementName, AccidentalMarkElementName,
        "arpeggiate", "non-arpeggiate", "glissando", "slide",
    ];

    private static ScoreGraceNote? ParseGraceNote(
        XElement noteElement,
        XElement graceElement,
        double beatOffset,
        Staff staff,
        int soundingOctavesAboveNotated,
        MusicXmlImportWarnings warnings)
    {
        ValidateNoteElements(noteElement);
        ReportIgnoredNoteContent(noteElement, warnings);
        if (noteElement.Attribute(PrintObjectAttributeName)?.Value == "no")
        {
            warnings.Add(HiddenNoteWarning);
            return null;
        }

        bool hasMark = HasTieStart(noteElement) ||
            FindChild(noteElement, DotElementName) is not null ||
            GraceNoteMarkElements.Any(name =>
                FindChild(noteElement, NotationsElementName) is { } notations && FindChild(notations, name) is not null);
        if (hasMark)
        {
            warnings.Add(MarkOnGraceNoteWarning);
        }

        int denominator = FindChild(noteElement, TypeElementName) is { } typeElement
            ? ParseNoteType(typeElement)
            : DefaultGraceNoteDenominator;
        return new ScoreGraceNote(
            ParsePitch(RequiredChild(noteElement, PitchElementName)),
            new NoteValue(denominator),
            beatOffset,
            staff,
            HasSlash: graceElement.Attribute("slash")?.Value == "yes",
            IsChordContinuation: FindChild(noteElement, ChordElementName) is not null,
            StemDirection: ParseStem(noteElement).Direction,
            Accidental: ParseAccidental(noteElement, warnings),
            Slur: ParseSlur(noteElement),
            SoundingOctavesAboveNotated: soundingOctavesAboveNotated)
        {
            Beams = ParseBeams(noteElement),
            Voice = FindChild(noteElement, VoiceElementName)?.Value.Trim() ?? "1",
        };
    }
}
