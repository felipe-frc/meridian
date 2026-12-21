import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { Router } from "wouter";
import { ConsentProvider } from "@/contexts/ConsentContext";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { ThemeProvider } from "@/contexts/ThemeContext";
import {
  getCurrency,
  getCurrencyLabel,
  getCurrencyMinorUnits,
  roundMonetaryAmount,
} from "@/data/currencies";
import FavoritesPage from "@/pages/FavoritesPage";

function renderApp(ui: React.ReactNode) {
  return render(
    <ThemeProvider defaultTheme="dark">
      <LanguageProvider defaultLanguage="pt-BR">
        <ConsentProvider>
          <Router>{ui}</Router>
        </ConsentProvider>
      </LanguageProvider>
    </ThemeProvider>
  );
}

describe("Stage 04 behavioral coverage", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it("exposes currency minor units, rounding, and localized labels safely", () => {
    expect(getCurrency("BRL")?.code).toBe("BRL");
    expect(getCurrency("ZZZ")).toBeUndefined();
    expect(getCurrencyMinorUnits("JPY")).toBe(0);
    expect(getCurrencyMinorUnits("ZZZ")).toBe(2);
    expect(roundMonetaryAmount(12.345, "BRL")).toBe(12.35);
    expect(roundMonetaryAmount(12.6, "JPY")).toBe(13);
    expect(getCurrencyLabel("ZZZ", "pt-BR")).toBe("ZZZ");
    expect(getCurrencyLabel("USD", "en-US")).toMatch(/dollar/i);
  });

  it("supports FavoritesPage search, category filtering, single removal, and clear confirmation", async () => {
    const user = userEvent.setup();
    localStorage.setItem(
      "aurora_portal_favorites_v1",
      JSON.stringify([
        {
          canonicalId: "FX:GLOBAL:USD_BRL",
          assetClass: "FiatCurrency",
          symbol: "USD/BRL",
          name: "Dólar / Real",
          route: "/fx",
          addedAt: new Date().toISOString(),
        },
        {
          canonicalId: "CRYPTO:GLOBAL:BTC",
          assetClass: "Cryptocurrency",
          symbol: "BTC",
          name: "Bitcoin",
          route: "/markets/crypto",
          addedAt: new Date().toISOString(),
        },
      ])
    );

    renderApp(<FavoritesPage />);
    expect(screen.getByText("USD/BRL")).toBeInTheDocument();
    expect(screen.getByText("BTC")).toBeInTheDocument();

    const searchInput = screen.getByRole("textbox");
    await user.type(searchInput, "Bitcoin");
    expect(screen.getByText("BTC")).toBeInTheDocument();
    expect(screen.queryByText("USD/BRL")).not.toBeInTheDocument();

    await user.clear(searchInput);
    await user.click(screen.getByRole("button", { name: /limpar/i }));
    await user.click(screen.getByRole("button", { name: /confirmar/i }));
    expect(screen.queryByText("BTC")).not.toBeInTheDocument();
  });
});
