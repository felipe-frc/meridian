import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Router } from "wouter";
import { ConsentProvider } from "@/contexts/ConsentContext";
import { useConsent } from "@/contexts/consent";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { ThemeProvider } from "@/contexts/ThemeContext";
import { ConsentControls } from "@/components/privacy/ConsentControls";
import CalculatorsPage from "@/pages/CalculatorsPage";
import CalendarPage from "@/pages/CalendarPage";
import SourcesPage from "@/pages/SourcesPage";
import * as platformApiModule from "@/services/platformApi";

function renderPage(ui: React.ReactNode, language: "pt-BR" | "en-US" = "pt-BR") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <ThemeProvider defaultTheme="dark">
        <LanguageProvider defaultLanguage={language}>
          <ConsentProvider>
            <Router>{ui}</Router>
          </ConsentProvider>
        </LanguageProvider>
      </ThemeProvider>
    </QueryClientProvider>
  );
}

function ConsentOpener() {
  const { openPreferences } = useConsent();
  return (
    <>
      <button type="button" onClick={openPreferences}>Open privacy</button>
      <ConsentControls />
    </>
  );
}

describe("Final hardening behavioral coverage", () => {
  beforeEach(() => {
    localStorage.clear();
    vi.spyOn(platformApiModule, "isPlatformBackendConfigured").mockReturnValue(true);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("validates IPCA calculator inputs, handles errors, and exercises fixed income variants", async () => {
    const user = userEvent.setup();
    vi.spyOn(platformApiModule.platformApi, "getEconomicIndicators").mockResolvedValue([
      {
        code: "BR_IPCA_MONTHLY",
        sourceSeriesCode: "433",
        country: "BR",
        names: { "pt-BR": "IPCA Mensal", "en-US": "Monthly IPCA" },
        unit: "%",
        frequency: "monthly",
        value: "0.42",
        referenceDate: "2026-10-01",
        ingestedAtUtc: "2026-11-10T12:00:00Z",
        provider: "BCB/SGS",
        attribution: "Fonte: BCB",
      },
    ]);
    vi.spyOn(platformApiModule.platformApi, "calculateRealReturn").mockRejectedValue(new Error("API unavailable"));
    vi.spyOn(platformApiModule.platformApi, "calculateInternationalPurchase").mockResolvedValue({
      foreignCurrency: "EUR",
      targetCurrency: "BRL",
      foreignAmount: "100.00",
      baseExchangeRate: "6.100000",
      spreadPercent: "4",
      effectiveRateWithSpread: "6.344000",
      baseConvertedAmount: "610.00",
      spreadCost: "24.40",
      feeCost: "0.00",
      taxPercent: "3.50",
      taxCost: "22.20",
      totalCost: "656.60",
      allInEffectiveRate: "6.566000",
      methodologyNote: "Estimated",
    });

    renderPage(<CalculatorsPage />, "en-US");

    // Fixed income: InflationLinked + Custom tax fields
    await user.click(screen.getByRole("tab", { name: /Fixed Income/i }));
    const selects = screen.getAllByRole("combobox");
    const productSelect = selects.find((el) => el.querySelector("option[value='InflationLinked']"));
    const taxSelect = selects.find((el) => el.querySelector("option[value='Custom']"));
    expect(productSelect).toBeTruthy();
    expect(taxSelect).toBeTruthy();
    await user.selectOptions(productSelect!, "InflationLinked");
    await user.selectOptions(taxSelect!, "Custom");
    expect(screen.getByDisplayValue("15")).toBeInTheDocument();

    // IPCA validation: invalid amount, invalid date, inverted range
    await user.click(screen.getByRole("tab", { name: /Inflation/i }));
    const amountInput = screen.getByLabelText(/Original amount/i);
    await user.clear(amountInput);
    await user.type(amountInput, "-5");
    await user.click(screen.getByRole("button", { name: /Calculate/i }));
    expect(await screen.findByText(/Enter a positive original amount/i)).toBeInTheDocument();

    await user.clear(amountInput);
    await user.type(amountInput, "1000");
    const startInput = screen.getByLabelText(/Start date/i);
    await user.clear(startInput);
    await user.type(startInput, "bad-date");
    await user.click(screen.getByRole("button", { name: /Calculate/i }));
    expect(await screen.findByText(/ISO format YYYY-MM-DD/i)).toBeInTheDocument();

    await user.clear(startInput);
    await user.type(startInput, "2029-01-01");
    await user.click(screen.getByRole("button", { name: /Calculate/i }));
    expect(await screen.findByText(/cannot be later than end date/i)).toBeInTheDocument();

    // Real Return API error surface
    await user.click(screen.getByRole("tab", { name: /Real Return/i }));
    await user.click(screen.getByRole("button", { name: /Calculate/i }));
    expect(await screen.findByText("API unavailable")).toBeInTheDocument();

    // International Purchase currency change + result rendering
    await user.click(screen.getByRole("tab", { name: /International/i }));
    await user.selectOptions(screen.getByRole("combobox"), "EUR");
    await user.click(screen.getByRole("button", { name: /Calculate/i }));
    expect(await screen.findByText(/656\.60/)).toBeInTheDocument();
  });

  it("handles CalendarPage empty, error, retry, and scope/source filter changes", async () => {
    const user = userEvent.setup();
    const spy = vi.spyOn(platformApiModule.platformApi, "getCalendarEvents")
      .mockRejectedValueOnce(new Error("Calendar down"))
      .mockResolvedValue({
        from: "2026-11-01",
        to: "2027-02-01",
        page: 1,
        pageSize: 100,
        totalItems: 0,
        items: [],
      });

    renderPage(<CalendarPage />, "en-US");
    expect(await screen.findByText("Calendar down")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /Retry|Try again/i }));
    await waitFor(() => expect(spy).toHaveBeenCalledTimes(2));

    const selects = screen.getAllByRole("combobox");
    for (const sel of selects) {
      if (sel.querySelector("option[value='past']")) {
        await user.selectOptions(sel, "past");
      } else if (sel.querySelector("option[value='IBGE']")) {
        await user.selectOptions(sel, "IBGE");
      } else if (sel.querySelector("option[value='UTC']")) {
        await user.selectOptions(sel, "UTC");
      }
    }
    await waitFor(() => expect(spy.mock.calls.length).toBeGreaterThanOrEqual(3));
  });

  it("renders SourcesPage health badge variants, freshness states, and error recovery", async () => {
    const user = userEvent.setup();
    const spy = vi.spyOn(platformApiModule.platformApi, "getProviders")
      .mockRejectedValueOnce(new Error("Registry error"))
      .mockResolvedValue([
        {
          slug: "bcb-sgs",
          displayName: "BCB SGS",
          category: "economics",
          operationalState: "Active",
          configurationState: "Enabled",
          healthStatus: "Operational",
          freshnessState: "fresh",
          requiresApiKey: false,
          allowsPublicDisplay: true,
          allowsRedistribution: true,
          licenseSummary: "ODbL 1.0",
          attributionText: "Banco Central",
          documentationUrl: "https://dadosabertos.bcb.gov.br",
          rateLimitSummary: "Free",
          lastSuccessAtUtc: "2026-12-19T12:00:00Z",
        },
        {
          slug: "world-bank",
          displayName: "World Bank",
          category: "economics",
          operationalState: "Degraded",
          configurationState: "Enabled",
          healthStatus: "StaleData",
          freshnessState: "stale",
          requiresApiKey: false,
          allowsPublicDisplay: true,
          allowsRedistribution: true,
          licenseSummary: "CC BY 4.0",
          attributionText: "World Bank",
          documentationUrl: "https://data.worldbank.org",
          rateLimitSummary: "Free",
        },
        {
          slug: "ecb-data",
          displayName: "ECB Data",
          category: "economics",
          operationalState: "Degraded",
          configurationState: "Enabled",
          healthStatus: "TemporarilyUnavailable",
          freshnessState: "unavailable",
          requiresApiKey: false,
          allowsPublicDisplay: true,
          allowsRedistribution: true,
          licenseSummary: "Open Data",
          attributionText: "ECB",
          documentationUrl: "https://data.ecb.europa.eu",
          rateLimitSummary: "Free",
        },
        {
          slug: "coingecko",
          displayName: "CoinGecko Demo",
          category: "crypto",
          operationalState: "LicenseRestricted",
          configurationState: "LicenseRestricted",
          healthStatus: "NotYetValidated",
          freshnessState: "not_applicable",
          requiresApiKey: true,
          allowsPublicDisplay: false,
          allowsRedistribution: false,
          licenseSummary: "Demo",
          attributionText: "CoinGecko",
          documentationUrl: "https://coingecko.com",
          rateLimitSummary: "Restricted",
        },
      ]);

    renderPage(<SourcesPage />, "en-US");
    expect(await screen.findByText("Registry error")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /Retry|Try again/i }));
    await waitFor(() => expect(spy).toHaveBeenCalledTimes(2));

    expect(await screen.findByText("BCB SGS")).toBeInTheDocument();
    expect(screen.getAllByText("World Bank").length).toBeGreaterThanOrEqual(1);
    expect(screen.getByText("ECB Data")).toBeInTheDocument();
    expect(screen.getByText("CoinGecko Demo")).toBeInTheDocument();
  });

  it("supports ConsentControls preferences dialog, local storage clearing, and Escape closing", async () => {
    const user = userEvent.setup();
    renderPage(<ConsentOpener />, "en-US");

    await user.click(screen.getByRole("button", { name: "Open privacy" }));
    expect(screen.getByRole("dialog")).toBeInTheDocument();

    // Clear local data
    await user.click(screen.getByRole("button", { name: /Clear|Remove/i }));
    expect(await screen.findByText(/local record\(s\) removed|No local records/i)).toBeInTheDocument();

    // Escape closes dialog
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    // Clear with existing localStorage item
    localStorage.setItem("aurora_portal_favorites_v1", "[]");
    await user.click(screen.getByRole("button", { name: "Open privacy" }));
    await user.click(screen.getByRole("button", { name: /Clear|Remove/i }));
    expect(await screen.findByText(/local record\(s\) removed/i)).toBeInTheDocument();
  });
});
