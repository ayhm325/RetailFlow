/*
===============================================================================
 RetailFlow M0.4 — DBA-REVIEWED READ-ONLY AUDIT PRINCIPAL PROVISIONING PROPOSAL
===============================================================================
 STATUS: PROPOSAL ONLY — DO NOT EXECUTE AUTOMATICALLY.
 TARGET: Local SQL Server instance Ayhm\MSSQLSERVER (TCP 1433)
 DB:     RetailFlowProduct

 PRECONDITIONS:
   1. Explicit owner/DBA approval obtained.
   2. Execute in SQLCMD mode supplying strong password out-of-band:
        sqlcmd -S tcp:Ayhm,1433 -E -N -b -v AUDIT_PASSWORD="<SUPPLY_OUT_OF_BAND>" -i M0.4-Provision-ReadOnly-Audit-Principal.sql
      (NEVER hardcode a password in this file or commit credentials to Git.)
   3. Optional VIEW DATABASE STATE is commented out below; enable only if approved.

 SAFETY GUARANTEES:
   - Refuses execution if @@SERVERNAME/MachineName does not match 'AYHM'.
   - Refuses execution if database 'RetailFlowProduct' does not exist.
   - Never creates or alters databases, schemas, business tables, or app principals.
   - Never grants sysadmin, db_owner, db_datareader, db_datawriter, db_ddladmin, or CONTROL.
===============================================================================
*/
:on error exit

USE [master];
GO

-- Guard 1: Verify exact approved host identity
IF UPPER(CAST(SERVERPROPERTY('MachineName') AS NVARCHAR(128))) <> N'AYHM'
BEGIN
    RAISERROR(N'ABORT: Target MachineName does not match approved host AYHM.', 16, 1);
    RETURN;
END;
GO

-- Guard 2: Refuse if target database does not exist
IF DB_ID(N'RetailFlowProduct') IS NULL
BEGIN
    RAISERROR(N'ABORT: Target database [RetailFlowProduct] does not exist on this instance.', 16, 1);
    RETURN;
END;
GO

-- Create dedicated SQL login (no hardcoded password; supplied via SQLCMD variable)
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'RetailFlow_M04_Audit')
BEGIN
    CREATE LOGIN [RetailFlow_M04_Audit]
        WITH PASSWORD = N'$(AUDIT_PASSWORD)',
             CHECK_POLICY = ON,
             CHECK_EXPIRATION = OFF,
             DEFAULT_DATABASE = [RetailFlowProduct];
END;
GO

USE [RetailFlowProduct];
GO

-- Create database user mapped to dedicated login
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'RetailFlow_M04_Audit')
BEGIN
    CREATE USER [RetailFlow_M04_Audit] FOR LOGIN [RetailFlow_M04_Audit];
END;
GO

-- Mandatory least-privilege grants
GRANT CONNECT TO [RetailFlow_M04_Audit];
GRANT VIEW DEFINITION TO [RetailFlow_M04_Audit];

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
BEGIN
    GRANT SELECT ON OBJECT::[dbo].[__EFMigrationsHistory] TO [RetailFlow_M04_Audit];
END;
GO

-- Optional (uncomment ONLY with separate explicit owner approval):
-- GRANT VIEW DATABASE STATE TO [RetailFlow_M04_Audit];
-- USE [master]; GRANT VIEW SERVER STATE TO [RetailFlow_M04_Audit];
GO

/*
-- Verification Queries (run after DBA execution):
USE [RetailFlowProduct];
SELECT name, type_desc, authentication_type_desc
FROM sys.database_principals
WHERE name = N'RetailFlow_M04_Audit';

SELECT dp.permission_name, dp.state_desc, dp.class_desc, OBJECT_NAME(dp.major_id) AS object_name
FROM sys.database_permissions AS dp
INNER JOIN sys.database_principals AS pr ON pr.principal_id = dp.grantee_principal_id
WHERE pr.name = N'RetailFlow_M04_Audit'
ORDER BY dp.permission_name;

-- Rollback Instructions (if needed):
-- USE [RetailFlowProduct]; DROP USER IF EXISTS [RetailFlow_M04_Audit];
-- USE [master]; DROP LOGIN [RetailFlow_M04_Audit];
*/
