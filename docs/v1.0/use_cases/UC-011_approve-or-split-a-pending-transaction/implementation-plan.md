# UC-011 — Approve or split a pending transaction — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. The available reference contains profile access and initial currency settings. Pending sources and approved transaction records depend on the slices below.

- [Written UC-011](../use-cases.md#uc-011), [flow](flow.md), [sequence](sequence.md), [states](states.md), and [proposal](../../PROPOSAL.md#transactions-and-ious).
- [Logical reconciliation rules](../../migrations/schema-design.md#review-splitting-and-transaction-deletion) and [technical specification](../../technical.specification.md#data-and-financial-integrity) cover D3, D7, D10, D11, source provenance and atomic approval.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002), [UC-004](../use-cases.md#uc-004), [UC-006](../use-cases.md#uc-006) | Current access, main currency, stable category kinds, and saved period selections. UC-001 verified accounts and UC-020 BFF sessions are inherited. | Phase 1 |
| [UC-005](../use-cases.md#uc-005), [UC-010](../UC-010_upload-a-bank-statement-for-review/implementation-plan.md) | Active profile payment methods and explicit Cash. Persisted pending source with original facts and safe match suggestion. Use UC-010 Phases 1–2 for the source boundary and Phases 3–4 for real PDF acceptance. | Phase 1, then Phase 5 for PDF handoff |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | Phase 1 approved group, entries and currency values, plus reusable approved activity read. The imported edit/delete slice itself follows UC-011. | Phase 2 |
| [UC-012](../UC-012_manage-transaction-tags/implementation-plan.md) | Published profile-scoped custom tag IDs and per-entry association rules. Initial choices can use UC-002 default roles for an agreed slice. | Phase 4 for custom tags |
| [UC-019](../use-cases.md#uc-019) | The source-enablement policy confirmed in the plan on `v1.0/uc-019/configure-profile-currencies` applies from the first approval. Read the existing UC-002 membership for validation. UC-019 Phases 2–3 are needed for real settings changes and the disable-versus-approval race. | Phase 3 for foreign approval, Phase 5 for settings integration |

UC-007 and UC-008 supply later-period and real financial-review acceptance in Phase 5. UC-003 supplies grant-change UI verification. Earlier permission tests can seed grants through existing fixtures.

## Scope and acceptance criteria

1. A current owner/editor opens a pending source by profile and internal source ID, reviews the retained facts, and picks one eligible period, shared occurred-at time, and payment. Confirm the current suggestion or explicitly choose an eligible alternative, including Cash. An unresolved method is never silently set to Cash.
2. The writer classifies one or several entries using subcategories selected in that period. Description, optional comment, and tags belong to each entry. Every supplied valuation of an Income entry is positive.
3. Each portion has the source value and every supplied non-source value. Same-main source amounts serve both purposes. For a foreign source, the writer supplies a whole main amount manually. Source portions sum exactly to the retained source amount. Each non-source distribution independently sums to its declared amount. The source currency must be enabled for approval, including when the currency catalog recognizes it but membership is currently disabled.
4. Commit the group, entries, valuations, declarations, tags, and pending-to-reviewed transition together. Keep the original source unchanged. A competing or repeated approval cannot create another group. Any failed validation or write leaves a still-pending source pending and adds no financial effect.
5. Read approved activity using one main valuation per entry. Assign budget activity by the selected period and keep occurred-at time available to date reports. Leaving a draft preserves the pending row.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| How is the shared date/time selected, including out-of-period dates, ambiguous source timestamps, and display zone? Which retained selections can accept historical classification? Reuse settled UC-009/010 rules. | Phase 1 |
| What scale, excess-precision, zero, paired-sign and text limits apply to source and entered amounts? What retry result should a repeated request or lost response return? | Phase 2 |
| How are unsupported or missing source currency/amount records corrected upstream if UC-010 retains them? How should the reviewer recover from a recognized but disabled source currency? | Phase 3 |
| What entry-count limits and split-entry editing interactions apply? Confirm optional tag entitlement and eligibility against UC-012. User-entered portions must reconcile in each currency. | Phase 4 |

## Proposed changes across layers

- **Domain:** Extend the UC-009 approved Transaction aggregate to construct an imported group. Keep shared facts at the root and reconcile exact decimals by currency. Require source and main valuations for each portion. A missing optional currency on some portions fails if that currency was supplied for the operation.
- **Application:** Add an authorized draft query and one approval command. Reuse current account, profile access, period membership, active payments, currencies and tag queries. Revalidate the current source state and every write precondition at commit.
- **Infrastructure:** Add the optional source link with unique source use, plus whole non-source declarations and any missing entry associations. Use the current database and a single atomic write boundary. Coordinate with competing approval, selection removal, card lifecycle and currency settings. Preserve existing manual groups and constrain foreign references to the same profile.
- **API/client:** Extend the UC-010 pending destination with a protected review view and an antiforgery-protected approval action. Provide safe validation at field, portion and currency-distribution level, keep failed drafts in memory, and refresh pending/approved state after success or an uncertain result.

## Testable implementation phases

### Phase 1 — Open a pending source for classification

Present original facts, profile-scoped period and selection choices, and eligible payment methods. Keep the draft local until approval. **Red and green checks:** Cover already reviewed, wrong-profile and missing sources, a renewed or retired card suggestion, explicit Cash, viewer/direct access, and late results from a previous period selection.

### Phase 2 — Approve a same-main source as one entry

Reuse the UC-009 write/read path for one approved entry and record source lineage. Atomically mark the import reviewed. **Red and green checks:** Reopen an approved entry with exact original main amount, verify pending disappearance, reject nonpositive Income and forged references, and exercise late SQL failure, duplicate submissions, two simultaneous approvals, session loss, and retry after a lost response.

### Phase 3 — Approve foreign sources with explicit valuations

Require manual main valuation and the enabled source currency. Save source and declared main/optional values without conversion. **Red and green checks:** Reject missing main or disabled source, keep the source pending on failure, and verify entered alternatives remain separate and excluded from the financial projection.

### Phase 4 — Approve a reconciled multi-entry split

Add multiple portions with individual descriptions, comments, classifications and tags. Reconcile each supplied currency separately. **Red and green checks:** Approve a restaurant split with only the for-others part tagged IOU, reject missing and mismatched portions in each currency, and prove an invalid last portion or failed final write leaves no group or reviewed transition.

### Phase 5 — Verify import-to-approval integration

Run a real upload-to-review-to-approval browser flow. Use periods with differing approval and incurred dates. Compare UC-008 results before and after approval, and verify a disable-versus-approval race with UC-019 once its settings guard lands. Hand off source and split invariants to UC-009 imported correction and UC-013 eligibility, and record cross-case checks still awaiting those slices.

## Verification and handoff

Resolve the affected decisions and confirm the phase scope under `AGENTS.md`. Capture the intended red failure, then implement the minimum vertical slice and rerun to green. Use synthetic sources, xUnit, bUnit, isolated LocalDB for atomicity/concurrency, and Playwright for the review path. Record the commands, evidence, migration and regression results, and dependency gates before marking a phase complete.
