# Windows development quick start

Run commands from the correct project directory.

## Backend (.NET 10)

Open PowerShell at the repository root (the folder containing `RetailFlow.slnx`):

```powershell
dotnet --version
dotnet restore RetailFlow.slnx
dotnet build RetailFlow.slnx
dotnet test RetailFlow.slnx
dotnet run --project src/RetailFlow.Api/RetailFlow.Api.csproj
```

The repository `global.json` pins the SDK used by this solution. Use the installed matching .NET SDK.

## Frontend (React / Vite)

The `package.json` and `package-lock.json` are inside `web`, not at the repository root. Run npm commands only after changing directory:

```powershell
cd web
node --version
npm ci
npm run typecheck
npm test
npm run build
```

The required Node version is declared in `web/.nvmrc` and `web/package.json` `engines`. Install a compatible Node release before running `npm ci`.

To start the frontend development server:

```powershell
npm run dev
```

Keep the API and frontend terminals separate when developing locally.

## Category localization fields

`Categories.NameAr` and `Categories.IconKey` are included in the existing
`20261209200000_AddElectronicsCatalogTemplate` migration. The latest model maps
those columns and the public/merchant category contracts expose them. If that
migration has already been applied, do not create or apply a duplicate migration
for those two columns.
