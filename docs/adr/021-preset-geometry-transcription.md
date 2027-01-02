# ADR-021 — Transcribing ECMA-376's preset shape definitions into `spec/drawing/preset-geometries.json`

- **Status:** accepted
- **Date:** 2026-12-03
- **Deciding human:** Dimitrie Vatra (operator, sole author of record), per `docs/DEVELOPMENT.md` §5
- **Tracker:** RE-1239, under RE-1162 phase 3
- **Supersedes / amends:** nothing. Extends the reasoning of **ADR-016** (a public-domain data
  dedication) and **ADR-017** (a derived table carrying its provenance) to a third kind of source.
- **Normative text it serves:** FS-19 §2.1, §2.2, §2.3
- **Widened:** 2026-12-31 (RE-1945), from the 121 presets first chosen to every definition the attachment has, under
  the same rule and out of the same bytes

## Context

FS-19 §2 draws a worksheet's autoshapes from their preset geometry. A preset is one of
`ST_ShapeType`'s 187 names (ECMA-376 Part 1, 5th edition, §20.1.10.56), and the *geometry* behind a
name — the adjust defaults, the derived guides, the text rectangle and the creation paths — is not
in the specification's prose at all. It is in an electronic attachment, and there is no other
source for it: a `prstGeom` element carries a name and nothing else, so a renderer either has the
definitions or reports `unsupported` for every autoshape on the page. The census
(the unpublished corpus-intake record shape-census) counts 1187 preset occurrences across 363 workbooks,
so "report `unsupported`" is not a tenable answer for this product.

The definitions are a large, mechanical body of data — 186 presets, one of them with 242 guides,
another with 70 path commands. Re-deriving them by eye is not possible and re-inventing them would be the
guess CONTRIBUTING.md's first hard rule forbids. So the question this record answers is not *whether* to
take them from the standard, but **on what footing**, and **how the result stays checkable against
its source**.

## The source, exactly

| | |
|---|---|
| Download page | `https://ecma-international.org/publications-and-standards/standards/ecma-376/` |
| Archive | `ECMA-376-1_5th_edition_december_2016.zip` |
| Archive URL | `https://ecma-international.org/wp-content/uploads/ECMA-376-1_5th_edition_december_2016.zip` |
| Archive SHA-256 | `9d0bcad9cf06054785b03762fcfadbf6bab7e54a5f9d69434e34b7fd464d4129` |
| Attachment inside it | `OfficeOpenXML-DrawingMLGeometries.zip` |
| Attachment SHA-256 | `a8517838a3a60492d267d1ff92e1ebd831adc04584de79a38a5532a68902abf6` |
| Entry transcribed | `presetShapeDefinitions.xml` |
| Entry SHA-256 | `2f7c868d857c1e3c4b5a6068759fe0e07d77ad58377a6618d1b02ba3507b6939` |
| Second entry transcribed, 2027-01-01 | `presetTextWarpDefinitions.xml`, SHA-256 `89640bd4aeedfa2c578d1d1acc50d569865ebdef315fd4b468087c25e36acada` |
| Specification PDF (for the prose cited in FS-19) | `Ecma Office Open XML Part 1 - Fundamentals And Markup Language Reference.pdf`, SHA-256 `7cccfd0ad0e2ef89316acece15e44a8a088d0603ce4bba4e7b0361b50d13a37d` |
| Retrieved | 2026-12-03 |

**The edition has two names and both are recorded.** The download page calls it *"5th edition,
December 2016"*; the PDF's own title page reads *"ECMA-376-1:2016 Office Open XML File Formats —
Fundamentals and Markup Language Reference, October 2016"*. They disagree by two months and neither
is wrong; a record that quoted one would look like a mistake to a reader holding the other.

**The attachment is informative, and FS-19 says so because it matters.** Annex H, quoted in full:

> This clause is informative. This Office Open XML specification includes an example definition for
> all predefined DrawingML shape geometries that are referenced by the following elements:
> `prstGeom@prst` (§20.1.9.18), `prstTxWarp@prst` (§20.1.9.19). The informative sample DrawingML
> markup defining these shape and text geometries resides in an accompanying file named
> `OfficeOpenXML-DrawingMLGeometries.zip`, which is distributed in electronic form only. End of
> informative text.

So the geometry is an *example*, not a normative requirement — and the annex's claim to cover "all
predefined DrawingML shape geometries" is one the attachment does not quite keep: it declares 187
children for 187 enumeration members, omits `upArrow`, and declares `upDownArrow` twice with
byte-identical content. The transcription has no `upArrow` therefore, and the engine draws the one Excel was measured to
draw, out of its own code (FS-19 §2.2).

## Decision

**1. The definitions are transcribed into `spec/drawing/preset-geometries.json`, mechanically, and
that file is the normative artefact.** FS-19 §2.1 names the path; `src/Rendlio.Layout` embeds it as
an `EmbeddedResource` so the render path performs no I/O (FS-00 §3 R3), exactly as
`spec/icons/cf-icons.json` is embedded.

The warps of a text, `ST_TextShapeType`'s, are transcribed by the same rule into `spec/drawing/text-warps.json`: forty definitions
with their adjusts, guides and paths, which FS-19 §7.7 lays letters on. Everything this record says of the one file holds of the
other.

**2. The derivation rule is stated in the file and is total.** For every `<presetShapeDefinition>`
child: `avLst` and `gdLst` as `{name, fmla}` in document order,
`rect`'s four guide expressions, and each `path`'s stated `w`/`h`/`fill`/`stroke`/`extrusionOk` with
its commands in document order. **An attribute the attachment omits is omitted**, and the reader
applies §20.1.9.15's own defaults. `ahLst` and `cxnLst` are dropped (FS-19 §2.1's reason). Presets
are in the attachment's own declaration order. Nothing is computed, reordered, rounded or defaulted
into the file, so **the file is a function of `sourceSha256` alone** — which is what makes item 4
mean something.

**3. The transcription was done by a throw-away script and the script is not committed.** What is
committed is the artefact plus the rule that produced it. A committed script would invite
"regenerate and see", which is the opposite of a pinned derived table; the rule in prose plus the
two digests is what lets anyone re-derive it and compare.

**4. The committed bytes are pinned by a digest.**
`PresetGeometryAssetTests.The_committed_asset_still_hashes_to_the_transcription_this_class_pins`
holds the file's SHA-256. Any edit to it is either a re-transcription — which moves that constant
and the file's own `provenance.sourceSha256` in one commit — or a hand edit, which this record
forbids. There is no third case. A whole-file digest is the right instrument *here* and would be the
wrong one for the hand-authored icon artwork, where an editor is expected to touch a path.

**5. No package is added and no `vendoredAssets` row is owed.** See the licence section below.

## Why this is admissible under FS-00 §5

FS-00 §5's allow-list is about **dependency licences** — MIT / Apache-2.0 / BSD / OFL, plus CC0-1.0
for public-domain dedications (ADR-016) and `Unicode-3.0` for UCD data (ADR-017). It governs code
and data this product *ships*. The question here is narrower and has a direct answer in Ecma's own
policy.

**Ecma's text copyright policy, version 3 (approved December 2025)**, at
`https://ecma-international.org/policies/by-ipr/ecma-text-copyright-policy/`
(PDF SHA-256 `2dcbec958059c8b512b6798ee1f0b8416c33d507a21f5bd9a20c19e68218776f`), states the default
notice that covers Ecma standards. Its permission grant, quoted:

> This document may be copied, published and distributed to others, and certain derivative works of
> it may be prepared, copied, published, and distributed, in whole or in part, provided that the
> above copyright notice and this Copyright License and Disclaimer are included on all such copies
> and derivative works. The only derivative works that are permissible under this Copyright License
> and Disclaimer are:
>
> (i) works which incorporate all or portion of this document for the purpose of providing
> commentary or explanation (such as an annotated version of the document),
> (ii) works which incorporate all or portion of this document for the purpose of incorporating
> features that provide accessibility,
> (iii) translations of this document into languages other than English and into different formats
> and
> **(iv) works by making use of this specification in standard conformant products by implementing
> (e.g. by copy and paste wholly or partly) the functionality therein.**
>
> However, the content of this document itself may not be modified in any way, including by removing
> the copyright notice or references to Ecma International, except as required to translate it into
> languages other than English or into a different format.

**Clause (iv) is the one this transcription rests on**, and it is unusually direct: copying —
expressly including copy-and-paste, wholly or partly — into a standard-conformant product that
implements the functionality is permitted. Rendlio Sheets is such a product: it reads
`a:prstGeom/@prst` and draws the geometry ECMA-376 defines for it. Clause (iii) covers the second
half of what happened here, since the JSON is the same content in a different format.

The 5th edition's own PDF carries **no** copyright-notice page — verified by extracting its full
text, which contains no "COPYRIGHT NOTICE" block. The policy's FAQ anticipates that:

> This copyright notice has been included into every new Ecma standard and Technical report since
> 2009. However, we have not retrospectively inserted this copyright notice in the older standards.
> But in practice the same principle also applies to them.

So there is no notice in the source to carry forward verbatim, and the obligation is met by naming
the source, its edition and its URL — which the file's `provenance` block, this record and FS-19's
head note all do. **This work includes material derived from ECMA-376 Part 1, 5th edition;
copyright © Ecma International.**

**Two other clauses are honoured rather than merely not breached.** "The content of this document
itself may not be modified" — the JSON changes the *format* and not one value; a transcription that
adjusted a guide formula would be a modification, which is why item 2's rule is total and item 4's
digest exists. And Ecma's non-endorsement footing is respected by not implying Ecma reviewed or
approved this engine.

## Why no `spec/dependency-policy.json` row

ADR-017's test, restated: the `vendoredAssets` machinery exists for **third-party components that
ship** — a font file, an ICC profile, a compiled library — where the licence gate has to know what
went into the package and under what terms. `preset-geometries.json` is a **derived table**: the
product of applying a stated rule to a source, carrying that source's identity and digest inside
itself, with no bytes of the original surviving. ADR-016's sRGB profile and ADR-018's metric
substitutes are components; ADR-017's Unicode-derived tables are derived tables and have no
`vendoredAssets` rows. This is the second kind.

The consequence is deliberate: the licence gate stays a statement about shipped components, and the
provenance of a derived table stays with the table, where a reader of the file finds it.

**If review rules otherwise** — that a 399 KB asset compiled into a shipped assembly is a component
regardless of how it was produced — the remedy is one row in `spec/dependency-policy.json` naming
`spec/drawing/preset-geometries.json`, its source and this record, and the argument above becomes
the row's justification rather than its replacement. Nothing else in this change moves.

## What reading the attachment established

Recorded here because four of these were open questions in FS-19 before this phase, and two are
defects in the source that a later reader will otherwise re-discover.

1. **27 of the attachment's 186 distinct definitions use a shading path fill** (`lighten`, `lightenLess`, `darken`,
   `darkenLess`), whose factors the standard does not give and FS-19 OPEN-5 measured. They are `bevel`, `can`, `cube`,
   `foldedCorner`, `smileyFace`, `curvedDownArrow`, `curvedLeftArrow`, `curvedRightArrow`,
   `curvedUpArrow`, `ribbon`, `ribbon2`, `ellipseRibbon`, `ellipseRibbon2`, `leftRightRibbon`,
   `horizontalScroll`, `verticalScroll`, `actionButtonBackPrevious`, `actionButtonBeginning`,
   `actionButtonDocument`, `actionButtonEnd`, `actionButtonForwardNext`, `actionButtonHelp`,
   `actionButtonHome`, `actionButtonInformation`, `actionButtonMovie`, `actionButtonReturn` and
   `actionButtonSound`.
2. **OPEN-21 is closed and one citation had moved.** `ST_ShapeType` is §20.1.10.56; §20.1.10.55 is
   `ST_ShapeID`. Full detail at the head of FS-19.
3. **The text rectangle a definition leaves out is not what §20.1.9.22 says it is**, *"the bounding box for the shape"*.
   Excel takes an empty one at the shape's corner (FS-19 OPEN-22, measured 2026-12-31).
4. **`upArrow` has no definition** — FS-19 OPEN-27, above.
5. **Four built-in guides the definitions use are absent from §20.1.10.76's table** — `wd12`,
   `wd32`, `hd10`, `hd12`. FS-19 OPEN-28.
6. **`extrusionOk`'s default is stated twice, differently.** §20.1.9.15's prose says *"a value of 0,
   or false is assumed"*; `CT_Path2D` declares `default="true"`. **The schema is right** (measured
   2026-12-31, 16.0 build 20625): Excel draws the line about a picture outside of a path that may be
   extruded and on the edge of one that may not (FS-03 §14.5), and it draws it outside of a path that
   states nothing, in a preset and in a freeform. The reader takes `true`.
7. **Three definitions have a guide with a value too many**: `circularArrow`, `leftCircularArrow` and
   `leftRightCircularArrow` write `+-` with four. They are transcribed as they stand, and the reader leaves the fourth
   out of account, as measured (FS-19 §2.3).

## Consequences

- **The engine draws every preset of the format**, 186 from one reviewable artefact and `upArrow` beside it, and a
  name that is no preset takes an already-specified honest-flag path rather than a silent approximation.
- **The table is checkable against the standard by anyone**, from the two digests and the derivation
  rule, without re-running anything this repository ships.
- **A hand edit to a derived table is a red test**, which is the property ADR-017 wanted from the
  Unicode tables and which the icons deliberately do not have.
- **The next edition is a bounded change**: replace the archive, re-apply the rule, move two digests,
  and read the diff. A defect the attachment fixes — `upArrow`, say — shows up as a new preset.
- **A licence-gate reading that disagrees costs one row**, and the disagreement is anticipated above.

## Clean room

The only external text read for this change was ECMA-376 Part 1, 5th edition, and Ecma's own
copyright policy. No competitor product was installed, consulted or decompiled, and no other
implementation's source or documentation was read — Aspose, GemBox, Syncfusion, IronPDF and every
other spreadsheet renderer included (CONTRIBUTING.md, `docs/DEVELOPMENT.md` §5). The geometry in
`spec/drawing/preset-geometries.json` is the standard's own markup in a different format. Nothing in it was inferred
from observing Excel; what was, stands in `PresetGeometryTable.cs` and in FS-19 with its measurement: `upArrow`, and
the text rectangle of `pie`.
