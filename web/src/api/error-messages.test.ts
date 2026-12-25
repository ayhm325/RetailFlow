import { describe, expect, it } from 'vitest';
import { ApiError, ApiRequestTimeoutError } from './client';
import { describeError, getUserFacingErrorMessage } from './error-messages';

describe('describeError', () => {
  it('maps invalid credentials to localized copy without status, code, or trace id', () => {
    const error = new ApiError(401, {
      title: 'Invalid credentials',
      detail: 'Email or password is invalid.',
      traceId: '00-abc-01',
    });

    const ar = describeError(error, true);
    expect(ar.message).toBe('البريد الإلكتروني أو كلمة المرور غير صحيحة. يرجى التحقق والمحاولة مرة أخرى.');
    expect(ar.referenceId).toBeUndefined();
    expect(ar.message).not.toMatch(/401|invalid/i);
    expect(getUserFacingErrorMessage(error, false)).toMatch(/^Incorrect email or password/);
  });

  it('maps known codes case-insensitively', () => {
    const error = new ApiError(400, { code: 'MFA_INVALID_CODE', detail: 'The authentication or recovery code is invalid.' });
    expect(getUserFacingErrorMessage(error, true)).toBe('رمز التحقق غير صحيح. يرجى المحاولة مرة أخرى.');
  });

  it('hides English business detail in Arabic but shows it in English', () => {
    const error = new ApiError(409, { code: 'store_conflict', detail: 'A store with this slug already exists.' });
    expect(getUserFacingErrorMessage(error, true)).toBe('هذه البيانات مستخدمة مسبقاً أو تتعارض مع سجل موجود.');
    expect(getUserFacingErrorMessage(error, false)).toBe('A store with this slug already exists.');
  });

  it('shows Arabic server detail in Arabic', () => {
    const error = new ApiError(400, { code: 'validation_error', detail: 'الاسم مطلوب.' });
    expect(getUserFacingErrorMessage(error, true)).toBe('الاسم مطلوب.');
  });

  it('uses field errors only when readable in the active language', () => {
    const error = new ApiError(400, { title: 'One or more validation errors occurred.', errors: { Email: ['Email is required.', 'Email is too long.'] } });
    expect(describeError(error, true)).toEqual({
      message: 'بعض البيانات المدخلة غير صحيحة. يرجى مراجعتها والمحاولة مرة أخرى.',
      details: [],
      referenceId: undefined,
    });
    expect(describeError(error, false)).toEqual({
      message: 'Email is required.',
      details: ['Email is too long.'],
      referenceId: undefined,
    });
  });

  it('exposes the support reference only for server errors', () => {
    const error = new ApiError(500, { code: 'internal_server_error', detail: 'boom', traceId: 'trace-500' });
    expect(describeError(error, true)).toEqual({
      message: 'حدث خطأ غير متوقع من جهتنا. يرجى المحاولة لاحقاً.',
      details: [],
      referenceId: 'trace-500',
    });
  });

  it('falls back by status when no code or title is known', () => {
    expect(getUserFacingErrorMessage(new ApiError(403), true)).toBe('ليس لديك صلاحية لتنفيذ هذا الإجراء.');
    expect(getUserFacingErrorMessage(new ApiError(412), true)).toBe('تم تعديل هذه البيانات من مكان آخر. حدّث الصفحة ثم حاول مرة أخرى.');
    expect(getUserFacingErrorMessage(new ApiError(503), false)).toMatch(/temporarily unavailable/);
  });

  it('appends retry-after guidance for rate limits', () => {
    const error = new ApiError(429, { code: 'rate_limit_exceeded' }, undefined, 30);
    expect(getUserFacingErrorMessage(error, true)).toContain('30 ثانية');
  });

  it('handles network failures, timeouts, and client-side wrappers', () => {
    expect(getUserFacingErrorMessage(new TypeError('Failed to fetch'), true)).toMatch(/تعذر الاتصال بالخادم/);
    expect(getUserFacingErrorMessage(new ApiRequestTimeoutError(30000), false)).toMatch(/took too long/);
    expect(getUserFacingErrorMessage(new ApiError(0, { detail: 'Failed to fetch' }), false)).toMatch(/Could not reach/);
    expect(getUserFacingErrorMessage(new ApiError(0, undefined, 'تعذر تحميل الجلسة.'), true)).toBe('تعذر تحميل الجلسة.');
    expect(getUserFacingErrorMessage('رسالة جاهزة', true)).toBe('رسالة جاهزة');
    expect(getUserFacingErrorMessage({}, false)).toMatch(/Unable to complete/);
  });
});
