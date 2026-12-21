import { type ReactNode, useEffect, useRef, useState } from "react";
import { Link, useLocation } from "wouter";
import {
  ArrowLeftRight,
  BarChart3,
  Calculator,
  Calendar,
  Coins,
  Flame,
  Globe2,
  Menu, ChevronDown, Settings, X,
  Search,
  ShieldCheck,
  Star,
  TrendingUp,
} from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { Wordmark } from "./Wordmark";
import { countryName, filterCountries } from "@/components/observatory/observatoryFormat";
import { FlagImage } from "@/components/currency/FlagImage";
import { LanguageToggle } from "@/components/language/LanguageToggle";
import { ThemeToggle } from "@/components/theme/ThemeToggle";
import { useLanguage } from "@/contexts/useLanguage";
import { useConsent } from "@/contexts/consent";
import { getPortalCopy } from "@/i18n/portalTranslations";
import { trackSpaPageView } from "@/services/analytics";
import { syncDocumentSeo } from "@/utils/seo";
import { isPlatformBackendConfigured, platformApi } from "@/services/platformApi";
import type { SearchableAsset } from "@/types/platform";
import { localizeAssetClass } from "@/utils/financialFormatters";

export function PortalLayout({ children }: { children: ReactNode }) {
  const [location, navigate] = useLocation();
  const { language } = useLanguage();
  const { analyticsGranted, openPreferences } = useConsent();
  const t = getPortalCopy(language);
  const [searchQuery, setSearchQuery] = useState("");
  const [searchResults, setSearchResults] = useState<SearchableAsset[]>([]);
  const pt = language === "pt-BR";
  const [open, setOpen] = useState<"navigation" | "markets" | "search" | "settings" | null>(null);
  const header = useRef<HTMLElement>(null);
  const searchOpen = open === "search";
  const geography = useQuery({
    queryKey: ["observatory", "geography"],
    queryFn: ({ signal }) => platformApi.getObservatoryGeography(signal),
    staleTime: 24 * 3600_000,
    enabled: searchOpen && !!searchQuery.trim() && isPlatformBackendConfigured(),
  });
  const matches = searchOpen && searchQuery.trim() ? filterCountries(geography.data?.countries ?? [], searchQuery, language).slice(0, 6) : [];
  const dismiss = () => { setOpen(null); setSearchQuery(""); setSearchResults([]); };
  useEffect(() => {
    if (!open) return;
    const outside = (event: PointerEvent) => { if (!header.current?.contains(event.target as Node)) dismiss(); };
    document.addEventListener("pointerdown", outside);
    return () => document.removeEventListener("pointerdown", outside);
  }, [open]);

  const navItems = [
    { href: "/", label: t.nav.overview, icon: Globe2 },
    { href: "/fx", label: t.nav.fx, icon: ArrowLeftRight },
    { href: "/economics", label: t.nav.economics, icon: BarChart3 },
    { href: "/calendar", label: t.nav.calendar, icon: Calendar },
    { href: "/calculators", label: t.nav.calculators, icon: Calculator },
  ];
  const markets = [
    { href: "/commodities", label: t.nav.commodities, icon: Flame },
    { href: "/markets/br-equities", label: t.nav.brEquities, icon: TrendingUp },
    { href: "/markets/global-equities", label: t.nav.globalEquities, icon: BarChart3 },
    { href: "/markets/indices", label: t.nav.indices, icon: BarChart3 },
    { href: "/markets/crypto", label: t.nav.crypto, icon: Coins },
  ];

  const routeMeta: Record<string, { title: string; description: string; noindex?: boolean }> = {
    "/": {
      title: t.nav.overview,
      description: pt
        ? "Meridian Earth — observatório financeiro global com indicadores macroeconômicos oficiais de 214 economias."
        : "Meridian Earth — global financial observatory with official macroeconomic indicators across 214 economies.",
    },
    "/fx": {
      title: t.nav.fx,
      description: pt
        ? "Estúdio de câmbio Meridian com taxas oficiais PTAX/BCE, cesta de moedas e séries históricas em dias úteis."
        : "Meridian FX Studio with official PTAX/ECB rates, currency basket, and business-day historical series.",
    },
    "/economics": {
      title: t.nav.economics,
      description: pt
        ? "Indicadores macroeconômicos oficiais do Brasil, EUA e Zona do Euro com proveniência BCB, IBGE, BEA, BLS e Eurostat."
        : "Official macroeconomic indicators for Brazil, US, and Euro Area with BCB, IBGE, BEA, BLS, and Eurostat provenance.",
    },
    "/commodities": {
      title: t.nav.commodities,
      description: pt
        ? "Commodities globais e índices oficiais: petróleo Brent e WTI (EIA), IC-Br (BCB) e World Bank Pink Sheet."
        : "Global commodities and official benchmarks: Brent & WTI crude (EIA), IC-Br (BCB), and World Bank Pink Sheet.",
    },
    "/calendar": {
      title: t.nav.calendar,
      description: pt
        ? "Calendário econômico oficial com divulgações do IBGE e agenda macroeconômica internacional."
        : "Official economic calendar featuring IBGE releases and international macroeconomic schedules.",
    },
    "/calculators": {
      title: t.nav.calculators,
      description: pt
        ? "Calculadoras financeiras decimais auditáveis: IPCA real, juros compostos, renda fixa, rentabilidade real e compras internacionais."
        : "Auditable decimal financial calculators: real IPCA inflation, compound interest, fixed income, real return, and international purchases.",
    },
    "/markets/br-equities": {
      title: t.nav.brEquities,
      description: pt ? "Ações brasileiras (B3) e fundamentos públicos CVM com widgets oficiais TradingView." : "Brazilian equities (B3) and public CVM fundamentals with official TradingView widgets.",
    },
    "/markets/global-equities": {
      title: t.nav.globalEquities,
      description: pt ? "Ações globais e fundamentos oficiais SEC EDGAR com widgets TradingView." : "Global equities and official SEC EDGAR fundamentals with TradingView widgets.",
    },
    "/markets/indices": {
      title: t.nav.indices,
      description: pt ? "Índices de mercado oficiais e referências indicativas CFD via TradingView." : "Official market indices and indicative CFD references via TradingView.",
    },
    "/markets/crypto": {
      title: t.nav.crypto,
      description: pt ? "Criptomoedas com métricas oficiais Coin Metrics Community e gráficos TradingView." : "Cryptocurrencies with Coin Metrics Community data and TradingView charts.",
    },
    "/favorites": {
      title: t.nav.favorites,
      description: pt ? "Seus ativos, moedas e indicadores favoritos salvos localmente no navegador." : "Your favorite assets, currencies, and indicators saved locally in your browser.",
      noindex: true,
    },
    "/sources": {
      title: pt ? "Fontes e Licenças" : "Sources & Licenses",
      description: pt ? "Governança, licenças, atribuições e saúde operacional de todos os provedores de dados do Meridian." : "Governance, licenses, attributions, and live operational health of all Meridian data providers.",
    },
    "/privacy": {
      title: pt ? "Política de Privacidade e Cookies" : "Privacy & Cookie Policy",
      description: pt ? "Política de Privacidade, LGPD, armazenamento local e preferências de cookies do Meridian." : "Meridian Privacy Policy, LGPD compliance, local storage inventory, and cookie preferences.",
    },
    "/terms": {
      title: pt ? "Termos de Uso" : "Terms of Use",
      description: pt ? "Termos de Uso, avisos regulatórios (CVM) e transparência financeira do Meridian." : "Meridian Terms of Use, regulatory notices, and financial transparency disclosures.",
    },
  };
  const activeMeta = routeMeta[location] ?? {
    title: "404",
    description: pt ? "Página não encontrada no Meridian." : "Page not found on Meridian.",
    noindex: true,
  };

  useEffect(() => {
    syncDocumentSeo({
      title: activeMeta.title,
      description: activeMeta.description,
      language,
      pathname: location,
      noindex: activeMeta.noindex,
    });
    trackSpaPageView(location, analyticsGranted);
  }, [activeMeta.title, activeMeta.description, activeMeta.noindex, language, location, analyticsGranted]);

  useEffect(() => {
    const trimmed = searchQuery.trim();
    if (!trimmed || !isPlatformBackendConfigured()) {
      return;
    }

    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      platformApi
        .searchAssets(trimmed, undefined, 10, controller.signal)
        .then(items => { if (!controller.signal.aborted) setSearchResults(items); })
        .catch(() => { if (!controller.signal.aborted) setSearchResults([]); });
    }, 220);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [searchQuery]);

  const resolveAssetRoute = (asset: SearchableAsset) => {
    switch (asset.assetClass) {
      case "FiatCurrency":
        return "/fx";
      case "EconomicIndicator":
        return "/economics";
      case "Commodity":
        return "/commodities";
      case "Cryptocurrency":
        return "/markets/crypto";
      case "MarketIndex":
        return "/markets/indices";
      case "Equity":
        return asset.market === "US" || asset.canonicalId.startsWith("EQ:US:")
          ? "/markets/global-equities"
          : "/markets/br-equities";
      default:
        return "/markets/br-equities";
    }
  };

  const navLink = ({ href, icon: Icon, label }: typeof navItems[number] | typeof markets[number]) => (
    <Link key={href} href={href} aria-current={location === href ? "page" : undefined} className="portal-nav-link" onClick={dismiss}>
      <Icon size={18} aria-hidden="true" />{label}
    </Link>
  );
  return (
    <div className="portal-shell">
      <a href="#main-content" className="skip-link">{language === "pt-BR" ? "Pular para o conteúdo" : "Skip to content"}</a>
      <header ref={header} className="portal-header" onBlur={e => {
        if (e.relatedTarget && !e.currentTarget.contains(e.relatedTarget)) dismiss();
      }} onKeyDown={event => {
        if (event.key === "Escape" && open) {
          const trigger = header.current?.querySelector<HTMLButtonElement>('[data-toggle="' + open + '"]');
          if (open === "markets" && window.innerWidth < 1100) setOpen("navigation");
          else dismiss();
          trigger?.focus();
        }
      }}>
        <div className="portal-topbar">
          <Link href="/" className="portal-logo" onClick={dismiss}><span className="sr-only">Meridian — Global Financial Intelligence</span><Wordmark /></Link>
          <button className="portal-utility portal-menu" data-toggle="navigation" aria-expanded={open === "navigation" || open === "markets"} aria-label={pt ? "Navegação" : "Navigation"} onClick={() => setOpen(open === "navigation" || open === "markets" ? null : "navigation")}>{open === "navigation" || open === "markets" ? <X /> : <Menu />}</button>
          <nav aria-label={pt ? "Navegação do portal" : "Portal navigation"} className="portal-nav-items" data-open={open === "navigation" || open === "markets"}>
            {navItems.slice(0, 3).map(navLink)}
            <div className="portal-markets">
              <button className="portal-nav-link" data-toggle="markets" data-active={markets.some(m => location === m.href)} aria-haspopup="menu" aria-expanded={open === "markets"} onClick={() => setOpen(open === "markets" ? "navigation" : "markets")}><TrendingUp size={18} aria-hidden="true" />{pt ? "Mercados" : "Markets"}<ChevronDown size={14} aria-hidden="true" /></button>
              {open === "markets" && <div className="portal-popover">{markets.map(navLink)}</div>}
            </div>
            {navItems.slice(3).map(navLink)}
          </nav>
          <div className="portal-utilities">
            <button className="portal-utility" data-toggle="search" aria-label={pt ? "Busca global" : "Global search"} aria-expanded={searchOpen} onClick={() => searchOpen ? dismiss() : setOpen("search")}><Search size={20} aria-hidden="true" /></button>
            {searchOpen && <div className="portal-search portal-popover">
            <div className="relative flex items-center">
              <Search className="pointer-events-none absolute left-3 h-4 w-4 text-muted-foreground" />
              <input
                autoFocus type="search"
                value={searchQuery}
                onChange={(e) => {
                  const next = e.target.value;
                  setSearchQuery(next);
                  setSearchResults([]);
                }}
                placeholder={t.searchPlaceholder}
                aria-label={t.searchPlaceholder}
                className="portal-search-input"
                aria-controls={searchOpen && searchQuery.trim() ? "portal-search-results" : undefined}
              />
            </div>

            {searchOpen && searchQuery.trim().length > 0 && (
              <div
                id="portal-search-results"
                role="region"
                aria-label={language === "pt-BR" ? "Resultados da pesquisa" : "Search results"}
                className="mt-2 max-h-[55dvh] overflow-y-auto"
              >
                {matches.map(c => <button className="portal-nav-link" key={c.iso3} onClick={() => {
                  dismiss();
                  navigate("/?country=" + c.iso3);
                }}><FlagImage original decorative countryCode={c.iso2} />{countryName(c, language)} · {c.iso3}</button>)}
                {searchResults.length === 0 && !matches.length ? (
                  <p className="p-3 text-xs text-muted-foreground">{t.searchEmpty}</p>
                ) : (
                  searchResults.map((asset) => (
                    <button
                      key={asset.canonicalId}
                      type="button"
                      onMouseDown={(e) => e.preventDefault()}
                      onClick={() => {
                        dismiss();
                        navigate(resolveAssetRoute(asset));
                      }}
                      className="flex w-full items-center justify-between gap-2 rounded-lg px-3 py-2 text-left text-xs hover:bg-accent"
                    >
                      <div>
                        <p className="font-semibold text-foreground">
                          {asset.symbol} · {asset.names[language] ?? asset.names["en-US"] ?? asset.symbol}
                        </p>
                        <p className="text-xs text-muted-foreground">
                          {asset.canonicalId} · {asset.provider}
                        </p>
                      </div>
                      <span
                        className={`rounded-full px-2 py-0.5 text-xs font-medium ${asset.isAvailable
                            ? "bg-emerald-500/15 text-emerald-800 dark:text-emerald-300"
                            : "bg-amber-500/15 text-amber-800 dark:text-amber-300"
                          }`}
                      >
                        {localizeAssetClass(asset.assetClass, language)}
                      </span>
                    </button>
                  ))
                )}
              </div>
            )}
            </div>}
            <Link href="/favorites" className="portal-utility" onClick={dismiss} aria-label={t.nav.favorites}><Star size={20} aria-hidden="true" /></Link>
            <LanguageToggle />
            <ThemeToggle />
            <button className="portal-utility" data-toggle="settings" aria-haspopup="dialog" aria-expanded={open === "settings"} aria-label={pt ? "Configurações" : "Settings"} onClick={() => setOpen(open === "settings" ? null : "settings")}><Settings size={20} aria-hidden="true" /></button>
            {open === "settings" && <section className="portal-popover portal-preferences">
              <h2>{pt ? "Configurações" : "Settings"}</h2>
              <div>{pt ? "Idioma" : "Language"}<LanguageToggle /></div>
              <div>{pt ? "Aparência" : "Appearance"}<ThemeToggle /></div>
              <Link className="portal-nav-link" href="/sources" onClick={dismiss}><ShieldCheck size={18} aria-hidden="true" />{pt ? "Fontes e licenças" : "Sources and licenses"}</Link>
              <Link className="portal-nav-link" href="/privacy" onClick={dismiss}><ShieldCheck size={18} aria-hidden="true" />{pt ? "Privacidade e LGPD" : "Privacy & LGPD"}</Link>
              <Link className="portal-nav-link" href="/terms" onClick={dismiss}><ShieldCheck size={18} aria-hidden="true" />{pt ? "Termos de uso" : "Terms of use"}</Link>
              <button type="button" className="portal-nav-link w-full text-left" onClick={() => { dismiss(); openPreferences(); }}>
                {pt ? "Preferências de cookies" : "Cookie preferences"}
              </button>
            </section>}
          </div>
        </div>
      </header>

      <main id="main-content" className={location === "/" ? "observatory-main" : "portal-container portal-main"}>{children}</main>

      {location !== "/" && <footer className="portal-footer">
        <div className="portal-container portal-footer-content">
          <p>
            © {new Date().getFullYear()} Meridian ·{" "}
            {language === "pt-BR"
              ? "Portal público de inteligência financeira — dados oficiais com proveniência verificável."
              : "Public financial intelligence portal — verifiable official data with provenance."}
          </p>
          <div className="flex flex-wrap items-center gap-4">
            <Link href="/sources" className="portal-section-link">
              {language === "pt-BR" ? "Fontes, licenças & metodologia" : "Sources, licenses & methodology"}
            </Link>
            <Link href="/privacy" className="portal-section-link">
              {language === "pt-BR" ? "Privacidade & Cookies" : "Privacy & Cookies"}
            </Link>
            <Link href="/terms" className="portal-section-link">
              {language === "pt-BR" ? "Termos de Uso" : "Terms of Use"}
            </Link>
            <button type="button" onClick={openPreferences} className="portal-section-link">
              {language === "pt-BR" ? "Preferências de privacidade" : "Privacy preferences"}
            </button>
          </div>
        </div>
      </footer>}
    </div>
  );
}
