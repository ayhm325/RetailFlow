-- RetailFlow SQL Server 2022 Least-Privilege Role Template (GAP-011)
-- Execute in an isolated staging/production database by a DBA during provisioning.
-- Do NOT grant db_owner to the runtime application identity.

IF DATABASE_PRINCIPAL_ID('RetailFlowRuntimeRole') IS NULL
BEGIN
    CREATE ROLE [RetailFlowRuntimeRole];
END
GO

GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::[dbo] TO [RetailFlowRuntimeRole];
DENY ALTER, CONTROL, TAKE OWNERSHIP ON SCHEMA::[dbo] TO [RetailFlowRuntimeRole];
GO

-- Migration role (used strictly by CI/CD migration runner, never runtime app)
IF DATABASE_PRINCIPAL_ID('RetailFlowMigrationRole') IS NULL
BEGIN
    CREATE ROLE [RetailFlowMigrationRole];
END
GO

ALTER ROLE [db_ddladmin] ADD MEMBER [RetailFlowMigrationRole];
ALTER ROLE [db_datareader] ADD MEMBER [RetailFlowMigrationRole];
ALTER ROLE [db_datawriter] ADD MEMBER [RetailFlowMigrationRole];
GO
