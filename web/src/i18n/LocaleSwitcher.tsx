import { useI18n } from './I18nContext'
import { LOCALES } from './locale'

export default function LocaleSwitcher() {
  const { locale, setLocale, t } = useI18n()
  return (
    <div
      className="inline-flex rounded border border-slate-700 overflow-hidden text-xs"
      role="group"
      aria-label={t.language.label}
    >
      {LOCALES.map((l) => (
        <button
          key={l}
          type="button"
          onClick={() => setLocale(l)}
          aria-pressed={locale === l}
          className={`px-2 py-1 ${locale === l ? 'bg-indigo-600 text-white' : 'bg-slate-800 text-slate-300 hover:bg-slate-700'}`}
        >
          {t.language[l]}
        </button>
      ))}
    </div>
  )
}
