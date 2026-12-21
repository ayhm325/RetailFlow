using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Catalog;

/// <summary>
/// Public SEO endpoints (<c>/robots.txt</c>, <c>/sitemap.xml</c>) and server-side
/// HTML metadata / Open Graph resolution for multi-tenant SPA routes.
/// </summary>
public static partial class StorefrontSeoEndpoints
{
    private const string DefaultTitle = "RetailFlow — Commerce Workspace";
    private const string DefaultDescription = "RetailFlow — a bilingual commerce storefront and merchant operations workspace.";

    // Sitemaps.org protocol limits: 50,000 URLs and 50 MB (52,428,800 bytes) uncompressed per file.
    internal const int MaxSitemapUrls = 50_000;
    internal const int MaxSitemapUtf8Bytes = 50 * 1024 * 1024;
    private static readonly TimeSpan SitemapCacheDuration = TimeSpan.FromMinutes(5);
    private const int MaxSitemapCacheOrigins = 4;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CachedSitemap> SitemapCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim SitemapCacheLock = new(1, 1);

    private sealed record CachedSitemap(string Xml, DateTimeOffset ExpiresAtUtc);

    private static readonly string[] PrivateStoreSegments =
    [
        "merchant",
        "auth",
        "account",
        "orders",
        "cart",
        "checkout",
        "track",
        "saved",
        "compare",
    ];

    public static WebApplication MapStorefrontSeoEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/robots.txt", GetRobotsTxt)
            .WithName("GetRobotsTxt")
            .Produces(StatusCodes.Status200OK, contentType: "text/plain");

        app.MapGet("/sitemap.xml", GetSitemapXmlAsync)
            .WithName("GetSitemapXml")
            .Produces(StatusCodes.Status200OK, contentType: "application/xml");

        return app;
    }

    private static IResult GetRobotsTxt(HttpContext httpContext)
    {
        var origin = BuildRequestOrigin(httpContext.Request);
        var builder = new StringBuilder()
            .AppendLine("User-agent: *")
            .AppendLine("Allow: /")
            .AppendLine("Disallow: /api/")
            .AppendLine("Disallow: /platform");

        foreach (var segment in PrivateStoreSegments)
        {
            builder.Append("Disallow: /s/*/").AppendLine(segment);
        }

        if (!string.IsNullOrEmpty(origin))
        {
            builder.Append("Sitemap: ").Append(origin).AppendLine("/sitemap.xml");
        }

        httpContext.Response.Headers.CacheControl = "public, max-age=3600";
        return TypedResults.Text(builder.ToString(), "text/plain; charset=utf-8");
    }

    private static async Task<IResult> GetSitemapXmlAsync(
        HttpContext httpContext,
        RetailFlowDbContext dbContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var origin = BuildRequestOrigin(httpContext.Request);
        var now = DateTimeOffset.UtcNow;

        if (SitemapCache.TryGetValue(origin, out var cached) && cached.ExpiresAtUtc > now)
        {
            httpContext.Response.Headers.CacheControl = "public, max-age=300, stale-while-revalidate=600";
            return TypedResults.Text(cached.Xml, "application/xml; charset=utf-8");
        }

        await SitemapCacheLock.WaitAsync(cancellationToken);
        try
        {
            now = DateTimeOffset.UtcNow;
            if (SitemapCache.TryGetValue(origin, out cached) && cached.ExpiresAtUtc > now)
            {
                httpContext.Response.Headers.CacheControl = "public, max-age=300, stale-while-revalidate=600";
                return TypedResults.Text(cached.Xml, "application/xml; charset=utf-8");
            }

            var (xml, urlCount, truncated) = await BuildBoundedSitemapXmlAsync(origin, dbContext, cancellationToken);
            if (truncated)
            {
                loggerFactory.CreateLogger("StorefrontSeoEndpoints")
                    .LogWarning(
                        "Sitemap reached protocol limit for Origin={Origin}: UrlCount={UrlCount}, MaxUrls={MaxUrls}, MaxBytes={MaxBytes}. Consider partitioning with a sitemap index.",
                        origin,
                        urlCount,
                        MaxSitemapUrls,
                        MaxSitemapUtf8Bytes);
            }

            if (SitemapCache.Count >= MaxSitemapCacheOrigins && !SitemapCache.ContainsKey(origin))
            {
                // Evict expired entries first, then oldest entry if still at capacity.
                foreach (var kv in SitemapCache)
                {
                    if (kv.Value.ExpiresAtUtc <= now)
                    {
                        SitemapCache.TryRemove(kv.Key, out _);
                    }
                }
                if (SitemapCache.Count >= MaxSitemapCacheOrigins)
                {
                    var oldestKey = SitemapCache.OrderBy(kv => kv.Value.ExpiresAtUtc).Select(kv => kv.Key).FirstOrDefault();
                    if (oldestKey is not null)
                    {
                        SitemapCache.TryRemove(oldestKey, out _);
                    }
                }
            }
            SitemapCache[origin] = new CachedSitemap(xml, now.Add(SitemapCacheDuration));

            httpContext.Response.Headers.CacheControl = "public, max-age=300, stale-while-revalidate=600";
            return TypedResults.Text(xml, "application/xml; charset=utf-8");
        }
        finally
        {
            SitemapCacheLock.Release();
        }
    }

    internal static async Task<(string Xml, int UrlCount, bool Truncated)> BuildBoundedSitemapXmlAsync(
        string origin,
        RetailFlowDbContext dbContext,
        CancellationToken cancellationToken,
        int maxUrls = MaxSitemapUrls,
        int maxUtf8Bytes = MaxSitemapUtf8Bytes)
    {
        var activeStores = await dbContext.Stores.AsNoTracking()
            .Where(s => s.Status == StoreStatus.Active)
            .Select(s => new { s.Id, s.Slug })
            .OrderBy(s => s.Slug)
            .Take(maxUrls + 1)
            .ToListAsync(cancellationToken);

        var candidateUrls = new List<string>();
        var truncatedByQuery = false;

        foreach (var store in activeStores)
        {
            var encodedSlug = Uri.EscapeDataString(store.Slug);
            var storeBase = $"{origin}/s/{encodedSlug}";
            foreach (var storeUrl in new[]
            {
                storeBase,
                $"{storeBase}/shop",
                $"{storeBase}/categories",
                $"{storeBase}/brands",
                $"{storeBase}/deals",
                $"{storeBase}/new-arrivals",
                $"{storeBase}/about",
                $"{storeBase}/return-policy",
                $"{storeBase}/privacy-policy",
                $"{storeBase}/terms",
            })
            {
                if (candidateUrls.Count >= maxUrls)
                {
                    truncatedByQuery = true;
                    break;
                }
                candidateUrls.Add(storeUrl);
            }
            if (truncatedByQuery)
            {
                break;
            }
        }

        if (!truncatedByQuery && activeStores.Count > 0)
        {
            var storeSlugById = activeStores.ToDictionary(s => s.Id, s => Uri.EscapeDataString(s.Slug));
            var activeStoreIds = storeSlugById.Keys.ToArray();

            var remainingForCategories = maxUrls - candidateUrls.Count;
            if (remainingForCategories > 0)
            {
                var categories = await dbContext.Categories.AsNoTracking()
                    .Where(c => activeStoreIds.Contains(c.StoreId) && c.IsActive)
                    .Select(c => new { c.StoreId, c.Id, c.Slug })
                    .OrderBy(c => c.Slug)
                    .ThenBy(c => c.StoreId)
                    .ThenBy(c => c.Id)
                    .Take(remainingForCategories + 1)
                    .ToListAsync(cancellationToken);

                if (categories.Count > remainingForCategories)
                {
                    truncatedByQuery = true;
                }
                foreach (var category in categories.Take(remainingForCategories))
                {
                    candidateUrls.Add($"{origin}/s/{storeSlugById[category.StoreId]}/category/{Uri.EscapeDataString(category.Slug)}");
                }
            }
            else if (await dbContext.Categories.AsNoTracking()
                .AnyAsync(c => activeStoreIds.Contains(c.StoreId) && c.IsActive, cancellationToken))
            {
                truncatedByQuery = true;
            }

            if (!truncatedByQuery)
            {
                var remainingForProducts = maxUrls - candidateUrls.Count;
                if (remainingForProducts > 0)
                {
                    var products = await dbContext.Products.AsNoTracking()
                        .Where(p => activeStoreIds.Contains(p.StoreId) && p.Status == ProductStatus.Published)
                        .Select(p => new { p.StoreId, p.Id })
                        .OrderBy(p => p.Id)
                        .Take(remainingForProducts + 1)
                        .ToListAsync(cancellationToken);

                    if (products.Count > remainingForProducts)
                    {
                        truncatedByQuery = true;
                    }
                    foreach (var product in products.Take(remainingForProducts))
                    {
                        candidateUrls.Add($"{origin}/s/{storeSlugById[product.StoreId]}/products/{product.Id}");
                    }
                }
                else if (await dbContext.Products.AsNoTracking()
                    .AnyAsync(p => activeStoreIds.Contains(p.StoreId) && p.Status == ProductStatus.Published, cancellationToken))
                {
                    truncatedByQuery = true;
                }
            }
        }

        var (xml, urlCount, truncatedBySerializer) = BuildBoundedSitemapXmlFromUrls(candidateUrls, maxUrls, maxUtf8Bytes);
        return (xml, urlCount, truncatedByQuery || truncatedBySerializer);
    }

    internal static (string Xml, int UrlCount, bool Truncated) BuildBoundedSitemapXmlFromUrls(
        IEnumerable<string> urls,
        int maxUrls = MaxSitemapUrls,
        int maxUtf8Bytes = MaxSitemapUtf8Bytes)
    {
        ArgumentNullException.ThrowIfNull(urls);

        const string xmlHeader = "<?xml version=\"1.0\" encoding=\"utf-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">";
        const string xmlFooter = "</urlset>";
        var headerFooterBytes = Encoding.UTF8.GetByteCount(xmlHeader) + Encoding.UTF8.GetByteCount(xmlFooter);

        var body = new StringBuilder(xmlHeader);
        var currentBytes = headerFooterBytes;
        var urlCount = 0;
        var truncated = false;

        foreach (var loc in urls)
        {
            var escapedLoc = SecurityElementEscape(loc);
            var entry = $"<url><loc>{escapedLoc}</loc></url>";
            var entryBytes = Encoding.UTF8.GetByteCount(entry);

            if (urlCount >= maxUrls || (currentBytes + entryBytes) > maxUtf8Bytes)
            {
                truncated = true;
                break;
            }

            body.Append(entry);
            currentBytes += entryBytes;
            urlCount++;
        }

        body.Append(xmlFooter);
        return (body.ToString(), urlCount, truncated);
    }

    private static string SecurityElementEscape(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);

    internal static async Task<HtmlMetadata> ResolveHtmlMetadataAsync(
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var path = httpContext.Request.Path.Value ?? "/";
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var origin = BuildRequestOrigin(httpContext.Request);
        var canonicalUrl = string.IsNullOrEmpty(origin) ? null : $"{origin}{path}";

        if (segments.Length >= 1 && string.Equals(segments[0], "platform", StringComparison.OrdinalIgnoreCase))
        {
            return new HtmlMetadata(
                "Platform Console | RetailFlow",
                DefaultDescription,
                "noindex, nofollow",
                canonicalUrl,
                "website",
                null);
        }

        if (segments.Length < 2 || !string.Equals(segments[0], "s", StringComparison.OrdinalIgnoreCase))
        {
            return new HtmlMetadata(DefaultTitle, DefaultDescription, null, canonicalUrl, "website", null);
        }

        var storeSlug = segments[1].Trim().ToLowerInvariant();
        if (segments.Length >= 3 && PrivateStoreSegments.Contains(segments[2], StringComparer.OrdinalIgnoreCase))
        {
            return new HtmlMetadata(
                DefaultTitle,
                DefaultDescription,
                "noindex, nofollow",
                canonicalUrl,
                "website",
                null);
        }

        var dbContext = httpContext.RequestServices.GetService<RetailFlowDbContext>();
        if (dbContext is null)
        {
            return new HtmlMetadata(DefaultTitle, DefaultDescription, null, canonicalUrl, "website", null);
        }

        try
        {
            var store = await dbContext.Stores.AsNoTracking()
                .Where(s => s.Slug == storeSlug && s.Status == StoreStatus.Active)
                .Select(s => new { s.Id, s.Name, s.LogoUrl })
                .FirstOrDefaultAsync(cancellationToken);

            if (store is null)
            {
                return new HtmlMetadata(DefaultTitle, DefaultDescription, "noindex, nofollow", canonicalUrl, "website", null);
            }

            if (segments.Length >= 4 &&
                string.Equals(segments[2], "products", StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParse(segments[3], out var productId))
            {
                var currencyCode = await dbContext.StoreSettings.AsNoTracking()
                    .Where(ss => ss.StoreId == store.Id)
                    .Select(ss => ss.Currency != null ? ss.Currency.Code : "JOD")
                    .FirstOrDefaultAsync(cancellationToken) ?? "JOD";

                var product = await dbContext.Products.AsNoTracking()
                    .Where(p => p.Id == productId && p.StoreId == store.Id && p.Status == ProductStatus.Published)
                    .Select(p => new
                    {
                        p.Name,
                        p.Description,
                        p.Sku,
                        p.Price,
                        BrandName = p.Brand != null && p.Brand.IsActive ? p.Brand.Name : null,
                        IsAvailable = p.HasVariants
                            ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                            : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved),
                        ImageUrl = p.Images
                            .OrderBy(i => i.SortOrder)
                            .ThenBy(i => i.Id)
                            .Select(i => i.ImageUrl)
                            .FirstOrDefault(),
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (product is not null)
                {
                    var productDescription = TruncateDescription(product.Description)
                        ?? $"Browse {product.Name} at {store.Name}.";
                    var imageUrl = SafeHttpsImageUrl(product.ImageUrl) ?? SafeHttpsImageUrl(store.LogoUrl);
                    var jsonLd = BuildProductJsonLd(
                        product.Name,
                        productDescription,
                        product.Sku,
                        product.BrandName,
                        imageUrl,
                        canonicalUrl,
                        product.Price,
                        currencyCode,
                        product.IsAvailable);
                    return new HtmlMetadata(
                        $"{product.Name} | {store.Name}",
                        productDescription,
                        null,
                        canonicalUrl,
                        "product",
                        imageUrl,
                        jsonLd);
                }
            }

            return new HtmlMetadata(
                $"{store.Name} — Online Store",
                $"Shop products and categories online at {store.Name}.",
                null,
                canonicalUrl,
                "website",
                SafeHttpsImageUrl(store.LogoUrl));
        }
        catch
        {
            return new HtmlMetadata(DefaultTitle, DefaultDescription, null, canonicalUrl, "website", null);
        }
    }

    internal static string InjectMetadataIntoHtml(string html, HtmlMetadata metadata, string? cspNonce = null)
    {
        var encodedTitle = WebUtility.HtmlEncode(metadata.Title);
        var encodedDescription = WebUtility.HtmlEncode(metadata.Description);

        html = TitleTagRegex().Replace(html, $"<title>{encodedTitle}</title>", 1);
        html = MetaDescriptionRegex().Replace(
            html,
            $"<meta name=\"description\" content=\"{encodedDescription}\" />",
            1);

        var extraTags = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(metadata.Robots))
        {
            extraTags.Append("  <meta name=\"robots\" content=\"")
                .Append(WebUtility.HtmlEncode(metadata.Robots))
                .AppendLine("\" />");
        }

        extraTags.Append("  <meta property=\"og:type\" content=\"")
            .Append(WebUtility.HtmlEncode(metadata.OgType))
            .AppendLine("\" />");
        extraTags.Append("  <meta property=\"og:title\" content=\"")
            .Append(encodedTitle)
            .AppendLine("\" />");
        extraTags.Append("  <meta property=\"og:description\" content=\"")
            .Append(encodedDescription)
            .AppendLine("\" />");

        if (!string.IsNullOrWhiteSpace(metadata.CanonicalUrl))
        {
            var encodedCanonical = WebUtility.HtmlEncode(metadata.CanonicalUrl);
            extraTags.Append("  <meta property=\"og:url\" content=\"").Append(encodedCanonical).AppendLine("\" />");
            extraTags.Append("  <link rel=\"canonical\" href=\"").Append(encodedCanonical).AppendLine("\" />");
        }

        if (!string.IsNullOrWhiteSpace(metadata.OgImageUrl))
        {
            extraTags.Append("  <meta property=\"og:image\" content=\"")
                .Append(WebUtility.HtmlEncode(metadata.OgImageUrl))
                .AppendLine("\" />");
        }

        if (!string.IsNullOrWhiteSpace(metadata.JsonLd))
        {
            var nonceAttr = !string.IsNullOrWhiteSpace(cspNonce)
                ? $" nonce=\"{WebUtility.HtmlEncode(cspNonce)}\""
                : string.Empty;
            extraTags.Append("  <script type=\"application/ld+json\"")
                .Append(nonceAttr)
                .Append('>')
                .Append(metadata.JsonLd.Replace("</", "<\\/", StringComparison.Ordinal))
                .AppendLine("</script>");
        }

        var headCloseIndex = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return headCloseIndex >= 0
            ? html.Insert(headCloseIndex, extraTags.ToString())
            : $"{extraTags}{html}";
    }

    private static string BuildProductJsonLd(
        string name,
        string description,
        string? sku,
        string? brandName,
        string? imageUrl,
        string? url,
        decimal price,
        string currencyCode,
        bool isAvailable)
    {
        var payload = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Product",
            ["name"] = name,
            ["description"] = description,
        };
        if (!string.IsNullOrWhiteSpace(sku)) payload["sku"] = sku;
        if (!string.IsNullOrWhiteSpace(imageUrl)) payload["image"] = new[] { imageUrl };
        if (!string.IsNullOrWhiteSpace(brandName))
        {
            payload["brand"] = new Dictionary<string, string>
            {
                ["@type"] = "Brand",
                ["name"] = brandName,
            };
        }

        var offer = new Dictionary<string, object?>
        {
            ["@type"] = "Offer",
            ["price"] = price.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            ["priceCurrency"] = currencyCode,
            ["availability"] = isAvailable
                ? "https://schema.org/InStock"
                : "https://schema.org/OutOfStock",
        };
        if (!string.IsNullOrWhiteSpace(url)) offer["url"] = url;
        payload["offers"] = offer;

        return JsonSerializer.Serialize(payload);
    }

    private static string BuildRequestOrigin(HttpRequest request)
    {
        if (!request.Host.HasValue)
        {
            return string.Empty;
        }

        return $"{request.Scheme}://{request.Host.Value}";
    }

    private static string? SafeHttpsImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
            string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            ? uri.AbsoluteUri
            : null;
    }

    private static string? TruncateDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var singleLine = string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return singleLine.Length <= 160 ? singleLine : $"{singleLine[..157]}...";
    }

    [GeneratedRegex("<title>.*?</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleTagRegex();

    [GeneratedRegex("<meta\\s+name=\"description\"\\s+content=\"[^\"]*\"\\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaDescriptionRegex();

    internal sealed record HtmlMetadata(
        string Title,
        string Description,
        string? Robots,
        string? CanonicalUrl,
        string OgType,
        string? OgImageUrl,
        string? JsonLd = null);
}
