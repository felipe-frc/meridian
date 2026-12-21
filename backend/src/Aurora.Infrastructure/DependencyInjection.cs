using System.Net;
using System.Threading.RateLimiting;
using Aurora.Application.Abstractions;
using Aurora.Application.Observatory;
using Aurora.Application.Calculators;
using Aurora.Application.Calendar;
using Aurora.Application.Commodities;
using Aurora.Application.DataIngestion;
using Aurora.Application.EconomicIndicators;
using Aurora.Application.ExchangeRates;
using Aurora.Application.Markets;
using Aurora.Infrastructure.Caching;
using Aurora.Infrastructure.Configuration;
using Aurora.Infrastructure.DataIngestion;
using Aurora.Infrastructure.Observability;
using Aurora.Infrastructure.Persistence;
using Aurora.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using StackExchange.Redis;

namespace Aurora.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAuroraInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<ProviderOptions>()
            .Bind(configuration.GetSection(ProviderOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<IngestionOptions>()
            .Bind(configuration.GetSection(IngestionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var postgresConnection = configuration.GetConnectionString("AuroraDb");
        if (string.IsNullOrWhiteSpace(postgresConnection))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:AuroraDb must be configured via environment variables or User Secrets.");
        }

        var normalizedPostgresConnection = CloudConnectionStringParser.BuildPostgresConnectionString(postgresConnection);
        services.AddDbContext<AuroraDbContext>(options =>
            options.UseNpgsql(normalizedPostgresConnection, npgsql =>
                npgsql.MigrationsAssembly(typeof(AuroraDbContext).Assembly.FullName)));

        var redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ =>
            {
                var redisOptions = CloudConnectionStringParser.BuildRedisConfigurationOptions(redisConnection);
                return ConnectionMultiplexer.Connect(redisOptions);
            });
        }

        services.AddMemoryCache(options => options.SizeLimit = 512);
        services.AddSingleton<ProviderHealthTracker>();
        services.AddSingleton<AuroraMetrics>();
        services.AddSingleton<IFinancialTelemetry>(sp => sp.GetRequiredService<AuroraMetrics>());
        services.AddSingleton<IFinancialCache, RedisFinancialCache>();
        services.AddScoped<IFinancialDataStore, EfFinancialDataStore>();
        services.AddScoped<IPlatformDataStore, EfPlatformDataStore>();

        ConfigureResilientHttpClient<IExchangeRateProvider, FrankfurterExchangeRateProvider>(
            services,
            "frankfurter",
            opts => EnsureTrailingSlash(opts.FrankfurterBaseUrl));

        ConfigureResilientHttpClient<IExchangeRateProvider, BcbPtaxExchangeRateProvider>(
            services,
            "bcb-ptax",
            opts => EnsureTrailingSlash(opts.BcbPtaxBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, BcbSgsEconomicIndicatorProvider>(
            services,
            "bcb-sgs",
            opts => EnsureTrailingSlash(opts.BcbSgsBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, WorldBankEconomicIndicatorProvider>(
            services,
            "world-bank",
            opts => EnsureTrailingSlash(opts.WorldBankBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, EcbEconomicIndicatorProvider>(
            services,
            "ecb-data",
            opts => EnsureTrailingSlash(opts.EcbDataBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, EurostatEconomicIndicatorProvider>(
            services,
            "eurostat",
            opts => EnsureTrailingSlash(opts.EurostatBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, IbgeSidraEconomicIndicatorProvider>(
            services,
            "ibge-sidra",
            opts => EnsureTrailingSlash(opts.IbgeSidraBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, BisEconomicIndicatorProvider>(
            services,
            "bis-data",
            opts => EnsureTrailingSlash(opts.BisBaseUrl));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, BlsEconomicIndicatorProvider>(
            services,
            "bls-v2",
            opts => EnsureTrailingSlash(opts.Bls.BaseUrl ?? "https://api.bls.gov/publicAPI/v2"));

        ConfigureResilientHttpClient<IEconomicIndicatorProvider, BeaEconomicIndicatorProvider>(
            services,
            "bea",
            opts => EnsureTrailingSlash(opts.Bea.BaseUrl ?? "https://apps.bea.gov/api"));

        ConfigureResilientHttpClient<ICommodityProvider, BcbIcBrCommodityProvider>(
            services,
            "bcb-icbr",
            opts => EnsureTrailingSlash(opts.BcbSgsBaseUrl));

        ConfigureResilientHttpClient<ICommodityProvider, WorldBankPinkSheetCommodityProvider>(
            services,
            "world-bank-pink-sheet",
            opts => EnsureTrailingSlash("https://thedocs.worldbank.org"));

        // Isolate EIA v2 resilience circuits by endpoint group so an upstream 503 on weekly stocks
        // can never trip the circuit breaker for WTI, Brent, or Henry Hub spot prices.
        ConfigureNamedResilientHttpClient(
            services,
            EiaCommodityProvider.PetroleumSpotClientName,
            opts => EnsureTrailingSlash(opts.Eia.BaseUrl ?? "https://api.eia.gov/v2"),
            attemptTimeoutFloor: 15,
            totalTimeoutFloor: 45);

        ConfigureNamedResilientHttpClient(
            services,
            EiaCommodityProvider.NaturalGasClientName,
            opts => EnsureTrailingSlash(opts.Eia.BaseUrl ?? "https://api.eia.gov/v2"),
            attemptTimeoutFloor: 15,
            totalTimeoutFloor: 45);

        ConfigureNamedResilientHttpClient(
            services,
            EiaCommodityProvider.PetroleumStocksClientName,
            opts => EnsureTrailingSlash(opts.Eia.BaseUrl ?? "https://api.eia.gov/v2"),
            attemptTimeoutFloor: 15,
            totalTimeoutFloor: 45);

        services.AddScoped<EiaCommodityProvider>();
        services.AddScoped<ICommodityProvider>(sp => sp.GetRequiredService<EiaCommodityProvider>());

        ConfigureResilientHttpClient<IEconomicCalendarProvider, IbgeCalendarProvider>(
            services,
            "ibge-calendar",
            opts => EnsureTrailingSlash(opts.IbgeCalendarBaseUrl));

        ConfigureNamedResilientHttpClient(
            services,
            "international-calendar",
            _ => "https://www.bea.gov/",
            attemptTimeoutFloor: 15,
            totalTimeoutFloor: 35);
        services.AddScoped<InternationalCalendarProvider>();
        services.AddScoped<IEconomicCalendarProvider>(sp => sp.GetRequiredService<InternationalCalendarProvider>());

        ConfigureResilientHttpClient<IMarketAssetProvider, CoinMetricsCryptoProvider>(
            services,
            "coinmetrics",
            opts => EnsureTrailingSlash(opts.CoinMetricsBaseUrl));

        services.AddScoped<IMarketAssetProvider, CoinGeckoCryptoProvider>();

        ConfigureResilientHttpClient<SecEdgarFundamentalsProvider, SecEdgarFundamentalsProvider>(
            services,
            "sec-edgar",
            opts => EnsureTrailingSlash(opts.SecEdgarBaseUrl));

        ConfigureResilientHttpClient<CvmFundamentalsProvider, CvmFundamentalsProvider>(
            services,
            "cvm-open-data",
            opts => EnsureTrailingSlash(opts.CvmOpenDataBaseUrl));

        services.AddScoped<IMarketAssetProvider, BrapiEquityProvider>();
        services.AddScoped<IMarketAssetProvider, AlphaVantageEquityProvider>();
        services.AddScoped<IMarketAssetProvider, MarketIndicesGatedProvider>();
        services.AddScoped<IProviderGovernanceRegistry, ProviderGovernanceRegistry>();

        services.AddScoped<ExchangeRateService>();
        services.AddScoped<EconomicIndicatorService>();
        services.AddScoped<IGlobalEconomicProvider>(sp => sp.GetRequiredService<WorldBankEconomicIndicatorProvider>());
        services.AddScoped<IGlobalEconomicProvider>(sp => sp.GetRequiredService<BisEconomicIndicatorProvider>());
        services.AddScoped<IReferenceExchangeRateProvider>(sp => sp.GetRequiredService<FrankfurterExchangeRateProvider>());
        services.AddScoped<ObservatoryService>();
        services.AddScoped<ObservatoryIngestionService>();
        services.AddScoped<CommodityService>();
        services.AddScoped<EconomicCalendarService>();
        services.AddScoped<MarketDataService>();
        services.AddScoped<FinancialCalculatorService>();
        services.AddScoped<FinancialIngestionCoordinator>();
        services.AddHostedService<ScheduledIngestionHostedService>();

        return services;
    }

    private static void ConfigureResilientHttpClient<TInterface, TImplementation>(
        IServiceCollection services,
        string clientName,
        Func<ProviderOptions, string> baseUrlSelector)
        where TInterface : class
        where TImplementation : class, TInterface
    {
        var builder = services.AddHttpClient<TImplementation>(clientName, (sp, client) =>
        {
            ConfigureClientDefaults(sp, client, clientName, baseUrlSelector);
        });
        // EIA/BEA require query credentials. Provider metrics retain operational evidence
        // without allowing generic HttpClient logging to serialize request URLs.
        builder.RemoveAllLoggers();

        builder.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        });
        builder.AddHttpMessageHandler(sp => new ExternalCallIsolationHandler(
            clientName,
            sp.GetRequiredService<IOptions<ProviderOptions>>(),
            sp.GetRequiredService<IFinancialTelemetry>()));

        var attemptFloor = clientName is "sec-edgar" or "cvm-open-data" or "world-bank-pink-sheet" or "bea" or "bls-v2" or "eurostat" or "bis-data" or "coinmetrics"
            ? 20
            : 0;
        var totalFloor = clientName is "sec-edgar" or "cvm-open-data" or "world-bank-pink-sheet"
            ? 60
            : (clientName is "bea" or "bls-v2" or "eurostat" or "bis-data" or "coinmetrics" ? 45 : 0);

        AttachResilience(builder, clientName, attemptFloor, totalFloor);

        if (typeof(TInterface) != typeof(TImplementation))
        {
            services.AddScoped<TInterface>(sp => sp.GetRequiredService<TImplementation>());
        }
    }

    private static void ConfigureNamedResilientHttpClient(
        IServiceCollection services,
        string clientName,
        Func<ProviderOptions, string> baseUrlSelector,
        int attemptTimeoutFloor,
        int totalTimeoutFloor)
    {
        var builder = services.AddHttpClient(clientName, (sp, client) =>
        {
            ConfigureClientDefaults(sp, client, clientName, baseUrlSelector);
        });
        builder.RemoveAllLoggers();

        builder.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        });
        builder.AddHttpMessageHandler(sp => new ExternalCallIsolationHandler(
            clientName,
            sp.GetRequiredService<IOptions<ProviderOptions>>(),
            sp.GetRequiredService<IFinancialTelemetry>()));

        AttachResilience(builder, clientName, attemptTimeoutFloor, totalTimeoutFloor);
    }

    private static void ConfigureClientDefaults(
        IServiceProvider sp,
        HttpClient client,
        string clientName,
        Func<ProviderOptions, string> baseUrlSelector)
    {
        var opts = sp.GetRequiredService<IOptions<ProviderOptions>>().Value;
        client.BaseAddress = new Uri(baseUrlSelector(opts), UriKind.Absolute);
        if (clientName == "sec-edgar")
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", opts.SecEdgarUserAgent);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate");
        }
        else
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Meridian/3.0 (+https://github.com/felipe-frc/meridian)");
        }

        if (clientName is not ("world-bank-pink-sheet" or "cvm-open-data" or "international-calendar"))
        {
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }
    }

    private static void AttachResilience(
        IHttpClientBuilder builder,
        string clientName,
        int attemptTimeoutFloor,
        int totalTimeoutFloor)
    {
        builder.AddResilienceHandler($"{clientName}-resilience", (pipeline, context) =>
        {
            var opts = context.ServiceProvider.GetRequiredService<IOptions<ProviderOptions>>().Value;
            var attemptTimeout = Math.Max(opts.AttemptTimeoutSeconds, attemptTimeoutFloor);
            var totalTimeout = Math.Max(opts.TotalTimeoutSeconds, totalTimeoutFloor);

            pipeline.AddConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = opts.MaxConcurrentRequestsPerProvider,
                QueueLimit = 16,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            });

            pipeline.AddTimeout(TimeSpan.FromSeconds(totalTimeout));

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(450),
                ShouldRetryAfterHeader = true,
                ShouldHandle = static args => ValueTask.FromResult(
                    args.Outcome.Exception is HttpRequestException ||
                    args.Outcome.Result?.StatusCode is
                        HttpStatusCode.RequestTimeout or
                        HttpStatusCode.TooManyRequests or
                        HttpStatusCode.BadGateway or
                        HttpStatusCode.ServiceUnavailable or
                        HttpStatusCode.GatewayTimeout),
            });

            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                FailureRatio = 0.6,
                MinimumThroughput = 8,
                BreakDuration = TimeSpan.FromSeconds(20),
            });

            pipeline.AddTimeout(TimeSpan.FromSeconds(attemptTimeout));
        });
    }

    private static string EnsureTrailingSlash(string url) =>
        url.Trim().EndsWith('/') ? url.Trim() : $"{url.Trim()}/";

    private sealed class ExternalCallIsolationHandler(
        string clientName,
        IOptions<ProviderOptions> options,
        IFinancialTelemetry telemetry) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (options.Value.ExternalCallsDisabled)
            {
                telemetry.RecordProviderCall(clientName, "isolated_blocked", 0);
                throw new HttpRequestException($"External provider calls are disabled in isolated benchmark mode ({clientName}).");
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
