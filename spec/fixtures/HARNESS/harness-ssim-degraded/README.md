# HARNESS/harness-ssim-degraded

**Exercises:** SSIM floor — FS-13 §Fixtures row 9.
**Owning FS section:** FS-13 §3 step 4 (global SSIM), docs/RUBRIC.md §3.2 M6, §4 (the 0.9700
floor), §6 (band B).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

RUBRIC §4 calls the per-page SSIM floor "a backstop": the rule that catches a visual difference no
other rule has a name for. This fixture is the file that trips it — and only it. The text layer is
identical token for token, nothing has drifted, no probed region exists, so a pipeline that reports
anything here other than `M-SSIM-FLOOR` is reporting something it invented.

FS-13 §Fixtures row 9 asks for "a blurred page, SSIM ≈ 0.95". A PDF cannot state a Gaussian blur,
and a candidate carrying a pre-blurred *image* would have no text layer at all — which FS-13 §3 step
5c would report as `C-GARBLED` ("an empty extraction where the oracle has text in the same region"),
turning an SSIM fixture into a garble fixture. So the pair states the **limit** a blur converges to:
a high-frequency field in the oracle, replaced in the candidate by its own local mean. That is
exactly what an infinitely-wide box blur of that field produces, it is authorable in PDF, and — unlike
a Gaussian — its SSIM is predictable in closed form.

## The pair

Both halves are the shared front page. Below the text, at the same place in both, sits a
220 × 110 pt field with its top-left corner at (72, 240) pt:

| generator parameter | value |
|---|---|
| field left, top | 72.0, 240.0 pt (top-left origin) |
| field width, height | 220.0 × 110.0 pt |
| oracle content | 55 vertical black stripes, **period 4.0 pt, ink 2.0 pt** — 50 % coverage exactly |
| candidate content | one rectangle, sRGB **(128, 128, 128)** — the field's own mean |
| painting | `re … f` fills, never stroked |

The period is chosen so that **every** 11 px SSIM window spans at least one whole stripe period:
4.0 pt is 8.33 px at 150 dpi, and 8.33 < 11. There is no window position anywhere in the field where
the oracle looks flat, which is what makes the bound below hold uniformly rather than on average.

**The stripes are fills, not strokes.** FS-13 §3 step 4 builds its table masks from "horizontal/
vertical **stroked** path segments longer than 36 pt". These are filled rectangles and the content
stream contains no stroking operator at all, so the field is not a table mask — and with no workbook
there is no chart or CF probe either. RUBRIC §2's list of probed regions is closed, and this field
is on none of it, which is why `M-COLOUR` is forbidden.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `majorCodes` `["M-SSIM-FLOOR"]` | RUBRIC §3.2 M6 / §4: the page is below 0.9700, derived below. |
| `ssimPerPage` `[{1, atMost 0.96}]` | The derivation below gives ≤ 0.9529 under the Gaussian window the FS pins; 0.96 is that with headroom for the anti-aliasing of the stripe edges, which can only raise the value and cannot raise it far. Stated as a bound rather than a point value because the point value is a measurement and no measurement exists yet — the rasteriser lands with the pipeline, not with this fixture. |
| `forbiddenCodes` `C-TEXT-MISSING` / `C-TEXT-EXTRA` | The text layer is byte-identical between the two halves: the same twelve runs at the same twelve positions. |
| `forbiddenCodes` `M-EDGE-DRIFT` | Every matched pair has `dx = dy = 0`, and the media boxes agree. |
| `forbiddenCodes` `M-COLOUR` | RUBRIC §2's "probed region" is a closed list — text region, table mask, chart frame, CF range — and the field is on none of it. A region metric that fired here would be inventing a region. |
| `criticalCodes` `[]` | No rule of RUBRIC §3.1 has an observation. |
| `verdict` band B, acceptable | RUBRIC §6: 0 CRITICAL, 1 MAJOR. RUBRIC §5. |

### Where 0.95 comes from

FS-13 §3 step 4 pins an 11 × 11 **Gaussian** window at σ = 1.5, so the statistics below are the
Gaussian-weighted ones, not the unweighted ones a uniform window would give. The stripes are vertical
and the field is uniform down its height, so only the horizontal marginal of the kernel matters and
the weighting reduces to one dimension.

- At 150 dpi the page is 1275 × 1650 px, so an 11 × 11 window at stride 1 has
  **(1275 − 10) × (1650 − 10) = 2 074 600** positions.
- The field is 458.33 × 229.17 px, so **(458.33 − 10) × (229.17 − 10) ≈ 98 262** windows lie wholly
  inside it — a fraction **f ≈ 0.04736**.
- Inside the field the candidate is flat, so `σy = 0` and `σxy = 0`, and SSIM collapses to
  `luminance × C₂/(σx² + C₂)` with `C₂ = (0.03 × 255)² = 58.52`.
- The **best case for the oracle** — the window position that looks flattest, and so scores highest —
  is one centred on a stripe, where the nearest opposite ink is 2.083 px away (half of the 4.167 px
  ink width). With σ = 1.5 px that leaves `2 × (1 − Φ(2.083 / 1.5)) ≈ 0.165` of the weight on the
  other colour, so the weighted `σx² ≈ 255² × 0.165 × 0.835 ≈ 8 960` and the second factor is
  **≈ 0.0065**. Centred on white the luminance factor is ≈ 0.883 and centred on black ≈ 0.594, so the
  worst (highest) in-field window scores **≈ 0.0057**.
- Every window outside the field sees two identical rasters and scores exactly 1. So the mean is
  **at most** `(1 − 0.04736) × 1 + 0.04736 × 0.0057 ≈ 0.9529`.

An unweighted window would give a smaller number still — over a 4 pt period an 11 px window is
between 38 % and 62 % black, so `σx² ≥ 255² × 0.2356 ≈ 15 300` and the factor is ≤ 0.0039 — but the
FS names the Gaussian, so the Gaussian is what the bound is stated for. The conclusion is the same
either way and survives with room.

That is a proof of the floor breach, and it also explains the field's size: at 220 × 110 pt roughly
5 % of the page's window positions are destroyed, and 1 − 0.05 is where FS-13's "≈ 0.95" comes from.
A larger field would push the value lower and a smaller one would leave the floor intact; the
fixture is sized to sit where the FS says it sits.

## Provenance

Synthetic, per FS-13 §Fixtures. Nothing was measured from Excel and nothing was measured from a
rasteriser: the number above is derived from the SSIM definition in FS-13 §3 step 4 (11 × 11 Gaussian
window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, stride 1, no downsampling) applied to two images this
fixture states exactly. Writing it from a measurement would have meant writing it from an
implementation's output, which `../README.md` §3 forbids and which would make the fixture agree with
whatever the pipeline happened to do.

The 50 % coverage is exact rather than approximate: 55 stripes of 2.0 pt over a 220 pt field is
110 pt of ink, and sRGB (128, 128, 128) has grayscale `Y = 0.299·128 + 0.587·128 + 0.114·128 = 128`
against the field's mean of 127.5 — half a level apart, which is the closest an 8-bit fill can get.
