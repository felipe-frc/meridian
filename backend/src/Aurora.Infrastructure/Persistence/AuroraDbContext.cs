using Aurora.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Aurora.Infrastructure.Persistence;

public sealed class CurrencyEntity
{
    public string Code { get; set; } = string.Empty;
    public string NumericCode { get; set; } = string.Empty;
    public short MinorUnits { get; set; }
    public string NamePtBr { get; set; } = string.Empty;
    public string NameEnUs { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProviderEntity
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string LicenseType { get; set; } = string.Empty;
    public string AttributionText { get; set; } = string.Empty;
    public bool AllowsPublicDisplay { get; set; }
    public bool AllowsRedistribution { get; set; }
}

public sealed class AssetEntity
{
    public Guid Id { get; set; }
    public string CanonicalId { get; set; } = string.Empty;
    public string AssetClass { get; set; } = string.Empty;
    public string MarketCode { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public string? TradingCurrencyCode { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ExchangeRateEntity
{
    public long Id { get; set; }
    public string BaseCurrency { get; set; } = string.Empty;
    public string QuoteCurrency { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public DateTimeOffset ReferenceTimestamp { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public string Granularity { get; set; } = "Daily";
    public string Provider { get; set; } = string.Empty;
}

public sealed class EconomicIndicatorEntity
{
    public string? ObservationStatus { get; set; }
    public long Id { get; set; }
    public string IndicatorCode { get; set; } = string.Empty;
    public string SourceSeriesCode { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string NamePtBr { get; set; } = string.Empty;
    public string NameEnUs { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string Frequency { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Attribution { get; set; } = string.Empty;
}

public sealed class IngestionRunEntity
{
    public Guid Id { get; set; }
    public string JobKey { get; set; } = string.Empty;
    public string ProviderSlug { get; set; } = string.Empty;
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public string Status { get; set; } = string.Empty;
    public int RecordsUpserted { get; set; }
    public string? ErrorCode { get; set; }
}

public sealed class CommodityObservationEntity
{
    public long Id { get; set; }
    public string CommodityCode { get; set; } = string.Empty;
    public string CanonicalId { get; set; } = string.Empty;
    public string NamePtBr { get; set; } = string.Empty;
    public string NameEnUs { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public string PriceType { get; set; } = string.Empty;
    public string Frequency { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Attribution { get; set; } = string.Empty;
}

public sealed class EconomicCalendarEventEntity
{
    public long Id { get; set; }
    public string ExternalEventId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTimeOffset ScheduledAtUtc { get; set; }
    public string TimeZoneId { get; set; } = string.Empty;
    public string? ActualValue { get; set; }
    public string? PreviousValue { get; set; }
    public string? ForecastValue { get; set; }
    public string? Unit { get; set; }
    public string SourceName { get; set; } = string.Empty;
    public string? SourceUrl { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
}

public sealed class MarketAssetSnapshotEntity
{
    public long Id { get; set; }
    public string CanonicalId { get; set; } = string.Empty;
    public string AssetClass { get; set; } = string.Empty;
    public string Market { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string TradingCurrency { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? Change { get; set; }
    public decimal? ChangePercent { get; set; }
    public decimal? Volume { get; set; }
    public decimal? MarketCap { get; set; }
    public decimal? Open { get; set; }
    public decimal? High { get; set; }
    public decimal? Low { get; set; }
    public decimal? Close { get; set; }
    public DateTimeOffset QuoteTimestamp { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public string Granularity { get; set; } = string.Empty;
    public string ValidityState { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Attribution { get; set; } = string.Empty;
}

public sealed class AuroraDbContext : DbContext
{
    public AuroraDbContext(DbContextOptions<AuroraDbContext> options)
        : base(options)
    {
    }

    public DbSet<CurrencyEntity> Currencies => Set<CurrencyEntity>();
    public DbSet<ProviderEntity> Providers => Set<ProviderEntity>();
    public DbSet<AssetEntity> Assets => Set<AssetEntity>();
    public DbSet<ExchangeRateEntity> ExchangeRates => Set<ExchangeRateEntity>();
    public DbSet<EconomicIndicatorEntity> EconomicIndicators => Set<EconomicIndicatorEntity>();
    public DbSet<IngestionRunEntity> IngestionRuns => Set<IngestionRunEntity>();
    public DbSet<CommodityObservationEntity> CommodityObservations => Set<CommodityObservationEntity>();
    public DbSet<EconomicCalendarEventEntity> EconomicCalendarEvents => Set<EconomicCalendarEventEntity>();
    public DbSet<MarketAssetSnapshotEntity> MarketAssetSnapshots => Set<MarketAssetSnapshotEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CurrencyEntity>(b =>
        {
            b.ToTable("currencies", t =>
                t.HasCheckConstraint("ck_currencies_minor_units", "minor_units >= 0 AND minor_units <= 4"));
            b.HasKey(x => x.Code);
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(3).IsFixedLength();
            b.Property(x => x.NumericCode).HasColumnName("numeric_code").HasMaxLength(3).IsFixedLength().IsRequired();
            b.Property(x => x.MinorUnits).HasColumnName("minor_units").IsRequired();
            b.Property(x => x.NamePtBr).HasColumnName("name_pt_br").HasMaxLength(80).IsRequired();
            b.Property(x => x.NameEnUs).HasColumnName("name_en_us").HasMaxLength(80).IsRequired();
            b.Property(x => x.IsFeatured).HasColumnName("is_featured").IsRequired();
            b.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            b.HasIndex(x => x.NumericCode).IsUnique();

            b.HasData(Iso4217Catalog.All.Select(c => new CurrencyEntity
            {
                Code = c.Code.Value,
                NumericCode = c.NumericCode,
                MinorUnits = (short)c.MinorUnits,
                NamePtBr = c.NamePtBr,
                NameEnUs = c.NameEnUs,
                IsFeatured = c.IsFeatured,
                IsActive = true,
            }));
        });

        modelBuilder.Entity<ProviderEntity>(b =>
        {
            b.ToTable("providers");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(40).IsRequired();
            b.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(100).IsRequired();
            b.Property(x => x.LicenseType).HasColumnName("license_type").HasMaxLength(60).IsRequired();
            b.Property(x => x.AttributionText).HasColumnName("attribution_text").HasMaxLength(250).IsRequired();
            b.Property(x => x.AllowsPublicDisplay).HasColumnName("allows_public_display").IsRequired();
            b.Property(x => x.AllowsRedistribution).HasColumnName("allows_redistribution").IsRequired();
            b.HasIndex(x => x.Slug).IsUnique();

            b.HasData(
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111101"),
                    Slug = "frankfurter-ecb",
                    DisplayName = "ECB/Frankfurter",
                    LicenseType = "MIT / ECB Reference Rates",
                    AttributionText = "Reference rates via Frankfurter / European Central Bank",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                },
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111102"),
                    Slug = "bcb-ptax",
                    DisplayName = "BCB/PTAX",
                    LicenseType = "ODbL 1.0",
                    AttributionText = "Fonte: Banco Central do Brasil — PTAX (Dados Abertos)",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                },
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111103"),
                    Slug = "bcb-sgs",
                    DisplayName = "BCB/SGS",
                    LicenseType = "ODbL 1.0",
                    AttributionText = "Fonte: Banco Central do Brasil — SGS (Dados Abertos)",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                },
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111104"),
                    Slug = "world-bank",
                    DisplayName = "World Bank Open Data",
                    LicenseType = "CC BY 4.0",
                    AttributionText = "Source: World Bank Open Data (CC BY 4.0)",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                },
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111105"),
                    Slug = "bcb-icbr",
                    DisplayName = "BCB/SGS IC-Br",
                    LicenseType = "ODbL 1.0",
                    AttributionText = "Fonte: Banco Central do Brasil — Índice de Commodities Brasil (IC-Br)",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                },
                new ProviderEntity
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111106"),
                    Slug = "ibge-calendar",
                    DisplayName = "IBGE Serviço de Dados",
                    LicenseType = "Dados Abertos Governo Federal",
                    AttributionText = "Fonte: IBGE — Serviço de Dados (Calendário Oficial)",
                    AllowsPublicDisplay = true,
                    AllowsRedistribution = true,
                });
        });

        modelBuilder.Entity<AssetEntity>(b =>
        {
            b.ToTable("assets");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.CanonicalId).HasColumnName("canonical_id").HasMaxLength(64).IsRequired();
            b.Property(x => x.AssetClass).HasColumnName("asset_class").HasMaxLength(24).IsRequired();
            b.Property(x => x.MarketCode).HasColumnName("market_code").HasMaxLength(24).IsRequired();
            b.Property(x => x.Symbol).HasColumnName("symbol").HasMaxLength(24).IsRequired();
            b.Property(x => x.TradingCurrencyCode).HasColumnName("trading_currency_code").HasMaxLength(3).IsFixedLength();
            b.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            b.HasIndex(x => x.CanonicalId).IsUnique();
            b.HasOne<CurrencyEntity>()
                .WithMany()
                .HasForeignKey(x => x.TradingCurrencyCode)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ExchangeRateEntity>(b =>
        {
            b.ToTable("exchange_rates", t =>
                t.HasCheckConstraint("ck_exchange_rates_positive", "rate > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
            b.Property(x => x.BaseCurrency).HasColumnName("base_currency").HasMaxLength(3).IsFixedLength().IsRequired();
            b.Property(x => x.QuoteCurrency).HasColumnName("quote_currency").HasMaxLength(3).IsFixedLength().IsRequired();
            b.Property(x => x.Rate).HasColumnName("rate").HasPrecision(28, 10).IsRequired();
            b.Property(x => x.ReferenceTimestamp).HasColumnName("reference_timestamp").IsRequired();
            b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").IsRequired();
            b.Property(x => x.Granularity).HasColumnName("granularity").HasMaxLength(16).IsRequired();
            b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(64).IsRequired();

            b.HasOne<CurrencyEntity>()
                .WithMany()
                .HasForeignKey(x => x.BaseCurrency)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<CurrencyEntity>()
                .WithMany()
                .HasForeignKey(x => x.QuoteCurrency)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => new { x.BaseCurrency, x.QuoteCurrency, x.ReferenceTimestamp, x.Provider })
                .HasDatabaseName("ux_exchange_rates_natural")
                .IsUnique();

            b.HasIndex(x => new { x.BaseCurrency, x.QuoteCurrency, x.ReferenceTimestamp })
                .IsDescending(false, false, true)
                .HasDatabaseName("ix_exchange_rates_pair_ref_desc");

            b.HasIndex(x => new { x.BaseCurrency, x.ReferenceTimestamp, x.IngestedAtUtc })
                .IsDescending(false, true, true)
                .HasDatabaseName("ix_exchange_rates_base_ref_ingested_desc");
        });

        modelBuilder.Entity<EconomicIndicatorEntity>(b =>
        {
            b.ToTable("economic_indicators");
            b.Property(x => x.ObservationStatus).HasColumnName("observation_status").HasMaxLength(32);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
            b.Property(x => x.IndicatorCode).HasColumnName("indicator_code").HasMaxLength(40).IsRequired();
            b.Property(x => x.SourceSeriesCode).HasColumnName("source_series_code").HasMaxLength(24).IsRequired();
            b.Property(x => x.CountryCode).HasColumnName("country_code").HasMaxLength(2).IsFixedLength().IsRequired();
            b.Property(x => x.NamePtBr).HasColumnName("name_pt_br").HasMaxLength(120).IsRequired();
            b.Property(x => x.NameEnUs).HasColumnName("name_en_us").HasMaxLength(120).IsRequired();
            b.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(24).IsRequired();
            b.Property(x => x.Frequency).HasColumnName("frequency").HasMaxLength(16).IsRequired();
            b.Property(x => x.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64).IsRequired();
            b.Property(x => x.Value).HasColumnName("value").HasPrecision(24, 8).IsRequired();
            b.Property(x => x.ReferenceDate).HasColumnName("reference_date").IsRequired();
            b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").IsRequired();
            b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(64).IsRequired();
            b.Property(x => x.Attribution).HasColumnName("attribution").HasMaxLength(250).IsRequired();

            b.HasIndex(x => new { x.IndicatorCode, x.ReferenceDate, x.Provider })
                .HasDatabaseName("ux_economic_indicators_natural")
                .IsUnique();

            b.HasIndex(x => new { x.IndicatorCode, x.ReferenceDate })
                .IsDescending(false, true)
                .HasDatabaseName("ix_economic_indicators_code_date_desc");
        });

        modelBuilder.Entity<IngestionRunEntity>(b =>
        {
            b.ToTable("ingestion_runs");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.JobKey).HasColumnName("job_key").HasMaxLength(64).IsRequired();
            b.Property(x => x.ProviderSlug).HasColumnName("provider_slug").HasMaxLength(40).IsRequired();
            b.Property(x => x.StartedAtUtc).HasColumnName("started_at_utc").IsRequired();
            b.Property(x => x.CompletedAtUtc).HasColumnName("completed_at_utc");
            b.Property(x => x.Status).HasColumnName("status").HasMaxLength(24).IsRequired();
            b.Property(x => x.RecordsUpserted).HasColumnName("records_upserted").IsRequired();
            b.Property(x => x.ErrorCode).HasColumnName("error_code").HasMaxLength(64);
            b.HasIndex(x => new { x.JobKey, x.StartedAtUtc })
                .IsDescending(false, true);
        });

        modelBuilder.Entity<CommodityObservationEntity>(b =>
        {
            b.ToTable("commodity_observations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
            b.Property(x => x.CommodityCode).HasColumnName("commodity_code").HasMaxLength(40).IsRequired();
            b.Property(x => x.CanonicalId).HasColumnName("canonical_id").HasMaxLength(64).IsRequired();
            b.Property(x => x.NamePtBr).HasColumnName("name_pt_br").HasMaxLength(160).IsRequired();
            b.Property(x => x.NameEnUs).HasColumnName("name_en_us").HasMaxLength(160).IsRequired();
            b.Property(x => x.Category).HasColumnName("category").HasMaxLength(32).IsRequired();
            b.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(64).IsRequired();
            b.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(8).IsRequired();
            b.Property(x => x.PriceType).HasColumnName("price_type").HasMaxLength(32).IsRequired();
            b.Property(x => x.Frequency).HasColumnName("frequency").HasMaxLength(16).IsRequired();
            b.Property(x => x.Value).HasColumnName("value").HasPrecision(24, 8).IsRequired();
            b.Property(x => x.ReferenceDate).HasColumnName("reference_date").IsRequired();
            b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").IsRequired();
            b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(64).IsRequired();
            b.Property(x => x.Attribution).HasColumnName("attribution").HasMaxLength(250).IsRequired();

            b.HasIndex(x => new { x.CommodityCode, x.ReferenceDate, x.Provider })
                .HasDatabaseName("ux_commodity_observations_natural")
                .IsUnique();

            b.HasIndex(x => new { x.CommodityCode, x.ReferenceDate })
                .IsDescending(false, true)
                .HasDatabaseName("ix_commodity_observations_code_date_desc");
        });

        modelBuilder.Entity<EconomicCalendarEventEntity>(b =>
        {
            b.ToTable("economic_calendar_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
            b.Property(x => x.ExternalEventId).HasColumnName("external_event_id").HasMaxLength(80).IsRequired();
            b.Property(x => x.Title).HasColumnName("title").HasMaxLength(280).IsRequired();
            b.Property(x => x.CountryCode).HasColumnName("country_code").HasMaxLength(4).IsRequired();
            b.Property(x => x.Category).HasColumnName("category").HasMaxLength(48).IsRequired();
            b.Property(x => x.ScheduledAtUtc).HasColumnName("scheduled_at_utc").IsRequired();
            b.Property(x => x.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64).IsRequired();
            b.Property(x => x.ActualValue).HasColumnName("actual_value").HasMaxLength(40);
            b.Property(x => x.PreviousValue).HasColumnName("previous_value").HasMaxLength(40);
            b.Property(x => x.ForecastValue).HasColumnName("forecast_value").HasMaxLength(40);
            b.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(32);
            b.Property(x => x.SourceName).HasColumnName("source_name").HasMaxLength(80).IsRequired();
            b.Property(x => x.SourceUrl).HasColumnName("source_url").HasMaxLength(280);
            b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").IsRequired();

            b.HasIndex(x => x.ExternalEventId)
                .HasDatabaseName("ux_economic_calendar_external_id")
                .IsUnique();

            b.HasIndex(x => new { x.ScheduledAtUtc, x.CountryCode })
                .HasDatabaseName("ix_economic_calendar_scheduled_country");
        });

        modelBuilder.Entity<MarketAssetSnapshotEntity>(b =>
        {
            b.ToTable("market_asset_snapshots");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
            b.Property(x => x.CanonicalId).HasColumnName("canonical_id").HasMaxLength(64).IsRequired();
            b.Property(x => x.AssetClass).HasColumnName("asset_class").HasMaxLength(24).IsRequired();
            b.Property(x => x.Market).HasColumnName("market").HasMaxLength(24).IsRequired();
            b.Property(x => x.Symbol).HasColumnName("symbol").HasMaxLength(24).IsRequired();
            b.Property(x => x.Name).HasColumnName("name").HasMaxLength(160).IsRequired();
            b.Property(x => x.Category).HasColumnName("category").HasMaxLength(32).IsRequired();
            b.Property(x => x.TradingCurrency).HasColumnName("trading_currency").HasMaxLength(8).IsRequired();
            b.Property(x => x.Price).HasColumnName("price").HasPrecision(28, 10).IsRequired();
            b.Property(x => x.Change).HasColumnName("change").HasPrecision(28, 10);
            b.Property(x => x.ChangePercent).HasColumnName("change_percent").HasPrecision(16, 6);
            b.Property(x => x.Volume).HasColumnName("volume").HasPrecision(28, 4);
            b.Property(x => x.MarketCap).HasColumnName("market_cap").HasPrecision(28, 4);
            b.Property(x => x.Open).HasColumnName("open").HasPrecision(28, 10);
            b.Property(x => x.High).HasColumnName("high").HasPrecision(28, 10);
            b.Property(x => x.Low).HasColumnName("low").HasPrecision(28, 10);
            b.Property(x => x.Close).HasColumnName("close").HasPrecision(28, 10);
            b.Property(x => x.QuoteTimestamp).HasColumnName("quote_timestamp").IsRequired();
            b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").IsRequired();
            b.Property(x => x.Granularity).HasColumnName("granularity").HasMaxLength(16).IsRequired();
            b.Property(x => x.ValidityState).HasColumnName("validity_state").HasMaxLength(16).IsRequired();
            b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(64).IsRequired();
            b.Property(x => x.Attribution).HasColumnName("attribution").HasMaxLength(250).IsRequired();

            b.HasIndex(x => new { x.CanonicalId, x.Provider })
                .HasDatabaseName("ux_market_snapshots_canonical_provider")
                .IsUnique();

            b.HasIndex(x => new { x.Category, x.QuoteTimestamp })
                .IsDescending(false, true)
                .HasDatabaseName("ix_market_snapshots_category_ts");
        });
    }
}
