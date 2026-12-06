import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DesignSystemPreview } from './DesignSystemPreview';

const NON_LATIN_DIGITS_RE = /[\u0660-\u0669\u06F0-\u06F9]/;

function collectNonLatinDigitViolations(root: HTMLElement): string[] {
  const violations: string[] = [];

  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  let currentNode = walker.nextNode();
  while (currentNode) {
    const text = currentNode.textContent ?? '';
    if (NON_LATIN_DIGITS_RE.test(text)) {
      violations.push(`textNode: ${text}`);
    }
    currentNode = walker.nextNode();
  }

  const elements = root.querySelectorAll<HTMLElement>('*');
  elements.forEach((el) => {
    for (const attr of ['aria-label', 'title', 'placeholder'] as const) {
      const val = el.getAttribute(attr);
      if (val && NON_LATIN_DIGITS_RE.test(val)) {
        violations.push(`${attr}: ${val}`);
      }
    }
    if (el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement) {
      if (NON_LATIN_DIGITS_RE.test(el.value)) {
        violations.push(`input.value: ${el.value}`);
      }
    }
  });

  return violations;
}

describe('DesignSystemPreview — FE-REQ-11 & Localization', () => {
  it('renders Arabic RTL by default with Latin-only digits across all visible, ARIA, and input surfaces', () => {
    const { container } = render(<DesignSystemPreview />);

    expect(document.documentElement.lang).toBe('ar');
    expect(document.documentElement.dir).toBe('rtl');

    const fmtNumber = document.getElementById('fmtNumber');
    const fmtPercent = document.getElementById('fmtPercent');
    const fmtCurrency = document.getElementById('fmtCurrency');
    const fmtDate = document.getElementById('fmtDate');

    expect(fmtNumber?.textContent).toMatch(/[0-9]/);
    expect(fmtPercent?.textContent).toMatch(/[0-9]/);
    expect(fmtCurrency?.textContent).toMatch(/[0-9]/);
    expect(fmtDate?.textContent).toMatch(/[0-9]/);

    expect(screen.getByText('الكمية (إدخال رقمي بأرقام لاتينية 0-9)')).toBeTruthy();

    expect(collectNonLatinDigitViolations(container)).toEqual([]);
  });

  it('normalizes Arabic-Indic and Persian digits in #previewQty and keeps validation messages Latin-only', () => {
    const { container } = render(<DesignSystemPreview />);

    const qtyInput = document.getElementById('previewQty') as HTMLInputElement;
    expect(qtyInput).toBeTruthy();

    fireEvent.change(qtyInput, { target: { value: '١٢٥' } });
    expect(qtyInput.value).toBe('125');

    fireEvent.change(qtyInput, { target: { value: '۱۲۳abc' } });
    expect(qtyInput.value).toBe('123');

    const skuInput = document.getElementById('previewSku') as HTMLInputElement;
    expect(skuInput).toBeTruthy();
    expect(skuInput.getAttribute('aria-invalid')).toBe('false');

    fireEvent.change(skuInput, { target: { value: 'BAD-123' } });
    expect(skuInput.getAttribute('aria-invalid')).toBe('true');
    expect(screen.getByText('يجب أن يبدأ الرمز بـ SKU-')).toBeTruthy();

    expect(collectNonLatinDigitViolations(container)).toEqual([]);
  });

  it('switches to English LTR and preserves Latin-only digits across all surfaces', () => {
    const { container } = render(<DesignSystemPreview />);

    const langButton = document.getElementById('btnLang') as HTMLButtonElement;
    expect(langButton).toBeTruthy();
    fireEvent.click(langButton);

    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');

    expect(collectNonLatinDigitViolations(container)).toEqual([]);
  });
});
