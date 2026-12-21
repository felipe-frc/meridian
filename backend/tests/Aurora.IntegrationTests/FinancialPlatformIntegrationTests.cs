using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Application.Abstractions;
using Aurora.Domain.Assets;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;
using Aurora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

namespace Aurora.IntegrationTests;

public sealed class AuroraPlatformFixture : IAsyncLifetime
{
    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("aurora_fx_test")
        .WithUsername("aurora_test")
        .WithPassword("aurora_test_local_only")
        .Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:7.4-alpine").Build();

    public FakeExchangeRateProvider FakeFxProvider { get; } = new();
    public FakeEconomicIndicatorProvider FakeEconProvider { get; } = new();
    public FakeCoinMetricsMarketProvider FakeCryptoProvider { get; } = new();

    public WebApplicationFactory<Program> Factory { get; private set; } = default!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(Postgres.StartAsync(), Redis.StartAsync());

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:AuroraDb", Postgres.GetConnectionString());
                builder.UseSetting("ConnectionStrings:Redis", Redis.GetConnectionString());
                builder.UseSetting("Ingestion:Enabled", "false");
                builder.UseSetting("RateLimiting:PermitLimit", "100");
                builder.UseSetting("RateLimiting:WindowSeconds", "60");

                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IExchangeRateProvider>();
                    services.RemoveAll<IEconomicIndicatorProvider>();
                    services.AddSingleton<IExchangeRateProvider>(FakeFxProvider);
                    services.AddSingleton<IEconomicIndicatorProvider>(FakeEconProvider);

                    var cmDescriptor = services.FirstOrDefault(
                        d => d.ServiceType == typeof(IMarketAssetProvider) &&
                             d.ImplementationFactory is not null);
                    if (cmDescriptor is not null)
                    {
                        services.Remove(cmDescriptor);
                    }

                    services.Insert(0, ServiceDescriptor.Singleton<IMarketAssetProvider>(FakeCryptoProvider));
                });
            });

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuroraDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await Task.WhenAll(Postgres.DisposeAsync().AsTask(), Redis.DisposeAsync().AsTask());
    }
}

public sealed class FakeCoinMetricsMarketProvider : IMarketAssetProvider
{
    public int QuoteCalls { get; private set; }
    public int HistoryCalls { get; private set; }
    public string ProviderSlug => "coinmetrics";
    public string MarketCategory => "crypto";
    public bool IsEnabled => true;

    public ProviderGovernanceInfo GovernanceInfo => new(
        ProviderSlug,
        "Coin Metrics Community API",
        MarketCategory,
        ProviderOperationalState.Active,
        RequiresApiKey: false,
        AllowsPublicDisplay: true,
        AllowsRedistribution: true,
        LicenseSummary: "CC BY-NC 4.0 (Coin Metrics Community Data)",
        AttributionText: Aurora.Infrastructure.Providers.CoinMetricsCryptoProvider.AttributionText,
        DocumentationUrl: "https://docs.coinmetrics.io/",
        RateLimitSummary: "10 req/6s per IP",
        UnavailabilityReason: null,
        ConfigurationState: ProviderConfigurationState.Enabled,
        HealthStatus: ProviderHealthStatus.Operational);

    public Task<IReadOnlyList<MarketAssetSnapshot>> FetchQuotesAsync(
        IReadOnlyCollection<string>? symbols,
        CancellationToken cancellationToken)
    {
        QuoteCalls++;
        var refTime = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
        var ingested = DateTimeOffset.UtcNow;
        IReadOnlyList<MarketAssetSnapshot> all =
        [
            new(new AssetIdentifier(AssetClass.Cryptocurrency, "GLOBAL", "BTC"), "Bitcoin", "crypto", "USD",
                58913.25m, -683.39m, -1.1467m, 7_099_921_280.13m, 1_185_353_925_551.21m, null, null, null, 58913.25m,
                refTime, ingested, DataGranularity.Daily, ValidityState.Valid, "Coin Metrics",
                Aurora.Infrastructure.Providers.CoinMetricsCryptoProvider.AttributionText),
            new(new AssetIdentifier(AssetClass.Cryptocurrency, "GLOBAL", "SOL"), "Solana", "crypto", "USD",
                70.58m, -1.92m, -2.6455m, 792_445_061.14m, null, null, null, null, 70.58m,
                refTime, ingested, DataGranularity.Daily, ValidityState.Valid, "Coin Metrics",
                Aurora.Infrastructure.Providers.CoinMetricsCryptoProvider.AttributionText),
        ];

        if (symbols is { Count: > 0 })
        {
            var wanted = new HashSet<string>(symbols, StringComparer.OrdinalIgnoreCase);
            return Task.FromResult<IReadOnlyList<MarketAssetSnapshot>>(all.Where(a => wanted.Contains(a.AssetId.Symbol)).ToArray());
        }

        return Task.FromResult(all);
    }

    public Task<IReadOnlyList<MarketOhlcBar>> FetchHistoryAsync(
        string symbol,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        HistoryCalls++;
        var bars = new List<MarketOhlcBar>
        {
            new(new DateTimeOffset(fromDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), TimeSpan.Zero), 58000m, 58000m, 58000m, 58000m, 6_500_000_000m, "Coin Metrics"),
            new(new DateTimeOffset(toDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), TimeSpan.Zero), 58913.25m, 58913.25m, 58913.25m, 58913.25m, 7_099_921_280.13m, "Coin Metrics"),
        };
        return Task.FromResult<IReadOnlyList<MarketOhlcBar>>(bars);
    }
}

public sealed class FakeExchangeRateProvider : IExchangeRateProvider
{
    public int LatestCalls { get; private set; }
    public int HistoricalCalls { get; private set; }
    public string ProviderSlug => "frankfurter-ecb";
    public string DisplayName => "ECB/Frankfurter";
    public int Priority => 10;

    public bool SupportsPair(CurrencyPair pair) => !pair.IsIdentity;

    public Task<IReadOnlyList<ExchangeRate>> FetchLatestRatesAsync(
        CurrencyCode baseCurrency,
        IReadOnlyCollection<CurrencyCode> targetCurrencies,
        CancellationToken cancellationToken)
    {
        LatestCalls++;
        var refTime = DateTimeOffset.UtcNow.AddHours(-1);
        var ingested = DateTimeOffset.UtcNow;

        var results = targetCurrencies.Select(target =>
        {
            var rate = (baseCurrency.Value, target.Value) switch
            {
                ("USD", "BRL") => 5.5626m,
                ("BRL", "USD") => 0.179772m,
                ("USD", "JPY") => 159.79m,
                ("EUR", "USD") => 1.0908m,
                ("EUR", "BRL") => 6.0677m,
                ("GBP", "JPY") => 201.50m,
                _ => 1.25m,
            };

            return new ExchangeRate(new CurrencyPair(baseCurrency, target), rate, refTime, ingested, DisplayName);
        }).ToArray();

        return Task.FromResult<IReadOnlyList<ExchangeRate>>(results);
    }

    public Task<IReadOnlyList<ExchangeRate>> FetchHistoricalRatesAsync(
        CurrencyPair pair,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        HistoricalCalls++;
        var ingested = DateTimeOffset.UtcNow;
        var list = new List<ExchangeRate>
        {
            new(pair, 5.5000m, new DateTimeOffset(fromDate.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero), ingested, DisplayName),
            new(pair, 5.5626m, new DateTimeOffset(toDate.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero), ingested, DisplayName),
        };
        return Task.FromResult<IReadOnlyList<ExchangeRate>>(list);
    }
}

public sealed class FakeEconomicIndicatorProvider : IEconomicIndicatorProvider
{
    public int FetchCalls { get; private set; }
    public string ProviderSlug => "bcb-sgs";

    public IReadOnlyCollection<EconomicSeriesDescriptor> SupportedSeries { get; } =
    [
        new("BR_SELIC_TARGET", "432", "BR", "Taxa Selic Meta", "Selic Target Rate", "% a.a.", DataGranularity.Daily, "America/Sao_Paulo", "BCB/SGS", "Fonte: Banco Central do Brasil — SGS (Dados Abertos / ODbL)"),
        new("BR_IPCA_MONTHLY", "433", "BR", "IPCA", "IPCA", "% a.m.", DataGranularity.Monthly, "America/Sao_Paulo", "BCB/SGS", "BCB"),
    ];

    public Task<IReadOnlyList<EconomicIndicatorObservation>> FetchObservationsAsync(
        string indicatorCode,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        FetchCalls++;
        var d = SupportedSeries.First(s => s.IndicatorCode == indicatorCode);
        if (indicatorCode == "BR_IPCA_MONTHLY")
        {
            IReadOnlyList<EconomicIndicatorObservation> inflation = new[] { (new DateOnly(2025, 1, 1), 1m), (new DateOnly(2025, 2, 1), 2m) }
                .Where(p => p.Item1 >= fromDate && p.Item1 <= toDate)
                .Select(p => new EconomicIndicatorObservation(d.IndicatorCode, d.SourceSeriesCode, d.CountryCode,
                    d.NamePtBr, d.NameEnUs, d.Unit, d.Frequency, d.TimeZoneId, p.Item2, p.Item1,
                    DateTimeOffset.UtcNow, d.Provider, d.Attribution)).ToArray();
            return Task.FromResult(inflation);
        }
        IReadOnlyList<EconomicIndicatorObservation> list =
        [
            new(d.IndicatorCode, d.SourceSeriesCode, d.CountryCode, d.NamePtBr, d.NameEnUs, d.Unit, d.Frequency, d.TimeZoneId, 13.25m, fromDate, DateTimeOffset.UtcNow, d.Provider, d.Attribution),
            new(d.IndicatorCode, d.SourceSeriesCode, d.CountryCode, d.NamePtBr, d.NameEnUs, d.Unit, d.Frequency, d.TimeZoneId, 13.75m, toDate, DateTimeOffset.UtcNow, d.Provider, d.Attribution),
        ];
        return Task.FromResult(list);
    }
}

public sealed class FinancialPlatformIntegrationTests(AuroraPlatformFixture fixture) : IClassFixture<AuroraPlatformFixture>
{
    [Fact]
    public async Task HealthEndpoints_ReportHealthyDatabaseAndConnectedRedis()
    {
        using var client = fixture.Factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        using var doc = JsonDocument.Parse(await ready.Content.ReadAsStringAsync());
        Assert.Equal("Ready", doc.RootElement.GetProperty("database").GetString());
        Assert.Equal("Connected", doc.RootElement.GetProperty("cache").GetString());
        Assert.False(doc.RootElement.TryGetProperty("version", out _));
        Assert.False(doc.RootElement.TryGetProperty("l1Cache", out _));
        Assert.False(doc.RootElement.TryGetProperty("providers", out _));
        Assert.True(ready.Headers.Contains("X-Correlation-ID"));
        Assert.Equal("nosniff", ready.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task CurrenciesAndConversionEndpoints_ExecuteAuthoritativeDecimalMathAndCacheInRedis()
    {
        using var client = fixture.Factory.CreateClient();

        var currenciesResp = await client.GetAsync("/api/v1/currencies");
        Assert.Equal(HttpStatusCode.OK, currenciesResp.StatusCode);
        var currenciesBody = await currenciesResp.Content.ReadAsStringAsync();
        Assert.Contains("\"JPY\"", currenciesBody);
        Assert.Contains("\"minorUnits\":0", currenciesBody);

        var callsBefore = fixture.FakeFxProvider.LatestCalls;
        var latest1 = await client.GetAsync("/api/v1/rates/latest?base=USD&symbols=BRL,JPY");
        var latest2 = await client.GetAsync("/api/v1/rates/latest?base=USD&symbols=BRL,JPY");
        Assert.Equal(HttpStatusCode.OK, latest1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, latest2.StatusCode);
        // Second identical request served from Redis cache without calling provider again
        Assert.Equal(callsBefore + 1, fixture.FakeFxProvider.LatestCalls);

        var convertResp = await client.PostAsJsonAsync("/api/v1/convert", new { from = "USD", to = "JPY", amount = "10.50" });
        Assert.Equal(HttpStatusCode.OK, convertResp.StatusCode);
        using var convDoc = JsonDocument.Parse(await convertResp.Content.ReadAsStringAsync());
        Assert.Equal("1678", convDoc.RootElement.GetProperty("convertedAmount").GetString());
        Assert.Equal(0, convDoc.RootElement.GetProperty("minorUnits").GetInt32());
        Assert.Equal("ECB/Frankfurter", convDoc.RootElement.GetProperty("provider").GetString());

        var batchResp = await client.PostAsJsonAsync("/api/v1/convert/batch", new
        {
            items = new[]
            {
                new { from = "USD", to = "BRL", amount = "100.00" },
                new { from = "BRL", to = "BRL", amount = "50.00" },
            },
        });
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
    }

    [Fact]
    public async Task HistoricalFxAndEconomicsEndpoints_PersistAndPaginateFromPostgres()
    {
        using var client = fixture.Factory.CreateClient();

        var fxHistory = await client.GetAsync("/api/v1/rates/history?base=USD&quote=BRL&from=2026-11-25&to=2026-12-01&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, fxHistory.StatusCode);
        using var fxDoc = JsonDocument.Parse(await fxHistory.Content.ReadAsStringAsync());
        Assert.Equal(2, fxDoc.RootElement.GetProperty("totalItems").GetInt32());

        var econLatest = await client.GetAsync("/api/v1/economics/indicators");
        Assert.Equal(HttpStatusCode.OK, econLatest.StatusCode);
        var econBody = await econLatest.Content.ReadAsStringAsync();
        Assert.Contains("BR_SELIC_TARGET", econBody);
        Assert.Contains("Banco Central do Brasil", econBody);

        var econHistory = await client.GetAsync("/api/v1/economics/history?code=BR_SELIC_TARGET&from=2026-11-01&to=2026-12-01&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, econHistory.StatusCode);
    }

    [Fact]
    public async Task InvalidRequest_ReturnsRfc9457ProblemDetailsWithoutStackTrace()
    {
        using var client = fixture.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/convert", new { from = "USD", to = "BRL", amount = "-10" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("invalid_amount", body);
        Assert.DoesNotContain("StackTrace", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PostgresStore_UpsertIsIdempotentAndAdvisoryLockRecordsIngestionRun()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
        var db = scope.ServiceProvider.GetRequiredService<AuroraDbContext>();

        var sample = new ExchangeRate(
            new CurrencyPair(new("EUR"), new("GBP")),
            0.8450m,
            new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero),
            DateTimeOffset.UtcNow,
            "ECB/Frankfurter");

        await store.UpsertExchangeRatesAsync([sample], CancellationToken.None);
        await store.UpsertExchangeRatesAsync([sample], CancellationToken.None);

        var count = await db.ExchangeRates.CountAsync(r => r.BaseCurrency == "EUR" && r.QuoteCurrency == "GBP");
        Assert.Equal(1, count);

        var executed = await store.TryExecuteWithIngestionLeaseAsync(
            "test-job:fx",
            "frankfurter-ecb",
            _ => Task.FromResult(1),
            CancellationToken.None);

        Assert.True(executed);
        Assert.True(await db.IngestionRuns.AnyAsync(r => r.JobKey == "test-job:fx" && r.Status == "Succeeded"));
    }

    [Fact]
    public async Task OldHistoricalQuote_IsNeverTreatedAsFreshEvenWhenRecentlyIngested()
    {
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
            var oldBackfilledQuote = new ExchangeRate(
                new CurrencyPair(new("GBP"), new("JPY")),
                150.00m,
                new DateTimeOffset(2024, 1, 10, 15, 0, 0, TimeSpan.Zero),
                DateTimeOffset.UtcNow,
                "ECB/Frankfurter");

            await store.UpsertExchangeRatesAsync([oldBackfilledQuote], CancellationToken.None);
        }

        using var client = fixture.Factory.CreateClient();
        var callsBefore = fixture.FakeFxProvider.LatestCalls;

        var response = await client.PostAsJsonAsync("/api/v1/convert", new { from = "GBP", to = "JPY", amount = "10.00" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        // Must have refreshed from provider (201.50 -> 2015 JPY), NOT used stale 2024 rate (150.00 -> 1500 JPY)
        Assert.True(fixture.FakeFxProvider.LatestCalls > callsBefore);
        Assert.Equal("2015", doc.RootElement.GetProperty("convertedAmount").GetString());
        Assert.False(doc.RootElement.GetProperty("isStale").GetBoolean());
    }

    [Fact]
    public async Task PartialHistoricalCoverage_TriggersBackfillForBothFxAndEconomicSeries()
    {
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
            var ingested = DateTimeOffset.UtcNow;
            await store.UpsertExchangeRatesAsync(
            [
                new ExchangeRate(new CurrencyPair(new("EUR"), new("CAD")), 1.48m, new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero), ingested, "ECB/Frankfurter"),
                new ExchangeRate(new CurrencyPair(new("EUR"), new("CAD")), 1.49m, new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero), ingested, "ECB/Frankfurter"),
            ], CancellationToken.None);
        }

        using var client = fixture.Factory.CreateClient();
        var fxHistoryCallsBefore = fixture.FakeFxProvider.HistoricalCalls;

        var fxResp = await client.GetAsync("/api/v1/rates/history?base=EUR&quote=CAD&from=2026-10-01&to=2026-12-01&page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, fxResp.StatusCode);
        Assert.Equal(fxHistoryCallsBefore + 1, fixture.FakeFxProvider.HistoricalCalls);

        var econCallsBefore = fixture.FakeEconProvider.FetchCalls;
        var econResp = await client.GetAsync("/api/v1/economics/history?code=BR_SELIC_TARGET&from=2026-01-01&to=2026-12-01&page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, econResp.StatusCode);
        Assert.Equal(econCallsBefore + 1, fixture.FakeEconProvider.FetchCalls);
    }

    [Fact]
    public async Task MultiProviderLatestSnapshot_DoesNotSilentlyDropSymbolsWhenProvidersDiffer()
    {
        var recentRef = DateTimeOffset.UtcNow.AddHours(-2);
        var newerRef = DateTimeOffset.UtcNow.AddHours(-1);
        var ingested = DateTimeOffset.UtcNow;

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
            // AUD/BRL exists in both BCB/PTAX (newer) and ECB/Frankfurter; AUD/JPY only in ECB/Frankfurter
            await store.UpsertExchangeRatesAsync(
            [
                new ExchangeRate(new CurrencyPair(new("AUD"), new("BRL")), 3.70m, newerRef, ingested, "BCB/PTAX"),
                new ExchangeRate(new CurrencyPair(new("AUD"), new("BRL")), 3.65m, recentRef, ingested, "ECB/Frankfurter"),
                new ExchangeRate(new CurrencyPair(new("AUD"), new("JPY")), 102.40m, recentRef, ingested, "ECB/Frankfurter"),
            ], CancellationToken.None);
        }

        using var client = fixture.Factory.CreateClient();
        var callsBefore = fixture.FakeFxProvider.LatestCalls;

        var resp = await client.GetAsync("/api/v1/rates/latest?base=AUD&symbols=BRL,JPY");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("ECB/Frankfurter", doc.RootElement.GetProperty("provider").GetString());
        var rates = doc.RootElement.GetProperty("rates");
        Assert.True(rates.TryGetProperty("BRL", out _));
        Assert.True(rates.TryGetProperty("JPY", out _));
        // Complete single-provider basket in store should satisfy fast path without calling upstream
        Assert.Equal(callsBefore, fixture.FakeFxProvider.LatestCalls);
    }

    [Fact]
    public async Task MultiProviderHistory_SelectsSingleConsistentProviderBeforeCountingAndPaginating()
    {
        var ingested = DateTimeOffset.UtcNow;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
            await store.UpsertExchangeRatesAsync(
            [
                new ExchangeRate(new CurrencyPair(new("CHF"), new("BRL")), 6.10m, new DateTimeOffset(2026, 11, 25, 15, 0, 0, TimeSpan.Zero), ingested, "ECB/Frankfurter"),
                new ExchangeRate(new CurrencyPair(new("CHF"), new("BRL")), 6.12m, new DateTimeOffset(2026, 11, 28, 15, 0, 0, TimeSpan.Zero), ingested, "ECB/Frankfurter"),
                new ExchangeRate(new CurrencyPair(new("CHF"), new("BRL")), 6.15m, new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero), ingested, "ECB/Frankfurter"),
                new ExchangeRate(new CurrencyPair(new("CHF"), new("BRL")), 6.11m, new DateTimeOffset(2026, 11, 25, 16, 0, 0, TimeSpan.Zero), ingested, "BCB/PTAX"),
                new ExchangeRate(new CurrencyPair(new("CHF"), new("BRL")), 6.16m, new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero), ingested, "BCB/PTAX"),
            ], CancellationToken.None);
        }

        using var client = fixture.Factory.CreateClient();
        var resp = await client.GetAsync("/api/v1/rates/history?base=CHF&quote=BRL&from=2026-11-25&to=2026-12-01&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("ECB/Frankfurter", doc.RootElement.GetProperty("provider").GetString());
        Assert.Equal(3, doc.RootElement.GetProperty("totalItems").GetInt32());

        var dates = doc.RootElement.GetProperty("points")
            .EnumerateArray()
            .Select(p => p.GetProperty("referenceDate").GetString())
            .ToArray();
        Assert.Equal(3, dates.Distinct().Count());
    }

    [Fact]
    public void LogSanitizer_StripsLineBreaksAndRejectsForgedCorrelationHeaders()
    {
        var forged = "req-123\r\nFAKE LOG ENTRY";
        var sanitized = Aurora.Api.Infrastructure.LogSanitizer.Sanitize(forged);
        Assert.DoesNotContain("\r", sanitized);
        Assert.DoesNotContain("\n", sanitized);

        var resolved = Aurora.Api.Infrastructure.CorrelationAndSecurityMiddleware.ResolveSafeCorrelationId(forged);
        Assert.NotEqual(forged, resolved);
        Assert.DoesNotContain("\r", resolved);
        Assert.DoesNotContain("\n", resolved);

        Assert.Equal("GET", Aurora.Api.Infrastructure.LogSanitizer.SanitizeHttpMethod("get"));
        Assert.Equal("OTHER", Aurora.Api.Infrastructure.LogSanitizer.SanitizeHttpMethod("EVIL\r\nMETHOD"));
    }
    [Fact]
    public async Task IronOreMigration_IsTransactionalSelectiveAndIdempotent()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuroraDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        CommodityObservationEntity Row(string code, DateOnly date) => new()
        {
            CommodityCode = code, CanonicalId = "CMDTY:GLOBAL:IRON_ORE", NamePtBr = "Iron", NameEnUs = "Iron",
            Category = "Metals", Unit = "USD/dmtu", Currency = "USD", PriceType = "MonthlyAverage",
            Frequency = "Monthly", Value = 90.6m, ReferenceDate = date,
            IngestedAtUtc = DateTimeOffset.UtcNow, Provider = "World Bank Pink Sheet", Attribution = "World Bank",
        };
        db.CommodityObservations.AddRange(Row("WB_IRON_ORE", new(2026, 11, 1)),
            Row("WB_IRON_ORE", new(2005, 1, 1)), Row("OTHER_IRON", new(2026, 11, 1)));
        await db.SaveChangesAsync();
        var migration = new Aurora.Infrastructure.Persistence.Migrations.CorrectIronOreSpotUnit();
        var operation = Assert.Single(migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>());
        var first = await db.Database.ExecuteSqlRawAsync(operation.Sql);
        var second = await db.Database.ExecuteSqlRawAsync(operation.Sql);
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        db.ChangeTracker.Clear();
        var affected = await db.CommodityObservations.SingleAsync(x => x.CommodityCode == "WB_IRON_ORE" && x.ReferenceDate.Year == 2026);
        Assert.Equal("USD/dmt", affected.Unit);
        Assert.Equal(90.6m, affected.Value);
        Assert.Equal(2, await db.CommodityObservations.CountAsync(x => x.Unit == "USD/dmtu"));
        await transaction.RollbackAsync();
    }

}
