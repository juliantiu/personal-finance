# UC-016 — Review savings, debt, and unpaid IOUs — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. That baseline supplies profile access and the main unit. Implement report sections as their authoritative projections become available.

- [Written UC-016](../use-cases.md#uc-016), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#profile-reports).
- [Calculated values and time semantics](../../migrations/schema-design.md#calculated-values-and-time-semantics) and [technical testing and acceptance](../../technical.specification.md#testing-and-acceptance).

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004) | Current access, main currency, stable item kinds/identities, and retained history after rename and retirement. Inherits UC-001 and UC-020. | Phase 1 |
| [UC-014](../UC-014_track-and-adjust-savings/implementation-plan.md) | Savings goal/read projection, signed movements, dated targets and manual reset semantics. | Phase 1 |
| [UC-015](../UC-015_track-and-adjust-debt/implementation-plan.md) | Both debt metrics and independent dated corrections with the shared as-of policy. | Phase 2 |
| [UC-013](../UC-013_link-repayments-to-an-iou/implementation-plan.md), [UC-012](../UC-012_manage-transaction-tags/implementation-plan.md) | Stable role memberships and approved unpaid calculation from valid links under confirmed A6. Link/entry correction behavior is needed for mutation regression checks. | Phase 3 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md), [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md), [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Real selection gaps, historical period edits, signed manual activity and corrections, and pending versus approved imported records. | Phase 4 for corresponding end-to-end checks |

UC-003 supplies browser verification of grant downgrade/removal. Seed grants for earlier read authorization tests.

## Scope and acceptance criteria

1. Any current profile participant can open the report. Missing and inaccessible profiles expose no balances, IOUs, item choices or counts. The workflow performs no financial writes.
2. At one consistent as-of instant, show Savings subcategory balance and goal plus total Savings. Show Debt paid and remaining per subcategory plus total remaining Debt. Reuse UC-014/015 calculations.
3. Show IOUs with unpaid amounts using approved main values and their valid links, including repayments in a later period. Reuse the confirmed eligibility, credit, and settlement policy from UC-013.
4. Combine activity by stable item ID across periods and renames, including relevant retired/omitted items. Distinguish two same-name items. The absence of a current selection or an inactive label does not erase a balance or an outstanding obligation.
5. Only main-currency approved values and the relevant dated deltas contribute. Ignore alternative valuations and pending sources. If a required projection fails or is incomplete, show its failure explicitly and do not present a complete profile position.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| What is the profile's reporting as-of instant and boundary? Confirm with UC-014/015, including future-dated facts. Should inactive items with a zero position and no remaining obligation appear? | Phase 1 and Phase 2 |
| How should goals without values and entirely empty sections display? What consistent snapshot is needed if users edit while the report loads? | Phase 1 |
| How are settled or overpaid IOUs shown under the decisions from UC-013? Confirm any as-of handling and ordering for unpaid obligations. | Phase 3 |

## Proposed changes across layers

- **Domain/Application:** Reuse the Savings, Debt and IOU calculations and group by stable item/entry ID. Add a read-only profile report query and authorize before returning aggregates. Use one explicit as-of instant and carry profile currency once in the response.
- **Infrastructure:** Use bounded, profile-scoped reads through the existing projections. Preserve historical joins to retired taxonomy and links. Preaggregate independently when joining entries, amounts or repayments could multiply financial inputs. Keep derived totals read-only.
- **API/client:** Provide a protected report destination with stable row identities, explicit currency and current timing, and separate accessible loading, empty, unavailable and failure states. A section staged for a later phase is not reported as a computed empty section.

## Testable implementation phases

### Phase 1 — Report Savings balances and goals

Deliver the first authorized section through the full route. **Red and green checks:** Aggregate dated signed movements and deltas over two periods including rename/retirement, show goals and total by stable identity, and verify recalculation after a backdated change before a reset. Cover empty data, role resolution, direct cross-profile URLs, and a failed projection.

### Phase 2 — Report paid and remaining Debt

Add individual paid/remaining values and total remaining. **Red and green checks:** Use positive and reversed payments, two independent metric corrections, an omitted item, and a retained category/subcategory. Confirm allocations do not affect debt and report totals match the underlying Debt view at the same instant.

### Phase 3 — Report unpaid IOUs

Display outstanding entries and their calculated remaining amount. **Red and green checks:** Include multiple repayments in later periods, a split sibling with no IOU role, an alternative/source currency, and a retired classification. Apply the accepted zero/settlement policy, then edit or remove a linked repayment through the agreed path and verify the next read.

### Phase 4 — Verify combined financial position

Run the report through a real authorized browser flow and compare rows/totals after historical correction, explicit retirement, selection omission and an actual grant change when available. Verify that pending imports and alternatives have no effect, approved values contribute once, and a failure in one section is presented without a misleading complete position.

## Verification and handoff

Resolve report policy and agree the phase under `AGENTS.md`. Run focused red/green tests, use LocalDB for report joins and concurrent-read guarantees, and verify component states and a focused browser workflow. Record actual results, reconciliation examples, regression checks and deferred dependencies before marking a phase complete.
