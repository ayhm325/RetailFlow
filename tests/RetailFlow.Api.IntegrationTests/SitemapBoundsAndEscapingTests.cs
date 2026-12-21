using System.Text;

using RetailFlow.Api.Catalog;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Unit tests for WP-02A sitemap serialization bounds, XML escaping, Unicode UTF-8 byte limits,
/// and exact boundary truncation semantics.
/// </summary>
public sealed class SitemapBoundsAndEscapingTests
{
    [Fact]
    public void EmptySitemap_ProducesValidEmptyUrlset()
    {
        var (xml, count, truncated) = StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls([]);

        Assert.Equal(0, count);
        Assert.False(truncated);
        Assert.Equal(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"></urlset>",
            xml);
    }

    [Fact]
    public void ExactUrlLimit_DoesNotTruncate_AndOneMoreUrlTruncates()
    {
        var urls = Enumerable.Range(1, 5).Select(i => $"https://shop.example.test/p/{i}").ToArray();

        var (exactXml, exactCount, exactTruncated) =
            StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls(urls, maxUrls: 5, maxUtf8Bytes: 1024 * 1024);
        Assert.Equal(5, exactCount);
        Assert.False(exactTruncated);
        Assert.Contains("https://shop.example.test/p/5", exactXml, StringComparison.Ordinal);

        var (overXml, overCount, overTruncated) =
            StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls(urls, maxUrls: 4, maxUtf8Bytes: 1024 * 1024);
        Assert.Equal(4, overCount);
        Assert.True(overTruncated);
        Assert.DoesNotContain("https://shop.example.test/p/5", overXml, StringComparison.Ordinal);
    }

    [Fact]
    public void ByteLimitReachedBeforeUrlLimit_EnforcesExactSerializedUtf8Bytes()
    {
        const string headerFooter =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"></urlset>";
        // Raw URL has '&' which expands from 1 byte to 5 bytes ('&amp;') in XML.
        var entryUrl = "https://shop.example.test/p?a=1&b=2";
        var expectedOneEntry = $"<url><loc>https://shop.example.test/p?a=1&amp;b=2</loc></url>";
        var maxBytesForOneEntry =
            Encoding.UTF8.GetByteCount(headerFooter) + Encoding.UTF8.GetByteCount(expectedOneEntry);

        var (xml, count, truncated) = StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls(
            [entryUrl, entryUrl],
            maxUrls: 50,
            maxUtf8Bytes: maxBytesForOneEntry);

        Assert.Equal(1, count);
        Assert.True(truncated);
        Assert.Equal(maxBytesForOneEntry, Encoding.UTF8.GetByteCount(xml));
        Assert.Contains("&amp;", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void XmlEscapingAndUnicodeUrls_AreEscapedAndDeterministic()
    {
        var urls = new[]
        {
            "https://shop.example.test/s/متجر?x=1&y=\"2\"<'3'>",
            "https://shop.example.test/s/alpha",
        };

        var (xml1, count1, truncated1) = StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls(urls);
        var (xml2, count2, truncated2) = StorefrontSeoEndpoints.BuildBoundedSitemapXmlFromUrls(urls);

        Assert.Equal(2, count1);
        Assert.False(truncated1);
        Assert.Equal(count1, count2);
        Assert.Equal(truncated1, truncated2);
        Assert.Equal(xml1, xml2);
        Assert.Contains("&amp;", xml1, StringComparison.Ordinal);
        Assert.Contains("&quot;", xml1, StringComparison.Ordinal);
        Assert.Contains("&lt;", xml1, StringComparison.Ordinal);
        Assert.Contains("&gt;", xml1, StringComparison.Ordinal);
        Assert.Contains("&apos;", xml1, StringComparison.Ordinal);
        Assert.Contains("متجر", xml1, StringComparison.Ordinal);
    }
}
