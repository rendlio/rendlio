# `legal/deletions/` — the record that a file was destroyed

FS-13 §1.6's KILL clause: if the venture is killed, **every confidential corpus file is deleted
within 30 calendar days** — its entry, its oracle PDFs and every run artefact derived from it — and a
deletion record is written here. The one exception is a contributor who re-consents in writing to
continued retention; that re-consent is filed in `legal/permissions/`, not here.

**Where "every" is, as of 2026-11-28 (RE-1274).** The confidential tier lives in FS-13 §1.6's
registered store — one rooted directory outside every checkout, pinned by
`spec/harness-config.yaml`'s `confidentialRunner.store` and registered in
`docs/ops/confidential-store.md` §1 — and the store holds all four trees: `corpus/`, `legal/`,
`oracle/` and `runs/`. That is the whole of what a kill deletes, and having one known location is
the reason the store is a pin and lives outside every checkout: a mirror inside a worktree would be
removed with the worktree, leaving a clause with nothing to point at. There is no blob today; §1.6's
Azure container is still future (`docs/ops/confidential-store.md` §3), and when it exists it is a
second location this clause names, not a replacement for the first.

A deletion is only a promise until somebody can point at the record of it. That is what this tree is
for: the promise is made in `legal/permissions/README.md`, and this is where it is discharged.

This tree is **human work**. Nothing in the harness writes here. `harness intake` and `harness
coverage` read permission evidence and counts; neither deletes a file, and neither may author the
record that one was deleted.

## What belongs here

One record per deletion event, named `<yyyy-MM-dd>-<what>.md`, stating:

| Field | Content |
|---|---|
| File ids | Every corpus id destroyed, e.g. `CNF-0007`. Ids, never names — the id is what the redacted index (`spec/corpus-confidential-index.yaml`) already carries. |
| What was destroyed | The store entry, the oracle PDFs under each build-keyed tree, the run artefacts — and the blob, once there is one. Name each one; "everything" is not a record. |
| Deletion date | The date the last of them went, ISO `yyyy-MM-dd`. |
| Operator | Who performed it. |
| Trigger | The KILL clause, a contributor's withdrawal, or an expired retention — whichever it was. |

The matching rows are removed from `spec/corpus-confidential-index.yaml` in the same change, so the
index and this record never disagree about what exists.

## What must never be here

- **The workbooks, or any part of them.** A deletion record that carried a copy of the file would be
  the one place the file survived.
- **Contributor names, contact details or the content of a grant.** Those are `legal/permissions/`.
- **Secrets of any kind** — no credentials, no SAS tokens, no storage keys.

Public-tier files are not covered by this clause: they are published as a separate repository at
M5 (FS-13 §1.1) and are not deleted on a kill. If one is ever withdrawn, the withdrawal is a
`legal/permissions/` document and its removal is a corpus change, not a deletion record.
