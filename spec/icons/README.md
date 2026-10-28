# `spec/icons/` — the conditional-formatting icon glyphs

`cf-icons.json` is the asset FS-04 §5.10 declares normative: *"Glyph geometry is normative in the
bundled asset `spec/icons/cf-icons.json` (per icon id: 1×1 viewBox, list of `{fillRgba, path}`
rendered as IR FillPath ops)."* It carries the geometry of all 51 glyphs and the membership of all
20 built-in sets, and it is the only copy — `src/Rendlio.Layout/Rendlio.Layout.csproj` pulls this
file in as an `EmbeddedResource`, so the engine renders from these bytes with no file I/O at render
time (FS-00 §3 R3) and no path to resolve.

Reader: `src/Rendlio.Layout/CfIconAsset.cs` (shape), `CfIconPathParser.cs` (paths),
`CfIcons.cs` (the embedded copy). Held to FS-04 §5.10 by `tests/Rendlio.Layout.Tests`.

## Provenance — original artwork, clean room

Every path in this file was authored in this repository from the plain meaning of the icon id.
Nothing was traced, imported, decompiled or eyeball-copied from Microsoft Excel or from any other
spreadsheet renderer, and no non-permissive source was consulted (CONTRIBUTING.md hard rule 1;
`docs/DEVELOPMENT.md` §5). Consequently there is **no** `vendoredAssets` entry in
`spec/dependency-policy.json` and no ADR: the licence gate's vendoring machinery exists for
third-party components that ship, and this is not one.

The artwork is therefore *our* rendering of each id, not a reproduction of Excel's. FS-04 states no
glyph shapes and no glyph colours anywhere, so nothing here is inferred from Excel behaviour — but
the gap is real and is recorded rather than left implicit: **FS-04 OPEN-13** carries the
shape-and-colour calibration task, alongside Open 7's size and placement calibration, for the FS-13
oracle rig.

## Document shape

```jsonc
{
  "assetVersion": 1,                    // the only version this reader understands
  "viewBox": { "w": 1, "h": 1 },        // FS-04 §5.10's 1×1 box; the reader refuses anything else
  "icons": [                            // ascending ordinal order of `id`, no duplicates
    {
      "id": "arrow-up-green",           // lowercase letters, digits, single interior hyphens
      "layers": [                       // painted first to last; a later layer draws over an earlier one
        { "fillRgba": "#008a3eff", "path": "M 0.5 0.06 L 0.84 0.44 … Z" }
      ]
    }
  ],
  "sets": [                             // FS-04 §5.10's table order; names unique, ordinal
    { "name": "3Arrows", "icons": ["arrow-down-red", "arrow-side-yellow", "arrow-up-green"] }
  ]
}
```

Unknown members are refused rather than ignored, so a typo in a hand-authored asset is a red build
and not silently dropped geometry.

- **`fillRgba`** is FS-08 §4's canonical colour form, `#rrggbbaa`, in the exact lowercase spelling
  `IrColor.ToHex` writes. `#00FF00FF` is refused even though it parses: one colour, one spelling.
- **`path`** is the IR's own path language (FS-08 §3.1) written as text — `M` (2 arguments), `L`
  (2), `C` (6), `Z` (0), absolute, uppercase. It is deliberately **not** SVG: relative commands,
  arcs, quadratics, implicit repetition of the previous command, exponents and elided leading zeros
  (`.5`) are all refused, because each of them turns an authoring slip into a different picture
  rather than an error. Separators are spaces and/or commas.
- **`sets[].icons`** is threshold order, lowest → highest. FS-04 §5.10's `idx` indexes this list
  directly, and `reverse=1` reads it backwards without touching the thresholds.

## Coordinate space

Coordinates are the unit box `[0, 1] × [0, 1]` with the origin **top-left and +y downward**
(FS-00 §6) — so an "up" arrow points toward `y = 0`. Every coordinate must lie in `0…1`; the reader
refuses one that does not, because a path outside the box is valid IR that would draw over the
neighbouring cell once the paint site scales it.

`CfIcon.ToFillPathOps(IrRect box)` performs that scale and nothing else. Where the box goes and how
big it is are FS-04 §5.10's rendering paragraph (`side = min(12 pt, cellHeight − 1.5 pt)`, vertically
centred, 1.5 pt leading inset) and belong to the evaluation front, not to this asset.

Fill rule is **nonzero** for every layer, and is not a field. The artwork is layered
painter's-algorithm rather than winding-rule: no glyph relies on a subpath punching a hole through
another one, so the two rules cannot disagree about any path here. A glyph that reads as "empty"
(`star-empty`, `bars-0`, `quarter-0`, `boxes-0`) is drawn in the light tone rather than as an
unfilled outline — `fillPath` has no stroke, and the cell background is whatever the workbook and
the other CF rules made it, so an outline would be a hole onto an unknown colour.

## Palette

The asset's own sRGB constants, chosen so each glyph reads as its name at 12 pt. These are not
Excel's values and are not claimed to be (see OPEN-13 above). `CfIconAssetTests` pins the list, so a
fifty-second near-red cannot appear without the palette being reconsidered.

| token | sRGB | `fillRgba` | used by |
|---|---|---|---|
| red | 192, 0, 0 | `#c00000ff` | the "bad" end of every signal set |
| lightRed | 232, 124, 108 | `#e87c6cff` | `circle-lightred`, the third step of `4RedToBlack` |
| yellow | 240, 176, 0 | `#f0b000ff` | the middle of every signal set |
| green | 0, 138, 62 | `#008a3eff` | the "good" end of every signal set |
| black | 38, 38, 38 | `#262626ff` | `circle-black` |
| grayDark | 89, 89, 89 | `#595959ff` | the "on" tone of the rating families; flag poles; light rims |
| gray | 128, 128, 128 | `#808080ff` | the whole `*Gray` arrow family, `circle-gray` |
| grayLight | 166, 166, 166 | `#a6a6a6ff` | the "off" tone of the rating families |
| white | 255, 255, 255 | `#ffffffff` | the knockout symbol inside a circled glyph |

Every layer is opaque. A translucent glyph would blend with whatever the cell fill under it happens
to be — including a colour-scale fill the same rule pass just computed — so its colour would depend
on the data rather than on the asset.

`grayLight` is 166 rather than a lighter value because at 191 the "empty" glyphs
(`bars-0`, `boxes-0`, `quarter-0`, `star-empty`) all but vanished against a mid-gray cell fill on
the contact sheet, while the contrast against `grayDark` remains an obvious two steps.

## Construction

Common conventions, so the geometry can be re-derived rather than only re-read:

- Nominal margin 0.05–0.06 on each side; the largest glyphs (rimmed lights) go to 0.03.
- Circles are the standard four-cubic approximation, control offset `κ·r` with `κ = 0.5523`.
  Radii used: 0.44 (plain discs, quarter pies), 0.47/0.36 (a rimmed light's rim and body),
  0.115 and 0.0759 (the exclamation dot, plain and circled).
- Arrows are one closed polygon: a triangular head plus a rectangular shaft. The two 45° arrows are
  a head triangle plus a band of half-width 0.10 along the diagonal.
- The plain symbols (`3Symbols2`) fill the box; the circled ones (`3Symbols`) are the same shapes
  scaled about the centre by 0.65–0.66 so they sit inside the r = 0.44 disc, painted white over it.
- The rating families all ramp `grayLight` → `grayDark` over four positions: `bars-*` is a
  four-bar staircase, `boxes-*` a 2×2 grid filled in reading order, `quarter-*` a pie filled
  clockwise from twelve o'clock, and `star-half` a full light star with its left half over-painted.
- Only two glyphs are deliberately narrower than half their box, and both are bars by name:
  `dash-yellow` and `exclaim-yellow`.

## Looking at it

`CfIconContactSheetTests` writes `artifacts/cf-icons/contact-sheet.html` on every run — all 51
glyphs at FS-04 §5.10's own icon size (12 pt = 16 px at 96 dpi) on white and on a mid-gray cell
fill, the same glyphs at 64 px, and each of the 20 sets in threshold order. It is drawn from the
`IrFillPathOp`s the loader produces, so it shows what the engine would paint rather than what the
JSON says. Open it after changing any path: the suite can check that a glyph parses, validates and
stays in its box, but only a person can check that `flag-red` looks like a red flag.
