# UC-013 — Link repayments to an IOU — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. UC-002 seeds the two role tags. Approved entries, entry-tag associations and persisted links depend on the slices below.

- [Written UC-013](../use-cases.md#uc-013), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#transactions-and-ious).
- [IOURepayment dictionary](../../migrations/schema-design.md#iourepayment), [A6](../../migrations/schema-design.md#assumptions-and-remaining-decisions), and [technical acceptance](../../technical.specification.md#testing-and-acceptance). D4 and D11 establish relationship and unit rules.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-006](../use-cases.md#uc-006) | Current profile access, main currency, and persisted period/selection IDs. UC-001 and UC-020 are inherited. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md), [UC-012](../UC-012_manage-transaction-tags/implementation-plan.md) | Approved entry identities and main valuations, default role IDs distinct from labels, and per-entry role membership. Use the manual entry slice and the role-assignment slice of each. | Phase 1 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Real later periods and approved imported entries with source and main valuations. | Phase 3 for end-to-end scenarios |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) and [UC-012](../UC-012_manage-transaction-tags/implementation-plan.md) mutation boundaries | Entry amend/delete and role changes that must coordinate with confirmed link invariants. Deliver the underlying mutations first, then integrate their real link checks with Phase 4. | Phase 4 |

UC-016 consumes the unpaid calculation after Phase 2. Full report verification can follow its integration. UC-003 supplies browser verification of sharing changes.

## Scope and acceptance criteria

1. An owner/editor can choose a distinct approved IOU entry and approved repayment entry with the appropriate role membership and complete main valuations in the same profile. Eligibility is based on stable entry and role IDs. Entries may be in different budget periods.
2. One repayment links to at most one IOU. Multiple repayments may link to the same IOU. An explicit successful save records the link. Role membership by itself records no link.
3. Calculate unpaid from the linked approved main valuations under the confirmed A6 policy. Pending records and alternative valuations contribute nothing. Missing required main facts are surfaced as unavailable data.
4. Subsequent changes to either entry or its role memberships preserve valid references and yield a recomputed unpaid value. No copied repayment-credit or unpaid aggregate is persisted.
5. A denied, stale, conflicting or failed write leaves the existing links and financial facts consistent. A competing attempt to use the same repayment cannot add a second target.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| What amount directions qualify as IOU and repayment? May an entry carry both roles? Can an otherwise eligible existing link be shown or modified by a viewer? Confirm the candidate filter and read permissions. | Phase 1 |
| Does the full absolute main value count as proposed by A6? How do partial payment, zero, overpayment and settled IOUs affect acceptance and display? Confirm currency precision and whether later links are restricted by transaction order. | Phase 2 |
| How should the user handle repeating a save, unlinking or moving a repayment, removing a required role, or deleting an IOU target with surviving repayments? Decide allowed paths and atomic behavior with UC-009 and UC-012. | Phase 4, and before any implicated mutation ships |

## Proposed changes across layers

- **Domain:** Model the repayment-to-IOU relationship and enforce the confirmed roles and amount policy against approved main values. Use one unpaid calculation for the link view and UC-016.
- **Application:** Add an authorized candidate query and link command. Load both entries through the same profile and check role/valuation state, current authorization and existing links at save. Expose focused coordination to entry and tag mutation commands.
- **Infrastructure:** Add an `IOURepayment` mapping keyed by repayment entry ID, with two valid same-profile approved-entry references and an index for IOU lookup. Use a single commit boundary and provider-level constraint for competing links. If A6 imposes an aggregate overpayment cap, coordinate concurrent repayments at the target before committing.
- **API/client:** Add a protected link flow from approved entry detail and show eligible entry choices across periods. Use stable IDs and safe period/entry context. Use the existing BFF and antiforgery for saves, and refresh link and unpaid state after a confirmed result or before retrying an uncertain one.

## Testable implementation phases

### Phase 1 — Review an IOU and eligible repayments

Return allowed candidates and existing relationship state through a protected route. **Red and green checks:** Cover duplicate labels, role changes, same-entry and cross-profile IDs, missing main value, view versus write permission, and eligible entries from different periods.

### Phase 2 — Save an explicit link and show unpaid

Persist a valid link and refresh unpaid from the stored relationship. **Red and green checks:** Link distinct repayments to one IOU, reject a second target for one repayment, test concurrent links and rollback, and verify the confirmed amount policy, failure states and preservation of existing links.

### Phase 3 — Verify links across later periods and imported valuations

Use the real next-period and approval workflows. **Red and green checks:** Link a later imported repayment with a different source currency using its approved main valuation. Tag only one split sibling as IOU and verify the other is ineligible. Confirm tag-only, pending and descriptive values have no effect on unpaid.

### Phase 4 — Integrate linked entry and role corrections

Implement the agreed handling in UC-009 and UC-012's existing paths. Verify an allowed amount edit recomputes unpaid and repayment deletion removes its link. A target deletion or required-role change must obey the confirmed link-resolution path. **Red and green checks:** Exercise conflicting mutation/link writes, rollback after a dependent change fails, reload, and UC-016 once its IOU view exists.

## Verification and handoff

Resolve the phase decisions and scope under `AGENTS.md`. Use focused xUnit red/green checks, isolated LocalDB for actual foreign keys and concurrent writes, bUnit and a targeted browser flow. Record expected failures, observed passing tests, constraints, regression results and deferred integration checks before marking a phase complete.
