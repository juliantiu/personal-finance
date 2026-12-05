# UC-005 Phase 4 verification

19 November 2026. This phase covers editing existing payment methods. See the [implementation plan](implementation-plan.md#phase-4-edit-existing-payment-method-details).

## Behavior and layer flow

- The payment-method page gives owners and editors an Edit action for cards and Cash. The form prefills the nickname and shows the saved masked details. A blank replacement field keeps the saved card number. Cash has a nickname field only.
- The Blazor client sends an antiforgery-protected `PUT /api/budget-profiles/{profileId}/payment-methods/{methodId}` with a single strong `If-Match` tag containing the base64 `rowversion`. The application resolves the current account and scoped method before using the domain's shared nickname and number rules. Invalid fields receive safe feedback. A successful response contains masked method details and uses `Cache-Control: no-store`.
- The SQL adapter rechecks current writer access and the version inside the transaction. A replacement uses the existing resource-bound encryption and profile-scoped matching key. The write updates the protected number, fingerprint, key identifier, suffix, nickname, and version together while preserving identity and retirement state. A nickname-only card edit preserves the stored number data and checks matching-key readiness. Cash edits advance the version and update the nickname.
- A stale version produces `409` with code `stale_payment_method`. A duplicate produces `409` with a `Number` field error. For a stale version or uncertain result, the client keeps the draft in memory until the user explicitly refreshes and reviews the current masked details. Another submission requires a separate action. Closing the dialog, navigating away, or observing access or session loss clears the draft.

## Observed red and green results

| Boundary | Red | Green |
| --- | --- | --- |
| Domain | Three new cases failed at the missing edit validation. | All 19 focused cases passed, including optional nicknames, blank replacement, and Cash card-number rejection. |
| Application | All six edit cases failed at the missing handler behavior. | All six passed, including authorization before field validation, expected version, resource-bound protection, and safe key failure. |
| HTTP and isolated LocalDB | The six edit workflows failed while the PUT route was absent. | All six passed, including encrypted replacement and reveal, ID and retired-state preservation, Cash and nickname-only edits, same-number edits, revoked access, antiforgery, stale and duplicate conflicts, the SQL uniqueness index, and rollback after an injected post-update failure. |
| Blazor component | Nine cases failed because the Edit action was absent. The viewer case already passed. | All 53 focused payment-method cases passed, including field feedback, a failed refresh, explicit conflict and uncertain-result recovery, and discarding a draft with an outstanding response. |
| Published client | The new Chrome workflow failed against the pre-edit publish at the missing Edit action. | The focused Chrome workflow passed against the updated publish, including Cash rename, card validation, conflict, explicit refresh and resubmission, masked reload, and reveal. |

The sandboxed integration runner could not start LocalDB. The successful SQL runs used local service access and isolated test databases. The LocalDB startup and build-lock failures did not count as red evidence.

## Regression checks

| Check | Result |
| --- | --- |
| Solution build | Passed |
| Release Blazor publish | Passed |
| Domain | 52 passed |
| Application | 65 passed |
| Blazor client | 110 passed |
| Integration with LocalDB | 162 passed |
| Published client in Chrome, serial | 14 passed |
| Published client in Edge, serial | 14 passed |
| `git diff --check` | Passed |

## Repeatable commands

```powershell
dotnet build PersonalFinance.slnx --no-restore --verbosity minimal
dotnet publish src/PersonalFinance.Client -c Release --no-restore --verbosity minimal
dotnet test --project tests/PersonalFinance.Domain.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.Application.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.Client.Tests --no-build --no-restore
dotnet test --project tests/PersonalFinance.IntegrationTests --no-build --no-restore

$phase4PreviousThreads = $env:XUNIT_MAXPARALLELTHREADS
$phase4PreviousBrowser = $env:PERSONAL_FINANCE_TEST_BROWSER
try {
    $env:XUNIT_MAXPARALLELTHREADS = '1'
    foreach ($phase4Browser in 'chrome', 'edge') {
        $env:PERSONAL_FINANCE_TEST_BROWSER = $phase4Browser
        dotnet test --project tests/PersonalFinance.EndToEndTests --no-build --no-restore
    }
}
finally {
    $env:XUNIT_MAXPARALLELTHREADS = $phase4PreviousThreads
    $env:PERSONAL_FINANCE_TEST_BROWSER = $phase4PreviousBrowser
}
git diff --check
```

The tests use synthetic accounts, card numbers and keys, and test-owned LocalDB databases. The existing schema covers this phase. Actual transaction references and import matching remain verification gates for the dependent workflows.
