namespace RetailFlow.Domain.Catalog;

internal static class CatalogImageUrl
{
    public static string Validate(string value, string paramName, string label)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{label} must be an absolute HTTPS URL.", paramName);
        }

        return value;
    }
}
