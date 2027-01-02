import type { Locale } from './locale'

type PluralForms = Partial<Record<Intl.LDMLPluralRule, string>> & { other: string }

const pluralRulesCache = new Map<string, Intl.PluralRules>()
const numberFormatCache = new Map<string, Intl.NumberFormat>()
const dateTimeFormatCache = new Map<string, Intl.DateTimeFormat>()

function getPluralRules(locale: Locale): Intl.PluralRules {
  let rules = pluralRulesCache.get(locale)
  if (!rules) {
    rules = new Intl.PluralRules(locale)
    pluralRulesCache.set(locale, rules)
  }
  return rules
}

function getNumberFormat(locale: Locale): Intl.NumberFormat {
  let formatter = numberFormatCache.get(locale)
  if (!formatter) {
    formatter = new Intl.NumberFormat(locale)
    numberFormatCache.set(locale, formatter)
  }
  return formatter
}

function getDateTimeFormat(locale: Locale, timeZone?: string): Intl.DateTimeFormat {
  const key = `${locale}|${timeZone ?? ''}`
  let formatter = dateTimeFormatCache.get(key)
  if (!formatter) {
    formatter = new Intl.DateTimeFormat(locale, timeZone
      ? { dateStyle: 'medium', timeStyle: 'short', timeZone }
      : { dateStyle: 'medium', timeStyle: 'short' })
    dateTimeFormatCache.set(key, formatter)
  }
  return formatter
}

export function plural(locale: Locale, count: number, forms: PluralForms): string {
  const rule = getPluralRules(locale).select(count)
  return forms[rule] ?? forms.other
}

export function formatNumber(locale: Locale, value: number): string {
  return getNumberFormat(locale).format(value)
}

export function formatDateTime(locale: Locale, value: string | null | undefined, fallback = '—'): string {
  if (!value) return fallback
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return value
  return getDateTimeFormat(locale).format(date)
}

export function formatDateTimeInTimeZone(
  locale: Locale,
  value: string | null | undefined,
  timeZone: string | null | undefined,
  fallback = '—',
): string {
  if (!value) return fallback
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return value
  const zone = timeZone?.trim()
  if (!zone) return formatDateTime(locale, value, fallback)
  try {
    return getDateTimeFormat(locale, zone).format(date)
  } catch {
    return formatDateTime(locale, value, fallback)
  }
}
