<#
.SYNOPSIS
Bounded, safe HTTP load-baseline runner for RetailFlow (GAP-018).
Run ONLY against an isolated performance/staging target, never production or shared dev DBs.
#>
param(
    [Parameter(Mandatory = $true)][string]$BaseUrl,
    [Parameter(Mandatory = $true)][string]$StoreSlug,
    [int]$MaxConcurrency = 10,
    [int]$MaxDurationSeconds = 30
)

$ErrorActionPreference = 'Stop'
if ($MaxConcurrency -gt 50 -or $MaxDurationSeconds -gt 300) {
    throw "Safety cap exceeded: MaxConcurrency <= 50 and MaxDurationSeconds <= 300."
}

$deadline = (Get-Date).AddSeconds($MaxDurationSeconds)
$latencies = [System.Collections.Concurrent.ConcurrentBag[double]]::new()
$errors = 0
$total = 0

Write-Output "Starting bounded catalog baseline against $BaseUrl/api/stores/$StoreSlug/products (Concurrency=$MaxConcurrency, Duration=${MaxDurationSeconds}s)"

$jobs = 1..$MaxConcurrency | ForEach-Object {
    Start-Job -ScriptBlock {
        param($url, $endTime)
        $client = [System.Net.Http.HttpClient]::new()
        $client.Timeout = [TimeSpan]::FromSeconds(5)
        $results = @()
        while ((Get-Date) -lt $endTime) {
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            try {
                $resp = $client.GetAsync($url).GetAwaiter().GetResult()
                $sw.Stop()
                $results += [pscustomobject]@{ Ms = $sw.Elapsed.TotalMilliseconds; Ok = $resp.IsSuccessStatusCode }
            } catch {
                $sw.Stop()
                $results += [pscustomobject]@{ Ms = $sw.Elapsed.TotalMilliseconds; Ok = $false }
            }
        }
        $client.Dispose()
        return $results
    } -ArgumentList "$BaseUrl/api/stores/$StoreSlug/products", $deadline
}

$all = $jobs | Wait-Job | Receive-Job
$jobs | Remove-Job

$sorted = $all | Sort-Object Ms
$count = $sorted.Count
$failCount = ($sorted | Where-Object { -not $_.Ok }).Count
$p95 = if ($count -gt 0) { $sorted[[Math]::Min($count - 1, [int][Math]::Floor($count * 0.95))].Ms } else { 0 }
$p99 = if ($count -gt 0) { $sorted[[Math]::Min($count - 1, [int][Math]::Floor($count * 0.99))].Ms } else { 0 }

Write-Output ("Completed: Total={0}, Errors={1}, p95={2:N1}ms, p99={3:N1}ms" -f $count, $failCount, $p95, $p99)
