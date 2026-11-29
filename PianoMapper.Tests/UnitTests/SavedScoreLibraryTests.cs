using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Components;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class SavedScoreLibraryTests
{
    private static readonly TimeSignature fourFour = new(4, new NoteValue(4));
    private static readonly TimeSignature threeFour = new(3, new NoteValue(4));
    private static readonly TimeSignature twoFour = new(2, new NoteValue(4));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_RepeatsDoNotFitTheShownMeter_SavesThemInTheImportedMeterAndSaysSo(bool isSavedAlready)
    {
        Score imported = RepeatScore();

        var (saved, method, html) = await SaveAsync(
            imported, ScoreTiming.Apply(imported, threeFour, new Tempo(90)), isSavedAlready ? Guid.NewGuid() : null);

        Assert.Equal(isSavedAlready ? HttpMethod.Put : HttpMethod.Post, method);
        Assert.Equal(fourFour, saved.TimeSignature);
        Assert.Equal(90, saved.Tempo.BeatsPerMinute);
        Assert.Equal(imported.Measures.Select(measure => measure.LeftBarline), saved.Measures.Select(measure => measure.LeftBarline));
        Assert.Equal(imported.Measures.Select(measure => measure.RightBarline), saved.Measures.Select(measure => measure.RightBarline));
        Assert.Contains("Saved Repeats in 4/4", html, StringComparison.Ordinal);
        Assert.Contains("do not fit 3/4", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_RepeatsFitTheShownMeter_SavesTheScoreAsShown()
    {
        Score imported = RepeatScore();
        Score shown = ScoreTiming.Apply(imported, twoFour, new Tempo(90));

        var (saved, _, html) = await SaveAsync(imported, shown, Guid.NewGuid());

        Assert.Equal(twoFour, saved.TimeSignature);
        Assert.Equal(shown.Measures.Count, saved.Measures.Count);
        Assert.Contains("Saved Repeats.", html, StringComparison.Ordinal);
    }

    // Three 4/4 measures; the repeat starts at beat 4 and the ending at beat 8, neither of them a barline in 3/4.
    private static Score RepeatScore()
    {
        ScoreMeasure Measure(int index, ScoreBarline? left = null, ScoreBarline? right = null) => new(
            [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), index, 0, Staff.Treble)],
            [],
            LeftBarline: left,
            RightBarline: right);

        return new Score(
            "Repeats",
            fourFour,
            new Tempo(120),
            0,
            [
                Measure(0),
                Measure(1, left: new ScoreBarline(Repeat: ScoreRepeatDirection.Forward)),
                Measure(
                    2,
                    left: new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                    right: new ScoreBarline(
                        Repeat: ScoreRepeatDirection.Backward,
                        Ending: new ScoreEnding("1", ScoreEndingType.Stop))),
            ]);
    }

    private static async Task<(Score Saved, HttpMethod Method, string Html)> SaveAsync(Score imported, Score shown, Guid? savedScoreId)
    {
        var handler = new SavingHandler();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(new SavedScoreClient(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") }))
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SavedScoreLibrary? library = null;
            LibraryHost? host = null;
            var root = await renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(LibraryHost.Imported)] = imported,
                [nameof(LibraryHost.Shown)] = shown,
                [nameof(LibraryHost.SavedScoreId)] = savedScoreId,
                [nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                    (host, library) = (capturedHost, capturedLibrary)),
            }));
            await library!.SaveAsync();
            // SaveAsync runs outside an event handler here, so nothing has rendered the new status yet.
            host!.Render();
            return root.ToHtmlString();
        });

        return (handler.Saved!, handler.Method!, html);
    }

    // Renders the library and hands out the instance, so its save button's handler can be called.
    private sealed class LibraryHost : ComponentBase
    {
        [Parameter]
        public Score? Imported { get; set; }

        [Parameter]
        public Score? Shown { get; set; }

        [Parameter]
        public Guid? SavedScoreId { get; set; }

        [Parameter]
        public Action<LibraryHost, SavedScoreLibrary>? Captured { get; set; }

        public void Render() => StateHasChanged();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<SavedScoreLibrary>(0);
            builder.AddComponentParameter(1, nameof(SavedScoreLibrary.ImportedScore), Imported);
            builder.AddComponentParameter(2, nameof(SavedScoreLibrary.CurrentScore), Shown);
            builder.AddComponentParameter(3, nameof(SavedScoreLibrary.CurrentSavedScoreId), SavedScoreId);
            builder.AddComponentReferenceCapture(4, library => Captured?.Invoke(this, (SavedScoreLibrary)library));
            builder.CloseComponent();
        }
    }

    private sealed class SavingHandler : HttpMessageHandler
    {
        public Score? Saved { get; private set; }

        public HttpMethod? Method { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new SavedScorePage([], 0)) };
            }

            Method = request.Method;
            Saved = await request.Content!.ReadFromJsonAsync<Score>(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new SavedScoreDetails(Guid.NewGuid(), Saved!, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)),
            };
        }
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
