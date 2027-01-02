import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { dictionaries, type Dictionary } from './dictionary'
import { formatDateTime, formatDateTimeInTimeZone, formatNumber as formatNumberIntl } from './format'
import { readStoredLocale, setActiveLocale, type Locale } from './locale'

type I18nContextValue = {
  locale: Locale
  setLocale: (locale: Locale) => void
  t: Dictionary
  formatDate: (value: string | null | undefined, fallback?: string) => string
  formatDateInTimeZone: (value: string | null | undefined, timeZone: string | null | undefined, fallback?: string) => string
  formatNumber: (value: number) => string
  statusLabel: (status: string | null | undefined) => string
  ratingLabel: (rating: string | null | undefined) => string
  healthLabel: (health: string | null | undefined) => string
}

const Ctx = createContext<I18nContextValue | null>(null)

function lookup(labels: Record<string, string>, value: string | null | undefined): string {
  if (!value) return ''
  return labels[value] ?? value
}

export function I18nProvider({ children }: { children: ReactNode }) {
  const qc = useQueryClient()
  const [locale, setLocaleState] = useState<Locale>(() => readStoredLocale())

  useEffect(() => {
    document.documentElement.lang = locale
  }, [locale])

  const setLocale = useCallback((next: Locale) => {
    if (next === locale) return
    setActiveLocale(next)
    document.documentElement.lang = next
    setLocaleState(next)
    void qc.invalidateQueries()
  }, [locale, qc])

  const value = useMemo<I18nContextValue>(() => {
    const t = dictionaries[locale]
    return {
      locale,
      setLocale,
      t,
      formatDate: (v, fallback) => formatDateTime(locale, v, fallback),
      formatDateInTimeZone: (v, timeZone, fallback) => formatDateTimeInTimeZone(locale, v, timeZone, fallback),
      formatNumber: (v) => formatNumberIntl(locale, v),
      statusLabel: (v) => lookup(t.status, v),
      ratingLabel: (v) => lookup(t.rating, v),
      healthLabel: (v) => lookup(t.health, v),
    }
  }, [locale, setLocale])

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

export function useI18n() {
  const v = useContext(Ctx)
  if (!v) throw new Error('I18nProvider missing')
  return v
}
