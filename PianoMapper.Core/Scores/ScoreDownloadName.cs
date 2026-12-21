namespace PianoMapper.Scores;

public static class ScoreDownloadName
{
    public static string ForTitle(string title)
    {
        const int maximumLength = 200;
        const string suffix = ScoreImageApi.ImprovedTitleSuffix;
        string name = new(title.Select(character => char.IsControl(character) || "<>:\"/\\|?*".Contains(character)
            ? '_'
            : character).ToArray());
        name = name.Trim(' ', '.');
        if (name.Length == 0)
        {
            name = "score";
        }

        if (name.Length > maximumLength)
        {
            bool hasSuffix = name.EndsWith(suffix, StringComparison.Ordinal);
            int prefixLength = hasSuffix ? maximumLength - suffix.Length : maximumLength;
            if (char.IsHighSurrogate(name[prefixLength - 1]))
            {
                prefixLength--;
            }
            name = name[..prefixLength] + (hasSuffix ? suffix : string.Empty);
        }

        return name + ".mxl";
    }
}
