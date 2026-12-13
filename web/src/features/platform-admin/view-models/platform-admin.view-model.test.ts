import { describe, expect, it } from 'vitest';
import {
  getInvitationStatusLabel,
  getPlatformStoreLifecycleCapabilities,
  getPlatformStoreStatusLabel,
} from './platform-admin.view-model';

describe('platform admin view models', () => {
  it('localizes known store statuses and keeps unknown status explicit', () => {
    expect(getPlatformStoreStatusLabel(1, false)).toBe('Pending Approval');
    expect(getPlatformStoreStatusLabel(2, true)).toBe('نشط (معتمد)');
    expect(getPlatformStoreStatusLabel(99, false)).toBe('Unknown');
  });

  it('localizes invitation states and preserves forward-compatible unknown values', () => {
    expect(getInvitationStatusLabel('Accepted', true)).toBe('مقبولة');
    expect(getInvitationStatusLabel('FutureState', false)).toBe('FutureState');
  });

  it('exposes lifecycle permissions by the existing store status contract', () => {
    expect(getPlatformStoreLifecycleCapabilities(1)).toEqual({
      canApprove: true,
      canSuspend: false,
      canReject: true,
      canInviteMerchant: false,
    });
    expect(getPlatformStoreLifecycleCapabilities(2)).toEqual({
      canApprove: false,
      canSuspend: true,
      canReject: false,
      canInviteMerchant: true,
    });
    expect(getPlatformStoreLifecycleCapabilities(undefined)).toEqual({
      canApprove: false,
      canSuspend: false,
      canReject: false,
      canInviteMerchant: false,
    });
  });
});
