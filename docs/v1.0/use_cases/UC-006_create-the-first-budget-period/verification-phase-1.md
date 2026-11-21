# UC-006 Phase 1 — Verification

Status: **Complete**

## Red/green evidence

- **Red:** With the `/first-period-choices` route temporarily unregistered, `Accessible_participants_receive_only_current_choices_and_profile_currency` failed as expected: `Expected: OK; Actual: NotFound`.
- **Green:** After restoring the route, the focused integration suite passed: 28 tests, 0 failed. It included the new owner/editor/viewer, access revocation, anonymous access, profile scoping, stopped-item filtering, main-currency, and no-store checks, plus related profile, category, currency, participant, and BFF authentication regressions.
- **Green:** The complete client component suite passed: 99 tests, 0 failed. The new tests cover role display, loading versus empty state, retryable failure, unavailable profile, session loss, stale route responses, and the profile-page link.
- **Green:** The focused Playwright browser check passed: 1 test, 0 failed. It signs in through the protected deep link, confirms the profile currency and active choices, then navigates through the profile page back to the choices.

## Build and runner notes

- `dotnet build tests/PersonalFinance.IntegrationTests/PersonalFinance.IntegrationTests.csproj --no-restore -m:1 -v:q` — passed.
- `dotnet build tests/PersonalFinance.Client.Tests/PersonalFinance.Client.Tests.csproj --no-restore -m:1 -v:q` — passed.
- `dotnet build tests/PersonalFinance.EndToEndTests/PersonalFinance.EndToEndTests.csproj --no-restore -m:1 -v:q` — passed.
- The repository uses the xUnit v3 in-process runner. `dotnet test` reported a test-host handshake failure and ran zero tests, so the compiled test assemblies were run directly with their xUnit v3 filters. LocalDB and browser runs required execution outside the sandbox.
- The client Release publish completed without the optional `wasm-tools` workload; the SDK reported that it published without optimization.

No period tables or migrations were added in this phase.
