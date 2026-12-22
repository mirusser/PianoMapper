namespace PianoMapper.Web.Components;

/// <summary>What <see cref="ConfirmDialog"/> asks: a short question, one line about what would be lost, and its two answers.</summary>
internal sealed record ConfirmQuestion(string Title, string Detail, string ConfirmLabel, string CancelLabel)
{
    /// <summary>True when the confirm answer deletes something: it is then the red danger button, not the primary one.</summary>
    internal bool IsDestructive { get; init; }

    /// <summary>Words of <see cref="Detail"/> drawn as a link that opens in a new tab.</summary>
    internal ConfirmLink? DetailLink { get; init; }
}
