/*
===============================================================================
 RetailFlow M0.4 — REVISED READ-ONLY AUDIT PRINCIPAL PROVISIONING PROPOSAL
===============================================================================
 STATUS: PROPOSAL ONLY — DO NOT EXECUTE AUTOMATICALLY.
 TARGET: Local SQL Server instance AYHM\MSSQLSERVER (Default instance, TCP 1433)
 DB:     RetailFlowProduct

 SECURE EXECUTION (NO PASSWORD ON COMMAND LINE OR IN SHELL HISTORY):
   In PowerShell 5.1 (authorized DBA session only):
     $sec = Read-Host "Enter disposable audit password" -AsSecureString
     $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
     try {
         $env:AUDIT_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
         sqlcmd -S tcp:Ayhm,1433 -E -N -b -i M0.4-Provision-ReadOnly-Audit-Principal.sql
     } finally {
         Remove-Item Env:\AUDIT_PASSWORD -ErrorAction SilentlyContinue
         [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
     }
   (SQLCMD resolves $(AUDIT_PASSWORD) from the process-scoped environment variable.)
   ALTERNATIVE (Preferred if owner creates local Windows identity):
     Use dedicated Windows login [AYHM\RetailFlow_M04_Audit] — eliminates SQL password handling.

 SAFETY GUARANTEES:
   - Fails closed via THROW + :on error exit on every guard.
   - Verifies MachineName = 'AYHM', default InstanceName ('DEFAULT'), DB exists, DB_ID > 4, DB_NAME() match.
   - Verifies existing login type and database user SID mapping (refuses hijacking/orphaned mismatch).
   - Rejects missing/unexpanded/single-quote-containing AUDIT_PASSWORD.
   - Grants ONLY CONNECT, VIEW DEFINITION, and conditional SELECT on dbo.__EFMigrationsHistory.
   - Optional VIEW DATABASE STATE / VIEW SERVER STATE remain commented out (not granted).
   - Never creates/alters databases, schemas, business tables, or existing app principals.
   - Never grants sysadmin, db_owner, db_datareader, db_datawriter, db_ddladmin, or CONTROL.
===============================================================================
*/
:on error exit
SET NOCOUNT ON;
SET XACT_ABORT ON;

USE [master];
GO

-- Guard 1: Verify exact approved host identity
IF UPPER(CAST(SERVERPROPERTY('MachineName') AS NVARCHAR(128))) <> N'AYHM'
BEGIN
    THROW 51000, N'ABORT: Target MachineName does not match approved host AYHM.', 1;
END;
GO

-- Guard 2: Verify default instance (MSSQLSERVER)
IF UPPER(ISNULL(CAST(SERVERPROPERTY('InstanceName') AS NVARCHAR(128)), N'DEFAULT')) <> N'DEFAULT'
BEGIN
    THROW 51001, N'ABORT: Target InstanceName is not the approved default instance (MSSQLSERVER).', 1;
END;
GO

-- Guard 3: Refuse if target database does not exist or is a system database
IF DB_ID(N'RetailFlowProduct') IS NULL OR DB_ID(N'RetailFlowProduct') <= 4
BEGIN
    THROW 51002, N'ABORT: Target database [RetailFlowProduct] does not exist or is invalid.', 1;
END;
GO

-- Guard 4: Validate SQLCMD password variable (no hardcoded password, no unexpanded token)
DECLARE @pwd NVARCHAR(256) = N'$(AUDIT_PASSWORD)';
IF LEN(LTRIM(RTRIM(@pwd))) < 16 OR @pwd = N'$' + N'(AUDIT_PASSWORD)' OR CHARINDEX(N'''', @pwd) > 0
BEGIN
    THROW 51003, N'ABORT: AUDIT_PASSWORD missing, too short (<16), unexpanded, or contains disallowed single quote.', 1;
END;
GO

-- Create dedicated SQL login (or verify existing login type)
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'RetailFlow_M04_Audit')
BEGIN
    CREATE LOGIN [RetailFlow_M04_Audit]
        WITH PASSWORD = N'$(AUDIT_PASSWORD)',
             CHECK_POLICY = ON,
             CHECK_EXPIRATION = ON,
             DEFAULT_DATABASE = [RetailFlowProduct];
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'RetailFlow_M04_Audit' AND type_desc = N'SQL_LOGIN')
BEGIN
    THROW 51004, N'ABORT: Existing server principal [RetailFlow_M04_Audit] is not a SQL_LOGIN.', 1;
END;
GO

USE [RetailFlowProduct];
GO

-- Guard 5: Confirm active database context matches exact approved target
IF DB_NAME() <> N'RetailFlowProduct'
BEGIN
    THROW 51005, N'ABORT: Active database context does not match [RetailFlowProduct].', 1;
END;
GO

-- Create database user mapped to dedicated login (or verify exact SID match)
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'RetailFlow_M04_Audit')
BEGIN
    CREATE USER [RetailFlow_M04_Audit] FOR LOGIN [RetailFlow_M04_Audit];
END
ELSE IF NOT EXISTS (
    SELECT 1
    FROM sys.database_principals
    WHERE name = N'RetailFlow_M04_Audit'
      AND sid = SUSER_SID(N'RetailFlow_M04_Audit')
)
BEGIN
    THROW 51006, N'ABORT: Existing database user [RetailFlow_M04_Audit] SID does not match login SID.', 1;
END;
GO

-- Mandatory least-privilege grants (strictly scoped to [RetailFlowProduct])
GRANT CONNECT TO [RetailFlow_M04_Audit];
GRANT VIEW DEFINITION TO [RetailFlow_M04_Audit];

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
BEGIN
    GRANT SELECT ON OBJECT::[dbo].[__EFMigrationsHistory] TO [RetailFlow_M04_Audit];
END;
GO

-- Optional (DO NOT uncomment without separate explicit owner approval):
-- GRANT VIEW DATABASE STATE TO [RetailFlow_M04_Audit];
-- USE [master]; GRANT VIEW SERVER STATE TO [RetailFlow_M04_Audit];
GO

/*
-- Post-Execution Verification Queries (run manually after DBA approval & execution):
USE [RetailFlowProduct];
SELECT name, type_desc, authentication_type_desc, SUSER_SNAME(sid) AS mapped_login
FROM sys.database_principals
WHERE name = N'RetailFlow_M04_Audit';

SELECT dp.permission_name, dp.state_desc, dp.class_desc, OBJECT_NAME(dp.major_id) AS object_name
FROM sys.database_permissions AS dp
INNER JOIN sys.database_principals AS pr ON pr.principal_id = dp.grantee_principal_id
WHERE pr.name = N'RetailFlow_M04_Audit'
ORDER BY dp.permission_name;

SELECT r.name AS role_name
FROM sys.database_role_members AS rm
INNER JOIN sys.database_principals AS m ON m.principal_id = rm.member_principal_id
INNER JOIN sys.database_principals AS r ON r.principal_id = rm.role_principal_id
WHERE m.name = N'RetailFlow_M04_Audit';

-- Rollback Instructions (after M0.4 audit completes or if aborted):
-- USE [RetailFlowProduct]; DROP USER IF EXISTS [RetailFlow_M04_Audit];
-- USE [master]; DROP LOGIN [RetailFlow_M04_Audit];
*/
