export interface PlatformStoreLifecycleCapabilities {
  canApprove: boolean;
  canSuspend: boolean;
  canReject: boolean;
  canInviteMerchant: boolean;
}

export function getPlatformStoreStatusLabel(status: number, isArabic: boolean): string {
  switch (status) {
    case 1:
      return isArabic ? 'بانتظار الاعتماد' : 'Pending Approval';
    case 2:
      return isArabic ? 'نشط (معتمد)' : 'Active (Approved)';
    case 3:
      return isArabic ? 'معلّق' : 'Suspended';
    case 4:
      return isArabic ? 'مرفوض' : 'Rejected';
    default:
      return isArabic ? 'غير معروف' : 'Unknown';
  }
}

export function getInvitationStatusLabel(status: string, isArabic: boolean): string {
  switch (status) {
    case 'Pending':
      return isArabic ? 'معلّقة' : 'Pending';
    case 'Accepted':
      return isArabic ? 'مقبولة' : 'Accepted';
    case 'Expired':
      return isArabic ? 'منتهية' : 'Expired';
    case 'Revoked':
      return isArabic ? 'ملغاة' : 'Revoked';
    default:
      return status;
  }
}

export function getPlatformStoreLifecycleCapabilities(status: number | null | undefined): PlatformStoreLifecycleCapabilities {
  return {
    canApprove: status === 1 || status === 3,
    canSuspend: status === 2,
    canReject: status === 1,
    canInviteMerchant: status === 2,
  };
}
