-- M0.5 A2 Read-Only Preflight for RetailFlowProduct
-- SELECT-ONLY: zero DDL, zero DML, zero BACKUP/RESTORE/DBCC, zero permission changes.
-- DO NOT EXECUTE without authorized read-only context.

SELECT
    d.database_id,
    d.name AS database_name,
    d.state_desc,
    d.recovery_model_desc,
    d.compatibility_level,
    d.log_reuse_wait_desc,
    rs.database_guid,
    rs.family_guid,
    rs.recovery_fork_guid,
    rs.last_log_backup_lsn
FROM sys.databases AS d
INNER JOIN sys.database_recovery_status AS rs ON d.database_id = rs.database_id
WHERE d.name = N'RetailFlowProduct';

SELECT
    df.file_id,
    df.name AS logical_name,
    df.type_desc,
    df.physical_name,
    CAST(df.size * 8.0 / 1024.0 AS decimal(18,2)) AS size_mb,
    df.max_size,
    df.growth,
    df.is_percent_growth,
    df.state_desc
FROM sys.database_files AS df
ORDER BY df.file_id;

SELECT
    ls.recovery_model,
    ls.log_backup_time,
    ls.log_backup_lsn,
    ls.log_checkpoint_lsn,
    ls.log_since_last_log_backup_mb,
    ls.log_end_lsn
FROM sys.dm_db_log_stats(DB_ID(N'RetailFlowProduct')) AS ls;

SELECT
    lsu.total_log_size_in_bytes,
    lsu.used_log_space_in_bytes,
    lsu.used_log_space_in_percent,
    lsu.log_space_in_bytes_since_last_backup
FROM sys.dm_db_log_space_usage AS lsu;

SELECT
    bs.backup_set_id,
    bs.type AS backup_type,
    bs.backup_start_date,
    bs.backup_finish_date,
    bs.has_backup_checksums,
    bs.encryptor_type,
    bmf.physical_device_name
FROM msdb.dbo.backupset AS bs
INNER JOIN msdb.dbo.backupmediafamily AS bmf ON bs.media_set_id = bmf.media_set_id
WHERE bs.database_name = N'RetailFlowProduct'
ORDER BY bs.backup_start_date DESC;
