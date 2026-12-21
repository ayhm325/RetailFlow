-- RetailFlow SQL Server Backup Encryption Provisioning (P3-02)
-- Run once by DBA/provisioning step as sysadmin before enabling sql-backup with REQUIRE_BACKUP_ENCRYPTION=true.
-- Replace variables via sqlcmd -v; NEVER commit real passwords or private keys.
--
-- Example:
--   SQLCMDPASSWORD="$SQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -N \
--     -v BACKUP_MASTER_KEY_PASSWORD="..." BACKUP_CERT_NAME="RetailFlowBackupCert" \
--     -v BACKUP_CERT_EXPIRY_DATE="2028-12-31" \
--     -i deploy/sql/init-backup-encryption.sql
--
-- Immediately after creation, back up the certificate AND its private key OFF-HOST into a secret vault / HSM:
--   BACKUP CERTIFICATE [$(BACKUP_CERT_NAME)]
--     TO FILE = N'/var/opt/mssql/backup/$(BACKUP_CERT_NAME).cer'
--     WITH PRIVATE KEY (
--       FILE = N'/var/opt/mssql/backup/$(BACKUP_CERT_NAME).pvk',
--       ENCRYPTION BY PASSWORD = N'<STRONG_OFFLINE_RECOVERY_PASSWORD>'
--     );
-- Move both files off the host immediately and delete the copies from /var/opt/mssql/backup.
-- Without the certificate and private key, encrypted backups CANNOT be restored.

USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.symmetric_keys WHERE name = N'##MS_DatabaseMasterKey##')
BEGIN
    CREATE MASTER KEY ENCRYPTION BY PASSWORD = N'$(BACKUP_MASTER_KEY_PASSWORD)';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.certificates WHERE name = N'$(BACKUP_CERT_NAME)')
BEGIN
    CREATE CERTIFICATE [$(BACKUP_CERT_NAME)]
        WITH SUBJECT = N'RetailFlow SQL Server Backup Encryption Certificate',
             EXPIRY_DATE = N'$(BACKUP_CERT_EXPIRY_DATE)';
END
GO

SELECT name, subject, expiry_date
FROM sys.certificates
WHERE name = N'$(BACKUP_CERT_NAME)';
GO
