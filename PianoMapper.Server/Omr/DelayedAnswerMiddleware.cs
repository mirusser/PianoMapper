using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Sends the answer to a request with <see cref="ScoreImageApi.AllowDelayedAnswerHeader"/> as a <see cref="DelayedAnswer"/>
/// when it takes longer than one <see cref="Interval"/>. Faster answers go out unchanged.
/// </summary>
internal sealed class DelayedAnswerMiddleware(RequestDelegate next, TimeProvider time)
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    private static readonly ReadOnlyMemory<byte> Space = " "u8.ToArray();

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.ContainsKey(ScoreImageApi.AllowDelayedAnswerHeader))
        {
            await next(context);
            return;
        }

        // The conversion writes its status, headers and body here, because the real response may start before it.
        var response = context.Features.GetRequiredFeature<IHttpResponseFeature>();
        var body = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
        var answer = new HttpResponseFeature();
        using var buffer = new MemoryStream();
        var answerBody = new StreamResponseBodyFeature(buffer);
        context.Features.Set<IHttpResponseFeature>(answer);
        context.Features.Set<IHttpResponseBodyFeature>(answerBody);

        Task conversion = next(context);
        bool isDelayed = false;
        while (await Task.WhenAny(conversion, Task.Delay(Interval, time)) != conversion)
        {
            if (!isDelayed)
            {
                isDelayed = true;
                response.Headers.ContentType = DelayedAnswer.MediaType;
                response.Headers.CacheControl = "no-store";
            }

            await body.Stream.WriteAsync(Space);
            await body.Stream.FlushAsync();
        }

        await conversion;
        await answerBody.CompleteAsync();
        if (isDelayed)
        {
            var headers = answer.Headers.ToDictionary(header => header.Key, header => header.Value.ToArray().OfType<string>().ToArray());
            await JsonSerializer.SerializeAsync(
                body.Stream,
                new DelayedAnswer(answer.StatusCode, headers, buffer.ToArray()),
                JsonSerializerOptions.Web,
                context.RequestAborted);
            return;
        }

        response.StatusCode = answer.StatusCode;
        foreach (var header in answer.Headers)
        {
            response.Headers[header.Key] = header.Value;
        }

        await body.Stream.WriteAsync(buffer.ToArray(), context.RequestAborted);
    }
}
