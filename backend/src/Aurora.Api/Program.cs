using System.Globalization;
using System.IO.Compression;
using System.Threading.RateLimiting;
using Aurora.Api.Contracts;
using Aurora.Api.Endpoints;
using Aurora.Api.Infrastructure;
using Aurora.Application.Abstractions;
using Aurora.Application.EconomicIndicators;
using Aurora.Application.ExchangeRates;
using Aurora.Domain.Common;
using Aurora.Infrastructure;
using Aurora.Infrastructure.Configuration;
using Aurora.Infrastructure.Observability;
using Aurora.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

if (args.Contains("--migrate-only", StringComparer.OrdinalIgnoreCase))
{
    var migrationConn = builder.Configuration.GetConnectionString("AuroraDb");
    if (string.IsNullOrWhiteSpace(migrationConn))
    {
        Console.Error.WriteLine("ConnectionStrings:AuroraDb is required for --migrate-only.");
        Environment.ExitCode = 1;
        return;
    }

    try
    {
        var normalizedMigrationConn = CloudConnectionStringParser.BuildPostgresConnectionString(migrationConn);
        var dbOptions = new DbContextOptionsBuilder<AuroraDbContext>()
            .UseNpgsql(normalizedMigrationConn, npgsql =>
                npgsql.MigrationsAssembly(typeof(AuroraDbContext).Assembly.FullName))
            .Options;

        await using var db = new AuroraDbContext(dbOptions);
        await db.Database.MigrateAsync();
        Console.WriteLine("AuroraDb migrations applied successfully.");
        return;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"AuroraDb migration failed: {ex.GetType().Name}. See database availability and configuration without logging credentials.");
        Environment.ExitCode = 1;
        return;
    }
}

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 64 * 1024; // 64 KB hard limit against payload abuse
});

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(opts =>
{
    opts.IncludeScopes = true;
    opts.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    opts.UseUtcTimestamp = true;
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalProblemDetailsHandler>();
builder.Services.AddOpenApi();
builder.Services.AddResponseCompression(options =>
{
    // All /api/v1 responses are public financial datasets without user session cookies or secrets.
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/json", "application/problem+json"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(opts => opts.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(opts => opts.Level = CompressionLevel.Fastest);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:4173", "http://127.0.0.1:4173", "http://localhost:3000"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AuroraPublicPortal", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .WithMethods("GET", "POST", "OPTIONS")
            .WithHeaders("Content-Type", "Accept", CorrelationAndSecurityMiddleware.CorrelationHeader);
    });
});

const string distributedRateLimitEvaluatedKey = "Aurora.DistributedRateLimitEvaluated";
var permitLimit = Math.Max(1, builder.Configuration.GetValue("RateLimiting:PermitLimit", 60));
var windowSeconds = Math.Max(1, builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.RequestServices.GetService<IFinancialTelemetry>()
            ?.RecordRateLimitRejection("local_fallback");
        await WriteRateLimitProblemAsync(context.HttpContext, windowSeconds, ct);
    };

    options.AddPolicy("PublicApi", httpContext =>
    {
        // When the Redis distributed rate limiter has already evaluated and admitted this request,
        // do not double-count it against an independent local window (which could trigger spurious 429s
        // across window transitions). Local limiter acts strictly as fallback when Redis is unavailable.
        if (httpContext.Items.TryGetValue(distributedRateLimitEvaluatedKey, out var evaluated) &&
            evaluated is true)
        {
            return RateLimitPartition.GetNoLimiter("distributed_enforced");
        }

        var ipKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ipKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    });
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("Aurora.Api", serviceVersion: "3.2.0"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddSource("Npgsql")
        .AddHttpClientInstrumentation(options =>
        {
            options.FilterHttpRequestMessage = request => request.RequestUri?.Host is not
                ("api.eia.gov" or "apps.bea.gov");
        }))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddMeter("System.Runtime")
        .AddMeter("Npgsql")
        .AddMeter(AuroraMetrics.MeterName));

var trustForwardedHeaders = builder.Configuration.GetValue("Networking:TrustForwardedHeaders", false);
if (trustForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

builder.Services.AddAuroraInfrastructure(builder.Configuration);

var app = builder.Build();

if (trustForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<CorrelationAndSecurityMiddleware>();
app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors("AuroraPublicPortal");

// Distributed fixed-window rate limiting shared across horizontal API replicas via Redis.
// Partitions strictly by Connection.RemoteIpAddress (never trusts untrusted X-Forwarded-For).
// Automatically degrades to the local ASP.NET Core RateLimiter below if Redis is unavailable.
const string distributedRateLimitLua = """
    local current = redis.call('INCR', KEYS[1])
    if current == 1 then
      redis.call('EXPIRE', KEYS[1], tonumber(ARGV[1]))
    end
    return current
    """;

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase))
    {
        var mux = context.RequestServices.GetService<IConnectionMultiplexer>();
        if (mux is { IsConnected: true })
        {
            var ipKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var windowBucket = nowUnix / windowSeconds;
            var retryAfter = Math.Max(1, windowSeconds - (int)(nowUnix % windowSeconds));
            var redisKey = $"aurora:v1:rl:{windowSeconds}:{windowBucket}:{ipKey}";
            try
            {
                var db = mux.GetDatabase();
                var count = (long)await db.ScriptEvaluateAsync(
                    distributedRateLimitLua,
                    [(RedisKey)redisKey],
                    [windowSeconds + 1]);

                if (count > permitLimit)
                {
                    context.RequestServices.GetService<IFinancialTelemetry>()
                        ?.RecordRateLimitRejection("distributed");
                    await WriteRateLimitProblemAsync(context, retryAfter, context.RequestAborted);
                    return;
                }

                // Mark as authoritatively admitted by Redis so local UseRateLimiter() does not double-count.
                context.Items[distributedRateLimitEvaluatedKey] = true;
            }
            catch (Exception)
            {
                context.RequestServices.GetService<IFinancialTelemetry>()
                    ?.RecordFallbackUsed("ratelimit", "redis_unavailable");
            }
        }
        else if (mux is not null)
        {
            context.RequestServices.GetService<IFinancialTelemetry>()
                ?.RecordFallbackUsed("ratelimit", "redis_unavailable");
        }
    }

    await next();
});

app.UseRateLimiter();

// Compress only public /api/v1 JSON responses without Authorization or Cookie headers.
app.UseWhen(
    ctx => ctx.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase) &&
           !ctx.Request.Headers.ContainsKey("Authorization") &&
           !ctx.Request.Headers.ContainsKey("Cookie"),
    branch => branch.UseResponseCompression());

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/v1.json");
}

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
    .ExcludeFromDescription();

app.MapGet("/health/ready", async (
    AuroraDbContext db,
    IServiceProvider services,
    CancellationToken ct) =>
{
    var canConnectDb = await db.Database.CanConnectAsync(ct);
    if (!canConnectDb)
    {
        return Results.Json(new { status = "Unhealthy", database = "Unreachable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var mux = services.GetService<IConnectionMultiplexer>();
    var cacheState = mux is { IsConnected: true } ? "Connected" : "Degraded";
    return Results.Ok(new { status = "Healthy", database = "Ready", cache = cacheState });
}).ExcludeFromDescription();

var v1 = app.MapGroup("/api/v1")
    .RequireRateLimiting("PublicApi");

v1.MapGet("/currencies", async (ExchangeRateService service, CancellationToken ct) =>
{
    var currencies = await service.GetCurrenciesAsync(ct);
    var dto = new CurrenciesResponseDto(
        currencies.Select(c => new CurrencyDto(
            c.Code.Value,
            c.NumericCode,
            c.MinorUnits,
            new Dictionary<string, string>
            {
                ["pt-BR"] = c.NamePtBr,
                ["en-US"] = c.NameEnUs,
            })).ToArray());

    return Results.Ok(dto);
});

v1.MapGet("/rates/latest", async (
    string? @base,
    string? symbols,
    ExchangeRateService service,
    CancellationToken ct) =>
{
    var baseCode = string.IsNullOrWhiteSpace(@base) ? "USD" : @base;
    var parsedSymbols = string.IsNullOrWhiteSpace(symbols)
        ? null
        : symbols.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    var snapshot = await service.GetLatestRatesAsync(baseCode, parsedSymbols, ct);
    var formattedRates = snapshot.Rates.ToDictionary(
        kv => kv.Key,
        kv => DecimalFormatting.FormatRate(kv.Value),
        StringComparer.Ordinal);

    return Results.Ok(new LatestRatesResponseDto(
        snapshot.Base,
        snapshot.QuoteTimestamp,
        snapshot.IngestedAtUtc,
        snapshot.Provider,
        snapshot.UpdateFrequency,
        snapshot.IsStale,
        formattedRates));
});

v1.MapGet("/rates/history", async (
    string @base,
    string quote,
    string from,
    string to,
    int? page,
    int? pageSize,
    ExchangeRateService service,
    CancellationToken ct) =>
{
    if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
        !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate))
    {
        throw new DomainException("invalid_date_format", "Dates 'from' and 'to' must follow ISO format YYYY-MM-DD.");
    }

    var history = await service.GetHistoricalRatesAsync(
        @base,
        quote,
        fromDate,
        toDate,
        page ?? 1,
        pageSize ?? 30,
        ct);

    return Results.Ok(new HistoricalRatesResponseDto(
        history.Base,
        history.Quote,
        history.Provider,
        history.Granularity,
        history.Page,
        history.PageSize,
        history.TotalItems,
        history.Points
            .Select(p => new HistoricalPointResponseDto(
                p.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DecimalFormatting.FormatRate(p.Rate)))
            .ToArray()));
});

v1.MapPost("/convert", async (
    ConvertRequestDto request,
    ExchangeRateService service,
    CancellationToken ct) =>
{
    if (request is null)
    {
        throw new DomainException("invalid_request_payload", "Conversion payload is required.");
    }

    var computation = await service.ConvertAsync(request.From, request.To, request.Amount, ct);
    return Results.Ok(MapConversionResponse(computation));
});

v1.MapPost("/convert/batch", async (
    BatchConvertRequestDto request,
    ExchangeRateService service,
    CancellationToken ct) =>
{
    if (request?.Items is null)
    {
        throw new DomainException("empty_batch", "Batch items array is required.");
    }

    var inputs = request.Items
        .Select(i => new BatchConversionInputItem(i.From, i.To, i.Amount))
        .ToArray();

    var computations = await service.ConvertBatchAsync(inputs, ct);
    return Results.Ok(new BatchConvertResponseDto(computations.Select(MapConversionResponse).ToArray()));
});

v1.MapGet("/economics/indicators", async (EconomicIndicatorService service, CancellationToken ct) =>
{
    var indicators = await service.GetLatestIndicatorsAsync(ct);
    var items = indicators.Select(i => new EconomicIndicatorSummaryDto(
        i.IndicatorCode,
        i.SourceSeriesCode,
        i.CountryCode,
        new Dictionary<string, string>
        {
            ["pt-BR"] = i.NamePtBr,
            ["en-US"] = i.NameEnUs,
        },
        i.Unit,
        i.Frequency.ToString().ToLowerInvariant(),
        DecimalFormatting.FormatIndicator(i.Value),
        i.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        i.IngestedAtUtc,
        i.Provider,
        i.Attribution)).ToArray();

    return Results.Ok(new EconomicIndicatorsListResponseDto(items));
});

v1.MapGet("/economics/history", async (
    string code,
    string from,
    string to,
    int? page,
    int? pageSize,
    EconomicIndicatorService service,
    CancellationToken ct) =>
{
    if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
        !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate))
    {
        throw new DomainException("invalid_date_format", "Dates 'from' and 'to' must follow ISO format YYYY-MM-DD.");
    }

    var history = await service.GetIndicatorHistoryAsync(
        code,
        fromDate,
        toDate,
        page ?? 1,
        pageSize ?? 60,
        ct);

    return Results.Ok(new EconomicHistoryResponseDto(
        history.IndicatorCode,
        new Dictionary<string, string>
        {
            ["pt-BR"] = history.NamePtBr,
            ["en-US"] = history.NameEnUs,
        },
        history.Unit,
        history.Frequency,
        history.Provider,
        history.Attribution,
        history.Page,
        history.PageSize,
        history.TotalItems,
        history.Points
            .Select(p => new EconomicHistoryPointDto(
                p.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DecimalFormatting.FormatIndicator(p.Value)))
            .ToArray()));
});

v1.MapPlatformEndpoints();

await app.RunAsync();

static ConvertResponseDto MapConversionResponse(Aurora.Domain.FinancialEngine.ConversionComputation computation) =>
    new(
        computation.Source.Currency.Value,
        computation.Target.Currency.Value,
        DecimalFormatting.FormatMonetary(computation.Source.Amount, Iso4217MinorUnitsSafe(computation.Source.Currency)),
        DecimalFormatting.FormatMonetary(computation.Target.Amount, computation.MinorUnits),
        DecimalFormatting.FormatRate(computation.EffectiveRate),
        computation.MinorUnits,
        computation.RoundingPolicy.ToString(),
        computation.QuoteTimestamp,
        computation.Provider,
        computation.IsStale,
        computation.ResolutionMode);

static int Iso4217MinorUnitsSafe(Aurora.Domain.ValueObjects.CurrencyCode code) =>
    Aurora.Domain.ValueObjects.Iso4217Catalog.GetMinorUnits(code);

static async Task WriteRateLimitProblemAsync(HttpContext httpContext, int retryAfterSeconds, CancellationToken ct)
{
    httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
    httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
    httpContext.Response.ContentType = "application/problem+json";
    var problem = new ProblemDetails
    {
        Status = StatusCodes.Status429TooManyRequests,
        Title = "Rate limit exceeded",
        Detail = "Too many requests from this client IP. Please retry after the indicated window.",
        Type = "https://aurora-fx.dev/problems/rate_limit_exceeded",
        Instance = httpContext.Request.Path,
    };
    problem.Extensions["errorCode"] = "rate_limit_exceeded";
    problem.Extensions["correlationId"] = httpContext.TraceIdentifier;
    await httpContext.Response.WriteAsJsonAsync(
        problem,
        options: null,
        contentType: "application/problem+json",
        cancellationToken: ct);
}

public partial class Program;
