using Microsoft.AspNetCore.DataProtection;
using PianoMapper.Scores;
using PianoMapper.Server.Assets;
using PianoMapper.Server.Omr;
using PianoMapper.Server.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = ScoreImageApi.MaximumImageBytes);
string databaseConnectionString = builder.Configuration.GetConnectionString(PostgresDatabase.ConnectionStringName) ??
    throw new InvalidOperationException(
        $"ConnectionStrings:{PostgresDatabase.ConnectionStringName} must be configured.");
string audiverisExecutable = builder.Configuration["Omr:AudiverisExecutable"] ?? "audiveris";
int timeoutSeconds = builder.Configuration.GetValue("Omr:TimeoutSeconds", 180);
if (timeoutSeconds <= 0)
{
    throw new InvalidOperationException("Omr:TimeoutSeconds must be greater than zero.");
}

int? memoryLimitMegabytes = builder.Configuration.GetValue<int?>("Omr:MemoryLimitMegabytes");
if (memoryLimitMegabytes < AudiverisOptions.MinimumMemoryLimitMegabytes)
{
    throw new InvalidOperationException($"Omr:MemoryLimitMegabytes must be at least {AudiverisOptions.MinimumMemoryLimitMegabytes}.");
}

// The alternate recognizer is optional and off until an executable is configured. A run takes minutes, hence the long default.
string? oemerExecutable = builder.Configuration["Omr:OemerExecutable"];
int oemerTimeoutSeconds = builder.Configuration.GetValue("Omr:OemerTimeoutSeconds", 600);
if (oemerTimeoutSeconds <= 0)
{
    throw new InvalidOperationException("Omr:OemerTimeoutSeconds must be greater than zero.");
}

builder.Services.AddSingleton(new AudiverisOptions(
    audiverisExecutable,
    TimeSpan.FromSeconds(timeoutSeconds),
    memoryLimitMegabytes));
builder.Services.AddSingleton(new OemerOptions(
    oemerExecutable,
    TimeSpan.FromSeconds(oemerTimeoutSeconds)));
// Optional and off by default; validated only when enabled. See OpenRouterScoreReviewConfiguration.
builder.Services.AddSingleton(OpenRouterScoreReviewConfiguration.Read(builder.Configuration));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(ScoreImportOptions.Read(builder.Configuration));
builder.Services.AddSingleton<ImportLine>();
builder.Services.AddHttpClient<OpenRouterScoreReviewClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
// A restart ends the short-lived review sessions. No persistent key ring is needed.
builder.Services.AddSingleton(new OpenRouterKeySealer(new EphemeralDataProtectionProvider()));
builder.Services.AddSingleton<IAudiverisProcessRunner, AudiverisProcessRunner>();
builder.Services.AddSingleton(new PdfRendererOptions(builder.Configuration["Omr:JavaExecutable"],
    builder.Configuration["Omr:PdfRendererClassPath"], TimeSpan.FromSeconds(timeoutSeconds)));
builder.Services.AddSingleton<IPdfPageRenderer, PdfBoxPageRenderer>();
builder.Services.AddSingleton<IImageScoreConverter, AudiverisImageScoreConverter>();
builder.Services.AddSingleton<AudiverisMusicXmlNormalizer>();
builder.Services.AddSingleton<AudiverisRhythmRepair>();
builder.Services.AddSingleton<MusicXmlCorrectionPatcher>();
builder.Services.AddTransient<AiScoreImageImportService>();
builder.Services.AddSingleton<OemerImageScoreConverter>();
builder.Services.AddSingleton<OemerMusicXmlPostProcessor>();
builder.Services.AddSingleton(services => new PostgresDatabase(
    databaseConnectionString,
    services.GetRequiredService<ILogger<PostgresDatabase>>()));
builder.Services.AddSingleton<ScoreArtifactRepository>();
builder.Services.AddSingleton<RememberedOpenRouterKeys>();
// Only used behind a proxy, which ASPNETCORE_FORWARDEDHEADERS_ENABLED=true turns on: see deploy/aws/server/Dockerfile.
builder.Services.Configure<ForwardedHeadersOptions>(builder.Configuration.GetSection("ForwardedHeaders"));
builder.Services.Configure<StaticFileOptions>(options =>
    options.OnPrepareResponse = context => StaticAssetCachePolicy.Apply(context.Context));

var app = builder.Build();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    await next(context);
});
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseMiddleware<DelayedAnswerMiddleware>();
app.UseRouting();
app.MapScoreImageEndpoints();

app.MapFallbackToFile("index.html");

app.Run();
