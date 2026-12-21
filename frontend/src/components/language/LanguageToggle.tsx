import { useLanguage } from "@/contexts/useLanguage";
import { FlagImage } from "@/components/currency/FlagImage";

export function LanguageToggle() {
  const { language, toggleLanguage, t } = useLanguage();

  const languageLabel = language === "pt-BR" ? "PT" : "EN";

  return (
    <button
      type="button"
      onClick={toggleLanguage}
      className="portal-utility portal-language"
      aria-label={`${languageLabel} — ${t("toggleLanguage")}`}
      title={t("toggleLanguage")}
    >
      <FlagImage countryCode={language === "pt-BR" ? "BR" : "US"} original decorative />
      <span>{languageLabel}</span>
    </button>
  );
}
