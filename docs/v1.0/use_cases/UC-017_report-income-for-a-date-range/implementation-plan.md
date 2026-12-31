# UC-017 — Report income for a date range — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. The available baseline supplies the profile access and currency boundary. Date-range queries depend on the approved transaction model.

- [Written UC-017](../use-cases.md#uc-017), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#profile-reports).
- [Logical date calculations](../../migrations/schema-design.md#calculated-values-and-time-semantics), [A10](../../migrations/schema-design.md#assumptions-and-remaining-decisions), and [technical time conventions](../../technical.specification.md#proposed-persistence-and-time-conventions--review-before-implementation).

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004), [UC-006](../use-cases.md#uc-006) | Current access, main currency, stable Income kind and retained taxonomy, and the period relation that establishes profile ownership. Inherits UC-001 and UC-020. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Approved main-valued entries, group occurred-at time, and classification/period relationships. | Phase 1 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md) | Real second periods and period-income totals for verifying distinct date and assignment views. | Phase 2 for paired acceptance |
| [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Real pending records and approved foreign/split entries for exclusion and reconciliation checks. | Phase 3 |

UC-003 supplies actual grant changes for browser verification. Savings, Debt and IOU reporting under UC-016 is independent. UC-018 can reuse the date-range boundary once the policy is confirmed.

## Scope and acceptance criteria

1. Current profile participants can run a read-only income report for a valid date range. Direct requests for inaccessible profiles reveal no aggregate, item metadata or counts.
2. Filter approved entries of stable Income kind by their group's occurred-at date/time across all profile periods, with the confirmed range and zone rules. A January event approved into a February period contributes to January in this report and to February in the period view.
3. Sum one main-currency amount for each qualifying approved entry. When presenting item detail, combine history by stable item identity through rename and retirement. Duplicate labels do not merge unrelated items.
4. Exclude expected-income allocations, pending source facts and alternative valuations. Show no matching activity distinctly from invalid input or a load/calculation failure. Changing the requested range refreshes the result without changing records.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Which report time zone, inclusive/exclusive date boundaries and range validation apply? Reuse the transaction-time policy where applicable. If the proposed inclusive local dates are accepted, use calendar-date boundaries converted separately, including DST transitions. | Phase 1 |
| Does the initial range start blank or have an agreed default? Is there a maximum range? Which item-level breakdown or retained labels should the UI show? The written use case requires a total and stable identity. | Phase 1 for range behavior, Phase 2 for breakdown |

## Proposed changes across layers

- **Domain/Application:** Reuse confirmed date and amount rules. Add a read-only Income report request and validate the range once for authorized callers. Keep period income projection and date-range projection keyed by their respective dimensions.
- **Infrastructure:** Scope through profile/period ownership, filter by occurred-at and stable Income kind, then select only the profile main valuation. Apply any item grouping by stable IDs. Verify one qualifying row per entry, even when multiple tags or valuations exist.
- **API/client:** Add a no-store finance GET and protected report screen with dates, main-currency total, and the agreed historical detail. Keep validated filters on safe retries, and ensure an earlier request cannot overwrite results for newer dates or another profile.

## Testable implementation phases

### Phase 1 — Report a valid date range

Deliver profile navigation, date input, authorized query, and total through the normal API. **Red and green checks:** Seed Income and non-Income in and out of range, verify main-only arithmetic, exercise both boundaries and any DST transition under the accepted policy, and distinguish no matching activity from load failure. Test viewer/editor/owner and revoked/cross-profile access.

### Phase 2 — Verify period independence and historical grouping

Exercise approval-period and transaction-date views over real periods. Deliver the agreed item presentation. **Red and green checks:** Approve or create January activity assigned to February, combine same-ID values through rename, retain retired Income subcategory activity, and separate duplicate labels. Verify the matching range and period each show their correct total.

### Phase 3 — Verify imported activity and report recovery

Use an actual pending source and approved import/split. Verify only approved Income portions in their main currency count, once each. Run a browser flow that changes the date range, corrects invalid dates, responds to session/access loss and retries a transient failure. Verify a historical edit or deletion changes the next report read.

## Verification and handoff

Resolve the date contract and agree the phase under `AGENTS.md`. Capture the intended red failure before implementing. Run to green with xUnit, LocalDB for date predicates and valuation joins, bUnit for interaction states, and focused Playwright coverage. Record actual boundary examples, regressions and dependency limits before marking a phase complete.
