using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Server.Persistence;

internal static class SavedScoreEndpoints
{
    internal static IEndpointRouteBuilder MapSavedScoreEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(SavedScoreApiRoutes.Collection, ListAsync);
        endpoints.MapGet($"{SavedScoreApiRoutes.Collection}/{{id:guid}}", FindAsync);
        endpoints.MapGet($"{SavedScoreApiRoutes.Collection}/{{id:guid}}/source", FindSourceAsync);
        endpoints.MapGet($"{SavedScoreApiRoutes.Collection}/{{id:guid}}/export", ExportAsync);
        endpoints.MapPost(SavedScoreApiRoutes.Collection, CreateAsync);
        endpoints.MapPut($"{SavedScoreApiRoutes.Collection}/{{id:guid}}", UpdateAsync);
        endpoints.MapPut($"{SavedScoreApiRoutes.Collection}/{{id:guid}}/title", RenameAsync);
        endpoints.MapDelete($"{SavedScoreApiRoutes.Collection}/{{id:guid}}", DeleteAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        SavedScoreRepository repository,
        int page = 1,
        int pageSize = SavedScorePage.DefaultPageSize,
        string? title = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > SavedScorePage.MaximumPageSize)
        {
            return Results.BadRequest("The page and page size are invalid.");
        }

        var scores = await repository.ListAsync(page, pageSize, title, cancellationToken).ConfigureAwait(false);
        return Results.Ok(scores);
    }

    private static async Task<IResult> FindAsync(
        Guid id,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        var savedScore = await repository.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return savedScore is null ? Results.NotFound() : Results.Ok(savedScore);
    }

    private static async Task<IResult> FindSourceAsync(
        Guid id,
        ScoreArtifactRepository repository,
        CancellationToken cancellationToken)
    {
        SavedScoreArtifact? artifact = await repository.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return artifact is null
            ? Results.NotFound()
            : Results.File(artifact.Content, ScoreImageApi.CompressedMusicXmlMediaType, DownloadName(artifact.Title));
    }

    private static async Task<IResult> ExportAsync(
        Guid id,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        SavedScoreDetails? savedScore = await repository.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return savedScore is null
            ? Results.NotFound()
            : Results.File(
                new MusicXmlScoreWriter().Write(savedScore.Score),
                ScoreImageApi.CompressedMusicXmlMediaType,
                DownloadName(savedScore.Score.Title));
    }

    private static string DownloadName(string title)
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

    private static async Task<IResult> CreateAsync(
        Score score,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        var savedScore = await repository.CreateAsync(score, cancellationToken).ConfigureAwait(false);
        return Results.Created(SavedScoreApiRoutes.ById(savedScore.Id), savedScore);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        Score score,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        var savedScore = await repository.UpdateAsync(id, score, cancellationToken).ConfigureAwait(false);
        return savedScore is null ? Results.NotFound() : Results.Ok(savedScore);
    }

    private static async Task<IResult> RenameAsync(
        Guid id,
        SavedScoreTitle title,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        bool wasRenamed = await repository.RenameAsync(id, title.Title, cancellationToken).ConfigureAwait(false);
        return wasRenamed ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        SavedScoreRepository repository,
        CancellationToken cancellationToken)
    {
        bool wasDeleted = await repository.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        return wasDeleted ? Results.NoContent() : Results.NotFound();
    }
}
