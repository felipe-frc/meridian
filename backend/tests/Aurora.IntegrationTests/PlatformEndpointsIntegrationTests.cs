using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aurora.IntegrationTests;

public sealed class PlatformEndpointsIntegrationTests : IClassFixture<AuroraPlatformFixture>
{
    private readonly AuroraPlatformFixture _fixture;

    public PlatformEndpointsIntegrationTests(AuroraPlatformFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData("2025-01-15", "2025-02-28", true)]
    [InlineData("2024-12-01", "2025-02-28", false)]
    [InlineData("2025-01-01", "2025-03-01", false)]
    public async Task Inflation_RequiresCompleteInclusiveCalendarMonths(string start, string end, bool complete)
    {
        using var client = _fixture.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/calculators/inflation", new
        {
            amount = "1000", currency = "BRL", startDate = start, endDate = end,
        });
        Assert.Equal(complete ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(complete ? "1030.20" : "incomplete_inflation_coverage",
            doc.RootElement.GetProperty(complete ? "correctedAmount" : "errorCode").GetString());
    }

    [Fact]
    public async Task CoinGecko_PublicEndpointsDoNotExposeRestrictedPersistedOrCachedSnapshots()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<Aurora.Application.Abstractions.IPlatformDataStore>();
        var now = DateTimeOffset.UtcNow;
        var snapshot = new Aurora.Domain.MarketData.MarketAssetSnapshot(
            new(Aurora.Domain.Assets.AssetClass.Cryptocurrency, "GLOBAL", "BTC"), "Restricted test Bitcoin", "crypto", "USD",
            12345m, null, null, null, null, null, null, null, null, now, now,
            Aurora.Domain.Assets.DataGranularity.Intraday, Aurora.Domain.Assets.ValidityState.Delayed, "CoinGecko", "CoinGecko");
        await store.UpsertMarketSnapshotsAsync([snapshot], CancellationToken.None);
        var redis = scope.ServiceProvider.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>().GetDatabase();
        const string key = "markets:v2:crypto:latest";
        await redis.StringSetAsync(key, JsonSerializer.Serialize(new[] { snapshot }, JsonSerializerOptions.Web), TimeSpan.FromMinutes(10));
        try
        {
            using var client = _fixture.Factory.CreateClient();
            var categoryRaw = await client.GetStringAsync("/api/v1/markets/crypto");
            Assert.DoesNotContain("Restricted test Bitcoin", categoryRaw);
            Assert.DoesNotContain("12345", categoryRaw);
            using var category = JsonDocument.Parse(categoryRaw);
            Assert.True(category.RootElement.GetProperty("isAvailable").GetBoolean());
            Assert.Equal("coinmetrics", category.RootElement.GetProperty("provider").GetProperty("slug").GetString());

            var detailRaw = await client.GetStringAsync("/api/v1/markets/crypto/BTC?from=2026-11-01&to=2026-12-01");
            Assert.DoesNotContain("Restricted test Bitcoin", detailRaw);
            Assert.DoesNotContain("12345", detailRaw);
            using var detail = JsonDocument.Parse(detailRaw);
            Assert.Equal("Coin Metrics", detail.RootElement.GetProperty("quote").GetProperty("provider").GetString());
            Assert.True(detail.RootElement.GetProperty("history").GetArrayLength() >= 2);

            var search = await client.GetStringAsync("/api/v1/assets/search?q=BTC");
            Assert.DoesNotContain("Restricted test Bitcoin", search);
            Assert.DoesNotContain("12345", search);
            Assert.Contains("CRYPTO:GLOBAL:BTC", search);
        }
        finally
        {
            await redis.KeyDeleteAsync(key);
            var db = scope.ServiceProvider.GetRequiredService<Aurora.Infrastructure.Persistence.AuroraDbContext>();
            await db.MarketAssetSnapshots.Where(x => x.CanonicalId == "CRYPTO:GLOBAL:BTC" && x.Provider == "CoinGecko").ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task CoinMetrics_CachesQuotesPersistsIdempotentlyAndServesHistoryWithoutRedundantQuoteCalls()
    {
        using var client = _fixture.Factory.CreateClient();
        var quotesBefore = _fixture.FakeCryptoProvider.QuoteCalls;

        var firstRaw = await client.GetStringAsync("/api/v1/markets/crypto");
        var secondRaw = await client.GetStringAsync("/api/v1/markets/crypto");
        Assert.Contains("Coin Metrics", firstRaw);
        Assert.Equal(firstRaw, secondRaw);

        // Selecting BTC detail reuses cached category quotes without an extra FetchQuotesAsync call
        var detailRaw = await client.GetStringAsync("/api/v1/markets/crypto/BTC?from=2026-11-01&to=2026-12-02");
        Assert.Contains("CRYPTO:GLOBAL:BTC", detailRaw);
        Assert.True(_fixture.FakeCryptoProvider.QuoteCalls <= quotesBefore + 1);

        // Verify idempotent PostgreSQL persistence & null MarketCap preservation for SOL
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Aurora.Infrastructure.Persistence.AuroraDbContext>();
        var rows = await db.MarketAssetSnapshots.Where(x => x.Provider == "Coin Metrics").ToListAsync();
        Assert.Equal(2, rows.Count);
        var sol = Assert.Single(rows, r => r.Symbol == "SOL");
        Assert.Null(sol.MarketCap);
        Assert.NotNull(sol.Volume);
    }

    [Fact]
    public async Task FixedIncome_HttpSettlesIndependentDatedLotsAndNetChart()
    {
        using var client = _fixture.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/calculators/fixed-income", new
        {
            label = "Dated CDB", productType = "Prefixed", instrument = "Cdb", currency = "BRL",
            initialPrincipal = "10000", monthlyContribution = "0", months = 14, ratePercent = "12",
            taxRegime = "BrazilRegressiveIr", annualFeePercent = "0", startDate = "2025-01-01",
            redemptionDate = "2026-02-05", contributions = new[] { new { date = "2025-08-09", amount = "5000" } },
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = doc.RootElement;
        Assert.Equal(400, result.GetProperty("calendarDays").GetInt32());
        Assert.Equal("16313.70", result.GetProperty("netFinalBalance").GetString());
        Assert.Equal("296.08", result.GetProperty("estimatedTax").GetString());
        Assert.Equal("0.00", result.GetProperty("estimatedIof").GetString());
        Assert.Equal(2, result.GetProperty("lots").GetArrayLength());
        Assert.Equal("16313.70", result.GetProperty("evolution").EnumerateArray().Last().GetProperty("balance").GetString());
    }

    [Fact]
    public async Task ProvidersGovernance_ReturnsActiveAndGatedProvidersWithExplicitMetadata()
    {
        using var client = _fixture.Factory.CreateClient();
        var response = await client.GetAsync("/api/v1/providers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = doc.RootElement.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 8);

        var slugs = items.EnumerateArray().Select(e => e.GetProperty("slug").GetString()).ToHashSet();
        Assert.Contains("frankfurter-ecb", slugs);
        Assert.Contains("bcb-sgs", slugs);
        Assert.Contains("bcb-icbr", slugs);
        Assert.Contains("ibge-calendar", slugs);
        Assert.Contains("coinmetrics", slugs);
        Assert.Contains("coingecko", slugs);
        Assert.Contains("brapi", slugs);
    }

    [Fact]
    public async Task GatedMarketCategories_ReturnExplicitUnavailabilityWithoutFabricatingData()
    {
        using var client = _fixture.Factory.CreateClient();
        foreach (var category in new[] { "br-equities", "global-equities", "indices" })
        {
            var response = await client.GetAsync($"/api/v1/markets/{category}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.False(doc.RootElement.GetProperty("isAvailable").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("unavailabilityReason").GetString()));
            Assert.Equal(0, doc.RootElement.GetProperty("items").GetArrayLength());
        }
    }

    [Fact]
    public async Task AssetSearch_FindsCurrenciesIndicatorsAndCommoditiesByCanonicalIdOrName()
    {
        using var client = _fixture.Factory.CreateClient();
        var response = await client.GetAsync("/api/v1/assets/search?q=USD");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = doc.RootElement.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 1);
        Assert.Contains(items.EnumerateArray(), e => e.GetProperty("canonicalId").GetString() == "FX:GLOBAL:USD");
    }

    [Fact]
    public async Task Calculators_CompoundFixedIncomeRealReturnInternationalPurchase_WorkEndToEnd()
    {
        using var client = _fixture.Factory.CreateClient();

        // 1. Compound Interest
        var compResp = await client.PostAsJsonAsync("/api/v1/calculators/compound-interest", new
        {
            initialPrincipal = "10000",
            monthlyContribution = "500",
            currency = "BRL",
            ratePercent = "12",
            ratePeriodicity = "Annual",
            months = 12,
        });
        Assert.Equal(HttpStatusCode.OK, compResp.StatusCode);
        using (var doc = JsonDocument.Parse(await compResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("16000.00", doc.RootElement.GetProperty("totalContributed").GetString());
            Assert.Equal(13, doc.RootElement.GetProperty("evolution").GetArrayLength());
        }

        // 2. Real Return (Fisher)
        var realResp = await client.PostAsJsonAsync("/api/v1/calculators/real-return", new
        {
            nominalReturnPercent = "10",
            inflationPercent = "5",
        });
        Assert.Equal(HttpStatusCode.OK, realResp.StatusCode);
        using (var doc = JsonDocument.Parse(await realResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("4.7619", doc.RootElement.GetProperty("realReturnPercent").GetString());
        }

        // 3. International Purchase (using authoritative FX engine from fixture)
        var intlResp = await client.PostAsJsonAsync("/api/v1/calculators/international-purchase", new
        {
            foreignAmount = "100",
            foreignCurrency = "USD",
            targetCurrency = "BRL",
            spreadPercent = "4",
            fixedFee = "0",
            percentageFeePercent = "0",
            taxPercent = "3.38",
        });
        Assert.Equal(HttpStatusCode.OK, intlResp.StatusCode);
        using (var doc = JsonDocument.Parse(await intlResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("USD", doc.RootElement.GetProperty("foreignCurrency").GetString());
            Assert.Equal("BRL", doc.RootElement.GetProperty("targetCurrency").GetString());
            Assert.True(decimal.Parse(doc.RootElement.GetProperty("totalCost").GetString()!, System.Globalization.CultureInfo.InvariantCulture) > 550m);
        }

        // 4. Compare Investments
        var cmpResp = await client.PostAsJsonAsync("/api/v1/calculators/compare-investments", new
        {
            scenarios = new object[]
            {
                new
                {
                    label = "CDB 100% CDI",
                    productType = "PostFixedCdi",
                    currency = "BRL",
                    initialPrincipal = "10000",
                    monthlyContribution = "0",
                    months = 12,
                    ratePercent = "100",
                    benchmarkAnnualRatePercent = 12.0,
                    taxRegime = "BrazilRegressiveIr",
                    annualFeePercent = "0",
                },
                new
                {
                    label = "LCI 92% CDI",
                    productType = "PostFixedCdi",
                    currency = "BRL",
                    initialPrincipal = "10000",
                    monthlyContribution = "0",
                    months = 12,
                    ratePercent = "92",
                    benchmarkAnnualRatePercent = 12.0,
                    taxRegime = "Exempt",
                    annualFeePercent = "0",
                },
            },
        });
        Assert.Equal(HttpStatusCode.OK, cmpResp.StatusCode);
        using (var doc = JsonDocument.Parse(await cmpResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("LCI 92% CDI", doc.RootElement.GetProperty("bestNetScenarioLabel").GetString());
        }
    }

    [Fact]
    public async Task SelectiveHttpCompression_CompressesPublicJsonOnly_AndSkipsHealthAndAuthHeaders()
    {
        using var client = _fixture.Factory.CreateClient();

        // 1. Public /api/v1/currencies with Accept-Encoding: br, gzip returns compressed payload + Vary
        using var brReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/currencies");
        brReq.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
        var brResp = await client.SendAsync(brReq);
        Assert.Equal(HttpStatusCode.OK, brResp.StatusCode);
        Assert.Contains(brResp.Content.Headers.ContentEncoding, e => e is "br" or "gzip");
        Assert.Contains("Accept-Encoding", brResp.Headers.Vary, StringComparer.OrdinalIgnoreCase);

        // 2. /health/live is never compressed
        using var healthReq = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        healthReq.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
        var healthResp = await client.SendAsync(healthReq);
        Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
        Assert.Empty(healthResp.Content.Headers.ContentEncoding);

        // 3. Requests carrying Authorization or Cookie headers are never compressed (BREACH defense-in-depth)
        using var authReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/currencies");
        authReq.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
        authReq.Headers.TryAddWithoutValidation("Authorization", "Bearer dummy-test-token");
        var authResp = await client.SendAsync(authReq);
        Assert.Equal(HttpStatusCode.OK, authResp.StatusCode);
        Assert.Empty(authResp.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task OperationalSecurity_RejectsMalformedInputs_AndNeverLeaksSecretsOrStackTraces()
    {
        using var client = _fixture.Factory.CreateClient();

        // 1. Malformed date range -> HTTP 400 ProblemDetails without stack trace
        var badDate = await client.GetAsync("/api/v1/rates/history?base=USD&quote=BRL&from=not-a-date&to=2026-12-01");
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        var badDateBody = await badDate.Content.ReadAsStringAsync();
        Assert.DoesNotContain("System.Exception", badDateBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("StackTrace", badDateBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password=", badDateBody, StringComparison.OrdinalIgnoreCase);

        // 2. Excessive historical date range (> max allowed) -> HTTP 400 ProblemDetails
        var wideRange = await client.GetAsync("/api/v1/rates/history?base=USD&quote=BRL&from=1900-01-01&to=2026-12-01");
        Assert.Equal(HttpStatusCode.BadRequest, wideRange.StatusCode);

        // 3. Abusive pagination (pageSize=999999) -> safely clamped or rejected without 5xx
        var abusivePage = await client.GetAsync("/api/v1/calendar/events?from=2026-01-01&to=2026-12-31&page=1&pageSize=999999");
        Assert.True(
            abusivePage.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest,
            $"Expected 200 (clamped) or 400, got {abusivePage.StatusCode}");

        // 4. Restricted providers remain unavailable (no unauthorized activation)
        var brEquities = await client.GetAsync("/api/v1/markets/br-equities");
        Assert.Equal(HttpStatusCode.OK, brEquities.StatusCode);
        using var doc = JsonDocument.Parse(await brEquities.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("isAvailable").GetBoolean());
    }

    [Fact]
    public async Task RateLimiter_IgnoresSpoofedXForwardedForHeaders()
    {
        using var limitedFactory = _fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:PermitLimit", "3");
            builder.UseSetting("RateLimiting:WindowSeconds", "59");
        });

        using var client = limitedFactory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/currencies");
            // Spoof a different X-Forwarded-For on every request — must NOT bypass rate limit
            req.Headers.TryAddWithoutValidation("X-Forwarded-For", $"203.0.113.{i + 1}");
            var resp = await client.SendAsync(req);
            statuses.Add(resp.StatusCode);
        }

        Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task DistributedRateLimiter_AdmittedRequests_AreNotDoublePenalizedAcrossWindowTransition()
    {
        using var factory = _fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:PermitLimit", "2");
            builder.UseSetting("RateLimiting:WindowSeconds", "2");
        });

        using var client = factory.CreateClient();

        // Align to the second half of a 2-second Redis epoch window so that 950ms later
        // Redis has rolled over into the next window while a 2-second local window would still be active.
        var offsetMs = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 2000);
        if (offsetMs < 1100)
        {
            await Task.Delay(1150 - offsetMs);
        }
        else if (offsetMs > 1750)
        {
            await Task.Delay((2000 - offsetMs) + 1150);
        }

        // Window 1: 2 requests admitted by Redis
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/currencies")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/currencies")).StatusCode);

        // Wait just past the Redis 2s epoch boundary (< 1.1s elapsed, still inside any 2s local window!)
        var remainingToBoundaryMs = 2000 - (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 2000);
        await Task.Delay(remainingToBoundaryMs + 100);

        // Window 2: 2 requests must BOTH succeed (proving local limiter did not double-count Window 1)
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/currencies")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/currencies")).StatusCode);

        // 3rd request in Window 2 must be rejected by Redis with HTTP 429 and Retry-After
        var rejected = await client.GetAsync("/api/v1/currencies");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.RetryAfter is not null);
    }

    [Fact]
    public async Task RateLimiter_FallsBackToLocalLimiter_WhenRedisIsUnavailable()
    {
        using var fallbackFactory = _fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Redis", "");
            builder.UseSetting("RateLimiting:PermitLimit", "3");
            builder.UseSetting("RateLimiting:WindowSeconds", "58");
        });

        using var client = fallbackFactory.CreateClient();
        var responses = new List<HttpResponseMessage>();
        for (var i = 0; i < 5; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/currencies");
            req.Headers.TryAddWithoutValidation("X-Forwarded-For", $"198.51.100.{i + 1}");
            responses.Add(await client.SendAsync(req));
        }

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var rejected = responses.Where(r => r.StatusCode == HttpStatusCode.TooManyRequests).ToArray();
        Assert.Equal(2, rejected.Length);
        Assert.All(rejected, r => Assert.NotNull(r.Headers.RetryAfter));
    }
}
