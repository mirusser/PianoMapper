namespace PianoMapper.Web.Components;

/// <summary>
/// Whether a <see cref="DropdownSelect"/>'s list is open and which option the keyboard is on, following the WAI-ARIA
/// select-only combobox pattern: focus stays on the control and the active option is pointed at, not focused.
/// </summary>
internal sealed class DropdownSelectState(TimeProvider? timeProvider = null)
{
    /// <summary>Keys typed closer together than this search as one word ("1", "2" finds "12").</summary>
    internal static readonly TimeSpan TypeAheadPause = TimeSpan.FromMilliseconds(500);

    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;
    private string typed = string.Empty;
    private long lastTypedTimestamp;

    internal bool IsOpen { get; private set; }

    /// <summary>The option the arrow keys are on while the list is open, or -1 when there is none.</summary>
    internal int ActiveIndex { get; private set; } = -1;

    /// <summary>Opens the list on the chosen option, or on the first when none is chosen.</summary>
    internal void Open(IReadOnlyList<DropdownOption> options, int selectedIndex)
    {
        ArgumentNullException.ThrowIfNull(options);
        IsOpen = true;
        ActiveIndex = options.Count == 0 ? -1 : Math.Clamp(selectedIndex, 0, options.Count - 1);
        typed = string.Empty;
    }

    internal void Close() => IsOpen = false;

    internal void Toggle(IReadOnlyList<DropdownOption> options, int selectedIndex)
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open(options, selectedIndex);
        }
    }

    /// <summary>
    /// Handles a key pressed on the control, by its <c>KeyboardEvent.key</c>. Returns the index of the option it chose,
    /// which closes the list, or null.
    /// </summary>
    internal int? HandleKeyDown(string key, IReadOnlyList<DropdownOption> options, int selectedIndex)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!IsOpen)
        {
            return OpenWithKey(key, options, selectedIndex);
        }

        int last = options.Count - 1;
        switch (key)
        {
            case "ArrowDown":
                ActiveIndex = Math.Min(ActiveIndex + 1, last);
                return null;
            case "ArrowUp":
                ActiveIndex = Math.Max(ActiveIndex - 1, Math.Min(0, last));
                return null;
            case "Home":
                ActiveIndex = Math.Min(0, last);
                return null;
            case "End":
                ActiveIndex = last;
                return null;
            case "Enter" or " " or "Tab":
                Close();
                return ActiveIndex >= 0 ? ActiveIndex : null;
            case "Escape":
                Close();
                return null;
            default:
                TypeAhead(key, options);
                return null;
        }
    }

    private int? OpenWithKey(string key, IReadOnlyList<DropdownOption> options, int selectedIndex)
    {
        switch (key)
        {
            case "ArrowDown" or "ArrowUp" or "Enter" or " ":
                Open(options, selectedIndex);
                break;
            case "Home":
                Open(options, 0);
                break;
            case "End":
                Open(options, options.Count - 1);
                break;
            default:
                if (IsTypedCharacter(key))
                {
                    Open(options, selectedIndex);
                    TypeAhead(key, options);
                }

                break;
        }

        return null;
    }

    /// <summary>
    /// Moves to the option whose label starts with what was typed. A letter typed again and again goes on to the next
    /// option starting with it, as a native select does.
    /// </summary>
    private void TypeAhead(string key, IReadOnlyList<DropdownOption> options)
    {
        if (!IsTypedCharacter(key) || options.Count == 0)
        {
            return;
        }

        long now = timeProvider.GetTimestamp();
        if (timeProvider.GetElapsedTime(lastTypedTimestamp, now) > TypeAheadPause)
        {
            typed = string.Empty;
        }

        typed += key;
        lastTypedTimestamp = now;
        bool isOneLetterRepeated = typed.All(letter => char.ToUpperInvariant(letter) == char.ToUpperInvariant(typed[0]));
        string search = isOneLetterRepeated ? typed[..1] : typed;
        int start = isOneLetterRepeated ? ActiveIndex + 1 : Math.Max(ActiveIndex, 0);
        for (int offset = 0; offset < options.Count; offset++)
        {
            int index = (start + offset) % options.Count;
            if (options[index].Label.StartsWith(search, StringComparison.OrdinalIgnoreCase))
            {
                ActiveIndex = index;
                return;
            }
        }
    }

    // KeyboardEvent.key is one character for printable keys and a name ("Shift", "F5") for the rest.
    private static bool IsTypedCharacter(string key) => key.Length == 1 && !char.IsControl(key[0]) && key != " ";
}
