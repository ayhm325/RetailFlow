export const CodLedgerEntryType = {
  Collection: 1,
  Adjustment: 2,
  Reversal: 3,
} as const;
export type CodLedgerEntryType = (typeof CodLedgerEntryType)[keyof typeof CodLedgerEntryType];

export const CashSessionStatus = {
  Open: 1,
  Closed: 2,
  ClosedWithVariance: 3,
} as const;
export type CashSessionStatus = (typeof CashSessionStatus)[keyof typeof CashSessionStatus];

export interface FinancialOverviewDto {
  currencyCode: string;
  minorUnit: number;
  expectedCodUncollectedAmount: number;
  totalLedgerCollectedAmount: number;
  unsettledCollectedAmount: number;
  totalSettledAmount: number;
  netVarianceAmount: number;
  openSessionsCount: number;
  discrepancySessionsCount: number;
}

export interface CodLedgerEntryDto {
  id: string;
  orderId: string;
  orderNumber: string;
  entryType: CodLedgerEntryType;
  expectedAmount: number;
  collectedAmount: number;
  currencyCode: string;
  collectionReference: string;
  parentEntryId: string | null;
  cashSessionId: string | null;
  actorUserId: string;
  reason: string | null;
  occurredAtUtc: string;
}

export interface PagedCodLedgerResponse {
  items: CodLedgerEntryDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface CashReconciliationSessionDto {
  id: string;
  sessionReference: string;
  status: CashSessionStatus;
  currencyCode: string;
  expectedAmount: number;
  countedRemittedAmount: number;
  varianceAmount: number;
  varianceReason: string | null;
  openedByUserId: string;
  openedAtUtc: string;
  closedByUserId: string | null;
  closedAtUtc: string | null;
  attachedEntriesCount: number;
  version: string;
}

export interface PagedCashSessionsResponse {
  items: CashReconciliationSessionDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
