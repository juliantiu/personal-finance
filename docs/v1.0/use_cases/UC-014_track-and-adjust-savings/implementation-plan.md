# UC-014 — Track and adjust savings — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. UC-002 initializes the Savings category. Inspect the integrated UC-004 subcategory implementation for the settings-row boundary.

- [Written UC-014](../use-cases.md#uc-014), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#income-savings-and-debt).
- [SavingsPlan](../../migrations/schema-design.md#savingsplan), [BalanceAdjustment](../../migrations/schema-design.md#balanceadjustment), and [time and calculation rules](../../migrations/schema-design.md#calculated-values-and-time-semantics). D1, D2, D6, D11 and D12 apply.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004) | Current profile access, main currency, stable Savings subcategory identity and ancestry, retained items, and the agreed empty SavingsPlan boundary. UC-001 and UC-020 are inherited. | Phase 1 |
| [UC-006](../use-cases.md#uc-006), [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Period selections and signed approved main-currency movements, including historical edits and deletes through the manual workflow. | Phase 2 |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md), [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Real later-period carry and period review/removal, plus approved imported Savings portions. | Phase 5 for each corresponding integration |

UC-015 consumes the dated correction boundary after Phase 3. UC-016 uses the Savings projection for cross-period reporting. UC-003 supplies real grant-change verification.

## Scope and acceptance criteria

1. Current participants can read an accessible Savings item's goal, reset note, derived balance and selected period's additions/withdrawals. Stable identity provides continuity across rename, period omission and retirement.
2. Owners/editors can edit the optional main-currency goal and informational reset note. Settings are item-level. The note has no due date, calculation or automatic reset.
3. Use positive approved main movements as additions and negative movements as withdrawals. Period activity uses the assigned period. Balance at an effective instant combines approved movements by occurred-at time and applicable dated Savings deltas using the agreed boundary.
4. An opening or manual target T records one dated correction for T minus the authoritative B at that point. A manual reset sets T to zero and records minus B. Save an optional explanation. Where allowed, an opening correction can predate the first period without assigning a period.
5. Backdated movements or deltas change later calculated balances, including those after a recorded reset. An assigned correction references a valid selected subcategory; omission, retirement and settings edits preserve historical facts. Missing required main values block an authoritative target calculation.
6. Failed, stale or unauthorized changes preserve persisted settings, corrections and movements. Correction deletion and automated resets are outside this plan.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Confirm goal requiredness/range/scale, reset-note length, whether settings on retired items remain editable, and which slice initializes missing SavingsPlan rows for existing items. | Phase 1 |
| Confirm shared profile zone, as-of instant, equal-time ordering/ties, future dates, currency precision and out-of-period balance treatment with UC-015/016 and UC-007. | Phase 2 |
| Are negative targets and zero deltas valid? When is period association required, and which corrections on retired items are allowed? How should a stale baseline or repeated target submission be resolved? Apply the same target-write contract to debt where appropriate. | Phase 3 |

## Proposed changes across layers

- **Domain:** Model Savings settings and the signed movement-plus-delta rule. Reuse the agreed monetary precision. Keep target-to-delta and effective-time rules testable without EF, UI or a system-clock dependency.
- **Application:** Add scoped settings/balance queries, a versioned settings command, and a target-adjustment command. Load the complete balance inputs at the effective point and coordinate freshness with concurrent movements or adjustments. Reuse the target command for manual reset.
- **Infrastructure:** Use the agreed SavingsPlan mapping and introduce the minimal shared `BalanceAdjustment` record for Savings. Persist metric, effective timestamp, immutable delta and optional period/description. If a period is assigned, enforce the complete period-selection reference and same-profile scope. Coordinate with UC-008 selection removal and UC-009/011 movement writers.
- **API/client:** Add a protected Savings destination or details entry from the existing profile taxonomy/period views. Display settings and balances with main currency, show corrections separately from movements, and protect writes through the current BFF and antiforgery flow. Handle stale previews without silently saving a different delta.

## Testable implementation phases

### Phase 1 — Review and save goal and reset note

Deliver the settings-only path for a stable Savings subcategory and maintain existing records during any required migration. **Red and green checks:** Cover eligible/ineligible kinds, optional values, read-only viewer, revoked or foreign-profile writes, rename continuity, validation, stale settings, and atomic rollback. Verify the note has no scheduled behavior.

### Phase 2 — Review Savings movements and calculated balance

Expose the approved main-value movement projection and period activity. **Red and green checks:** Save +100 and −25 through UC-009, verify balance 75 for a history without corrections, and show additions/withdrawals separately. Exercise a transaction occurrence outside its assigned period, alternative amounts, retired items, and a read failure with no misleading balance.

### Phase 3 — Record an opening balance or manual target

Add the dated adjustment mapping and target workflow. Derive B server-side from movements plus existing deltas at the agreed effective point. **Red and green checks:** For B=75 and T=90, persist delta +15 and show 90 on a fresh read. Exercise an opening before any period, a correctly assigned correction, wrong period/subcategory, invalid main facts, and a movement racing target save.

### Phase 4 — Reset Savings manually

Expose an explicit reset confirmation using the target command with T=0. **Red and green checks:** At B=90, persist delta −90. Insert an earlier +10 movement under the agreed boundary and verify the post-reset amount becomes 10. Test duplicate and uncertain submissions and failed writes.

### Phase 5 — Verify retained history and carry through real entry points

Run settings, movement, target and reset in a browser. Exercise an approved import, a later period created by UC-007, and UC-008 refusal to orphan an assigned correction. Verify retire/omit preserves balance history and pass the shared projection to UC-016. Record which checks await a dependency.

## Verification and handoff

Resolve scope and decisions per `AGENTS.md`. Run focused red tests before code, then verify the intended green results. Reuse xUnit, bUnit, isolated LocalDB and Playwright. Record the observed deltas, migrations, race outcomes, regression results and unverified dependency gates before marking a phase complete.
