-- RetailFlow Post-Migration Runtime Object-Level Permissions (RF-STORE-OWNERSHIP-01 / D-04)
-- Execute AFTER EF Core migrations via retailflow_migrator and BEFORE admitting retailflow-api traffic.
-- Execution identity: EXTERNAL DEPLOYMENT PRINCIPAL — REQUIRES INFRASTRUCTURE APPROVAL.
-- Target database: explicit connection to Database=RetailFlowProduct.
-- Idempotent and fail-closed: safe to re-run; never weakens existing permissions.

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'RetailFlowProduct'
BEGIN
    THROW 51089, 'Wrong database context. apply-runtime-object-permissions.sql must execute against RetailFlowProduct.', 1;
END;

IF OBJECT_ID(N'dbo.PlatformAuditLogs', N'U') IS NULL
BEGIN
    THROW 51090, 'Required table dbo.PlatformAuditLogs does not exist. Apply EF Core migrations before running this script.', 1;
END;

IF DATABASE_PRINCIPAL_ID(N'retailflow_runtime_role') IS NULL
BEGIN
    THROW 51091, 'Required database role retailflow_runtime_role does not exist. Run deploy/sql/init-least-privilege.sql first.', 1;
END;

IF DATABASE_PRINCIPAL_ID(N'retailflow_app') IS NULL
BEGIN
    THROW 51092, 'Required database user retailflow_app does not exist. Run deploy/sql/init-least-privilege.sql first.', 1;
END;

IF ISNULL(IS_ROLEMEMBER(N'retailflow_runtime_role', N'retailflow_app'), 0) <> 1
BEGIN
    THROW 51093, 'Database user retailflow_app is not a member of retailflow_runtime_role. Run deploy/sql/init-least-privilege.sql first.', 1;
END;

-- Enforce append-only runtime access on dbo.PlatformAuditLogs.
-- Object-level DENY overrides the schema-level GRANT on SCHEMA::[dbo] while preserving SELECT and INSERT.
DENY UPDATE, DELETE
ON OBJECT::[dbo].[PlatformAuditLogs]
TO [retailflow_runtime_role];

-- Model C Stage 2 (H24 & H27): enforce delete/append-only/provenance protections idempotently.
IF OBJECT_ID(N'dbo.MerchantAccountMemberships', N'U') IS NULL
BEGIN
    THROW 51094, 'Required table dbo.MerchantAccountMemberships does not exist. Apply EF Core migrations before running this script.', 1;
END;

IF OBJECT_ID(N'dbo.StoreMemberships', N'U') IS NULL
BEGIN
    THROW 51095, 'Required table dbo.StoreMemberships does not exist. Apply EF Core migrations before running this script.', 1;
END;

IF OBJECT_ID(N'dbo.MembershipAuditLogs', N'U') IS NULL
BEGIN
    THROW 51096, 'Required table dbo.MembershipAuditLogs does not exist. Apply EF Core migrations before running this script.', 1;
END;

IF OBJECT_ID(N'dbo.LegacyOwnerInvitationProvenance', N'U') IS NULL
BEGIN
    THROW 51097, 'Required table dbo.LegacyOwnerInvitationProvenance does not exist. Apply EF Core migrations before running this script.', 1;
END;

DENY DELETE
ON OBJECT::[dbo].[MerchantAccountMemberships]
TO [retailflow_runtime_role];

DENY DELETE
ON OBJECT::[dbo].[StoreMemberships]
TO [retailflow_runtime_role];

DENY UPDATE, DELETE
ON OBJECT::[dbo].[MembershipAuditLogs]
TO [retailflow_runtime_role];

DENY INSERT, UPDATE, DELETE
ON OBJECT::[dbo].[LegacyOwnerInvitationProvenance]
TO [retailflow_runtime_role];
GO
