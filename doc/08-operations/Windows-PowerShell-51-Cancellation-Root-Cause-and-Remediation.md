# Windows PowerShell 5.1 HTTP Cancellation — Root-Cause Analysis & Remediation

**Task ID:** `RF-CI-WINPS51-01`  
**Status:** `ROOT CAUSE CONFIRMED — FIX IMPLEMENTED — CI VERIFICATION PENDING`  
**Date:** `2026-12-26`  
**Branch:** `feature/store-ownership-governance`  
**Baseline HEAD:** `7fb523d2e27842070974de0f00854765153d4919` (`feat(security): complete equal ownership governance remediation`)  
**Failed CI Run:** `RetailFlow CI #1242` ([actions/runs/51924756041](https://github.com/ayhm325/RetailFlow/actions/runs/51924756041))

---

## 1. Executive Summary

The `Windows PowerShell 5.1 publish compatibility` CI job failed on `Test-RetailFlowLoadBaseline.ps1` because `HTTP: mid-body stall is aborted by RequestTimeout via Task.Wait(CancellationToken)` took **`2783 ms`** against a `< 2000 ms` threshold (configured per-request timeout: `1 s`).

Root-cause instrumentation on Windows PowerShell `5.1.29683.1000` (CLR `4.0.30319.42000`) proved that:

1. `CancellationTokenSource.CancelAfter(1s)` and `Task.Wait(CancellationToken)` fire on time (`~1003–1020 ms`).
2. `System.Net.Http.StreamContent+ReadOnlyStream.ReadAsync(...)` on .NET Framework 4.x ignores `CancellationToken` on the underlying `ConnectStream`, leaving `readTask.Status = WaitingForActivation`.
3. Disposing `$stream` or `$response` (in any order) while `ReadAsync` is still pending blocks synchronously for **`~502–515 ms`** locally (spiking to `~1700+ ms` under CI runner load) inside `ConnectStream.Close(timeout)`.
4. Replacing `ReadAsync` with synchronous `$stream.Read(...)` bounded by `$stream.ReadTimeout = <remainingMs>` eliminates the pending async task and the synchronous dispose stall, reducing total elapsed time across 10 consecutive runs to **`1002.3–1182.1 ms` (avg `1027.6 ms`; warm runs 2–10 avg `1010.5 ms`)**.

---

## 2. Failed CI Run Context

- **Workflow:** `RetailFlow CI #1242` ([run 51924756041](https://github.com/ayhm325/RetailFlow/actions/runs/51924756041))
- **Failed Job:** `Windows PowerShell 5.1 publish compatibility`
- **Failed Step:** `Test RetailFlow load baseline compatibility with Windows PowerShell 5.1`
- **Failing Test:** `HTTP: mid-body stall is aborted by RequestTimeout via Task.Wait(CancellationToken)` (`scripts/tests/Test-RetailFlowLoadBaseline.ps1:543-551`)
- **CI Output:** `27 passed, 1 failed`; `RequestTimeoutCount = 1`, `SuccessfulRequests = 0`, elapsed **`2783 ms`** (assertion: `< 2000 ms`).
- **All Other CI Jobs on `7fb523d`:** `BUILD_AND_TEST`, `SQL_SHARDS`, `REDIS_INTEGRATION`, `FRONTEND_QUALITY`, `FRONTEND_E2E`, `BACKUP_OPS`, `EDGE_TLS`, and `CONTAINER_SUPPLY_CHAIN` all **passed**. `PUBLISH_ARTIFACT` was skipped solely because it depends on `WINDOWS_PUBLISH`.

---

## 3. Repository Baseline

- **Branch:** `feature/store-ownership-governance` (matches `origin/feature/store-ownership-governance`)
- **HEAD Commit:** `7fb523d2e27842070974de0f00854765153d4919`
- **Modified File (uncommitted):** `scripts/perf/retailflow-load-baseline.ps1`
- **Unchanged Decisions/Scope:** `ADR-020`, `D-02`, `D-03`, `D-04`, Permission Gate, and `EO-07` were not touched.

---

## 4. Runtime Identity

Collected directly from the test runtime:

| Property | Value |
|---|---|
| `PSVersion` | `5.1.29683.1000` |
| `CLRVersion` | `4.0.30319.42000` |
| `PSEdition` | `Desktop` |
| Executable | `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe` |
| 64-bit | `True` |
| `.NET Framework Release` | `534292` |
| `HttpClient` Assembly | `System.Net.Http, Version=4.0.0.0, PublicKeyToken=b03f5f7f11d50a3a` |
| Response Stream Type | `System.Net.Http.StreamContent+ReadOnlyStream` |

---

## 5. Reproduction Matrix

| Scenario | Pre-Fix Result | Post-Fix Result |
|---|---|---|
| CI runner (`51924756041`) — `Test-RetailFlowLoadBaseline.ps1` | `FAIL` (`2783 ms >= 2000 ms`) | Pending commit + push |
| Local PS 5.1 — `Test-RetailFlowLoadBaseline.ps1` | `28/28 PASS` (narrow `< 485 ms` headroom) | `28/28 PASS` |
| Local PS 5.1 — `diag-ps51-stall.ps1` (10x instrumented) | `1504–1540 ms` (`streamDispose=502–515 ms`) | Eliminated |
| Local PS 5.1 — `verify-ps51-10x.ps1` (actual `Invoke-RetailFlowCatalogBaseline`, 10x) | Not run (baseline was `1504–1540 ms`) | **`1002.3–1182.1 ms` (avg `1027.6 ms`)** |
| Local PS 5.1 — `Test-PublishProduct.ps1` | Not run before edit | **PASS** (all checks green) |
| Local PS 7 (`pwsh.exe`) | N/A | Unavailable in sandbox (WindowsApps execution alias access denied) |

---

## 6. Instrumentation Design

Four isolated diagnostic scripts were persisted outside the repository in the conversation scratch directory:

1. `diag-ps51-stall.ps1`: Measures `waitDone`, `readTask.Status`, `streamDispose`, `respDispose`, and `total` across 10 runs against a loopback `TcpListener` that flushes HTTP 200 headers and sleeps `2200 ms`.
2. `diag-dispose-order.ps1`: Compares `stream-first`, `resp-first`, and `resp-only` disposal order.
3. `diag-readtimeout.ps1`: Verifies `stream.CanTimeout` and tests whether `ReadTimeout = 1000` interrupts `ReadAsync`.
4. `diag-sync-read.ps1` / `verify-ps51-10x.ps1`: Measures synchronous `stream.Read(...)` with `stream.ReadTimeout = <remainingMs>` across 10 consecutive runs.

---

## 7. Measured Timing Table (Before vs. After)

| Measurement | Before Fix (PS 5.1) | After Fix (PS 5.1) |
|---|---|---|
| `CancelAfter(1s)` / `Task.Wait(ct)` completion | `1003–1020 ms` | N/A (sync `ReadTimeout`) |
| `readTask.Status` at catch | `WaitingForActivation` | No async task created |
| Disposal order `stream-first` (`streamDispose` / `respDispose`) | `502 ms` / `1 ms` (`total=1516 ms`) | `3 ms` / `1 ms` (`total=1038 ms`) |
| Disposal order `resp-first` (`streamDispose` / `respDispose`) | `0 ms` / `515 ms` (`total=1521 ms`) | Eliminated |
| Disposal order `resp-only` (`respDispose`) | `511 ms` (`total=1517 ms`) | Eliminated |
| `ReadTimeout = 1000` with `ReadAsync` | Ignored (`total=1531 ms`, `streamDispose=514 ms`) | N/A |
| 10x `Invoke-RetailFlowCatalogBaseline` (`stall-mid-body`) | `1504–1540 ms` local / `2783 ms` CI | **min `1002.3 ms` · avg `1027.6 ms` · max `1182.1 ms`** |

Detailed post-fix 10-run sequence (`verify-ps51-10x.ps1`):

| Run | `totalMs` | `RequestTimeoutCount` | `SuccessfulRequests` | `TerminationReason` |
|---:|---:|---:|---:|---|
| 1 (cold) | `1182.1` | `1` | `0` | `Completed` |
| 2 | `1013.0` | `1` | `0` | `Completed` |
| 3 | `1003.7` | `1` | `0` | `Completed` |
| 4 | `1007.2` | `1` | `0` | `Completed` |
| 5 | `1006.7` | `1` | `0` | `Completed` |
| 6 | `1037.6` | `1` | `0` | `Completed` |
| 7 | `1004.6` | `1` | `0` | `Completed` |
| 8 | `1012.5` | `1` | `0` | `Completed` |
| 9 | `1006.6` | `1` | `0` | `Completed` |
| 10 | `1002.3` | `1` | `0` | `Completed` |

---

## 8. Root Cause & Contributing Factors

- **Primary Root Cause:** On Windows PowerShell 5.1 (.NET Framework 4.x), `StreamContent+ReadOnlyStream.ReadAsync` wraps `ConnectStream` and does not honor `CancellationToken` for an in-flight socket read. Unblocking `Task.Wait(ct)` leaves the underlying read active (`WaitingForActivation`), so `Stream.Dispose()` / `HttpResponseMessage.Dispose()` blocks synchronously inside `ConnectStream.Close(timeout)` for `~500 ms` locally (and much longer under CPU/scheduler contention on CI runners).
- **Hypothesis Evaluation:**
  - `H1` (`CancelAfter` / `Task.Wait` delayed): **Rejected** (`1003–1020 ms`).
  - `H2`/`H3` (`ReadAsync` ignores `CancellationToken`): **Confirmed** (`WaitingForActivation`).
  - `H4` (Synchronous dispose stall while read is pending): **Confirmed** (`~502–515 ms` in all 3 dispose orders).
- **Contributing Factor:** The `< 2000 ms` test assertion had less than `485 ms` headroom locally because every stalled request paid the hidden `~500 ms` dispose penalty.

---

## 9. Official Microsoft References

- [`NetworkStream.ReadTimeout` Property](https://learn.microsoft.com/dotnet/api/system.net.sockets.networkstream.readtimeout?view=net-11.0): Explicitly notes that `ReadTimeout` *"affects only synchronous reads performed by calling the Read method. This property does not affect asynchronous reads performed by calling the BeginRead or ReadAsync method."*
- [`Stream.ReadTimeout` Property](https://learn.microsoft.com/dotnet/api/system.io.stream.readtimeout?view=net-11.0): Base contract for timeout-capable streams.
- [`Stream.ReadAsync` Method](https://learn.microsoft.com/dotnet/api/system.io.stream.readasync?view=net-11.0) and [`NetworkStream.ReadAsync` Method](https://learn.microsoft.com/dotnet/api/system.net.sockets.networkstream.readasync?view=net-11.0): Asynchronous read cancellation contract.

---

## 10. Alternatives Considered

1. **Relax test threshold (e.g., `< 2000 ms` → `< 4000 ms`):** Rejected — hides the real `~500 ms`+ dispose stall and leaves abandoned async socket reads.
2. **Reorder `$response.Dispose()` vs. `$stream.Dispose()`:** Rejected — `diag-dispose-order.ps1` proved all three orders block `502–515 ms`.
3. **Set `ReadTimeout` while keeping `ReadAsync`:** Rejected — officially unsupported and empirically ignored (`total=1531 ms`, `streamDispose=514 ms`).
4. **Synchronous `$stream.Read` bounded by `$stream.ReadTimeout` (with `ReadAsync` fallback when `!$stream.CanTimeout`):** **Selected** — deterministic `~1010 ms` abort, `~3 ms` disposal, zero abandoned async tasks, and reuses existing `Get-NetworkFailureCategory` timeout mapping.

---

## 11. Chosen Fix & Rationale

In `scripts/perf/retailflow-load-baseline.ps1`:

- Added `[double]$MaxReadDurationMs = 0` and `$readWatch` to `Read-BoundedResponseBytes`.
- When `$stream.CanTimeout -and $MaxReadDurationMs -gt 0`:
  - Checks remaining time before each chunk read; throws `OperationCanceledException` if `<= 0`.
  - Sets `$stream.ReadTimeout = [Math]::Max(1, [int][Math]::Ceiling($remainingMs))`.
  - Reads synchronously via `$stream.Read($chunk, 0, $chunk.Length)`.
- Preserves `ReadAsync` + `Task.Wait($CancellationToken)` fallback when `!$stream.CanTimeout`.
- In `Invoke-SingleCatalogRequest`, computes `$remainingMs = [Math]::Max(1.0, ($TimeoutSeconds * 1000.0) - $cycleWatch.Elapsed.TotalMilliseconds)` and passes `-MaxReadDurationMs $remainingMs`.
- Existing `Get-NetworkFailureCategory` (`scripts/perf/retailflow-load-baseline.ps1:547-582`) already maps `WebException.Timeout`, `SocketException.TimedOut`, and `OperationCanceledException` to `RequestTimeout` (or `RunDeadlineExceeded` when `$GlobalCts.IsCancellationRequested`).

---

## 12. Exact Changed Files

- `scripts/perf/retailflow-load-baseline.ps1` (`Read-BoundedResponseBytes`, `Invoke-SingleCatalogRequest`)
- `doc/08-operations/Windows-PowerShell-51-Cancellation-Root-Cause-and-Remediation.md` (this report)

No test assertions were weakened; no application, security, migration, or CI workflow files were modified.

---

## 13. Regression Test Results

- `powershell.exe -NoProfile -NonInteractive -File .\scripts\tests\Test-RetailFlowLoadBaseline.ps1` → **Exit 0**, **`Summary: Passed=28 Failed=0 Skipped=0`**.
- `powershell.exe -NoProfile -NonInteractive -File .\scripts\tests\Test-PublishProduct.ps1` → **Exit 0**, **All publish-output and native-command validation tests passed**.
- `verify-ps51-10x.ps1` (10 consecutive runs of `Invoke-RetailFlowCatalogBaseline` against `stall-mid-body`) → **Exit 0**, **10/10 `RequestTimeoutCount=1`**, **`min=1002.3 ms`, `avg=1027.6 ms`, `max=1182.1 ms`**.
- `git diff --check` → **Exit 0** (no whitespace issues).

---

## 14. CI Verification Status

**PENDING.** No commit or push has been performed. The remote `Windows PowerShell 5.1 publish compatibility` job and downstream `PUBLISH_ARTIFACT` job cannot be marked verified until this fix is approved, committed, pushed to `origin/feature/store-ownership-governance`, and passes on GitHub Actions.

---

## 15. Remaining Limitations

- **Global deadline vs. per-request timeout during body read:** `$MaxReadDurationMs` is currently derived from `$TimeoutSeconds * 1000.0 - $cycleWatch.Elapsed.TotalMilliseconds`. If a global run deadline expires *earlier* than the remaining per-request timeout while a single synchronous `$stream.Read()` is blocked, `$stream.Read` waits until that request timeout expires before `$CancellationToken.ThrowIfCancellationRequested()` runs on the next chunk iteration.
- **PowerShell 7 (`pwsh.exe`) local execution:** The local WindowsApps `pwsh.exe` alias was inaccessible in the sandbox, so PS 7 comparison was not executed locally.
- **Test name wording:** The test title in `scripts/tests/Test-RetailFlowLoadBaseline.ps1` still says `via Task.Wait(CancellationToken)`; left unchanged to keep the diff strictly minimal.
