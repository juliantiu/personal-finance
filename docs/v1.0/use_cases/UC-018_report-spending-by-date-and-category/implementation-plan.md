# UC-018 — Report spending by date and category — Implementation plan

**Status:** Planning draft. All phases are unstarted. The date-report spending definition needs confirmation before implementation.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. The available baseline supplies profile access and the main currency. The report uses approved entry history from the transaction slices below.

- [Written UC-018](../use-cases.md#uc-018), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#profile-reports).
- [Logical calculations](../../migrations/schema-design.md#calculated-values-and-time-semantics) and the [confirmed period-summary policy](../../technical.specification.md#confirmed-period-summary-policy). The latter confirms spending inclusion for period summaries and leaves date-report inclusion open.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004), [UC-006](../use-cases.md#uc-006) | Current access, main currency, stable category/child IDs and kinds, retention, and period ownership. Inherits UC-001 and UC-020. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Approved entries, source period relation, group occurred-at time, and signed main valuations. | Phase 1 |
| [UC-017](../UC-017_report-income-for-a-date-range/implementation-plan.md) | Confirmed date-range and occurrence-time predicate. Reuse its Phase 1 implementation if integrated. UC-018 can proceed independently using the same confirmed date contract without an Income UI dependency. | Phase 2 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md), [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Real later-period omissions, comparable period totals, and pending versus approved split activity. | Phase 4 for corresponding checks |

UC-003 is needed for real grant-change browser checks, with fixture grants available earlier. UC-016's current-position report is independent.

## Scope and acceptance criteria

1. Current participants can run a read-only profile report across all transaction dates or a valid selected range. Inaccessible profiles expose neither totals nor filter options.
2. Use the confirmed spending classification and signed-netting policy. Filter by transaction occurred-at time across approval periods, and sum each qualifying approved entry's main amount exactly once.
3. Optionally filter by category or subcategory using stable IDs. Retain access to relevant historical activity across renames, retirement, and gaps in period selection. Reject foreign-profile IDs and handle mismatched parent/child filters under the agreed contract.
4. Only approved activity in the chosen report scope contributes. Pending sources, alternative valuations, allocations and correction deltas contribute nothing. Changing or clearing filters recomputes the view without mutating financial facts.
5. Distinguish genuine no-match and net-zero outcomes from invalid filters, inaccessible data, and failures. Keep the displayed result tied to its actual filter values when requests overlap.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Which kinds count as date-report spending, including Income, Savings and Debt? Do negative movements reverse the total or display separately? Confirm the default and any selectable variants. UC-008's period formula is a reference and does not settle this choice. | Phase 1 |
| What counts as all dates, including future-dated approved activity, and what is the initial mode? What inclusive range, time zone and validity/size rules apply? Align with UC-017. | Phases 1–2 |
| How are retired categories and children offered in filters, and can both IDs be supplied? Confirm wildcard/filter-clear semantics and the required total versus item breakdown. | Phase 3 |

## Proposed changes across layers

- **Domain/Application:** Put confirmed spending classification in one named policy and reuse the UC-017 occurrence-range normalization when applicable. Authorize and validate the profile-scoped query and filter IDs. Stateless report changes leave period/configuration and entry facts intact.
- **Infrastructure:** Filter approved entries by owner profile, group occurred-at, stable category/child IDs and spending policy. Join exactly one main valuation per qualifying entry. Query historical taxonomy independently of current period selection or activity state. Check representative query plans before adding indexes.
- **API/client:** Add a protected profile report with all-dates/range controls and allowed stable-ID filters. Reuse no-store finance query conventions and show main currency, selected filters, total and the agreed breakdown. Preserve route/filter context on retries and ignore late results for superseded requests.

## Testable implementation phases

### Phase 1 — Report spending across all dates

Deliver the protected report and approved-main projection using the confirmed spending policy. **Red and green checks:** Seed ordinary positive/negative activity, Savings, Debt and Income and assert exact inclusion under the decision. Include two periods and alternative valuations. Cover role resolution, unauthorized direct access, no matches, a zero net and report failure.

### Phase 2 — Restrict results to a transaction-date range

Reuse UC-017's date contract with an explicit all-dates mode. **Red and green checks:** Use January activity in a February period, range boundaries including agreed DST behavior, invalid/reversed bounds, and switching from dates back to all dates. Check that no earlier response overwrites the latest result.

### Phase 3 — Filter by stable category and subcategory

Expose eligible filter options and authorized filters. **Red and green checks:** Verify renamed history, retained retired parents/children, an omitted child selected in older periods, and duplicate labels with separate IDs. Cover clearing filters, parent/child mismatch and cross-profile IDs without disclosing foreign rows.

### Phase 4 — Verify against real approved activity

Run the browser workflow across dates and item filters. Use a pending source and approved split to check pending exclusion and portion-level inclusion under the confirmed policy. Compare the relevant period and date reports, verify a historical edit/delete changes the next read, and record any dependency or environment limitation.

## Verification and handoff

Resolve the report policies and agree the phase under `AGENTS.md`. Capture a focused test failing for the intended behavior, then verify it green through xUnit, LocalDB, bUnit and selected Playwright coverage. Record signed subtotal examples, date/filter boundaries, profile isolation, and regression evidence before marking a phase complete.
