namespace PianoMapper.Web.Components;

/// <summary>What <see cref="ConfirmDialog"/> asks: a short question, one line about what would be lost, and its two answers.</summary>
internal sealed record ConfirmQuestion(string Title, string Detail, string ConfirmLabel, string CancelLabel);
