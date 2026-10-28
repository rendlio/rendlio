# `legal/deletions/` — the record that a file was destroyed

FS-13 §1.6's KILL clause: if the venture is killed, **every confidential corpus file is deleted
within 30 calendar days** — the blob, its oracle PDFs and every run artefact derived from it — and a
deletion record is written here. The one exception is a contributor who re-consents in writing to
continued retention; that re-consent is filed in `legal/permissions/`, not here.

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
| What was destroyed | The blob, the oracle PDFs under each build-keyed tree, and the run artefacts. Name each one; "everything" is not a record. |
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
(FS-13 §1.1) and are not deleted on a kill. If one is ever withdrawn, the withdrawal is a
`legal/permissions/` document and its removal is a corpus change, not a deletion record.
