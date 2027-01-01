import type { ConsoleTone } from '@/components/console';

export function isCompanyStoreStatus(
  status: number | string,
  numeric: number,
  name: string
): boolean {
  return status === numeric || String(status).toLowerCase() === name.toLowerCase();
}

export function getCompanyStoreStatusMeta(
  status: number | string,
  isAr: boolean
): { tone: ConsoleTone; label: string; key: 'active' | 'pending' | 'suspended' | 'rejected' } {
  if (isCompanyStoreStatus(status, 2, 'Active')) {
    return { tone: 'success', label: isAr ? 'نشط' : 'Active', key: 'active' };
  }
  if (isCompanyStoreStatus(status, 3, 'Suspended')) {
    return { tone: 'danger', label: isAr ? 'معلّق' : 'Suspended', key: 'suspended' };
  }
  if (isCompanyStoreStatus(status, 4, 'Rejected')) {
    return { tone: 'danger', label: isAr ? 'مرفوض' : 'Rejected', key: 'rejected' };
  }
  return {
    tone: 'warning',
    label: isAr ? 'بانتظار الموافقة' : 'Pending Approval',
    key: 'pending',
  };
}

export function getCompanyStoreTypeLabel(storeType: number | string, isAr: boolean): string {
  const s = String(storeType).toLowerCase();
  if (storeType === 2 || s === 'physical') {
    return isAr ? 'محل فعلي' : 'Physical';
  }
  return isAr ? 'أونلاين فقط' : 'Online Only';
}

export function isCompanyMemberActive(status: number | string): boolean {
  return status === 1 || String(status).toLowerCase() === 'active';
}

export function getCompanyMemberStatusMeta(
  status: number | string,
  isAr: boolean
): { tone: ConsoleTone; label: string } {
  if (isCompanyMemberActive(status)) {
    return { tone: 'success', label: isAr ? 'نشط' : 'Active' };
  }
  if (status === 2 || String(status).toLowerCase() === 'suspended') {
    return { tone: 'warning', label: isAr ? 'معلّق' : 'Suspended' };
  }
  return { tone: 'danger', label: isAr ? 'ملغى' : 'Revoked' };
}

export function getCompanyRoleLabel(role: number | string | null | undefined, isAr: boolean): string {
  const s = String(role ?? '').toLowerCase();
  if (role === 1 || s === 'owner') return isAr ? 'مالك' : 'Owner';
  if (role === 2 || s === 'admin') return isAr ? 'مسؤول' : 'Admin';
  return isAr ? 'عضو' : 'Member';
}

export function getInvitationStatusMeta(
  status: number | string,
  isAr: boolean
): { tone: ConsoleTone; label: string; isPending: boolean } {
  const s = String(status).toLowerCase();
  if (status === 1 || s === 'pending') {
    return { tone: 'warning', label: isAr ? 'بانتظار القبول' : 'Pending', isPending: true };
  }
  if (status === 2 || s === 'accepted') {
    return { tone: 'success', label: isAr ? 'مقبولة' : 'Accepted', isPending: false };
  }
  if (status === 3 || s === 'expired') {
    return { tone: 'neutral', label: isAr ? 'منتهية' : 'Expired', isPending: false };
  }
  return { tone: 'danger', label: isAr ? 'ملغاة' : 'Revoked', isPending: false };
}

export function isStoreScopeInvitation(scope: number | string | null): boolean {
  return scope === 2 || String(scope ?? '').toLowerCase() === 'store';
}
