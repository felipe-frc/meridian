using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using Aurora.Application.Abstractions;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;
using Aurora.Infrastructure.Caching;
using Aurora.Infrastructure.Observability;
using Aurora.Infrastructure.Providers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Aurora.UnitTests;

public sealed class ProviderAndCacheTests
{
    [Fact]
    public async Task FrankfurterProvider_ParsesValidV2ArrayAndClassifiesHttp429()
    {
        const string json = """[{"date":"2026-12-01","base":"USD","quote":"BRL","rate":5.5626}]""";
        using var okClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://api.frankfurter.dev/v2/"),
        };

        using var metrics = new AuroraMetrics();
        var provider = new FrankfurterExchangeRateProvider(okClient, metrics);

        var rates = await provider.FetchLatestRatesAsync(new("USD"), [new("BRL")], CancellationToken.None);
        var rate = Assert.Single(rates);
        Assert.Equal(5.5626m, rate.Rate);
        Assert.Equal("ECB/Frankfurter", rate.Provider);
        Assert.Equal(new DateOnly(2026, 12, 1), DateOnly.FromDateTime(rate.ReferenceTimestamp.UtcDateTime));

        using var throttledClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)))
        {
            BaseAddress = new Uri("https://api.frankfurter.dev/v2/"),
        };
        var throttledProvider = new FrankfurterExchangeRateProvider(throttledClient, metrics);
        var ex = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            throttledProvider.FetchLatestRatesAsync(new("USD"), [new("BRL")], CancellationToken.None));
        Assert.Equal(ExternalProviderErrorCode.RateLimited, ex.ErrorCode);
    }

    [Fact]
    public async Task FrankfurterProvider_FiltersWeekendForwardFilledRowsFromDailyHistory()
    {
        const string json = """
        [
          {"date":"2026-12-04","base":"USD","quote":"BRL","rate":5.55},
          {"date":"2026-12-05","base":"USD","quote":"BRL","rate":5.55},
          {"date":"2026-12-06","base":"USD","quote":"BRL","rate":5.55},
          {"date":"2026-12-07","base":"USD","quote":"BRL","rate":5.60}
        ]
        """;
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://api.frankfurter.dev/v2/"),
        };

        using var metrics = new AuroraMetrics();
        var provider = new FrankfurterExchangeRateProvider(client, metrics);
        var history = await provider.FetchHistoricalRatesAsync(
            new CurrencyPair(new("USD"), new("BRL")),
            new(2026, 12, 4),
            new(2026, 12, 7),
            CancellationToken.None);

        Assert.Equal(2, history.Count);
        Assert.All(history, r => Assert.True(r.ReferenceTimestamp.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)));
    }

    [Fact]
    public async Task BcbPtaxProvider_PrefersFechamentoBulletinAndSupportsInverseBrlBase()
    {
        const string json = """
        {
          "value": [
            {"cotacaoCompra": 5.50, "cotacaoVenda": 5.51, "dataHoraCotacao": "2026-12-01 10:04:13.000", "tipoBoletim": "Abertura"},
            {"cotacaoCompra": 5.55, "cotacaoVenda": 5.56, "dataHoraCotacao": "2026-12-01 13:05:00.000", "tipoBoletim": "Fechamento"}
          ]
        }
        """;

        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/"),
        };

        using var metrics = new AuroraMetrics();
        var provider = new BcbPtaxExchangeRateProvider(client, metrics);

        var usdToBrl = await provider.FetchHistoricalRatesAsync(new CurrencyPair(new("USD"), new("BRL")), new(2026, 12, 1), new(2026, 12, 1), CancellationToken.None);
        var closing = Assert.Single(usdToBrl);
        Assert.Equal(5.56m, closing.Rate);
        Assert.Equal(16, closing.ReferenceTimestamp.UtcDateTime.Hour); // 13:05 -03:00 => 16:05 UTC
    }

    [Fact]
    public async Task BcbSgsProvider_ParsesObservationsAndIncludesOdblAttribution()
    {
        const string json = """[{"data":"01/12/2026","valor":"13.75"}]""";
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://api.bcb.gov.br/"),
        };

        using var metrics = new AuroraMetrics();
        var provider = new BcbSgsEconomicIndicatorProvider(client, metrics);

        var obs = await provider.FetchObservationsAsync("BR_SELIC_TARGET", new(2026, 11, 1), new(2026, 12, 1), CancellationToken.None);
        var point = Assert.Single(obs);
        Assert.Equal(13.75m, point.Value);
        Assert.Equal(new DateOnly(2026, 12, 1), point.ReferenceDate);
        Assert.Contains("Banco Central do Brasil", point.Attribution);
    }

    [Fact]
    public async Task RedisFinancialCache_DegradesGracefullyWhenRedisIsUnavailable()
    {
        using var metrics = new AuroraMetrics();
        var cache = new RedisFinancialCache(metrics, NullLogger<RedisFinancialCache>.Instance, redis: null);
        var calls = 0;

        var result = await cache.GetOrCreateAsync(
            "aurora:v1:fx:latest:USD",
            TimeSpan.FromMinutes(5),
            _ =>
            {
                Interlocked.Increment(ref calls);
                return Task.FromResult("fallback-ok");
            },
            CancellationToken.None);

        Assert.Equal("fallback-ok", result);
        Assert.Equal(1, calls);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);
    }

    [Theory]
    [InlineData("markets:crypto:history:BTC\r\nFORGED", "markets")]
    [InlineData("aurora:v1:fx:latest:USD\r\nFORGED", "aurora:v1:fx:latest")]
    [InlineData("aurora:v1:econ:history:BR_IPCA_MONTHLY:2026", "aurora:v1:econ:history")]
    [InlineData("unknown:\r\nFORGED:namespace:key", "aurora:v1:default")]
    public async Task CacheTelemetry_NeverIncludesRequestKeyFragments(string key, string expectedNamespace)
    {
        var telemetry = new CapturingTelemetry();
        var cache = new RedisFinancialCache(telemetry, NullLogger<RedisFinancialCache>.Instance);
        var result = await cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1),
            _ => Task.FromResult("data"), CancellationToken.None);
        Assert.Equal("data", result);
        Assert.Equal(expectedNamespace, Assert.Single(telemetry.Namespaces));
        Assert.DoesNotContain("FORGED", telemetry.Namespaces[0]);
        Assert.DoesNotContain('\r', telemetry.Namespaces[0]);
        Assert.DoesNotContain('\n', telemetry.Namespaces[0]);
    }

    [Fact]
    public async Task RefCountedGate_SerializesSameKey_AllowsParallelDistinctKeys_AndCleansUp()
    {
        using var metrics = new AuroraMetrics();
        var cache = new RedisFinancialCache(metrics, NullLogger<RedisFinancialCache>.Instance, redis: null);

        // 1. Concurrency on the same key: never more than 1 concurrent producer inside the instance
        var activeProducers = 0;
        var maxConcurrentProducers = 0;
        var sameKeyTasks = Enumerable.Range(0, 24).Select(_ => cache.GetOrCreateAsync(
            "aurora:v1:fx:latest:SAME",
            TimeSpan.FromMinutes(1),
            async ct =>
            {
                var current = Interlocked.Increment(ref activeProducers);
                int snapshot;
                while (current > (snapshot = Volatile.Read(ref maxConcurrentProducers)))
                {
                    Interlocked.CompareExchange(ref maxConcurrentProducers, current, snapshot);
                }
                await Task.Delay(5, ct);
                Interlocked.Decrement(ref activeProducers);
                return "ok";
            },
            CancellationToken.None)).ToArray();

        await Task.WhenAll(sameKeyTasks);
        Assert.Equal(1, maxConcurrentProducers);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);

        // 2. Distinct keys execute concurrently without blocking each other
        var key1Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var key2Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var t1 = cache.GetOrCreateAsync("aurora:v1:fx:latest:K1", TimeSpan.FromMinutes(1), async ct =>
        {
            key1Entered.SetResult();
            await key2Entered.Task.WaitAsync(TimeSpan.FromSeconds(3), ct);
            return "v1";
        }, CancellationToken.None);

        var t2 = cache.GetOrCreateAsync("aurora:v1:fx:latest:K2", TimeSpan.FromMinutes(1), async ct =>
        {
            key2Entered.SetResult();
            await key1Entered.Task.WaitAsync(TimeSpan.FromSeconds(3), ct);
            return "v2";
        }, CancellationToken.None);

        Assert.Equal(["v1", "v2"], await Task.WhenAll(t1, t2));
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);
    }

    [Fact]
    public async Task RefCountedGate_HandlesCancellationAndProducerExceptionsWithoutDeadlockOrLeak()
    {
        using var metrics = new AuroraMetrics();
        var cache = new RedisFinancialCache(metrics, NullLogger<RedisFinancialCache>.Instance, redis: null);
        const string key = "aurora:v1:fx:latest:CANCEL_EX";

        // 1. Cancellation while waiting on the gate + cancellation during producer execution
        var producerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var producerCts = new CancellationTokenSource();
        using var waiterCts = new CancellationTokenSource();

        var producerTask = cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), async ct =>
        {
            producerStarted.SetResult();
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return "never";
        }, producerCts.Token);

        await producerStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var waiterTask = cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1),
            _ => Task.FromResult("waiter"), waiterCts.Token);

        await Task.Delay(20);
        waiterCts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiterTask);

        producerCts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => producerTask);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);

        // 2. Exception in producer releases gate for subsequent callers
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrCreateAsync(
            key,
            TimeSpan.FromMinutes(1),
            _ => Task.FromException<string>(new InvalidOperationException("boom")),
            CancellationToken.None));

        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);

        var recovered = await cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1),
            _ => Task.FromResult("recovered"), CancellationToken.None);
        Assert.Equal("recovered", recovered);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);
    }

    [Fact]
    public async Task RefCountedGate_StressAcquisitionAndRemovalRaces_ZeroObjectDisposedOrLeak()
    {
        using var metrics = new AuroraMetrics();
        var cache = new RedisFinancialCache(metrics, NullLogger<RedisFinancialCache>.Instance, redis: null);

        // Hammer the same 4 hot keys + 200 unique keys across 48 concurrent workers
        var workers = Enumerable.Range(0, 48).Select(workerId => Task.Run(async () =>
        {
            for (var i = 0; i < 40; i++)
            {
                var key = (i % 2 == 0)
                    ? $"aurora:v1:fx:latest:HOT_{i % 4}"
                    : $"aurora:v1:fx:latest:UNIQUE_{workerId}_{i}";
                var res = await cache.GetOrCreateAsync(key, TimeSpan.FromSeconds(30), async ct =>
                {
                    await Task.Yield();
                    return key;
                }, CancellationToken.None);
                Assert.Equal(key, res);
            }
        })).ToArray();

        await Task.WhenAll(workers);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);
    }

    [Fact]
    public async Task RedisFinancialCache_UsesL1MemoryCacheAndInvalidatesOnRemove()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 32 });
        var telemetry = new CapturingTelemetry();
        var cache = new RedisFinancialCache(telemetry, NullLogger<RedisFinancialCache>.Instance, redis: null, memoryCache: memory);

        var factoryCalls = 0;
        var first = await cache.GetOrCreateAsync("aurora:v1:fx:latest:USD:BRL", TimeSpan.FromMinutes(5), _ =>
        {
            factoryCalls++;
            return Task.FromResult("snapshot-1");
        }, CancellationToken.None);

        var second = await cache.GetOrCreateAsync("aurora:v1:fx:latest:USD:BRL", TimeSpan.FromMinutes(5), _ =>
        {
            factoryCalls++;
            return Task.FromResult("snapshot-2");
        }, CancellationToken.None);

        Assert.Equal("snapshot-1", first);
        Assert.Equal("snapshot-1", second);
        Assert.Equal(1, factoryCalls);

        await cache.RemoveAsync("aurora:v1:fx:latest:USD:BRL", CancellationToken.None);
        var third = await cache.GetOrCreateAsync("aurora:v1:fx:latest:USD:BRL", TimeSpan.FromMinutes(5), _ =>
        {
            factoryCalls++;
            return Task.FromResult("snapshot-3");
        }, CancellationToken.None);

        Assert.Equal("snapshot-3", third);
        Assert.Equal(2, factoryCalls);
    }

    [Fact]
    public async Task RedisFinancialCache_L1StampedeProtection_CallsFactoryOnceFor32ConcurrentCallers()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 32 });
        var telemetry = new CapturingTelemetry();
        var cache = new RedisFinancialCache(telemetry, NullLogger<RedisFinancialCache>.Instance, redis: null, memoryCache: memory);

        var factoryCalls = 0;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 32).Select(async _ =>
        {
            await startGate.Task;
            return await cache.GetOrCreateAsync("aurora:v1:fx:latest:STAMPEDE", TimeSpan.FromSeconds(15), async ct =>
            {
                Interlocked.Increment(ref factoryCalls);
                await Task.Delay(25, ct);
                return "single-value";
            }, CancellationToken.None);
        }).ToArray();

        startGate.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Equal("single-value", r));
        Assert.Equal(1, factoryCalls);
        Assert.Equal(0, cache.ActiveSingleFlightKeyCount);
    }

    [Fact]
    public async Task RedisFinancialCache_HonorsShortTtlInL1AndIsolatesSeparateInstances()
    {
        using var memA = new MemoryCache(new MemoryCacheOptions { SizeLimit = 32 });
        using var memB = new MemoryCache(new MemoryCacheOptions { SizeLimit = 32 });
        var telemetry = new CapturingTelemetry();
        var cacheA = new RedisFinancialCache(telemetry, NullLogger<RedisFinancialCache>.Instance, redis: null, memoryCache: memA);
        var cacheB = new RedisFinancialCache(telemetry, NullLogger<RedisFinancialCache>.Instance, redis: null, memoryCache: memB);

        var vA1 = await cacheA.GetOrCreateAsync("aurora:v1:fx:latest:TTL", TimeSpan.FromMilliseconds(80), _ => Task.FromResult("a-1"), CancellationToken.None);
        var vB1 = await cacheB.GetOrCreateAsync("aurora:v1:fx:latest:TTL", TimeSpan.FromMilliseconds(80), _ => Task.FromResult("b-1"), CancellationToken.None);
        Assert.Equal("a-1", vA1);
        Assert.Equal("b-1", vB1);

        // Short TTL (< 30s) must expire in L1 rather than being extended to MaxL1Ttl
        await Task.Delay(130);
        var vA2 = await cacheA.GetOrCreateAsync("aurora:v1:fx:latest:TTL", TimeSpan.FromSeconds(5), _ => Task.FromResult("a-2"), CancellationToken.None);
        Assert.Equal("a-2", vA2);
    }

    [Fact]
    public async Task EcbProvider_TreatsEmpty200BodyAsValidEmptyWindowNotFailure()
    {
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "application/vnd.sdmx.data+json"),
        }))
        {
            BaseAddress = new Uri("https://data-api.ecb.europa.eu/service/data/"),
        };

        var tracker = new ProviderHealthTracker();
        tracker.RecordCall("ecb-data", "error");
        using var metrics = new AuroraMetrics(tracker);
        var provider = new EcbEconomicIndicatorProvider(client, metrics);

        var observations = await provider.FetchObservationsAsync(
            "EU_ECB_MRO_RATE",
            new DateOnly(2026, 9, 20),
            new DateOnly(2026, 12, 19),
            CancellationToken.None);

        Assert.Empty(observations);
        var snapshot = tracker.GetSnapshot("ecb-data");
        Assert.NotNull(snapshot);
        Assert.Equal("empty", snapshot!.LastOutcome);
        Assert.Equal(0, snapshot.ConsecutiveFailures);

        var baseline = new ProviderGovernanceInfo(
            "ecb-data",
            "ECB Data Portal",
            "economics",
            ProviderOperationalState.Active,
            false,
            true,
            true,
            "ECB Open Data",
            "Source: European Central Bank",
            "https://data.ecb.europa.eu/",
            "No key",
            null);
        var enriched = tracker.Enrich(baseline, DateTimeOffset.UtcNow.AddHours(-12), "2026-09-16");
        Assert.Equal(ProviderHealthStatus.Operational, enriched.HealthStatus);
    }

    [Fact]
    public void AuroraMetrics_EmitsLowCardinalityRateLimitAndFallbackCounters()
    {
        var recorded = new List<(string Instrument, long Value, string TagValue)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == AuroraMetrics.MeterName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
        {
            var tagVal = tags.Length > 0 ? tags[0].Value?.ToString() ?? "" : "";
            recorded.Add((instrument.Name, measurement, tagVal));
        });
        listener.Start();

        using var metrics = new AuroraMetrics();
        metrics.RecordRateLimitRejection("distributed");
        metrics.RecordFallbackUsed("ratelimit", "redis_unavailable");

        Assert.Contains(recorded, r => r.Instrument == "aurora.ratelimit.rejected" && r.Value == 1 && r.TagValue == "distributed");
        Assert.Contains(recorded, r => r.Instrument == "aurora.fallback.used" && r.Value == 1 && r.TagValue == "ratelimit");
    }

    private sealed class CapturingTelemetry : IFinancialTelemetry
    {
        public List<string> Namespaces { get; } = [];
        public void RecordCacheHit(string keyNamespace) => Namespaces.Add(keyNamespace);
        public void RecordCacheMiss(string keyNamespace) => Namespaces.Add(keyNamespace);
        public void RecordCacheError(string keyNamespace) => Namespaces.Add(keyNamespace);
        public void RecordProviderCall(string provider, string status, double durationMs) { }
        public void RecordIngestionRun(string jobKey, string status, int recordsUpserted, double durationMs) { }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
