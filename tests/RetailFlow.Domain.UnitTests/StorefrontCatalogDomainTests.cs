using RetailFlow.Domain.Catalog;

namespace RetailFlow.Domain.UnitTests;

public sealed class StorefrontCatalogDomainTests
{
    [Fact]
    public void Brand_Create_NormalizesSlugAndTrimsOptionalValues()
    {
        var brand = Brand.Create(Guid.NewGuid(), Guid.NewGuid(), "  ASUS  ", " ASUS ",
            "https://cdn.example.test/asus.svg", "  Components  ", true, 4);

        Assert.Equal("ASUS", brand.Name);
        Assert.Equal("asus", brand.Slug);
        Assert.Equal("Components", brand.Description);
        Assert.Equal(4, brand.SortOrder);
    }

    [Theory]
    [InlineData("ASUS / ROG")]
    [InlineData("-asus")]
    [InlineData("asus--rog")]
    public void Brand_Create_RejectsNonCanonicalSlugs(string slug)
    {
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), Guid.NewGuid(), "ASUS", slug));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    public void Brand_Create_RejectsNonHttpLogoUrls(string logoUrl)
    {
        Assert.Throws<ArgumentException>(() => Brand.Create(
            Guid.NewGuid(), Guid.NewGuid(), "ASUS", "asus", logoUrl));
    }

    [Fact]
    public void Category_Create_PreservesParentAndCatalogMetadata()
    {
        var storeId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var category = Category.Create(Guid.NewGuid(), storeId, "AMD Motherboards", "AMD-MOTHERBOARDS",
            true, 2, parentId, "AMD chipset boards", "https://cdn.example.test/amd-board.webp");

        Assert.Equal(parentId, category.ParentCategoryId);
        Assert.Equal("amd-motherboards", category.Slug);
        Assert.Equal("AMD chipset boards", category.Description);
        Assert.Equal("https://cdn.example.test/amd-board.webp", category.ImageUrl);
    }

    [Fact]
    public void Category_Update_RejectsSelfParent()
    {
        var category = Category.Create(Guid.NewGuid(), Guid.NewGuid(), "Motherboards", "motherboards");
        Assert.Throws<ArgumentException>(() => category.Update("Motherboards", "motherboards", true, 0, category.Id));
    }

    [Fact]
    public void ProductSpecification_Create_TrimsAndValidatesSpecificationFields()
    {
        var specification = ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "  Memory  ", " Capacity ", " 32 GB ", 1);

        Assert.Equal("Memory", specification.GroupName);
        Assert.Equal("Capacity", specification.Name);
        Assert.Equal("32 GB", specification.Value);
        Assert.Equal(1, specification.SortOrder);
    }
}
