using System.Globalization;
using Aurora.Api.Contracts;
using Aurora.Application.Calculators;
using Aurora.Application.Calendar;
using Aurora.Application.Commodities;
using Aurora.Application.Markets;
using Aurora.Application.Observatory;
using Aurora.Domain.Common;
using Aurora.Domain.FinancialCalculators;
using Aurora.Domain.MarketData;
using Aurora.Domain.ValueObjects;
using Aurora.Infrastructure.Providers;

namespace Aurora.Api.Endpoints;

public static class PlatformEndpoints
{
    public static RouteGroupBuilder MapPlatformEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/observatory/geography", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "public,max-age=86400";
            return Results.Ok(ObservatoryCatalog.Geography);
        });
        v1.MapGet("/observatory/snapshot", async (string? indicator, ObservatoryService service, CancellationToken ct) =>
            Results.Ok(await service.GetSnapshotAsync(indicator ?? "gdp", ct)));
        v1.MapGet("/observatory/countries/{iso3}", async (string iso3, string? tab, ObservatoryService service, CancellationToken ct) =>
            Results.Ok(await service.GetCountryAsync(iso3, tab ?? "overview", ct)));

        v1.MapGet("/providers", (MarketDataService service) =>
        {
            var providers = service.GetProviderGovernance()
                .Select(MapProvider)
                .ToArray();
            return Results.Ok(new ProvidersGovernanceResponseDto(providers));
        });

        v1.MapGet("/fundamentals/us", () => Results.Ok(new { supportedSymbols = SecEdgarFundamentalsProvider.SupportedSymbols }));

        v1.MapGet("/fundamentals/us/{symbol}", async (
            string symbol,
            SecEdgarFundamentalsProvider provider,
            CancellationToken ct) =>
        {
            var data = await provider.GetCompanyFundamentalsAsync(symbol, ct);
            if (data is null)
            {
                throw new DomainException("symbol_not_found", $"US company symbol '{symbol}' is not in the supported SEC EDGAR catalog.");
            }

            return Results.Ok(data);
        });

        v1.MapGet("/fundamentals/br", async (
            string? q,
            int? limit,
            CvmFundamentalsProvider provider,
            CancellationToken ct) =>
        {
            var items = await provider.SearchCompaniesAsync(q, limit ?? 25, ct);
            return Results.Ok(new { items });
        });

        v1.MapGet("/fundamentals/br/{cvmCode}", async (
            string cvmCode,
            CvmFundamentalsProvider provider,
            CancellationToken ct) =>
        {
            var data = await provider.GetCompanyFundamentalsAsync(cvmCode, ct);
            if (data is null)
            {
                throw new DomainException("company_not_found", $"CVM company code '{cvmCode}' was not found in the active CVM catalog.");
            }

            return Results.Ok(data);
        });

        v1.MapGet("/assets/search", async (
            string? q,
            string? assetClass,
            int? limit,
            MarketDataService service,
            CvmFundamentalsProvider cvmProvider,
            CancellationToken ct) =>
        {
            var max = Math.Clamp(limit ?? 25, 1, 50);
            var items = (await service.SearchAssetsAsync(q, assetClass, max, ct)).ToList();

            var trimmedQ = (q ?? string.Empty).Trim();
            var classFilter = string.IsNullOrWhiteSpace(assetClass) ? null : assetClass.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(trimmedQ) && (classFilter is null or "EQ" or "EQUITY"))
            {
                foreach (var sym in SecEdgarFundamentalsProvider.SupportedSymbols)
                {
                    if (sym.Contains(trimmedQ, StringComparison.OrdinalIgnoreCase))
                    {
                        items.Add(new SearchableAssetItem(
                            $"EQ:US:{sym}",
                            "Equity",
                            "US",
                            sym,
                            $"{sym} (Ações EUA — SEC EDGAR & TradingView)",
                            $"{sym} (US Equity — SEC EDGAR & TradingView)",
                            "USD",
                            "SEC EDGAR / TradingView",
                            true));
                    }
                }

                try
                {
                    var brCompanies = await cvmProvider.SearchCompaniesAsync(trimmedQ, 5, ct);
                    foreach (var c in brCompanies)
                    {
                        items.Add(new SearchableAssetItem(
                            $"EQ:BR:CVM_{c.CvmCode}",
                            "Equity",
                            "BR",
                            $"CVM {c.CvmCode}",
                            c.LegalName,
                            c.LegalName,
                            "BRL",
                            "CVM Dados Abertos",
                            true));
                    }
                }
                catch
                {
                    // Non-fatal: keep primary search results responsive
                }
            }

            var deduped = items
                .DistinctBy(i => i.CanonicalId, StringComparer.OrdinalIgnoreCase)
                .Take(max)
                .ToArray();

            return Results.Ok(new AssetSearchResponseDto(deduped.Select(i => new SearchableAssetDto(
                i.CanonicalId,
                i.AssetClass,
                i.Market,
                i.Symbol,
                new Dictionary<string, string>
                {
                    ["pt-BR"] = i.NamePtBr,
                    ["en-US"] = i.NameEnUs,
                },
                i.TradingCurrency,
                i.Provider,
                i.IsAvailable)).ToArray()));
        });

        v1.MapGet("/commodities", async (CommodityService service, CancellationToken ct) =>
        {
            var items = await service.GetLatestCommoditiesAsync(ct);
            return Results.Ok(new CommoditiesListResponseDto(items.Select(c => new CommoditySummaryDto(
                c.CommodityCode,
                c.CanonicalId,
                new Dictionary<string, string>
                {
                    ["pt-BR"] = c.NamePtBr,
                    ["en-US"] = c.NameEnUs,
                },
                c.Category,
                c.Unit,
                c.Currency,
                c.PriceType,
                c.Frequency.ToString().ToLowerInvariant(),
                DecimalFormatting.FormatIndicator(c.Value),
                c.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                c.IngestedAtUtc,
                c.Provider,
                c.Attribution)).ToArray()));
        });

        v1.MapGet("/commodities/history", async (
            string code,
            string from,
            string to,
            int? page,
            int? pageSize,
            CommodityService service,
            CancellationToken ct) =>
        {
            if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
                !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate))
            {
                throw new DomainException("invalid_date_format", "Dates 'from' and 'to' must follow ISO format YYYY-MM-DD.");
            }

            var history = await service.GetCommodityHistoryAsync(code, fromDate, toDate, page ?? 1, pageSize ?? 60, ct);
            return Results.Ok(new CommodityHistoryResponseDto(
                history.CommodityCode,
                history.CanonicalId,
                new Dictionary<string, string>
                {
                    ["pt-BR"] = history.NamePtBr,
                    ["en-US"] = history.NameEnUs,
                },
                history.Category,
                history.Unit,
                history.Currency,
                history.PriceType,
                history.Frequency,
                history.Provider,
                history.Attribution,
                history.Page,
                history.PageSize,
                history.TotalItems,
                history.HasInternalGaps,
                history.Points.Select(p => new CommodityHistoryPointDto(
                    p.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    DecimalFormatting.FormatIndicator(p.Value))).ToArray()));
        });

        v1.MapGet("/calendar/events", async (
            string? from,
            string? to,
            string? country,
            string? category,
            string? source,
            string? scope,
            int? page,
            int? pageSize,
            EconomicCalendarService service,
            CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var fromDate = string.IsNullOrWhiteSpace(from)
                ? today.AddDays(-7)
                : ParseIsoDate(from, nameof(from));
            var toDate = string.IsNullOrWhiteSpace(to)
                ? today.AddDays(30)
                : ParseIsoDate(to, nameof(to));

            var result = await service.GetEventsAsync(fromDate, toDate, country, category, page ?? 1, pageSize ?? 50, ct, source, scope);
            return Results.Ok(new EconomicCalendarResponseDto(
                result.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                result.ToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                result.CountryFilter,
                result.CategoryFilter,
                result.Page,
                result.PageSize,
                result.TotalItems,
                result.Items.Select(e => new EconomicCalendarEventDto(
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
                    e.IngestedAtUtc)).ToArray()));
        });

        v1.MapGet("/markets/{category}", async (
            string category,
            MarketDataService service,
            CancellationToken ct) =>
        {
            var result = await service.GetCategoryQuotesAsync(category, ct);
            return Results.Ok(new MarketCategoryResponseDto(
                result.Category,
                result.IsAvailable,
                result.UnavailabilityReason,
                result.Provider is null ? null : MapProvider(result.Provider),
                result.Items.Select(MapQuote).ToArray()));
        });

        v1.MapGet("/markets/{category}/{symbol}", async (
            string category,
            string symbol,
            string? from,
            string? to,
            MarketDataService service,
            CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var fromDate = string.IsNullOrWhiteSpace(from) ? today.AddDays(-30) : ParseIsoDate(from, nameof(from));
            var toDate = string.IsNullOrWhiteSpace(to) ? today : ParseIsoDate(to, nameof(to));

            var detail = await service.GetAssetDetailAsync(category, symbol, fromDate, toDate, ct);
            return Results.Ok(new MarketAssetDetailResponseDto(
                detail.CanonicalId,
                detail.IsAvailable,
                detail.UnavailabilityReason,
                detail.Provider is null ? null : MapProvider(detail.Provider),
                detail.Quote is null ? null : MapQuote(detail.Quote),
                detail.History.Select(b => new MarketOhlcBarDto(
                    b.Timestamp,
                    DecimalFormatting.FormatRate(b.Open),
                    DecimalFormatting.FormatRate(b.High),
                    DecimalFormatting.FormatRate(b.Low),
                    DecimalFormatting.FormatRate(b.Close),
                    b.Volume.HasValue ? DecimalFormatting.FormatIndicator(b.Volume.Value) : null,
                    b.Provider)).ToArray()));
        });

        v1.MapPost("/calculators/compound-interest", (
            CompoundInterestRequestDto request,
            FinancialCalculatorService service) =>
        {
            if (request is null)
            {
                throw new DomainException("invalid_request_payload", "Compound interest payload is required.");
            }

            if (!Enum.TryParse<RatePeriodicity>(request.RatePeriodicity, ignoreCase: true, out var periodicity))
            {
                throw new DomainException("invalid_periodicity", "RatePeriodicity must be 'Annual' or 'Monthly'.");
            }

            var timing = ContributionTiming.EndOfPeriod;
            if (!string.IsNullOrWhiteSpace(request.ContributionTiming) &&
                !Enum.TryParse<ContributionTiming>(request.ContributionTiming, ignoreCase: true, out timing))
            {
                throw new DomainException("invalid_contribution_timing", "ContributionTiming must be 'EndOfPeriod' or 'BeginningOfPeriod'.");
            }

            var res = service.CalculateCompoundInterest(
                request.InitialPrincipal,
                request.MonthlyContribution,
                string.IsNullOrWhiteSpace(request.Currency) ? "BRL" : request.Currency,
                request.RatePercent,
                periodicity,
                request.Months,
                timing);

            var minor = Iso4217Catalog.GetMinorUnits(res.FinalBalance.Currency);
            return Results.Ok(new CompoundInterestResponseDto(
                res.FinalBalance.Currency.Value,
                DecimalFormatting.FormatMonetary(res.InitialPrincipal.Amount, minor),
                DecimalFormatting.FormatMonetary(res.MonthlyContribution.Amount, minor),
                DecimalFormatting.FormatIndicator(res.EffectiveAnnualRatePercent),
                DecimalFormatting.FormatIndicator(res.EffectiveMonthlyRatePercent),
                res.Months,
                DecimalFormatting.FormatMonetary(res.TotalContributed.Amount, minor),
                DecimalFormatting.FormatMonetary(res.TotalInterest.Amount, minor),
                DecimalFormatting.FormatMonetary(res.FinalBalance.Amount, minor),
                res.Evolution.Select(p => new EvolutionPointDto(
                    p.Month,
                    DecimalFormatting.FormatMonetary(p.TotalContributed, minor),
                    DecimalFormatting.FormatMonetary(p.AccumulatedInterest, minor),
                    DecimalFormatting.FormatMonetary(p.Balance, minor))).ToArray(),
                res.MethodologyNote));
        });

        v1.MapPost("/calculators/fixed-income", (
            FixedIncomeRequestDto request,
            FinancialCalculatorService service) =>
        {
            if (request is null)
            {
                throw new DomainException("invalid_request_payload", "Fixed income payload is required.");
            }

            var input = MapFixedIncomeInput(request);
            var res = service.SimulateFixedIncome(input);
            return Results.Ok(MapFixedIncomeResponse(res));
        });

        v1.MapPost("/calculators/compare-investments", (
            CompareInvestmentsRequestDto request,
            FinancialCalculatorService service) =>
        {
            if (request?.Scenarios is null)
            {
                throw new DomainException("invalid_request_payload", "Scenarios list is required.");
            }

            var inputs = request.Scenarios.Select(MapFixedIncomeInput).ToArray();
            var res = service.CompareInvestments(inputs);
            return Results.Ok(new CompareInvestmentsResponseDto(
                res.Scenarios.Select(MapFixedIncomeResponse).ToArray(),
                res.BestNetScenarioLabel,
                res.MethodologyNote));
        });

        v1.MapPost("/calculators/inflation", async (
            InflationCorrectionRequestDto request,
            FinancialCalculatorService service,
            CancellationToken ct) =>
        {
            if (request is null)
            {
                throw new DomainException("invalid_request_payload", "Inflation correction payload is required.");
            }

            var start = ParseIsoDate(request.StartDate, "startDate");
            var end = ParseIsoDate(request.EndDate, "endDate");
            var res = await service.CalculateIpcaInflationCorrectionAsync(
                request.Amount,
                string.IsNullOrWhiteSpace(request.Currency) ? "BRL" : request.Currency,
                start,
                end,
                ct);

            var minor = Iso4217Catalog.GetMinorUnits(res.CorrectedAmount.Currency);
            return Results.Ok(new InflationCorrectionResponseDto(
                res.CorrectedAmount.Currency.Value,
                DecimalFormatting.FormatMonetary(res.OriginalAmount.Amount, minor),
                DecimalFormatting.FormatMonetary(res.CorrectedAmount.Amount, minor),
                DecimalFormatting.FormatIndicator(res.AccumulatedInflationPercent),
                DecimalFormatting.FormatIndicator(res.PurchasingPowerRemainingPercent),
                res.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                res.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                res.MonthsCount,
                res.SourceProvider,
                res.Series.Select(p => new InflationPeriodPointDto(
                    p.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    DecimalFormatting.FormatIndicator(p.MonthlyRatePercent),
                    DecimalFormatting.FormatIndicator(p.AccumulatedFactor),
                    DecimalFormatting.FormatMonetary(p.CorrectedAmount, minor))).ToArray(),
                res.MethodologyNote));
        });

        v1.MapPost("/calculators/real-return", (
            RealReturnRequestDto request,
            FinancialCalculatorService service) =>
        {
            if (request is null)
            {
                throw new DomainException("invalid_request_payload", "Real return payload is required.");
            }

            var res = service.CalculateRealReturn(request.NominalReturnPercent, request.InflationPercent);
            return Results.Ok(new RealReturnResponseDto(
                DecimalFormatting.FormatIndicator(res.NominalReturnPercent),
                DecimalFormatting.FormatIndicator(res.InflationPercent),
                DecimalFormatting.FormatIndicator(res.RealReturnPercent),
                res.Formula,
                res.MethodologyNote));
        });

        v1.MapPost("/calculators/international-purchase", async (
            InternationalPurchaseRequestDto request,
            FinancialCalculatorService service,
            CancellationToken ct) =>
        {
            if (request is null)
            {
                throw new DomainException("invalid_request_payload", "International purchase payload is required.");
            }

            var res = await service.CalculateInternationalPurchaseAsync(
                request.ForeignAmount,
                request.ForeignCurrency,
                string.IsNullOrWhiteSpace(request.TargetCurrency) ? "BRL" : request.TargetCurrency,
                request.CustomExchangeRate,
                request.SpreadPercent,
                request.FixedFee,
                request.PercentageFeePercent,
                request.TaxPercent,
                ct);

            var fMinor = Iso4217Catalog.GetMinorUnits(res.ForeignAmount.Currency);
            var tMinor = Iso4217Catalog.GetMinorUnits(res.TargetCurrency);
            return Results.Ok(new InternationalPurchaseResponseDto(
                res.ForeignAmount.Currency.Value,
                res.TargetCurrency.Value,
                DecimalFormatting.FormatMonetary(res.ForeignAmount.Amount, fMinor),
                DecimalFormatting.FormatRate(res.BaseExchangeRate),
                DecimalFormatting.FormatIndicator(res.SpreadPercent),
                DecimalFormatting.FormatRate(res.EffectiveRateWithSpread),
                DecimalFormatting.FormatMonetary(res.BaseConvertedAmount.Amount, tMinor),
                DecimalFormatting.FormatMonetary(res.SpreadCost.Amount, tMinor),
                DecimalFormatting.FormatMonetary(res.FeeCost.Amount, tMinor),
                DecimalFormatting.FormatIndicator(res.TaxPercent),
                DecimalFormatting.FormatMonetary(res.TaxCost.Amount, tMinor),
                DecimalFormatting.FormatMonetary(res.TotalCost.Amount, tMinor),
                DecimalFormatting.FormatRate(res.AllInEffectiveRate),
                res.MethodologyNote));
        });

        return v1;
    }

    private static DateOnly ParseIsoDate(string value, string paramName)
    {
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            throw new DomainException("invalid_date_format", $"Date '{paramName}' must follow ISO format YYYY-MM-DD.");
        }

        return parsed;
    }

    private static FixedIncomeSimulationInput MapFixedIncomeInput(FixedIncomeRequestDto req)
    {
        if (req is null || req.Contributions?.Any(c => c is null) == true)
            throw new DomainException("invalid_request_payload", "Scenario and dated contributions cannot be null.");
        if (!Enum.TryParse<FixedIncomeType>(req.ProductType, ignoreCase: true, out var productType))
        {
            throw new DomainException("invalid_product_type", "ProductType must be 'Prefixed', 'PostFixedCdi', or 'InflationLinked'.");
        }

        if (!Enum.TryParse<FixedIncomeTaxRegime>(req.TaxRegime, ignoreCase: true, out var taxRegime))
        {
            throw new DomainException("invalid_tax_regime", "TaxRegime must be 'BrazilRegressiveIr', 'Exempt', or 'Custom'.");
        }

        var currency = CurrencyCode.Parse(string.IsNullOrWhiteSpace(req.Currency) ? "BRL" : req.Currency);
        if (!Enum.TryParse<ContributionTiming>(req.ContributionTiming ?? "EndOfPeriod", true, out var timing) || !Enum.IsDefined(timing))
            throw new DomainException("invalid_contribution_timing", "Use BeginningOfPeriod or EndOfPeriod.");
        if (!Enum.TryParse<FixedIncomeInstrument>(req.Instrument, true, out var instrument) || !Enum.IsDefined(instrument))
            throw new DomainException("invalid_product_type", "Use Custom, Cdb, Lci, Lca or Treasury.");
        return new FixedIncomeSimulationInput(
            req.Label,
            productType,
            new Money(req.InitialPrincipal, currency),
            new Money(req.MonthlyContribution, currency),
            req.Months,
            req.RatePercent,
            req.BenchmarkAnnualRatePercent,
            req.AnnualInflationRatePercent,
            taxRegime,
            req.CustomTaxRatePercent,
            req.AnnualFeePercent,
            req.StartDate, req.RedemptionDate, timing,
            req.Contributions?.Select(c => new DatedContribution(c.Date, c.Amount)).ToArray(),
            instrument, req.ApplyIof);
    }

    private static FixedIncomeResponseDto MapFixedIncomeResponse(FixedIncomeSimulationResult res)
    {
        var minor = Iso4217Catalog.GetMinorUnits(res.NetFinalBalance.Currency);
        return new FixedIncomeResponseDto(
            res.Label,
            res.ProductType.ToString(),
            res.NetFinalBalance.Currency.Value,
            res.Months,
            res.CalendarDays,
            DecimalFormatting.FormatIndicator(res.EffectiveGrossAnnualRatePercent),
            DecimalFormatting.FormatIndicator(res.AppliedTaxRatePercent),
            DecimalFormatting.FormatMonetary(res.TotalContributed.Amount, minor),
            DecimalFormatting.FormatMonetary(res.GrossFinalBalance.Amount, minor),
            DecimalFormatting.FormatMonetary(res.GrossInterest.Amount, minor),
            DecimalFormatting.FormatMonetary(res.EstimatedTax.Amount, minor),
            DecimalFormatting.FormatMonetary(res.EstimatedFees.Amount, minor),
            DecimalFormatting.FormatMonetary(res.NetFinalBalance.Amount, minor),
            DecimalFormatting.FormatMonetary(res.NetInterest, minor),
            DecimalFormatting.FormatIndicator(res.GrossReturnPercent),
            DecimalFormatting.FormatIndicator(res.NetReturnPercent),
            res.Evolution.Select(p => new EvolutionPointDto(
                p.Month,
                DecimalFormatting.FormatMonetary(p.TotalContributed, minor),
                DecimalFormatting.FormatMonetary(p.AccumulatedInterest, minor),
                DecimalFormatting.FormatMonetary(p.Balance, minor))).ToArray(),
            res.MethodologyNote,
            res.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            res.RedemptionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DecimalFormatting.FormatMonetary(res.EstimatedIof.Amount, minor),
            res.Lots.Select(l => new FixedIncomeLotDto(
                l.ApplicationDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.HoldingDays,
                DecimalFormatting.FormatMonetary(l.Principal, minor),
                DecimalFormatting.FormatMonetary(l.GrossInterest, minor),
                DecimalFormatting.FormatMonetary(l.Fees, minor),
                DecimalFormatting.FormatMonetary(l.TaxableGain, minor),
                DecimalFormatting.FormatIndicator(l.TaxRatePercent),
                DecimalFormatting.FormatMonetary(l.IncomeTax, minor),
                DecimalFormatting.FormatMonetary(l.Iof, minor),
                DecimalFormatting.FormatMonetary(l.NetInterest, minor),
                DecimalFormatting.FormatMonetary(l.NetBalance, minor))).ToArray());
    }

    private static ProviderGovernanceDto MapProvider(ProviderGovernanceInfo p) =>
        new(
            p.Slug,
            p.DisplayName,
            p.Category,
            p.OperationalState.ToString(),
            p.RequiresApiKey,
            p.AllowsPublicDisplay,
            p.AllowsRedistribution,
            p.LicenseSummary,
            p.AttributionText,
            p.DocumentationUrl,
            p.RateLimitSummary,
            p.UnavailabilityReason,
            p.ConfigurationState.ToString(),
            p.HealthStatus.ToString(),
            p.LastAttemptAtUtc,
            p.LastSuccessAtUtc,
            p.LastValidObservationDate,
            p.FreshnessState,
            p.KnownLimitation);

    private static MarketAssetQuoteDto MapQuote(MarketAssetSnapshot s) =>
        new(
            s.AssetId.Canonical,
            s.AssetId.AssetClass.ToString(),
            s.AssetId.Market,
            s.AssetId.Symbol,
            s.Name,
            s.Category,
            s.TradingCurrency,
            DecimalFormatting.FormatRate(s.Price),
            s.Change.HasValue ? DecimalFormatting.FormatRate(s.Change.Value) : null,
            s.ChangePercent.HasValue ? DecimalFormatting.FormatIndicator(s.ChangePercent.Value) : null,
            s.Volume.HasValue ? DecimalFormatting.FormatIndicator(s.Volume.Value) : null,
            s.MarketCap.HasValue ? DecimalFormatting.FormatIndicator(s.MarketCap.Value) : null,
            s.Open.HasValue ? DecimalFormatting.FormatRate(s.Open.Value) : null,
            s.High.HasValue ? DecimalFormatting.FormatRate(s.High.Value) : null,
            s.Low.HasValue ? DecimalFormatting.FormatRate(s.Low.Value) : null,
            s.Close.HasValue ? DecimalFormatting.FormatRate(s.Close.Value) : null,
            s.QuoteTimestamp,
            s.IngestedAtUtc,
            s.Granularity.ToString().ToLowerInvariant(),
            s.ValidityState.ToString().ToLowerInvariant(),
            s.Provider,
            s.Attribution);
}
