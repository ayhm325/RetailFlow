NexaCoreCatalogSeeder Program.cs replacement

1. Back up your existing tools/NexaCoreCatalogSeeder/Program.cs.
2. Extract this archive at the RetailFlow repository root, preserving paths.
3. Build: dotnet build tools/NexaCoreCatalogSeeder/NexaCoreCatalogSeeder.csproj
4. Only after a successful build, run the seeder in Development with the intended local connection string.

This CLI registers ephemeral Data Protection, IHttpContextAccessor, and core Authentication services for Identity DI validation. It does not register cookie schemes or configure production API authentication.
