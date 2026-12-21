using System.Net;
using System.Text.Json;
using Aurora.Application.Abstractions;
using Aurora.Application.Observatory;
using Aurora.Domain.Assets;
using Aurora.Domain.MarketData;
using Aurora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Aurora.IntegrationTests;

public sealed class ObservatoryIntegrationTests(AuroraPlatformFixture fixture) : IClassFixture<AuroraPlatformFixture>
{
    [Fact]
    public async Task PopulationSnapshot_ReusesPersistedBatchAndCacheWithoutAddingGlobeLayerOrProviderCalls()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
        var cache = scope.ServiceProvider.GetRequiredService<IFinancialCache>();
        var definition = ObservatoryCatalog.Require("population");
        var observation = new EconomicIndicatorObservation(definition.Code("BRA"), definition.SourceCode, "BR", definition.NamePt, definition.NameEn,
            "persons", DataGranularity.Annual, "UTC", 212000001m, new(2024, 12, 31), DateTimeOffset.UtcNow, "WorldBank", "CC BY 4.0");
        await store.UpsertEconomicObservationsAsync([observation], default);
        await cache.RemoveAsync(ObservatoryService.SnapshotKey("population"), default);
        using var client = fixture.Factory.CreateClient();
        var fxCalls = fixture.FakeFxProvider.LatestCalls;
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.GetAsync("/api/v1/observatory/snapshot?indicator=population")));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        using var json = JsonDocument.Parse(await responses[0].Content.ReadAsStringAsync());
        Assert.Equal("population", json.RootElement.GetProperty("indicator").GetProperty("id").GetString());
        Assert.Equal("212000001", json.RootElement.GetProperty("values").GetProperty("BRA").GetProperty("value").GetString());
        Assert.Equal(8, json.RootElement.GetProperty("layers").GetArrayLength());
        Assert.DoesNotContain(json.RootElement.GetProperty("layers").EnumerateArray(), layer => layer.GetProperty("id").GetString() == "population");
        Assert.False(ObservatoryCatalog.Require("population").IsLayer);
        Assert.Equal(fxCalls, fixture.FakeFxProvider.LatestCalls);
    }

    [Fact]
    public async Task FailedGlobalRefresh_PreservesPersistedStaleObservationsAndPropagatesCancellation()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
        var cache = scope.ServiceProvider.GetRequiredService<IFinancialCache>();
        var definition = ObservatoryCatalog.Require("growth");
        var old = new EconomicIndicatorObservation(definition.Code("NZL"), definition.SourceCode, "NZ", definition.NamePt, definition.NameEn,
            "%", DataGranularity.Annual, "UTC", -1.12345678m, new(2024, 12, 31), DateTimeOffset.UtcNow.AddDays(-3), "WorldBank", "CC BY 4.0");
        await store.UpsertEconomicObservationsAsync([old], default);
        // A fresh legacy provider must not suppress the explicit ECB observatory batch.
        await store.UpsertExchangeRatesAsync([new(new(new("USD"), new("EUR")), .9m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "ECB/Frankfurter")], default);
        var failing = new RateLimitedGlobalProvider();
        var referenceFx = new EmptyReferenceFx();
        var service = new ObservatoryIngestionService(store, cache, [failing], referenceFx, scope.ServiceProvider.GetRequiredService<IFinancialTelemetry>(), NullLogger<ObservatoryIngestionService>.Instance);
        Assert.Equal(0, await service.RunCycleAsync(default));
        Assert.True(failing.Calls > 0);
        Assert.Equal(2, referenceFx.Calls);
        var snapshot = await new ObservatoryService(store, cache).GetSnapshotAsync("growth", default);
        Assert.Equal("-1.12345678", snapshot.Values["NZL"].Value);
        Assert.True(snapshot.Values["NZL"].IsStale);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunCycleAsync(new CancellationToken(true)));
    }

    private sealed class RateLimitedGlobalProvider : IGlobalEconomicProvider
    {
        public string ProviderSlug => "world-bank";
        public int Calls { get; private set; }
        public Task<IReadOnlyList<EconomicIndicatorObservation>> FetchGlobalObservationsAsync(ObservatoryIndicator indicator, DateOnly from, DateOnly to, CancellationToken ct)
        {
            Calls++;
            throw new ExternalProviderException("WorldBank", ExternalProviderErrorCode.RateLimited, "Isolated provider failure", 429);
        }
    }
    private sealed class EmptyReferenceFx : IReferenceExchangeRateProvider
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<ExchangeRate>> FetchGlobalReferenceRatesAsync(DateOnly? from, CancellationToken ct) { Calls++; return Task.FromResult<IReadOnlyList<ExchangeRate>>([]); }
    }

    [Fact]
    public async Task MigratedDatabase_StoresRevisionsIdempotentlyAndServesReadOnlySnapshotsAndCountryHistory()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuroraDbContext>();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.True(await db.Currencies.AnyAsync(c => c.Code == "ISK" && c.MinorUnits == 0));
        var store = scope.ServiceProvider.GetRequiredService<IFinancialDataStore>();
        var definition = ObservatoryCatalog.Require("gdp");
        var first = new EconomicIndicatorObservation(definition.Code("BRA"), definition.SourceCode, "BR", definition.NamePt, definition.NameEn,
            "USD", DataGranularity.Annual, "UTC", 2000000000000.12345678m, new(2024, 12, 31), DateTimeOffset.UtcNow, "WorldBank", "CC BY 4.0") { ObservationStatus = "E" };
        await store.UpsertEconomicObservationsAsync([first, first with { ReferenceDate = new(2023, 12, 31) }], default);
        var revised = first with { Value = 2100000000000.12345678m, ObservationStatus = "R" };
        await store.UpsertEconomicObservationsAsync([revised], default);
        Assert.Equal(2, await db.EconomicIndicators.CountAsync(e => e.IndicatorCode == definition.Code("BRA")));
        Assert.DoesNotContain(await store.GetLatestEconomicIndicatorsAsync(default), r => r.IndicatorCode.StartsWith("OBS_", StringComparison.Ordinal));
        Assert.Equal("R", Assert.Single(await store.GetLatestEconomicIndicatorsAsync(definition.Prefix, "BR", default)).ObservationStatus);
        using var client = fixture.Factory.CreateClient();
        var fxCalls = fixture.FakeFxProvider.LatestCalls;
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.GetAsync("/api/v1/observatory/snapshot?indicator=gdp")));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        using var json = JsonDocument.Parse(await responses[0].Content.ReadAsStringAsync());
        Assert.Equal("2100000000000.12345678", json.RootElement.GetProperty("values").GetProperty("BRA").GetProperty("value").GetString());
        using var panel = JsonDocument.Parse(await client.GetStringAsync("/api/v1/observatory/countries/BRA?tab=overview"));
        Assert.Equal(2, panel.RootElement.GetProperty("gdpHistory").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, panel.RootElement.GetProperty("indicators").GetProperty("debt").ValueKind);
        Assert.Equal(fxCalls, fixture.FakeFxProvider.LatestCalls);
        var geo = await client.GetAsync("/api/v1/observatory/geography");
        Assert.Equal(TimeSpan.FromDays(1), geo.Headers.CacheControl?.MaxAge);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/observatory/snapshot?indicator=debt")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/observatory/countries/ZZZ?tab=overview")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/observatory/countries/BRA?tab=arbitrary")).StatusCode);
    }
}
