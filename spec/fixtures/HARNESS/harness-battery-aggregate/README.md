# HARNESS/harness-battery-aggregate

**Exercises:** §1.8's aggregate over a prepared battery run — FS-13 §Fixtures row 20.
**Owning FS section:** FS-13 §1.8 (rules 5, 7 and 8), §3.1, docs/RUBRIC.md §6 and §5.
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-local-battery`.

## Intent

FS-13 §1.8's local fidelity battery measures a population this repository may not keep: third-party
workbooks with no redistribution licence, or the operator's own private data. The one artefact of a
run that may leave the registered store is the **aggregate**, and the aggregate is counts. This row
is the committed instance of that composition: a prepared run, and the exact document §1.8 rule 7
says a run over it must produce.

**This is not a pair, and it is not a workbook.** There is no `oracle.pdf`, no `candidate.pdf` and no
`input.xlsx`. §1.8's aggregate measures nothing — its inputs are documents earlier steps already
wrote — so the prepared input is those documents, which is the shape `harness-baseline-gate` already
has one document further on and `harness-worked-example` has two.

## What is here

```
harness-battery-aggregate/
  ledger.tsv              §1.8's ledger: five handles, four ParseOk and one screened out
  plan.json               the population census and the sample's parameters
  export.json             which handles desktop Excel opened — three of the four queued
  ms-fonts/BAT-000n/      score.json + report.json for the three that opened
  expected.battery.json   the aggregate §1.8 rule 7 defines over all of the above
  README.md
```

## The prepared run, and why each number is the number it is

**The ledger's five rows.** Four parsed cleanly under FS-12 §5's default limits and one did not —
`BAT-0005`, recorded `LimitTrip` with `W8003`, which is the FS-12 total-uncompressed-bytes cap. §1.8
rule 3 says a screened-out file is counted and **never handed to the rig**, so it is absent from
`export.json` entirely rather than present as a refusal. Those are different claims and the fixture
holds both: `screenedOut` counts one, `refused` counts a different one.

**The digests are the SHA-256 of each row's own relative path.** There is no file here, so the column
describes bytes that are not present. A fabricated 64-hex constant would be indistinguishable from a
measured one; this one is checkable, which is the property `harness-honesty-*`'s empty-input digest
has for the same reason. `BatteryAggregateFixtureTests.Every_fixture_digest_is_the_sha_256_of_the_path_beside_it`
re-derives all five.

**The relative paths are invented, and are shaped like the population's.** FUSE names its files by
GUID with no extension, so the paths here are GUID-shaped under two batch directories. Nothing about
them resolves anywhere: the battery never reads a file to aggregate.

**The run id is FS-13 §1.8 rule 5's population digest** — the first twelve hexadecimal characters of
SHA-256 over the ledger's `(relativePath, sha256)` rows, tab-separated, LF-terminated, in handle
order. It is `ebd4015b27e9`, and the suite recomputes it from `ledger.tsv` rather than trusting this
sentence. Twelve characters and not sixteen is rule 5's own decision: §1.8 rule 7's leak guard
refuses any run of sixteen or more hexadecimal characters as a possible file digest, and the run id
has to be able to appear in the aggregate.

**The export document.** Three handles opened, one did not. The refusal is the §2.2 rule-1 shape —
timed out twice, killed and retried once — so `refused` is 1 and `hrn001` is 1. §1.8 rule 7 carries
both because they are different claims: `HRN021` counts handles that are not in the scored
population, and `HRN001` is the rig's record of why. They are equal here, and a run where they differ
is a run whose runner changed under it.

**Three scores, three bands, and one `C-RENDER-FAIL`.**

| Handle | Findings | Band | Acceptable | Why |
|---|---|---|---|---|
| `BAT-0001` | none | A | yes | RUBRIC §6: no CRITICAL and no MAJOR. |
| `BAT-0002` | one `M-SSIM-FLOOR` | B | yes | §6: no CRITICAL, one MAJOR; §5 admits up to two. |
| `BAT-0003` | one `C-RENDER-FAIL` | D | no | §6: any CRITICAL is band D. |

`BAT-0003`'s detail states **exit 4**, which is what §1.8 rule 7's `renderFailExitCodes` split reads:
FS-13 §3.1's `Finding` record has a code, a page, a detail and a region, and the exit code is in the
detail because that is the only field it fits. The wording is `FindingCodes.RenderFailExitPrefix`
verbatim, which is a constant precisely so the split and the pipeline cannot drift apart. Its
`pages` are `{0, 0}` and its `ssimPerPage` is `[]` — FS-13 §3.1's amendment of 2026-11-21, point 2:
a file that never reached step 3 counted nothing.

**The three compat reports, and what the two histograms read out of them.** `W1029` appears twice in
`BAT-0002`'s `warnings[]` and once in `BAT-0003`'s: the histogram counts **files**, so it is 2 and
not 3. That duplicate is the point of the row — an aggregate that counted occurrences would be
dominated by whichever workbook raised one warning most often. `F-NUM-locale` is reported
`rendered` in `BAT-0003` and is therefore **not** a failing construct: §1.8 rule 7's list is RUBRIC
§8's `approximated | unsupported | skipped` set, which is what "the engine said it did not render
this" means.

## `expected.battery.json` — the whole document, not a fragment

Every other expectation in this tree is a *fragment*: it carries a `fixtureId` and an `exercises`
cell and states the subset of a document a fixture can fix from the FS alone. This one is the
**whole aggregate**, byte for byte, and carries neither field — deliberately, and for the reason the
row exists. §1.8 rule 7 defines the aggregate completely from the prepared documents, so there is no
unconstrained field to leave out; and a `fixtureId` key inside it would make the expectation unequal
to any aggregate a real run could produce, which is precisely what this row is here to compare. The
row's identity lives in this README and in FS-13 §Fixtures, where the other rows' identity is
cross-checked anyway.

Two runs of `harness battery --aggregate` over this tree write these bytes and write them twice —
LF, no BOM, one trailing newline, invariant numbers, ordinal ties. The suite asserts both halves.

## What this row does NOT assert

The **walk**, the **sniff**, the **sample** and the **screen** are `--plan`'s and are asserted over
temporary directories built from committed bytes, not here: a fixture of a population would be the
committed third-party workbook §1.8 exists to avoid. The **export** is the runner's and is asserted
against the fake rig. The **leak guard** is asserted arm by arm over composed text. What is here is
the composition, which is the one half of §1.8 that is a pure function of documents.

## Provenance

Written from FS-13 §1.8, §3.1 and docs/RUBRIC.md §6 and §5, never captured from a run — the rule
this tree's README §3 states for every fragment in it, and the stronger one §6 states for the worked
example: the numbers are the rules', and their source is the document. The generator that laid the
five ledger rows and the three score documents out is recorded in the change that added the row
(RE-1277); re-deriving any value here means reading §1.8 rule 7 and the three `score.json` documents
beside it, which is what the suite does.
