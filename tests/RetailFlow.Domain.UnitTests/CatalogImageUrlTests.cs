using RetailFlow.Domain.Catalog;

namespace RetailFlow.Domain.UnitTests;

public sealed class CatalogImageUrlTests
{
    [Theory]
    [InlineData("https://cdn.example.com/item.webp")]
    [InlineData("https://images.retailflow.test/brands/intel.png")]
    public void CatalogImageUrls_AcceptAbsoluteHttpsUrls(string url)
    {
        var storeId = Guid.NewGuid();
        var brand = Brand.Create(Guid.NewGuid(), storeId, "Intel", "intel", url);
        var category = Category.Create(Guid.NewGuid(), storeId, "Processors", "processors", imageUrl: url);
        var image = ProductImage.Create(Guid.NewGuid(), storeId, Guid.NewGuid(), url, 0, "alt");

        Assert.Equal(url, brand.LogoUrl);
        Assert.Equal(url, category.ImageUrl);
        Assert.Equal(url, image.ImageUrl);
    }

    [Theory]
    [InlineData("http://cdn.example.com/item.webp")]
    [InlineData("/relative/path.png")]
    [InlineData("//cdn.example.com/item.webp")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/svg+xml,<svg></svg>")]
    public void CatalogImageUrls_RejectInsecureRelativeOrInvalidSchemes(string url)
    {
        var storeId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), storeId, "Intel", "intel", url));
        Assert.Throws<ArgumentException>(() => Category.Create(Guid.NewGuid(), storeId, "Processors", "processors", imageUrl: url));
        Assert.Throws<ArgumentException>(() => ProductImage.Create(Guid.NewGuid(), storeId, Guid.NewGuid(), url, 0, "alt"));
    }
}
