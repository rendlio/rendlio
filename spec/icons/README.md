# `spec/icons/` — the conditional-formatting icon glyphs

`cf-icons.json` is the asset FS-04 §5.10 declares normative: *"Glyph geometry is normative in the
bundled asset `spec/icons/cf-icons.json` (per icon id: 1×1 viewBox, list of `{fillRgba, path}`
rendered as IR FillPath ops)."* It carries the geometry of all 51 glyphs and the membership of all
20 built-in sets, and it is the only copy — `src/Rendlio.Layout/Rendlio.Layout.csproj` pulls this
file in as an `EmbeddedResource`, so the engine renders from these bytes with no file I/O at render
time (FS-00 §3 R3) and no path to resolve.

Reader: `src/Rendlio.Layout/CfIconAsset.cs` (shape), `CfIconPathParser.cs` (paths),
`CfIcons.cs` (the embedded copy). Held to FS-04 §5.10 by `tests/Rendlio.Layout.Tests`.

## Provenance

Every outline in this file is a figure constructed for this repository: polygons and circles on a grid
of 24, described under *Construction*. No picture of Microsoft Excel's or of any other product is in it,
none was traced, and no non-permissive source was consulted (`docs/DEVELOPMENT.md` §5). Consequently
there is **no** `vendoredAssets` entry in `spec/dependency-policy.json` and no ADR: the licence gate's
vendoring machinery exists for third-party components that ship, and this is not one.

What the figures are measured against is Excel's printed page. On 2026-12-29 `CF/icon-sets-all` was
exported from Excel (build 16.0.20625), the colour of each glyph's rim and body was read from that page,
and the figures were given its proportions, so that a workbook's icons say the same on both pages
(FS-04 Open 15, resolved). Excel writes three sets in the x14 half of a rule alone — `3Triangles`,
`3Stars`, `5Boxes`. They were not on that page; on 2026-12-31 their colours and proportions were read the
same way from Excel's export of rules that have them (`CF/icon-sets-newer`).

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
big it is are FS-04 §5.10's rendering paragraph (a square of the font size and 1 pt, placed by the
cell's vertical alignment) and belong to the engine, not to this asset.

Fill rule is **nonzero** for every layer, and is not a field. The artwork is layered
painter's-algorithm rather than winding-rule: no glyph relies on a subpath punching a hole through
another one, so the two rules cannot disagree about any path here. A glyph that reads as "empty"
(`star-empty`, `bars-0`, `quarter-0`, `boxes-0`) has a white or a gray body rather than being an
unfilled outline — `fillPath` has no stroke, and the cell background is whatever the workbook and
the other CF rules made it, so an outline would be a hole onto an unknown colour.

## Palette

`CfIconAssetTests` pins the list, so another near-red cannot appear without the palette being
reconsidered. A pair is a glyph's body and its rim.

| token | body | rim | used by |
|---|---|---|---|
| red | `#d65532ff` | `#9e381cff` | the "bad" end of every signal set |
| cross red | `#d86344ff` | `#ac4226ff` | `cross-red` |
| light red | `#edb2a3ff` | `#b9877aff` | `circle-lightred`, the third step of `4RedToBlack` |
| yellow | `#eac282ff` | `#a4802bff` | the middle of every signal set; the stars, and the half of one, that are on |
| exclamation yellow | `#edc87eff` | `#a4802bff` | `exclaim-yellow` |
| green | `#68a490ff` | `#326f5bff` | the "good" end of every signal set |
| tick green | `#76a797ff` | `#38705dff` | `check-green` |
| blue | `#4a7db1ff` | `#335f8cff` | the bars and the boxes that are on |
| gray | `#b3b3b3ff` | `#727272ff` | the bars and the boxes that are off; flag poles and stars that are off (the rim) |
| gray disc | `#b1b1b1ff` | `#7b7b7bff` | `circle-gray` |
| gray arrow | `#808080ff` | `#646262ff` | the whole `*Gray` arrow family |
| black | `#505050ff` | `#303030ff` | `circle-black`, the housings of `light-*`, the quarters |
| white | `#ffffffff` | | the symbol inside a circled glyph, the open part of a quarter, a star that is off |

Every layer is opaque. A translucent glyph would blend with whatever the cell fill under it happens
to be — including a colour-scale fill the same rule pass just computed — so its colour would depend
on the data rather than on the asset.

## Construction

Common conventions, so the geometry can be re-derived rather than only re-read. Lengths are in units of
the 24 × 24 grid.

- **Rim and body.** A glyph is its outline filled in the rim's colour, and the same figure with every
  side moved one unit inwards filled in the body's.
- **Discs** have a radius of 11, their bodies of 10, in the standard four-cubic approximation with
  `κ = 0.5523`.
- **Arrows** are one polygon: a pointed head with cut barbs over a shaft 6 wide. The four straight ones
  are one figure turned by quarter turns; the two inclined ones are one figure and its mirror image.
- **Lights** are a square housing with rounded corners and a disc of radius 7 in it.
- **Flags** are a pole 2 wide and a rimmed triangle beside it.
- **Symbols**: `cross-*` is two crossed bands, `check-*` one band with a bend, `exclaim-*` a tapered bar
  over a disc. The circled ones are smaller, white, and lie on a disc.
- **Bars** are four rimmed bars in a staircase that share their edges; the ones that are off are drawn
  first, so that a shared edge is the blue one's.
- **Quarters** are a black disc with a white one inside it and a black sector from twelve o'clock.
- **Boxes** are four rimmed squares with cut corners that overlap by a rim. They fill from the lower left to
  the lower right, the upper left and the upper right; the ones that are off are drawn first.
- **Stars** have five points, the upper two arms level. Half a star is the empty one with the left half of the
  full one over it.
- **Triangles** are 22 wide and 14 high with their tips and corners cut, and the **dash** is a rimmed bar of
  22 by 8.

## Looking at it

`CfIconContactSheetTests` writes `artifacts/cf-icons/contact-sheet.html` on every run — all 51
glyphs at FS-04 §5.10's own icon size (12 pt = 16 px at 96 dpi) on white and on a mid-gray cell
fill, the same glyphs at 64 px, and each of the 20 sets in threshold order. It is drawn from the
`IrFillPathOp`s the loader produces, so it shows what the engine would paint rather than what the
JSON says. Open it after changing any path: the suite can check that a glyph parses, validates and
stays in its box, but only a person can check that `flag-red` looks like a red flag.
