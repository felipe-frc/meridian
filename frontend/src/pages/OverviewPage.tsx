import { lazy, Suspense, useCallback, useEffect, useEffectEvent, useLayoutEffect, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSearch, useLocation } from "wouter";
import { FlagImage } from "@/components/currency/FlagImage";
import { Globe2, Maximize, Minimize, ChartNoAxesCombined, ChartCandlestick, LocateFixed, MapPin, Minus, Pause, Play, Plus } from "lucide-react";
import { useLanguage } from "@/contexts/useLanguage";
import { ErrorCard, LoadingCard } from "@/components/portal/StateCards";
import { countryName, indicatorName } from "@/components/observatory/observatoryFormat";
import { CountrySelector } from "@/components/observatory/CountrySelector";
import { IndicatorLegend } from "@/components/observatory/IndicatorLegend";
import { indicatorIcons } from "@/components/observatory/observatoryIcons";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import type { GlobeHandle } from "@/components/observatory/GlobeStage";
import type { GeographicPoint } from "@/components/observatory/observatoryGeography";
import { useObservatoryLocation } from "@/components/observatory/useObservatoryLocation";
import { isPlatformBackendConfigured, platformApi } from "@/services/platformApi";
// Start the route-only engine download alongside geography, not after its response.
const globeModule = import("@/components/observatory/GlobeStage");
const GlobeStage = lazy(() => globeModule.then(m => ({ default: m.GlobeStage })));
const CountryPanel = lazy(() => import("@/components/observatory/CountryPanel").then(m => ({ default: m.CountryPanel })));
const WorldAnalysis = lazy(() => import("@/components/observatory/WorldAnalysis").then(m => ({ default: m.WorldAnalysis })));
const MarketOverview = lazy(() => import("@/components/widgets/TradingViewWidgets").then(m => ({ default: m.TradingViewMarketOverview })));
const views = ["globe", "analysis", "markets"] as const;
const Ticker = lazy(() => import("@/components/widgets/TradingViewWidgets").then(m => ({ default: m.TradingViewTickerTape })));

export default function OverviewPage() {
  const { language } = useLanguage(), isPt = language === "pt-BR";
  const enabled = isPlatformBackendConfigured();
  const [indicator, setIndicator] = useState("gdp"), [selected, setSelected] = useState<string>(), [tab, setTab] = useState("overview");
  const [rotating, setRotating] = useState(true), [closing, setClosing] = useState(false);
  const [locationPoint, setLocationPoint] = useState<GeographicPoint>();
  const [activeBand, setActiveBand] = useState<number>();
  const [view, setView] = useState<typeof views[number]>("globe");
  const [fullscreen, setFullscreen] = useState(false);
  const [screenError, setScreenError] = useState(false);
  const search = useSearch();
  const [, navigate] = useLocation();
  const [sceneReady, setSceneReady] = useState(false);
  const scenePresented = useCallback(() => setSceneReady(true), []);
  const [reducedMotion, setReducedMotion] = useState(() => window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false);
  const globe = useRef<GlobeHandle>(null), leader = useRef<SVGPathElement>(null), panel = useRef<HTMLElement>(null), selector = useRef<HTMLButtonElement>(null);
  const closeTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const root = useRef<HTMLDivElement>(null), ticker = useRef<HTMLDivElement>(null);
  const geography = useQuery({ queryKey: ["observatory", "geography"], queryFn: ({ signal }) => platformApi.getObservatoryGeography(signal), enabled, staleTime: 24 * 3600_000 });
  const snapshot = useQuery({ queryKey: ["observatory", "snapshot", indicator], queryFn: ({ signal }) => platformApi.getObservatorySnapshot(indicator, signal), enabled: enabled && sceneReady && view === "globe", staleTime: 60_000, refetchInterval: query => query.state.data?.coverage === 0 ? 5000 : false });
  const data = snapshot.data;
  const country = geography.data?.countries.find(c => c.iso3 === selected);
  useEffect(() => {
    const media = window.matchMedia?.("(prefers-reduced-motion: reduce)");
    const change = () => setReducedMotion(media?.matches ?? false);
    media?.addEventListener("change", change);
    return () => { media?.removeEventListener("change", change); if (closeTimer.current) clearTimeout(closeTimer.current); };
  }, []);
  const applySelection = (iso3: string, point?: GeographicPoint) => {
    setLocationPoint(point);
    if (closeTimer.current) clearTimeout(closeTimer.current);
    setClosing(false); if (!selected) setTab("overview"); setSelected(iso3);
  };
  const location = useObservatoryLocation(geography.data?.features, applySelection, language);
  const select = (iso3: string) => { location.cancel(); applySelection(iso3); };
  const openResult = useEffectEvent((code: string) => { setView("globe"); setTab("overview"); select(code); });
  useEffect(() => {
    const code = new URLSearchParams(search).get("country");
    if (!code || !geography.data?.countries.some(c => c.iso3 === code)) return;
    openResult(code);
    navigate("/", { replace: true });
  }, [search, geography.data, navigate]);
  useEffect(() => {
    const update = () => setFullscreen(!!document.fullscreenElement);
    document.addEventListener("fullscreenchange", update);
    return () => document.removeEventListener("fullscreenchange", update);
  }, []);
  const toggleScreen = async () => {
    setScreenError(false);
    try {
      if (document.fullscreenElement) await document.exitFullscreen();
      else await document.documentElement.requestFullscreen();
    } catch { setScreenError(true); }
  };
  const close = () => {
    location.cancel(); setLocationPoint(undefined);
    if (closeTimer.current) clearTimeout(closeTimer.current);
    setClosing(true); selector.current?.focus({ preventScroll: true });
    closeTimer.current = setTimeout(() => { setSelected(undefined); setClosing(false); }, reducedMotion ? 0 : 350);
  };
  const restore = () => {
    if (selected) close();
    else { location.cancel(); setLocationPoint(undefined); globe.current?.reset(); }
  };
  useLayoutEffect(() => {
    const element = root.current, tape = ticker.current;
    if (!element || !tape) return;
    let measureFrame = 0;
    const measure = () => {
      const style = getComputedStyle(element), tapeStyle = getComputedStyle(tape);
      const available = (window.visualViewport?.height ?? window.innerHeight) - (element.getBoundingClientRect().top + window.scrollY)
        - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) - tape.getBoundingClientRect().height - parseFloat(tapeStyle.marginTop);
      const height = `${Math.max(180, Math.floor(available))}px`;
      if (element.style.getPropertyValue("--observatory-available-height") !== height) element.style.setProperty("--observatory-available-height", height);
    };
    const scheduleMeasure = () => {
      cancelAnimationFrame(measureFrame);
      measureFrame = requestAnimationFrame(() => { measureFrame = 0; measure(); });
    };
    const observer = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(scheduleMeasure);
    observer?.observe(tape);
    const header = document.querySelector(".portal-header");
    if (header) observer?.observe(header);
    window.addEventListener("resize", scheduleMeasure); window.visualViewport?.addEventListener("resize", scheduleMeasure); measure();
    return () => { observer?.disconnect(); cancelAnimationFrame(measureFrame); window.removeEventListener("resize", scheduleMeasure); window.visualViewport?.removeEventListener("resize", scheduleMeasure); };
  }, []);
  const rotationLabel = isPt ? "Pausar ou retomar rotação" : "Pause or resume rotation";
  return (
    <div ref={root} className="observatory">
      <h1 className="sr-only">{isPt ? "Observatório financeiro global" : "Global financial observatory"}</h1>
      <div className="observatory-view-tabs" role="tablist" aria-label={isPt ? "Visualização da Visão Geral" : "Overview view"}>
        {views.map((id, index) => {
          const label = (isPt ? ["Observatório", "Análise Mundial", "Panorama dos Mercados"] : ["Observatory", "World Analysis", "Market Overview"])[index];
          const Icon = [Globe2, ChartNoAxesCombined, ChartCandlestick][index];
          return <button key={id} id={`observatory-view-${id}`} type="button" role="tab" aria-label={label} title={label}
            aria-selected={view === id} aria-controls={`observatory-view-panel-${id}`} tabIndex={view === id ? 0 : -1}
            onClick={() => setView(id)} onKeyDown={event => {
              if (event.key !== "ArrowRight" && event.key !== "ArrowLeft") return;
              event.preventDefault();
              const next = views[(index + (event.key === "ArrowRight" ? 1 : views.length - 1)) % views.length];
              setView(next);
              document.getElementById("observatory-view-" + next)?.focus();
            }}><Icon size={17} />{(view === id || view !== "globe") && <span>{label}</span>}</button>;
        })}
      </div>
      <div hidden={view !== "globe"} role="tabpanel" id="observatory-view-panel-globe" aria-labelledby="observatory-view-globe" className={`observatory-workspace${country ? " has-country" : ""}`}>
        <div className="observatory-sidebar">
          <div className="observatory-controls" aria-label={isPt ? "Controles do observatório" : "Observatory controls"}>
            <div className="observatory-field"><label id="observatory-indicator-label">{isPt ? "Indicador econômico" : "Economic indicator"}</label>
              <Select value={indicator} onValueChange={value => { setActiveBand(undefined); setIndicator(value); }} disabled={!data}>
                <SelectTrigger unstyled aria-labelledby="observatory-indicator-label" className="observatory-select-trigger"><SelectValue /></SelectTrigger>
                <SelectContent className="observatory-select-menu border-border bg-card text-foreground" viewportClassName="observatory-indicator-options">
                  {(data?.layers ?? [{ id: "gdp", namePt: "PIB nominal", nameEn: "Nominal GDP" }]).map(layer => { const Icon = indicatorIcons[layer.id as keyof typeof indicatorIcons] ?? Globe2; return <SelectItem key={layer.id} value={layer.id} textValue={indicatorName(layer, language)} className="observatory-indicator-option"><Icon size={16} aria-hidden="true" /><span>{indicatorName(layer, language)}</span></SelectItem>; })}
                </SelectContent>
              </Select>
            </div>
            <CountrySelector countries={geography.data?.countries ?? []} selected={selected} language={language} disabled={!geography.data} triggerRef={selector} onSelect={select} />
            {location.message && <p role="status" className="observatory-location-status">{location.message}</p>}
          </div>
          <IndicatorLegend snapshot={data} language={language} error={snapshot.isError} activeBand={activeBand} onBandChange={setActiveBand} />
        </div>
        <div className="observatory-buttons">
<button type="button" onClick={restore} aria-label={isPt ? "Restaurar visão global" : "Restore global view"} title={isPt ? "Restaurar enquadramento e limpar seleção" : "Restore framing and clear selection"}><LocateFixed size={17} /></button>
<button type="button" onClick={() => globe.current?.zoom(0.85)} aria-label={isPt ? "Aproximar globo" : "Zoom in"} title={isPt ? "Aproximar globo" : "Zoom in"}><Plus size={17} /></button>
<button type="button" onClick={() => globe.current?.zoom(1.15)} aria-label={isPt ? "Afastar globo" : "Zoom out"} title={isPt ? "Afastar globo" : "Zoom out"}><Minus size={17} /></button>
<button type="button" onClick={() => setRotating(v => !v)} aria-pressed={rotating && !reducedMotion} aria-label={rotationLabel} title={reducedMotion ? isPt ? "Movimento reduzido ativado no dispositivo" : "Reduced motion enabled on this device" : rotationLabel}>{rotating && !reducedMotion ? <Pause size={17} /> : <Play size={17} />}</button>
<button type="button" onClick={location.locate} disabled={!geography.data || location.status === "locating"} aria-busy={location.status === "locating"} aria-pressed={location.status === "located"} aria-label={isPt ? "Minha localização" : "My location"} title={isPt ? "Usar minha localização com permissão do navegador" : "Use my location with browser permission"}><MapPin size={17} /></button>
          <button type="button" aria-label={isPt ? "Tela cheia" : "Full screen"} aria-pressed={fullscreen} onClick={toggleScreen}>{fullscreen ? <Minimize size={18} /> : <Maximize size={18} />}</button>
          {screenError && <p role="alert">{isPt ? "Tela cheia indisponível" : "Fullscreen unavailable"}</p>}
        </div>
        <div className="observatory-visual">
          {geography.data ? <Suspense fallback={<div className="observatory-loading"><LoadingCard label={isPt ? "Preparando o globo…" : "Preparing the globe…"} /></div>}><GlobeStage active={view === "globe"} onReady={scenePresented} ref={globe} geography={geography.data} snapshot={data} language={language} selected={closing ? undefined : selected} location={locationPoint} rotating={rotating} showCentres={tab === "markets" && !!selected} reducedMotion={reducedMotion} activeBand={activeBand} onSelect={select} leaderRef={leader} /></Suspense>
            : <div className="observatory-loading">{geography.isError ? <ErrorCard message={isPt ? "Geografia indisponível no momento." : "Geography currently unavailable."} onRetry={() => void geography.refetch()} /> : enabled ? <LoadingCard /> : <p role="status">{isPt ? "Observatório indisponível neste ambiente. Os demais módulos continuam acessíveis pela navegação." : "Observatory unavailable in this environment. Other modules remain accessible through navigation."}</p>}</div>}
        </div>
        <svg className="observatory-leader" aria-hidden="true"><path ref={leader} /><circle r="8" /><circle r="4" />{country && <foreignObject width="146" height="74"><span><FlagImage countryCode={country.iso2} original decorative />{countryName(country, language)}</span></foreignObject>}</svg>
        {view === "globe" && country && <Suspense fallback={null}><CountryPanel snapshot={data} country={country} language={language} tab={tab} closing={closing} panelRef={panel} onTab={setTab} onClose={close} /></Suspense>}
      </div>
      {view === "analysis" && <div role="tabpanel" id="observatory-view-panel-analysis" aria-labelledby="observatory-view-analysis" className="observatory-world-analysis"><Suspense fallback={<LoadingCard />}><WorldAnalysis language={language} selected={selected} onSelect={iso3 => { setTab("overview"); select(iso3); setView("globe"); }} /></Suspense></div>}
      {view === "markets" && <div role="tabpanel" id="observatory-view-panel-markets" aria-labelledby="observatory-view-markets" className="observatory-world-analysis">
        <div className="observatory-analysis-grid">{(["indices", "br-equities", "global-equities", "crypto"] as const).map(category =>
          <Suspense key={category} fallback={<LoadingCard />}><MarketOverview category={category} /></Suspense>)}</div>
      </div>}
      <div ref={ticker} className="observatory-ticker"><Suspense fallback={null}><Ticker fitContent ready={sceneReady} /></Suspense></div>
    </div>
  );
}
