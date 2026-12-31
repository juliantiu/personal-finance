# UC-009 — Create, edit, or delete an approved transaction — Implementation plan

**Status:** Planning draft. All phases are unstarted. This document authorizes planning only.

## Sources and baseline

`docs/v1.0/` was the highest numeric version in the checkout and the available `origin/develop` reference. Resolve the version and verify the integrated dependencies before each phase.

- [Written UC-009](../use-cases.md#uc-009), [flow](flow.md), [sequence](sequence.md), and [states](states.md) define immediate manual approval and later corrections.
- The [proposal](../../PROPOSAL.md#transactions-and-ious), [logical Transaction model](../../migrations/schema-design.md#transaction), and [technical data rules](../../technical.specification.md#data-and-financial-integrity) specify approved groups, entry amounts, signed movements, and scope of calculation. D3, D6, D7, D10, D11, and D15 apply.
- The available `origin/develop` ref contains UC-002 profile access, initial Cash and default tags, and initial main/additional currencies. It does not have period classification or transaction persistence. UC-005's card implementation is available on its feature branch, with local Phase 6 evidence to confirm before relying on it.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002) | Profile-scoped access, saved currency settings, initial Cash/default tag identities, and protected profile navigation. Inherits UC-001 verified accounts and UC-020 BFF sessions. | Phase 1 |
| [UC-004](../use-cases.md#uc-004) and [UC-006](../use-cases.md#uc-006) | Stable taxonomy IDs/kinds, retained history, and the target period's saved subcategory selections. A profile subcategory alone is insufficient for classification. | Phase 1 |
| [UC-005](../use-cases.md#uc-005) | Stable profile payment IDs, Cash, masked card selection, and active/retired behavior. Use the integrated card read contract and migrations. | Phase 1 for Cash and saved-card entry |
| [UC-019](../use-cases.md#uc-019) | Authoritative enabled-currency rules. Reuse the initial persisted settings from UC-002. Whenever currency-settings writes are available, coordinate approved valuations with disable checks. UC-019's checks against approved financial records require the transaction model delivered here. | Phase 2 for alternative values and integration with settings writes |
| [UC-012](../use-cases.md#uc-012) | Stable, profile-scoped tag choices and lifecycle for custom tags. Reuse UC-002's default tags and agree the initial tag scope if UC-012 has yet to land. | Phase 2 for production custom-tag selection |
| [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md), [UC-011](../use-cases.md#uc-011), [UC-013](../use-cases.md#uc-013) | Pending-source persistence and upload from UC-010 Phases 1–4, real approved split groups from UC-011, and actual repayment links from UC-013. | Phase 5 for corrections to these records |

UC-007 Phases 1–4 and UC-008 Phases 1–4 supply the screens for later-period and period-review acceptance. Basic entry and correction can use the UC-006 period route and a focused approved-activity read. UC-014/015 and UC-016–018 provide balance/report integration when available. UC-003 is needed to exercise grant changes through sharing, with fixture grants available for earlier access tests.

## Scope and acceptance criteria

1. A current owner/editor can create one manual transaction with one immediately approved entry in an accessible period. Enter the occurred-at date/time, description, selected subcategory, main-currency amount, and an explicit saved card or Cash. Optional enabled valuations, comment, and multiple tags are saved with the entry when their slice is delivered. A viewer cannot mutate approved activity.
2. Persist the entered main value exactly under the confirmed precision policy. Income values are strictly positive in every supplied currency. Other categories accept both positive and negative values subject to the confirmed zero and paired-sign policy. Each optional currency is supplied manually and is excluded from financial arithmetic.
3. New payment selection offers the profile's active methods. An existing card keeps its historical references after retirement or number correction. Historical editing resolves the entry's retained selection by ID and observes the agreed replacement rules.
4. Profile, period, selection, payment, tag and currency references are rechecked on save. Successful writes persist together. A denied, stale, validation or persistence failure leaves approved facts unchanged.
5. Amend or delete approved activities through versioned commands. For imported splits, shared date/time, period and payment remain group facts. Changes and partial deletion preserve complete per-currency distributions and the required source/declared totals. Handle imported source retention and IOU links according to their confirmed policies within the same transaction.
6. After a successful operation, fresh period totals use the assigned period and main valuations. Date reports and dated balance calculations follow the transaction time under their owning policies. An earlier edit or deletion is visible in later derived balances when those projections are integrated.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| What time zone and date/time input apply? Which out-of-period timestamps are allowed? What descriptions, amount scale, zero amounts, and limits are valid? Use the technical spec's decimal/time conventions as proposals. | Phase 1 |
| What paired-sign rules apply to optional amounts? What comment limits, tag eligibility and tag deletion rules apply? Which tag behavior can ship using only the default catalog before UC-012? | Phase 2 |
| Which fields can be changed on an approved transaction, including period reassignment? When may a retained retired selection/payment be kept or replaced? Confirm stale-write and uncertain-response recovery for editing and deletion. | Phase 3 |
| What is the deletion confirmation and recovery contract, including a repeated delete or a lost response? Select any submission identifier policy for create before offering a retry. | Create retry and Phase 4 |
| How does a user rebalance a split, and which declared valuations can change? Does deleting imported approval retain the source as reviewed as proposed by A8? How should surviving repayments be resolved when their IOU target is removed? | Phase 5 |

## Proposed changes across layers

- **Domain:** Model `Transaction` as the approved operation with group-level period, occurred-at time, and payment. It owns entries and currency-keyed values. Initially deliver a single manual entry with main valuation. Add group conservation behavior when actual imported groups can be edited. Enforce Income positivity and exact accepted decimal amounts.
- **Application:** Use Mediator commands for create/edit/delete and a profile/period-scoped approved activity query. Reuse the period selection, current profile access, payment, currency and tag boundaries. Coordinate a single write with expected version and current reference checks. Reuse the approved projection for UC-008 and other consumers.
- **Infrastructure:** Add incremental EF mappings for the approved transaction root, entries, and entry valuations in `AccountIdentityDbContext`. Persist stable IDs and protected references, one valuation per entry/currency and full period-selection integrity. Use a SQL concurrency mechanism that advances for entry, valuation and tag changes. Coordinate with UC-008 selection removal and UC-019 currency settings at the write boundary. Defer import provenance and valuation declarations to UC-011's actual approval path. Route link/source changes through their owning persistence boundaries during correction.
- **API and client:** Add finance Minimal API endpoints for list/create and edit/delete within the existing profile and period scope. Carry stable IDs and expected version in explicit contracts. Use the protected BFF flow, antiforgery, no-store private data, and safe error mapping. Use a period activity list and MudBlazor entry/correction forms with no payment preselection. On uncertain outcomes, refresh before another explicit submission.

## Testable implementation phases

### Phase 1 — Create and read one approved manual entry

Add the first vertical path from the real period screen through the create command, approved aggregate, SQL write and fresh list. Accept the main valuation, allow explicit Cash or an active saved card, and apply the agreed date/time rules.

**Red and green checks:** Create an ordinary signed movement and positive Income entry. Verify exact round trip and one approved record, with no pending step. Test a missing payment, another profile's method or period, a subcategory selected only in another period, viewer, revoked access, antiforgery rejection, and a failed multi-row commit. Verify masked labels and explicit choice in client tests.

### Phase 2 — Add optional comments, valuations and tags

Keep the existing required description. Add optional comment, alternative amounts and tag selection as each prerequisite is ready. Validate against current settings and eligible tags.

**Red and green checks:** Round-trip a comment and multiple distinct tags by ID, and reject a foreign-profile tag. Omit an alternative cleanly, save a supported enabled one, reject a disabled one, and verify nonpositive Income is rejected in either supplied currency. Verify the approved main projection stays unchanged by an alternative. Test the write-versus-currency-disable race when settings writes are integrated.

### Phase 3 — Edit an approved manual entry

Open the saved data in a writer form and save validated group/entry changes atomically against the expected version. Refresh authorized list/detail after success. Use the same amount and reference rules as creation with the confirmed historical exceptions.

**Red and green checks:** Preserve identity while changing an amount and permitted details. Cover retained retired selections/payment IDs, a card number correction without changing the transaction's method ID, an unauthorized replacement, competing edits, and a failed update leaving all old facts intact.

### Phase 4 — Delete an approved manual entry

Add explicit confirmation and versioned deletion for a manual entry with no unresolved dependencies. Remove the operation and its owned rows together. Refresh approved activity from storage.

**Red and green checks:** Verify a lost response, competing edit/delete, viewer or cross-profile attempt, and rollback after a fault. Recheck the approved list and, when UC-008 has its summary, verify the deleted movement no longer contributes there. Run the complete manual create/edit/delete browser flow.

### Phase 5 — Correct imported groups and transactions with links

Extend the edit/delete path after the corresponding UC-011 and UC-013 slices are available. Edit group facts once, preserve original imported source facts, and rebalance complete per-currency portions under the agreed policy. Handle whole-group deletion and linked repayment cleanup atomically.

**Red and green checks:** Reopen a real approved split with source, main and optional currency amounts. Reject an incomplete or mismatched distribution and a partial edit/deletion that violates its totals. Verify accepted group corrections, approved-source deletion behavior, repayment-link handling, and rollback on a late failure. Test that no failed correction changes source review status or leaves partial financial effects.

### Phase 6 — Verify downstream effects through real workflows

Exercise current and historical transactions using UC-007/008 and available balance/report workflows. Verify that a pending import contributes nothing, approved main values contribute once, retirement preserves history, and an earlier amount edit propagates through subsequent balances and date reports. Record which checks await real UC-014/015 or UC-016–018 behavior.

## Verification and handoff

Before implementation, confirm the phase scope and its decisions under `AGENTS.md`. Capture a focused test failing for the intended reason, add the minimum vertical behavior, and rerun to green. Use xUnit, bUnit, isolated LocalDB fixtures with synthetic financial data, and targeted Playwright. Run the profile, period, payment and transaction regressions that apply. Record red/green output, migration preservation and concurrency evidence, remaining dependency gates, and commands before marking a phase complete.
