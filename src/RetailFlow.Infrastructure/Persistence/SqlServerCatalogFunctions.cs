using System;

namespace RetailFlow.Infrastructure.Persistence;

/// <summary>
/// SQL Server functions used in translated EF Core queries.
/// These methods must only be invoked inside IQueryable expressions.
/// </summary>
public static class SqlServerCatalogFunctions
{
    /// <summary>
    /// Returns SQL Server CHECKSUM(productId, seed) for deterministic seeded catalog ordering.
    /// CHECKSUM collisions are handled by the caller with ProductId as a secondary sort key.
    /// </summary>
    public static int SeededRandomSortKey(Guid productId, int seed)
        => throw new NotSupportedException("This method is only supported inside EF Core SQL-translated queries.");
}
