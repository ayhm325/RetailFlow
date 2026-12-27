---
name: retailflow-local-verification
description: >-
  Run local SQL Server integration tests, Playwright frontend E2E tests,
  pre-commit checks, and GitHub Actions CI inspection reliably on Windows
  PowerShell 5.1 for RetailFlow. Use when executing tests, debugging CI runs,
  or preparing commits in this repository.
---

# RetailFlow Local Verification (Windows / PowerShell 5.1)

## 1. SQL Server Integration Tests
- Build/test with `-c Release` so a running local `RetailFlow.Api` process does not lock `bin/Debug`.
- Use LocalDB integrated auth without `TrustServerCertificate=True`:
  ```powershell
  $env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true'
  $env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = '(localdb)\MSSQLLocalDB'
  dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --filter "<Filter>"
  ```
- Expected env-gated prerequisites when running the full suite locally:
  - `LiveRedis*` tests require Redis.
  - `PublishedArtifactIntegrationTests` requires `RETAILFLOW_PUBLISH_DIRECTORY` pointing to a real published Product Host directory.
  - `ApplicationRestoreDrillIntegrationTests` requires restore drill prerequisites.

## 2. Frontend & Local Playwright Mocked E2E
- Run standard checks in `web/`: `typecheck`, `lint`, `vitest`, `vite build`.
- For local mocked Playwright specs, target `vite dev` over HTTPS (`PLAYWRIGHT_BASE_URL=https://127.0.0.1:4173`). Do **not** use `vite preview` — it fails the production CSP nonce meta tag guard by design.

## 3. GitHub Actions Inspection in PowerShell 5.1
- Avoid `--jq` filters with inner escaped quotes (e.g., `\"success\"`) in PowerShell 5.1 — they fail with `accepts at most 1 arg(s)`. Fetch JSON and parse with `ConvertFrom-Json`:
  ```powershell
  gh run view <run-id> --json conclusion,status,jobs | ConvertFrom-Json
  ```
- To inspect a failed job log:
  ```powershell
  gh run view <run-id> --job <job-id> --log-failed
  ```

## 4. Pre-Commit Hygiene
- Run `git diff --check` before staging/committing to catch trailing double-spaces in Markdown reports.
- Verify `ci.yml` branch trigger match (`main`, `feature/**`, `fix/**`, `security/**`) before pushing a new branch; `docs/**` branches only trigger CI on `pull_request` (`'**'`).

## 5. Repository File & Count Audits
- Use `git ls-files` instead of `Get-ChildItem -Recurse` when counting `src/` or `tests/` files so `bin/` and `obj/` outputs are excluded.
- In `git ls-files` pathspecs, `dir/**/*.cs` misses flat files directly inside `dir/` — pass both patterns (e.g., `git ls-files "src/RetailFlow.Api/**/*.cs" "src/RetailFlow.Api/*.cs"` or `git ls-files "tests/RetailFlow.Domain.UnitTests/*.cs"`).
