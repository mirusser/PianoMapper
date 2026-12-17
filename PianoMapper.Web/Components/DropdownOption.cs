namespace PianoMapper.Web.Components;

/// <summary>One choice of a <see cref="DropdownSelect"/>.</summary>
/// <param name="Value">What the change event reports, as a native select's option value would.</param>
/// <param name="Label">The short name, shown in the list and on the closed control.</param>
/// <param name="Hint">A second line in the list only, e.g. "self-paced"; null for none.</param>
public sealed record DropdownOption(string Value, string Label, string? Hint = null);
