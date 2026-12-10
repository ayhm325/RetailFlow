[CmdletBinding()]
param(
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$SqlServer = "."
)

$ErrorActionPreference = "Stop"

# Integration tests create databases named RetailFlowTest_<32 hex chars>
# using a master connection, then drop only the database they created.
# Do not point this variable at the runtime RetailFlowProduct database.
$env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = "Server=$SqlServer;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;Application Name=RetailFlow.IntegrationTests"
$env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = $SqlServer

Write-Host "Running RetailFlow SQL integration tests against server '$SqlServer'." -ForegroundColor Cyan
Write-Host "Test databases use the RetailFlowTest_<guid> naming pattern and are disposable." -ForegroundColor Yellow

dotnet test "tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj"
if ($LASTEXITCODE -ne 0) {
    throw "SQL integration tests failed with exit code $LASTEXITCODE."
}
