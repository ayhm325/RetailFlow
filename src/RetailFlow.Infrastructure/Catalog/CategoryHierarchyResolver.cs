namespace RetailFlow.Infrastructure.Catalog;

internal sealed record CategoryHierarchyNode(Guid Id, Guid? ParentCategoryId, bool IsActive);

internal static class CategoryHierarchyResolver
{
    // Finalizing each walked path memoizes its result, so later descendants reuse prior work.
    internal static HashSet<Guid> ResolveVisibleCategoryIds(IReadOnlyList<CategoryHierarchyNode> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        var byId = categories.ToDictionary(category => category.Id);
        var visibilityById = new Dictionary<Guid, bool>(categories.Count);

        foreach (var category in categories)
        {
            if (visibilityById.ContainsKey(category.Id))
            {
                continue;
            }

            var path = new List<Guid>();
            var pathIds = new HashSet<Guid>();
            var current = category;
            var isVisible = false;

            while (true)
            {
                if (visibilityById.TryGetValue(current.Id, out isVisible))
                {
                    break;
                }

                if (!current.IsActive)
                {
                    visibilityById[current.Id] = false;
                    isVisible = false;
                    break;
                }

                if (!pathIds.Add(current.Id))
                {
                    // Any node whose ancestry reaches a cycle is not public.
                    isVisible = false;
                    break;
                }

                path.Add(current.Id);
                if (!current.ParentCategoryId.HasValue)
                {
                    isVisible = true;
                    break;
                }

                if (!byId.TryGetValue(current.ParentCategoryId.Value, out var parent))
                {
                    isVisible = false;
                    break;
                }

                current = parent;
            }

            foreach (var categoryId in path)
            {
                visibilityById[categoryId] = isVisible;
            }
        }

        return visibilityById
            .Where(pair => pair.Value)
            .Select(pair => pair.Key)
            .ToHashSet();
    }
}
