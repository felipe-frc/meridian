using Aurora.Application.Abstractions;
using Aurora.Domain.Common;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;

namespace Aurora.Application.Markets;

public sealed record MarketCategoryResult(
    string Category,
    bool IsAvailable,
    string? UnavailabilityReason,
    ProviderGovernanceInfo? Provider,
    IReadOnlyList<MarketAssetSnapshot> Items);

public sealed record MarketAssetDetailResult(
    string CanonicalId,
    bool IsAvailable,
    string? UnavailabilityReason,
    ProviderGovernanceInfo? Provider,
    MarketAssetSnapshot? Quote,
    IReadOnlyList<MarketOhlcBar> History);

public sealed class MarketDataService
{
    private static readonly TimeSpan QuotesCacheTtl = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan HistoryCacheTtl = TimeSpan.FromHours(6);
    private readonly IPlatformDataStore _platformStore;
    private readonly IFinancialDataStore _financialStore;
    private readonly IFinancialCache _cache;
    private readonly IReadOnlyList<IMarketAssetProvider> _marketProviders;
    private readonly IReadOnlyList<ICommodityProvider> _commodityProviders;
    private readonly IReadOnlyList<IEconomicIndicatorProvider> _economicProviders;
    private readonly IProviderGovernanceRegistry _registry;

    public MarketDataService(
        IPlatformDataStore platformStore,
        IFinancialDataStore financialStore,
        IFinancialCache cache,
        IEnumerable<IMarketAssetProvider> marketProviders,
        IEnumerable<ICommodityProvider> commodityProviders,
        IEnumerable<IEconomicIndicatorProvider> economicProviders,
        IProviderGovernanceRegistry registry)
    {
        _platformStore = platformStore;
        _financialStore = financialStore;
        _cache = cache;
        _marketProviders = marketProviders.ToArray();
        _commodityProviders = commodityProviders.ToArray();
        _economicProviders = economicProviders.ToArray();
        _registry = registry;
    }

    public IReadOnlyList<ProviderGovernanceInfo> GetProviderGovernance() => _registry.GetAllProviders();

    public async Task<MarketCategoryResult> GetCategoryQuotesAsync(
        string category,
        CancellationToken cancellationToken)
    {
        var normalized = NormalizeCategory(category);
        var matchingProviders = _marketProviders
            .Where(p => string.Equals(p.MarketCategory, normalized, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var enabledProvider = matchingProviders.FirstOrDefault(p => p.IsEnabled && p.GovernanceInfo.AllowsPublicDisplay && p.GovernanceInfo.AllowsRedistribution);
        if (enabledProvider is null)
        {
            var representative = matchingProviders.FirstOrDefault()?.GovernanceInfo;
            var reason = representative?.UnavailabilityReason
                ?? $"No authorized market data provider is currently configured for category '{normalized}'.";
            return new MarketCategoryResult(normalized, false, reason, representative, []);
        }

        var items = await _cache.GetOrCreateAsync(
            $"markets:v3:{normalized}:{enabledProvider.ProviderSlug}:latest",
            QuotesCacheTtl,
            async ct =>
            {
                try
                {
                    var live = await enabledProvider.FetchQuotesAsync(null, ct);
                    if (live.Count > 0)
                    {
                        // Strictly enforce provider licensing: only persist to durable PostgreSQL
                        // when redistribution/storage is explicitly permitted.
                        if (enabledProvider.GovernanceInfo.AllowsRedistribution)
                        {
                            await _platformStore.UpsertMarketSnapshotsAsync(live, ct);
                        }

                        return live;
                    }
                }
                catch (ExternalProviderException)
                {
                    // Fallback to persisted snapshots only when storage is licensed
                }

                if (!enabledProvider.GovernanceInfo.AllowsRedistribution)
                {
                    return [];
                }

                var persisted = await _platformStore.GetMarketSnapshotsAsync(normalized, ct);
                // Never attribute legacy/other-provider snapshots to the active provider.
                return persisted
                    .Where(s => IsSnapshotFromProvider(s, enabledProvider))
                    .ToArray();
            },
            cancellationToken);

        return new MarketCategoryResult(
            normalized,
            items.Count > 0,
            items.Count > 0 ? null : "Provider is enabled but returned no quotes for this window.",
            enabledProvider.GovernanceInfo,
            items);
    }

    public async Task<MarketAssetDetailResult> GetAssetDetailAsync(
        string category,
        string symbol,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol) || symbol.Length > 24)
        {
            throw new DomainException("invalid_symbol", "Asset symbol must be between 1 and 24 characters.");
        }

        var normalized = NormalizeCategory(category);
        var normalizedSymbol = symbol.Trim().ToUpperInvariant();

        var matchingProviders = _marketProviders
            .Where(p => string.Equals(p.MarketCategory, normalized, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var enabledProvider = matchingProviders.FirstOrDefault(p => p.IsEnabled && p.GovernanceInfo.AllowsPublicDisplay && p.GovernanceInfo.AllowsRedistribution);
        if (enabledProvider is null)
        {
            var representative = matchingProviders.FirstOrDefault()?.GovernanceInfo;
            return new MarketAssetDetailResult(
                $"{normalized.ToUpperInvariant()}:{normalizedSymbol}",
                false,
                representative?.UnavailabilityReason ?? "Provider not configured or restricted by license terms.",
                representative,
                null,
                []);
        }

        // Reuse cached category quotes first to avoid redundant upstream requests on asset selection.
        var categoryQuotes = await GetCategoryQuotesAsync(normalized, cancellationToken);
        var quote = categoryQuotes.Items.FirstOrDefault(
            q => string.Equals(q.AssetId.Symbol, normalizedSymbol, StringComparison.OrdinalIgnoreCase));

        if (quote is null)
        {
            try
            {
                var fetched = await enabledProvider.FetchQuotesAsync([normalizedSymbol], cancellationToken);
                quote = fetched.Count > 0 ? fetched[0] : null;
            }
            catch (ExternalProviderException)
            {
                // Keep quote null and return graceful unavailability if upstream is transiently unreachable.
            }
        }

        IReadOnlyList<MarketOhlcBar> history = [];
        try
        {
            history = await _cache.GetOrCreateAsync(
                $"markets:v3:{normalized}:{enabledProvider.ProviderSlug}:history:{normalizedSymbol}:{fromDate:yyyyMMdd}:{toDate:yyyyMMdd}",
                HistoryCacheTtl,
                ct => enabledProvider.FetchHistoryAsync(normalizedSymbol, fromDate, toDate, ct),
                cancellationToken);
        }
        catch (ExternalProviderException)
        {
            // Preserve quote response even if historical series call is transiently unavailable.
        }

        return new MarketAssetDetailResult(
            quote?.AssetId.Canonical ?? $"CRYPTO:GLOBAL:{normalizedSymbol}",
            quote is not null || history.Count > 0,
            quote is null && history.Count == 0
                ? $"Asset '{normalizedSymbol}' was not returned by {enabledProvider.GovernanceInfo.DisplayName}."
                : null,
            enabledProvider.GovernanceInfo,
            quote,
            history);
    }

    private static bool IsSnapshotFromProvider(MarketAssetSnapshot snapshot, IMarketAssetProvider provider) =>
        snapshot.Provider.Equals(provider.ProviderSlug, StringComparison.OrdinalIgnoreCase) ||
        snapshot.Provider.Equals(provider.GovernanceInfo.DisplayName, StringComparison.OrdinalIgnoreCase) ||
        (provider.ProviderSlug.Equals("coinmetrics", StringComparison.OrdinalIgnoreCase) &&
         snapshot.Provider.Contains("Coin Metrics", StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<SearchableAssetItem>> SearchAssetsAsync(
        string? query,
        string? assetClass,
        int limit,
        CancellationToken cancellationToken)
    {
        var clampedLimit = Math.Clamp(limit, 1, 50);
        var q = (query ?? string.Empty).Trim();
        var classFilter = string.IsNullOrWhiteSpace(assetClass) ? null : assetClass.Trim().ToUpperInvariant();

        var results = new List<SearchableAssetItem>();

        // 1. Currencies (always active via Frankfurter/PTAX; reuse Redis cache)
        if (classFilter is null or "FX" or "FIATCURRENCY")
        {
            var currencies = await _cache.GetOrCreateAsync(
                "aurora:v1:currencies:active",
                TimeSpan.FromHours(1),
                ct => _financialStore.GetActiveCurrenciesAsync(ct),
                cancellationToken);
            foreach (var c in currencies)
            {
                if (Matches(q, c.Code.Value, c.NamePtBr, c.NameEnUs, $"FX:GLOBAL:{c.Code.Value}"))
                {
                    results.Add(new SearchableAssetItem(
                        $"FX:GLOBAL:{c.Code.Value}",
                        "FiatCurrency",
                        "GLOBAL",
                        c.Code.Value,
                        c.NamePtBr,
                        c.NameEnUs,
                        c.Code.Value,
                        "ECB/Frankfurter & BCB/PTAX",
                        true));
                }
            }
        }

        // 2. Economic indicators (BCB SGS + World Bank)
        if (classFilter is null or "ECON" or "ECONOMICINDICATOR")
        {
            foreach (var series in _economicProviders.SelectMany(p => p.SupportedSeries))
            {
                var canonical = $"ECON:{series.CountryCode}:{series.IndicatorCode}";
                if (Matches(q, series.IndicatorCode, series.NamePtBr, series.NameEnUs, canonical, series.CountryCode))
                {
                    results.Add(new SearchableAssetItem(
                        canonical,
                        "EconomicIndicator",
                        series.CountryCode,
                        series.IndicatorCode,
                        series.NamePtBr,
                        series.NameEnUs,
                        null,
                        series.Provider,
                        true));
                }
            }
        }

        // 3. Commodities (BCB IC-Br / EIA when enabled)
        if (classFilter is null or "CMDTY" or "COMMODITY")
        {
            foreach (var provider in _commodityProviders)
            {
                foreach (var series in provider.SupportedSeries)
                {
                    if (Matches(q, series.CommodityCode, series.NamePtBr, series.NameEnUs, series.CanonicalId, series.Category))
                    {
                        results.Add(new SearchableAssetItem(
                            series.CanonicalId,
                            "Commodity",
                            series.Category.ToUpperInvariant(),
                            series.CommodityCode,
                            series.NamePtBr,
                            series.NameEnUs,
                            series.Currency,
                            series.Provider,
                            provider.IsEnabled));
                    }
                }
            }
        }

        // 4. Market snapshots (ephemeral Redis cache for CoinGecko Demo + persisted snapshots if licensed)
        if (classFilter is null or "EQ" or "EQUITY" or "IDX" or "MARKETINDEX" or "CRYPTO" or "CRYPTOCURRENCY")
        {
            foreach (var category in new[] { "br-equities", "global-equities", "indices", "crypto" })
            {
                // Gate before consulting cache or persisted data, including stale restricted snapshots.
                var activeProvider = _marketProviders.FirstOrDefault(
                    p => p.MarketCategory == category &&
                         p.IsEnabled &&
                         p.GovernanceInfo.AllowsPublicDisplay &&
                         p.GovernanceInfo.AllowsRedistribution);
                if (activeProvider is null)
                    continue;
                // Reuse the cached category quotes (Redis 60m) to avoid uncached DB scans per search call.
                var categoryResult = await GetCategoryQuotesAsync(category, cancellationToken);
                var snapshots = categoryResult.Items
                    .Where(s => IsSnapshotFromProvider(s, activeProvider))
                    .ToArray();

                foreach (var s in snapshots)
                {
                    if (classFilter is not null &&
                        !s.AssetId.AssetClass.ToString().Equals(classFilter, StringComparison.OrdinalIgnoreCase) &&
                        !s.AssetId.Canonical.StartsWith(classFilter + ":", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (Matches(q, s.AssetId.Symbol, s.Name, s.AssetId.Canonical, s.AssetId.Market))
                    {
                        results.Add(new MarketAssetItemPlaceholder(s).ToSearchable());
                    }
                }
            }
        }

        // Public identifiers are our own navigation metadata; no restricted provider prices/history.
        if (classFilter is null or "CRYPTO" or "CRYPTOCURRENCY")
        {
            foreach (var (symbol, name) in new[] { ("BTC", "Bitcoin"), ("ETH", "Ethereum"), ("SOL", "Solana") })
                if (Matches(q, symbol, name, $"CRYPTO:GLOBAL:{symbol}"))
                    results.Add(new($"CRYPTO:GLOBAL:{symbol}", "Cryptocurrency", "GLOBAL", symbol,
                        name, name, "USDT", "TradingView (display only)", false));
        }

        // 5. Common FX currency pairs when searching "USD/BRL", "EUR/BRL", etc.
        if (classFilter is null or "FX" or "FIATCURRENCY")
        {
            foreach (var (b, qt, pt, en) in new[]
            {
                ("USD", "BRL", "Dólar Americano / Real Brasileiro", "US Dollar / Brazilian Real"),
                ("EUR", "BRL", "Euro / Real Brasileiro", "Euro / Brazilian Real"),
                ("EUR", "USD", "Euro / Dólar Americano", "Euro / US Dollar"),
                ("GBP", "BRL", "Libra Esterlina / Real Brasileiro", "British Pound / Brazilian Real"),
                ("USD", "JPY", "Dólar Americano / Iene Japonês", "US Dollar / Japanese Yen"),
            })
            {
                var pair = $"{b}/{qt}";
                var canonical = $"FX:GLOBAL:{b}_{qt}";
                if (Matches(q, pair, $"{b}{qt}", canonical, pt, en))
                {
                    results.Add(new SearchableAssetItem(
                        canonical,
                        "FiatCurrency",
                        "GLOBAL",
                        pair,
                        pt,
                        en,
                        qt,
                        "ECB/Frankfurter & BCB/PTAX",
                        true));
                }
            }
        }

        return results
            .DistinctBy(r => r.CanonicalId, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(r => r.IsAvailable)
            .ThenBy(r => r.Symbol, StringComparer.OrdinalIgnoreCase)
            .Take(clampedLimit)
            .ToArray();
    }

    private readonly record struct MarketAssetItemPlaceholder(MarketAssetSnapshot Snapshot)
    {
        public SearchableAssetItem ToSearchable() => new(
            Snapshot.AssetId.Canonical,
            Snapshot.AssetId.AssetClass.ToString(),
            Snapshot.AssetId.Market,
            Snapshot.AssetId.Symbol,
            Snapshot.Name,
            Snapshot.Name,
            Snapshot.TradingCurrency,
            Snapshot.Provider,
            true);
    }

    private static readonly System.Globalization.CompareInfo SearchCompare =
        System.Globalization.CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    private static bool Matches(string query, params string[] fields)
    {
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        return fields.Any(f =>
            !string.IsNullOrEmpty(f) &&
            SearchCompare.IndexOf(f, query, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);
    }

    private static string NormalizeCategory(string category)
    {
        var normalized = (category ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            "br-equities" or "global-equities" or "indices" or "crypto" => normalized,
            _ => throw new DomainException("invalid_market_category", "Supported market categories are: br-equities, global-equities, indices, crypto."),
        };
    }
}
