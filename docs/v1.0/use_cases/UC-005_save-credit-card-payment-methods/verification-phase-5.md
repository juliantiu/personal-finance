# UC-005 Phase 5 verification

5 December 2026. See the [Phase 5 plan](implementation-plan.md#phase-5-retire-and-restore-cards).

## Behavior and layer flow

- The management page shows active methods and retired card history separately. The profile summary shows active methods. Owners and editors can confirm retirement on an active card and can still reveal or edit a retired card. Viewers see masked details in both lists. Cash stays active.
- The client sends an authenticated, antiforgery-protected `DELETE /api/budget-profiles/{profileId}/payment-methods/{methodId}` with a strong `If-Match` tag. The application checks current profile scope and writer access before accepting the version. The SQL adapter rechecks access, kind, lifecycle state, version and key readiness under the existing transactional card-write lock. It records a UTC `DateTimeOffset`, advances the SQL row version and returns masked details with `Cache-Control: no-store`.
- The existing save endpoint uses the canonical number and profile-scoped fingerprint to recognize a retired method. The write verifies the observed ID and version under the same lock. It clears the retirement timestamp, keeps the original ID and protected number, and advances the version. An entered nickname is trimmed and applied. A blank nickname keeps the saved nickname. The endpoint returns masked details with `200` for restoration and `201` for a new card.
- An active duplicate returns a number-field error. A stale lifecycle change returns `409` with the `stale_payment_method` code. The client requires an explicit authoritative refresh after conflict or uncertainty and retains a restore draft in component memory. Another write requires a separate user action. If a retirement refresh finds the card already retired, the page shows the retired state and skips another submission.

## Observed red and green results

| Boundary | Red | Green |
| --- | --- | --- |
| HTTP and isolated LocalDB | The initial 10 cases failed because the retirement route was missing or saving a retired number returned a duplicate. A separate race test returned `201` when a concurrent edit changed the retired number before the save took the write lock. | All 11 focused cases passed, including retained ciphertext, UTC retirement, owner/editor access, masked viewer history, retained reveal, Cash protection, version conflicts, concurrent restores, a competing correction and rollback after either lifecycle update. |
| Blazor component | Seven focused cases failed at the missing retired list, retirement action or explicit restore refresh. The profile summary still showed retired cards. | All 64 focused payment-methods and profile-details cases passed, including active and retired display, recovery with a refreshed version, and draft retention until an explicit restore retry. |
| Published Blazor client | The focused Chrome workflow saved a card, then failed because the Phase 4 client had no retirement action. | The workflow passed against the Phase 5 publish in Chrome, including a committed retirement with a lost response, explicit refresh, retained reveal, restoration under the original ID, and active duplicate feedback. |

The original edit regression now verifies that re-saving the corrected number of a retired card restores that same method, followed by active duplicate rejection. Tests exercise the existing schema with synthetic cards, accounts and keys in isolated databases. Actual transaction selection, historical references and import matching remain local acceptance gates for their owning use cases.

## Regression checks

| Check | Result |
| --- | --- |
| Solution build | Passed |
| Release Blazor publish | Passed |
| Domain | 52 passed |
| Application | 65 passed |
| Blazor client | 116 passed |
| Integration with LocalDB | 173 passed |
| Published client in Chrome, serial | 15 passed |
| Published client in Edge, serial | 15 passed |
| `git diff --check` | Passed |

LocalDB and the browser runs used local service access. Release publish succeeded with the installed SDK and skipped the optional WebAssembly workload optimizations.

## Repeatable commands

```powershell
dotnet build PersonalFinance.slnx --no-restore --verbosity minimal
dotnet publish src/PersonalFinance.Client -c Release --no-restore --verbosity minimal
dotnet test --project tests/PersonalFinance.Domain.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.Application.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.Client.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.IntegrationTests --no-build --no-restore

$phase5PreviousThreads = $env:XUNIT_MAXPARALLELTHREADS
$phase5PreviousBrowser = $env:PERSONAL_FINANCE_TEST_BROWSER
try {
    $env:XUNIT_MAXPARALLELTHREADS = '1'
    foreach ($phase5Browser in 'chrome', 'edge') {
        $env:PERSONAL_FINANCE_TEST_BROWSER = $phase5Browser
        dotnet test --project tests/PersonalFinance.EndToEndTests --no-build --no-restore
    }
}
finally {
    $env:XUNIT_MAXPARALLELTHREADS = $phase5PreviousThreads
    $env:PERSONAL_FINANCE_TEST_BROWSER = $phase5PreviousBrowser
}
git diff --check
```
