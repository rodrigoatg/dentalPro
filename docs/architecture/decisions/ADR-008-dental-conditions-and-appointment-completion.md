# ADR-008 — Dental conditions and appointment completion

## Status

Accepted. Domain and Stage 2A persistence/re-hydration are implemented.
Application integration, concurrency locking (Stage 2B), API and UI work
remain pending.

## Context

The existing Odontogram is a stable child of MedicalRecord, while
TreatmentTooth tracks treatment progress rather than the patient's current
dental condition. The MVP requires current conditions by permanent FDI tooth
and optional anatomical surface, with traceable status changes. Clinical
conditions and performed/planned treatments are separate concepts.

Appointment completion also needs to represent an attended visit. A scheduled
appointment must not be marked completed before confirmation. Verifying that
a clinical entry exists requires a query across aggregates and therefore
does not belong in the Appointment domain entity.

## Decision

- Keep one Odontogram associated with each MedicalRecord and make it the
  aggregate root for the patient's dental conditions.
- Represent each finding as an individual `DentalCondition` applying to one
  FDI tooth and either the whole tooth or one surface. Multiple selected
  surfaces produce multiple condition entities.
- Share the existing permanent FDI `ToothNumber` value object. Use a
  `DentalSurface` enum and domain validation for maxillary/mandibular and
  anterior/posterior anatomy.
- Use a closed `DentalConditionCode` enum and centralized
  `DentalConditionCatalog` for stable codes and allowed scope. The MVP catalog
  contains Healthy, Caries, Restoration, Crown, Fracture, Missing, Implant,
  Endodontics and Sealant.
- Keep current status on DentalCondition and append immutable
  `DentalConditionStatusHistory` entries for creation and every transition.
  Legal transitions are `null -> Active` and `Active -> Resolved`. Resolved is
  terminal; re-detection creates another condition.
- Whole-tooth and surface conditions cannot be active together for a tooth;
  only one active condition may occupy a given scope. Different surfaces may
  hold active conditions concurrently. To create a whole-tooth condition,
  localized active conditions must be explicitly resolved. When a localized
  finding other than Healthy is created, an active whole-tooth Healthy
  condition is automatically resolved and that resolution is returned to the
  caller. Other whole-tooth findings require explicit resolution first.
- One registration batch cannot contain both whole-tooth and surface
  conditions for the same tooth, regardless of code or input order. The full
  batch is rejected before aggregate mutation. The automatic Healthy
  resolution applies only when Healthy was already active before that
  operation; it does not allow a batch to introduce Healthy and a localized
  finding together.
- Missing is whole-tooth only and follows the same explicit resolution rule.
  Absence of a finding does not assert that a surface is healthy.
- A condition may identify its origin ClinicalEntry and, after resolution,
  the resolving ClinicalEntry. Application validates that these entries
  belong to the same patient and operation. Domain does not query other
  aggregates.
- Do not associate TreatmentId in the initial MVP. A treatment does not
  change condition state automatically.
- Validate a batch completely before applying it to the in-memory aggregate,
  so invalid grouped surface operations do not leave partial aggregate state.
- Only a Confirmed Appointment may transition to Completed. Application must
  verify that at least one ClinicalEntry is associated before completion;
  that cross-aggregate query is outside Domain.

## Consequences

- The Domain expresses the approved clinical rules without persistence or
  framework dependencies. Infrastructure maps current conditions and
  append-only status history in separate tables and rehydrates the complete
  aggregate. PostgreSQL checks validate catalog scope, permanent FDI and
  surface anatomy; partial unique indexes protect duplicate active scopes.
- A database trigger rejects updates, deletes and truncation of
  `DentalConditionStatusHistory`. Foreign keys to odontograms, clinical
  entries and users use restricted deletion.
- A second migration protects `DentalConditions`: DELETE and TRUNCATE are rejected and
  UPDATE permits only `Active -> Resolved` without changing original finding
  data. Deferred constraint triggers validate at transaction commit that each
  active condition has exactly one matching initial event and each resolved
  condition has matching initial and terminal events, including their clinical
  entry IDs and timestamps.
- The persistence repository stages odontogram changes in the surrounding
  unit of work and does not save independently. `CreateClinicalEntry` uses the
  locked MedicalRecord's Odontogram, creates the ClinicalEntry first so its
  generated ID can identify condition origin and resolution events, and stages
  both aggregates for one SaveChanges and commit. Explicit resolutions must
  belong to that Odontogram and still be active. Appointment references must
  identify a Confirmed appointment for the same patient and actor dentist.
- `ClinicalRecordRepository.GetForUpdateAsync` requires the active clinical
  unit-of-work transaction, locks the matching `Odontograms` row with
  PostgreSQL `SELECT FOR UPDATE`, then reloads the full aggregate without
  relying on tracked row instances. The lock remains held through the unit of
  work's `SaveChanges` and commit/rollback. Different odontograms use different
  row locks and may proceed concurrently.
- Deferred validation guarantees within-transaction state/history consistency;
  it complements the lock and is still necessary to reject incomplete writes.
  The lock protocol applies only to callers using this repository; direct SQL
  or another writer that bypasses it is not serialized by this mechanism.
- The Application command accepts condition registrations and explicit
  condition IDs to resolve. The API contract is unchanged in this stage.
  Invalid anatomical/catalog data is validated through Domain; missing or
  resolved conditions and odontogram rule conflicts are represented by
  distinct Application exceptions. PostgreSQL lock deadlocks and serialization
  failures are translated at the repository boundary.
- Existing Odontogram rows are preserved by the additive migration; no
  backfill, bootstrap, or database execution is part of migration generation.
- Tests must cover FDI/surface compatibility, catalog scope, duplicate and
  cross-scope conflicts, Healthy resolution, terminal resolution, batch
  atomicity and the Appointment transition rule.
- Existing appointment tests and documentation that allow
  `Scheduled -> Completed` must be updated.

## Alternatives considered

### Reuse TreatmentTooth as current dental condition

Rejected because it represents treatment progress and cannot represent
independent observations, terminal findings or their state history.

### One condition containing a collection of surfaces

Rejected because each tooth/surface finding must have independent identity,
resolution and history.

### Automatically resolve all conditions when a treatment is recorded

Rejected because a treatment and the condition it addresses are distinct; a
procedure does not prove that every finding has resolved.

### Keep current Appointment completion transition from Scheduled

Rejected because the approved workflow requires confirmation before marking
an appointment completed.
