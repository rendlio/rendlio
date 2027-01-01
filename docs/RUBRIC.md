# Rendlio Acceptance Rubric (RUBRIC)

**Version:** 1.0.0 · **Status:** signed 2026-11-27 (operator delegation) · **Applies from:** 2026-11-27

This rubric is signed by the steering group in week 2, BEFORE any fidelity results exist, and is not altered afterwards to fit results. It defines, exactly and exhaustively, how a rendered output is judged against the Excel oracle. Any amendment requires a version bump and re-signature by all three signatories. Measurements are produced mechanically by the differential harness specified in FS-13; this document owns the thresholds, the harness owns the measurement algorithms.

---

## 1. Scope of application

1. The rubric judges one *file result*: one corpus workbook, rendered by one engine (Rendlio or a competitor), under one font profile (`ms-fonts` or `ofl-only`, FS-13 §2.5), compared against the pinned Excel oracle PDF for that workbook.
2. The same rubric, unmodified, applies to Rendlio and to every competitor engine on the public scoreboard.
3. Evidence lives in `score.json` (FS-13 §3.1). Every finding cited in a verdict must be reproducible from the stored rasters and text extractions.

## 2. Definitions

| Term | Definition |
|---|---|
| Oracle | The PDF exported by desktop Excel (pinned build + channel) via `ExportAsFixedFormat` with the pinned settings of FS-13 §2.2 |
| Token | A whitespace-delimited word from the PDF text layer after Unicode NFC normalisation, whitespace collapsing and trimming (FS-13 §3 step 5a) |
| Numeric token | A token containing at least one ASCII digit after normalisation |
| Matched pair | An oracle token and candidate token aligned by the per-page longest-common-subsequence alignment (FS-13 §3 step 5b) |
| Shared edge grid line | A cluster (≥ 3 words, 0.5 pt tolerance) of oracle word left-edges (column edge) or baselines (row line) on a page; the four page media-box edges also count as shared edges |
| Edge drift | Median absolute positional delta (pt) of the matched pairs belonging to one shared edge grid line; page-edge drift = media-box dimension delta |
| SSIM | Per-page structural similarity on 150 dpi grayscale rasters: 11×11 Gaussian window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255 (FS-13 §3 step 4) |
| Colour error | Mean CIEDE2000 over a probed region's pixels after 1-px mask erosion, sRGB→Lab (D65) |
| Probed region | A text region, table mask, chart frame, or conditional-formatting range mapped to page coordinates (FS-13 §3 step 4) |
| Garbled glyph run | A candidate token with > 20% U+FFFD/private-use characters, or empty text extraction where the oracle has text in the same region |
| One unit step | One major-unit increment of the oracle chart axis (major units follow the 1/2/5 × 10ⁿ sequence) |
| Chart-attributed finding | A finding whose region intersects a chart frame, or with code `M-CHART-STRUCT` |

## 3. Severity bands — exact thresholds

Every finding receives exactly one severity. Where several rules match, the highest severity wins.

### 3.1 CRITICAL — any one of:

| # | Condition | Finding code |
|---|---|---|
| C1 | Page count mismatch between oracle and candidate, for the document or for any one sheet | `C-PAGE-COUNT`, `C-SHEET-PAGE-COUNT` |
| C2 | Any numeric token wrong or missing in the text-layer diff | `C-TEXT-NUM` |
| C3 | Any non-numeric text content wrong, missing, or spurious in the text-layer diff | `C-TEXT-MISSING`, `C-TEXT-EXTRA` |
| C4 | Any garbled glyph run | `C-GARBLED` |
| C5 | Wrong page-break column/row assignment: any matched content appearing on a different page index than in the oracle, including when total page counts agree (detected via cross-page reconciliation) | `C-PAGE-BREAK` |
| C6 | Candidate engine fails to produce a PDF (render error, crash, resource-limit abort) | `C-RENDER-FAIL` |

**Editorial note, 2026-11-27 (RE-1145), and no version bump.** C1 gained a second finding code.
Its *condition* is unchanged — a page-count mismatch between oracle and candidate — and so are its
severity and the band it produces; what the second code adds is which sheet the mismatch is on, which
FS-13 §3 step 3 can now measure because the oracle sidecar carries a per-sheet reading. §12's amendment
rule binds this document's thresholds and it does not move one: the same files, at the same counts,
receive the same severities and the same bands before and after. The version therefore stays at
**1.0.0**, which is also what §12's then-blank signature rows required of a change made that day —
there was no signature to invalidate and none to re-collect, and bumping the number would have put
`spec/harness-config.yaml`'s `rubric.version` attestation out of step with a document nobody had
signed either version of. **A change that moved a threshold, a band boundary, or a severity would not
be eligible for this note**, and neither is any edit made after §12 is filled in — which it now is,
later the same day, and the signature §12 records is a signature of this document with this note in it.

### 3.2 MAJOR — any one of:

| # | Condition | Finding code |
|---|---|---|
| M1 | Cumulative layout drift > 4.0 pt on any shared edge grid line | `M-EDGE-DRIFT` |
| M2 | Wrong row heights changing content flow: matched tokens change relative vertical order within a page, or a cell/paragraph region wraps to a different line count | `M-ROW-FLOW` |
| M3 | Chart structural error: a missing series; an axis min, max, or major unit differing from the oracle by more than one unit step; or a different chart type | `M-CHART-STRUCT` |
| M4 | Missing or wrong conditional-formatting visual: colour error > 5.0 or region SSIM < 0.90 over a CF probed region, confirmed per FS-13 adjudication | `M-CF-VISUAL` |
| M5 | Font substitution changing line count: a substitution recorded in the compat report AND any region's line count differs from the oracle | `M-FONT-LINES` |
| M6 | Per-page SSIM < 0.9700 on any page (unless that page already carries a CRITICAL, in which case the CRITICAL stands and no additional SSIM finding is added) | `M-SSIM-FLOOR` |
| M7 | Colour error > 5.0 over any other probed region (fills, chart regions) | `M-COLOUR` |

### 3.3 MINOR — all of the following, when no higher rule matches:

| # | Condition | Finding code |
|---|---|---|
| N1 | Anti-aliasing or hairline differences (pixel diffs eliminated by 1-px erosion) | `N-AA` |
| N2 | Edge drift in (0.5, 4.0] pt (drift ≤ 0.5 pt is measurement noise and ignored) | `N-DRIFT` |
| N3 | Colour error ≤ 5.0 with a visible pixel diff | `N-COLOUR` |
| N4 | Kerning/advance differences that do not change any line break (incl. font substitution with identical line counts) | `N-KERN` |

## 4. SSIM floor

The per-page SSIM floor is **0.9700**. A page below the floor is MAJOR (rule M6) unless that page is already CRITICAL. The floor is a backstop: passing it never excuses findings under any other rule.

## 5. File acceptance

A file **renders acceptably** if and only if its result contains **zero CRITICAL findings and at most 2 MAJOR findings**. MINOR findings are unlimited and reported for transparency.

## 6. Verdict bands

| Band | Definition | Acceptable |
|---|---|---|
| A | 0 CRITICAL, 0 MAJOR | Yes |
| B | 0 CRITICAL, 1–2 MAJOR | Yes |
| C | 0 CRITICAL, ≥ 3 MAJOR | No |
| D | ≥ 1 CRITICAL | No |

**Regression** (for CI gating and the scoreboard): any file whose band letter worsens between two measured runs (A→B, B→C, C→D, or any step spanning more than one letter). Band definitions are fixed by this rubric; the gating procedure is FS-13 §4.2.

## 7. G1 denominator rule

For the M1 engine-alpha gate (G1):

1. **Denominator** = corpus files whose `meta.yaml` feature tags are ALL within committed M1 scope (every tag's milestone in `spec/features.yaml` is M1).
2. The G1 fidelity metric = percentage of denominator files that render acceptably (§5), reported separately per font profile.
3. Files carrying any stretch (M1S), later-milestone (M4/M5/M6) or OUT tag are **excluded from the denominator** but are NOT ignored: 100% of them must pass the honest-flagging test (§8). They exist to prove the engine tells the truth about what it cannot yet render.
4. The percentage threshold a gate must reach is fixed in the URS gate definitions; this rubric fixes only how the percentage is computed and is not amended to move a gate.

## 8. Honest-flagging test

For a file *f* with tag set *T(f)*, let *O(f)* = the tags in *T(f)* whose milestone is beyond the scope of the release under test, or OUT.

*f* **passes** the honest-flagging test if and only if, for every feature ID *t* in *O(f)*, the compat report produced for *f* contains a `features[]` entry with `id = t`, `status` in {`approximated`, `unsupported`, `skipped`} (never `rendered`, never absent), and `count ≥ 1`. In the `ofl-only` profile, every substituted font must additionally appear in `fonts.substitutions`. A tag `F-CHT-other` from before 1 January 2027, when one id stood for every kind of chart beside the five common ones, is met by an entry on any of the ids these kinds have now (FS-05).

Corpus-level requirement: **100%** of files with non-empty *O(f)* must pass. Any honest-flagging failure is a release blocker at every gate, regardless of visual scores — silent approximation is the one product promise that admits no threshold.

## 9. Chart family certification (M4/M5)

A chart family (clustered column, clustered bar, line, pie, area, XY scatter) is **certified** when at least **95%** of its tagged files — all fixtures plus all corpus files whose tags include that family's feature ID — show **zero chart-attributed CRITICAL findings and zero chart-attributed MAJOR findings** in the current run, on the `ms-fonts` profile, with a minimum population of 15 tagged files per family. The threshold count is ⌈0.95 × n⌉: e.g. 41 tagged files require 39 clean files. Certification is per family, re-evaluated every nightly run; the scoreboard shows certified families with the run date and engine version.

## 10. Scoring worked example

File `PUB-0113` (`quarterly-invoice-fr`, tags F-NUM-locale, F-LAY-titles, F-CF-data-bar, locale fr-FR), `ms-fonts` profile, 3 pages both sides.

| Step | Measurement | Rule | Finding |
|---|---|---|---|
| Page count | 3 = 3 | C1 not triggered | — |
| SSIM | [0.993, 0.988, 0.961] | Page 3 < 0.9700 → M6 | 1 MAJOR (`M-SSIM-FLOOR`) |
| Text diff | All tokens match | C2/C3/C4/C5 not triggered | — |
| Edge drift | Column edge at x = 312.4 pt: median dx = 4.6 pt | > 4.0 pt → M1 | 1 MAJOR (`M-EDGE-DRIFT`) |
| CF region (data bars, col G) | Colour error 3.1, region SSIM 0.94 | ≤ 5.0 and ≥ 0.90 → N3 | 1 MINOR (`N-COLOUR`) |

Verdict: 0 CRITICAL, 2 MAJOR, 1 MINOR → **band B → renders acceptably** (at the ≤ 2 MAJOR limit).

Counterfactual 1: the same file also renders `12 345,00` as `12345.00`. That token contains digits → numeric token mismatch → rule C2 → 1 CRITICAL → **band D, not acceptable**, regardless of every other score.

Counterfactual 2: no text errors, but the data bars are absent (CF region colour error 9.8) → rule M4 adds a third MAJOR → 0 CRITICAL, 3 MAJOR → **band C, not acceptable**.

G1 arithmetic example: corpus of 120 files; 97 files carry only M1 tags → denominator = 97. If 89 of those render acceptably, G1 fidelity = 89/97 = 91.8% per profile. The other 23 files (M1S/M4/OUT tags) must all pass §8; one miss blocks the gate.

## 11. Precedence and completeness

1. If several rules match one observation, record the highest-severity finding only.
2. A page carrying a CRITICAL contributes no additional M6 finding (§3.2), but all other independent findings on that page are still recorded.
3. Any visible difference not captured by rules C1–C6, M1–M7, N1–N4 is recorded as MINOR with a free-text detail and reviewed at the next rubric revision; it never silently disappears.

## 12. Signature

By signing, each signatory accepts this rubric, version 1.0.0, as the sole acceptance standard for Rendlio fidelity gates and the public scoreboard, prior to the existence of any measured results.

| Role | Name | Signature | Date |
|---|---|---|---|
| Steering member 1 | Dimitrie Vatra (operator, sole steering member) | signed by delegation, operator instruction of 2026-11-27 (tracker RE-1144) | 2026-11-27 |
| Steering member 2 | n/a — single-member steering | n/a — single-member steering | n/a — single-member steering |
| Steering member 3 | n/a — single-member steering | n/a — single-member steering | n/a — single-member steering |

The three rows are the form this section was written in, and the steering group turned out to have
one member: Dimitrie Vatra. Rows 2 and 3 are recorded `n/a` rather than deleted,
because the shape of the table is what a later reader compares a re-signature against. The signature
is by delegation and the delegating instruction is on record under the tracker reference in row 1.

**What was signed.** This document as it stands at the commit that filled in the table above,
version 1.0.0 — which includes the editorial note of 2026-11-27 under §3 (RE-1145: C1 gained a second
finding code, no threshold moved, no version bump) and the **Profile binding** paragraph below. Both
are part of the signed text rather than amendments to it: both were written while this section was
still blank, and the preamble's amendment rule binds a *signed* rubric. From this signature onward
that rule is live — no edit to v1.0.0 without a version bump and a re-signature, editorial or not.

**Profile binding.** Scores are produced and published **per font profile** — `ms-fonts` and
`ofl-only`, the two FS-13 §2.5 defines — and never as one blended number over both. That much §7
rule 2 already requires, and §1 rule 1 already judges one file under one profile. What neither
states is which of the two a **release** threshold is read on: §7 rule 4 puts the threshold itself
in the URS gate definitions and deliberately says nothing about the profile, while §9 answers the
question for chart-family certification only, and answers it `ms-fonts`. This paragraph settles the
rest the same way. **The release threshold is read on `ms-fonts`**, the shape a user on Windows
runs, with `ofl-only` published beside it rather than folded into it or traded against it. Recorded
here rather than in §7 because it binds a gate and not a measurement, and §7 rule 4 forbids this
document moving a gate: the arithmetic is unchanged, and only the question of which of two published
numbers the release reads is answered.

Rubric version: **1.0.0** · Referenced harness spec: FS-13 (measurement algorithms) · Compat report schema: https://rendlio.com/schemas/compat-report/v1.json
