# Domain Test Compatibility Fix

This package resolves the three compile errors reported in `ElectronicsCatalogDomainTests.cs`.

- `ProductSpecification.NormalizedName`: computed `[NotMapped]` value; collapses repeated whitespace and preserves casing.
- `ProductSpecification.NormalizedValue`: computed `[NotMapped]` value; collapses repeated whitespace and applies invariant uppercase.
- `Product.Create`: a trailing optional `regularPrice` compatibility alias maps to the existing `CompareAtPrice` domain field. Supplying both names is rejected. The existing rule remains: the reference price must be greater than the selling price.

The computed normalized properties are explicitly ignored by EF Core and do not add or alter database columns. No migration is required.

Run:
```powershell
dotnet clean RetailFlow.slnx
dotnet build RetailFlow.slnx
dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj
```
