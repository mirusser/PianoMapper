namespace PianoMapper.Web.Components;

/// <summary>A link in a <see cref="ConfirmQuestion"/>'s detail: <paramref name="Text"/> is part of the detail.</summary>
internal sealed record ConfirmLink(string Text, Uri Address);
