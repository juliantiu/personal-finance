# UC-012 — Manage transaction tags — Implementation plan

**Status:** Planning draft. All phases are unstarted.

## Sources and baseline

`docs/v1.0/` is the highest numeric version in the checkout and available `origin/develop`. The available baseline creates default IOU and IOU REPAYMENT tags through UC-002. Review `InitialTag`, `TagRecord`, `ProfileCreationConfiguration` and the existing profile details projection before adding a separate management destination.

- [Written UC-012](../use-cases.md#uc-012), [flow](flow.md), [sequence](sequence.md), and [states](states.md).
- [Tag and EntryTag model](../../migrations/schema-design.md#tag-and-entrytag), [A5 and lifecycle decisions](../../migrations/schema-design.md#assumptions-and-remaining-decisions), and [proposal](../../PROPOSAL.md#transactions-and-ious).

## Required prior implementations

| Prior use case | Required finished behavior | Required before |
| --- | --- | --- |
| [UC-002](../use-cases.md#uc-002) | Profile access and existing stable default role identities. Inherits UC-001 and UC-020. | Phase 1 |
| [UC-009](../UC-009_create-edit-or-delete-an-approved-transaction/implementation-plan.md), [UC-011](../UC-011_approve-or-split-a-pending-transaction/implementation-plan.md) | Approved entry identities and entry-level tag associations, including independently tagged split siblings. Catalog reads and custom creation from UC-012 Phases 1–2 can be delivered before these associations. | Phase 3 for each real consumer, Phase 4 for used-tag deletion |
| [UC-013](../UC-013_link-repayments-to-an-iou/implementation-plan.md) | Saved repayment links and constraints protecting required role memberships. | Phase 5 for link-preservation regression |

UC-003 enables grant-change verification through sharing. Earlier permission tests can seed grants.

## Scope and acceptance criteria

1. Participants with current access can review the profile's default roles and custom tags. Owners/editors manage custom tags. A role is identified by its stable code, independent of display label. Default roles remain available to all their consumers.
2. Creating or renaming a custom tag follows the agreed naming rules. Renaming keeps its ID and existing associations. Stable IDs distinguish independently selectable tags under the accepted duplicate-name policy.
3. Each approved entry can reference several eligible profile tags. A split sibling's tag set is independent. Applying a role tag creates no repayment link.
4. Deleting a custom tag uses the confirmed association policy and preserves approved groups, entries, valuations, and repayment links. Concurrent assignment and deletion cannot leave a dangling association or report an unsaved assignment as successful.
5. Direct API calls recheck access and profile ownership. Rejected or stale changes preserve confirmed data and offer a safe recovery path.

## Decisions to resolve before the affected phase

| Question | Gate |
| --- | --- |
| Which labels, normalization, maximum lengths, duplicate-name rules, and reserved names apply? May default role labels be edited while role identity stays fixed? | Phases 1–2 |
| Confirm profile scope and whether deleting a used custom tag removes associations as proposed by A5 or follows another explicit lifecycle. What confirmation, stale-request and retry behavior should users see? | Phase 4 |
| Can a system-role membership be removed while a link exists, and what explicit link resolution must occur first? Agree with UC-013 before changing either boundary. | Phase 5 |

## Proposed changes across layers

- **Domain:** Extend tag definitions with the approved custom-name and role rules. Model entry membership as a collection of distinct tag IDs. Reuse approved-entry behavior for assignments and keep repayment linkage in UC-013.
- **Application:** Add profile-scoped catalog queries and custom create/edit/delete commands. Resolve current permissions each time. Reuse the same eligibility rule in the manual and split commands.
- **Infrastructure:** Extend `TagRecord` and existing profile initialization. Preserve default role IDs and role uniqueness. Use entry/tag keys and same-profile constraints or verified transactional checks. Implement approved used-tag deletion and concurrent assignment protection with the owning entry stores.
- **API/client:** Add a protected management destination from profile details with explicit read-only and writer states. Expose stable tag IDs and roles. Reuse credentialed BFF, no-store reads and antiforgery writes. Use the shared catalog in the UC-009/011 entry pickers.

## Testable implementation phases

### Phase 1 — Review the current tag catalog

Read existing tags through a protected route, distinguishing system roles and custom labels. **Red and green checks:** Confirm exactly the two seeded defaults by role, no duplicate rendering keys, inaccessible/missing endpoints, viewer access, and distinct empty-custom versus failed-load states.

### Phase 2 — Create and rename custom tags

Add versioned writer controls and atomic persistence under the agreed name policy. Success rereads saved tags. **Red and green checks:** Exercise normalization and duplicate cases, stable IDs after rename, revoked writes, reserved roles, concurrent edits, and a failed save retaining the draft and previous label. Deliver the stable catalog contract to UC-009/011 here.

### Phase 3 — Select multiple tags on approved entries

Integrate the same catalog in the finished manual and import approval paths, adding the association persistence where the owning use case requires it. **Red and green checks:** Save two tags on one manual entry and different tags on two split siblings, reject an ID from another profile and duplicate associations, and confirm a label rename is visible without rewriting entries.

### Phase 4 — Delete a custom tag

Apply the confirmed used-tag policy atomically. Keep protected default roles available. **Red and green checks:** Cover unused and used custom definitions, stale updates, concurrent assignment, denied system-role deletion under the agreed rule, fault rollback, and unchanged approved monetary data and group membership.

### Phase 5 — Verify tag lifecycle against repayment links

Run the management workflow in the browser and exercise real tagged entries and repayment links. Prove an unrelated custom-tag change preserves links, required role changes follow the approved link policy, and tagging alone creates no link. Record any checks that await UC-013.

## Verification and handoff

Resolve decisions and agree the phase under `AGENTS.md`. Run focused red tests first, then the smallest implementation and the corresponding green tests. Use xUnit, bUnit, LocalDB for key constraints/races, and a targeted Playwright case. Record actual results, reference preservation, and dependency gates before marking a phase complete.
