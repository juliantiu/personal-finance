# UC-007 — Create a later budget period — Implementation plan

**Status:** Planning draft. All phases are unstarted. This document authorizes planning only.

## Sources and baseline

`docs/v1.0/` was the highest numeric version in the checkout and the available `origin/develop` reference. Resolve the version and verify the integrated implementation baseline again before starting a phase.

- [Written UC-007](../use-cases.md#uc-007), [flow](flow.md), [sequence](sequence.md), and [states](states.md) define the creation workflow.
- The [proposal](../../PROPOSAL.md), [logical schema](../../migrations/schema-design.md#periods-and-item-history), and [technical specification](../../technical.specification.md#data-and-financial-integrity) define independent selections, date ordering, and derived balances. D5, D6, D11, and D12 apply.
- The available `origin/develop` reference contains UC-002 profile setup and access. Its `ProfileEndpoints`, `ICurrentAccount`, profile readers, and `AccountIdentityDbContext` are the integration points. Period storage and period UI are absent in that reference.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002 — Create and access budget profiles](../use-cases.md#uc-002) | Profile identity, current owner/editor/viewer access, main currency, and protected profile destination. UC-001 verified accounts and UC-020 BFF sessions are inherited prerequisites. | Phase 1 |
| [UC-004 — Maintain categories and subcategories](../use-cases.md#uc-004) | Stable parent/child IDs, lookup by profile, independent retirement, and effective availability through the parent. The available UC-004 branch has a category read slice. Verify its required mutation and retirement behavior has landed. | Phase 1 |
| [UC-006 — Create the first budget period](../use-cases.md#uc-006) | Saved period dates, period-scoped selection and allocation storage, main-currency validation, and a period creation entry point. UC-007 extends this implementation. | Phase 1 |
| [UC-009](../use-cases.md#uc-009), [UC-011](../use-cases.md#uc-011), [UC-014](../use-cases.md#uc-014), [UC-015](../use-cases.md#uc-015) | Approved manual and imported movements plus dated Savings/Debt deltas, with historical changes reflected in the timeline. | Phase 5, for each source of carry |

UC-003 is required for browser verification of real grant changes. Seed grants in the existing test fixtures for authorization coverage until sharing is available. Phases 1–4 deliver later-period creation for UC-008 and UC-009 to exercise while the financial history needed for Phase 5 is being implemented. UC-013 and UC-016 own IOU links and reporting. Verify their retained-obligation behavior through those workflows when available.

## Scope and acceptance criteria

1. A current owner/editor can start a later period in a profile that already has periods. A viewer cannot preview a creation draft or save it. An inaccessible profile exposes no dates, allocations, or predecessor identity.
2. Resolve the predecessor from the proposed period dates using the agreed date policy. A test whose creation order disagrees with date order must select the date-ordered predecessor. Resolve ambiguous dates through the agreed policy.
3. Copy eligible category and subcategory references and each selected child's main-currency allocation, including selected zero allocations. Category sums and expected Income derive from the new draft's own selections. Retired items and children of retired categories are unavailable for new selection or copy.
4. The writer can accept the copy or change selections and allocations, including adding an active item omitted in the predecessor. The result owns its dates and allocations. Editing the predecessor or inserting a backdated period leaves all other saved period configurations intact.
5. A successful save creates one complete period. It starts with zero spending and no copied approved activity. Earlier movements and corrections supply derived Savings/Debt carry, including changes made after later periods were created. Period creation preserves the source history supporting balances and unpaid obligations.
6. Failed or stale saves preserve the permitted draft and show an actionable result without claiming creation. The server checks profile access and taxonomy eligibility again at commit.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| How is the predecessor determined when periods overlap, share dates, or a backdated candidate has no earlier period? Which date comparisons and boundaries apply, including the handoff to first-period creation? Use UC-006's confirmed rules where they settle these cases. | Phase 1 |
| If the predecessor, its allocations, or available items change after preview, what should the writer see and what must they reconfirm? Should a lost response be resolved by an operation ID or by explicit refresh before a retry? | Phase 2 |
| Does a category remain selected when all of its copied children are filtered out? What rules apply to empty selections, negative allocations, and precision if UC-006 leaves any unresolved? | Before the phase that copies or accepts the affected selection |
| At what instant is opening carry measured, and how are same-time and future-dated events handled? Agree on the same effective-time rules as UC-014/015. | Phase 5 |

## Proposed changes across layers

- **Domain:** Extend the UC-006 period model with predecessor-copy behavior and reuse its date, selection, allocation, and category-sum rules. Keep keys stable for taxonomy items and distinct for each period's own selections. Project opening carry from the shared financial timeline.
- **Application:** Add a profile-scoped draft query and later-period create command. Reuse the first-period write path where behavior is shared. Validate current writer access, source and target profile, and current eligibility on save. Follow the agreed stale-draft contract.
- **Infrastructure:** Query periods by dates within the profile and read effective retirement through both child and parent. Use the existing period mappings and commit the period and all selection rows together. Add an index or schema change only if a verified requirement cannot be met by UC-006's mappings. Coordinate the save with the relevant concurrent taxonomy and period changes.
- **API and client:** Extend the UC-006 protected creation flow from profile details. Proposed contract is a writer-only preview plus the existing or a dedicated profile-scoped create command, depending on the UC-006 shape. Return copied allocations, available IDs, currency, and safe validation/conflict outcomes. Use existing BFF credentials, antiforgery for writes, no-store responses, and a MudBlazor draft with explicit confirmation and retry.

## Testable implementation phases

### Phase 1 — Preview the predecessor

Deliver the protected dates-to-preview flow through the real API and client. Return the chosen predecessor and eligible copied references/allocations. Keep preview side-effect-free.

**Red and green checks:** Seed periods in reverse creation order and a second profile with competing dates. Verify the selected source, same-profile isolation, agreed no-source/ambiguous behavior, renamed stable IDs, child and parent retirement, selected zero, and viewer/expired-session access. A component test covers changing dates during a request and ignoring the old preview.

### Phase 2 — Save the copy as a new period

Save the confirmed draft through the real creation path and navigate to the resulting period. Treat preview as editable input and enforce the agreed stale-draft behavior in the command. Commit selections and allocations atomically.

**Red and green checks:** Reopen both periods and compare saved dates, IDs, and allocations. Confirm zero spending, derived category sums, and expected Income. Exercise a write failure after the root is staged, access loss, a changed predecessor or retired item, and a lost response. Verify provider-level atomicity and the agreed duplicate-submission behavior.

### Phase 3 — Adjust the copied selections and allocations

Use the UC-006 selection editor to add eligible items, omit eligible copies, and change amounts. Recompute the totals before save and read confirmed values after save.

**Red and green checks:** Add an active item omitted earlier, save a selected zero, and change the new allocation independently. Check forged foreign IDs, duplicates, a child without its selected parent, and rejected amounts. After a backdated insertion, assert that existing later periods retain their original selections and allocations.

### Phase 4 — Verify the complete creation flow

Run the owner/editor workflow from a first period through preview, edit, save, and reload. Cover viewer and stale-access outcomes, retry after a known failed save, and recovery from an uncertain save result. Record which sharing checks used seeded grants.

### Phase 5 — Verify derived opening balances with real history

Use the finished movement and correction paths to show opening Savings/Debt at the agreed boundary. Reuse their calculation service or query. Dated corrections and later edits to earlier activity must be reflected without saving an opening checkpoint on the new period.

**Red and green checks:** Use signed Savings/Debt movements, independent debt paid/remaining corrections, and a manual Savings reset recorded as a delta. Change an earlier amount and assert that the later carry changes, including after reset. Verify that allocation edits, pending imports, and alternative valuations contribute no movements and that omission/retirement preserves the relevant history. Record any report-level checks awaiting UC-016.

## Verification and handoff

Before each phase, confirm its dependencies on the target branch, resolve its decisions, and agree the implementation scope under `AGENTS.md`. Run the focused test first and capture the intended behavioral failure, then rerun to green after the minimum vertical change. Use xUnit, bUnit, isolated SQL Server LocalDB, and Playwright as appropriate. Run the relevant UC-002/004/006 regression suites and record commands, observed red/green results, database evidence, and outstanding gates before marking a phase complete.
