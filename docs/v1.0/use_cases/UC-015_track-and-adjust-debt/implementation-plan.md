# UC-015 — Track and adjust debt — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. The available reference initializes the Debt category. The shared balance adjustment and approved movement boundaries must be integrated before the affected phases.

- [Written UC-015](../use-cases.md#uc-015), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#income-savings-and-debt).
- [BalanceAdjustment](../../migrations/schema-design.md#balanceadjustment), [calculated values](../../migrations/schema-design.md#calculated-values-and-time-semantics), and [technical acceptance](../../technical.specification.md#testing-and-acceptance). D1, D6, D11 and D12 apply.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004), [UC-006](../use-cases.md#uc-006) | Current profile access, main currency, durable Debt category kind, retained subcategories, and period selections. Inherits UC-001 and UC-020. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Signed approved main-value movements with period, occurred-at time, and real corrections to those movements. | Phase 1 |
| [UC-014](../UC-014_track-and-adjust-savings/implementation-plan.md) | Phase 3 dated delta persistence, target freshness, effective-time rules, and optional period association. | Phase 2 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Later-period carry, selection-reference checks, and imported approved movements for actual integration. | Phase 4 |

UC-016 consumes the derived debt metrics after Phase 3. UC-003 is needed for grant changes through the sharing UI, with fixture grants available during earlier verification.

## Scope and acceptance criteria

1. A current participant can review Debt paid, Debt remaining, and signed movement activity for the selected period. Stable item identity preserves continuity across renames, omissions and retirement.
2. Through the agreed effective instant, paid equals the sum of signed approved main payments plus paid deltas. Remaining equals remaining deltas minus those same signed payments. A negative payment reverses both movement effects. Period allocations change neither metric. Display period activity by assigned period and derive balances by occurred-at/effective time.
3. An owner/editor can record a desired value T for one metric at an effective date/time. Persist T minus the complete derived B for that metric with an optional explanation. A correction to one metric does not change the other. Changing both records two independently selected metric adjustments.
4. An opening remaining correction can precede the first period. An assigned correction must refer to a valid selection in that profile. Same-time corrections are distinct events under the agreed ordering and freshness contract.
5. Historical movement or correction changes propagate through later values. Denied, stale or failed corrections add no delta. Correction deletion and a separate Debt settings model are outside this plan.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Which effective-time, opening and display policies apply when a Debt item has movements but no opening remaining amount? Confirm negative remaining, overpayment and calculation display rules. | Phase 1 |
| Confirm valid targets, zero-delta handling, precision, optional period association, and retained-item write rules. Reuse settled UC-014 time zone, tie and freshness semantics where applicable. | Phase 2 |
| Does editing both totals use independent submissions or one atomic UI action recording two deltas? What evidence distinguishes two deliberate same-timestamp corrections from a duplicate submission? | Phase 3 |

## Proposed changes across layers

- **Domain:** Extend the shared balance rules for `debt_paid` and `debt_remaining`. Both consume the same signed payments with opposite effects and independent metric deltas. Keep plan allocations out of both calculations.
- **Application:** Add the Debt view query and metric-target command path, reusing UC-014's authorization, effective-time handling and expected-baseline safeguards. Reject a target derived from incomplete main valuations.
- **Infrastructure:** Reuse the shared adjustment storage. Extend its kind/metric validation only for Debt and project paid/remaining deltas separately. Preserve Savings data in migrations and coordinate period association and concurrent movement writes through the existing guards.
- **API/client:** Add a protected Debt details view linked from profile or period. Show paid, remaining, and period payments/reversals together with their main-currency unit. Provide explicit metric selection for writers and reuse versioned conflict and antiforgery conventions.

## Testable implementation phases

### Phase 1 — Review Debt movement effects

Read the item, selected period activity, and both metrics under the agreed opening policy. **Red and green checks:** Use a +100 payment and −20 reversal and verify net movement of +80 paid and −80 remaining. Verify allocation edits, alternatives and pending facts contribute nothing. Cover historical items, viewer access and cross-profile detail reads.

### Phase 2 — Record opening or corrected Debt remaining

Extend UC-014's target path for remaining debt. **Red and green checks:** Record opening remaining 1,000 before the first period. With a 200 payment, remaining becomes 800. Target 750 and verify the persisted remaining delta is −50 and paid is still 200. Exercise forged period selection, incomplete main inputs, invalid target, concurrent movement and rollback.

### Phase 3 — Correct Debt paid independently

Enable the paid metric explicitly. **Red and green checks:** With paid 200 and remaining 750, target paid 225 and verify +25 paid delta with remaining still 750. Test independent corrections to both metrics, distinct same-timestamp events under the confirmed contract, stale/duplicate requests, and earlier edits affecting subsequent totals.

### Phase 4 — Verify carry through real periods and imports

Run the read and correction paths in a browser with a payment, reversal and independent targets. Verify the later period and UC-016 projection reflect earlier changes, that a referenced period selection cannot be orphaned, and that an imported approved Debt entry has the same movement semantics. Verify retirement preserves the balance history and record any checks awaiting another use case.

## Verification and handoff

Agree phase scope and resolve open decisions under `AGENTS.md`. Write and run focused red tests first, then verify green behavior through relevant xUnit, bUnit, LocalDB and browser suites. Record exact delta evidence, concurrency checks, migration preservation, and outstanding integration gates before marking a phase complete.
