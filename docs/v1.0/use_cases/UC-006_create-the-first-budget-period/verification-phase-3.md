# UC-006 Phase 3 — Verification

Status: **Complete**

## Recovery behavior

- A first-period conflict now blocks another save until the writer checks the profile. If a period exists, the client opens it. If the check cannot confirm the result or access was removed, retry remains blocked.
- A stale-choice conflict blocks save until the writer refreshes available choices. The refresh preserves dates, selected categories and subcategories, and entered allocations for item identities that remain available. Items that stopped tracking are removed from the draft.
- A refresh failure keeps the current draft visible and keeps saving disabled until choices can be refreshed successfully.
- A browser acceptance test let the server commit a valid first period, then dropped the create response. The client reported the outcome as unconfirmed, did not repeat the POST, and opened the created period after the user explicitly checked status.
- Integration coverage verifies rejected antiforgery proof and an expired BFF session cannot create a period. Existing integration coverage verifies current access, stale stopped choices, and simultaneous owner/editor creation yields exactly one complete period. Client coverage verifies revoked access during recovery leaves retry blocked.

## Red/green evidence

- **Red:** New focused component tests failed because duplicate-period conflicts did not offer a status check and stale-choice conflicts did not offer a refresh action.
- **Green:** After implementing conflict-specific recovery, preserving draft values on refresh, and adding the status-check path, all first-period component tests passed.
- The browser test exercised a committed save with its response lost and confirmed explicit status recovery opened the persisted period without another create request.

## Checks run

- `PersonalFinance.Client.Tests.exe -noColor` — passed, 105 tests, 0 failed.
- `PersonalFinance.IntegrationTests.exe -noColor` — passed, 127 tests, 0 failed.
- `PersonalFinance.EndToEndTests.exe -noColor` — passed, 15 tests, 0 failed.
- `dotnet build PersonalFinance.slnx --no-restore -m:1 -v:q -p:UseSharedCompilation=false` — passed, 0 warnings, 0 errors.

## Environment notes

- The test projects use xUnit's in-process runner directly because `dotnet test` attempted a named-pipe connection denied by the sandbox. The client and integration test projects were built successfully; the solution build completed successfully.
- The WebAssembly MSBuild task host and SQL Server LocalDB were run outside the sandbox for the approved builds and integration/browser suites.
- The integration build initially found tracked merge conflict markers in `EfBudgetPeriodDetailsReader.cs`. The conflict contained the same class declaration on both sides; it was resolved to the class and method purpose comments required by `AGENTS.md`. The full solution build and regression suites passed after resolution.
- All database and browser checks used isolated test-owned data. No development database was migrated.
