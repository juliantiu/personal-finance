# UC-008 — Review and correct a budget period — Implementation plan

**Status:** Planning draft. All phases are unstarted. This document authorizes planning only.

## Sources and baseline

`docs/v1.0/` was the highest numeric version in the checkout and the available `origin/develop` reference. Resolve the version and confirm which prerequisites are integrated before implementing.

- [Written UC-008](../use-cases.md#uc-008), [flow](flow.md), [sequence](sequence.md), and [states](states.md) define review and correction.
- Use the [confirmed period-summary policy](../../technical.specification.md#confirmed-period-summary-policy) for formulas. It supersedes the proposed A9 treatment in the [logical schema](../../migrations/schema-design.md#assumptions-and-remaining-decisions). The [proposal](../../PROPOSAL.md#profiles-and-budget-periods) defines historical access and preserved item identity.
- The available `origin/develop` reference provides UC-002 profile access through `ICurrentAccount`, `GetAccessibleProfile`, and `ProfileEndpoints`. Extend the period mappings and protected screens delivered by UC-006.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002) | Profile navigation, main currency, and current owner/editor/viewer resolution. Inherits UC-001 verified accounts and UC-020 BFF sessions. | Phase 1 |
| [UC-004](../use-cases.md#uc-004) | Stable taxonomy IDs and kinds, subcategory ancestry, rename, and retained retirement state. Historical reads must resolve retired items. | Phase 1 |
| [UC-006](../use-cases.md#uc-006) | Saved period dates, independent selections, main-currency allocations, and the period navigation/selection model. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Manual approved entries with a period and selected subcategory, main-currency values, and atomic create/edit/delete from its Phases 1–4. | Phase 3 for activity and Phase 4 for transaction-reference checks |
| [UC-007](../UC-007_create-a-later-budget-period/implementation-plan.md) | A second period created through the actual later-period workflow from its Phases 1–4. Earlier phases can verify isolation with two stored period fixtures. | Phase 5 |
| [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md), [UC-011](../use-cases.md#uc-011), [UC-014](../use-cases.md#uc-014), [UC-015](../use-cases.md#uc-015) | Real pending uploads from UC-010 Phases 1–4, approved splits from UC-011, and dated assignment/reference rules for balance corrections. | Phase 5, for the affected checks |

UC-003 is required for exercising grant changes through the normal sharing UI. UC-002's current access model and fixture grants suffice for the earlier permission checks. UC-009 can write to a UC-006 period before UC-008 adds the financial review screen.

## Scope and acceptance criteria

1. A current participant can open any accessible period, including a previous one, and see saved dates, selections, main-currency allocations, and activity. Retained retired selections and renamed items resolve by stable ID. An inaccessible period or a period from a different profile returns the same unavailable outcome as a missing period.
2. Use the selected period's allocations and approved entries to calculate the following. Group entries by their assigned period. Resolve category kind by stable identity.

   | Metric | Calculation in the profile main currency |
   | --- | --- |
   | Expected income | Sum of selected Income allocations |
   | Received income | Sum of approved Income entry amounts |
   | Total allocated | Sum of selected non-Income allocations, including Savings and Debt |
   | Spending | Sum of approved signed non-Income entry amounts, including Savings and Debt |
   | Allocated allowance remaining | Total allocated minus spending |
   | Income remaining after spending | Received income minus spending |

   Alternative valuations, pending sources, and dated balance-adjustment deltas contribute nothing to these activity totals. Each approved entry contributes its main amount once.
3. A current owner/editor can change allocations and selections in one period. An existing retired selection remains available for historical correction. Omitting an active item allows future reselection. The correction does not modify profile taxonomy or another period's selections.
4. A successful save cannot leave an approved classification or assigned correction without a valid selection, including when a reference is added concurrently. Preserve dependent records and return actionable feedback. Reclassification or deletion uses the owning financial workflow under its own rules.
5. Recheck access on save, reject a stale update according to the agreed conflict contract, and refresh from persisted values after success. Keep a recoverable draft on rejection. A failed save leaves the prior configuration and totals intact.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| How should current/previous periods be ordered or selected when dates overlap or tie? Reuse UC-006/007 decisions. Confirm whether users choose explicitly or the UI also provides a current-period default. | Phase 1 |
| Which allocation and empty-selection rules carry over from UC-006, and what version should the review response carry for correction? The technical spec proposes aggregate rowversion and an explicit stale conflict. | Phase 2 |
| What feedback and recovery should a referenced-selection removal provide? Can a retired item be reselected in the same historical period after omission? Existing saved retired selections stay correctable. | Phase 4 |
| What order, pagination, and date/time display should the activity list use? The summary uses the assigned period regardless of transaction date. | Phase 3 |

## Proposed changes across layers

- **Domain:** Reuse period selection and allocation rules. Apply changes to the selected period only. Centralize the summary formulas so reads after writes use the same rules. Keep approved transaction edits and dated balance adjustments in their owning use cases.
- **Application:** Add an authorized period review query and correction command. Map read/write permission from current access. Check referenced selections through the existing transaction and correction boundaries and revalidate the write preconditions at commit.
- **Infrastructure:** Extend UC-006's mappings and projections in `AccountIdentityDbContext`. Project allocations and approved main-currency entry sums separately to avoid multiplying amounts across valuation or tag joins. Add concurrency protection at the period write boundary if UC-006 has none. Use a verified database constraint or transactional guard shared with classification/correction writers for removal races. Include child-only changes in version comparisons and updates.
- **API and client:** Extend the UC-006 period destination with an access-scoped GET and versioned correction endpoint following the existing finance Minimal API and BFF patterns. Expose stable selection IDs, dates, currency, summary, activity, and allowed actions in explicit DTOs. Use the existing selection UI where possible, mark retained items clearly, and keep an unsaved draft through recoverable errors. The server enforces authorization and integrity for direct callers.

## Testable implementation phases

### Phase 1 — Open and review a saved period

Deliver navigation from the profile's periods entry point and an authorized period read. Show dates, stable selections, retained items, allocations, expected income, and total allocated. Add activity totals when Phase 3 has an approved activity source.

**Red and green checks:** Open different past and current periods, including after a rename and retirement. Verify owner/editor/viewer reads, role downgrade, revoked grant, cross-profile deep link, and reload after changing the route. Cover loading, missing, unavailable, and safe retry states.

### Phase 2 — Correct allocations in the selected period

Enable versioned owner/editor updates to saved allocations, including allocations of retained retired selections. Read the saved result and recompute category sums, expected Income, and allocated totals.

**Red and green checks:** Change an Income allocation and an ordinary allocation independently. Verify a viewer cannot write, an older version loses a two-writer race, and a failure rolls back all edits. Read a second period and assert its allocations are identical to their prior values.

### Phase 3 — Review approved activity and financial totals

Consume UC-009's approved transaction read model or reuse its projection. Display period activity and all six confirmed metrics. The period ID controls membership even when the occurred-at date falls outside the displayed period.

**Red and green checks:** Use expected income 1,000, allocated 800, received 900, expenses 200, Savings 100, and Debt 50. Verify spending 350, allowance remaining 450, and income remaining 550. Add a negative movement and an alternative valuation. Exercise actual UC-009 create/edit/delete followed by a fresh review. Verify empty approved activity yields zero received/spending and review failures are visible.

### Phase 4 — Correct selections without orphaning activity

Add eligible selections, omit unreferenced ones, and enforce the agreed removal behavior for referenced selections. Verify both category-level removal and an individual child removal. Keep the allocation correction path available when removal is blocked.

**Red and green checks:** Add an active item omitted earlier, reject a retired item for new tracking under the agreed historical rules, and reject forged or cross-profile IDs. Test a classification racing selection removal in LocalDB. Verify every successful outcome satisfies both invariants and an unsuccessful operation changes neither the saved configuration nor its references.

### Phase 5 — Verify the full workflow with dependent records

Run a browser flow over two actual periods, including a correction to the earlier period and reload of both. Once the corresponding workflows exist, verify imported splits are included once per main entry, pending sources stay out of totals, and assigned dated corrections block orphaning while staying out of spending. Apply historical financial changes through UC-009/014/015 and verify the current period review and later derived carry through their integration with UC-007. Record which checks await a dependency.

## Verification and handoff

Confirm the targeted phase, dependency versions, and open decisions under `AGENTS.md`. For each behavior, capture the intended failing test, implement the minimum vertical change, and rerun to green. Use xUnit, bUnit, isolated SQL Server LocalDB for constraints and concurrent writes, and targeted Playwright for navigation and authorization. Run period/profile/financial regression suites and record test commands, results, known limitations, and evidence before marking the phase complete.
