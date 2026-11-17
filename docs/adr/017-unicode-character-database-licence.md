# ADR-017 — The Unicode Character Database: `Unicode-3.0` on the allow-list, and what "vendored" means for a derived table

**Status:** accepted (`src/Rendlio.Text/`, `spec/fixtures/TXT/linebreak-uax14/`)
**Context:** FS-06 §12 (line-break opportunities, UAX #14, consumed by FS-03 §8.5), FS-06 §6.3
(`Bidi_Class` detection, whose table is derived the same way), FS-00 §5 (licence policy, vendored
assets), `docs/DEVELOPMENT.md` §5 ("… or with attribution-compliant vendoring — record it in an
ADR + SBOM"), CONTRIBUTING.md ("Dependency licences: MIT/Apache-2.0/BSD/OFL, plus CC0-1.0 … widening the
allow-list again requires the argument in one too"), ADR-016 (the worked precedent for widening the
list), ADR-011 (the worked precedent for a vendored file under a manifest). Tracker: RE-985.

## Decision

Three things, and the second is the load-bearing one.

1. **`Unicode-3.0` is added** to `spec/dependency-policy.json`'s `allowedLicences` and to FS-00 §5's
   allow-list.
2. **A property table derived from the UCD is source, not a vendored file**, and its record is the
   provenance block in the source file that carries it — the URL and SHA-256 of every UCD file the
   derivation read, and the derivation itself stated well enough to repeat. That is what
   `BidiClass` has done since RE-396 and what `LineBreakProperty` does now; this ADR is the first
   place the practice is written down as a rule rather than followed.
3. **A UCD file committed byte-for-byte is a vendored component** and is declared in
   `vendoredAssets` with a provenance manifest beside it, exactly as a font face is. One instance
   today: `spec/fixtures/TXT/linebreak-uax14/LineBreakTest.txt`, Unicode's conformance data for
   UAX #14, with `LineBreakTest.LICENSE.txt` beside it.

## Why anything from the UCD at all

FS-06 §12 has to answer "what is this code point's `Line_Break` class?" and §6.3 has to answer
"what is its `Bidi_Class`?", and there are exactly three places an answer could come from:

| Source | Why not |
|---|---|
| .NET | Neither property is exposed. `CharUnicodeInfo` answers General_Category, which is a different property and not an approximation: U+002D and U+2011 are both `Pd` and are `HY` and `GL`; a Hebrew letter and a Han ideograph are both `Lo` and are `R` and `L`. `StringInfo` implements UAX #29 and has no UAX #14 counterpart. |
| ICU | Would answer both, and is the machine's own build. Determinism is a product feature (FS-00 §3 R4) and `docs/DEVELOPMENT.md` §6 row 3 names ICU as host state; a row height that moves with the container's base image is exactly the failure that rule exists to prevent. |
| HarfBuzz | Exposes combining class, general category, mirroring and script. Not these. |

So the data is committed, at Unicode 15.1.0 — the version HarfBuzz 8.3.1's own tables carry, so that
§6.2's script itemization, §6.3's detection and §12's breaking answer about one Unicode rather than
three.

## The licence

UCD files for 15.1.0 are published under **UNICODE LICENSE V3** (SPDX `Unicode-3.0`), the full text
of which is committed at `spec/fixtures/TXT/linebreak-uax14/LineBreakTest.LICENSE.txt`. Its operative
paragraph grants, free of charge, the right "to deal in the Data Files or Software without
restriction, including without limitation the rights to use, copy, modify, merge, publish,
distribute, and/or sell copies", on the condition that the copyright and permission notice appear
with all copies (or in associated documentation).

### Why the allow-list moved, and how far

The list before this ADR was MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, OFL-1.1 and — since
ADR-016 — CC0-1.0. The question the list actually asks is FS-00 §5's: *does this licence attach a
condition Rendlio Sheets cannot meet, and does it reach the redistributor?* Measured against the
four already on it:

- **The condition is notice retention and nothing else.** That is strictly less than OFL-1.1 asks
  (which additionally reserves font names and forbids selling the font on its own) and is the same
  condition MIT and the two BSDs attach. `CC0-1.0` attaches none at all, so this sits between the
  two ends of the existing list rather than outside it.
- **It is not share-alike.** FS-00 §5's stated reason for banning `CC-BY-SA-*` alongside `LGPL-*` is
  reciprocity — a condition on *the redistributor's own work*. `Unicode-3.0` has none: nothing in it
  reaches a program that read a data file, and nothing constrains the terms under which Rendlio
  Sheets ships.
- **It is not a novel licence.** SPDX carries it as `Unicode-3.0` ("Unicode License v3"), not
  deprecated and flagged `isOsiApproved: true` — read from the SPDX license list itself
  (`spdx/license-list-data`, `json/licenses.json`) rather than assumed. Admitting it widens the list
  and narrows nothing about what Rendlio Sheets may ship — the same test ADR-016 applied to
  CC0-1.0.

**How far the widening goes: one licence id, not a family.** `Unicode-3.0` only, because it is the
only one this tree has a component under. The older `Unicode-DFS-2015`/`Unicode-DFS-2016` ids that
earlier UCD releases carried stay off the list — `Unicode-DFS-2016` is OSI-approved too and would
very likely pass the same test, but an allow-list entry with no component behind it is a widening
nobody argued for. `Unicode-TOU` is a different matter and would need a real argument: it is the
terms-of-use page rather than a redistribution licence. A future component claiming any of the three
brings its own ADR, exactly as DEP003 requires of every component claiming CC0-1.0.

## Why a derived table is not a "vendored file"

`docs/DEVELOPMENT.md` §5 says vendored third-party **files** count as dependencies, and
`spec/dependency-policy.json`'s `vendoredAssets` is the machine-readable half of that record. A
derived property table is a different object and needs a different record:

- **It is not a copy.** `LineBreakProperty`'s table is the result of laying `LineBreak.txt`'s listing
  over its own `@missing` default, applying UAX #14's rule LB1 with General_Category, merging equal
  neighbours, and writing the result as C# — a calculation whose output is 2,551 ranges where the
  input is 3,553 listing lines and four files. `licence-gate`'s sweep could not recognise it either:
  it keys on file extension (`.ttf`/`.otf`/`.ttc`/`.icc`), and a `.cs` is source by construction.
- **The record it needs is reproducibility, not a hash of itself.** What a reviewer has to be able
  to do is *re-derive* it, and for that the useful facts are which files were read, what their bytes
  hashed to, and what the derivation did. So each such file carries all three in its own remarks —
  `LineBreakProperty.SourceUrl`/`SourceSha256` and the three companions, plus the extraction
  paragraph — and a census test holds the table to per-class range and code-point totals so a
  mistyped digit moves a number a suite reads.
- **The notice still has to appear.** `Unicode-3.0`'s condition is that the copyright and permission
  notice appear with all copies *or in the associated documentation*. The vendored
  `LineBreakTest.LICENSE.txt` and this ADR are that documentation, and they cover the derived tables as
  well as the committed file — which is the second reason the licence text is committed even though
  only one file is a verbatim copy.

**Retroactive scope.** `src/Rendlio.Text/BidiClass.cs` is the other derived table in the tree and it
predates this ADR. It is not re-recorded here beyond this sentence: it already carries the
provenance block rule 2 requires, and this ADR is the rule that block was following before anyone
wrote it down.

## Why the conformance file is committed whole

`LineBreakTest.txt` is 1.5 MB and 10,274 cases, and a subset would be smaller. It is committed whole
because a conformance oracle someone picked rows out of cannot tell a reader whether the rows were
picked before or after the implementation failed them. It is the only executable oracle UAX #14 has,
so it is what makes FS-06 §12's "conformant" a measurement; its SHA-256 is pinned by the suite that
reads it, so a case cannot be quietly edited out.

## Consequences

- `spec/dependency-policy.json` gains `Unicode-3.0` in `allowedLicences` and one `vendoredAssets`
  entry, `UnicodeCharacterDatabase`; `licence-gate sbom-merge` therefore puts the component into the
  CycloneDX SBOM, which the generator cannot produce it from (no package graph can see it).
- Moving to a later Unicode version is a deliberate maintenance step: fetch the four files, check
  the digests, re-derive, and move the version constant, all four digests, the census numbers and
  the conformance file's pinned digest in one commit.
- Nothing about the engine's runtime changes. No file is read at run time and no network call is
  made — the tables are committed bytes and the lookups are binary searches over them
  (FS-00 §3 R4, RENDLIO001/002).
