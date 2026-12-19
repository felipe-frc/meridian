import { useId } from "react";
import { Globe2 } from "lucide-react";
import type { ObservatorySnapshot } from "@/types/platform";
import { diverges, ZERO_COLOR, economicScale, indicatorName, observatoryFrequency, observatoryMethodology, observatoryPeriod, observatoryProvider, observatoryUnit, observatoryValue, scaleValue } from "./observatoryFormat";
import { indicatorIcons } from "./observatoryIcons";

export function IndicatorLegend({ snapshot, language, error, activeBand, onBandChange }: { snapshot?: ObservatorySnapshot; language: string; error: boolean; activeBand?: number; onBandChange: (band?: number) => void }) {
  const isPt = language === "pt-BR", definition = snapshot?.indicator;
  const rangeId = useId();
  const Icon = definition ? indicatorIcons[definition.id as keyof typeof indicatorIcons] ?? Globe2 : Globe2;
  const amount = (ratio: number) => observatoryValue({ value: String(scaleValue(snapshot!, ratio)), unit: definition!.unit }, language);
  const scaleLabel = (ratio: number) => new Intl.NumberFormat(language, { notation: "compact", maximumFractionDigits: 2 }).format(scaleValue(snapshot!, ratio));
  const interval = (index: number) => index === 6 ? (isPt ? "0 · Neutro" : "0 · Neutral") : `${amount(index / 6)} – ${amount((index + 1) / 6)}`;
  return <section className="observatory-legend" aria-label={isPt ? "Legenda do indicador" : "Indicator legend"}>
    <div className="observatory-legend-content"><div className="observatory-legend-title"><Icon size={17} aria-hidden="true" /><strong>{definition ? indicatorName(definition, language) : isPt ? "PIB nominal" : "Nominal GDP"}</strong><span>{observatoryUnit(definition?.unit ?? "USD", language)}</span></div>
    {snapshot?.coverage ? <>
      <div className="observatory-scale observatory-scale-labels" aria-label={isPt ? "Faixas do indicador" : "Indicator bands"} onPointerLeave={event => { if (event.pointerType !== "touch") onBandChange(); }} onKeyDown={event => { if (event.key === "Escape") onBandChange(); }}>
        {[...economicScale(snapshot), ...(diverges(snapshot) ? [ZERO_COLOR] : [])].map((color, index) => {
          const bandLabel = index === 6 ? interval(index) : `${scaleLabel(index / 6)} – ${scaleLabel((index + 1) / 6)}`;
          return <button key={color} type="button" aria-label={bandLabel} aria-describedby={activeBand === index ? rangeId : undefined} aria-pressed={activeBand === index} data-muted={activeBand !== undefined && activeBand !== index} onPointerEnter={event => { if (event.pointerType !== "touch") onBandChange(index); }} onFocus={() => onBandChange(index)} onBlur={() => onBandChange()} onClick={() => onBandChange(index)}><i style={{ background: color }} />{bandLabel}</button>;
        })}
      </div>

      <p id={rangeId} hidden={activeBand === undefined} className="observatory-band-range" role="status" aria-hidden={activeBand === undefined}>{activeBand !== undefined && <>{interval(activeBand)} <button type="button" aria-label={isPt ? "Limpar destaque da faixa" : "Clear band highlight"} onClick={() => onBandChange()}>×</button></>}</p>
      <small>{observatoryPeriod(snapshot.earliestPeriod, language)}{snapshot.earliestPeriod !== snapshot.latestPeriod && ` – ${observatoryPeriod(snapshot.latestPeriod, language)}`} · {definition?.scale === "log" ? "Log" : "Linear"}</small>
      <details><summary>{isPt ? "Metodologia e fonte" : "Methodology and source"}</summary>
      <p>{definition?.scale === "log" ? isPt ? "Escala logarítmica" : "Logarithmic scale" : isPt ? "Escala linear · referência em zero" : "Linear scale · zero reference"} · {snapshot.coverage}/{snapshot.eligibleEconomies} {isPt ? "economias" : "economies"}</p>
      <p>{observatoryFrequency(Object.values(snapshot.values)[0]?.frequency ?? "", language)}<br />{observatoryProvider(definition?.providerSlug === "world-bank" ? "World Bank" : "BIS", language)}</p>
      <p>{isPt ? "Períodos podem diferir. Cor não implica melhor resultado." : "Periods may differ. Color does not imply a better outcome."}</p>
<p>{isPt ? "Última observação disponível por economia." : "Latest available observation per economy."} {observatoryMethodology(definition!.id, definition!.methodology, language)}</p><p>{definition?.providerSlug === "world-bank" ? "CC BY 4.0" : "BIS · WS_CBPOL"}</p><p>{isPt ? "Gelo terrestre antártico em tom claro: referência geográfica, sem valor econômico. O Ártico é oceano; não se infere extensão atual de gelo marinho." : "Pale Antarctic land ice is geographical, without economic value. The Arctic is ocean; current sea-ice extent is not inferred."}</p><a href={definition!.sourceUrl} target="_blank" rel="noreferrer">{definition!.sourceCode}</a></details>
    </> : <p role="status">{error ? isPt ? "Snapshot indisponível; geografia preservada." : "Snapshot unavailable; geography preserved." : isPt ? "Aguardando observações verificáveis." : "Awaiting verifiable observations."}</p>}
    </div><p className="observatory-no-data-key"><i aria-hidden="true" />{isPt ? "Sem dados ≠ zero" : "No data ≠ zero"}</p>
  </section>;
}
