using Aurora.Application.Abstractions;
using Aurora.Domain.Assets;
using Aurora.Domain.MarketData;
using Microsoft.EntityFrameworkCore;

namespace Aurora.Infrastructure.Persistence;

public sealed class EfPlatformDataStore : IPlatformDataStore
{
    private readonly AuroraDbContext _db;

    public EfPlatformDataStore(AuroraDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<CommodityObservation>> GetLatestCommoditiesAsync(CancellationToken cancellationToken)
    {
        var all = await _db.CommodityObservations
            .AsNoTracking()
            .OrderByDescending(x => x.ReferenceDate)
            .ThenByDescending(x => x.IngestedAtUtc)
            .ToListAsync(cancellationToken);

        return all
            .GroupBy(x => x.CommodityCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => MapCommodity(g.First()))
            .OrderBy(x => x.CommodityCode, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<(IReadOnlyList<CommodityObservation> Items, int TotalCount)> GetCommodityHistoryPageAsync(
        string commodityCode,
        DateOnly fromDate,
        DateOnly toDate,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = _db.CommodityObservations
            .AsNoTracking()
            .Where(x => x.CommodityCode == commodityCode &&
                        x.ReferenceDate >= fromDate &&
                        x.ReferenceDate <= toDate);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.ReferenceDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items.Select(MapCommodity).ToArray(), total);
    }

    public async Task<(DateOnly? MinDate, DateOnly? MaxDate, int Count)> GetCommodityHistoryCoverageAsync(
        string commodityCode,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var query = _db.CommodityObservations
            .AsNoTracking()
            .Where(x => x.CommodityCode == commodityCode &&
                        x.ReferenceDate >= fromDate &&
                        x.ReferenceDate <= toDate);

        var count = await query.CountAsync(cancellationToken);
        if (count == 0)
        {
            return (null, null, 0);
        }

        var minDate = await query.MinAsync(x => x.ReferenceDate, cancellationToken);
        var maxDate = await query.MaxAsync(x => x.ReferenceDate, cancellationToken);
        return (minDate, maxDate, count);
    }

    public async Task<int> UpsertCommodityObservationsAsync(
        IReadOnlyCollection<CommodityObservation> observations,
        CancellationToken cancellationToken)
    {
        if (observations.Count == 0)
        {
            return 0;
        }

        var deduped = observations
            .GroupBy(o => (o.CommodityCode, o.ReferenceDate, o.Provider))
            .Select(g => g.OrderByDescending(x => x.IngestedAtUtc).First())
            .ToArray();

        var codes = deduped.Select(o => o.CommodityCode).Distinct().ToArray();
        var minDate = deduped.Min(o => o.ReferenceDate);
        var maxDate = deduped.Max(o => o.ReferenceDate);

        var existing = await _db.CommodityObservations
            .Where(e => codes.Contains(e.CommodityCode) &&
                        e.ReferenceDate >= minDate &&
                        e.ReferenceDate <= maxDate)
            .ToListAsync(cancellationToken);

        var lookup = existing.ToDictionary(e => (e.CommodityCode, e.ReferenceDate, e.Provider));
        var count = 0;

        foreach (var obs in deduped)
        {
            var key = (obs.CommodityCode, obs.ReferenceDate, obs.Provider);
            if (lookup.TryGetValue(key, out var entity))
            {
                entity.Value = obs.Value;
                entity.NamePtBr = obs.NamePtBr;
                entity.NameEnUs = obs.NameEnUs;
                entity.Category = obs.Category;
                entity.Currency = obs.Currency;
                entity.Unit = obs.Unit;
                entity.PriceType = obs.PriceType;
                entity.Frequency = obs.Frequency.ToString();
                entity.IngestedAtUtc = obs.IngestedAtUtc;
                entity.Attribution = obs.Attribution;
            }
            else
            {
                _db.CommodityObservations.Add(new CommodityObservationEntity
                {
                    CommodityCode = obs.CommodityCode,
                    CanonicalId = obs.CanonicalId,
                    NamePtBr = obs.NamePtBr,
                    NameEnUs = obs.NameEnUs,
                    Category = obs.Category,
                    Unit = obs.Unit,
                    Currency = obs.Currency,
                    PriceType = obs.PriceType,
                    Frequency = obs.Frequency.ToString(),
                    Value = obs.Value,
                    ReferenceDate = obs.ReferenceDate,
                    IngestedAtUtc = obs.IngestedAtUtc,
                    Provider = obs.Provider,
                    Attribution = obs.Attribution,
                });
            }

            count++;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }

        return count;
    }

    public async Task<(IReadOnlyList<EconomicCalendarEvent> Items, int TotalCount)> GetCalendarEventsPageAsync(
        DateOnly fromDate,
        DateOnly toDate,
        string? countryCode,
        string? category,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? source = null,
        string? scope = null)
    {
        var fromUtc = new DateTimeOffset(fromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtc = new DateTimeOffset(toDate.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        var query = _db.EconomicCalendarEvents
            .AsNoTracking()
            .Where(e => e.ScheduledAtUtc >= fromUtc && e.ScheduledAtUtc <= toUtc);

        if (!string.IsNullOrWhiteSpace(countryCode))
        {
            query = query.Where(e => e.CountryCode == countryCode);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(e => e.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(source))
        {
            var escaped = source.Trim()
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
            query = query.Where(e => EF.Functions.ILike(e.SourceName, $"%{escaped}%", "\\"));
        }

        if (string.Equals(scope, "upcoming", StringComparison.OrdinalIgnoreCase))
        {
            var nowUtc = DateTimeOffset.UtcNow;
            query = query.Where(e => e.ScheduledAtUtc >= nowUtc);
        }
        else if (string.Equals(scope, "past", StringComparison.OrdinalIgnoreCase))
        {
            var nowUtc = DateTimeOffset.UtcNow;
            query = query.Where(e => e.ScheduledAtUtc < nowUtc);
        }

        var total = await query.CountAsync(cancellationToken);
        var ordered = string.Equals(scope, "past", StringComparison.OrdinalIgnoreCase)
            ? query.OrderByDescending(e => e.ScheduledAtUtc).ThenBy(e => e.Title)
            : query.OrderBy(e => e.ScheduledAtUtc).ThenBy(e => e.Title);

        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items.Select(MapCalendarEvent).ToArray(), total);
    }

    public async Task<int> UpsertCalendarEventsAsync(
        IReadOnlyCollection<EconomicCalendarEvent> events,
        CancellationToken cancellationToken)
    {
        if (events.Count == 0)
        {
            return 0;
        }

        var deduped = events
            .GroupBy(e => e.ExternalEventId, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(x => x.IngestedAtUtc).First())
            .ToArray();

        var ids = deduped.Select(e => e.ExternalEventId).ToArray();
        var existing = await _db.EconomicCalendarEvents
            .Where(e => ids.Contains(e.ExternalEventId))
            .ToDictionaryAsync(e => e.ExternalEventId, StringComparer.Ordinal, cancellationToken);

        var count = 0;
        foreach (var ev in deduped)
        {
            if (existing.TryGetValue(ev.ExternalEventId, out var entity))
            {
                entity.Title = ev.Title;
                entity.Category = ev.Category;
                entity.ScheduledAtUtc = ev.ScheduledAtUtc;
                entity.ActualValue = ev.ActualValue;
                entity.PreviousValue = ev.PreviousValue;
                entity.ForecastValue = ev.ForecastValue;
                entity.Unit = ev.Unit;
                entity.IngestedAtUtc = ev.IngestedAtUtc;
            }
            else
            {
                _db.EconomicCalendarEvents.Add(new EconomicCalendarEventEntity
                {
                    ExternalEventId = ev.ExternalEventId,
                    Title = ev.Title,
                    CountryCode = ev.CountryCode,
                    Category = ev.Category,
                    ScheduledAtUtc = ev.ScheduledAtUtc,
                    TimeZoneId = ev.TimeZoneId,
                    ActualValue = ev.ActualValue,
                    PreviousValue = ev.PreviousValue,
                    ForecastValue = ev.ForecastValue,
                    Unit = ev.Unit,
                    SourceName = ev.SourceName,
                    SourceUrl = ev.SourceUrl,
                    IngestedAtUtc = ev.IngestedAtUtc,
                });
            }

            count++;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }

        return count;
    }

    public async Task<IReadOnlyList<MarketAssetSnapshot>> GetMarketSnapshotsAsync(
        string category,
        CancellationToken cancellationToken)
    {
        var rows = await _db.MarketAssetSnapshots
            .AsNoTracking()
            .Where(x => x.Category == category)
            .OrderByDescending(x => x.MarketCap ?? -1m)
            .ThenByDescending(x => x.Volume ?? -1m)
            .ThenBy(x => x.Symbol)
            .ToListAsync(cancellationToken);

        return rows.Select(MapSnapshot).ToArray();
    }

    public async Task<int> UpsertMarketSnapshotsAsync(
        IReadOnlyCollection<MarketAssetSnapshot> snapshots,
        CancellationToken cancellationToken)
    {
        if (snapshots.Count == 0)
        {
            return 0;
        }

        var deduped = snapshots
            .GroupBy(s => (s.AssetId.Canonical, s.Provider))
            .Select(g => g.OrderByDescending(x => x.IngestedAtUtc).First())
            .ToArray();

        var canonicalIds = deduped.Select(s => s.AssetId.Canonical).Distinct().ToArray();
        var existing = await _db.MarketAssetSnapshots
            .Where(e => canonicalIds.Contains(e.CanonicalId))
            .ToListAsync(cancellationToken);

        var lookup = existing.ToDictionary(e => (e.CanonicalId, e.Provider));
        var count = 0;

        foreach (var snap in deduped)
        {
            var key = (snap.AssetId.Canonical, snap.Provider);
            if (lookup.TryGetValue(key, out var entity))
            {
                entity.Price = snap.Price;
                entity.Change = snap.Change;
                entity.ChangePercent = snap.ChangePercent;
                entity.Volume = snap.Volume;
                entity.MarketCap = snap.MarketCap;
                entity.Open = snap.Open;
                entity.High = snap.High;
                entity.Low = snap.Low;
                entity.Close = snap.Close;
                entity.QuoteTimestamp = snap.QuoteTimestamp;
                entity.IngestedAtUtc = snap.IngestedAtUtc;
                entity.ValidityState = snap.ValidityState.ToString();
            }
            else
            {
                _db.MarketAssetSnapshots.Add(new MarketAssetSnapshotEntity
                {
                    CanonicalId = snap.AssetId.Canonical,
                    AssetClass = snap.AssetId.AssetClass.ToString(),
                    Market = snap.AssetId.Market,
                    Symbol = snap.AssetId.Symbol,
                    Name = snap.Name,
                    Category = snap.Category,
                    TradingCurrency = snap.TradingCurrency,
                    Price = snap.Price,
                    Change = snap.Change,
                    ChangePercent = snap.ChangePercent,
                    Volume = snap.Volume,
                    MarketCap = snap.MarketCap,
                    Open = snap.Open,
                    High = snap.High,
                    Low = snap.Low,
                    Close = snap.Close,
                    QuoteTimestamp = snap.QuoteTimestamp,
                    IngestedAtUtc = snap.IngestedAtUtc,
                    Granularity = snap.Granularity.ToString(),
                    ValidityState = snap.ValidityState.ToString(),
                    Provider = snap.Provider,
                    Attribution = snap.Attribution,
                });
            }

            count++;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }

        return count;
    }

    private static CommodityObservation MapCommodity(CommodityObservationEntity e) =>
        new(
            e.CommodityCode,
            e.CanonicalId,
            e.NamePtBr,
            e.NameEnUs,
            e.Category,
            e.Unit,
            e.Currency,
            e.PriceType,
            Enum.TryParse<DataGranularity>(e.Frequency, true, out var g) ? g : DataGranularity.Monthly,
            e.Value,
            e.ReferenceDate,
            e.IngestedAtUtc,
            e.Provider,
            e.Attribution);

    private static EconomicCalendarEvent MapCalendarEvent(EconomicCalendarEventEntity e) =>
        new(
            e.ExternalEventId,
            e.Title,
            e.CountryCode,
            e.Category,
            e.ScheduledAtUtc,
            e.TimeZoneId,
            e.ActualValue,
            e.PreviousValue,
            e.ForecastValue,
            e.Unit,
            e.SourceName,
            e.SourceUrl,
            e.IngestedAtUtc);

    private static MarketAssetSnapshot MapSnapshot(MarketAssetSnapshotEntity e)
    {
        var assetClass = Enum.TryParse<AssetClass>(e.AssetClass, true, out var ac) ? ac : AssetClass.Equity;
        return new MarketAssetSnapshot(
            new AssetIdentifier(assetClass, e.Market, e.Symbol),
            e.Name,
            e.Category,
            e.TradingCurrency,
            e.Price,
            e.Change,
            e.ChangePercent,
            e.Volume,
            e.MarketCap,
            e.Open,
            e.High,
            e.Low,
            e.Close,
            e.QuoteTimestamp,
            e.IngestedAtUtc,
            Enum.TryParse<DataGranularity>(e.Granularity, true, out var g) ? g : DataGranularity.Daily,
            Enum.TryParse<ValidityState>(e.ValidityState, true, out var v) ? v : ValidityState.Delayed,
            e.Provider,
            e.Attribution);
    }
}
