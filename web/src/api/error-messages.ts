import { ApiError, ApiRequestTimeoutError } from './client';

/** Bilingual, user-facing copy. Never contains HTTP statuses, error codes, or raw server text. */
type Copy = readonly [ar: string, en: string];

export interface UserFacingError {
  message: string;
  /** Specific server-provided details, only when they are readable in the active language. */
  details: string[];
  /** Support reference, exposed only for server-side failures. */
  referenceId?: string;
}

const VALIDATION: Copy = [
  'بعض البيانات المدخلة غير صحيحة. يرجى مراجعتها والمحاولة مرة أخرى.',
  'Some of the information entered is invalid. Please review it and try again.',
];
const DUPLICATE: Copy = [
  'هذه البيانات مستخدمة مسبقاً أو تتعارض مع سجل موجود.',
  'This information is already in use or conflicts with an existing record.',
];
const CONCURRENCY: Copy = [
  'تم تعديل هذه البيانات من مكان آخر. حدّث الصفحة ثم حاول مرة أخرى.',
  'This data was changed elsewhere. Refresh the page and try again.',
];
const PAYLOAD_MISMATCH: Copy = [
  'تغيّرت تفاصيل الطلب أثناء الإرسال. يرجى المراجعة والمحاولة مرة أخرى.',
  'The request details changed while it was being sent. Please review and try again.',
];
const SESSION_EXPIRED: Copy = [
  'انتهت جلستك. يرجى تسجيل الدخول مرة أخرى.',
  'Your session has ended. Please sign in again.',
];
const INVALID_CREDENTIALS: Copy = [
  'البريد الإلكتروني أو كلمة المرور غير صحيحة. يرجى التحقق والمحاولة مرة أخرى.',
  'Incorrect email or password. Please check your credentials and try again.',
];
const INVALID_MFA_CODE: Copy = [
  'رمز التحقق غير صحيح. يرجى المحاولة مرة أخرى.',
  'The verification code is incorrect. Please try again.',
];
const MFA_REQUIRED: Copy = [
  'أدخل رمز المصادقة الثنائية الصحيح للمتابعة.',
  'Enter a valid two-factor authentication code to continue.',
];
const MFA_CHALLENGE_EXPIRED: Copy = [
  'انتهت صلاحية خطوة التحقق. يرجى تسجيل الدخول من جديد.',
  'The verification step has expired. Please sign in again.',
];
const MFA_LOCKED: Copy = [
  'تم إيقاف التحقق مؤقتاً بسبب كثرة المحاولات الخاطئة. يرجى المحاولة لاحقاً.',
  'Verification is temporarily locked after too many incorrect attempts. Please try again later.',
];
const TENANT_MISMATCH: Copy = [
  'هذه الجلسة لا تخص هذا المتجر. يرجى تسجيل الدخول إلى المتجر الصحيح.',
  'This session does not belong to this store. Please sign in to the correct store.',
];
const FORBIDDEN: Copy = [
  'ليس لديك صلاحية لتنفيذ هذا الإجراء.',
  'You do not have permission to perform this action.',
];
const NOT_FOUND: Copy = [
  'العنصر المطلوب غير موجود أو لم يعد متاحاً.',
  'The requested item was not found or is no longer available.',
];
const CONFLICT: Copy = [
  'تعذر تنفيذ العملية لتعارضها مع البيانات الحالية. حدّث الصفحة وحاول مرة أخرى.',
  'The action conflicts with the current data. Refresh the page and try again.',
];
const PRODUCT_UNAVAILABLE: Copy = ['هذا المنتج غير متاح حالياً.', 'This product is currently unavailable.'];
const OUT_OF_STOCK: Copy = [
  'عذراً، الكمية المطلوبة غير متوفرة حالياً.',
  'Sorry, the requested quantity is not currently available.',
];
const RATE_LIMITED: Copy = [
  'عدد المحاولات كبير. يرجى الانتظار قليلاً ثم المحاولة مرة أخرى.',
  'Too many attempts. Please wait a moment and try again.',
];
const PAYLOAD_TOO_LARGE: Copy = [
  'حجم الملف أو البيانات المرسلة كبير جداً.',
  'The file or submitted data is too large.',
];
const UNSUPPORTED_MEDIA: Copy = ['نوع الملف غير مدعوم.', 'This file type is not supported.'];
const UNAVAILABLE: Copy = [
  'الخدمة غير متاحة مؤقتاً. يرجى المحاولة بعد قليل.',
  'The service is temporarily unavailable. Please try again shortly.',
];
const SERVER_ERROR: Copy = [
  'حدث خطأ غير متوقع من جهتنا. يرجى المحاولة لاحقاً.',
  'Something went wrong on our side. Please try again later.',
];
const NETWORK: Copy = [
  'تعذر الاتصال بالخادم. تحقق من اتصالك بالإنترنت وحاول مرة أخرى.',
  'Could not reach the server. Check your internet connection and try again.',
];
const TIMEOUT: Copy = [
  'استغرق الطلب وقتاً أطول من المتوقع. يرجى المحاولة مرة أخرى.',
  'The request took too long. Please try again.',
];
const GENERIC: Copy = [
  'تعذر إتمام العملية حالياً. يرجى المحاولة مرة أخرى.',
  'Unable to complete the request right now. Please try again.',
];

/** Keyed by the lower-cased ProblemDetails `code` extension emitted by the API. */
const CODE_COPY: Record<string, Copy> = {
  validation_error: VALIDATION,
  checkout_validation_failed: VALIDATION,
  bad_request: VALIDATION,
  identity_conflict: DUPLICATE,
  store_conflict: DUPLICATE,
  unique_constraint_conflict: DUPLICATE,
  concurrency_conflict: CONCURRENCY,
  cart_concurrency_conflict: CONCURRENCY,
  checkout_concurrency_conflict: CONCURRENCY,
  inventory_concurrency_conflict: CONCURRENCY,
  order_concurrency_conflict: CONCURRENCY,
  order_precondition_failed: CONCURRENCY,
  precondition_required: CONCURRENCY,
  invalid_if_match_header: CONCURRENCY,
  checkout_concurrent_in_flight: [
    'طلبك قيد المعالجة بالفعل. يرجى الانتظار لحظات.',
    'Your order is already being processed. Please wait a moment.',
  ],
  checkout_payload_mismatch: PAYLOAD_MISMATCH,
  idempotency_payload_mismatch: PAYLOAD_MISMATCH,
  order_retry_payload_mismatch: PAYLOAD_MISMATCH,
  checkout_business_rule_failed: [
    'تعذر إتمام الطلب. يرجى مراجعة السلة والمحاولة مرة أخرى.',
    'The order could not be completed. Please review your cart and try again.',
  ],
  out_of_stock: OUT_OF_STOCK,
  inventory_reservation_conflict: OUT_OF_STOCK,
  product_unavailable: PRODUCT_UNAVAILABLE,
  order_state_conflict: [
    'لا يمكن تنفيذ هذا الإجراء على الطلب في حالته الحالية.',
    'This action is not available for the order in its current state.',
  ],
  inventory_count_lock_active: [
    'المخزون مقفل مؤقتاً بسبب عملية جرد جارية. يرجى المحاولة لاحقاً.',
    'Inventory is temporarily locked by an active stock count. Please try again later.',
  ],
  rate_limit_exceeded: RATE_LIMITED,
  rate_limit_unavailable: UNAVAILABLE,
  password_screening_unavailable: UNAVAILABLE,
  service_unavailable: UNAVAILABLE,
  internal_server_error: SERVER_ERROR,
  payload_too_large: PAYLOAD_TOO_LARGE,
  unsupported_media_type: UNSUPPORTED_MEDIA,
  tenant_mismatch: TENANT_MISMATCH,
  session_invalid: SESSION_EXPIRED,
  authentication_required: SESSION_EXPIRED,
  session_renewal_conflict: SESSION_EXPIRED,
  session_renewal_rejected: SESSION_EXPIRED,
  forbidden: FORBIDDEN,
  mfa_invalid_code: INVALID_MFA_CODE,
  invalid_two_factor: [
    'رمز التحقق الثنائي غير صحيح. يرجى المحاولة مرة أخرى.',
    'The verification code is incorrect. Please try again.',
  ],
  mfa_challenge_invalid: MFA_CHALLENGE_EXPIRED,
  mfa_locked_out: MFA_LOCKED,
  mfa_setup_expired: [
    'انتهت صلاحية إعداد المصادقة الثنائية. يرجى البدء من جديد.',
    'Two-factor setup has expired. Please start again.',
  ],
  mfa_setup_required: [
    'يجب إعداد المصادقة الثنائية قبل المتابعة.',
    'Two-factor authentication must be set up before continuing.',
  ],
  mfa_verification_required: MFA_REQUIRED,
  mfa_enrollment_failed: [
    'تعذر تفعيل المصادقة الثنائية. تحقق من الرمز وحاول مرة أخرى.',
    'Two-factor authentication could not be enabled. Check the code and try again.',
  ],
  last_active_owner_blocked: [
    'لا يمكن تعطيل آخر مالك نشط للمتجر.',
    'An active store must retain at least one active owner.',
  ],
};

/** Keyed by the ProblemDetails `title` for responses that do not carry a `code`. */
const TITLE_COPY: Record<string, Copy> = {
  'invalid credentials': INVALID_CREDENTIALS,
  'two-factor authentication required': MFA_REQUIRED,
  'invalid verification code': INVALID_MFA_CODE,
  'mfa challenge invalid': MFA_CHALLENGE_EXPIRED,
  'tenant mismatch': TENANT_MISMATCH,
  'active session exists': [
    'أنت مسجّل الدخول بحساب آخر. يرجى تسجيل الخروج أولاً ثم المحاولة مرة أخرى.',
    'You are signed in with another account. Please sign out first and try again.',
  ],
  'store not found': ['المتجر غير موجود.', 'The store was not found.'],
  'email confirmation failed': [
    'رابط تأكيد البريد الإلكتروني غير صالح أو انتهت صلاحيته. اطلب رابطاً جديداً.',
    'The email confirmation link is invalid or has expired. Please request a new one.',
  ],
  'password reset failed': [
    'تعذر إعادة تعيين كلمة المرور. قد يكون الرابط منتهي الصلاحية، اطلب رابطاً جديداً.',
    'The password could not be reset. The link may have expired; please request a new one.',
  ],
  'product not found': PRODUCT_UNAVAILABLE,
  'product unavailable': PRODUCT_UNAVAILABLE,
  'cannot deactivate last platformadmin': [
    'لا يمكن تعطيل آخر مسؤول للمنصة.',
    'The last platform administrator cannot be deactivated.',
  ],
  'cannot remove last platformsuperadmin': [
    'لا يمكن إزالة آخر مسؤول أعلى للمنصة.',
    'The last platform super administrator cannot be removed.',
  ],
  'self-deactivation is not allowed': [
    'لا يمكنك تعطيل حسابك بنفسك.',
    'You cannot deactivate your own account.',
  ],
};

/** Codes whose copy is intentionally generic; in English the specific server detail is more useful. */
const GENERIC_BUSINESS_CODES = new Set([
  'validation_error',
  'checkout_validation_failed',
  'bad_request',
  'identity_conflict',
  'store_conflict',
  'checkout_business_rule_failed',
  'order_state_conflict',
]);

const ARABIC_TEXT = /[\u0600-\u06FF]/;

function pick(copy: Copy, isAr: boolean): string {
  return isAr ? copy[0] : copy[1];
}

function statusCopy(status: number): Copy {
  if (status === 400 || status === 422) return VALIDATION;
  if (status === 401) return SESSION_EXPIRED;
  if (status === 403) return FORBIDDEN;
  if (status === 404) return NOT_FOUND;
  if (status === 409) return CONFLICT;
  if (status === 412 || status === 428) return CONCURRENCY;
  if (status === 413) return PAYLOAD_TOO_LARGE;
  if (status === 415) return UNSUPPORTED_MEDIA;
  if (status === 423) return MFA_LOCKED;
  if (status === 429) return RATE_LIMITED;
  if (status === 502 || status === 503 || status === 504) return UNAVAILABLE;
  if (status >= 500) return SERVER_ERROR;
  return GENERIC;
}

function isReadable(text: string | undefined, isAr: boolean): text is string {
  if (!text?.trim()) return false;
  // Server text is English; show it in Arabic only if it is already Arabic.
  return !isAr || ARABIC_TEXT.test(text);
}

function isNetworkFailure(message: string): boolean {
  return /failed to fetch|networkerror|load failed|network request failed/i.test(message);
}

function describeApiError(error: ApiError, isAr: boolean): UserFacingError {
  const code = error.code?.toLowerCase();
  const fieldMessages = Object.values(error.errors ?? {})
    .flat()
    .filter((m) => isReadable(m, isAr));

  // status 0 = client-side wrapper (see toApiError / store-session); the message is UI-provided.
  if (error.status === 0) {
    const text = error.detail || error.message;
    if (/timed out/i.test(text)) return { message: pick(TIMEOUT, isAr), details: [] };
    if (isNetworkFailure(text) || !isReadable(text, isAr)) return { message: pick(NETWORK, isAr), details: [] };
    return { message: text, details: [] };
  }

  const mapped = (code && CODE_COPY[code]) || (error.title && TITLE_COPY[error.title.toLowerCase()]);
  const isClientError = error.status >= 400 && error.status < 500;
  const prefersDetail =
    isClientError && (!mapped || (code !== undefined && GENERIC_BUSINESS_CODES.has(code)));

  let message = pick(mapped || statusCopy(error.status), isAr);
  if (prefersDetail && isReadable(error.detail, isAr)) message = error.detail;
  else if (prefersDetail && fieldMessages.length > 0) message = fieldMessages[0];

  if (error.status === 429 && error.retryAfterSeconds && error.retryAfterSeconds > 0) {
    message += isAr
      ? ` يمكنك المحاولة بعد ${error.retryAfterSeconds} ثانية.`
      : ` You can try again in ${error.retryAfterSeconds} seconds.`;
  }

  return {
    message,
    details: fieldMessages.filter((m) => m !== message),
    referenceId: error.status >= 500 ? error.traceId : undefined,
  };
}

/** Converts any thrown value into safe, localized copy suitable for end users. */
export function describeError(error: unknown, isAr: boolean): UserFacingError {
  if (typeof error === 'string') return { message: error, details: [] };
  if (error instanceof ApiError) return describeApiError(error, isAr);
  if (error instanceof ApiRequestTimeoutError) return { message: pick(TIMEOUT, isAr), details: [] };
  if (error instanceof Error && isNetworkFailure(error.message)) {
    return { message: pick(NETWORK, isAr), details: [] };
  }
  return { message: pick(GENERIC, isAr), details: [] };
}

export function getUserFacingErrorMessage(error: unknown, isAr: boolean): string {
  return describeError(error, isAr).message;
}
