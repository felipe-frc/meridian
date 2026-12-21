using Aurora.Application.Abstractions;
using Aurora.Application.Calculators;
using Aurora.Application.Calendar;
using Aurora.Application.Commodities;
using Aurora.Application.EconomicIndicators;
using Aurora.Application.ExchangeRates;
using Aurora.Application.Markets;
using Aurora.Application.Observatory;
using Aurora.Domain.Assets;
using Aurora.Domain.Common;
using Aurora.Domain.FinancialCalculators;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Aurora.UnitTests;

public sealed class ApplicationServicesTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task ExchangeRateService_ServesLatestCrossConvertBatchAndHistory()
    {
        var store = new FakeFinancialStore();
        store.Rates.Add(new ExchangeRate(new(new("USD"), new("BRL")), 5.50m, Now, Now, "ECB/Frankfurter", DataGranularity.Daily, ValidityState.Valid));
        store.Rates.Add(new ExchangeRate(new(new("USD"), new("EUR")), 0.90m, Now, Now, "ECB/Frankfurter", DataGranularity.Daily, ValidityState.Valid));
        store.Rates.Add(new ExchangeRate(new(new("USD"), new("BRL")), 5.40m, Now.AddDays(-1), Now, "ECB/Frankfurter", DataGranularity.Daily, ValidityState.Valid));

        var service = new ExchangeRateService(store, new PassThroughCache(), [], NullLogger<ExchangeRateService>.Instance);

        var currencies = await service.GetCurrenciesAsync(CancellationToken.None);
        Assert.NotEmpty(currencies);

        var latest = await service.GetLatestRatesAsync("USD", ["BRL", "EUR"], CancellationToken.None);
        Assert.Equal("USD", latest.Base);
        Assert.Equal(5.50m, latest.Rates["BRL"]);
        Assert.Equal(0.90m, latest.Rates["EUR"]);

        var conversion = await service.ConvertAsync("USD", "BRL", 100m, CancellationToken.None);
        Assert.Equal(550.00m, conversion.Target.Amount);

        var batch = await service.ConvertBatchAsync([new("USD", "BRL", 10m), new("USD", "EUR", 100m)], CancellationToken.None);
        Assert.Equal(2, batch.Count);
        Assert.Equal(55.00m, batch[0].Target.Amount);

        var history = await service.GetHistoricalRatesAsync(
            "USD", "BRL",
            DateOnly.FromDateTime(Now.AddDays(-5).UtcDateTime),
            DateOnly.FromDateTime(Now.UtcDateTime),
            1, 30, CancellationToken.None);
        Assert.Equal(2, history.TotalItems);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetHistoricalRatesAsync("USD", "USD", new(2026, 1, 1), new(2026, 1, 10), 1, 30, CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetHistoricalRatesAsync("USD", "BRL", new(2026, 2, 1), new(2026, 1, 1), 1, 30, CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetHistoricalRatesAsync("USD", "BRL", new(2020, 1, 1), new(2026, 12, 1), 1, 30, CancellationToken.None));
    }

    [Fact]
    public async Task EconomicIndicatorService_ValidatesRangeAndReturnsPersistedHistory()
    {
        var store = new FakeFinancialStore();
        store.Indicators.Add(new EconomicIndicatorObservation(
            "BR_IPCA_MONTHLY", "433", "BR", "IPCA Mensal", "Monthly IPCA", "%", DataGranularity.Monthly,
            "America/Sao_Paulo", 0.45m, new(2026, 10, 1), Now, "BCB/SGS", "BCB"));
        store.Indicators.Add(new EconomicIndicatorObservation(
            "BR_IPCA_MONTHLY", "433", "BR", "IPCA Mensal", "Monthly IPCA", "%", DataGranularity.Monthly,
            "America/Sao_Paulo", 0.55m, new(2026, 11, 1), Now, "BCB/SGS", "BCB"));

        var econProvider = new FakeEconomicProvider("BR_IPCA_MONTHLY");
        var service = new EconomicIndicatorService(store, new PassThroughCache(), [econProvider], NullLogger<EconomicIndicatorService>.Instance);

        var latest = await service.GetLatestIndicatorsAsync(CancellationToken.None);
        Assert.NotEmpty(latest);

        var history = await service.GetIndicatorHistoryAsync("BR_IPCA_MONTHLY", new(2026, 10, 1), new(2026, 11, 30), 1, 60, CancellationToken.None);
        Assert.Equal(2, history.TotalItems);
        Assert.Equal("BCB/SGS", history.Provider);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetIndicatorHistoryAsync(" ", new(2026, 1, 1), new(2026, 2, 1), 1, 10, CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetIndicatorHistoryAsync("BR_IPCA_MONTHLY", new(2026, 3, 1), new(2026, 1, 1), 1, 10, CancellationToken.None));
    }

    [Fact]
    public async Task CommodityService_DetectsInternalGapsAndValidatesInputs()
    {
        var platform = new FakePlatformStore();
        platform.Commodities.Add(new CommodityObservation(
            "EIA_BRENT_SPOT", "CMDTY:EU:BRENT_SPOT", "Brent", "Brent", "Energy", "USD/barril", "USD", "Spot",
            DataGranularity.Monthly, 72.5m, new(2026, 1, 1), Now, "EIA Open Data v2", "EIA"));
        platform.Commodities.Add(new CommodityObservation(
            "EIA_BRENT_SPOT", "CMDTY:EU:BRENT_SPOT", "Brent", "Brent", "Energy", "USD/barril", "USD", "Spot",
            DataGranularity.Monthly, 76.1m, new(2026, 5, 1), Now, "EIA Open Data v2", "EIA"));

        var service = new CommodityService(platform, new PassThroughCache(), []);
        var latest = await service.GetLatestCommoditiesAsync(CancellationToken.None);
        Assert.NotEmpty(latest);

        var page = await service.GetCommodityHistoryAsync("EIA_BRENT_SPOT", new(2026, 1, 1), new(2026, 6, 1), 1, 60, CancellationToken.None);
        Assert.Equal(2, page.TotalItems);
        Assert.True(page.HasInternalGaps);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetCommodityHistoryAsync("UNKNOWN", new(2026, 1, 1), new(2026, 6, 1), 1, 60, CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetCommodityHistoryAsync("EIA_BRENT_SPOT", new(2026, 6, 1), new(2026, 1, 1), 1, 60, CancellationToken.None));
    }

    [Fact]
    public async Task EconomicCalendarService_ValidatesRangeAndReturnsFilteredEvents()
    {
        var platform = new FakePlatformStore();
        platform.Events.Add(new EconomicCalendarEvent(
            "evt-1", "IPCA Release", "BR", "Inflation", Now.AddDays(2), "America/Sao_Paulo",
            null, "0.45%", null, "%", "IBGE", "https://ibge.gov.br", Now));

        var service = new EconomicCalendarService(platform, new PassThroughCache(), []);
        var page = await service.GetEventsAsync(
            DateOnly.FromDateTime(Now.UtcDateTime),
            DateOnly.FromDateTime(Now.AddDays(7).UtcDateTime),
            "BR", "Inflation", 1, 20, CancellationToken.None);

        Assert.Equal(1, page.TotalItems);
        Assert.Equal("IPCA Release", page.Items[0].Title);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.GetEventsAsync(new(2026, 5, 1), new(2026, 1, 1), null, null, 1, 20, CancellationToken.None));
    }

    [Fact]
    public async Task FinancialCalculatorService_ExecutesAllCalculatorsEndToEnd()
    {
        var store = new FakeFinancialStore();
        store.Rates.Add(new ExchangeRate(new(new("USD"), new("BRL")), 5.00m, Now, Now, "ECB/Frankfurter", DataGranularity.Daily, ValidityState.Valid));
        store.Indicators.Add(new EconomicIndicatorObservation(
            "BR_IPCA_MONTHLY", "433", "BR", "IPCA Mensal", "Monthly IPCA", "%", DataGranularity.Monthly,
            "America/Sao_Paulo", 1.0m, new(2026, 1, 1), Now, "BCB/SGS", "BCB"));
        store.Indicators.Add(new EconomicIndicatorObservation(
            "BR_IPCA_MONTHLY", "433", "BR", "IPCA Mensal", "Monthly IPCA", "%", DataGranularity.Monthly,
            "America/Sao_Paulo", 1.0m, new(2026, 2, 1), Now, "BCB/SGS", "BCB"));

        var fx = new ExchangeRateService(store, new PassThroughCache(), [], NullLogger<ExchangeRateService>.Instance);
        var econ = new EconomicIndicatorService(store, new PassThroughCache(), [new FakeEconomicProvider("BR_IPCA_MONTHLY")], NullLogger<EconomicIndicatorService>.Instance);
        var service = new FinancialCalculatorService(econ, fx);

        var compound = service.CalculateCompoundInterest(1000m, 100m, "BRL", 12m, RatePeriodicity.Annual, 12);
        Assert.True(compound.FinalBalance.Amount > 2200m);

        var fi = service.SimulateFixedIncome(new(
            "CDB 100%", FixedIncomeType.Prefixed, new(1000m, new("BRL")), new(0m, new("BRL")),
            12, 12m, 10.5m, 4.5m, FixedIncomeTaxRegime.BrazilRegressiveIr, null, 0m,
            new(2026, 1, 1), new(2027, 1, 1), ContributionTiming.EndOfPeriod, null, FixedIncomeInstrument.Cdb, true));
        Assert.True(fi.NetFinalBalance.Amount > 1000m);

        var cmp = service.CompareInvestments([
            new("CDB", FixedIncomeType.Prefixed, new(1000m, new("BRL")), new(0m, new("BRL")), 12, 12m, 10m, 4m, FixedIncomeTaxRegime.BrazilRegressiveIr, null, 0m, new(2026, 1, 1), new(2027, 1, 1)),
            new("LCI", FixedIncomeType.Prefixed, new(1000m, new("BRL")), new(0m, new("BRL")), 12, 12m, 10m, 4m, FixedIncomeTaxRegime.Exempt, null, 0m, new(2026, 1, 1), new(2027, 1, 1)),
        ]);
        Assert.Equal("LCI", cmp.BestNetScenarioLabel);

        var realRet = service.CalculateRealReturn(12m, 4m);
        Assert.True(realRet.RealReturnPercent > 7.6m);

        var ipca = await service.CalculateIpcaInflationCorrectionAsync(1000m, "BRL", new(2026, 1, 1), new(2026, 2, 1), CancellationToken.None);
        Assert.Equal(1020.10m, ipca.CorrectedAmount.Amount);

        var intl = await service.CalculateInternationalPurchaseAsync(100m, "USD", "BRL", null, 2m, 0m, 0m, 4.38m, CancellationToken.None);
        Assert.True(intl.TotalCost.Amount > 500m);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.CalculateIpcaInflationCorrectionAsync(100m, "BRL", new(2026, 5, 1), new(2026, 1, 1), CancellationToken.None));
    }

    [Fact]
    public async Task MarketDataService_ReturnsGovernanceAndRespectsRestrictedCategory()
    {
        var platform = new FakePlatformStore();
        var financial = new FakeFinancialStore();
        var registry = new FakeRegistry();
        var service = new MarketDataService(platform, financial, new PassThroughCache(), [], [], [], registry);

        Assert.Single(service.GetProviderGovernance());
        var restricted = await service.GetCategoryQuotesAsync("indices", CancellationToken.None);
        Assert.False(restricted.IsAvailable);
        Assert.Empty(restricted.Items);

        var search = await service.SearchAssetsAsync("USD", "FiatCurrency", 10, CancellationToken.None);
        Assert.NotNull(search);
    }

    [Fact]
    public void ObservatoryCatalog_ResolvesCaseInsensitiveAndRejectsInvalid()
    {
        Assert.Equal("gdp", ObservatoryCatalog.Require("gdp").Id);
        Assert.Equal("BRA", ObservatoryCatalog.RequireCountry("bra").Iso3);
        Assert.Throws<DomainException>(() => ObservatoryCatalog.Require("does_not_exist"));
        Assert.Throws<DomainException>(() => ObservatoryCatalog.RequireCountry("ZZZ"));
    }

    [Fact]
    public void DomainFormattingAndValueObjects_ValidateEdgeCases()
    {
        Assert.Throws<DomainException>(() => CurrencyCode.Parse(""));
        Assert.Throws<DomainException>(() => CurrencyCode.Parse("US1"));
        Assert.Equal(2, Iso4217Catalog.GetMinorUnits(new("BRL")));
        Assert.Equal(0, Iso4217Catalog.GetMinorUnits(new("JPY")));
        Assert.Equal("BRL", new Money(12.34m, new("BRL")).Currency.Value);
        Assert.Equal(12.34m, new Money(12.34m, new("BRL")).Amount);
    }

    private sealed class FakeEconomicProvider(string code) : IEconomicIndicatorProvider
    {
        public string ProviderSlug => "bcb-sgs";
        public IReadOnlyCollection<EconomicSeriesDescriptor> SupportedSeries { get; } =
        [
            new(code, "433", "BR", "IPCA Mensal", "Monthly IPCA", "%", DataGranularity.Monthly, "America/Sao_Paulo", "BCB/SGS", "BCB")
        ];
        public Task<IReadOnlyList<EconomicIndicatorObservation>> FetchObservationsAsync(string indicatorCode, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<EconomicIndicatorObservation>>([]);
    }

    private sealed class PassThroughCache : IFinancialCache
    {
        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken cancellationToken) where T : class =>
            factory(cancellationToken);
        public Task RemoveAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeRegistry : IProviderGovernanceRegistry
    {
        public IReadOnlyList<ProviderGovernanceInfo> GetAllProviders() =>
        [
            new("market-indices-licensed", "Indices", "indices", ProviderOperationalState.LicenseRestricted, false, false, false, "Restricted", "TV", "https://tradingview.com", "Widget only", "License restricted")
        ];
    }

    private sealed class FakeFinancialStore : IFinancialDataStore
    {
        public List<ExchangeRate> Rates { get; } = [];
        public List<EconomicIndicatorObservation> Indicators { get; } = [];

        public Task<IReadOnlyList<CurrencyMetadata>> GetActiveCurrenciesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CurrencyMetadata>>(Iso4217Catalog.Featured.ToArray());
        public Task<IReadOnlyList<ExchangeRate>> GetLatestRatesForBaseAsync(CurrencyCode b, IReadOnlyCollection<CurrencyCode>? q, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ExchangeRate>>(Rates.Where(r => r.Pair.Base == b && (q == null || q.Contains(r.Pair.Quote))).ToArray());
        public Task<ExchangeRate?> GetLatestPairRateAsync(CurrencyPair pair, CancellationToken ct) =>
            Task.FromResult(Rates.FirstOrDefault(r => r.Pair == pair));
        public Task<(IReadOnlyList<ExchangeRate> Items, int TotalCount)> GetHistoricalRatesPageAsync(CurrencyPair pair, DateOnly from, DateOnly to, int page, int pageSize, string? pref, CancellationToken ct)
        {
            var items = Rates.Where(r => r.Pair == pair).ToArray();
            return Task.FromResult<(IReadOnlyList<ExchangeRate>, int)>((items, items.Length));
        }
        public Task<(DateOnly? MinDate, DateOnly? MaxDate, int Count)> GetHistoricalRateCoverageAsync(CurrencyPair pair, DateOnly from, DateOnly to, string? pref, CancellationToken ct)
        {
            var items = Rates.Where(r => r.Pair == pair).ToArray();
            return Task.FromResult<(DateOnly?, DateOnly?, int)>(items.Length == 0 ? (null, null, 0) : (DateOnly.FromDateTime(items.Min(r => r.ReferenceTimestamp.UtcDateTime)), DateOnly.FromDateTime(items.Max(r => r.ReferenceTimestamp.UtcDateTime)), items.Length));
        }
        public Task<int> UpsertExchangeRatesAsync(IReadOnlyCollection<ExchangeRate> rates, CancellationToken ct) { Rates.AddRange(rates); return Task.FromResult(rates.Count); }
        public Task<IReadOnlyList<EconomicIndicatorObservation>> GetLatestEconomicIndicatorsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<EconomicIndicatorObservation>>(Indicators.GroupBy(i => i.IndicatorCode).Select(g => g.OrderByDescending(x => x.ReferenceDate).First()).ToArray());
        public Task<(IReadOnlyList<EconomicIndicatorObservation> Items, int TotalCount)> GetEconomicHistoryPageAsync(string code, DateOnly from, DateOnly to, int page, int pageSize, CancellationToken ct)
        {
            var items = Indicators.Where(i => i.IndicatorCode == code && i.ReferenceDate >= from && i.ReferenceDate <= to).OrderBy(i => i.ReferenceDate).ToArray();
            return Task.FromResult<(IReadOnlyList<EconomicIndicatorObservation>, int)>((items, items.Length));
        }
        public Task<(DateOnly? MinDate, DateOnly? MaxDate, int Count)> GetEconomicHistoryCoverageAsync(string code, DateOnly from, DateOnly to, CancellationToken ct)
        {
            var items = Indicators.Where(i => i.IndicatorCode == code && i.ReferenceDate >= from && i.ReferenceDate <= to).ToArray();
            return Task.FromResult<(DateOnly?, DateOnly?, int)>(items.Length == 0 ? (null, null, 0) : (items.Min(i => i.ReferenceDate), items.Max(i => i.ReferenceDate), items.Length));
        }
        public Task<int> UpsertEconomicObservationsAsync(IReadOnlyCollection<EconomicIndicatorObservation> obs, CancellationToken ct) { Indicators.AddRange(obs); return Task.FromResult(obs.Count); }
        public Task<bool> TryExecuteWithIngestionLeaseAsync(string jobKey, string slug, Func<CancellationToken, Task<int>> work, CancellationToken ct) => work(ct).ContinueWith(_ => true, ct);
    }

    private sealed class FakePlatformStore : IPlatformDataStore
    {
        public List<CommodityObservation> Commodities { get; } = [];
        public List<EconomicCalendarEvent> Events { get; } = [];
        public List<MarketAssetSnapshot> Snapshots { get; } = [];

        public Task<IReadOnlyList<CommodityObservation>> GetLatestCommoditiesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CommodityObservation>>(Commodities);
        public Task<(IReadOnlyList<CommodityObservation> Items, int TotalCount)> GetCommodityHistoryPageAsync(string code, DateOnly from, DateOnly to, int page, int pageSize, CancellationToken ct)
        {
            var items = Commodities.Where(c => c.CommodityCode == code && c.ReferenceDate >= from && c.ReferenceDate <= to).OrderBy(c => c.ReferenceDate).ToArray();
            return Task.FromResult<(IReadOnlyList<CommodityObservation>, int)>((items, items.Length));
        }
        public Task<(DateOnly? MinDate, DateOnly? MaxDate, int Count)> GetCommodityHistoryCoverageAsync(string code, DateOnly from, DateOnly to, CancellationToken ct)
        {
            var items = Commodities.Where(c => c.CommodityCode == code && c.ReferenceDate >= from && c.ReferenceDate <= to).ToArray();
            return Task.FromResult<(DateOnly?, DateOnly?, int)>(items.Length == 0 ? (null, null, 0) : (items.Min(c => c.ReferenceDate), items.Max(c => c.ReferenceDate), items.Length));
        }
        public Task<int> UpsertCommodityObservationsAsync(IReadOnlyCollection<CommodityObservation> obs, CancellationToken ct) { Commodities.AddRange(obs); return Task.FromResult(obs.Count); }
        public Task<(IReadOnlyList<EconomicCalendarEvent> Items, int TotalCount)> GetCalendarEventsPageAsync(DateOnly from, DateOnly to, string? country, string? category, int page, int pageSize, CancellationToken ct, string? source = null, string? scope = null)
        {
            var items = Events.Where(e => (country == null || e.CountryCode == country) && (category == null || e.Category == category)).ToArray();
            return Task.FromResult<(IReadOnlyList<EconomicCalendarEvent>, int)>((items, items.Length));
        }
        public Task<int> UpsertCalendarEventsAsync(IReadOnlyCollection<EconomicCalendarEvent> events, CancellationToken ct) { Events.AddRange(events); return Task.FromResult(events.Count); }
        public Task<IReadOnlyList<MarketAssetSnapshot>> GetMarketSnapshotsAsync(string category, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MarketAssetSnapshot>>(Snapshots.Where(s => s.Category == category).ToArray());
        public Task<int> UpsertMarketSnapshotsAsync(IReadOnlyCollection<MarketAssetSnapshot> snapshots, CancellationToken ct) { Snapshots.AddRange(snapshots); return Task.FromResult(snapshots.Count); }
    }
}
