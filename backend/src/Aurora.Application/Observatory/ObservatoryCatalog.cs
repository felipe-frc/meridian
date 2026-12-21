using System.Text.Json;
using Aurora.Domain.Common;

namespace Aurora.Application.Observatory;

public sealed record ObservatoryIndicator(string Id, string SourceCode, string NamePt, string NameEn,
    string Unit, string Kind, string Scale, string Tab, string ProviderSlug, string SourceUrl,
    string License, string Methodology, bool IsLayer = false)
{
    public string Code(string iso3) => $"OBS_{Id}_{iso3}";
    public string Prefix => $"OBS_{Id}_";
}
public sealed record ObservatoryCountry(string Iso3, string Iso2, string NamePt, string NameEn,
    string Region, string[] Currencies, double Lat, double Lng, bool HasGeometry, bool WorldBank, bool EuroArea);
public sealed record FinancialCentre(string City, string Iso3, string Exchange, string Symbol, double Lat, double Lng, string Source);

public static class ObservatoryCatalog
{
    public const string FxProvider = "Frankfurter/ECB reference";
    public static readonly IReadOnlyList<ObservatoryIndicator> Indicators =
    [
        W("gdp", "NY.GDP.MKTP.CD", "PIB nominal", "Nominal GDP", "USD", "flow", "log", "overview", "Current-price GDP in current USD; national accounts and World Bank estimates; annual, not real GDP.", true),
        W("gdpPerCapita", "NY.GDP.PCAP.CD", "PIB per capita", "GDP per capita", "USD/person", "ratio", "log", "overview", "Current USD per person; annual national accounts and population estimates.", true),
        W("growth", "NY.GDP.MKTP.KD.ZG", "Crescimento real do PIB", "Real GDP growth", "%", "rate", "linear", "overview", "Annual growth of GDP at constant prices; national methodologies may differ.", true),
        W("inflation", "FP.CPI.TOTL.ZG", "Inflação anual (IPC)", "Annual CPI inflation", "%", "rate", "linear", "overview", "Annual consumer-price inflation; not monthly inflation or a national rolling 12-month series.", true),
        W("unemployment", "SL.UEM.TOTL.ZS", "Desemprego (estimativa OIT)", "Unemployment (ILO modelled estimate)", "% labour force", "estimate", "linear", "overview", "ILO modelled estimate, percentage of total labour force; annual.", true),
        W("population", "SP.POP.TOTL", "População", "Population", "persons", "estimate", "log", "overview", "Midyear population estimate; annual."),
        W("debt", "GC.DOD.TOTL.GD.ZS", "Dívida do governo central / PIB", "Central government debt / GDP", "% GDP", "ratio", "linear", "overview", "Central government debt, not consolidated general-government debt; sparse coverage."),
        W("marketCap", "CM.MKT.LCAP.CD", "Capitalização de empresas domésticas listadas", "Listed domestic companies market capitalization", "USD", "stock", "log", "markets", "Listed domestic companies' market capitalization at year-end; excludes investment funds; annual."),
        W("listedCompanies", "CM.MKT.LDOM.NO", "Empresas domésticas listadas", "Listed domestic companies", "companies", "count", "linear", "markets", "Listed domestic companies, not all listings or the count of exchanges; annual."),
        W("fdiIn", "BX.KLT.DINV.CD.WD", "Investimento direto — entradas líquidas", "FDI — net inflows", "USD", "flow", "linear", "flows", "Net inward direct investment over the year; negative disinvestment is legitimate.", true),
        W("fdiOut", "BM.KLT.DINV.CD.WD", "Investimento direto — saídas líquidas", "FDI — net outflows", "USD", "flow", "linear", "flows", "Net outward direct investment over the year; not a stock or a bilateral relationship."),
        W("exports", "NE.EXP.GNFS.CD", "Exportações de bens e serviços", "Exports of goods and services", "USD", "flow", "log", "flows", "Annual exports of goods and services, current USD."),
        W("imports", "NE.IMP.GNFS.CD", "Importações de bens e serviços", "Imports of goods and services", "USD", "flow", "log", "flows", "Annual imports of goods and services, current USD."),
        W("tradeBalance", "NE.RSB.GNFS.CD", "Saldo externo de bens e serviços", "External balance of goods and services", "USD", "flow", "linear", "flows", "Exports minus imports of goods and services in the source national accounts; annual."),
        W("currentAccount", "BN.CAB.XOKA.CD", "Conta corrente", "Current account balance", "USD", "flow", "linear", "flows", "Annual balance of payments current account, current USD; not the trade balance."),
        W("reserves", "FI.RES.TOTL.CD", "Reservas internacionais (incluindo ouro)", "Total reserves (including gold)", "USD", "stock", "log", "flows", "Total reserves including monetary gold; a position, not a capital flow.", true),
        new("policyRate", "WS_CBPOL", "Taxa de política monetária", "Central bank policy rate", "% p.a.", "rate", "linear", "overview", "bis-data", "https://data.bis.org/topics/CBPOL", "BIS permitted use (attribution)", "BIS national policy-rate definitions; euro-area members use the shared D.XM series. Translation is not an official BIS translation; no endorsement is implied.", true),
    ];
    private static ObservatoryIndicator W(string id, string code, string pt, string en, string unit, string kind, string scale, string tab, string method, bool layer = false) =>
        new(id, code, pt, en, unit, kind, scale, tab, "world-bank", $"https://data.worldbank.org/indicator/{code}", "CC BY 4.0", method, layer);
    public static ObservatoryIndicator Require(string id) => Indicators.FirstOrDefault(x => x.Id == id)
        ?? throw new DomainException("invalid_observatory_indicator", "Unsupported observatory indicator.");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public static readonly JsonElement Geography = Load("world-countries.json");
    public static readonly IReadOnlyList<ObservatoryCountry> Countries = Geography.GetProperty("countries").Deserialize<ObservatoryCountry[]>(JsonOptions)!;
    public static readonly IReadOnlyList<FinancialCentre> Centres = Geography.GetProperty("centres").Deserialize<FinancialCentre[]>(JsonOptions)!;
    public static readonly JsonElement Metadata = Load("world-bank-metadata.json");
    public static ObservatoryCountry RequireCountry(string iso3) => Countries.FirstOrDefault(c => string.Equals(c.Iso3, iso3, StringComparison.OrdinalIgnoreCase))
        ?? throw new DomainException("invalid_observatory_country", "Unsupported country or territory.");
    private static JsonElement Load(string name)
    {
        using var stream = typeof(ObservatoryCatalog).Assembly.GetManifestResourceStream($"Aurora.Observatory.{name}")
            ?? throw new InvalidOperationException("Observatory public geographical metadata is missing.");
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.Clone();
    }
}
