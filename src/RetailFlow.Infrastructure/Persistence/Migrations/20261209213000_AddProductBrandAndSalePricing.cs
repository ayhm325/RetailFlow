using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations;

/// <summary>
/// Compatibility bridge for an earlier catalog migration branch.
/// The preceding AddElectronicsCatalogTemplate migration already created the
/// tenant-scoped Brands relation and legacy Products.RegularPrice column.
/// The current model uses BrandId and CompareAtPrice, so no denormalized
/// BrandName/BrandSlug columns are added here.
/// </summary>
public partial class AddProductBrandAndSalePricing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Intentionally empty.
        // The actual schema reconciliation is performed by
        // AddStorefrontCatalogCapabilities after inspecting the applied base migration.
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Intentionally empty. This migration is a compatibility bridge only.
    }
}
