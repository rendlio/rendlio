# `legal/permissions/` — the permission evidence corpus intake runs on

FS-13 §1.5 step 1: **no evidence, no intake.** Before any real-world workbook enters the corpus,
the written permission that lets us hold, render and score it is scanned into this directory, and
the file's `meta.yaml` names it in `source.permissionRef` (FS-13 §1.3 rule 4).

This tree is **human work**. `harness intake` checks that the document named by a `permissionRef`
exists here and refuses the file when it does not. It never writes a document here, never edits one,
and never fills a gap with a placeholder — a tool that could author its own evidence would be
manufacturing the record that permission was obtained.

## What belongs here

One document per permission, named `<yyyy-MM>-<who>.<ext>`:

| Kind | What the document is |
|---|---|
| Contributed file (`source.kind: contributed`) | The contributor's written permission — a signed letter, a countersigned form, or an email thread that states the grant in the contributor's own words. |
| The operator's own files | A self-permission record: the operator states, in writing and dated, which files they own and on what basis they may be published under the public tier's licence. |
| Public-licence file (`source.kind: public-licence`) | Nothing. Those are covered by `source.url` plus an SPDX `source.licence` from FS-13 §1.3 rule 5's approved redistribution list, and the sidecar carries both. |

A document has to say, at minimum: who granted it, what they granted (hold / render / score /
publish, and which of those), which files it covers, and the date. A grant that does not name what
it permits is not evidence of anything in particular.

## What must never be here

- **The workbooks themselves.** The corpus never enters git — `corpus/` is git-ignored and the blob
  upload is an operator or CI action (FS-13 §1.1).
- **Anything confidential-tier.** Permission documents for `source.kind: confidential` files live in
  the confidential legal store — `<store>/legal/`, inside FS-13 §1.6's registered store
  (`docs/ops/confidential-store.md`) — and never in this repo. Off that machine `harness validate`
  asks only that such a `permissionRef` be *present*, because the document is somewhere the run
  cannot see; on it, the reference is resolved inside `<store>/legal/` and a reference that names no
  document there is a rule-4 breach (FS-13 §1.3 rule 4, §1.6).
- **Secrets of any kind** — no credentials, no SAS tokens, no storage keys.
- **Personal data beyond what the grant needs.** A name and a role is a grant; a contact database
  is not.

## Two clauses every grant is subject to

Both are FS-13 §1.6 and both are recorded here because a contributor is entitled to know them at the
moment they grant permission, not later:

- **The KILL clause.** If the venture is killed, every confidential file is destroyed within
  30 calendar days — the whole registered store, and any blob once a container exists — and a
  deletion record naming the file id, the deletion date and the operator is written to
  `legal/deletions/`. The exception is a contributor who re-consents in writing to continued
  retention.
- **Re-consent.** Contributors are re-contacted at each milestone gate that materially changes how
  their files are used. First use in competitor benchmarking requires explicit consent (FS-13 §6,
  URS COR-30 / GOV-03).

The procedure that reads all of this is `docs/CORPUS-INTAKE.md`.
