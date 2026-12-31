# UC-010 — Upload a bank statement for review — Implementation plan

**Status:** Planning draft. All phases are unstarted. User-facing upload is gated by the PDF/OCR and import-policy decisions below. This document authorizes planning only.

## Sources and baseline

`docs/v1.0/` was the highest numeric version in the checkout and the available `origin/develop` reference. Resolve the version and verify required integrations again before implementing.

- [Written UC-010](../use-cases.md#uc-010), [flow](flow.md), [sequence](sequence.md), and [states](states.md) cover upload, source retention, payment matching, and pending review.
- The [proposal](../../PROPOSAL.md#transactions-and-ious) and [ImportedTransaction dictionary](../../migrations/schema-design.md#importedtransaction) distinguish a source record from an approved transaction. The [technical specification](../../technical.specification.md#confirmed-technology-decisions) confirms PDF with OCR support. The initial bank layouts and OCR implementation remain open, with Tesseract provisional. See [outstanding decisions](../../technical.specification.md#outstanding-decisions-and-release-gates).
- The available `origin/develop` ref contains UC-002 profiles, access resolution, Cash, and the initial GBP/USD catalog. UC-005's feature branch contains protected card storage and lifecycle. The available baseline has no import pipeline or pending-source store.

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002) | Target profile, current access, main/additional currency configuration, and the recognized currency catalog. Inherits UC-001 verified accounts and UC-020 BFF sessions. | Phase 1 |
| [UC-005](../use-cases.md#uc-005) | Exact canonical card identity, profile-scoped matching representation, active/retired state, key readiness, and masked display. Confirm the integrated local verification. | Phase 2 |
| [UC-008](../UC-008_review-and-correct-a-budget-period/implementation-plan.md), [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md) | UC-008 Phase 3 period totals and UC-009 Phase 1 real approved activity, to demonstrate that an import changes neither. | Phase 5 for financial regression evidence |

UC-003 is needed for end-to-end grant changes through the sharing UI. Earlier authorization tests can use fixture grants via UC-002. UC-006/007 period creation and UC-019 currency-settings writes are not upload prerequisites. UC-011 consumes pending sources and owns period selection, valuation, payment confirmation and approval. Its approval contract must be agreed before handoff verification. Pending-source work can finish first, with cross-use-case checks recorded as dependency-gated.

## Scope and acceptance criteria

1. A current owner/editor can submit a supported PDF for the selected profile through the protected upload workflow. Owners/editors can access their profile's pending review. Apply the agreed viewer read policy and return a non-disclosing response for inaccessible profiles and sources.
2. Each accepted source retains its internal ID and the original external ID, description, occurred-at information, signed amount, source currency, and payment reference under the confirmed source policy. Keep sensitive source references protected. An external ID alone provides no uniqueness guarantee.
3. The pending list shows source facts and either a safe masked selected method or an unresolved payment state. Suggest only the unique exact match among active saved cards in the current profile. Missing, partial, ambiguous, or unmatched evidence never selects Cash automatically.
4. A recognized foreign-currency source can remain pending without an approval period or manually entered main value. Pending data creates no approved group, valuations, balance movements, or financial totals.
5. Unsupported, failed, canceled, or uncertain uploads show a truthful outcome. Persist the agreed batch or row results consistently and apply the approved re-upload/retry policy. Avoid presenting partial imports as complete.
6. Enforce the agreed parser limits and temporary-file lifetime. Keep statement files, extracted data and full payment references out of public storage, browser persistence, diagnostics, and retained test artifacts. Recheck writer access before committing extracted records.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Which roles may list or open pending rows and which source fields may each see? How should bank/account provenance, missing IDs, missing or unsupported currencies, amount precision/sign and ambiguous local times be represented? | Phase 1 |
| What issuer reference formats qualify as an exact match, and how should incomplete references, low-confidence OCR and unavailable matching keys appear? Confirm how original source references are protected and how current suggestions behave after card edit or retirement. | Phase 2 |
| Which initial bank layouts and representative synthetic fixtures are supported? What qualifies as reliable digital text, what triggers OCR, and how are uncertain fields handled? Choose the PDF renderer, OCR wrapper, execution location, and supported languages. | Phases 3–4 |
| What body/page/resource limits, processing mode, private temporary storage, and retention apply? If originals are retained, agree access, expiry, and account/profile erasure. Measure against the agreed deployment constraints before enabling uploads. | Phases 3–4 |
| Is a statement accepted atomically or with row-level success? What defines a duplicate across banks/accounts and retries? How should the UI reconcile known failure, partial acceptance, cancellation, and a lost response? | Before exposing upload in Phase 3 |

## Proposed changes across layers

- **Domain:** Add a pending source concept with immutable original facts and a review state. Apply the agreed source validation. Keep extraction, file handling, sensitive-data protection, and approval outside this domain behavior.
- **Application:** Add an authorized pending query and import command. Use focused ports for parsing, persistence and server-side payment matching. Validate extraction before writes, enforce the agreed import consistency and duplicate policy, and check access again before committing. Return safe result codes and counts with enough context for the agreed recovery.
- **Infrastructure:** Extend `AccountIdentityDbContext` with pending-source persistence and profile-scoped query support. Use an internal source ID and implement only the approved deduplication constraints. Keep stored source facts independent of approved groups and mutable card details. Reuse UC-005's normalization and protected lookup, with a focused read port if needed. Keep PDFs, OCR tooling, and layout-specific extraction in infrastructure adapters and apply the agreed file cleanup on every exit path.
- **API and client:** Proposed surfaces are a profile-scoped upload endpoint and a bounded pending list/detail. Choose the upload media type with the processing design. Reuse authenticated finance Minimal APIs, exact-origin credentialed BFF calls, and antiforgery for upload. Use no-store DTOs, mask sensitive fields, render extracted text safely, and show upload status and retry/reconciliation actions. The pending view does not choose an approval period or approve activity.

## Testable implementation phases

### Phase 1 — Persist and review pending sources with fixture extraction

Use a deterministic test-only extractor to drive the application import path and isolated SQL persistence, with a real authorized pending read endpoint and UI. No public test parser or synthetic insertion endpoint ships. Agree the source fact contract and privacy boundary before this slice.

**Red and green checks:** Persist signed GBP and USD fixture sources without an approval period. Verify source fidelity on reload, profile isolation, actor roles, revoked access and safe absent/unavailable responses. Exercise two sources with the same external ID under the agreed namespace policy. Assert that the write touches only import-owned records.

### Phase 2 — Resolve a unique active saved card

Compute the suggestion at the pending query boundary using the current profile's authorized card lookup and retained source evidence, subject to the agreed match policy. Keep the original evidence unchanged. Return only a safe display identifier and available selection identity for a match.

**Red and green checks:** Use synthetic numbers to cover exact normalized match, identical last four, another profile's card, edited numbers, retired/restored methods and incomplete references. Test key-readiness failure separately from a genuine no-match outcome. Verify Cash is never inferred and ordinary responses and logs contain no full card references.

### Phase 3 — Upload the first agreed PDF layout

Implement the protected upload path and the first agreed digital-text/layout adapter. If the first agreed layout needs OCR, combine the real upload delivery with Phase 4. Wire the bounded parser into the same pending write path. Gate the UI by the agreed supported layouts and processing behavior.

**Red and green checks:** Upload a synthetic PDF and verify the opened pending list matches accepted source rows. Exercise wrong type, invalid PDF, resource-limit rejection, permission revoked during extraction, cancellation, storage failure, duplicates and lost response. Verify the agreed batch/row outcomes after failure and private temporary-file cleanup. Test unauthorized upload and antiforgery at the HTTP entry point.

### Phase 4 — Support scanned PDFs for the agreed layouts

Add the selected bounded OCR path and agreed routing from digital text to OCR. Verify resource usage with representative synthetic statements before enabling the supported scanner workflow. Apply the same source validation and persistence rules to both extraction paths.

**Red and green checks:** Compare the source facts for equivalent digital and scanned fixtures. Cover uncertain or missing fields, ambiguous date/currency evidence, a parser timeout, and temporary artifact cleanup. Record parser/tool versions, measured limits, and local versus deployment verification evidence.

### Phase 5 — Verify the pending workflow and UC-011 handoff

Run a browser test from the profile through upload, pending review, a matched and unmatched row, and reload. Compare UC-008 totals and UC-009 approved activity before and after a real upload when those projections are available. Once UC-011 is implemented, verify it receives the correct source ID and original facts, rechecks its own payment and currency decisions, and leaves the source pending if approval fails. Record any handoff checks awaiting UC-011.

## Verification and handoff

Apply `AGENTS.md` to scope, decisions, and phase checkpoints. Write and run focused failing tests first, then implement only the behavior needed to make them green. Use xUnit, bUnit, SQL Server LocalDB, and targeted Playwright with synthetic PDFs/accounts/cards and test-only keys. Run applicable profile, payment and approved-activity regressions. Record actual red/green output, SQL and file-cleanup evidence, supported layouts, limits, and outstanding integration or deployment checks before marking a phase complete.
