using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PianoMapper.Server.Omr;
using PianoMapper.Tests.IntegrationTests;

namespace PianoMapper.Tests.UnitTests;

public sealed class OpenRouterScoreReviewClientTests
{
    /// <summary>The learner's key, passed with each call; "secret" is what the log checks look for.</summary>
    private const string Key = "sk-or-v1-secret";

    private const string NoChanges =
        "{\"version\":2,\"coverage\":\"complete\",\"uncertain\":false,\"operations\":[],\"unsupportedChanges\":[],\"summary\":\"No differences found.\"}";

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task ReviewAsync_ValidResponse_SendsOriginalImageXmlAndStructuredSchema()
    {
        var handler = new ReviewHandler(_ => Success());
        var client = CreateClient(handler);
        byte[] image = [0, 1, 2, 3];

        ScoreReviewResult result = await client.ReviewAsync(image, "image/png", "<score-partwise />", Key, CancellationToken.None);

        Assert.Equal(NoChanges, result.Content);
        Assert.Equal("CFB77F40ED152F5FFA3215049681ED757B94887B2522B22A08DF56DF5159BC1A",
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(handler.Body!))));
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal(Key, handler.Authorization?.Parameter);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("example/vision", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("json_schema", body.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        var provider = body.RootElement.GetProperty("provider");
        Assert.True(provider.GetProperty("require_parameters").GetBoolean());
        Assert.Equal("deny", provider.GetProperty("data_collection").GetString());
        Assert.True(provider.GetProperty("zdr").GetBoolean());
        Assert.True(body.RootElement.GetProperty("usage").GetProperty("include").GetBoolean());
        var content = body.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Contains("<score-partwise />", content[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal("data:image/png;base64,AAECAw==", content[1].GetProperty("image_url").GetProperty("url").GetString());
    }

    [Fact]
    public async Task ReviewAsync_MultiplePages_SendsEachImageInOrder()
    {
        var handler = new ReviewHandler(_ => Success());
        var pages = new[] { new ScoreReviewImage([1], "image/png"), new ScoreReviewImage([2], "image/png"),
            new ScoreReviewImage([3], "image/png") };
        await CreateClient(handler).ReviewAsync(pages, "<score-partwise />", Key, CancellationToken.None);
        using var body = JsonDocument.Parse(handler.Body!);
        var content = body.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal(7, content.GetArrayLength());
        for (int index = 0; index < 3; index++)
        {
            Assert.Equal($"Page {index + 1} of 3", content[1 + 2 * index].GetProperty("text").GetString());
            Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(pages[index].Content)}",
                content[2 + 2 * index].GetProperty("image_url").GetProperty("url").GetString());
        }
    }

    [Fact]
    public async Task ReviewAsync_EmptyPages_RejectsBeforeSending()
    {
        var handler = new ReviewHandler(_ => Success());
        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync(Array.Empty<ScoreReviewImage>(), "<score-partwise />", Key, CancellationToken.None));
        Assert.Equal(ScoreReviewFailure.UnsupportedInput, exception.Failure);
        Assert.Equal(0, handler.Count);
    }

    [Theory]
    [InlineData("application/pdf", 1)]
    [InlineData("image/png", 0)]
    [InlineData("image/png", 10485761)]
    public async Task ReviewAsync_InvalidPage_RejectsBeforeSending(string type, int length)
    {
        var handler = new ReviewHandler(_ => Success());
        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() => CreateClient(handler).ReviewAsync(
            [new ScoreReviewImage([1], "image/png"), new ScoreReviewImage(new byte[length], type)],
            "<score-partwise />", Key, CancellationToken.None));
        Assert.Equal(ScoreReviewFailure.UnsupportedInput, exception.Failure);
        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task ReviewAsync_RequestSchema_AgreesWithTheValidator()
    {
        var schema = await RequestSchemaAsync();

        var properties = schema.GetProperty("properties");
        var definitions = schema.GetProperty("$defs");
        var rhythm = definitions.GetProperty("rhythm").GetProperty("properties");
        var pitch = definitions.GetProperty("pitch").GetProperty("properties");
        Assert.Equal(ScoreReviewResponseValidator.RhythmTypes, Strings(rhythm.GetProperty("type").GetProperty("enum")));
        Assert.Equal(ScoreReviewResponseValidator.MaximumDots, rhythm.GetProperty("dots").GetProperty("maximum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.Steps, Strings(pitch.GetProperty("step").GetProperty("enum")));
        Assert.Equal(ScoreReviewResponseValidator.MinimumAlter, pitch.GetProperty("alter").GetProperty("minimum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumAlter, pitch.GetProperty("alter").GetProperty("maximum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumOctave, pitch.GetProperty("octave").GetProperty("maximum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumFinger, definitions.GetProperty("finger").GetProperty("maximum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MinimumFinger, definitions.GetProperty("finger").GetProperty("minimum").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.ContractVersion, properties.GetProperty("version").GetProperty("enum")[0].GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumSummaryLength, properties.GetProperty("summary").GetProperty("maxLength").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumOperations, properties.GetProperty("operations").GetProperty("maxItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumUnsupportedChanges,
            properties.GetProperty("unsupportedChanges").GetProperty("maxItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumDescriptionLength, properties.GetProperty("unsupportedChanges")
            .GetProperty("items").GetProperty("properties").GetProperty("description").GetProperty("maxLength").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumExplanationLength,
            definitions.GetProperty("explanation").GetProperty("maxLength").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumTupletNotes, definitions.GetProperty("rhythms").GetProperty("maxItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumRegroupEvents, definitions.GetProperty("regroupEvents").GetProperty("maxItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MinimumRegroupEvents, definitions.GetProperty("regroupEvents").GetProperty("minItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumRegroupEvents, definitions.GetProperty("regroupRhythms").GetProperty("maxItems").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MinimumRegroupEvents, definitions.GetProperty("regroupRhythms").GetProperty("minItems").GetInt32());
        Assert.Equal(ScoreCorrectionKinds.ArticulationMarks, Strings(definitions.GetProperty("removedArticulation").GetProperty("properties").GetProperty("mark").GetProperty("enum")));
        Assert.Equal(ScoreCorrectionKinds.OrnamentMarks, Strings(definitions.GetProperty("ornamentMarks").GetProperty("items").GetProperty("enum")));
        Assert.Equal([ScoreCorrectionKinds.Slur], Strings(definitions.GetProperty("removedSlur").GetProperty("properties").GetProperty("mark").GetProperty("enum")));
        Assert.Equal(ScoreReviewResponseValidator.MaximumPartIdLength,
            definitions.GetProperty("target").GetProperty("properties").GetProperty("partId").GetProperty("maxLength").GetInt32());
        Assert.Equal(ScoreReviewResponseValidator.MaximumPartIdLength,
            definitions.GetProperty("area").GetProperty("properties").GetProperty("partId").GetProperty("maxLength").GetInt32());
        Assert.Equal(ScoreCorrectionKinds.Positions,
            Strings(definitions.GetProperty("insertedNote").GetProperty("properties").GetProperty("position").GetProperty("enum")));
        Assert.Equal(ScoreCorrectionKinds.Positions,
            Strings(definitions.GetProperty("insertedRest").GetProperty("properties").GetProperty("position").GetProperty("enum")));
        var operations = properties.GetProperty("operations").GetProperty("items").GetProperty("anyOf").EnumerateArray()
            .Select(option => definitions.GetProperty(option.GetProperty("$ref").GetString()!["#/$defs/".Length..])).ToArray();
        Assert.Equal(ScoreCorrectionKinds.All.Order(StringComparer.Ordinal), operations
            .Select(operation => operation.GetProperty("properties").GetProperty("kind").GetProperty("enum")[0].GetString()!)
            .Distinct().Order(StringComparer.Ordinal));
        Assert.All(operations, operation =>
        {
            Assert.Equal(["kind", "target", "old", "new", "explanation"], Strings(operation.GetProperty("required")));
            Assert.False(operation.GetProperty("additionalProperties").GetBoolean());
        });
    }

    public static TheoryData<string> AnswersFollowingTheSchema => new()
    {
        Answer(""),
        Answer("", """{"target":{"partId":"P1","measureIndex":2,"noteIndex":null},"description":"A spurious slur."}"""),
        Answer("", """{"target":{"partId":"P1","measureIndex":0,"noteIndex":3},"description":"A rest stands for this note."}"""),
        Answer("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"Pitch"}"""),
        Answer("""{"kind":"rhythm","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"duration":2,"type":"quarter","dots":0},"new":{"duration":7,"type":"64th","dots":3},"explanation":"Rhythm"}"""),
        Answer("""{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":5,"explanation":"Add"}"""),
        Answer("""{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":2,"new":null,"explanation":"Delete"}"""),
        Answer("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],"new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],"explanation":"Tuplet"}"""),
        Answer("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"after","pitch":{"step":"G","alter":-1,"octave":4},"duration":2,"type":"quarter","dots":0,"fingering":5},"explanation":"Note"}"""),
        Answer("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"before","pitch":{"step":"G","alter":0,"octave":4},"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Note"}"""),
        Answer("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"before","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Rest"}"""),
        Answer("""{"kind":"delete","target":{"partId":"P1","measureIndex":2,"noteIndex":6},"old":{"pitch":{"step":"B","alter":0,"octave":3},"duration":6,"type":"half","dots":0},"new":null,"explanation":"Note"}"""),
        Answer("""{"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"pitch":null,"duration":2,"type":"quarter","dots":0},"new":null,"explanation":"Rest"}"""),
        Answer("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"step":"A","alter":0,"octave":4},"new":null,"explanation":"To rest"}"""),
        Answer("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":null,"new":{"step":"G","alter":0,"octave":4},"explanation":"To note"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"slur","end":{"measureIndex":1,"noteIndex":0}},"new":null,"explanation":"Slur"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":{"mark":"strong-accent","end":null},"new":null,"explanation":"Accent"}"""),
        Answer("""{"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":[],"new":["trill-mark"],"explanation":"Missing trill"}"""),
        Answer("""{"kind":"measureTiming","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":{"beats":null,"beatType":null,"implicit":false},"new":{"beats":3,"beatType":4,"implicit":true},"explanation":"Missing meter and pickup"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":{"mark":"staccato","end":null},"new":null,"explanation":"Staccato"},{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":{"mark":"accent","end":null},"new":null,"explanation":"Accent"}"""),
        Answer("""{"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":[{"noteIndex":8,"pitch":{"step":"C","alter":0,"octave":3},"duration":6,"type":"quarter","dots":0},{"noteIndex":9,"pitch":null,"duration":6,"type":"quarter","dots":0}],"new":[{"duration":6,"type":"quarter","dots":0},{"duration":6,"type":"quarter","dots":0}],"explanation":"Voice"}"""),
        Answer("""{"kind":"openingTempo","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":80,"explanation":"Tempo"}"""),
        Answer("""{"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":2,"explanation":"Pedal"}"""),
        Answer("""{"kind":"ending","target":{"partId":"P1","measureIndex":14,"noteIndex":0},"old":{"number":1,"endMeasureIndex":15},"new":2,"explanation":"Ending"}"""),
    };

    public static TheoryData<string> AnswersBreakingTheSchema => new()
    {
        """{"version":1,"coverage":"complete","uncertain":false,"unsupported":false,"operations":[],"summary":"Version 1"}""",
        Answer("", """{"target":{"partId":"P1","measureIndex":0,"noteIndex":null}}"""),
        Answer("", """{"target":{"partId":"P1","measureIndex":0},"description":"No note index."}"""),
        Answer("""{"kind":"tie","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Unknown"}"""),
        Answer("""{"kind":"ornament","target":{"partId":"P1","measureIndex":0,"noteIndex":4},"old":[],"new":["wavy-line"],"explanation":"Unsupported"}"""),
        Answer("""{"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},"old":[],"new":[],"explanation":"Empty"}"""),
        Answer("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"after","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":3},"explanation":"Fingered rest"}"""),
        Answer("""{"kind":"insert","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":{"position":"instead","pitch":null,"duration":2,"type":"quarter","dots":0,"fingering":null},"explanation":"Position"}"""),
        Answer("""{"kind":"delete","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"pitch":null,"duration":2,"type":"quarter","dots":0},"new":{"pitch":null,"duration":2,"type":"quarter","dots":0},"explanation":"New value"}"""),
        Answer("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":null,"new":null,"explanation":"Rest to rest"}"""),
        Answer("""{"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"step":"A","alter":0,"octave":4},"new":{"step":"G","alter":0,"octave":4},"explanation":"Note to note"}"""),
        Answer("""{"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":null},"old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},"explanation":"No note"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"slur","end":null},"new":null,"explanation":"Slur without end"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"accent","end":{"measureIndex":0,"noteIndex":4}},"new":null,"explanation":"Accent with end"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"fermata","end":null},"new":null,"explanation":"Unknown mark"}"""),
        Answer("""{"kind":"removeMark","target":{"partId":"P1","measureIndex":0,"noteIndex":3},"old":{"mark":"accent","end":null},"new":{"mark":"accent","end":null},"explanation":"New value"}"""),
        Answer("""{"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":[{"noteIndex":8,"pitch":null,"duration":6,"type":"quarter","dots":0}],"new":[{"duration":6,"type":"quarter","dots":0}],"explanation":"One event"}"""),
        Answer("""{"kind":"regroup","target":{"partId":"P1","measureIndex":0,"noteIndex":8},"old":[{"pitch":null,"duration":6,"type":"quarter","dots":0},{"noteIndex":9,"pitch":null,"duration":6,"type":"quarter","dots":0}],"new":[{"duration":6,"type":"quarter","dots":0},{"duration":6,"type":"quarter","dots":0}],"explanation":"No index"}"""),
        Answer("""{"kind":"openingTempo","target":{"partId":"P1","measureIndex":1,"noteIndex":0},"old":null,"new":80,"explanation":"Not opening"}"""),
        Answer("""{"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":3,"explanation":"Unknown staff"}"""),
        Answer("""{"kind":"ending","target":{"partId":"P1","measureIndex":14,"noteIndex":1},"old":{"number":1,"endMeasureIndex":15},"new":2,"explanation":"Not first note"}"""),
    };

    [Theory]
    [MemberData(nameof(AnswersFollowingTheSchema))]
    public async Task ReviewAsync_AnswerFollowingTheSchema_PassesTheValidator(string answer)
    {
        var schema = await RequestSchemaAsync();
        using var document = JsonDocument.Parse(answer);

        Assert.True(JsonSchemaSubset.Accepts(schema, document.RootElement));
        Assert.True(ScoreReviewResponseValidator.IsValid(document.RootElement));
    }

    [Theory]
    [MemberData(nameof(AnswersBreakingTheSchema))]
    public async Task ReviewAsync_AnswerBreakingTheSchema_FailsTheValidatorToo(string answer)
    {
        var schema = await RequestSchemaAsync();
        using var document = JsonDocument.Parse(answer);

        Assert.False(JsonSchemaSubset.Accepts(schema, document.RootElement));
        Assert.False(ScoreReviewResponseValidator.IsValid(document.RootElement));
    }

    [Fact]
    public async Task ReviewAsync_UnsupportedChanges_ReturnsTheReviewForPartialApplication()
    {
        string content = Answer(
            """{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Add"}""",
            """{"target":{"partId":"P1","measureIndex":2,"noteIndex":null},"description":"A spurious slur."}""");
        var handler = new ReviewHandler(_ => Response("stop", content));

        ScoreReviewResult result = await CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);

        Assert.Equal(content, result.Content);
    }

    [Fact]
    public async Task ReviewAsync_UsageProvided_ReturnsAndLogsModelProviderTokensAndCostWithoutContent()
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                model = "example/model-version", provider = "Example provider",
                usage = new { prompt_tokens = 100, completion_tokens = 20, cost = 0.001m },
                choices = new[] { new { finish_reason = "stop", message = new { content = NoChanges } } },
            }),
        });

        var result = await CreateClient(handler, logs: logs).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);

        Assert.Equal(new ScoreReviewUsage("example/model-version", "Example provider", 100, 20, 0.001m), result.Usage);
        Assert.Equal(NoChanges, result.Content);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("for 1 image(s)", entry.Message, StringComparison.Ordinal);
        Assert.Contains("example/model-version", entry.Message, StringComparison.Ordinal);
        Assert.Contains("Example provider", entry.Message, StringComparison.Ordinal);
        Assert.Contains("100 input and 20 output tokens", entry.Message, StringComparison.Ordinal);
        Assert.Contains("0.001", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("No differences found", entry.FullText, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", entry.FullText, StringComparison.Ordinal);
        Assert.DoesNotContain("score-partwise", entry.FullText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReviewAsync_MalformedAnswer_LogsTheFailureStatusAndUsageWithoutContent()
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                model = "example/model-version",
                usage = new { prompt_tokens = 7, completion_tokens = 3, cost = 0.002m },
                choices = new[] { new { finish_reason = "stop", message = new { content = "private model words" } } },
            }),
        });

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler, logs: logs).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.Malformed, exception.Failure);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("for 1 image(s)", entry.Message, StringComparison.Ordinal);
        Assert.Contains("(Malformed)", entry.Message, StringComparison.Ordinal);
        Assert.Contains("HTTP status 200", entry.Message, StringComparison.Ordinal);
        Assert.Contains("0.002", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private model words", entry.FullText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ReviewAsync_RetryableStatusWithoutRetryAfter_RetriesOnceAfterOneSecond(HttpStatusCode status)
    {
        var time = new TimerWatchingTimeProvider();
        var handler = new ReviewHandler(count => count == 1 ? new HttpResponseMessage(status) : Success());

        Task<ScoreReviewResult> review = CreateClient(handler, time).ReviewAsync([1], "image/jpeg", "<score-partwise />", Key, CancellationToken.None);
        await time.WaitForTimerAsync(TimeSpan.FromSeconds(1));
        time.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));
        Assert.Equal(1, handler.Count);
        time.Advance(TimeSpan.FromTicks(1));

        Assert.Equal(NoChanges, (await review.WaitAsync(TimeSpan.FromSeconds(10))).Content);
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task ReviewAsync_RetryAfterSeconds_WaitsForTheProviderDelay()
    {
        var time = new TimerWatchingTimeProvider();
        var handler = new ReviewHandler(count => count == 1 ? Unavailable(TimeSpan.FromSeconds(5)) : Success());

        Task<ScoreReviewResult> review = CreateClient(handler, time).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);
        await time.WaitForTimerAsync(TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromSeconds(5) - TimeSpan.FromTicks(1));
        Assert.Equal(1, handler.Count);
        time.Advance(TimeSpan.FromTicks(1));

        await review.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task ReviewAsync_RetryAfterDate_WaitsUntilThatTime()
    {
        var time = new TimerWatchingTimeProvider();
        DateTimeOffset retryAt = time.GetUtcNow().AddSeconds(3);
        var handler = new ReviewHandler(count =>
        {
            if (count > 1)
            {
                return Success();
            }

            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAt);
            return response;
        });

        Task<ScoreReviewResult> review = CreateClient(handler, time).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);
        await time.WaitForTimerAsync(TimeSpan.FromSeconds(3));
        time.Advance(TimeSpan.FromSeconds(3));

        await review.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, handler.Count);
    }

    [Theory]
    [InlineData(31, 60)]
    [InlineData(20, 15)]
    public async Task ReviewAsync_RetryAfterBeyondTheLimitOrTimeout_FailsWithoutRetrying(int retryAfterSeconds, int timeoutSeconds)
    {
        var handler = new ReviewHandler(_ => Unavailable(TimeSpan.FromSeconds(retryAfterSeconds)));
        var client = CreateClient(handler, timeout: TimeSpan.FromSeconds(timeoutSeconds));

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.ProviderError, exception.Failure);
        Assert.Equal(1, handler.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task ReviewAsync_NonRetryableStatus_FailsAfterOneAttempt(HttpStatusCode status)
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(status) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) } });

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler, logs: logs).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.ProviderError, exception.Failure);
        Assert.Equal(1, handler.Count);
        Assert.Contains($"HTTP status {(int)status}", Assert.Single(logs.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReviewAsync_RepeatedTransientFailure_RetriesOnlyOnce()
    {
        var handler = new ReviewHandler(_ => Unavailable(TimeSpan.Zero));

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.ProviderError, exception.Failure);
        Assert.Equal(2, handler.Count);
    }

    [Theory]
    [InlineData("length", "{}", nameof(ScoreReviewFailure.Incomplete))]
    [InlineData("content_filter", "{}", nameof(ScoreReviewFailure.Refused))]
    [InlineData("stop", "not-json", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":2,"coverage":"complete","uncertain":false,"operations": [""", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":2,"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"ok"}""", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":2,"coverage":"complete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"ok","extra":true}""", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":2,"coverage":"complete","uncertain":false,"operations":[{"kind":"unknown"}],"unsupportedChanges":[],"summary":"ok"}""", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":1,"coverage":"complete","uncertain":false,"unsupported":true,"operations":[],"summary":"Version 1"}""", nameof(ScoreReviewFailure.Malformed))]
    [InlineData("stop", """{"version":2,"coverage":"incomplete","uncertain":false,"operations":[],"unsupportedChanges":[],"summary":"ok"}""", nameof(ScoreReviewFailure.Incomplete))]
    [InlineData("stop", """{"version":2,"coverage":"complete","uncertain":true,"operations":[],"unsupportedChanges":[],"summary":"ok"}""", nameof(ScoreReviewFailure.Incomplete))]
    public async Task ReviewAsync_UnusableAnswer_ReportsTheSpecificFailure(string finishReason, string content, string failure)
    {
        var handler = new ReviewHandler(_ => Response(finishReason, content));

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(Enum.Parse<ScoreReviewFailure>(failure), exception.Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReviewAsync_PitchOperations_AcceptsOneAndRejectsDuplicateTargets(bool duplicate)
    {
        const string operation = """
            {"kind":"pitch","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":{"step":"E","alter":0,"octave":4},"new":{"step":"F","alter":0,"octave":4},
             "explanation":"Example"}
            """;
        string operations = duplicate ? $"{operation},{operation}" : operation;
        string content = $$"""
            {"version":2,"coverage":"complete","uncertain":false,
             "operations":[{{operations}}],"unsupportedChanges":[],"summary":"Example"}
            """;
        var handler = new ReviewHandler(_ => Response("stop", content));
        var client = CreateClient(handler);

        if (duplicate)
        {
            var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
                client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));
            Assert.Equal(ScoreReviewFailure.Malformed, exception.Failure);
        }
        else
        {
            Assert.Equal(content, (await client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None)).Content);
        }
    }

    [Fact]
    public async Task ReviewAsync_FakeModelAndRealBaseline_AppliesOnlyTheRequestedCorrection()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import");
        byte[] image = await File.ReadAllBytesAsync(Path.Combine(folder, "clean.png"));
        byte[] baseline = await File.ReadAllBytesAsync(Path.Combine(folder, "clean-audiveris.mxl"));
        byte[] before = (byte[])baseline.Clone();
        string content = """
            {"version":2,"coverage":"complete","uncertain":false,
             "operations":[{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
             "old":1,"new":3,"explanation":"The chord fingering is 3."}],"unsupportedChanges":[],"summary":"Corrected one fingering."}
            """;
        var handler = new ReviewHandler(_ => Response("stop", content));
        var archive = MusicXmlArchive.Open(baseline);

        var review = await CreateClient(handler).ReviewAsync(image, "image/png", archive.XmlText, Key, CancellationToken.None);
        byte[] improved = new MusicXmlCorrectionPatcher().Apply(baseline, "Example", review.Content);
        using var stream = new MemoryStream(improved);
        var score = new PianoMapper.Music.MusicXmlScoreReader().Read(stream, "Example - AI-improved.mxl");
        var note = MusicXmlArchive.Open(improved).Score.Descendants("measure").First().Elements("note").ElementAt(1);

        Assert.Equal(before, baseline);
        Assert.Equal(4, score.Measures.Count);
        Assert.Equal("3", note.Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        using var sent = JsonDocument.Parse(handler.Body!);
        string? url = sent.RootElement.GetProperty("messages")[1].GetProperty("content")[1]
            .GetProperty("image_url").GetProperty("url").GetString();
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(image), url);
    }

    [Theory]
    [InlineData(1, "image/png", 1024 * 1024 + 1)]
    [InlineData(0, "image/png", 10)]
    [InlineData(1, "image/gif", 10)]
    public async Task ReviewAsync_UnsupportedInput_ReportsItWithoutSendingARequest(int imageLength, string contentType, int xmlLength)
    {
        var handler = new ReviewHandler(_ => Success());

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync(new byte[imageLength], contentType, new string('x', xmlLength), Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.UnsupportedInput, exception.Failure);
        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task ReviewAsync_Refusal_ReportsRefused()
    {
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"refusal\":\"no\",\"content\":null}}]}"),
        });

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.Refused, exception.Failure);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReviewAsync_OversizedResponse_ReportsResponseTooLarge(bool hasContentLength)
    {
        // A valid answer padded past the limit, so only the size check can reject it.
        string body = JsonSerializer.Serialize(new
        {
            padding = new string(' ', 128 * 1024),
            choices = new[] { new { finish_reason = "stop", message = new { content = NoChanges } } },
        });
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = hasContentLength ? new StringContent(body) : new UnknownLengthContent(Encoding.UTF8.GetBytes(body)),
        });

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.ResponseTooLarge, exception.Failure);
    }

    [Fact]
    public async Task ReviewAsync_ResponseAtTheLimit_IsRead()
    {
        string answer = JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "stop", message = new { content = NoChanges } } } });
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new UnknownLengthContent(Encoding.UTF8.GetBytes(answer)),
        });
        var client = new OpenRouterScoreReviewClient(new HttpClient(handler),
            Options(TestTimeout) with { MaximumResponseBytes = Encoding.UTF8.GetByteCount(answer) },
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        Assert.Equal(NoChanges, (await client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None)).Content);
    }

    [Fact]
    public async Task ReviewAsync_CallerCancels_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var client = new OpenRouterScoreReviewClient(new HttpClient(new CancellationHandler()), Options(TestTimeout),
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.ReviewAsync([1], "image/png", "<score-partwise />", Key, cancellation.Token));
    }

    [Fact]
    public async Task ReviewAsync_ConfiguredTimeoutElapses_ReportsTimeout()
    {
        var time = new TimerWatchingTimeProvider();
        var handler = new HangingHandler();
        var client = new OpenRouterScoreReviewClient(new HttpClient(handler), Options(TimeSpan.FromSeconds(30)), time,
            NullLogger<OpenRouterScoreReviewClient>.Instance);

        Task<ScoreReviewResult> review = client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await time.WaitForTimerAsync(TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        Assert.False(review.IsCompleted);
        time.Advance(TimeSpan.FromTicks(1));

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() => review.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(ScoreReviewFailure.Timeout, exception.Failure);
    }

    [Fact]
    public async Task ReviewAsync_TransportCancelsWithoutTheCaller_ReportsTimeout()
    {
        var client = new OpenRouterScoreReviewClient(new HttpClient(new TransportTimeoutHandler()), Options(TestTimeout),
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.Timeout, exception.Failure);
    }

    [Theory]
    [InlineData(false, "example/vision")]
    [InlineData(true, null)]
    [InlineData(true, " ")]
    public async Task ReviewAsync_DisabledOrMissingModel_ReportsUnavailableWithoutARequest(bool isEnabled, string? model)
    {
        var handler = new ReviewHandler(_ => Success());
        var client = new OpenRouterScoreReviewClient(new HttpClient(handler),
            Options(TestTimeout) with { IsEnabled = isEnabled, Model = model },
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.Unavailable, exception.Failure);
        Assert.Equal(0, handler.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ReviewAsync_NoKey_IsRejectedWithoutARequest(string key)
    {
        var handler = new ReviewHandler(_ => Success());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", key, CancellationToken.None));

        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task ReviewAsync_CreditRunsOut_ReportsItWithoutRetrying()
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.PaymentRequired)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) },
        });

        var exception = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            CreateClient(handler, logs: logs).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.CreditUsedUp, exception.Failure);
        Assert.Equal(1, handler.Count);
        Assert.DoesNotContain(logs.Entries, entry => entry.FullText.Contains("secret", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{\"data\":{\"label\":\"sk-or-v1-0e6...1c96\",\"limit\":10,\"usage\":5.75,\"limit_remaining\":4.25}}", 4.25)]
    [InlineData("{\"data\":{\"label\":\"sk-or-v1-0e6...1c96\",\"limit\":null,\"usage\":5.75,\"limit_remaining\":null}}", null)]
    [InlineData("{\"data\":{\"label\":\"sk-or-v1-0e6...1c96\",\"usage\":0}}", null)]
    public async Task CheckKeyAsync_KeyAccepted_ReportsWhatIsLeftOfItsLimitWithoutAModelCall(string answer, double? expected)
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(answer, Encoding.UTF8, "application/json"),
        });

        OpenRouterKeyCheck check = await CreateClient(handler, logs: logs).CheckKeyAsync(Key, CancellationToken.None);

        Assert.Equal(OpenRouterKeyStatus.Accepted, check.Status);
        Assert.Equal((decimal?)expected, check.LimitRemaining);
        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Equal(new Uri(OpenRouterScoreReviewOptions.KeyEndpoint), handler.Uri);
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal(Key, handler.Authorization?.Parameter);
        Assert.Null(handler.Body);
        var entry = Assert.Single(logs.Entries);
        Assert.Contains("(Accepted)", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", entry.FullText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", nameof(OpenRouterKeyStatus.Rejected))]
    [InlineData(HttpStatusCode.Forbidden, "", nameof(OpenRouterKeyStatus.Rejected))]
    [InlineData(HttpStatusCode.PaymentRequired, "", nameof(OpenRouterKeyStatus.CreditUsedUp))]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"limit\":10,\"limit_remaining\":0}}", nameof(OpenRouterKeyStatus.CreditUsedUp))]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"limit\":10,\"limit_remaining\":-0.5}}", nameof(OpenRouterKeyStatus.CreditUsedUp))]
    [InlineData(HttpStatusCode.OK, "not json", nameof(OpenRouterKeyStatus.Unreachable))]
    [InlineData(HttpStatusCode.OK, "{\"error\":{\"code\":401}}", nameof(OpenRouterKeyStatus.Unreachable))]
    [InlineData(HttpStatusCode.InternalServerError, "", nameof(OpenRouterKeyStatus.Unreachable))]
    [InlineData(HttpStatusCode.TooManyRequests, "", nameof(OpenRouterKeyStatus.Unreachable))]
    public async Task CheckKeyAsync_KeyNotAccepted_SaysWhyAndLogsTheStatusWithoutTheKey(
        HttpStatusCode status, string answer, string expected)
    {
        var logs = new CapturingLoggerProvider();
        var handler = new ReviewHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(answer, Encoding.UTF8, "application/json"),
        });

        OpenRouterKeyCheck check = await CreateClient(handler, logs: logs).CheckKeyAsync(Key, CancellationToken.None);

        Assert.Equal(Enum.Parse<OpenRouterKeyStatus>(expected), check.Status);
        Assert.Null(check.LimitRemaining);
        Assert.Equal(1, handler.Count);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains($"HTTP status {(int)status}", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", entry.FullText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckKeyAsync_OpenRouterUnreachable_ReportsUnreachable()
    {
        var handler = new ReviewHandler(_ => throw new HttpRequestException("No route to host."));

        OpenRouterKeyCheck check = await CreateClient(handler).CheckKeyAsync(Key, CancellationToken.None);

        Assert.Equal(OpenRouterKeyStatus.Unreachable, check.Status);
    }

    [Fact]
    public async Task CheckKeyAsync_OpenRouterDoesNotAnswer_GivesUpAfterTheKeyCheckTimeout()
    {
        var time = new TimerWatchingTimeProvider();
        var handler = new HangingHandler();

        Task<OpenRouterKeyCheck> check = CreateClient(handler, time).CheckKeyAsync(Key, CancellationToken.None);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await time.WaitForTimerAsync(OpenRouterScoreReviewClient.KeyCheckTimeout);
        time.Advance(OpenRouterScoreReviewClient.KeyCheckTimeout);

        Assert.Equal(OpenRouterKeyStatus.Unreachable, (await check.WaitAsync(TimeSpan.FromSeconds(10))).Status);
    }

    [Fact]
    public async Task CheckKeyAsync_CallerCancels_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateClient(new CancellationHandler()).CheckKeyAsync(Key, cancellation.Token));
    }

    [Fact]
    public async Task ReviewAsync_NonOpenRouterEndpoint_RefusesBeforeSendingCredentials()
    {
        var handler = new ReviewHandler(_ => Success());
        var client = new OpenRouterScoreReviewClient(new HttpClient(handler),
            Options(TestTimeout) with { Endpoint = new Uri("https://example.test/chat") },
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        var error = await Assert.ThrowsAsync<ScoreReviewException>(() =>
            client.ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None));

        Assert.Equal(ScoreReviewFailure.InvalidConfiguration, error.Failure);
        Assert.Null(handler.Body);
    }

    private static OpenRouterScoreReviewOptions Options(TimeSpan timeout) =>
        new(true, "example/vision", new Uri(OpenRouterScoreReviewOptions.DefaultEndpoint), timeout);

    private static OpenRouterScoreReviewClient CreateClient(
        HttpMessageHandler handler, TimeProvider? time = null, TimeSpan? timeout = null, CapturingLoggerProvider? logs = null)
    {
        ILogger<OpenRouterScoreReviewClient> logger = logs is null
            ? NullLogger<OpenRouterScoreReviewClient>.Instance
            : new Logger<OpenRouterScoreReviewClient>(new LoggerFactory([logs]));
        return new OpenRouterScoreReviewClient(new HttpClient(handler), Options(timeout ?? TestTimeout), time ?? TimeProvider.System, logger);
    }

    private static string Answer(string operations, string unsupportedChanges = "") => $$"""
        {"version":2,"coverage":"complete","uncertain":false,"operations":[{{operations}}],
         "unsupportedChanges":[{{unsupportedChanges}}],"summary":"Example"}
        """;

    private static async Task<JsonElement> RequestSchemaAsync()
    {
        var handler = new ReviewHandler(_ => Success());
        await CreateClient(handler).ReviewAsync([1], "image/png", "<score-partwise />", Key, CancellationToken.None);
        using var body = JsonDocument.Parse(handler.Body!);
        return body.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema").Clone();
    }

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    private static HttpResponseMessage Success() => Response("stop", NoChanges);

    private static HttpResponseMessage Unavailable(TimeSpan retryAfter) => new(HttpStatusCode.ServiceUnavailable)
    {
        Headers = { RetryAfter = new RetryConditionHeaderValue(retryAfter) },
    };

    private static HttpResponseMessage Response(string finishReason, string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new
        {
            choices = new[] { new { finish_reason = finishReason, message = new { content } } },
        }), Encoding.UTF8, "application/json"),
    };

    private sealed class ReviewHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int count;

        internal int Count => Volatile.Read(ref count);

        internal string? Body { get; private set; }

        internal AuthenticationHeaderValue? Authorization { get; private set; }

        internal HttpMethod? Method { get; private set; }

        internal Uri? Uri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int current = Interlocked.Increment(ref count);
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.Authorization;
            Method = request.Method;
            Uri = request.RequestUri;
            return respond(current);
        }
    }

    /// <summary>Signals each timer it creates by its due time, so a test advances only once the wait has begun.</summary>
    private sealed class TimerWatchingTimeProvider : FakeTimeProvider
    {
        private readonly ConcurrentDictionary<TimeSpan, TaskCompletionSource> created = new();

        internal Task WaitForTimerAsync(TimeSpan dueTime) =>
            Signal(dueTime).Task.WaitAsync(TimeSpan.FromSeconds(10));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ITimer timer = base.CreateTimer(callback, state, dueTime, period);
            Signal(dueTime).TrySetResult();
            return timer;
        }

        private TaskCompletionSource Signal(TimeSpan dueTime) =>
            created.GetOrAdd(dueTime, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("The request should have been cancelled.");
        }
    }

    private sealed class CancellationHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromCanceled<HttpResponseMessage>(cancellationToken);
    }

    private sealed class TransportTimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException());
    }

    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
