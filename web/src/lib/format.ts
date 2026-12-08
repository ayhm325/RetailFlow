export function createNumberFormatter(
  locale: string,
  options?: Intl.NumberFormatOptions,
): Intl.NumberFormat {
  return new Intl.NumberFormat(locale, {
    ...options,
    numberingSystem: 'latn',
  })
}

export function createDateTimeFormatter(
  locale: string,
  options?: Intl.DateTimeFormatOptions,
): Intl.DateTimeFormat {
  return new Intl.DateTimeFormat(locale, {
    ...options,
    numberingSystem: 'latn',
  })
}

export function formatNumber(
  value: number,
  locale: string,
  options?: Intl.NumberFormatOptions,
): string {
  return createNumberFormatter(locale, options).format(value)
}

export function formatPercent(
  value: number,
  locale: string,
  options?: Intl.NumberFormatOptions,
): string {
  return createNumberFormatter(locale, {
    style: 'percent',
    ...options,
  }).format(value)
}

export function formatDateTime(
  value: Date | number,
  locale: string,
  options?: Intl.DateTimeFormatOptions,
): string {
  return createDateTimeFormatter(locale, options).format(value)
}

/**
 * Authoritative currency MinorUnit map synchronized with
 * src/RetailFlow.Infrastructure/Persistence/Configurations/CurrencyConfiguration.cs
 * (SIX Financial Information ISO 4217 List One).
 */
export const BACKEND_CURRENCY_MINOR_UNITS: Readonly<Record<string, number>> = {
  JOD: 3,
  KWD: 3,
  SAR: 2,
  AED: 2,
  USD: 2,
  EUR: 2,
  GBP: 2,
  JPY: 0,
}

export function getCurrencyMinorUnit(currencyCode: string | null | undefined): number | null {
  if (!currencyCode) return null
  const normalized = currencyCode.trim().toUpperCase()
  return Object.prototype.hasOwnProperty.call(BACKEND_CURRENCY_MINOR_UNITS, normalized)
    ? BACKEND_CURRENCY_MINOR_UNITS[normalized]!
    : null
}

/**
 * Formats a monetary decimal using the authoritative Backend MinorUnit configuration
 * and numberingSystem: "latn" (FE-REQ-11). Never infers MinorUnit from browser locale.
 */
export function formatMoneyAmount(
  value: number,
  locale: string,
  currencyCode?: string | null,
): string {
  const minorUnit = getCurrencyMinorUnit(currencyCode)
  if (minorUnit !== null) {
    return createNumberFormatter(locale, {
      minimumFractionDigits: minorUnit,
      maximumFractionDigits: minorUnit,
    }).format(value)
  }
  return createNumberFormatter(locale, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 4,
  }).format(value)
}

/**
 * Validates that a normalized Latin numeric string is a non-negative number
 * whose decimal precision does not exceed the store currency's MinorUnit.
 */
export function hasValidCurrencyPrecision(
  rawValue: string,
  currencyCode?: string | null,
): boolean {
  const trimmed = rawValue.trim()
  if (!/^\d+(\.\d+)?$/.test(trimmed)) return false
  const parts = trimmed.split('.')
  const decimals = parts[1]?.length ?? 0
  const maxDecimals = getCurrencyMinorUnit(currencyCode) ?? 4
  return decimals <= maxDecimals
}

/**
 * Formats a currency fixture using explicit authoritative fraction digits.
 * Does not infer MinorUnit from browser locale (pending backend MinorUnit DTO decision).
 */
export function formatCurrencyFixture(
  value: number,
  locale: string,
  currencyCode: string,
  fractionDigits: number,
): string {
  return createNumberFormatter(locale, {
    style: 'currency',
    currency: currencyCode,
    minimumFractionDigits: fractionDigits,
    maximumFractionDigits: fractionDigits,
  }).format(value)
}

/**
 * Normalizes Arabic-Indic (U+0660..U+0669) and Eastern Arabic-Indic (U+06F0..U+06F9)
 * digits to ASCII 0-9 at numeric input parsing boundaries only.
 */
export function normalizeLatinDigits(input: string): string {
  return input.replace(/[\u0660-\u0669\u06F0-\u06F9]/g, ch => {
    const code = ch.charCodeAt(0)
    const zero = code >= 0x06f0 ? 0x06f0 : 0x0660
    return String(code - zero)
  })
}
