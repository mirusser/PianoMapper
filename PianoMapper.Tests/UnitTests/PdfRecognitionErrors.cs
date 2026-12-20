namespace PianoMapper.Tests.UnitTests;

/// <param name="Pitches">Notes read at the right beat with the wrong pitch.</param>
/// <param name="Rhythms">Notes and rests read at the right beat with the wrong value.</param>
/// <param name="MissingOrExtra">Printed notes and rests not read at their beat, and read ones that are not printed there.</param>
/// <param name="Bars">Bars that are lost or invented, or whose notes or meter give them the wrong length.</param>
internal sealed record PdfRecognitionErrors(int Pitches, int Rhythms, int MissingOrExtra, int Bars);
