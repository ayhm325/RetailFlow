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
