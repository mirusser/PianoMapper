namespace PianoMapper.Tests.UnitTests;

/// <param name="WrongBars">The printed numbers, counted from 1, of the bars in <see cref="PdfRecognitionErrors.Bars"/>.</param>
/// <param name="Details">One line per note or rest error.</param>
internal sealed record PdfRecognitionReport(PdfRecognitionErrors Errors, IReadOnlyList<int> WrongBars, IReadOnlyList<string> Details);
