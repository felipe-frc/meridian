using System.Net;
using System.Text;
using Aurora.Application.Abstractions;
using Aurora.Domain.Assets;
using Aurora.Domain.MarketData;
using Aurora.Infrastructure.Configuration;
using Aurora.Infrastructure.Observability;
using Aurora.Infrastructure.Providers;
using Microsoft.Extensions.Options;
using Xunit;

namespace Aurora.UnitTests;

public sealed class InfrastructureProvidersTests
{
    [Fact]
    public async Task BcbIcBrCommodityProvider_ParsesPointsHandlesEmptyAndErrors()
    {
        const string json = """[{"data":"01/11/2026","valor":"392,45"},{"data":"bad","valor":"x"},{"data":"01/12/2026","valor":"401.10"}]""";
        using var okClient = CreateClient("https://api.bcb.gov.br/", _ => JsonResponse(json));
        using var metrics = new AuroraMetrics();
        var provider = new BcbIcBrCommodityProvider(okClient, metrics);

        var obs = await provider.FetchObservationsAsync("ICBR_TOTAL", new(2026, 11, 1), new(2026, 12, 1), CancellationToken.None);
        Assert.Equal(2, obs.Count);
        Assert.Equal(392.45m, obs[0].Value);
        Assert.Equal(401.10m, obs[1].Value);
        Assert.Equal("INDEX", obs[0].Currency);

        using var emptyClient = CreateClient("https://api.bcb.gov.br/", _ => JsonResponse("[]"));
        var emptyProvider = new BcbIcBrCommodityProvider(emptyClient, metrics);
        Assert.Empty(await emptyProvider.FetchObservationsAsync("ICBR_ENERGY", new(2026, 11, 1), new(2026, 12, 1), CancellationToken.None));

        using var errClient = CreateClient("https://api.bcb.gov.br/", _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var errProvider = new BcbIcBrCommodityProvider(errClient, metrics);
        var ex = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            errProvider.FetchObservationsAsync("ICBR_AGRO", new(2026, 11, 1), new(2026, 12, 1), CancellationToken.None));
        Assert.Equal(ExternalProviderErrorCode.RateLimited, ex.ErrorCode);

        await Assert.ThrowsAsync<ExternalProviderException>(() =>
            provider.FetchObservationsAsync("UNKNOWN_CODE", new(2026, 11, 1), new(2026, 12, 1), CancellationToken.None));
    }

    [Fact]
    public async Task BlsEconomicIndicatorProvider_HonorsCredentialGateAndParsesSeries()
    {
        var disabledOptions = Options.Create(new ProviderOptions());
        using var metrics = new AuroraMetrics();
        using var client = CreateClient("https://api.bls.gov/publicAPI/v2/", _ => JsonResponse("{}"));
        var disabledProvider = new BlsEconomicIndicatorProvider(client, disabledOptions, metrics);
        Assert.False(disabledProvider.IsEnabled);
        Assert.Empty(disabledProvider.SupportedSeries);
        Assert.Equal(ProviderOperationalState.CredentialRequired, disabledProvider.GovernanceInfo.OperationalState);
        Assert.Empty(await disabledProvider.FetchObservationsAsync("US_BLS_CPI_U", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None));

        const string json = """
        {
          "status": "REQUEST_SUCCEEDED",
          "Results": {
            "series": [{
              "seriesID": "CUSR0000SA0",
              "data": [
                {"year":"2026","period":"M10","value":"315.664"},
                {"year":"2026","period":"M13","value":"314.000"}
              ]
            }]
          }
        }
        """;
        var enabledOptions = Options.Create(new ProviderOptions { Bls = { Enabled = true, ApiKey = new('a', 16) } });
        using var okClient = CreateClient("https://api.bls.gov/publicAPI/v2/", _ => JsonResponse(json));
        var enabledProvider = new BlsEconomicIndicatorProvider(okClient, enabledOptions, metrics);
        Assert.True(enabledProvider.IsEnabled);
        var obs = await enabledProvider.FetchObservationsAsync("US_BLS_CPI_U", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None);
        var point = Assert.Single(obs);
        Assert.Equal(315.664m, point.Value);
        Assert.Equal(new DateOnly(2026, 10, 1), point.ReferenceDate);

        using var emptyClient = CreateClient("https://api.bls.gov/publicAPI/v2/", _ => JsonResponse("""{"Results":{"series":[]}}"""));
        Assert.Empty(await new BlsEconomicIndicatorProvider(emptyClient, enabledOptions, metrics)
            .FetchObservationsAsync("US_BLS_UNEMPLOYMENT", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None));

        using var failClient = CreateClient("https://api.bls.gov/publicAPI/v2/", _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<ExternalProviderException>(() =>
            new BlsEconomicIndicatorProvider(failClient, enabledOptions, metrics)
                .FetchObservationsAsync("US_BLS_CPI_U", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None));
    }

    [Fact]
    public async Task BeaEconomicIndicatorProvider_HandlesDisabledEmptyAndValidQuarterlyPayload()
    {
        using var metrics = new AuroraMetrics();
        using var noopClient = CreateClient("https://apps.bea.gov/api/", _ => JsonResponse("{}"));
        var disabled = new BeaEconomicIndicatorProvider(noopClient, Options.Create(new ProviderOptions()), metrics);
        Assert.False(disabled.IsEnabled);
        Assert.Empty(await disabled.FetchObservationsAsync("US_BEA_GDP_NOMINAL", new(2025, 1, 1), new(2026, 12, 1), CancellationToken.None));

        const string json = """
        {
          "BEAAPI": {
            "Results": {
              "Data": [
                {"LineNumber":"1","TimePeriod":"2026Q2","DataValue":"29,123.4","UNIT_MULT":"9"},
                {"LineNumber":"2","TimePeriod":"2026Q2","DataValue":"100.0","UNIT_MULT":"9"}
              ]
            }
          }
        }
        """;
        var opts = Options.Create(new ProviderOptions { Bea = { Enabled = true, ApiKey = new('b', 16) } });
        using var okClient = CreateClient("https://apps.bea.gov/api/", _ => JsonResponse(json));
        var provider = new BeaEconomicIndicatorProvider(okClient, opts, metrics);
        var obs = await provider.FetchObservationsAsync("US_BEA_GDP_NOMINAL", new(2025, 1, 1), new(2026, 12, 1), CancellationToken.None);
        var point = Assert.Single(obs);
        Assert.Equal(29123.4m, point.Value);
        Assert.Equal(new DateOnly(2026, 6, 30), point.ReferenceDate);

        using var emptyClient = CreateClient("https://apps.bea.gov/api/", _ => JsonResponse("""{"BEAAPI":{}}"""));
        Assert.Empty(await new BeaEconomicIndicatorProvider(emptyClient, opts, metrics)
            .FetchObservationsAsync("US_BEA_GDP_NOMINAL", new(2025, 1, 1), new(2026, 12, 1), CancellationToken.None));
    }

    [Fact]
    public async Task EiaCommodityProvider_ParsesValidRowsHandlesDisabledAndRateLimit()
    {
        using var metrics = new AuroraMetrics();
        var disabled = new EiaCommodityProvider(new StubHttpClientFactory(CreateClient("https://api.eia.gov/v2/", _ => JsonResponse("{}"))),
            Options.Create(new ProviderOptions()), metrics);
        Assert.False(disabled.IsEnabled);
        Assert.Empty(await disabled.FetchObservationsAsync("EIA_BRENT_SPOT", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None));

        const string json = """
        {
          "response": {
            "data": [
              {"period":"2026-12-01","value":"72.35","series":"RBRTE"},
              {"period":"2026-12-02","value":null,"series":"RBRTE"},
              {"period":"2026-12-03","value":"71.90","series":"RBRTE"}
            ]
          }
        }
        """;
        var opts = Options.Create(new ProviderOptions { Eia = { Enabled = true, ApiKey = new('c', 16) } });
        using var okClient = CreateClient("https://api.eia.gov/v2/", _ => JsonResponse(json));
        var provider = new EiaCommodityProvider(new StubHttpClientFactory(okClient), opts, metrics);
        var obs = await provider.FetchObservationsAsync("EIA_BRENT_SPOT", new(2026, 12, 1), new(2026, 12, 5), CancellationToken.None);
        Assert.Equal(2, obs.Count);
        Assert.Contains(obs, o => o.Value == 72.35m && o.ReferenceDate == new DateOnly(2026, 12, 1));
        Assert.Contains(obs, o => o.Value == 71.90m && o.ReferenceDate == new DateOnly(2026, 12, 3));

        using var rlClient = CreateClient("https://api.eia.gov/v2/", _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var rlProvider = new EiaCommodityProvider(new StubHttpClientFactory(rlClient), opts, metrics);
        var ex = await Assert.ThrowsAsync<ExternalProviderException>(() =>
            rlProvider.FetchObservationsAsync("EIA_WTI_SPOT", new(2026, 12, 1), new(2026, 12, 5), CancellationToken.None));
        Assert.Equal(ExternalProviderErrorCode.RateLimited, ex.ErrorCode);
    }

    [Fact]
    public async Task BisEconomicIndicatorProvider_ParsesSdmxJsonAndHandles404()
    {
        using var metrics = new AuroraMetrics();
        const string json = """
        {
          "data": {
            "structure": {
              "dimensions": {
                "observation": [{
                  "id": "TIME_PERIOD",
                  "values": [{"id":"2026-12-01"},{"id":"2026-12-02"}]
                }]
              }
            },
            "dataSets": [{
              "series": {
                "0:0": {
                  "observations": {
                    "0": [4.50],
                    "1": [4.50]
                  }
                }
              }
            }]
          }
        }
        """;
        using var okClient = CreateClient("https://stats.bis.org/api/v2/data/dataflow/BIS/WS_CBPOL/1.0/", _ => JsonResponse(json));
        var provider = new BisEconomicIndicatorProvider(okClient, metrics);
        var obs = await provider.FetchObservationsAsync("US_BIS_POLICY_RATE", new(2026, 10, 1), new(2026, 12, 5), CancellationToken.None);
        Assert.Equal(2, obs.Count);
        Assert.All(obs, o => Assert.Equal(4.50m, o.Value));

        using var notFoundClient = CreateClient("https://stats.bis.org/api/v2/data/dataflow/BIS/WS_CBPOL/1.0/", _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        Assert.Empty(await new BisEconomicIndicatorProvider(notFoundClient, metrics)
            .FetchObservationsAsync("US_BIS_POLICY_RATE", new(2026, 10, 1), new(2026, 12, 5), CancellationToken.None));
    }

    [Fact]
    public async Task EurostatEconomicIndicatorProvider_ParsesJsonStatAndHandlesErrors()
    {
        using var metrics = new AuroraMetrics();
        const string json = """
        {
          "value": { "0": 2.1, "1": 2.3 },
          "dimension": {
            "time": {
              "category": {
                "index": { "2026-10": 0, "2026-11": 1 }
              }
            }
          }
        }
        """;
        using var okClient = CreateClient("https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/", _ => JsonResponse(json));
        var provider = new EurostatEconomicIndicatorProvider(okClient, metrics);
        var obs = await provider.FetchObservationsAsync("EU_EUROSTAT_HICP_YOY", new(2026, 1, 1), new(2026, 12, 31), CancellationToken.None);
        Assert.Equal(2, obs.Count);
        Assert.Contains(obs, o => o.Value == 2.1m && o.ReferenceDate == new DateOnly(2026, 10, 1));

        using var errClient = CreateClient("https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/", _ => new HttpResponseMessage(HttpStatusCode.BadGateway));
        await Assert.ThrowsAsync<ExternalProviderException>(() =>
            new EurostatEconomicIndicatorProvider(errClient, metrics)
                .FetchObservationsAsync("EU_EUROSTAT_HICP_YOY", new(2026, 1, 1), new(2026, 12, 31), CancellationToken.None));
    }

    [Fact]
    public async Task IbgeSidraEconomicIndicatorProvider_ParsesQuarterlyPayload()
    {
        using var metrics = new AuroraMetrics();
        const string json = """
        [
          {"V":"Valor","D3C":"Trimestre (Código)"},
          {"V":"0.8","D3C":"202602"},
          {"V":"...","D3C":"202603"},
          {"V":"0.9","D3C":"202603"}
        ]
        """;
        using var okClient = CreateClient("https://apisidra.ibge.gov.br/", _ => JsonResponse(json));
        var provider = new IbgeSidraEconomicIndicatorProvider(okClient, metrics);
        var obs = await provider.FetchObservationsAsync("BR_IBGE_GDP_QOQ", new(2025, 1, 1), new(2026, 12, 31), CancellationToken.None);
        Assert.Equal(2, obs.Count);
        Assert.Contains(obs, o => o.Value == 0.8m);
        Assert.Contains(obs, o => o.Value == 0.9m);
    }

    [Fact]
    public async Task IbgeCalendarProvider_ParsesMacroEventsAndSkipsIrrelevantItems()
    {
        using var metrics = new AuroraMetrics();
        const string json = """
        {
          "items": [
            {"id":101,"titulo":"Índice Nacional de Preços ao Consumidor Amplo - IPCA","data_divulgacao":"10/12/2026 09:00:00","link":"https://www.ibge.gov.br/ipca"},
            {"id":102,"titulo":"Pesquisa Interna Sem Classificação","data_divulgacao":"11/12/2026 10:00:00"},
            {"id":103,"titulo":"Contas Nacionais Trimestrais - PIB","data_divulgacao":"bad-date"}
          ]
        }
        """;
        using var okClient = CreateClient("https://servicodados.ibge.gov.br/api/v3/", _ => JsonResponse(json));
        var provider = new IbgeCalendarProvider(okClient, metrics);
        var events = await provider.FetchEventsAsync(new(2026, 12, 1), new(2026, 12, 31), CancellationToken.None);
        var ev = Assert.Single(events);
        Assert.Equal("BR", ev.CountryCode);
        Assert.Equal(12, ev.ScheduledAtUtc.UtcDateTime.Hour); // 09:00 -03:00 => 12:00 UTC
    }

    [Fact]
    public async Task GatedMarketProviders_EnforceLicenseRestrictionsWithZeroTraffic()
    {
        var opts = Options.Create(new ProviderOptions { CoinGecko = { Enabled = true, ApiKey = "demo-key-ignored" } });
        var cg = new CoinGeckoCryptoProvider(opts);
        Assert.False(cg.IsEnabled);
        Assert.Equal(ProviderOperationalState.LicenseRestricted, cg.GovernanceInfo.OperationalState);
        Assert.False(cg.GovernanceInfo.AllowsRedistribution);
        Assert.Empty(await cg.FetchQuotesAsync(["BTC"], CancellationToken.None));
        Assert.Empty(await cg.FetchHistoryAsync("BTC", new(2026, 1, 1), new(2026, 12, 1), CancellationToken.None));

        var brapi = new BrapiEquityProvider(Options.Create(new ProviderOptions()));
        Assert.False(brapi.IsEnabled);
        Assert.Equal(ProviderOperationalState.LicenseRestricted, brapi.GovernanceInfo.OperationalState);
        Assert.Empty(await brapi.FetchQuotesAsync(["PETR4"], CancellationToken.None));
    }

    [Fact]
    public void CloudConnectionStringParser_NormalizesNeonPostgresAndUpstashRedis()
    {
        var neon = CloudConnectionStringParser.BuildPostgresConnectionString(
            "postgresql://user%40name:p%40ss@ep-example-pooler.sa-east-1.aws.neon.tech/meridian?sslmode=require");
        Assert.Contains("Host=ep-example-pooler.sa-east-1.aws.neon.tech", neon);
        Assert.Contains("SSL Mode=Require", neon, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No Reset On Close=True", neon, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Max Auto Prepare=0", neon, StringComparison.OrdinalIgnoreCase);

        var redis = CloudConnectionStringParser.BuildRedisConfigurationOptions(
            "rediss://default:secretToken@example.upstash.io:6379/0");
        Assert.True(redis.Ssl);
        Assert.Equal("secretToken", redis.Password);
        Assert.Equal(0, redis.DefaultDatabase);
        Assert.False(redis.AbortOnConnectFail);
    }

    [Fact]
    public void ProviderHealthTracker_TransitionsFromFailuresToRecoveredAndHandlesStale()
    {
        var tracker = new ProviderHealthTracker();
        tracker.RecordCall("bcb-sgs", "error");
        tracker.RecordCall("bcb-sgs", "error");
        var baseline = new ProviderGovernanceInfo(
            "bcb-sgs", "BCB SGS", "economics", ProviderOperationalState.Active,
            false, true, true, "ODbL", "Source: BCB", "https://dadosabertos.bcb.gov.br", "Free", null);

        var failingWithFallback = tracker.Enrich(baseline, DateTimeOffset.UtcNow.AddDays(-10), "2026-12-01");
        Assert.Equal(ProviderHealthStatus.PartiallyOperational, failingWithFallback.HealthStatus);

        var failingWithoutFallback = tracker.Enrich(baseline, null, null);
        Assert.Equal(ProviderHealthStatus.TemporarilyUnavailable, failingWithoutFallback.HealthStatus);

        tracker.RecordCall("bcb-sgs", "ok");
        var recovered = tracker.Enrich(baseline, DateTimeOffset.UtcNow, "2026-12-19");
        Assert.Equal(ProviderHealthStatus.Operational, recovered.HealthStatus);
    }

    private static HttpClient CreateClient(string baseUrl, Func<HttpRequestMessage, HttpResponseMessage> responder) =>
        new(new StubHandler(responder)) { BaseAddress = new Uri(baseUrl) };

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
