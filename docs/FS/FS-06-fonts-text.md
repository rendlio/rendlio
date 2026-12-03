# FS-06 — Fonts and text

## Purpose

Defines how Rendlio resolves requested fonts to concrete font binaries, measures text, shapes Unicode runs into positioned glyphs for the IR, and reports every substitution honestly. It is the single authority for font metrics consumed by FS-03 (layout, MDW, row heights) and for the glyph/subsetting contract consumed by FS-07 (PDF/PNG emission). Implemented in `Rendlio.Text` (HarfBuzzSharp + SkiaSharp).

## Scope

| Area | M1 | M1S | M4 | M5 | OUT |
|---|---|---|---|---|---|
| Font resolution pipeline (fonts-dir, bundled, metric substitution, fallback, last resort) | In | | | | |
| System font lookup behind `--use-system-fonts` | In (default OFF) | | | | |
| Bundled OFL faces: Carlito, Caladea, Liberation Sans/Serif/Mono, Selawik, Gelasio | In | | | | |
| Shaping: LTR scripts, kerning, standard ligatures | In | | | | |
| Superscript/subscript, underline (all 4 kinds), strikethrough | In | | | | |
| Vertical text (rotation 255) | In | | | | |
| RTL/bidi rendering (UAX#9) | Detect only (W5005) | | In | | |
| CJK rendering with user-supplied fonts | Detect only (W5006) | | | Hardened | |
| Deterministic font fallback configuration | | | | In | |
| Liberation/Selawik/Gelasio bundling as metric substitutes | In (OPEN-1, resolved) | | | | |
| Family-class (serif/monospace/sans) fallback for an unmapped family | In | | | | |
| Synthetic bold/oblique generation (§14) | In | | | | |
| Font hinting / subpixel LCD rendering | | | | | Out |

## 1. Font resolution pipeline

A font request is the key produced by FS-01 §6 style resolution:

```csharp
public sealed record FontKey(string Family, bool Bold, bool Italic);

public enum FontSource { UserDir, System, Bundled, MetricSubstitute, ScriptFallback, LastResort }

public sealed record ResolvedFont(
    int IrFontId,               // dense, 0-based, assigned in first-use order -> IR fonts[].id (FS-08 §3)
    FontKey Requested,
    string UsedFamily, bool UsedBold, bool UsedItalic,
    FontSource Source,
    string? SubstitutionReason, // null | "metric-substitute" | "fallback" | "missing-default"
    byte[] FontBytes,
    string SourceSha256,        // lowercase hex SHA-256 of the font file bytes -> IR fonts[].sourceSha256
    SyntheticStyle Synthetic);  // what §14 synthesises over this face — set by the style matching below, None elsewhere
```

Resolution is memoised per conversion in `Dictionary<FontKey, ResolvedFont>`. Resolution order — first hit wins:

1. **User fonts directory.** All `.ttf`/`.otf`/`.ttc` files under `--fonts-dir` (CLI) or `RENDLIO_FONTS_DIR` (env; CLI flag wins), scanned once, non-recursive, ordinal-case-insensitive filename sort for deterministic scan order. Unreadable/unparseable files emit W5007 and are skipped.
2. **System fonts**, only if `--use-system-fonts` is passed. Default OFF because determinism is a product promise: the same input plus the same options must produce byte-identical output on every machine, and system font sets differ by OS, OS version and user installs. Machine state must never leak into output unless the user explicitly opts in.
3. **Bundled fonts** (§2).
4. **Metric-substitution table** (§3). Reason = `metric-substitute` (or `missing-default` for the Aptos rows).
5. **Per-script fallback chain** (§6 step 5). Reason = `fallback`.
6. **Last resort**: bundled Carlito Regular. Reason = `fallback`. Characters with no glyph even here render `.notdef` and emit W5004.

**Step 5b — family-class fallback.** Between 5 and 6, and numbered `5b` rather than renumbering the six because every citation of "step 6" in this tree means the last resort. A family with no §3 row that no source carries is sorted into one of three classes — **serif**, **monospace**, **sans** — and resolved to the bundled family of that class:

| Class | Resolved to | Why that face |
|---|---|---|
| serif | Liberation Serif | §2's Times-metric serif |
| monospace | Liberation Mono | §2's Courier-metric fixed-pitch face |
| sans | Carlito | §2's Calibri-metric sans, which is also step 6's last resort and the Normal style of most workbooks |

It is a **fallback and reports as one**: reason `fallback`, W5003 (warn), and the requested family appends to `fonts.missing[]`, exactly as step 6 does — the requested family really is absent and `--fonts-dir` really is the user's remedy. What it changes is the *kind* of face the user gets, not the honesty of the report. The requested style is honoured within the class's family by §1's style rule, so a bold request for an unmapped serif family gets Liberation Serif Bold; before 5b existed the same request got Carlito Regular. That rule is the whole of it, §14 included: a class target lacking the requested face would be a reported downgrade with the missing attribute synthesised over it, against the target's name. None of the three lacks one — Carlito, Liberation Serif and Liberation Mono each ship all four faces (§2) — so no 5b resolution synthesises anything with this bundled set, which is a fact about §2 and not a second rule here.

The class is decided by the first of these that answers:

1. **The requested face's own `OS/2`**, when a source *this conversion consulted* offered a face carrying the requested family and §1's fsType gate refused it — the one way a family can be present and still reach 5b. Read in this order: `panose` `bProportion` = 9 under `bFamilyType` = 2 (Latin Text) ⇒ monospace, since `sFamilyClass` cannot express fixed pitch at all; then `sFamilyClass` high byte 1–5 or 7 ⇒ serif and 8 ⇒ sans; then `panose` `bSerifStyle` 2–10 ⇒ serif and 11–15 ⇒ sans, again under Latin Text. Values that classify nothing — Ornamentals, Scripts, Symbolic, the reserved ones and "no classification" — say nothing and fall through. Nothing here reads a source the options declined: a platform font set consulted to classify a name the conversion may not *use* would put machine state back into the output that FS-06 §1 step 2's default-off exists to keep out (FS-00 §3 R4).
2. **The name table below**, compared the way §3's table is — case-insensitive, exact string, no prefix matching.
3. **Sans**, for a family in neither.

| Class | Families |
|---|---|
| serif | Garamond, Book Antiqua, Bookman Old Style, Century Schoolbook, Constantia, Palatino Linotype, Rockwell, Cambria Math |
| monospace | Courier, Consolas, Lucida Console, Lucida Sans Typewriter, Cascadia Code, Cascadia Mono |

The table is a **published list, not a heuristic**, for the reason §3 gives for its own: a family this table sorts one way and Excel sorts the other is an edit to this table, not a pattern to widen in code. Tw Cen MT is deliberately absent — Twentieth Century is a geometric sans, so it takes the default and lands on Carlito, which is the right face for it.

**Sandbox mode.** Under `RENDLIO_SANDBOX=1` steps 1 and 2 are skipped entirely — resolution starts at step 3, bundled fonts only (FS-12 §16 items 1–2, §12.4). Whichever code assembles the sources for step 1 reads `SandboxPolicy.AllowsUserFontDirectories` and `SandboxPolicy.AllowsSystemFonts` rather than inferring it from the options: `RENDLIO_FONTS_DIR` arrives from the environment, so an option-level check alone would leave a route to a non-bundled font open. The flags that ask for either source are also refused up front (W8112, exit 3).

**Family matching (steps 1–3):** compare the requested family against OpenType `name` IDs 16 then 1 (typographic family, then family), Unicode case-fold, trimmed. **Style matching:** exact (Bold, Italic) match on `OS/2.fsSelection`/`head.macStyle`; if the family matches but the exact style face is absent, pick by preference order Regular → Bold → Italic → BoldItalic (first available), emit W5009 (info), reason stays `null` (family honoured), **and synthesise the attribute the chosen face does not carry** — §14. The occurrence is `F-TXT-synthetic-style` `approximated` with a detail naming what was synthesised; metrics stay the chosen face's, which is what §14 says and why the pick above is unaffected by it.

**Synthesis belongs to this decision and to no other, and `ResolvedFont.Synthetic` is therefore carried out of it rather than recomputed.** The steps that ask a family for the *requested* style reach the paragraph above and are the whole of §14's trigger: steps 1–3, step 4's substitute family, step 5's covering family and step 5b's class family, each reporting its W5009 against the family it chose. **Step 6 does not**, because §1 defines it as `Carlito Regular` and it asks for exactly that key — an exact match, no W5009, and nothing synthesised. A bold request that reaches step 6 is drawn upright, and the deviation it carries is the one step 6 already reports: the family was not found at all, so `fallback`, W5003, and a `fonts.missing[]` row. Recomputing the flags downstream from `Requested` against `UsedBold`/`UsedItalic` would say otherwise — that pair is `true` on step 6's path too — and would embolden a page no report entry mentions, which is the silent approximation FS-00 §10 forbids. Since 5b answers everything the scanned steps decline, a workbook reaches step 6 only through §6.4's chain — a range no bundled face covers — and whether *that* tail should honour the requested style inside Carlito, whose four faces §2 bundles, is a change to step 6's sentence above and is out of scope here; §14.3 records it and names the item.

**The W5009 and the `F-TXT-synthetic-style` occurrence belong to the step that *uses* the face, not to the one that matched it.** §6.4's chain asks each bundled family for the requested style and only then asks whether that family covers the range, so a family it walks past drew nothing: a W5009 naming a face the page does not carry, and an `approximated` entry for ink nobody applied, are both reports of a decision that was not taken (FS-00 §10). The style match therefore travels with the candidate and is reported where the resolution is created — which is also why a candidate the chain discards leaves the once-per-(family, style) cadence below untouched, and a later resolution that really does use that face still says so.

**Reporting contract:** every resolution whose `UsedFamily != Requested.Family` appends to compat-report `fonts.substitutions[{requested, used, reason}]` (reason exactly one of `metric-substitute`, `fallback`, `missing-default`) and emits the matching W5xxx once per (requested family, reason) pair per conversion. Fonts requested but resolved only by step 5/5b/6 also append the family to `fonts.missing[]`.

**fsType gate:** during steps 1–2, a font whose `OS/2.fsType` has bit 0x0002 set (restricted embedding) and no installable/editable bit is rejected for resolution, W5008 emitted, and resolution continues to the next step. Bundled fonts are OFL (installable embedding) and always eligible.

This front also exposes the `IrFontId` → `ResolvedFont` (bytes / `SKTypeface`) accessor FS-07 §11 names — `FontResolver.GetFace(int irFontId)` — so the PNG rasteriser can draw glyphs before layout exists. §11 item 7 records that handoff and points at FS-07 §11 for how the rasteriser reaches it without taking a project reference on this assembly.

## 2. Bundled fonts

| Family | Faces | Licence | Role |
|---|---|---|---|
| Carlito | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Calibri metric substitute; §1 step 5b's sans class; last-resort font |
| Caladea | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Cambria metric substitute |
| Liberation Sans | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Arial/Helvetica metric substitute |
| Liberation Serif | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Times New Roman metric substitute; §1 step 5b's serif class |
| Liberation Mono | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Courier New metric substitute; §1 step 5b's monospace class |
| Selawik | Regular, Bold | SIL OFL 1.1 | Segoe UI metric substitute |
| Gelasio | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Georgia metric substitute |

**Twenty-six faces across seven families**, 8,154,087 bytes of font and licence text (`docs/adr/018-bundled-metric-substitutes.md`). Carlito and Caladea are ADR-011's; the other five are ADR-018's, which resolved OPEN-1 by bundling.

**Selawik ships no italic.** Upstream publishes an upright weight family, and the two faces taken here are its Regular and Bold. It is the one bundled family that does not cover all four styles, which makes §1's style-preference order — and its W5009 — reachable from §3's table for the first time: an italic Segoe UI request takes Selawik Regular, and the report says so.

Licence handling: the full OFL 1.1 texts (one per family, with copyright headers) ship inside every distribution — NuGet package `licenses/` content, Docker image `/opt/rendlio/licenses/`, CLI archive `licenses/`. (The image path is the publish directory's, not `/usr/share/`: `Dockerfile.sheets` is a verbatim lift of the worker image's `/opt/rendlio/`, so every text sits beside the binary exactly as it does in an archive.) They are **not** embedded in produced PDFs: the OFL does not require notices in documents that embed the fonts, and Rendlio does not rename the fonts, so Reserved Font Name rules are not triggered. Subsetting and embedding in PDFs is explicitly permitted by OFL §1.

## 3. Metric-substitution table (M1, normative)

| Requested family | Used | Reason | Warning | Compat status of affected text |
|---|---|---|---|---|
| Calibri | Carlito (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Cambria | Caladea (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Aptos | Carlito | missing-default | W5001 (warn) | `approximated` |
| Aptos Narrow | Carlito | missing-default | W5001 (warn) | `approximated` |
| Arial, Helvetica | Liberation Sans (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Arial Black | Liberation Sans (at the nearest weight) | missing-default | W5001 (warn) | `approximated` |
| Times New Roman | Liberation Serif (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Courier New | Liberation Mono (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Segoe UI | Selawik (matching style) | metric-substitute | W5002 (info) | `rendered` |
| Segoe UI Semibold | Selawik (at the nearest weight) | missing-default | W5001 (warn) | `approximated` |
| Georgia | Gelasio (matching style) | metric-substitute | W5002 (info) | `rendered` |

**Four rows have no metric-compatible open substitute** — Aptos, Aptos Narrow, Arial Black and Segoe UI Semibold — and W5001's message must state for each of them what the reader will actually see.

**What W5001 says about column widths changed on 2026-11-28, and the wording is the way it is because this module cannot know the answer.** FS-03 OPEN-1's sweep measured Excel's own Maximum Digit Width for Aptos and Aptos Narrow (and for seven other families) at 8–14 pt, so a workbook whose **Normal** style is Aptos now gets Excel's column grid from FS-03 §2.1's table even though Carlito draws the glyphs — at the seven whole-point sizes that table lists and a non-italic slope the widths do not drift, and the old message said they might. Arial Black and Segoe UI Semibold are *not* in that table and theirs still do — as do Aptos's own at a half-point size, at a size outside 8–14 pt, or in italic, where §2.1 step 3 measures the substitute's own advances instead. W5001 is raised here, by the resolver, which sees a family and not a sheet: it does not know whether this family is the Normal style, and FS-00's layering puts FS-03's table above it rather than beside it, so a per-row answer is not available to it at all. The message therefore states the general fact — widths follow Excel's metrics *where they have been measured* — which is true for all four rows, and FS-03 §2.1's table is where "measured" is defined. Glyph shapes differ in every one of the four cases, and that is now the part the message leads with, because it is the part that is unconditionally true. The other **seven** rows do have a metric-compatible open substitute: two are ADR-011's Calibri and Cambria rows, and the five below them are **OPEN-1's** — **OPEN-1 is resolved** and §2 bundles the metric clones, so the Arial and Times rows, stop-gaps pointing at Carlito and Caladea until ADR-018, now point at faces that carry the requested family's own advance widths and report `metric-substitute` and the softer W5002 rather than `fallback` and W5003, and Courier New, Segoe UI and Georgia arrive beside them.

**"(matching style)"** is §1's style rule applied to the substitute exactly as to any other request; it is written on the rows where it is the whole story. **"(at the nearest weight)"** is the two rows whose requested family is a heavier *named weight* of a family this table already maps: Arial Black is weight 900 and Segoe UI Semibold is 600, their substitute families offer 400 and 700, and 700 is the nearer for both — so those two rows take the bold face whatever weight the request carried, and the italic half of the request is unaffected. A *width* variant is not a weight variant and takes nothing from this, which is why Aptos Narrow's row does not carry it.

**Nearest weight is why those two rows are `missing-default` and not `metric-substitute`, and the distinction is the whole point of the Reason column.** Liberation Sans is a metric clone of **Arial**, and Selawik of **Segoe UI**; neither upstream publishes a clone of the heavier named weight, and a named weight carries its own advance widths. So Arial Black at Liberation Sans Bold, and Segoe UI Semibold at Selawik Bold, are the nearest faces available and not metrically compatible ones — the same position Aptos is in, two rows up, and W5002's "substituted by metric-compatible" would state at `info` the one thing that is not true of them. The face those rows take is unchanged; what changes is that the report says, at `warn`, that no metric-compatible substitute was found — and, since FS-03 §2.1's table holds no row for either family, their widths and breaks drift with the shapes. A row whose substitute gains a real clone of the named weight moves back to `metric-substitute` by editing this table and nothing else.

Family comparison for this table is case-insensitive, exact string (no prefix matching) — "Calibri Light" is not Calibri and "Times" is not "Times New Roman". A family with no row here is **§1 step 5b's**, sorted by class and answered with a bundled face of the right kind, as a reported fallback rather than as a substitution.

### 3.1 What a substitution costs, and which grade says so (normative)

**The rule.** A substitution is graded by what it changes about the page, not by the fact that it
happened, and the **Reason** column is the discriminator — for both ids that record one, §1's
`F-TXT-resolution` and this section's `F-TXT-metric-subst`:

- `metric-substitute` — the substitute states the same advance for the same character at the same
  size as the requested family, so the MDW §4 measures, every column width FS-03 §2 derives from
  it, every opportunity §12 offers, every line FS-03 §8.5 wraps and every page FS-03 §8 assembles
  are the ones the requested family would have produced. Only the outlines differ. **`rendered`**,
  with a `detail` naming the rule that fired.
- `missing-default` and `fallback` — the substitute states different advances, so that geometry
  moves. **`approximated`**, with the `detail` FS-09 §3 requires of a deviation.

**The grade is over the family, and the `detail` that carries it says so.** Both bullets compare the
substitute *family*'s advances with the requested *family*'s; neither says anything about the style
face, because §1's style-preference order is a separate rule with an id of its own. A
`metric-substitute` row whose substitute ships no face at the requested style is served by another
face of that family — §2 gives Selawik an upright weight pair and no italic, so an *italic* Segoe UI
request is exactly that — and the advances that reach the page are then not the request's. That
deviation is `F-TXT-synthetic-style`'s `approximated` occurrence, on both ids' `rendered` paths and
on §1's honoured one alike. So the `detail` of a `rendered` entry graded here states the family claim
and names that id for the rest: FS-09 §6 makes `detail` the rule that fired, and a sentence claiming
the page is the requested one outright would be false of every downgraded occurrence it covers and
would contradict the entry standing beside it in the same report.

It is a rule over the reason and not a list of faces, and **that has already been tested once**: this
subsection was written against a six-row table when OPEN-1 was still open, and ADR-018 then resolved
OPEN-1, bundled five metric clones and moved Arial, Helvetica, Times New Roman, Courier New, Segoe
UI and Georgia onto `metric-substitute`. Their grade followed by this rule alone, with no sentence
here changed, and two rows the same ADR *declined* to move — Arial Black and Segoe UI Semibold, at
the nearest weight rather than at a clone — stayed `approximated` by the same rule. A row added at
any reason arrives already graded, and a row whose substitute gains a real clone of a named weight
moves by editing §3's table and nothing else, which is what §3 says two paragraphs above.

The rule reaches §3's table and nothing else. Steps **5, 5b and 6** — the per-script fallback, the
family-class fallback and the last resort — all keep `F-TXT-resolution` `approximated`, because each
substitutes a family whose metrics are unrelated to the request by construction: 5b sorts by class,
which is a statement about shape and not about advances. For a family with no row in §3 that
occurrence is the **only** fidelity claim the report carries.

**Why the split falls there.** FS-09 §3 grades `rendered` as "faithful per the FS rule for this
feature", so the measure is the rule — and read alone that would make all eleven rows `rendered`,
since a resolution that took the table did exactly what the table says. What stops it is that four
of the eleven rows *say of themselves* that they cost something: §3 requires W5001's message to state
**for each of them** "what the reader will actually see", and what it states is that glyph shapes
"differ from Excel" and line breaks "may drift". A rule whose own warning text admits a cost is not
one a conversion can be faithful to *and* faithful overall, and the `approximated` occurrence is
where that admission is booked. What it books is not a matter of taste: drifting advances move line
breaks and therefore page breaks, and for a family FS-03 §2.1's calibration table does not hold they
move the column grid with them — which is the geometry every module downstream of this one builds
on. The other seven rows admit no such cost, and §2 bundles the face each of them points at for
exactly that reason.

**§3 states this split itself, in its own words, and §3.1 only names the consequence.** Two
sentences above do the work: "**Four rows have no metric-compatible open substitute** … The other
**seven** do", and — of the two nearest-weight rows — "the distinction is **the whole point of the
Reason column**". So the `Reason` column is already the place §3 records whether a substitute carries
the requested family's advances; what §3.1 adds is which of FS-09 §3's four grades that fact earns.
Reading the split off the status column instead, row by row, would make §3's own sentence about the
Reason column false and would leave two normative statements of one thing.

**The counter-argument, and why it does not carry the grade.** The outlines are Carlito's and not
Calibri's, and a reader overlaying the two PDFs sees every glyph differ in detail. That is true, and
it is reported — three times, in the places a reader looks: `fonts.substitutions[]` carries the
requested/used pair in **both** modes and under no filter, W5002 states it in prose, and the IR's
`fonts[]` names the used family and the SHA-256 of the exact face the bytes came from. What it is not
is a deviation *this conversion* took, because there is no other outline this pipeline could have
drawn: §2 bundles what may be redistributed, and none of the eight families these seven rows answer
for may be — on any machine, under any option, at any milestone. Grading it `approximated` makes the
entry a constant, present in the default conversion of very nearly every real workbook and carrying
the same sentence every time, and `features[]` in convert mode is the list of what a reader must
look at. An entry that is always there is not a finding.

**This is an argument about fidelity, and it has to be.** FS-09 §4 refuses a module the right to
exempt its own code from the ladder, and since that ladder reads occurrences as well as warnings, a
grade chosen in order to reach a verdict evades that refusal rather than meets it. Nothing here
does: the argument above is about what the page and the geometry contain, and it would read the
same if the ladder consumed occurrences differently or not at all. The test of that is whether the
rule survives its own consequences, and it does — it leaves all four `missing-default` rows and
every fallback at `approximated` on the same page where softening them would buy far more, and it
leaves steps 5, 5b and 6 untouched. ADR-018 then supplied the sharper version of the same test
without meaning to: it moved five rows onto `metric-substitute` **and declined to move two**
sitting in the same commit, on the nearest-weight ground, and this rule graded all seven the way
that commit's own reasoning did. What a verdict does with the result is FS-09 §4's business and is
stated there; FS-06 states only which grade the construct earns.

**What the grade rests on, and what nothing here measures.** "Metric-compatible" is §2 and §3's own
standing claim about **seven** requested/used pairs — it is why each substitute was chosen and why
W5002 is `info` — and this subsection reads that claim rather than establishing it. It cannot
establish it: not one of the eight requested families is in this tree, and none may be, so no test
here can compare an advance against the face a workbook actually asked for. The claim is not
unevidenced — ADR-018 records that Liberation Sans and Liberation Serif each state `hhea` metrics
summing to 2355/2048, the sum OPEN-2's finding (b) read off Arial and Times New Roman themselves —
but that is a **vertical** agreement, and what this rule turns on is the **horizontal** one: the
`hmtx` advance per code point, which is what §4's MDW and every width below it are computed from.
For the other five pairs there is no in-tree reading at all. If the claim were falsified for a
character, a size or a style, the rule above moves those rows to the other side by its own terms
rather than needing a new one, exactly as ADR-018's two nearest-weight rows show it doing.
**OPEN-20** is the row that says so and carries the measurement, for all seven pairs.

## 4. MDW interaction (cross-reference FS-03)

FS-03 computes MDW (maximum digit width) from the **resolved** Normal-style font — i.e. from the `ResolvedFont` returned by §1 for the workbook's Normal cell style, not from the requested name. FS-06 exposes:

```csharp
// Max advance of U+0030..U+0039 in physical pixels at 96 dpi, ceiled to an integer.
public static int MeasureMaxDigitWidthPx(ResolvedFont font, double sizePt)
// pxAdvance(d) = hmtx.advance(gid(d)) / head.unitsPerEm * sizePt * 96.0 / 72.0
// return (int)Math.Ceiling(max over d in '0'..'9')
```

Read from the font's own `head`, `cmap`, `hhea`, `maxp` and `hmtx` tables in design units. No hinting, no device-space measurement, and no intermediate rounding: the ceiling is the only rounding in the formula, because a ±1 px MDW shifts every column width FS-03 §2 derives and can move a page break.

**`gid(d)`** is the chosen `cmap` subtable's mapping of the code point. Only Unicode subtables of format 4 (BMP segment mapping) or 12 (segmented coverage of the full repertoire) are read — platform 3 encoding 1 or 10, or platform 0, any encoding; platform 3 encoding 0 is a Symbol subtable over the U+F000 private-use block and platform 1 is a byte encoding, so neither is Unicode. Preference, highest first: format 12 over format 4, then platform 3 over platform 0, then the earlier encoding record. Stated rather than "the first usable one" because fonts routinely ship several subtables describing the same mapping, and a font whose subtables are reordered by a re-vendoring is the same font (FS-00 §3 R4).

A digit with **no entry** in the chosen subtable resolves to glyph 0 and the formula applies to it literally — `hmtx.advance(0)` is a defined advance — as does a font offering no eligible subtable at all. So every font that can be read has an MDW. Whether a font *covers* the text is §6.4's question, answered where the fallback chain and W5003/W5004 are; MDW does not duplicate it. `hmtx` is read through `hhea.numberOfHMetrics`: glyphs at or above that count take the last entry's advance (the trailing-advance run), so reading `hmtx` as a flat array returns a left side bearing for them.

A font whose tables cannot be read — an absent or truncated `head`/`cmap`/`hhea`/`maxp`/`hmtx`, a directory record outside the file, `unitsPerEm` 0, `numberOfHMetrics` 0 or above `numGlyphs` — is refused rather than measured; §1 step 1 is the boundary that turns that into W5007 and skips the file. All subsequent MDW pixel math and the ×0.75 px→pt conversion live in FS-03.

## 5. Font metrics and line height

```csharp
// All values are ratios of the em (design units / unitsPerEm); multiply by sizePt.
public sealed record FontMetrics(
    double Ascent, double Descent /*positive*/, double LineGap,
    double CapHeight, double XHeight,
    double UnderlinePos /*negative = below baseline*/, double UnderlineThickness,
    double StrikePos, double StrikeThickness);
```

Source precedence — **hhea wins**:

1. If `hhea.ascender > 0` and `hhea.descender < 0`: Ascent = ascender/upem, Descent = −descender/upem, LineGap = max(0, lineGap)/upem.
2. Otherwise fall back to `OS/2.usWinAscent`/`usWinDescent` with LineGap = 0.
3. UnderlinePos/Thickness from `post`; StrikePos/Thickness from `OS/2.yStrikeoutPosition`/`yStrikeoutSize`; CapHeight/XHeight from `OS/2` (`sCapHeight`/`sxHeight`, fall back to 0.7/0.5 em if zero).

`lineHeightPt(sizePt) = (Ascent + Descent + LineGap) × sizePt`.

**Default row height derivation (consumed by FS-03):** when `sheetFormatPr/@defaultRowHeight` is absent and `@customHeight` is not set, FS-03 derives it as:

```
lineHeightPx      = ceil(lineHeightPt(normalFontSizePt) * 96 / 72)
defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX      // ROW_PADDING_PX = 2 (provisional, OPEN-2)
defaultRowHeightPt = defaultRowHeightPx * 0.75
```

Acceptance anchor for OPEN-2: Calibri/Carlito 11pt must yield 20 px = 15 pt. **The rule above reaches that anchor exactly** — the bundled Carlito's own `hhea` (upem 2048, ascender 1950, descender −550, lineGap 0) gives `lineHeightPt(11) = 13.427734375` and `lineHeightPx = 18`, and `18 + 2 = 20 px = 15.0 pt`. It reaches it only because the padding is 2 rather than the 5 this section carried until RE-392: **see OPEN-13** for that reconciliation, which is also what makes this section agree with FS-03 §3.2 step 4's "1 px padding top + bottom". What remains provisional under OPEN-2 is whether the padding is a constant across sizes at all — 2 is fitted at this one anchor — so the constant is still not to be tuned to close any other gap. Baseline placement of text inside a cell is FS-03's responsibility; FS-06 only supplies `FontMetrics`.

**The anchor is reached by arithmetic, not by observation, and the rule above is known to be an approximation.** RE-479 ran OPEN-2's oracle sweep; the evidence is `spec/fixtures/TXT/default-row-height-excel-sweep/` and the readings are tabled in the probe record. Two results bear on this section. First, **the sweep could not see this section's pixel grid, and no workbook committed here can**: Excel stores the default row height as a whole number of **device** pixels at the authoring display's DPI, so the sweep box's 168 dpi stored 14.6 pt for Calibri 11, and only at 96 dpi does that model reduce to the whole number of 96-dpi pixels this section assumes. At 96 dpi it gives `N = 20` → 15.0 pt — this section's anchor, but as a **prediction of the derivation above**, not as an independent reading of Excel. The four committed workbooks that state `defaultRowHeight="15"` over a Calibri 11 Normal style are not evidence for it: three are our own generator's output and one is declared hand-authored by `spec/excel-verdicts.json`, and the only committed workbooks carrying Excel's own `docProps/app.xml` are this sweep's eight, every one of them authored at 168 dpi. **OPEN-2 (a) is therefore wholly unmeasured** — the padding is still fitted at this one anchor, and a 96-dpi re-take is the whole of what closing it costs. Second, and independently of any display: Excel gives **Arial and Times New Roman different row heights** although the two faces are identical in every field this derivation reads (both take rule 1; both sum to 2355 design units over a 2048 em). A rule of the form `lineHeightPx + ROW_PADDING_PX` is a function of the line height, so one line height must give one row height — therefore no value of the padding, constant or not, makes this derivation reproduce Excel across families. The derivation stays as written: it is only reached when a file omits `sheetFormatPr` entirely (FS-03 §3.1), Excel-written files never do, and it reproduces the anchor exactly. What it is *not* is exact, and OPEN-2 carries that.

`ROW_PADDING_PX` lives in FS-06 and only there. FS-03 consumes the derived `defaultRowHeightPt` and never re-derives it, so that when OPEN-2 moves the padding there is one place it moves.

## 6. Shaping pipeline

Input: one visual line segment (FS-03 has already applied wrapping and produced line breaks) consisting of styled runs from FS-02 rich text: `(text, FontKey, sizePt, rgba, vertAlign, underline, strike)`. Output: one or more IR `TextRun` ops plus underline/strike `FillRect` ops.

1. **Character filtering.** No Unicode normalisation (render text as stored). Strip C0 controls except U+0009; U+0009 in cell text is replaced by a single U+0020 (provisional, OPEN-6).
2. **Script itemization.** Split each styled run into maximal subruns of uniform Unicode Script property. Common/Inherited characters take the script of the preceding strong character; if none, the following strong character; if none, Latin.
3. **Bidi.**
   - **M1:** no reordering. If any character in the cell has Bidi_Class R or AL, emit W5005 once per cell and record feature `F-TXT-rtl` with status `unsupported` at that location; render in logical order, `dir = ltr`.
   - **M4:** full UAX#9 — compute embedding levels with base direction = RTL when `sheetView/@rightToLeft="1"` or the cell's `alignment/@readingOrder=2`, else LTR; reorder subruns by level; set `TextRun.dir = rtl` for odd-level runs. **RTL alignment flip rule:** under `rightToLeft="1"`, horizontal alignment `general` maps text cells to right-aligned and numeric cells to left-aligned, and explicit left/right alignments are mirrored; `indent` applies from the mirrored edge.
4. **Font itemization (after script itemization).** For each script subrun, walk clusters; a maximal contiguous cluster range not covered by the resolved font's `cmap` is re-resolved through §1 steps 3→6 restricted to fonts covering that range — the bundled families in §2's order, ending at the last resort. **ADR-018 widened what that chain can answer, and the widening is visible in output.** Until it landed the chain was Carlito → Caladea → last resort, neither of which draws Hebrew or Arabic, so a right-to-left cell rendered `.notdef` and raised W5004. Liberation Sans covers both, so those cells now draw real glyphs — in logical order with `dir = ltr`, which is what step 3's M1 rule says to do with them, and with W5005 and `F-TXT-rtl` `unsupported` unchanged beside them. The hop itself reports as any other does: a `fallback` substitution row naming Carlito → Liberation Sans and one W5003, and **not** a `fonts.missing[]` entry, because Carlito was resolved by step 3. Each distinct font produces a separate shaping run and, if the family differs from the request, a `fallback` substitution record + W5003. A family reached this way is appended to `fonts.missing[]` **only when this conversion resolved it only by step 5/6** — §1's reporting contract, whose word *only* is load-bearing. A hop re-resolves an uncovered **range**, not the request: a family steps 1–4 already answered is in `fonts[]`, in use and embedded, so naming it missing would tell the user to install a font that is present and would put one family on both lists of one report. The substitutions row and the W5003 beside it are a different question and still fire, because §1 hangs those on `UsedFamily != Requested.Family` and for that range the family really did change.
   **A family the chain walks past reports nothing at all.** Each candidate is asked for the requested style before it is asked about coverage, and the style it was asked for may not be one it ships — Selawik has no italic (§2) — so the style match travels with the candidate and the resolution that is finally *created* raises the W5009 and the `F-TXT-synthetic-style` occurrence (§1, §14). A range that ends on Selawik is drawn sheared and says so; a range Selawik does not cover is drawn by whatever does, and the report does not name a face the page never carried.
   **The clusters are shaped clusters, not characters.** The subrun is shaped once with the resolved font (step 5) and a cluster that comes back carrying `.notdef` is the uncovered one: a cluster, not a character, is what a font can or cannot draw. Carlito's `cmap` maps no U+0301 yet Carlito draws `e`+U+0301 as one composed glyph, so a character-level `cmap` walk would send the accent alone down the chain and put one family's letter under another family's accent. The `cmap` is the oracle on the *other* side of the question: "restricted to fonts covering that range" is a `cmap` query over the candidate faces, answered by the same subtable-preference rule §4 states for `gid(d)`. Ranges that end on the same face are then merged, because "each distinct font produces a separate shaping run" splits where the font changes and not where the question was asked.
5. **Shape** each (script, font, style) run with HarfBuzzSharp: direction LTR (M1) or per bidi level (M4); script and language from itemization; features `kern=1, liga=1, calt=1, dlig=0, hlig=0, smcp=0` — no optional/discretionary ligatures. This mirrors observed Excel behaviour but is recorded as a decision to verify: OPEN-3 builds a fixture with a diagnostic font whose kern/liga/dlig substitutions are visually distinct, renders it in Excel, and encodes the confirmed feature set here.
6. **Emit glyphs.** For each shaped run create IR `TextRun{fontId, sizePt, rgba, xPt, yBaselinePt, dir, unicode, glyphs[]}` where `unicode` is the run's original UTF-16 substring (for FS-07 ToUnicode), and each glyph is `{gid, advPt, dxPt, dyPt}` with `advPt = hb_advance/upem × sizePt` and offsets likewise. The cluster map (glyph→character range) is retained internally for §8 and for FS-07's gid→unicode mapping.
7. **Missing glyphs** after the full chain render gid 0 of the last-resort font; count per cell, one W5004 per cell with the count.

Rotated text (1–180 encoding) is not handled here: FS-03 computes the rotated baseline and emits the run using the coordinate mechanism defined in FS-08; FS-06's contract is to shape horizontally and hand back glyphs + metrics.

## 7. Superscript / subscript (`vertAlign` runs)

- Effective size = `2/3 × sizePt` (glyphs shaped at the reduced size).
- Baseline shift, IR y-down convention: superscript `yBaselinePt −= 0.33 × sizePt`; subscript `yBaselinePt += 0.25 × sizePt` (shifts computed from the **original** run size).
- All three factors are provisional: OPEN-4 fixture measures Excel's rendering at high zoom and fixes the constants. ("Three", because OPEN-4's row is "scale **and** baseline-shift factors" — the scale is as unmeasured as the two shifts.)
- Underline/strike geometry for such runs uses the reduced size's metrics at the shifted baseline.
- Nothing here substitutes a glyph. §6.5's feature set is closed and carries no `sups`/`subs`, and the two rules above are a scale and a shift, so a super/subscript run draws the glyph its text would draw on the baseline, at the reduced size. A designed superior figure is not reached for, and reaching for one would be a rule this section does not state.

## 8. Underline and strikethrough geometry

All decorations are emitted as `FillRect` ops **after** the corresponding `TextRun` (paint order: line over glyph descenders). Let `pos = |UnderlinePos| × sizePt`, `t = max(UnderlineThickness × sizePt, 0.5pt)`, baseline `yB`, run advance width `wRun` (including interior and trailing spaces — OPEN-6 verifies trailing-space behaviour).

| Kind | Rect(s), y-down | Span |
|---|---|---|
| single | y = yB + pos, height t | run width `wRun` |
| double | y₁ = yB + pos; y₂ = y₁ + 2t; each height t | run width |
| singleAccounting | y = yB + pos + t (provisional) | full cell content width (cell inner rect minus FS-03 text insets and indent) |
| doubleAccounting | accounting y as above, second line +2t | full cell content width |

Accounting variants' exact vertical position and edge gaps are OPEN-5 (fixture in Excel, measure at 400% zoom). Strikethrough: y = yB − StrikePos × sizePt, height = StrikeThickness × sizePt, span = run width. All decoration rects use the run's rgba.

**Only `t` has the floor.** The 0.5 pt minimum is stated inside `t` and the strikethrough's height is stated without one, so a small enough size gives a floored rule under a sub-half-point strike. That is the rule as written and it is not to be "fixed": one floor for both would be a claim about Excel's rendering this section does not make.

**The accounting span is an input to this front, not a derivation inside it.** "Full cell content width" is FS-03's notion in every term — its §2 cell rect, its §8.1 insets, its §8.4 indent unit — and §6's input is one visual line segment whose coordinates carry no cell. So the span arrives from the caller (`CellContentSpan(xPt, widthPt)`, stated in the *segment's* coordinates, since a wrapped and centred cell gives its segments different origins over one content box) and the four ordinary spans stay `wRun`. A span this front derived would be a second private definition of a cell's content box, and the two would part company the first time FS-03 §8.4's provisional indent unit moved.

**What the paint order means for the op list.** The IR paints ops in list order (FS-08 §3.1) and "the corresponding `TextRun`" is a run rather than a line, so the rules are interleaved per run — each run's `text` ops, then that run's rects, then the next run's. Appending every rect at the end of the segment would satisfy the sentence read loosely and paint an underlined run's rule over the glyphs of the runs after it. The order between a run's own underline rules and its strikethrough is underline-first, and nothing observable turns on it: both carry the one colour the last sentence above fixes, and alpha compositing of one colour over itself is commutative. It is fixed for determinism (FS-00 §3 R4).

**What is reported is what was drawn, and per kind.** A rect that would paint nothing is not emitted, and three inputs reach that state: an accounting kind whose supplied span is zero-width, a run whose glyphs all had zero advance, and a face stating `yStrikeoutSize` 0, which gives a zero-height strike at every size (`t` cannot reach zero — it has the floor above). So one run can ask for both decorations and draw only one of them, and the two feature entries are independent: `F-TXT-underline` and `F-TXT-strike` are recorded `rendered` once per cell that drew at least one rule of *that* kind, and a cell that drew none records neither. FS-09 §6 aggregates by (id, status) with locations, so an entry taken from what a run *asked for* would send a reader to a cell to see a rule that is not there. No warning either way: FS-00 §8 closes the W5xxx set and this section has no code for a decoration, a rule drawn per this table being faithful rendering. A caller that asks for an accounting kind while passing no content box gets no rule **and** no entry — the span is that caller's to compute (above), so the diagnostic for its absence is its own to make, at the moment it decides it has none (FS-00 §10).

Implemented in `Rendlio.Text` as `TextDecorator` over `ShapedLine`, with the table and its constants in `DecorationGeometry`; the two numbers OPEN-5 owns and the one OPEN-6 owns are named constants there and nowhere else. **What this section does not choose is the *unit* — see OPEN-15.**

## 9. Vertical text (rotation 255)

Upright glyphs stacked top-to-bottom. Algorithm: split the text into grapheme clusters; shape each cluster in isolation (no cross-cluster ligatures/kerning); vertical pitch = `lineHeightPt(sizePt)` per cluster; each cluster is horizontally centred on the stack axis using its shaped advance width; `yBaselinePt` of cluster *k* = stackTop + Ascent×sizePt + k×pitch. Emitted as one `TextRun` per cluster (or merged runs with per-glyph dx/dy — implementation's choice, IR output must be position-identical). Feature `F-TXT-vertical`, M1, status `rendered`.

## 10. CJK (M5)

No CJK font is bundled (Noto Sans CJK is ~35 MB per weight; bundling would triple package size). Behaviour by milestone:

- **M1–M4:** Han/Hiragana/Katakana/Hangul/Bopomofo script runs that no resolved font covers emit W5006 once per sheet and feature `F-TXT-cjk` status `unsupported`; glyphs render as `.notdef`.
- **Guidance (documented in user docs from M2):** place Noto Sans CJK (SC/TC/JP/KR as needed, OFL) in `--fonts-dir`; Rendlio then resolves it via §1 step 1 and renders normally.
- **M5:** hardened — deterministic per-script fallback chain configurable via `--fallback-font <script>=<family>` (FS-10), vertical CJK metrics honoured, CI corpus includes CJK workbooks.

## 11. Subsetting contract for PDF (consumed by FS-07)

1. Subset per `IrFontId`, over the union of gids used in the whole document; gid 0 always retained.

   **The union is accumulated by the §6 shaper**, as `TextShaper.Usage` — one per conversion, which is the shaper's own cadence. Every result `Shape`, `ShapeCell` and `ShapeVertical` return **for drawing** is recorded into it before it is handed back, with the §6.6 cluster maps §11.6 needs; **`Measure` records nothing**, because the text it shapes may never be painted (FS-03 §8.1's hash rule, §8.7's shrink-to-fit candidates) and this union is over the gids the document *draws*. The host that owns the shaper — FS-00 §4's `Rendlio.Engine` — reads it once LAYOUT has returned and hands it to the subsetter of this section. **FS-03 §13's seam is unchanged**: `LayoutResult` stays `(DocumentIr, PageMaps)` and `ILayoutEngine.Layout` keeps its three parameters, because a union assembled by the layers that draw is complete only while every one of them remembers to add to it, and a layer that forgets emits a page whose glyphs are not in the subset — invisible at the seam, and visible to a reader as `.notdef` boxes. Recorded by the producer of the shaped output, the union is complete by construction. Settled as OPEN-18.
2. Retained TrueType tables: `glyf`, `loca`, `head`, `hhea`, `hmtx`, `maxp`, `cmap` (format 4, plus 12 if any retained mapping >U+FFFF), `name` (IDs 1,2,6 only), `post` (version 3.0), `OS/2`. CFF-flavoured fonts keep the analogous CFF/`hmtx` set. A retained `glyf` record keeps its contours, its components and its glyph ids and **drops its hinting program**: `fpgm`, `prep` and `cvt ` are not in the list above, so a program carried over would `CALL` function definitions and read control values the subset no longer defines, and the format states no answer for that — a lenient interpreter abandons hinting, a strict one faults on the glyph, and "whichever the viewer does" is not a deterministic rendering (FS-00 §3 R4). The unhinted outline is also the one both fronts are specified to draw: the Scope table above puts font hinting **Out** at every milestone, and FS-07 §11 draws every PNG text run from the face's own `glyf` outlines, unhinted, precisely so that raster geometry stays identical to the PDF outlines. Concretely: `instructionLength` becomes 0 on a simple glyph, `WE_HAVE_INSTRUCTIONS` is cleared and the trailing program dropped on a composite, and `maxp` is copied verbatim so its instruction limits remain a valid superset.
3. **No gid renumbering at M1**: unused `glyf` entries become empty; original gids survive so FS-07's ToUnicode and CIDSet math is trivial and deterministic. File-size cost accepted; revisited under ADR-001 criterion 4 at M4.
4. The retained `cmap` maps every retained gid's original code point(s), preserving text extraction even without ToUnicode.
5. Subset tag: `tag = concat over i in 0..5 of char('A' + SHA256(sourceSha256Bytes ∥ sortedGidListBigEndian)[i] mod 26)`, used as `TAG+Family` (e.g. `BCDEFG+Carlito`). Content-derived, never random. Both operands are pinned, so the formula has one answer on every machine: `sourceSha256Bytes` is the 32 raw digest bytes, not the UTF-8 of `ResolvedFont.SourceSha256`'s hex text; `sortedGidListBigEndian` is the retained gid set — the used gids plus the always-retained gid 0 of rule 1 — ascending, each gid two bytes big-endian. Neither reading has an external oracle to consult; they are fixed here because a tag derived two ways is two tags.
6. **Out of the union §11.1's shaper accumulated**, FS-06 hands FS-07, per font: subset bytes, the §11.5 subset tag, used-gid set, `gid → unicode string` map (from cluster maps; multi-char clusters map the whole cluster string to its lead glyph, ligature-safe), `gid → advance` map — the face's own advance for each retained gid, in font design units, carried with the face's `unitsPerEm` so that the units mean something on the far side — and, **out of the subset program rather than out of that union**, its `maxp.numGlyphs`. **The glyph count rides along for the same reason and one table further on (RE-690):** ISO 19005-2 §6.2.11.4.2 makes FS-07 §7 row 6's `CIDSet` identify every CID *present in the font program* rather than every one the document drew, and §11.3 keeps the face's original ids — a dropped glyph loses its outline, not its slot — so the far side needs the count and cannot derive it from the used-gid set. It is in `maxp`, so reading it there would be the second sfnt reader this item exists to avoid. The tag is part of the handoff because FS-07 consumes it and never derives it: `IPdfEmitter.EmbedFont(IrFont font, ReadOnlyMemory<byte> subsetBytes, string subsetTag, IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode, IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm, ushort glyphCount, SyntheticStyle synthetic)` (FS-07 §1) takes it as a parameter — the first argument is the FS-08 §3 `fonts[]` record the subset belongs to, whose `family` is the second half of §11.5's `TAG+Family`, so handing over the bytes without it would leave one tag to be computed twice from a formula neither front owns end to end. The lead-glyph rule is stated per cluster and the map is per document, which are not the same scope: where two clusters of one document reach one gid with different strings, OPEN-14 states the tiebreak.

   **§14's flags are in this list for the tag's reason too, and they are the one member not inside the bytes at all.** A subset describes the face that *was* used — its `OS/2` and `head` state that face's weight and slant faithfully — and FS-08 §3's `fonts[]` record does the same ("the resolved family actually used"), so an emitter comparing the two would find them agreeing and conclude that nothing was synthesised. What was *asked for* is `ResolvedFont.Requested`, a type of this front that FS-07 §1 may not name, so there is no reading on the far side that recovers it. The flags are per font rather than per run because §1 assigns one `IrFontId` per *way a face is drawn* — the used family, weight, slant and digest, **and §14's flags**, which is what keeps a bold request over a Regular-only face from sharing an id with the regular request that reached the same face (RE-1150). Every run of one id is therefore synthesised identically, and two runs that must be synthesised differently are never one id; the raster front takes the same flags on FS-07 §11's face lookup, off the same `ResolvedFont`, so the two back-ends cannot be told different things about one face.

   **The advance is in this list for the tag's own reason, and neither alternative is the cheaper route it looks like** (RE-765; it closes FS-07 OPEN-6). FS-07 §4 emits a run's glyphs as a `TJ` array whose adjustments encode `(nominalAdvance − adv_k) × 1000 / size`, and records a CIDFont `/W` array beside it. `adv_k` is the IR's own shaped advance (FS-08 §3.1), so `nominalAdvance` can only be the **font's** advance for that gid — the width a viewer applies by itself — because that is the only quantity a `TJ` adjustment corrects; read as `adv_k` every adjustment is identically zero and the rule is vacuous. The number is inside the bytes FS-07 already receives, since §11.2 retains `head`, `hhea` and `hmtx`. What FS-07 has no way to do is read them. An `InternalsVisibleTo` grant onto this front's sfnt reader would not give it one — FS-07 §1 puts `Rendlio.Render.Pdf` on `Rendlio.Ir` and `Rendlio.Report` alone and never on `Rendlio.Text`, and visibility is not a reference — and parsing `hmtx` on the far side would put a second sfnt reader in the tree, two implementations of one format free to disagree about a face both fronts have to agree on. So the advance travels with the bytes exactly as the tag does: FS-07 consumes it and never derives it.

   **The rule is that no font table is parsed twice by code free to disagree about it, and inside this front the tree does not meet it** (RE-691, correcting this clause a second time). It first read "exactly one sfnt reader exists in the tree — this front's", which had already stopped being true: FS-07 §11 (RE-937) has to decode a `glyf` record's contours outside this project, because the platform scalers spell one outline two ways and the raster path needs the record's own integers. It then read "two readers, and they do not overlap", and §13 (RE-1003) landed under it. What the tree carries is three reading sites, two of which decode contours. **This front's subset reader** parses the tables a *subset* is written from — the directory, `head`, `hhea`, `hmtx`, `maxp`, `cmap`, `name`, `post`, and the glyph records as opaque bytes. It is the **only** reader of `hhea`, `hmtx`, `cmap`, `name` and `post` — the set the handoff's members are drawn from — and it **shares** the directory, `head` and `maxp` with the shared outline reader below, which is stated here rather than glossed because the clause is about exactly this (RE-691; **OPEN-19** carries it). That overlap is not a second decoder: it is a table walk and two `uint16` reads — `head.unitsPerEm` to scale a design unit to a point, `head.indexToLocFormat` and `maxp.numGlyphs` to parse `loca` and bound it — and the shared reader cannot be handed any of the three, because what reaches it is a face's *bytes* and not a handoff record: FS-07 §11's raster path takes the face through `FontResolver.GetFace` and never through `EmbedFont`, so there is no seam between the two for a member to travel on. **`Rendlio.Ir.SfntGlyphOutlines`** decodes a `glyf` record's contours and lives in a leaf *both* emitters already reference (FS-00 §4 makes them siblings that must not reference each other), so that FS-07 §11's raster glyphs and FS-07 §7 row 5's PDF `.notdef` placeholder are **one record read twice** rather than two decodings that have to agree — the argument FS-07 §4 already made for `GlyphPlacement`, applied a second time. **§13's decoder** decodes those same contours again, for FS-03 §8.6 step 5's producer-side flattening, and sits *inside* the subset reader for the reason §13 gives. That second decode is the overlap this clause forbids, and it is recorded rather than written off: **OPEN-19** is the row, RE-1017 is the fold, and until it lands the two decoders are held to each other by a test rather than trusted.

   What none of that changes is the half of this clause the seam turns on, and that half is met: an emitter reads nothing out of `subsetBytes` that the handoff could carry. `hmtx`, `head.unitsPerEm` and `maxp.numGlyphs` travel as members precisely because a second implementation of those tables would be two answers about one face, and no emitter parses a font table at all — a `glyf` contour reaches both of them from one place. Two guards keep the rest measured rather than asserted. `ContourDecoderAgreementTests` outlines every glyph of all twenty-six vendored faces through both decoders and requires one path spelling and bit-identical endpoints, admitting only the last-bit rounding of the quadratic raise, which the two evaluate at different stages (OPEN-19 carries the numbers). And `Fs06SubsetContractTests.The_only_sfnt_readers_in_src_are_this_fronts_and_the_shared_outline_one` is the census, sweeping three ways — by file name, by the table-tag construction, and by the contour-walk vocabulary — because the file-name form is what let FS-07 §11's reader sit in the tree unseen, and a path allow-rule is what let §13's decoder do the same.

   **Design units, and `unitsPerEm` travels with them.** A `/W` array wants `advance × 1000 / unitsPerEm`, and that scaling is FS-07's to do rather than this front's. Design units are what the retained `hmtx` inside the subset holds, so the handoff and the embedded font program state one number instead of two — which is the agreement PDF requires between a `/W` array and the font file it describes, and is why the map is read out of the **subset** rather than out of the source face. (§11.2 copies `hmtx` verbatim and §11.3 keeps original glyph ids, so today the two are the same numbers; reading the subset is the reading that stays true if either rule ever moves.) Scaling here would also round-trip an exact integer through binary floating point for every face whose em is already 1000, where the design units *are* the `/W` values. The em is not recoverable on the far side either — it is one more table read, `head.unitsPerEm` — so it is handed over beside the advances.

   **The map is total over the retained gid set**, unlike the `gid → unicode` one, which is partial because only a cluster's lead glyph has a string. `hmtx` defines an advance for every glyph a face declares — past `hhea.numberOfHMetrics` the trailing-advance run repeats the last entry, as §4 already states for the MDW — so totality costs nothing, and it is what lets FS-07 write a `/W` entry for every glyph the document draws rather than leaving one of them to PDF's `/DW` default.
7. FS-07 §11 also needs the **face behind an `IrFontId`** — a second handoff, distinct from item 6's per-font subset one and with a different consumer: the PNG rasteriser builds an `SKTypeface` from the bytes and has no `EmbedFont` call to receive them through. This front's side of it is the accessor named in §1, `FontResolver.GetFace(int irFontId)` → `ResolvedFont`. What it is **not** is a project reference on this assembly — `Rendlio.Text` references `Rendlio.Model` and `Rendlio.Ooxml`, so one would hand the rasteriser a transitive path to the spreadsheet model against FS-00 §3 R1. How the rasteriser does reach it is **FS-07 §11's rule and is stated there, not restated here** (RE-661).

## 12. Line-break opportunities (UAX #14, consumed by FS-03 §8.5)

Where a line **may** be broken. This section classifies opportunities; it does not take them — FS-03 §8.5 does, because only it knows the column width, the indent and the shaped advance of a candidate prefix. FS-06's §6 input is "one visual line segment (FS-03 has already applied wrapping)", and this section is the service that lets FS-03 get there.

**The unit is UAX #14's, at Unicode 15.1.0** — the version §6.2's script itemization already answers about (HarfBuzz 8.3.1's own tables) and the version §6.3's `Bidi_Class` table is derived from, so the three are answering about one Unicode. `Line_Break` is a committed table in `Rendlio.Text`, derived from the UCD by the same procedure and reviewed as the same kind of data diff; the licence of the Unicode data it is derived from is ADR-017's subject.

1. **Classify.** Every code point gets its `Line_Break` class with rule LB1 already applied: `AI`, `SG` and `XX` become `AL`; `SA` becomes `CM` where General_Category is `Mn` or `Mc` and `AL` otherwise; `CJ` becomes `NS`. `CB` is the one of the six the annex resolves inside the rules (LB20) and is left alone. LB1's resolution is applied **at derivation time and not per call**, because the alternative reads a locale and this engine has none (FS-00 §3 R4).
2. **Fold.** LB9 and LB10: `X (CM | ZWJ)*` is one unit of class `X`, and a mark that could not attach is `AL`.
3. **Decide.** Rules LB2–LB31 in the annex's order, first match wins, with **one tailoring** (below).
4. **Report** the text as break units, in order: the string tiled by the pieces between consecutive opportunities, each a `(start, length)` into **the string the caller passed** — not into §6.1's filtered form, because §8.5 breaks the logical string and shapes each resulting line afterwards (its step 3). Each unit also carries whether the break at its end is a **hard** one (LB4/LB5: `BK`, `CR`, `LF`, `NL`); the end of the text is not reported that way, LB3's break there being a position rather than a character.

**Mandatory breaks are reported here even though FS-03 §8.5 step 1 splits on LF itself.** Not a duplication: LB4, LB5 and LB6 are in the annex's non-tailorable section and the soft opportunities around a hard break are computed from them, so a front that suppressed them would silently answer a different question at those positions. The two rules are also not the same set — U+000B, U+000C, U+0085, U+2028 and U+2029 are hard breaks to UAX #14 and are not U+000A — so a caller that has split on LF alone still meets them here. §8.5 step 1 stays as FS-03 writes it; the two agree on U+000A by construction.

**The one tailoring: numbers follow UAX #14 §8.2 Example 7, not the annex's default LB25.** Example 7 replaces LB25 with five regular-expression rules and tailors LB13 alongside them, and Unicode's own conformance data (`LineBreakTest.txt`, whose header says so) is generated under it. Two reasons, in this order. It is the only executable oracle UAX #14 has, so implementing anything else would make "conformant" a claim nothing in the tree could check. And it is the better rule for a spreadsheet: the annex itself calls the default LB25 an approximation of the number pattern, and this is the pattern — `$(12.35)`, `2,1234` and `2026-11-17` stay whole where the approximation would let a line break inside them. **No other tailoring is applied**, and the locale-dependent ones the annex describes (§8's Korean and Japanese modes) are not reachable: two boxes must break one cell in one place (FS-00 §3 R4).

**The dictionary languages, and the one deviation this section owns.** UAX #14 class `SA` covers the scripts whose line breaking the annex leaves to a dictionary — Thai, Lao, Khmer, Burmese and their neighbours — and LB1 resolves them here to `AL`/`CM`, which is the annex's own stated default for an implementation without one. This engine has no dictionary and will not acquire one by reading the host's (ICU is host state; FS-00 §3 R4), so a run of Thai offers **no interior opportunity**: such a cell breaks at its spaces and nowhere else, and a long enough run overflows under §8.5 step 2's single-unit rule rather than wrapping. That is a documented deviation from correct breaking for those scripts and it is not silent (FS-00 §10). The entry belongs at the point of use, since a report entry needs a location and this front is handed a string: **the consumer records `F-TXT-linebreak` as `approximated`** for a cell that needed a soft break and whose text carries an `SA`-derived character, with a `detail` naming the script. That consumer is FS-03 §8.5 step 2, which is the only one this section has, and its closing paragraph states the trigger in the fill's own terms; the occurrence is recorded there and nowhere else, so `F-TXT-linebreak` is an id this section owns and another module records. No warning code — FS-00 §8 closes the W5xxx set and this section adds none. What Excel does with the same cell is unmeasured and is OPEN-16.

**Determinism.** The answer is a function of the string and the committed tables alone: no network, no clock, no host locale, no ICU break iterator (FS-00 §3 R4, RENDLIO001/002).

Implemented in `Rendlio.Text` as `LineBreaker.Segment` over `LineBreakUnit`, with the `Line_Break` table and the three side tables LB15a/LB15b, LB30 and LB30b consult in `LineBreakProperty`. The deviation above needs a fourth table that no rule consults, because LB1 is applied at derivation time and `Line_Break` alone can no longer say which letters were `SA`: the pre-LB1 extent and the script each part of it belongs to are kept beside the others, and `LineBreaker.DictionaryScripts` is what the consumer asks for the `detail` — empty for text this engine breaks correctly, which is the ordinary case. `LineBreakProperty` also holds the five UCD source URLs and their SHA-256s, so a re-derivation can prove it read the same bytes.

## 13. Glyph outlines (consumed by FS-03 §8.6)

What a glyph's ink *is*, as a path. This section produces outlines; it does not place them — FS-03 §8.6 step 5 does, because only it knows the rotation, the cell rect and the anchoring. §8.6 step 5 is the whole reason the service exists: the IR carries no transform (FS-08 §3.2), so an angled run is flattened producer-side, and its own words are "FS-06 provides glyph outlines; layout transforms the outline points by the rotation matrix and emits `fillPath` ops".

The key is what a consumer of a shaped run already holds: the `ResolvedFont` behind an `IrTextOp.FontId` (§1's `FontResolver.GetFace`), a glyph id out of an `IrGlyph.Gid`, and the op's `SizePt`.

1. **The frame is FS-00 §6's**, not the font's. Points, glyph origin at `(0, 0)`, **+y down**. A `glyf` record's y grows upward, so the flip is applied here, once, rather than by each caller; a coordinate is `units × sizePt / unitsPerEm` in IEEE binary64 and nothing else — no rounding, no snap, no tolerance.
2. **The outline comes from the face's own `glyf` record, never from a platform scaler.** This is measured, not preferred. The two scalers behind `SKFont.GetGlyphPath` disagree about the same glyph: DirectWrite respells 150 of Carlito-Regular's 2754 outlines with a cubic where FreeType returns a quadratic — a different curve, which no rounding of the coordinates repairs — and FreeType's 26.6 fixed point is inexact for Caladea's 1000-unit em, which rasterised 12, 24, 32 and 59 glyphs of the four Caladea faces differently on win-x64 and linux-x64 (measured 2026-11-08; the same finding FS-07 §11 states from the raster side). A `glyf` record is integers, so a decode of it is a pure function of the face's bytes and the glyph id (FS-00 §3 R4).
3. **The vocabulary is FS-08 §3.1's four commands — `M`, `L`, `C`, `Z` — and quadratics are raised to cubics by the exact identity** `C1 = P0 + ⅔(P1 − P0)`, `C2 = P2 + ⅔(P1 − P2)`. An identity describes the same curve point for point, so it is not an approximation and no `ReportBuilder` entry is owed for it (FS-00 §3 R2). TrueType's implied on-curve point between two consecutive control points is their exact midpoint in design units, and a contour whose first point is off-curve begins at its last on-curve point or, having none, at the midpoint of its last and first. A component's transform and its offset are applied **in design units, before the scale**, which is where the format defines them.
4. **One spelling, always**: no line back to a contour's start before its `Z` — `Z` draws that edge, including where a record spells it as a last point repeating the first — and no `M` for a contour that draws nothing. Not tidiness: FS-07 §11 chooses its anti-aliaser by a path's point count against its bounds, so an extra point per contour changes pixels.
5. **The fill rule is TrueType's, non-zero winding**, and the consumer's `fillPath` op carries it. Stated here because the segments do not carry it and an even-odd fill would hollow out every counter that overlaps its outer contour.
6. **A glyph that draws nothing yields no segments** — a space, whose `glyf` entry the face leaves empty, an entry §11.3 emptied, or a contour of a single point, which has no edge. That is an answer and not an absence, so it is an empty list rather than a null. A glyph id **past** the face is neither: it is a wiring fault and is refused (FS-00 §10).
7. **CFF-flavoured faces are out of scope, and the disposition is stated rather than inferred.** An `OTTO` face keeps its outlines as Type 2 charstrings and carries no `glyf`; this service does not read charstrings and **answers that it cannot open the face**, which is the same answer §11's subset writer already gets for the same file. What a consumer with no outline to flatten records is that consumer's own — this section owns no warning code and adds none (FS-00 §15 rule 2). No face §2 bundles is CFF-flavoured and §1 admits one only through `--fonts-dir` or the opt-in system scan, so the case is stated rather than measured: OPEN-17, whose named remedy is a charstring reader, and which FS-07 OPEN-14 tracks from the raster side.

**This section records nothing and owns no feature id.** It is a measurement service like §4's MDW and §5's metrics, not a rendering capability: the capability a user sees is FS-03 §8.6's rotation, whose registry row and warning (`W3017`) are FS-03's. Adding a row here would be a second name for one feature and a second place for its coverage to be counted.

**The decode lives *inside* §11's reader, not beside it.** It is `SfntGlyphSource`'s, next to §11.3's component closure and §11.2's instruction strip, because §11.2 makes the unhinted outline the one *both* emitters draw — so the subset and the outline are the same geometry read twice out of one table, and a third reader of it within this front could disagree with the bytes the PDF embeds. §11.6's clause has two halves. No font table is re-parsed on FS-07's side of the seam, which this section does not widen. And no `glyf` record's contours are decoded twice anywhere, which this section **does** breach, because the shared decoder §11.6 names reads the very contours `SfntGlyphSource` reads: **OPEN-19** is the row for it. What used to be a second decode of the same records outside this front — `Rendlio.Render.Png`'s own reader, which FS-07 §11 and FS-00 §3 R1 forbid to reference this assembly at all — is one no longer: RE-691 folded it onto `Rendlio.Ir.SfntGlyphOutlines`, the shared decoder §11.6 describes, which the raster front now draws through as a sink. **OPEN-19** asks about the decode this section itself adds beside the shared one. It is not answered here, because the fold is pinned bytes (`MaxSnapPt`/`WorstSnapPt`) and is its own change.

Implemented in `Rendlio.Text` as `GlyphOutlineSource.TryOpen`/`Outline` over `SfntGlyphSource.AppendPoints`.

## 14. Synthetic bold and oblique (M1, normative)

When §1's style matching cannot give a request the face it asked for, the attribute the chosen face
does not carry is **synthesised** — the outlines of the face that was chosen are emboldened, sheared,
or both, by the two back-ends of FS-07. Excel does this (GDI emboldening for a missing bold, a shear
for a missing italic); until RE-1150 this engine did not, and a workbook asking for Arial Black bold
came out in Arial Black regular with nothing on the page to show for the request.

**What is synthesised is what was asked for and is missing, and nothing else.** Bold is synthesised
when the request is bold and the chosen face is not; oblique when the request is italic and the
chosen face is not. Both when both. The converse is never synthesised — see §14.3.

**Only §1's style matching reaches here, and the flags travel from there.** The trigger is a family
that matched with a face inside it that did not — steps 1–3, step 4's substitute family, step 5's
covering family and step 5b's class family, all of which ask a family for the requested style. (5b's
three targets each ship all four faces, so with §2's bundled set that step never has anything to
synthesise; it is named because it asks, not because it reaches.) **Step 6 asks for `Carlito
Regular` by name**, so it matches exactly, raises no W5009 and synthesises nothing: a styled range
that ends there — §6.4's chain, which is the only way a workbook reaches step 6 now that 5b answers
everything the scanned steps decline — is drawn upright and unemboldened, and what it reports instead
is §1 step 6's own `fallback` substitution, W5003 and `fonts.missing[]` row.
`ResolvedFont.Synthetic` is decided where that style matching runs and is `None` everywhere else,
rather than being recovered afterwards from `Requested` against the used face: those two also differ on step 6's path, where no renderer was
ever asked to make up the difference, and a page emboldened there would carry a deviation the compat
report does not name (FS-00 §10, FS-09 §6). §14.3 states what that leaves open.

**And it is raised by the step that draws with the face.** §6.4's chain matches a family, asks it for
the requested style, and only then asks whether it covers the range — so the same decision can end in
a face that is used or in a face that is walked past. §1 hangs the W5009 and the occurrence on the
former, because a synthesis entry for outlines that never reached a page describes ink the document
does not carry.

**Metrics are the chosen face's, unchanged.** Advance widths, `hmtx`, kerning and every §5 ratio are
read off the face that was resolved; §14 changes the ink and not the layout, so a synthetic-bold run
occupies exactly the width its regular face occupies. That is also what Excel does: its synthetic
weights do not re-space a line.

**Both constants live in one place**, `Rendlio.Ir.SyntheticStyleGeometry`, because FS-07's two
back-ends must apply the same numbers and FS-00 §4 forbids them to reference each other — the home
`GlyphPlacement` and `EmitterStrokeState` already took, for the argument FS-07 §4 records. Both are
**provisional**: see OPEN-21.

### 14.1 Synthetic bold

The glyph's outline is **filled and then stroked** with a pen of

```
strokeWidthPt = sizePt / 32        // SyntheticStyleGeometry.BoldStrokeEmFraction
```

centred on the outline, so the glyph grows by half that on each side and thickens by `sizePt / 32`
overall. The stroke is drawn in the run's own colour, with a **round** cap and a **round** join
(`BoldStrokeCap`, `BoldStrokeJoin`) — a miter join on a glyph's acute interior corners throws a
spike out to FS-07 §4's miter limit, ten stroke widths, which is a defect rather than a weight.

FS-07 §4 writes this as text render mode 2 with that line width; FS-07 §11 draws it as a
fill-and-stroke paint over the same outline. The two are the same construction — fill, then a
centred stroke of one width — so the fronts produce one shape.

`1/32` is the **documented fallback of OPEN-21**, not a measurement of Excel's emboldening. It is
recorded as such in every occurrence: the text is drawn, with a deviation, which is FS-09 §3's
`approximated`.

### 14.2 Synthetic oblique

The glyph's outline is sheared by

```
shear = tan(12°) = 0.212556561670022125259591660570…      // SyntheticStyleGeometry.ObliqueShear
```

**about the glyph's own resolved origin** (FS-07 §4's `GlyphPlacement` origin), so that a point at
height *h* above the baseline moves *h · shear* towards the lean and a point on the baseline does not
move at all. Advances are untouched; the pen walks the line exactly as it does for the upright face.

12° is the DirectWrite/GDI default lean, and like §14.1's fraction it is **OPEN-21's documented
fallback** rather than a reading of Excel.

**The pivot is the glyph's origin and not the run's baseline**, which are the same point for every
glyph of an ordinary run and differ for a `vertAlign` run's raised or lowered glyphs (§7). The
glyph's own origin is chosen because it is the only pivot both FS-07 back-ends can apply
independently: FS-07 §4 shows a glyph with `dy ≠ 0` alone, after its own `Tm`, so its text space
already starts at its own origin, while FS-07 §11 shears each cached outline at (0, 0) before
translating it. A baseline pivot would make the raster front's answer depend on which glyphs the PDF
front grouped into a `TJ` array.

**The shear is a pinned decimal literal, not `tan` of anything.** .NET's transcendental functions are
the host's C runtime or libm, which are not required to be correctly rounded, so `Math.Tan` may
differ in the last place between win-x64 and linux-x64 — one ulp there is a sheared outline that is
not the same outline on the two platforms, which FS-00 §3 R4 forbids and FS-07 §8's cross-platform
compare is what would catch it.

### 14.3 What is never synthesised

**Nothing is ever removed.** A request for the regular face served by a family whose only face is
bold, or for the upright face of an italic-only family, is still §1's downgrade and still reports
W5009 and `F-TXT-synthetic-style` `approximated` — the text is drawn in a weight or slant it did not
ask for, which is a deviation — but no renderer un-emboldens an outline or un-shears one, and neither
back-end attempts it. The occurrence's detail says so in as many words.

**No weight axis, no variable fonts, and no second synthetic weight.** §1 resolves a face by two
booleans (FS-08 §3: "400 or 700 — the only weights Excel produces"), so there is one bold to
synthesise and one slant, and nothing here consults `OS/2.usWeightClass` or a variable face's `wght`
axis. **Inside a family §1 matched**, a face that carries a real bold is used and §14 is reached only
when none exists — which is what keeps a `sizePt/32` stroke from standing in for outlines the
resolved family ships.

**Outside one, the question does not arise here, and one case of it is left open.** A bold cell
naming a family nothing resolved is answered by §1 step 5b, which asks its class family for the
requested style: an unmapped sans family takes Carlito **Bold**, an unmapped serif one Liberation
Serif Bold, and nothing is synthesised because those faces are real. What is left at step 6 is §6.4's
tail — a range no bundled face covers — where `Carlito Regular` is asked for by name and consults no
other face, so a styled request that ends there is drawn upright and unemboldened: not emboldened,
and not given Carlito Bold either, although §2 bundles it. That is §1 step 6's substitution and is
reported as one (`fallback`, W5003, `fonts.missing[]`); it is stated here because a reader arriving at
§14 from a page like that would otherwise have to derive it. Whether that tail should instead honour
the requested style inside Carlito is a change to §1 step 6's own sentence and to every last-resort
golden in the tree, so it is not decided by §14: it is **RE-1194**, filed, which weighs that change
against the alternative of synthesising over a face whose real bold the engine holds.

**The embedded font program is untouched.** §11's subset is the face that was resolved, and FS-07
§4's font descriptor describes that face — `Flags`' `Italic` bit comes from `IrFont.Italic`, which is
the *used* slant. §14 is a drawing instruction, so nothing about the embedded bytes, the `/W` array
or the `ToUnicode` map changes; a reader extracting text from a synthetically-bolded run gets the
same characters it would have got without it.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-TXT-resolution | Font resolution pipeline with honest substitution reporting | M1 |
| F-TXT-fonts-dir | User fonts via --fonts-dir / RENDLIO_FONTS_DIR | M1 |
| F-TXT-system-fonts | Opt-in system font lookup | M1 |
| F-TXT-bundled | Bundled OFL faces: Carlito, Caladea, Liberation Sans/Serif/Mono, Selawik, Gelasio | M1 |
| F-TXT-metric-subst | Metric substitution map (Calibri, Cambria, Aptos, Arial, Times, Courier New, Segoe UI, Georgia) | M1 |
| F-TXT-shaping | HarfBuzz shaping, kerning, standard ligatures | M1 |
| F-TXT-vertalign | Superscript/subscript runs | M1 |
| F-TXT-underline | Underline single/double/accounting variants | M1 |
| F-TXT-strike | Strikethrough | M1 |
| F-TXT-vertical | Vertical stacked text (rotation 255) | M1 |
| F-TXT-rtl | UAX#9 bidi + RTL alignment flip | M4 |
| F-TXT-cjk | CJK rendering (user fonts; hardened chain) | M5 |
| F-TXT-fallback-config | Deterministic configurable fallback chain | M5 |
| F-TXT-linebreak | UAX#14 line-break opportunities for wrapping | M1 |
| F-TXT-subset | Deterministic glyph subsetting for embedding | M1 |
| F-TXT-synthetic-style | Synthetic bold/oblique | M1 |

`F-TXT-fallback-config` stays M5 and §1 step 5b does not anticipate it. 5b is a *fixed* rule — a published class table and a fixed target per class, stated in this FS and changeable only by editing it — where M5's feature is a chain the **user** configures. The two meet at the point where 5b's three targets would become defaults a `--fallback` option could override; nothing in 5b is a host-supplied chain, and no option reaches it.

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W5001 | warn | Font '{requested}' has no metric-compatible substitute; used '{used}'. Glyph shapes differ from Excel and line breaks may drift; column widths follow Excel's own metrics for '{requested}' where they have been measured. | §3's `missing-default` rows resolved — Aptos, Aptos Narrow, Arial Black, Segoe UI Semibold |
| W5002 | info | Font '{requested}' substituted by metric-compatible '{used}'. | metric-substitute rows |
| W5003 | warn | Font '{requested}' not available; fell back to '{used}'. | fallback resolution (step 5/5b/6) |
| W5004 | warn | {count} character(s) in {location} have no glyph in any available font; rendered as placeholder. | missing glyphs after full chain |
| W5005 | warn | Right-to-left text detected in {location}; rendered left-to-right (RTL support arrives in a later release). | M1/M2 only; retired at M4 |
| W5006 | warn | CJK text detected in {location} with no covering font; supply one via --fonts-dir (e.g. Noto Sans CJK). | uncovered CJK runs |
| W5007 | warn | Font file '{file}' in fonts directory could not be read; ignored. | unparseable file in step 1 |
| W5008 | warn | Font '{family}' forbids embedding (fsType); not used. | restricted-embedding font rejected |
| W5009 | info | Style {bold/italic} of '{family}' not available; used '{style}'. | family matched, style face missing |

## Fixtures

| Fixture id | Exercises | Key assertions |
|---|---|---|
| TXT/resolve-fonts-dir | step-1 resolution beats bundled | IR fonts[0].sourceSha256 = user font hash; no substitutions in report |
| TXT/resolve-metric-subst | Calibri/Cambria mapping | substitutions has both entries, reason metric-substitute; W5002 ×2 |
| TXT/resolve-aptos | missing-default path | used=Carlito, reason missing-default, W5001, status approximated |
| TXT/resolve-liberation | §3's three Liberation rows, in four styles each | Arial, Times New Roman and Courier New resolve to Liberation Sans/Serif/Mono at the requested style, reason `metric-substitute`, W5002 ×3 (info, not W5003), `fonts.missing[]` empty, and each face's `sourceSha256` the digest `Assets/manifest.json` records for that exact vendored file |
| TXT/resolve-selawik-gelasio | §3's Segoe UI and Georgia rows, and the one bundled family with no italic | Segoe UI and Georgia resolve to Selawik and Gelasio with W5002; the italic Segoe UI cell takes Selawik **Regular** through §1's style-preference order and is the project's first W5009 from a §3 row, with `F-TXT-synthetic-style` `approximated` against "Selawik" beside it |
| TXT/family-class-fallback | §1 step 5b, all three classes | Garamond → Liberation Serif (name table, serif), Consolas → Liberation Mono (name table, monospace), Tw Cen MT → Carlito (no row anywhere: the sans default); all three reason `fallback`, W5003, and in `fonts.missing[]`; the bold Garamond cell takes Liberation Serif **Bold**, which is what 5b changed about the answer step 6 used to give |
| TXT/resolve-fstype-restricted | fsType gate | restricted font skipped, W5008, next source used |
| TXT/shape-kern-liga | feature set of §6.5 | golden IR glyph gids/advances stable; ties to OPEN-3 |
| TXT/metrics-default-row-height | §5 metrics + derivation | all nine `FontMetrics` ratios of all twenty-six vendored faces; hhea-wins on Caladea, Gelasio and Selawik (the faces that can discriminate); the first non-zero `hhea.lineGap` in the bundle, on Liberation Sans and Serif; the `OS/2` fallback and the zero-fallbacks on synthetic faces; Carlito 11pt → 18 px → 20 px → **defaultRowHeightPt = 15.0**, which is §5's acceptance anchor reached exactly (OPEN-13) |
| TXT/default-row-height-excel-sweep | §5 derivation vs Excel (OPEN-2) | eight **Excel-authored** workbooks, Normal = Calibri at 8/9/10/11/12/14/18/24 pt, each stating its own `sheetFormatPr/@defaultRowHeight` — the oracle side of §5, not a parse fixture. Every reading is a whole number of device pixels at the authoring display's DPI (`ceilToTwip(N × 72/dpi)`); the eight SHA-256s are pinned in the probe record and asserted against the committed bytes |
| TXT/vertalign-super-sub | §7 factors | glyph size = 2/3, baseline offsets per §7 in golden IR |
| TXT/underline-variants | §8 all four kinds + strike | FillRect geometry matches the table formulas exactly, in a canonical golden op list: op order run-then-rules, the double's `+ 2t` gap, the 0.5 pt floor engaged at 5 pt with the strike beside it unfloored, the accounting spans equal to the supplied `CellContentSpan`, §7's reduced size and shifted baseline on a struck superscript, and OPEN-6's trailing space inside `wRun`. Ties to OPEN-5 and OPEN-6; listed under `F-TXT-underline` **and** `F-TXT-strike` |
| TXT/vertical-255 | §9 stacking | per-cluster yBaseline pitch = lineHeightPt; centred x |
| TXT/rtl-detect-m1 | M1 bidi detection | W5005 present, F-TXT-rtl unsupported, dir=ltr |
| TXT/cjk-detect | §10 detection | two sheets, all five scripts: W5006 once per **sheet**, F-TXT-cjk `unsupported` once per **cell** with the §10 detail, gid 0 glyphs, W5004 beside it; with a covering face in fonts-dir: real gids, no W5006, `rendered`. The face is a purpose-built fixture-local stand-in for the Noto guidance — a bundled or vendored CJK font is what §10 rules out |
| TXT/linebreak-uax14 | §12's classification, both halves | **Unicode's own `LineBreakTest.txt` for 15.1.0, whole and unedited** — all 10,274 cases, its SHA-256 pinned in the suite, so "UAX #14 conformant" is a measurement and not a claim; beside it seven workbook cells whose break units are the ones a spreadsheet produces, each written out in full rather than counted: an ordinary sentence, `$1,234.56` and `2026-11-17` held whole by the Example 7 tailoring, `person(s)` (LB30), `state-of-the-art` (LB21, the hyphen that *does* break), a no-break space (LB12/LB12a), and two ideographs (LB31). The workbook's cells are read back out of the committed bytes and held to the strings the assertions break, so the no-break space cannot be lost in the round trip |
| LAY/wrap-dictionary-script | §12's one deviation, at its point of use | the `F-TXT-linebreak` `approximated` entry this section obliges and FS-03 §8.5 records: four Thai words as one break unit, placed alone and clipped, beside the same four spaced and divided only at the spaces — the occurrence at exactly those two cells, its `detail` naming `Thai`, no warning code. It lives under `LAY/` because the trigger needs a column width, which `TXT/linebreak-uax14` deliberately states none of; it is also **OPEN-16 (b)**'s printable probe, which is why its text is real Thai words rather than letters |
| TXT/synthetic-bold | §14.1 over §1's downgrade | a family with one face, asked for in bold: `ResolvedFont.Synthetic` is `Bold`, W5009 info, `F-TXT-synthetic-style` `approximated` with the detail naming the emboldening — and the two back-ends' output for the same run, the PDF content stream's `2 Tr` plus its `sizePt/32` `w` with the matching `0 Tr` before `ET`, and the raster page's pixels against the same page drawn unemboldened, so a back-end that took the flag and did nothing reddens |
| TXT/synthetic-oblique | §14.2 over §1's downgrade | the same family asked for in italic: `Synthetic` is `Oblique`, and the shear in both fronts — the PDF `Tm`'s `c` operand at §14.2's constant on every run of that font, the raster outline's points displaced by `−shear · y` about each glyph's own origin, and the baseline point not displaced at all. Carries the raised-glyph case §14.2's pivot clause turns on |
| TXT/subset-determinism | §11 tag + bytes | two runs → byte-identical subset, same TAG; both pinned by constant, so win-x64 and linux-x64 assert against the same two values; gid 0 retained, unused `glyf` entries empty at their original ids, `cmap` round-trips the retained code points, `name` ids 1/2/6 only, `post` v3.0 |

## Traceability

| URS requirement | Covered by |
|---|---|
| URS-ENG-FNT-01 (faithful font resolution, no silent substitution) | §1, §3, §3.1, Warning codes |
| URS-ENG-FNT-02 (self-contained: bundled open fonts, no system dependency) | §1 step 2 rationale, §2 |
| URS-ENG-FNT-03 (deterministic output) | §1 scan order, §11.5, §12 (committed Unicode tables, no host ICU) |
| URS-ENG-TXT-01 (rich-text runs, vertAlign, underline, strike) | §6–§8 |
| URS-ENG-TXT-02 (rotation incl. 255) | §9, §13 (the outlines FS-03 §8.6 step 5 flattens) |
| URS-ENG-TXT-03 (RTL first pass M4, CJK M5) | §6.3, §10 |
| URS-RPT-01 (compat report lists every approximation) | §1 reporting contract, §3.1 (which substitutions are approximations and which are not) |

Exact URS clause numbers are bound in the FS-00 traceability matrix; IDs above use FS-00's naming scheme.

## Open decisions

| # | Decision | Discovery task |
|---|---|---|
| ~~OPEN-1~~ **RESOLVED** (RE-1149) | **Bundle Liberation Sans/Serif (Arial/Times metric substitutes) at M4?** **Accepted, and retagged M4 → M1**: §2 bundles Liberation Sans, Serif and Mono, Selawik and Gelasio, and §3's Arial and Times rows now point at metric clones and report `metric-substitute` and W5002 instead of `fallback` and W5003 — which is exactly what this row's own discovery task said to do if it was accepted. The three things it asked for were done and are recorded in `docs/adr/018-bundled-metric-substitutes.md`. **(a) The licence was read, not remembered:** `Assets/Licenses/Liberation-OFL.txt` is the `LICENSE` inside `liberation-fonts-ttf-2.1.5.tar.gz` and carries 'SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007'; every one of the twelve faces' own `name` ID 13 reads 'Licensed under the SIL Open Font License, Version 1.1'. Liberation 1.x shipped under the GPL+font-exception and is still mirrored, so the 2.x relicensing is the fact the decision rests on and it was read out of the archive. **(b) The package-size delta was measured:** the vendored set goes from 3,085,751 to 8,187,532 bytes, **+5,101,781** (≈ +5.10 MB), of which Liberation is 4,363,578. Paid once per distribution and not per produced PDF, because §11 subsets. **(c) The scope grew past what this row asked:** Courier New, Segoe UI and Georgia had no row at all and fell to the last resort, so Liberation Mono, Selawik and Gelasio came with the same change, and §1 gained **step 5b** so that a family with no row lands on a face of the right *kind* rather than on the sans face by default. | Done. The one thing deliberately left duplicated: the FS-13 §2.5 `ofl-only` harness profile still fetches its own twelve Liberation faces against `spec/font-profiles/ofl-only/fonts.lock.json` rather than reading §2's — the profile is a *candidate set a corpus run resolves against* and §2 is the engine's own bundle, and folding them would make a harness profile's contents change whenever this FS bundles a face. ADR-018 §The duplication with the ofl-only profile records the cost. |
| OPEN-2 | ROW_PADDING_PX constant (provisional 2), and — since RE-479 — whether §5's derivation can be exact at all | **The sweep has been run (RE-479) and the constant is unchanged at 2.** Evidence: `spec/fixtures/TXT/default-row-height-excel-sweep/` (eight Excel-authored workbooks, Normal = Calibri at 8/9/10/11/12/14/18/24 pt), driver `tools/oracle-probe/fs06-open-2.ps1`, record [`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../internal/oracle-probes/FS-06-open-2-row-padding.md) §§6–10. It split OPEN-2 into two rows' worth of question and answered neither in full, so the row stays. **(a) The constant is still unmeasured, for a reason worth knowing:** every one of 57 readings across eight families and 29 sizes is `ceilToTwip(N × 72/dpi)` for an integer `N` — Excel stores a whole number of *device* pixels at the host display's DPI, and the sweep box was at 168 dpi, so its readings are not on §5's 96-dpi pixel grid and the padding they imply (0.2 to 1.6 px, and −0.13 to +4.33 over a wider size range) is a difference between two grids rather than a padding. At 96 dpi the same model reduces to a whole number of 96-dpi pixels, which is §5's own shape. Re-take on a display at 100% scaling — including half-point sizes, which this Excel build's COM refused — and `padPx96` becomes an integer per size, making "is it constant" a yes/no. **(b) A finding against the rule's shape, which no re-take can rescue:** Excel gives Arial 52 device px and Times New Roman 53 at 18 pt (and 24/25 at 8 pt, 70/71 at 24 pt) although both faces take rule 1 and both sum to 2355 design units over a 2048 em, so §5 derives one line height for them. One line height cannot yield two row heights, so no padding value makes §5 exact across families; Excel is measuring something outside the metric tables. Deciding what §5 should do about that — documented approximation with a report entry at the point of use, or a narrower derivation — is a plan-level call and the reason this row is no longer only about a constant. **Re-approached on 2026-11-28 from FS-03 OPEN-3's side and still open, with (a)'s blocker confirmed and (b) corroborated on a second question.** Record [`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../internal/oracle-probes/FS-03-open-2-3-4-5.md) §5, driver `tools/oracle-probe/fs03-open-2-3-4-5.ps1`. The FS-13 §2.1 rig's display runs at **168 dpi**, now a registered field (`docs/ops/oracle-rig.md` §1), so the re-take (a) asks for is still owed and `ROW_PADDING_PX` did **not** move. Excel wrote `defaultRowHeight="14.6"` — 34 device px — into every workbook it authored there, which is the same 168-dpi member the RE-479 sweep read and leaves this section's 15.0 pt where it was: predicted. What is new is against **(b)**, and it is stronger than the original finding: measuring the *per-row auto height* rather than the sheet default, across four families × ten sizes, Arial and Times New Roman differ at **eight of the ten** sizes though both sum to 2355 over a 2048 em, while **Arial and Cambria agree at nine of ten** though their tables differ in every field. So the shape of the disagreement is not "one family is special" but "Excel is measuring something these tables do not contain", and no additive padding rescues a derivation over them. The eventual form is therefore a per-family measured table rather than a constant, which is a plan-level call this row still owns. |
| OPEN-3 | Excel's OpenType feature set (kern/liga/calt) | Author a diagnostic font where each feature substitutes visually distinct glyphs; render in Excel; encode confirmed flags in §6.5. |
| OPEN-4 | Super/subscript scale and baseline-shift factors | Excel fixture, 400% zoom screenshots, measure glyph size and shift; replace §7 constants. **§7 is implemented and the fixture is committed** (RE-398): `spec/fixtures/TXT/vertalign-super-sub` renders the x² / H₂O pattern at 11 pt and, in a third cell, both directions at 24 pt beside 11 pt baseline runs — which is what makes "computed from the **original** run size" falsifiable, since at one size a shift taken off the reduced size is still a plausible superscript. All three factors live behind named constants in one place, `VertAlignGeometry` in `Rendlio.Text`, so OPEN-4 has exactly one place to move them; what the rig has to measure and the table its readings go in are [`docs/internal/oracle-probes/FS-06-open-4-vertalign-factors.md`](../internal/oracle-probes/FS-06-open-4-vertalign-factors.md). The four documents that must move together are listed there, and an executable assertion holds three of them to the constants the code applies. **Still open**, and only the rig can close it: nothing in the tree has compared any of the three against Excel. |
| OPEN-5 | Accounting underline exact position and edge gaps | Excel fixture with accounting underlines at several sizes/column widths; measure; encode §8 rows. **§8 is implemented and the fixture is committed** (RE-399): `spec/fixtures/TXT/underline-variants` carries `singleAccounting` and `doubleAccounting` beside `single` and `double` at one size, so the accounting offset is measurable as a *difference* from the ordinary one rather than as an absolute reading. Two numbers are provisional and live behind named constants in one place, `DecorationGeometry` in `Rendlio.Text` — the `+ t` offset (`AccountingOffsetThicknesses`) and the zero edge gap (`AccountingEdgeGapPt`), the second of which is this front's reading of "full cell content width" and not a measured value. What the rig has to measure and the table its readings go in are [`docs/internal/oracle-probes/FS-06-open-5-accounting-underline.md`](../internal/oracle-probes/FS-06-open-5-accounting-underline.md); the four documents that must move together are listed there, and an executable assertion holds three of them to the constants the code applies. The rig needs a **second size** the fixture does not carry, because the engine needs none — the probe sheet says how to make one. **Still open**, and only the rig can close it: nothing in the tree has compared either number against Excel. |
| OPEN-6 | Tab character rendering and trailing-space underline span | Excel fixture with embedded tabs and trailing spaces under single underline; observe; encode in §6.1/§8. **The §8 half is implemented and its fixture is committed** (RE-399): `spec/fixtures/TXT/underline-variants` cell `A8` is `trail ` under a single underline, and its rule spans the trailing space because `wRun` includes it. The inclusion is made by *not* being made — the advance arrives already summed over the run's glyphs and a space is a glyph like any other — so it is named anyway, as `DecorationGeometry.SpanIncludesTrailingSpace`, and that constant plus `TextDecorator` are the one place a trim would go. The §6.1 half is `TextFilter.TabReplacement`, unchanged. Still open in both halves: nothing has compared either against Excel. |
| OPEN-7 | Which face of a `.ttc` collection does resolution use? | §1 step 1 scans `.ttc`, but `ResolvedFont` carries no face index and `FontBytes` is "the complete font file", so a collection has no stated resolution. Decide whether §1 enumerates every face of a collection as its own candidate (adding a face index to `ResolvedFont`, which §11's subset tag then has to include) or refuses collections with W5007; encode in §1 step 1 and in the `ResolvedFont` record. Until then `Rendlio.Text`'s sfnt reader refuses a `ttcf` header rather than defaulting to face 0. |
| OPEN-8 | Which `name` record does §1's family matching read, and does an ID-16 match outrank an ID-1 one? | §1 says "compare the requested family against OpenType `name` IDs 16 then 1", and a font may declare either id several times — once per platform, encoding and language. Two sub-decisions follow and neither is stated: which of several records of one id counts, and which candidate wins when one file matches on ID 16 and another on ID 1. Until settled, `Rendlio.Text` matches against **every** readable record of both ids and lets §1 step 1's scan order break the tie, so no preference is invented in code; the §4 `cmap` preference is the shape a resolution should take. Discovery: assemble a face declaring a different family in ID 16, ID 1 and a second ID 1 localisation, render a workbook naming each in Excel, and encode which one it honours in §1. |
| OPEN-9 | When a font declares both `OS/2.fsSelection` and `head.macStyle` and they disagree, which does §1's style matching read? | §1 writes the two sources as "`OS/2.fsSelection`/`head.macStyle`" and says nothing about the disagreement, which real fonts do carry. Until settled, `Rendlio.Text` reads `fsSelection` whenever the font has an `OS/2` table long enough to hold it and `head.macStyle` otherwise, so every font has an answer and it does not depend on which table was looked at first. Discovery: build a face whose two fields contradict each other, request its family in Excel in both styles, observe which face is drawn, and encode the precedence in §1. |
| OPEN-10 | Is §1's "Unicode case-fold" simple or full folding? | The two differ on exactly the characters a family name can carry — full folding maps `ß` to `ss` and `ﬁ` to `fi`, simple folding leaves both — so "Straße" and "STRASSE" are one family under one reading and two under the other. Until settled, `Rendlio.Text` uses `StringComparer.OrdinalIgnoreCase`, which is simple folding and, unlike every culture-aware comparison the framework offers, is independent of the host's ICU build — FS-00 §3 R4 rules out a match whose answer depends on the machine. Discovery: name a face `Straße`, request `STRASSE` in Excel, observe whether it resolves, and encode the folding in §1. |
| OPEN-11 | Does one face reached by two spellings of one honoured family get one `fonts[]` row or two? | §1 honours the requested spelling — `UsedFamily` is what the workbook asked for, so a case difference is not a substitution — and FS-08 §3 makes `fonts[].family` the family actually used. The two together make `Arial` and `ARIAL` over one file two rows and two `IrFontId`s, and §11 subsets and embeds per font id, so that face is embedded twice. Neither §1 nor FS-08 §3 says whether that is intended. Until settled, `Rendlio.Text` keeps the spelling and takes the second row; padding alone does not split a family, because §1 matches trimmed and the trimmed spelling is what reaches the IR. Discovery: name one family in two cases across two cell styles of one workbook, convert, and weigh the second row against the embedded bytes; if it is not worth them, encode in §1 that the id folds case while `fonts[].family` keeps the first spelling seen, and say so in §11. |
| OPEN-12 | What does §1's scan cost, and does FS-12 §5 need a bound for it? | §1 matches on a face's own `name`, `OS/2` and `head` tables, so both scanned steps must open every file their source offers before they can answer anything — on a stock Windows install ~579 `.ttf` and ~15 `.ttc`, and a collection is opened once per face it contributes and then refused (OPEN-7). `Rendlio.Text` keeps none of those bytes — one file at a time while scanning, then only the faces the IR carries — so nothing accumulates against FS-12 §5's memory cap; the reads themselves are unbounded, and FS-12 §5, the single source of truth for every quantitative limit, has no row for either font source. Discovery: measure the wall-clock and byte cost of `--use-system-fonts` on stock Windows and Ubuntu installs; decide whether step 2 may read only the table directory and the three tables it matches on, and whether FS-12 §5 gains a scan bound. |
| ~~OPEN-13~~ **RESOLVED** (RE-392) | **§5's default-row-height derivation did not reach §5's own acceptance anchor, and FS-03 §3.2 stated a different padding.** Measured against the committed `Carlito-Regular.ttf` (upem 2048, `hhea` 1950/−550/0, sha256 `f6418f70…`): rule 1 applies, `lineHeightPt(11) = 2500/2048 × 11 = 13.427734375`, `lineHeightPx = ceil(17.903645833…) = 18`, so the then-provisional `ROW_PADDING_PX = 5` gave **23 px = 17.25 pt** against the anchor's 20 px = 15 pt, with no rounding reading that rescued it. The padding that reaches the anchor from that line height is **2**, which is also what FS-03 §3.2 step 4 independently states ("1 px padding top + bottom", `need = RoundUpToMultipleOf((contentH + 1.5), 0.75)`), and whose own sanity anchor — "lineHeight ≈ 13.4 pt → need ≈ 14.9 → 15 pt = Excel's default" — is the same 13.4 computed here. Two normative texts disagreed on one constant while agreeing on the line height, on the 15.0 pt answer and on Excel's behaviour; the likely origin of the 5 is FS-03's *column*-width formula (`base × MDW + 5`: 2 px each side plus a gridline), which a row has no gridline term for. | **Resolved: `ROW_PADDING_PX = 2`**, on arithmetic alone and with no Excel probe — 2 reconciles §5 with its own anchor and with FS-03 §3.2 everywhere, and §5's `hhea` precedence is untouched (the `sTypo` reading that would rescue 5 contradicts §5's stated source order and its inclusion of `LineGap`, and stays rejected). Pinned by executable assertion — `DefaultRowHeightTests.The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13` — rather than by prose, and `ROW_PADDING_PX` is internal to `Rendlio.Text` so there is exactly one place for OPEN-2 to move it again. **What is not resolved is OPEN-2**: 2 is fitted at a single size, and whether the padding is a constant across sizes is the eight-size sweep, tracked as RE-479. Full working, including the table the rig's readings go beside: `docs/internal/oracle-probes/FS-06-open-2-row-padding.md`. |
| OPEN-14 | §11.6 states the `gid → unicode string` rule per cluster, and the map it builds is per document. Which string wins when two clusters of one document reach one gid with different ones? | The two scopes really do differ, and §6.4's own example is the case: Carlito's `cmap` maps no U+0301 yet Carlito draws `e`+U+0301 as the one composed glyph U+00E9 also maps to, so a workbook carrying both spellings reaches gid 2007 from a one-character cluster and from a two-character one. Both are truthful `ToUnicode` entries for that glyph and the clause chooses neither. Until settled, `Rendlio.Text` keeps the **shortest** string and breaks a length tie **ordinally** — a property of the strings rather than of the order the cells were shaped in, which is what FS-00 §3 R4 needs of a map a deterministic `ToUnicode` CMap is written from; first-seen would make two sheet orders two PDFs. **Shortest is chosen for determinism alone, and it is not the better extraction in general** — the vendored Carlito's `fi` ligature is the counterexample, and it is reachable rather than hypothetical: gid 67 is led both by the one-character cluster U+FB01, which the face's `cmap` maps straight to it, and by the two-character cluster `f`+`i`, which `GSUB` reaches. Nothing in the pipeline normalises (§6.1's filter touches C0 alone), so a workbook spelling it both ways keeps U+FB01, and FS-07 §7 then extracts the presentation form from text a reader typed as two letters — which is the outcome §11.6's ligature-safe lead-glyph rule exists to prevent. No monotone length rule is right for both cases: longest-wins would take `f`+`i` here and the decomposed `e`+U+0301 there. Pinned by executable assertion — `FontSubsetterTests.A_gid_two_clusters_disagree_about_takes_the_shortest_string_FS06_OPEN14`, which asserts both orders of arrival, and `FontSubsetterTests.The_fi_ligature_is_the_case_where_shortest_wins_is_the_worse_extraction_FS06_OPEN14`, which pins the counterexample on the real face. Discovery: this is not an Excel question and no probe answers it — what settles it is FS-07 §7's `ToUnicode` writer meeting a real corpus workbook that carries both spellings, and a reader's judgement of what the extracted text should say. Both cases have to be weighed together, because they pull opposite ways: the composed/decomposed letter, where the shorter string is what a reader wants, and the ligature, where it is not. A rule that satisfies both is not a length rule — the shape to test is likely "prefer the spelling that is not a compatibility/presentation form", which is content-derived and therefore still deterministic. Encode the answer in §11.6 and delete this row. |
| OPEN-15 | What is §8's decoration *unit* — the styled run, the shaped run, or the cell? | §8's first sentence hangs the rects on "the corresponding `TextRun`", which §6.6 makes a **shaped** run, while its `wRun` is the advance of a **styled** run — the run whose `u` and `strike` asked for the decoration in the first place. The two differ in two reachable cases and the clause chooses neither. (a) **A styled run §6.4 split across two faces**: mixed-script underlined text is ordinary, and the two faces state different `post.underlinePosition` and `underlineThickness`, so per-shaped-run gives one rule per face — with a visible step where they meet — and per-styled-run gives one rule and has to pick a face to measure it from. (b) **A cell whose several runs each ask for an accounting kind**: the span is the *cell's*, so per-run gives several identical full-span rects, which rasterise as one line when the runs share a colour and as the last run's colour when they do not. Until settled, `Rendlio.Text` takes the **styled run**, spanning `ShapedLine.RunAdvancesPt` and measured from the metrics of the face that drew the run's first glyph, and emits (b)'s duplicates as the table literally states. Chosen because `underline`/`strike` are properties of a styled run in §6's own input tuple, and because §8's `wRun` is that run's advance; the face is the drawing one rather than the requested one so that every decorated run has an answer without a second resolution. Discovery: two Excel observations, both cheap and both visible at 400% zoom on the OPEN-5 rig — an underlined cell whose text forces a font fallback mid-run (does the rule step, or run straight?), and a two-run `singleAccounting` cell with two different run colours (one line or two?). Encode the unit in §8, and if it is the cell for the accounting kinds, say so there rather than leaving it to the caller. |
| OPEN-16 | Does Excel wrap a cell where §12 says a line may break — and what does it do with the two cases §12 decides on its own authority? | §12 is conformant to UAX&nbsp;#14 and conformance is not the same as agreeing with Excel, so two decisions in it are unmeasured against the oracle that matters. **(a) The Example 7 number tailoring.** `$1,234.56` and `2026-11-17` come back as one break unit each; under the annex's default LB25 they would offer interior opportunities. A narrow column holding either is the discovery: author one in Excel at a width that forces a wrap, print it, and read where the line fell. **(b) The dictionary languages.** A Thai run offers no interior opportunity at all, so a wrapped Thai cell overflows where Excel — which ships a dictionary — very likely wraps. Same rig, a Thai sentence in a narrow column. Whatever (b) returns, this engine will not follow it by reading the host's ICU (FS-00 §3 R4); what the answer decides is whether the `approximated` entry §12 obliges the consumer to record is the right remedy, or whether a bundled break table for those scripts earns its bytes. Neither half blocks §12: both are cases where the FS states a rule and the rule is honest about being one. |
| OPEN-17 | §13 hands back no outline for a CFF-flavoured face. Is a Type 2 charstring reader worth its bytes, or is the refusal the answer? | §13 stops at `glyf`, so an `OTTO` face reaches FS-03 §8.6 step 5 with nothing to flatten and FS-07 §11 falls back to the platform scaler, which is identical within a platform and not across them. Neither is a rendering this project chose. No face §2 bundles is CFF-flavoured and §1 admits one only through `--fonts-dir` or the opt-in system scan, so the case is stated rather than measured — and it is not an Excel question, so no probe answers it. What settles it is a corpus workbook naming a real `.otf` family: measure how often the refusal is reached, and weigh a charstring reader (CFF INDEX, the Type 2 operator set, subroutine expansion, seac) against the two fronts it would serve. FS-07 OPEN-14 tracks the same face from the raster side and names the same remedy; whichever front builds it, it belongs in this one's sfnt reader, because §11.6 keeps exactly one in the tree. |
| ~~OPEN-18~~ **RESOLVED** (RE-986) | **What carries §11.1's union from the stage that shapes to the stage that subsets?** §11.1 subsets "over the union of gids used in the whole document" and §11.6 states what the per-font handoff contains, but neither says which object accumulates the union or who owns it — and FS-03 §13's `LayoutResult` is `(DocumentIr, PageMaps)`, so the stage that actually shapes kept nothing. Until this row, a conversion could lay a workbook out and then have no way to build the handoff at all. | **Resolved: the §6 shaper accumulates it, as `TextShaper.Usage`.** Not an Excel question and no probe answers it — a decision about this engine's own seam, settled the way OPEN-13 and OPEN-14's mechanism halves were, on reasoning that can be checked rather than measured. (a) **Completeness by construction.** The producer of the shaped output is what records it, so every drawn glyph is in the union whatever the calling layer does; the alternative — a union the layout layers assemble and carry on `LayoutResult` — is complete only while each of them remembers an `Add`, and a layer that forgets ships a subset missing gids its own page draws. That failure is silent at the seam and reaches the reader as `.notdef` boxes, which is the asymmetry the choice turns on: over-retention costs bytes and moves the §11.5 tag deterministically, under-retention is a fidelity defect. It also covers text layers not yet written — stacked §9 cells already, rotated cells when they land — with no layout code at all. (b) **The cadence already matches.** §1 and §6 make the resolver and the shaper "one instance per conversion" and the host owns both, which is exactly the lifetime §11.1's union needs; nothing new has to be created, passed or disposed. (c) **`Measure` is excluded**, because it exists for text a caller may never draw (FS-03 §8.1's hash rule, §8.7's twenty candidate sizes) and §11.1's union is over the gids the document draws. (d) **FS-03 is untouched** — no member on `LayoutResult`, no parameter on `ILayoutEngine.Layout` — so this settles inside the module that owns the subsetting contract. FS-00 §14 lists §1/§6 *policy* as family-shared and §11 is not in that table, and what glyphs come out is unchanged, so no RFC is owed. Pinned by executable assertion in two places: `ShaperGlyphUsageTests` for the three recording entry points and `Measure`'s silence, and a `Rendlio.Layout.Tests` row over a laid-out fixture asserting that every gid an `IrTextOp` draws is retained for its font id — the invariant the PDF depends on, pinned where it can fail. |
| OPEN-19 | **A `glyf` record's contours are decoded twice in this tree, and §11.6 forbids exactly that.** §13's decoder (`SfntGlyphSource`'s points, `GlyphOutlineSource`'s walk) serves FS-03 §8.6 step 5; `Rendlio.Ir.SfntGlyphOutlines` serves both emitters, and has to live below them because FS-07 §1 and FS-00 §3 R1 forbid either emitter to reference this assembly. Neither delegates to the other, so §11.6's own stated harm — two implementations of one binary format each self-consistent while contradicting the other about a face both fronts have to agree on — is a live exposure rather than a hypothetical. **Measured rather than assumed** (RE-691; all eight §2 faces at 12 pt, some 2.2 million coordinates): the two agree on every path's spelling segment for segment, and on every endpoint coordinate bit for bit; a cubic's two control points part by at most **1.7763568394002505e-15 pt**, because the raise `C1 = P0 + ⅔(P1 − P0)` is an identity both evaluate but at different stages — §13's in design units before the scale, the shared reader's in points after it. Nine orders of magnitude below one design unit (`12 / 2048` = 5.9e-3 pt) and eleven below FS-08 §6's 1e-4 pt quantum, so none of it reaches any output today. One further parting has the same disposition: §13 folds a negative zero to positive (`GlyphOutlineSource.Canonical`) and the shared reader does not, which FS-08 §6 makes invisible because it writes `0` for a rounded zero of either sign. **The contour decode is not the whole of the overlap** (RE-691 round 3): the shared reader also walks the table directory and reads `head.unitsPerEm`, `head.indexToLocFormat` and `maxp.numGlyphs` for itself, at its own offsets, where this front reads the same fields at `SfntFont`'s — so two of the three scalars §11.6 gives as the reason the handoff carries members at all do have a second implementation. Two `uint16` reads and a directory walk rather than a format decoder, and `ContourDecoderAgreementTests` asserts both scalars equal across the two readers, so the overlap is measured rather than merely tolerated; it is recorded here because one fold closes it together with the contours, and because the shared reader cannot be handed them — FS-07 §11's raster path reaches a face through `FontResolver.GetFace` rather than through `EmbedFont`, so no seam exists between the two for a member to travel on. **Documented fallback in force:** both decoders stay, and `ContourDecoderAgreementTests` holds them to each other over every glyph of every vendored face, so a divergence reds a test instead of parting the two fronts. | Fold §13's decoder onto `Rendlio.Ir.SfntGlyphOutlines` and delete the second implementation — **RE-1017**, filed. The direction is settled by the reference graph rather than by preference: `Rendlio.Render.Pdf` may not reference `Rendlio.Text` (FS-07 §1) and `Rendlio.Render.Png` may not either (FS-00 §3 R1), so `Rendlio.Ir` is the only home that can serve both emitters, while `Rendlio.Text` already references `Rendlio.Ir` and can consume the shared reader with no new edge. Two things the fold has to carry, and this row's measurement is what names them: the `-0.0` fold, and the raise stage — the only reason the coordinates part at all — whose move changes `GlyphOutlineTests`' pinned whole-face digests, so those are refreshed in the same commit. When it lands, `ContourDecoderAgreementTests` and §11.6's contour-walk sweep both go with it and this row closes. |
| OPEN-20 | **§3.1 grades seven rows `rendered` on a metric-compatibility claim nothing in this tree can check.** §2 and §3 call seven requested/used pairs metric-compatible — Calibri→Carlito and Cambria→Caladea (ADR-011), and Arial/Helvetica→Liberation Sans, Times New Roman→Liberation Serif, Courier New→Liberation Mono, Segoe UI→Selawik and Georgia→Gelasio (ADR-018) — and §3.1 turns that claim into the grade those rows earn. **Not one of the eight requested families is redistributable, so none is in this tree**, and every assertion in this repo is over the substitute's own `hmtx` with nothing to compare it against. The claim is the vendors'. What evidence there is covers one axis of one pair of rows: ADR-018 records Liberation Sans and Liberation Serif each stating `hhea` metrics summing to **2355/2048**, which is the sum **OPEN-2's finding (b)** read off Arial and Times New Roman themselves — a genuine external corroboration, but a **vertical** one. §3.1's rule turns on the **horizontal** advance per code point, which is what §4's MDW and every width FS-03 §2 derives from it are computed from, and no pair has an in-tree reading of that. What is at stake is bounded and worth stating: if the advances differ anywhere, §3.1's rule moves that row to `approximated` **by its own terms** — no new rule is needed, exactly as §3's two nearest-weight rows already demonstrate — and the harm W5001 names — glyph shapes differing and line breaks drifting — is the harm it would then carry. **Column widths are no longer part of that harm for five of the eight.** FS-03 OPEN-1's rig measured Excel's own MDW for Calibri, Arial, Times New Roman, Segoe UI and Cambria, so with a non-italic Normal font at one of the seven whole-point sizes that table lists (8–14 pt) it answers before an advance is read at all, and a mismatched one cannot move a column. Helvetica, Courier New and Georgia are not in that table and still drift, and so does any Normal font whose size it does not list — a half-point size as much as one outside 8–14 pt — or whose slope is italic, where §2.1 step 3 measures the substitute's own advances. For those, FS-03 §2's MDW is the sharpest single case, because a ±1 px MDW shifts every column width and can move a page break (§4). | Measure it on a box that has the fonts — the oracle rig (FS-13), which has Excel and Office's fonts, and Windows for Arial/Times/Courier New/Georgia/Segoe UI. **Helvetica is on neither list** — it is the one requested family the rig as described cannot supply, so its reading is taken wherever the face is and Arial's does not stand in for it. For each of the **seven** pairs — **eight readings**, since the Arial/Helvetica row asks one substitute to answer for two requested families and each is owed its own — and for each style the row's substitute offers, read `head.unitsPerEm` and the `hmtx` advance of every code point the requested and substitute faces' `cmap`s share, and compare `advance/upem` exactly; report **per code point**, not as one verdict, since §3.1's rule is about the geometry a workbook's own characters produce. Record under `docs/internal/oracle-probes/`. Nearest-weight rows (Arial Black, Segoe UI Semibold) are out of scope — §3 already grades them `approximated` and says why. If every shared code point agrees for a pair, cite the record from §3.1 for it; strike this row only when all seven are clean, which takes all eight readings. If any disagrees, that row's status cell moves to `approximated` while its reason stays `metric-substitute` — which §3.1 forbids, so the row's **reason** is what moves, to `missing-default`, taking its warning to W5001 and, with it, W5001's own account of what drifts — glyph shapes and line breaks always, column widths wherever FS-03 §2.1's table does not answer: no row for the requested family, or a Normal font at a size it does not list — a half-point size as much as one outside 8–14 pt — or whose slope is italic; `MetricSubstitutionTableTests` follows the FS as it already does. |
| OPEN-21 | **§14's two constants — the `1/32` em emboldening stroke and the 12° oblique shear — are documented fallbacks, and neither has been compared with Excel.** §14 is right that Excel synthesises both (the report of 2026-11-27 §1 observed Arial Black bold rendered regular by this engine where Excel shows a synthesised bold), and wrong to claim any particular amount: GDI's emboldening is a pixel-domain operation at the rasteriser, not a stroke of a stated width, and the DirectWrite oblique default of 12° is the *API's* default rather than a reading of what Excel asks for. So the shapes are Excel's and the numbers are ours. **Documented fallback in force:** `1/32` em and `tan(12°)`, both in `Rendlio.Ir.SyntheticStyleGeometry` and nowhere else, every occurrence recorded `approximated` with a detail naming what was synthesised, and both fixtures pinning what *Rendlio Sheets* does so a re-measurement has something to move. | Rig task, and cheap: author a workbook whose cells ask a single-face family for bold and for italic at 8, 11, 18 and 36 pt beside the same text in a family that has real faces; render in Excel at 400% zoom on the oracle rig and screenshot. Measure (a) the stem-width difference between the synthetic bold and its regular at each size, as a fraction of the em — `1/32` predicts a stem 0.03125 em thicker, and a fraction that is not constant across sizes is itself the finding; (b) the lean, from the horizontal displacement of a vertical stem's top and bottom over its height — `tan(12°)` predicts 0.2126. Two further questions the same sheet answers: whether Excel re-spaces a synthetic-bold line (§14 says it does not — measure the run's total advance against the regular's), and where its shear pivots for a superscript run (§14.2's clause). Encode the readings in §14.1 and §14.2, move the two constants, regenerate `TXT/synthetic-bold` and `TXT/synthetic-oblique`, and delete this row. |
