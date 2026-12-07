import { describe, expect, it } from 'vitest'
import {
  BACKEND_CURRENCY_MINOR_UNITS,
  createDateTimeFormatter,
  createNumberFormatter,
  formatCurrencyFixture,
  formatDateTime,
  formatMoneyAmount,
  formatNumber,
  formatPercent,
  getCurrencyMinorUnit,
  hasValidCurrencyPrecision,
  normalizeLatinDigits,
} from '@/lib/format'

const ARABIC_INDIC_REGEX = /[\u0660-\u0669\u06F0-\u06F9]/

describe('FE-REQ-11 Latin-only numeric formatting', () => {
  it('enforces numberingSystem="latn" on number and date formatters', () => {
    const arNum = createNumberFormatter('ar-JO')
    const enNum = createNumberFormatter('en-JO')
    const arDate = createDateTimeFormatter('ar-JO', { dateStyle: 'short' })

    expect(arNum.resolvedOptions().numberingSystem).toBe('latn')
    expect(enNum.resolvedOptions().numberingSystem).toBe('latn')
    expect(arDate.resolvedOptions().numberingSystem).toBe('latn')
  })

  it('formats numbers, percentages, and dates using Latin digits in both Arabic and English', () => {
    const sampleDate = new Date('2026-12-06T10:30:00Z')

    for (const locale of ['ar-JO', 'en-US']) {
      const num = formatNumber(1250.5, locale)
      const pct = formatPercent(0.155, locale, { minimumFractionDigits: 1 })
      const dt = formatDateTime(sampleDate, locale, {
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
      })

      expect(num).not.toMatch(ARABIC_INDIC_REGEX)
      expect(pct).not.toMatch(ARABIC_INDIC_REGEX)
      expect(dt).not.toMatch(ARABIC_INDIC_REGEX)
      expect(num).toMatch(/[0-9]/)
      expect(pct).toMatch(/[0-9]/)
      expect(dt).toMatch(/[0-9]/)
    }
  })

  it('formats currency fixtures using explicit fractionDigits without guessing MinorUnit', () => {
    const jod = formatCurrencyFixture(28.5, 'ar-JO', 'JOD', 3)
    const usd = formatCurrencyFixture(28.5, 'en-US', 'USD', 2)

    expect(jod).not.toMatch(ARABIC_INDIC_REGEX)
    expect(jod).toContain('28')
    expect(jod).toContain('500')
    expect(usd).toContain('28.50')
  })

  it('normalizes Arabic-Indic and Eastern Arabic-Indic digits at the numeric input boundary', () => {
    expect(normalizeLatinDigits('١٢٥.٥٠')).toBe('125.50')
    expect(normalizeLatinDigits('۱۲۳۴۵۶۷۸۹۰')).toBe('1234567890')
    expect(normalizeLatinDigits('SKU-١٢-abc')).toBe('SKU-12-abc')
    expect(normalizeLatinDigits('28.75')).toBe('28.75')
  })

  it('respects authoritative Backend CurrencyConfiguration MinorUnit values across locales', () => {
    expect(BACKEND_CURRENCY_MINOR_UNITS).toMatchObject({
      JOD: 3,
      KWD: 3,
      SAR: 2,
      AED: 2,
      USD: 2,
      EUR: 2,
      GBP: 2,
      JPY: 0,
    })
    expect(getCurrencyMinorUnit('jod')).toBe(3)
    expect(getCurrencyMinorUnit('JPY')).toBe(0)
    expect(getCurrencyMinorUnit('UNKNOWN')).toBeNull()

    expect(formatMoneyAmount(12.5, 'ar-JO', 'JOD')).toBe('12.500')
    expect(formatMoneyAmount(12.5, 'ar-JO', 'USD')).toBe('12.50')
    expect(formatMoneyAmount(1200, 'ar-JO', 'JPY')).toBe('1,200')
    expect(formatMoneyAmount(12.5, 'ar-JO', 'JOD')).not.toMatch(ARABIC_INDIC_REGEX)

    expect(hasValidCurrencyPrecision('12.345', 'JOD')).toBe(true)
    expect(hasValidCurrencyPrecision('12.3456', 'JOD')).toBe(false)
    expect(hasValidCurrencyPrecision('12.34', 'USD')).toBe(true)
    expect(hasValidCurrencyPrecision('12.345', 'USD')).toBe(false)
    expect(hasValidCurrencyPrecision('120', 'JPY')).toBe(true)
    expect(hasValidCurrencyPrecision('120.5', 'JPY')).toBe(false)
  })
})
