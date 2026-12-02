namespace PianoMapper.Scores;

public static class SavedScoreApiRoutes
{
    public const string Collection = "/api/scores";

    public static string ById(Guid id) => $"{Collection}/{id}";

    public static string Source(Guid id) => $"{ById(id)}/source";

    /// <summary>The saved score as it is now, written as compressed MusicXML.</summary>
    public static string Export(Guid id) => $"{ById(id)}/export";

    public static string Title(Guid id) => $"{ById(id)}/title";

    public static string List(int page, int pageSize, string? title)
    {
        string route = $"{Collection}?page={page}&pageSize={pageSize}";
        return string.IsNullOrWhiteSpace(title)
            ? route
            : $"{route}&title={Uri.EscapeDataString(title)}";
    }
}
