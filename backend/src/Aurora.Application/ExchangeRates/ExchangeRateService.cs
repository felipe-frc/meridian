using Aurora.Application.Abstractions;
using Aurora.Domain.Assets;
using Aurora.Domain.Common;
using Aurora.Domain.FinancialEngine;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace Aurora.Application.ExchangeRates;

public sealed record LatestRatesSnapshot(
    string Base,
    DateTimeOffset QuoteTimestamp,
    DateTimeOffset IngestedAtUtc,
    string Provider,
    string UpdateFrequency,
    bool IsStale,
    IReadOnlyDictionary<string, decimal> Rates);

public sealed record HistoricalRatePoint(DateOnly ReferenceDate, decimal Rate);

public sealed record HistoricalRatesPage(
    string Base,
    string Quote,
    string Provider,
    string Granularity,
    int Page,
    int PageSize,
    int TotalItems,
    IReadOnlyList<HistoricalRatePoint> Points);

public sealed record BatchConversionInputItem(string From, string To, decimal Amount);

public sealed class ExchangeRateService
{
    public const int MaxHistoryWindowDays = 1826; // 5 years
    public const int MaxHistoryPageSize = 365;
    private const int CoverageBoundaryToleranceDays = 5;
    private static readonly TimeSpan FreshnessWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan MaxFreshQuoteAge = TimeSpan.FromDays(4);
    private static readonly TimeSpan StaleFallbackMaxAge = TimeSpan.FromDays(7);
    private static readonly TimeSpan LatestCacheTtl = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan HistoryCacheTtl = TimeSpan.FromMinutes(30);

    private readonly IFinancialDataStore _store;
    private readonly IFinancialCache _cache;
    private readonly IReadOnlyList<IExchangeRateProvider> _providers;
    private readonly ILogger<ExchangeRateService> _logger;

    public ExchangeRateService(
        IFinancialDataStore store,
        IFinancialCache cache,
        IEnumerable<IExchangeRateProvider> providers,
        ILogger<ExchangeRateService> logger)
    {
        _store = store;
        _cache = cache;
        _providers = providers.OrderBy(p => p.Priority).ToArray();
        _logger = logger;
    }

    public Task<IReadOnlyList<CurrencyMetadata>> GetCurrenciesAsync(CancellationToken cancellationToken) =>
        _cache.GetOrCreateAsync(
            "aurora:v1:currencies:active",
            TimeSpan.FromHours(1),
            ct => _store.GetActiveCurrenciesAsync(ct),
            cancellationToken);

    public async Task<LatestRatesSnapshot> GetLatestRatesAsync(
        string baseCurrencyInput,
        IReadOnlyCollection<string>? requestedSymbols,
        CancellationToken cancellationToken)
    {
        var baseCode = CurrencyCode.Parse(baseCurrencyInput);
        Iso4217Catalog.GetRequired(baseCode);

        var targets = ResolveTargetCurrencies(baseCode, requestedSymbols);
        var sortedKeySuffix = string.Join(",", targets.Select(c => c.Value).OrderBy(v => v, StringComparer.Ordinal));
        var cacheKey = $"aurora:v1:fx:latest:{baseCode.Value}:{sortedKeySuffix}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            LatestCacheTtl,
            ct => LoadOrRefreshLatestSnapshotAsync(baseCode, targets, ct),
            cancellationToken);
    }

    public async Task<HistoricalRatesPage> GetHistoricalRatesAsync(
        string baseCurrencyInput,
        string quoteCurrencyInput,
        DateOnly fromDate,
        DateOnly toDate,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var baseCode = CurrencyCode.Parse(baseCurrencyInput);
        var quoteCode = CurrencyCode.Parse(quoteCurrencyInput);
        Iso4217Catalog.GetRequired(baseCode);
        Iso4217Catalog.GetRequired(quoteCode);

        if (baseCode == quoteCode)
        {
            throw new DomainException("invalid_currency_pair", "Historical series requires distinct base and quote currencies.");
        }

        if (fromDate > toDate)
        {
            throw new DomainException("invalid_date_range", "'from' date must be earlier than or equal to 'to' date.");
        }

        var todayUtc = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        if (toDate > todayUtc)
        {
            toDate = todayUtc;
        }

        var spanDays = toDate.DayNumber - fromDate.DayNumber;
        if (spanDays > MaxHistoryWindowDays)
        {
            throw new DomainException(
                "date_range_too_large",
                $"Historical FX window cannot exceed {MaxHistoryWindowDays} days.");
        }

        if (page < 1 || pageSize < 1 || pageSize > MaxHistoryPageSize)
        {
            throw new DomainException(
                "invalid_pagination",
                $"Page must be >= 1 and pageSize must be between 1 and {MaxHistoryPageSize}.");
        }

        var pair = new CurrencyPair(baseCode, quoteCode);
        var preferredProvider = _providers.FirstOrDefault(p => p.SupportsPair(pair))?.DisplayName;
        var cacheKey = $"aurora:v1:fx:history:{pair.Base.Value}:{pair.Quote.Value}:{fromDate:yyyy-MM-dd}:{toDate:yyyy-MM-dd}:{page}:{pageSize}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            HistoryCacheTtl,
            async ct =>
            {
                var coverage = await _store.GetHistoricalRateCoverageAsync(pair, fromDate, toDate, preferredProvider, ct);
                var effectiveEnd = toDate < DateOnly.FromDateTime(DateTime.UtcNow) ? toDate : DateOnly.FromDateTime(DateTime.UtcNow);
                var rangeIsCovered =
                    coverage.Count > 0 &&
                    coverage.MinDate.HasValue &&
                    coverage.MaxDate.HasValue &&
                    coverage.MinDate.Value <= fromDate.AddDays(CoverageBoundaryToleranceDays) &&
                    coverage.MaxDate.Value >= effectiveEnd.AddDays(-CoverageBoundaryToleranceDays);

                if (!rangeIsCovered && _providers.Count > 0)
                {
                    await TryBackfillHistoryFromProvidersAsync(pair, fromDate, toDate, ct);
                }

                var (storedItems, totalCount) = await _store.GetHistoricalRatesPageAsync(
                    pair, fromDate, toDate, page, pageSize, preferredProvider, ct);

                var providerName = storedItems.Count > 0 ? storedItems[0].Provider : preferredProvider ?? "ECB/Frankfurter";
                var points = storedItems
                    .Select(r => new HistoricalRatePoint(DateOnly.FromDateTime(r.ReferenceTimestamp.UtcDateTime), r.Rate))
                    .ToArray();

                return new HistoricalRatesPage(
                    pair.Base.Value,
                    pair.Quote.Value,
                    providerName,
                    "daily",
                    page,
                    pageSize,
                    totalCount,
                    points);
            },
            cancellationToken);
    }

    public async Task<ConversionComputation> ConvertAsync(
        string fromCurrencyInput,
        string toCurrencyInput,
        decimal amount,
        CancellationToken cancellationToken)
    {
        var fromCode = CurrencyCode.Parse(fromCurrencyInput);
        var toCode = CurrencyCode.Parse(toCurrencyInput);
        Iso4217Catalog.GetRequired(fromCode);
        Iso4217Catalog.GetRequired(toCode);

        var sourceMoney = Money.ForConversionInput(amount, fromCode);

        if (fromCode == toCode)
        {
            return FinancialConversionEngine.ConvertIdentity(sourceMoney, DateTimeOffset.UtcNow);
        }

        var rate = await ResolveAuthoritativeRateAsync(new CurrencyPair(fromCode, toCode), cancellationToken);
        if (rate.Pair.Base == fromCode && rate.Pair.Quote == toCode)
        {
            return FinancialConversionEngine.ConvertDirect(sourceMoney, rate);
        }

        if (rate.Pair.Quote == fromCode && rate.Pair.Base == toCode)
        {
            return FinancialConversionEngine.ConvertInverse(sourceMoney, rate);
        }

        // Fallback via EUR pivot from the same provider without premature rounding
        var eur = new CurrencyCode("EUR");
        var snapshot = await GetLatestRatesAsync(eur.Value, [fromCode.Value, toCode.Value], cancellationToken);
        if (snapshot.Rates.TryGetValue(fromCode.Value, out var eurToFrom) &&
            snapshot.Rates.TryGetValue(toCode.Value, out var eurToTo))
        {
            var validity = snapshot.IsStale ? ValidityState.Stale : ValidityState.Valid;
            var leg1 = new ExchangeRate(new CurrencyPair(eur, fromCode), eurToFrom, snapshot.QuoteTimestamp, snapshot.IngestedAtUtc, snapshot.Provider, DataGranularity.Daily, validity);
            var leg2 = new ExchangeRate(new CurrencyPair(eur, toCode), eurToTo, snapshot.QuoteTimestamp, snapshot.IngestedAtUtc, snapshot.Provider, DataGranularity.Daily, validity);
            return FinancialConversionEngine.ConvertCrossViaPivot(sourceMoney, leg1, leg2);
        }

        throw new DomainException("unsupported_currency", $"Exchange rate could not be resolved for {fromCode}/{toCode}.");
    }

    public async Task<IReadOnlyList<ConversionComputation>> ConvertBatchAsync(
        IReadOnlyList<BatchConversionInputItem> items,
        CancellationToken cancellationToken)
    {
        if (items is null || items.Count == 0)
        {
            throw new DomainException("empty_batch", "Batch conversion requires at least one item.");
        }

        if (items.Count > FinancialConversionEngine.MaxBatchSize)
        {
            throw new DomainException(
                "batch_limit_exceeded",
                $"Batch conversion cannot exceed {FinancialConversionEngine.MaxBatchSize} items.");
        }

        var results = new List<ConversionComputation>(items.Count);
        foreach (var item in items)
        {
            var computation = await ConvertAsync(item.From, item.To, item.Amount, cancellationToken);
            results.Add(computation);
        }

        return results;
    }

    private async Task<ExchangeRate> ResolveAuthoritativeRateAsync(
        CurrencyPair pair,
        CancellationToken cancellationToken)
    {
        var snapshot = await GetLatestRatesAsync(pair.Base.Value, [pair.Quote.Value], cancellationToken);
        if (snapshot.Rates.TryGetValue(pair.Quote.Value, out var directRate))
        {
            return new ExchangeRate(
                pair,
                directRate,
                snapshot.QuoteTimestamp,
                snapshot.IngestedAtUtc,
                snapshot.Provider,
                DataGranularity.Daily,
                snapshot.IsStale ? ValidityState.Stale : ValidityState.Valid);
        }

        var inversePair = pair.Inverse();
        var inverseStored = await _store.GetLatestPairRateAsync(inversePair, cancellationToken);
        if (inverseStored is not null && IsWithinStalePolicy(inverseStored))
        {
            var validity = IsFresh(inverseStored) ? ValidityState.Valid : ValidityState.Stale;
            return inverseStored.WithValidity(validity);
        }

        throw new DomainException("unsupported_currency", $"No authorized rate available for pair {pair}.");
    }

    private async Task<LatestRatesSnapshot> LoadOrRefreshLatestSnapshotAsync(
        CurrencyCode baseCode,
        IReadOnlyCollection<CurrencyCode> targets,
        CancellationToken cancellationToken)
    {
        var stored = await _store.GetLatestRatesForBaseAsync(baseCode, targets, cancellationToken);
        var completeFreshProvider = SelectCompleteSingleProviderBasket(stored, targets, requireFresh: true);
        if (completeFreshProvider is not null)
        {
            return BuildSnapshotFromRates(baseCode, completeFreshProvider, isStale: false);
        }

        Exception? lastProviderError = null;
        foreach (var provider in _providers)
        {
            var supportedTargets = targets
                .Where(t => provider.SupportsPair(new CurrencyPair(baseCode, t)))
                .ToArray();

            if (supportedTargets.Length == 0)
            {
                continue;
            }

            try
            {
                var fetched = await provider.FetchLatestRatesAsync(baseCode, supportedTargets, cancellationToken);
                if (fetched.Count > 0)
                {
                    await _store.UpsertExchangeRatesAsync(fetched, cancellationToken);
                    if (fetched.Select(r => r.Pair.Quote).Distinct().Count() == targets.Count)
                    {
                        return BuildSnapshotFromRates(baseCode, fetched, isStale: false);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastProviderError = ex;
                _logger.LogWarning(
                    "Exchange rate provider {Provider} failed; evaluating failover.",
                    provider.ProviderSlug);
            }
        }

        // Re-check durable store for explicit stale-policy fallback (preserving single-provider methodology)
        stored = await _store.GetLatestRatesForBaseAsync(baseCode, targets, cancellationToken);
        var validStored = SelectBestSingleProviderBasket(stored.Where(IsWithinStalePolicy).ToArray());

        if (validStored is { Length: > 0 })
        {
            var anyStale = validStored.Any(r => !IsFresh(r));
            return BuildSnapshotFromRates(baseCode, validStored, isStale: anyStale);
        }

        if (lastProviderError is ExternalProviderException providerEx)
        {
            throw providerEx;
        }

        throw new ExternalProviderException(
            "aurora-fx",
            ExternalProviderErrorCode.UpstreamUnavailable,
            $"No fresh or valid fallback exchange rates available for base currency {baseCode.Value}.");
    }

    private async Task TryBackfillHistoryFromProvidersAsync(
        CurrencyPair pair,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        foreach (var provider in _providers.Where(p => p.SupportsPair(pair)))
        {
            try
            {
                var history = await provider.FetchHistoricalRatesAsync(pair, fromDate, toDate, cancellationToken);
                if (history.Count > 0)
                {
                    await _store.UpsertExchangeRatesAsync(history, cancellationToken);
                    return;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                _logger.LogWarning(
                    "Historical backfill from provider {Provider} failed.",
                    provider.ProviderSlug);
            }
        }
    }

    private static IReadOnlyCollection<CurrencyCode> ResolveTargetCurrencies(
        CurrencyCode baseCode,
        IReadOnlyCollection<string>? requestedSymbols)
    {
        if (requestedSymbols is { Count: > 0 })
        {
            if (requestedSymbols.Count > 30)
            {
                throw new DomainException("too_many_symbols", "A maximum of 30 target currency symbols can be queried at once.");
            }

            var parsed = new List<CurrencyCode>(requestedSymbols.Count);
            foreach (var raw in requestedSymbols)
            {
                var code = CurrencyCode.Parse(raw);
                Iso4217Catalog.GetRequired(code);
                if (code != baseCode && !parsed.Contains(code))
                {
                    parsed.Add(code);
                }
            }

            if (parsed.Count > 0)
            {
                return parsed;
            }
        }

        return Iso4217Catalog.Featured
            .Select(c => c.Code)
            .Where(c => c != baseCode)
            .ToArray();
    }

    private ExchangeRate[]? SelectCompleteSingleProviderBasket(
        IReadOnlyCollection<ExchangeRate> rates,
        IReadOnlyCollection<CurrencyCode> targets,
        bool requireFresh)
    {
        var candidates = rates
            .Where(r => !requireFresh || IsFresh(r))
            .GroupBy(r => r.Provider, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Provider = g.Key,
                Items = g.GroupBy(x => x.Pair.Quote).Select(q => q.OrderByDescending(x => x.ReferenceTimestamp).First()).ToArray(),
                Priority = GetProviderPriority(g.Key),
            })
            .Where(x => x.Items.Length == targets.Count)
            .OrderBy(x => x.Priority)
            .ThenByDescending(x => x.Items.Max(i => i.ReferenceTimestamp))
            .FirstOrDefault();

        return candidates?.Items;
    }

    private ExchangeRate[]? SelectBestSingleProviderBasket(IReadOnlyCollection<ExchangeRate> rates)
    {
        if (rates.Count == 0)
        {
            return null;
        }

        return rates
            .GroupBy(r => r.Provider, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Items = g.GroupBy(x => x.Pair.Quote).Select(q => q.OrderByDescending(x => x.ReferenceTimestamp).First()).ToArray(),
                Priority = GetProviderPriority(g.Key),
            })
            .OrderByDescending(x => x.Items.Length)
            .ThenBy(x => x.Priority)
            .First()
            .Items;
    }

    private int GetProviderPriority(string providerDisplayName) =>
        _providers.FirstOrDefault(p => string.Equals(p.DisplayName, providerDisplayName, StringComparison.OrdinalIgnoreCase))?.Priority
        ?? int.MaxValue;

    private static bool IsFresh(ExchangeRate rate)
    {
        var now = DateTimeOffset.UtcNow;
        return (now - rate.IngestedAtUtc) <= FreshnessWindow &&
               (now - rate.ReferenceTimestamp) <= MaxFreshQuoteAge;
    }

    private static bool IsWithinStalePolicy(ExchangeRate rate) =>
        (DateTimeOffset.UtcNow - rate.ReferenceTimestamp) <= StaleFallbackMaxAge;

    private static LatestRatesSnapshot BuildSnapshotFromRates(
        CurrencyCode baseCode,
        IReadOnlyCollection<ExchangeRate> rates,
        bool isStale)
    {
        var primaryProvider = rates.First().Provider;
        var sameProviderRates = rates
            .Where(r => string.Equals(r.Provider, primaryProvider, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var latestReference = sameProviderRates.Max(r => r.ReferenceTimestamp);
        var latestIngested = sameProviderRates.Max(r => r.IngestedAtUtc);
        var dictionary = sameProviderRates
            .OrderBy(r => r.Pair.Quote.Value, StringComparer.Ordinal)
            .ToDictionary(r => r.Pair.Quote.Value, r => r.Rate, StringComparer.Ordinal);

        return new LatestRatesSnapshot(
            baseCode.Value,
            latestReference,
            latestIngested,
            primaryProvider,
            "daily",
            isStale || sameProviderRates.Any(r => r.IsStale),
            dictionary);
    }
}
