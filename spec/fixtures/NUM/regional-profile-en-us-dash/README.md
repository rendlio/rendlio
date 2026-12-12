# NUM/regional-profile-en-us-dash

**Exercises:** FS-02 §16.4 — the ten machine-composed built-in `numFmtId`s composed from a regional
profile, for the profile that records the machine RE-1154 was opened about.

**Registered under:** `F-NUM-builtin` (FS-02 — "built-in numFmtId 0–58 table incl. reserved
fallback"), because that is the table §16.4 composes instead of pinning.

**Expected outcome:** `expected.json`'s ten rows — the code the profile composes for each id, and
what that code prints for the row's value. Ids **15, 16 and 17** keep FS-02 §16's pin and are listed
under `pinned` for that reason.

## Intent

The compatibility report's §1 says it in one line:

> Dates read `9/11/26` where your Excel prints `9-11-26`.

That is not a defect in a date renderer. It is two machines: Excel composes built-in id 14 from the
authoring machine's short-date pattern, the operator's box states `M-d-yy`, and FS-02 §16 pins
`m/d/yyyy` because FS-00 §3 R4 leaves a deterministic renderer no machine to read. `en-US-dash` is
that box written down as a value, and row 14 of `expected.json` is the report's sentence as an
assertion: serial 46276 is 2026-09-11, and under this profile it prints **`9-11-26`**.

The other rows are there because one row would not separate "the profile reached id 14" from "the
profile reached anything". The currency ids show the symbol arriving where §16 pins `$` — which for
this profile *is* `$`, so they land back on §16's own strings and prove the composition is not
inventing one. The time ids show the hour width surviving and the AM/PM designator being dropped, as
the probe measured. Id 22 shows the two halves concatenated.

## No `input.xlsx`, and why

This fixture is a format code and a value, which is what an FS-02 `NUM/*` fixture asserts; it needs
no workbook. It could not honestly have one either: a committed `input.xlsx` needs a row in
`spec/excel-verdicts.json`, a verdict needs the FS-13 §2 rig, and that rig is not commissioned
(`docs/ops/oracle-rig.md` — "Status: not commissioned"). Minting a workbook and writing a verdict
nobody measured would be worse than owning the gap.

The half a workbook *would* prove — that the value the host resolved actually reaches FS-01 §6.3's
id → code resolution and the cell on the page — is proved end to end by
`RegionalProfileCommandTests`, against `STY/numfmt-builtin-ids`, which already carries a verdict.

## Excel verdict

**Not asked.** No Excel has been shown this profile. The composition *rules* are measured —
the unpublished oracle-probe record FS-01-open-4-10 §6, replayed cell for cell by
`RegionalCompositionTests` — but what a box configured this way prints is a reading nobody has
taken. FS-02 **OPEN-27** carries the remaining measurement question (ids 15–17's separator, and
whether ids 20–21's separator is `sTime` or a fixed colon).

The expected strings were derived by hand from FS-02 §16.4's table and §7/§10's rendering rules
before any code composed anything. A golden read back from a run would pin whatever the
implementation did, which is the one thing a fixture must not do.

## Provenance

`expected.json` is written here and read by `tests/Rendlio.Cli.Tests/RegionalProfileFixtureTests.cs`.
The profile itself is `spec/regional-profiles/en-US-dash.json`, which is **not** generated: only its
`shortDate` and `dateSeparator` were established by the compatibility report, and every other field
is the stock `en-US` value — see `spec/regional-profiles/README.md`.
