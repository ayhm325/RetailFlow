-- RetailFlow SQL Server Least-Privilege Identity Provisioning (WP-SEC-02 / SEC-001)
-- Run once by DBA/provisioning step as sysadmin before starting retailflow-api.
-- Replace placeholder passwords via sqlcmd -v or secure secret injection; never commit real passwords.

USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'retailflow_app')
BEGIN
    CREATE LOGIN [retailflow_app] WITH PASSWORD = N'$(SQL_RUNTIME_PASSWORD)', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'retailflow_migrator')
BEGIN
    CREATE LOGIN [retailflow_migrator] WITH PASSWORD = N'$(SQL_MIGRATOR_PASSWORD)', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'retailflow_backup')
BEGIN
    CREATE LOGIN [retailflow_backup] WITH PASSWORD = N'$(SQL_BACKUP_PASSWORD)', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
END
GO

IF DB_ID(N'RetailFlowProduct') IS NULL
BEGIN
    CREATE DATABASE [RetailFlowProduct];
END
GO

ALTER DATABASE [RetailFlowProduct] SET RECOVERY FULL;
GO

USE [RetailFlowProduct];
GO

-- 1. Runtime Identity: DML only on dbo schema (no DDL, no db_owner, no sysadmin).
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'retailflow_runtime_role' AND type = 'R')
BEGIN
    CREATE ROLE [retailflow_runtime_role];
END
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [retailflow_runtime_role];
DENY ALTER ON SCHEMA::[dbo] TO [retailflow_runtime_role];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'retailflow_app')
BEGIN
    CREATE USER [retailflow_app] FOR LOGIN [retailflow_app] WITH DEFAULT_SCHEMA = [dbo];
END
GO

ALTER ROLE [retailflow_runtime_role] ADD MEMBER [retailflow_app];
GO

-- 2. Migration Identity: Schema DDL + migration history only (never used by retailflow-api runtime).
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'retailflow_migrator')
BEGIN
    CREATE USER [retailflow_migrator] FOR LOGIN [retailflow_migrator] WITH DEFAULT_SCHEMA = [dbo];
END
GO

ALTER ROLE [db_ddladmin] ADD MEMBER [retailflow_migrator];
ALTER ROLE [db_datareader] ADD MEMBER [retailflow_migrator];
ALTER ROLE [db_datawriter] ADD MEMBER [retailflow_migrator];
GO

-- 3. Backup Identity: Backup/restore operator only.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'retailflow_backup')
BEGIN
    CREATE USER [retailflow_backup] FOR LOGIN [retailflow_backup];
END
GO

ALTER ROLE [db_backupoperator] ADD MEMBER [retailflow_backup];
GO

-- Allow retailflow_backup to run RESTORE VERIFYONLY WITH CHECKSUM without sysadmin/dbcreator.
-- Per Microsoft SQL Server documentation (KB 4502458 / RESTORE statements), SQL Server 2008+
-- requires CREATE DATABASE permission for RESTORE VERIFYONLY and HEADERONLY.
-- Keep until verification is moved to a separate dedicated verifier identity/instance.
USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'retailflow_backup')
BEGIN
    CREATE USER [retailflow_backup] FOR LOGIN [retailflow_backup];
END
GO

GRANT CREATE DATABASE TO [retailflow_backup];
GO
