import type { FormEvent } from 'react';
import type {
  PagedPlatformStoresDto,
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
  PlatformStoreDetailsDto,
  PlatformStoreListQuery,
  StoreType,
} from '@/api/contracts';
import { ConsolePageHeader } from '@/components/console';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { getPlatformStoreLifecycleCapabilities } from '../view-models/platform-admin.view-model';
import { PlatformAdminAuditLogCard } from './PlatformAdminAuditLogCard';
import { PlatformAdminStoreDetailsCard } from './PlatformAdminStoreDetailsCard';
import { PlatformAdminStoreDirectoryCard } from './PlatformAdminStoreDirectoryCard';
import { PlatformAdminStoreInvitationsCard } from './PlatformAdminStoreInvitationsCard';

export interface PlatformAdminStoresSectionProps {
  isAr: boolean;
  locale: string;
  searchTerm: string;
  statusFilter: string;
  typeFilter: string;
  noOwnerFilterOnly: boolean;
  sortBy: NonNullable<PlatformStoreListQuery['sort']>;
  page: number;
  totalPages: number;
  storesPage: PagedPlatformStoresDto | null;
  storesLoading: boolean;
  selectedStoreId: string | null;
  storeDrawerOpen: boolean;
  storeDetails: PlatformStoreDetailsDto | null;
  detailsLoading: boolean;
  activeTenantTab: 'overview' | 'owners' | 'lifecycle' | 'audit';
  copiedId: boolean;
  lifecycleBusy: boolean;
  editStoreType: StoreType | null;
  updatingStoreType: boolean;
  inviteEmail: string;
  inviting: boolean;
  invitationActionId: string | null;
  auditRefreshKey: number;
  onClearNoOwnerFilter: () => void;
  onSearchTermChange: (val: string) => void;
  onStatusFilterChange: (val: string) => void;
  onTypeFilterChange: (val: string) => void;
  onSortByChange: (val: NonNullable<PlatformStoreListQuery['sort']>) => void;
  onPageChange: (page: number) => void;
  onSelectStore: (id: string) => void;
  onDrawerOpenChange: (open: boolean) => void;
  onTabChange: (tab: 'overview' | 'owners' | 'lifecycle' | 'audit') => void;
  onCopyStoreId: (id: string) => void;
  onLifecycleAction: (action: 'approve' | 'reactivate' | 'suspend' | 'reject') => void;
  onEditStoreTypeChange: (type: StoreType | null) => void;
  onSaveStoreType: () => void;
  onInviteEmailChange: (email: string) => void;
  onInviteMerchant: (e: FormEvent) => void;
  onResendInvitation: (inv: PlatformMerchantInvitationDto) => void;
  onRevokeInvitation: (inv: PlatformMerchantInvitationDto) => void;
  onDeactivateMerchant: (m: PlatformMerchantAccountDto) => void;
  onReactivateMerchant: (m: PlatformMerchantAccountDto) => void;
}

export function PlatformAdminStoresSection({
  isAr,
  locale,
  searchTerm,
  statusFilter,
  typeFilter,
  noOwnerFilterOnly,
  sortBy,
  page,
  totalPages,
  storesPage,
  storesLoading,
  selectedStoreId,
  storeDrawerOpen,
  storeDetails,
  detailsLoading,
  activeTenantTab,
  copiedId,
  lifecycleBusy,
  editStoreType,
  updatingStoreType,
  inviteEmail,
  inviting,
  invitationActionId,
  auditRefreshKey,
  onClearNoOwnerFilter,
  onSearchTermChange,
  onStatusFilterChange,
  onTypeFilterChange,
  onSortByChange,
  onPageChange,
  onSelectStore,
  onDrawerOpenChange,
  onTabChange,
  onCopyStoreId,
  onLifecycleAction,
  onEditStoreTypeChange,
  onSaveStoreType,
  onInviteEmailChange,
  onInviteMerchant,
  onResendInvitation,
  onRevokeInvitation,
  onDeactivateMerchant,
  onReactivateMerchant,
}: PlatformAdminStoresSectionProps) {
  const { canApprove, canSuspend, canReject, canInviteMerchant } =
    getPlatformStoreLifecycleCapabilities(storeDetails?.status);

  return (
    <div className="space-y-6">
      <ConsolePageHeader
        eyebrow={isAr ? 'دليل المتاجر' : 'Tenant Directory'}
        title={isAr ? 'إدارة المتاجر' : 'Stores Directory'}
        description={
          isAr
            ? 'ابحث وفلتر المتاجر عبر المنصة، واضغط على أي متجر لفتح ملفه التفصيلي وإدارة حالته.'
            : 'Search and filter platform stores, and select any store to open its detail drawer.'
        }
      />

      {noOwnerFilterOnly ? (
        <Alert variant="warning" className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-xs">
          <AlertDescription className="text-xs text-warn-ink">
            {isAr
              ? 'عرض المتاجر التي لا تملك تاجراً نشطاً ضمن الصفحة الحالية.'
              : 'Showing stores without an active Merchant Owner on the current page.'}
          </AlertDescription>
          <Button type="button" size="sm" variant="outline" onClick={onClearNoOwnerFilter}>
            {isAr ? 'إلغاء الفلتر' : 'Clear Filter'}
          </Button>
        </Alert>
      ) : null}

      <PlatformAdminStoreDirectoryCard
        isAr={isAr}
        locale={locale}
        searchTerm={searchTerm}
        statusFilter={statusFilter}
        typeFilter={typeFilter}
        sortBy={sortBy}
        page={page}
        totalPages={totalPages}
        storesPage={storesPage}
        storesLoading={storesLoading}
        selectedStoreId={selectedStoreId}
        onSearchTermChange={onSearchTermChange}
        onStatusFilterChange={onStatusFilterChange}
        onTypeFilterChange={onTypeFilterChange}
        onSortByChange={onSortByChange}
        onPageChange={onPageChange}
        onSelectStore={onSelectStore}
      />

      <Sheet open={storeDrawerOpen && Boolean(selectedStoreId)} onOpenChange={onDrawerOpenChange}>
        <SheetContent
          side="end"
          className="w-[min(96vw,46rem)] gap-4 sm:max-w-[46rem]"
          closeLabel={isAr ? 'إغلاق' : 'Close'}
        >
          <SheetHeader>
            <SheetTitle>
              {storeDetails?.name ?? (isAr ? 'تفاصيل المتجر' : 'Store Details')}
            </SheetTitle>
            <SheetDescription>
              {storeDetails ? (
                <bdi dir="ltr">/{storeDetails.slug}</bdi>
              ) : isAr ? (
                'جارٍ تحميل تفاصيل المتجر...'
              ) : (
                'Loading store details...'
              )}
            </SheetDescription>
          </SheetHeader>

          <Tabs
            dir={isAr ? 'rtl' : 'ltr'}
            value={activeTenantTab}
            onValueChange={(val) =>
              onTabChange(val as 'overview' | 'owners' | 'lifecycle' | 'audit')
            }
            className="space-y-4"
          >
            <TabsList aria-label={isAr ? 'تبويبات تفاصيل المتجر' : 'Store 360 tabs'}>
              <TabsTrigger value="overview">{isAr ? 'نظرة عامة' : 'Overview'}</TabsTrigger>
              <TabsTrigger value="owners">{isAr ? 'الحسابات والدعوات' : 'Members'}</TabsTrigger>
              <TabsTrigger value="lifecycle">{isAr ? 'دورة الحياة' : 'Lifecycle'}</TabsTrigger>
              <TabsTrigger value="audit">{isAr ? 'سجل النشاط' : 'Audit'}</TabsTrigger>
            </TabsList>

            <TabsContent value="overview" className="space-y-4">
              <PlatformAdminStoreDetailsCard
                isAr={isAr}
                locale={locale}
                detailsLoading={detailsLoading}
                storeDetails={storeDetails}
                copiedId={copiedId}
                canApprove={canApprove}
                canSuspend={canSuspend}
                canReject={canReject}
                lifecycleBusy={lifecycleBusy}
                editStoreType={editStoreType}
                updatingStoreType={updatingStoreType}
                onCopyStoreId={onCopyStoreId}
                onLifecycleAction={onLifecycleAction}
                onEditStoreTypeChange={onEditStoreTypeChange}
                onSaveStoreType={onSaveStoreType}
              />
              <PlatformAdminStoreInvitationsCard
                isAr={isAr}
                locale={locale}
                storeDetails={storeDetails}
                canInviteMerchant={canInviteMerchant}
                inviteEmail={inviteEmail}
                inviting={inviting}
                invitationActionId={invitationActionId}
                onInviteEmailChange={onInviteEmailChange}
                onInviteMerchant={onInviteMerchant}
                onResendInvitation={onResendInvitation}
                onRevokeInvitation={onRevokeInvitation}
                onDeactivateMerchant={onDeactivateMerchant}
                onReactivateMerchant={onReactivateMerchant}
              />
            </TabsContent>

            <TabsContent value="owners">
              <PlatformAdminStoreInvitationsCard
                isAr={isAr}
                locale={locale}
                storeDetails={storeDetails}
                canInviteMerchant={canInviteMerchant}
                inviteEmail={inviteEmail}
                inviting={inviting}
                invitationActionId={invitationActionId}
                onInviteEmailChange={onInviteEmailChange}
                onInviteMerchant={onInviteMerchant}
                onResendInvitation={onResendInvitation}
                onRevokeInvitation={onRevokeInvitation}
                onDeactivateMerchant={onDeactivateMerchant}
                onReactivateMerchant={onReactivateMerchant}
              />
            </TabsContent>

            <TabsContent value="lifecycle">
              <PlatformAdminStoreDetailsCard
                isAr={isAr}
                locale={locale}
                detailsLoading={detailsLoading}
                storeDetails={storeDetails}
                copiedId={copiedId}
                canApprove={canApprove}
                canSuspend={canSuspend}
                canReject={canReject}
                lifecycleBusy={lifecycleBusy}
                editStoreType={editStoreType}
                updatingStoreType={updatingStoreType}
                onCopyStoreId={onCopyStoreId}
                onLifecycleAction={onLifecycleAction}
                onEditStoreTypeChange={onEditStoreTypeChange}
                onSaveStoreType={onSaveStoreType}
              />
            </TabsContent>

            <TabsContent value="audit">
              <PlatformAdminAuditLogCard
                isAr={isAr}
                locale={locale}
                stores={storesPage?.items ?? []}
                refreshKey={auditRefreshKey}
                defaultStoreId={selectedStoreId ?? undefined}
              />
            </TabsContent>
          </Tabs>
        </SheetContent>
      </Sheet>
    </div>
  );
}
