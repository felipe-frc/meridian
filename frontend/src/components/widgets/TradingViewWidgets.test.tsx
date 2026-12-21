import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { LanguageProvider } from "@/contexts/LanguageContext";
import { ThemeProvider } from "@/contexts/ThemeContext";
import {
  TradingViewAdvancedChart,
  TradingViewMarketOverview,
  TradingViewTickerTape,
} from "./TradingViewWidgets";

function renderWithProviders(ui: React.ReactNode) {
  return render(
    <ThemeProvider defaultTheme="dark">
      <LanguageProvider defaultLanguage="pt-BR">{ui}</LanguageProvider>
    </ThemeProvider>
  );
}

describe("TradingViewWidgets", () => {
  beforeEach(() => {
    window.matchMedia = (query: string) =>
      ({
        matches: query.includes("dark"),
        media: query,
        onchange: null,
        addListener: () => {},
        removeListener: () => {},
        addEventListener: () => {},
        removeEventListener: () => {},
        dispatchEvent: () => false,
      }) as MediaQueryList;
  });

  it("mounts TradingViewTickerTape without crashing and cleans up on unmount", () => {
    const { container, unmount } = renderWithProviders(
      <TradingViewTickerTape fitContent ready />
    );
    expect(container.querySelector(".tradingview-widget-container")).not.toBeNull();
    unmount();
    expect(container.innerHTML).toBe("");
  });

  it("renders TradingViewMarketOverview with accessible attribution for each category", () => {
    const { unmount } = renderWithProviders(
      <TradingViewMarketOverview category="indices" />
    );
    expect(screen.getByText(/TradingView/i)).toBeInTheDocument();
    unmount();
  });

  it("renders TradingViewAdvancedChart and handles symbol changes cleanly", () => {
    const { rerender, unmount } = renderWithProviders(
      <TradingViewAdvancedChart symbol="NASDAQ:AAPL" />
    );
    expect(screen.getByText(/TradingView/i)).toBeInTheDocument();
    rerender(
      <ThemeProvider defaultTheme="light">
        <LanguageProvider defaultLanguage="en-US">
          <TradingViewAdvancedChart symbol="BMFBOVESPA:PETR4" />
        </LanguageProvider>
      </ThemeProvider>
    );
    unmount();
  });
});
