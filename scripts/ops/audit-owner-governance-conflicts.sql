-- Read-only diagnostic query for MerchantAccount Owner Governance conflicts.
-- Executes zero mutations. Must return 0 rows before applying EnforceSingleActiveOwnerPerMerchantAccount.
-- Reports all 4 conflict classes:
--   1. DUPLICATE_ACTIVE_OWNER
--   2. ACTIVE_OWNER_WITHOUT_FOUNDER_DESIGNATION
--   3. ACTIVE_OWNER_FOUNDER_MISMATCH
--   4. INVALID_FOUNDER_DESIGNATION

SET NOCOUNT ON;

;WITH ActiveOwners AS (
    SELECT
        m.[MerchantAccountId],
        COUNT(*) AS ActiveOwnerCount
    FROM [dbo].[MerchantAccountMemberships] m
    WHERE m.[Role] = 1 AND m.[Status] = 1
    GROUP BY m.[MerchantAccountId]
)
SELECT
    ma.[Id] AS MerchantAccountId,
    ma.[FoundingOwnerMembershipId],
    m.[Id] AS MembershipId,
    m.[UserId],
    m.[Role],
    m.[Status],
    N'DUPLICATE_ACTIVE_OWNER' AS ConflictType
FROM [dbo].[MerchantAccountMemberships] m
INNER JOIN ActiveOwners ao ON ao.[MerchantAccountId] = m.[MerchantAccountId]
INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[Id] = m.[MerchantAccountId]
WHERE m.[Role] = 1
  AND m.[Status] = 1
  AND ao.ActiveOwnerCount > 1

UNION ALL

SELECT
    ma.[Id] AS MerchantAccountId,
    ma.[FoundingOwnerMembershipId],
    m.[Id] AS MembershipId,
    m.[UserId],
    m.[Role],
    m.[Status],
    N'ACTIVE_OWNER_WITHOUT_FOUNDER_DESIGNATION' AS ConflictType
FROM [dbo].[MerchantAccountMemberships] m
INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[Id] = m.[MerchantAccountId]
WHERE m.[Role] = 1
  AND m.[Status] = 1
  AND ma.[FoundingOwnerMembershipId] IS NULL

UNION ALL

SELECT
    ma.[Id] AS MerchantAccountId,
    ma.[FoundingOwnerMembershipId],
    m.[Id] AS MembershipId,
    m.[UserId],
    m.[Role],
    m.[Status],
    N'ACTIVE_OWNER_FOUNDER_MISMATCH' AS ConflictType
FROM [dbo].[MerchantAccountMemberships] m
INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[Id] = m.[MerchantAccountId]
WHERE m.[Role] = 1
  AND m.[Status] = 1
  AND ma.[FoundingOwnerMembershipId] IS NOT NULL
  AND ma.[FoundingOwnerMembershipId] <> m.[Id]

UNION ALL

SELECT
    ma.[Id] AS MerchantAccountId,
    ma.[FoundingOwnerMembershipId],
    m.[Id] AS MembershipId,
    m.[UserId],
    m.[Role],
    m.[Status],
    N'INVALID_FOUNDER_DESIGNATION' AS ConflictType
FROM [dbo].[MerchantAccounts] ma
LEFT JOIN [dbo].[MerchantAccountMemberships] m
    ON m.[MerchantAccountId] = ma.[Id]
   AND m.[Id] = ma.[FoundingOwnerMembershipId]
WHERE ma.[FoundingOwnerMembershipId] IS NOT NULL
  AND (
      m.[Id] IS NULL
      OR m.[Role] <> 1
      OR m.[Status] <> 1
  )
ORDER BY MerchantAccountId, ConflictType, MembershipId;
