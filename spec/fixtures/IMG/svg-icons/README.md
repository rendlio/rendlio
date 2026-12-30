# IMG/svg-icons

**Exercises:** FS-01 §2.1.1's vector path (RE-1254) — an SVG picture in the shape desktop Excel
writes one, its `asvg:svgBlip` read beside the PNG fallback blip, its SVG part admitted to
`WorkbookModel.Media` as the codec `svg`, and layer 7 drawing the translator's paths into the anchor
rectangle instead of the blip. Every picture here is carried exactly, so every frame holds path
operators and **`images[]` is empty** — the pin that the vector path won.

**Registered under:** `F-IMG-svg` (FS-01 — "SVG pictures translated to IR paths (vector)"), beside
`IMG/svg-fallback`, which is the not-carried path.

## Intent

Five pictures, one construct of FS-01 §2.1.1's census each — so a failing frame names its construct:

| # | `cNvPr/@name` | SVG part | construct | what is drawn |
|---|---|---|---|---|
| a | `Theme Leaf` | `image2.svg` | two `MsftOfcThm_*` hooks a `<style>` block declares, each declaring magenta `#FF00FF` | the leaf in the theme's `accent1` and its vein in `accent2` under `lumMod 60`/`lumOff 40` — never magenta |
| b | `Group Steps` | `image3.svg` | a `g` with `translate(8 8)` holding a `g` with `matrix(0.8 0 0 0.8 0 0)` | the staircase, both transforms flattened into the coordinates |
| c | `Badge Shapes` | `image4.svg` | `rect` with `rx="12"`, `circle`, `ellipse` | the corner arcs and both conics as cubics, by §2.1.1's arc rule |
| d | `Dashed Frame` | `image5.svg` | `stroke-dasharray="12 4 4 4"` with `stroke-dashoffset="16"`, `stroke-miterlimit="10"` | the offset lands on the array's second entry boundary — an even one — so the array rotates to `4 4 12 4` and stays exact |
| e | `Even-Odd Ring` | `image6.svg` | `fill-opacity="0.5"` with `fill-rule="evenodd"` | one path, two concentric subpaths, the hole left open, alpha `0x80` |

The roots carry `overflow="hidden"` and `viewBox="0 0 96 96"`, and picture a's paths carry the inert
stroke attributes Office writes on a path that strokes nothing — `stroke="none"`,
`stroke-miterlimit="4"`, `stroke-dasharray=""`, `stroke-dashoffset="1"` — because that is what a
real part looks like to the translator, and none of them may cost the picture its grade.

**Every SVG here was written for this fixture** — simple geometric icons, named in the table above.
None is an extract from Microsoft's icon set or anybody else's: the clean-room line ADR-020 draws for
the translator.

## The markup is Excel's

Each picture is a `oneCellAnchor` from `col=2n row=0` with `xdr:ext` one inch square (914 400 EMU,
72 pt), and its blip has the shape a desktop Excel save of a real template carries:

```xml
<xdr:blipFill>
  <a:blip r:embed="rId1">
    <a:extLst>
      <a:ext uri="{28A0092B-C50C-407E-A947-70E740481C1C}"><a14:useLocalDpi … val="0"/></a:ext>
      <a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}"><asvg:svgBlip … r:embed="rId2"/></a:ext>
    </a:extLst>
  </a:blip>
  <a:stretch><a:fillRect/></a:stretch>
</xdr:blipFill>
```

`[Content_Types].xml` declares the SVG parts by a `Default` for the `svg` extension
(`image/svg+xml`), as Excel does. All five pictures name the **same** PNG fallback part — two
pictures whose rasterisations coincide share one part, which is what Office writes — and each names
its own SVG part.

## The page

No `cols` are stated, so every column is the default one of the grid font Calibri 11, **52.08 pt** on
paper (FS-03 §2.3), and every row one line of it, **14.52 pt** (§3.2). Picture *n* (0-based) has
`frameRect` `(104.16n, 0, 72, 72)` in sheet points and covers two columns and five rows; the printed
rectangle is **`A1:J5`**, 520.8 × 72.6 pt. A US Letter portrait page with §5.4's Normal margins holds nine
of the ten columns, so column J is a **second page** and picture e, which stands over I and J, is cut by
the break. The content block begins at **(50.4, 54)** on both pages.

| # | page rectangle (pt) | clip around it |
|---|---|---|
| a | (50.4, 54, 72, 72) | page 1's content block ∩ the body, (50.4, 54, 468.72, 72.6) |
| b | (154.56, 54, 72, 72) | the same |
| c | (258.72, 54, 72, 72) | the same |
| d | (362.88, 54, 72, 72) | the same |
| e | (467.04, 54, 72, 72), and on page 2 the same rectangle 468.72 pt further left, (−1.68, 54, 72, 72) | the same, and page 2's, (50.4, 54, 52.08, 72.6) |

Each frame is a `save`/`clipRect(block ∩ body)`/…/`restore` of the layer's own, and inside it the
translator's `save`/`clipRect(frame)`/…/`restore` — §2.1.1's unconditional frame clip. The viewBox
maps onto the frame at a uniform 0.75 (`xMidYMid meet`, 96 user units into 72 pt), so picture d's
stroke is 6 × 0.75 = **4.5 pt** and its dash `[3, 3, 9, 3]`.

**The colours.** The theme is `CHT/`'s render theme (`ChartFixtures.RenderTheme`): `accent1`
`4472C4`, `accent2` `ED7D31`. Picture a's leaf is therefore `4472C4` and its vein `accent2` under
§6.7.2's `L' = L·0.6 + 0.4`, **`F4B183`**; b `2E7D32` and `1B5E20`; c `FFC107` and `6D4C41`; d
`C62828`; e `1565C0` at alpha `0x80`. Magenta appears in no op.

## The parts — every byte hand-written

Generated by `tests/Rendlio.Ooxml.Tests/ImageFixtures.Svg.cs` (`SvgPackage`), packed **stored** with
every entry dated 1980-01-01, so the committed bytes are a pure function of that file (FS-00 §3 R4).

- **`xl/media/image1.png`** — 72 bytes, `SolidPng(0xFF00FF)`: the signature, `IHDR` 1 × 1 truecolour,
  one `IDAT` holding a zlib stream of one stored deflate block over one scanline (`00 FF 00 FF`), and
  `IEND`; the framing and CRCs are `LayoutFixtures.Png(uint, uint, byte, byte[])`'s. Magenta — the
  colour every hook in picture a declares — so a page showing it in any frame drew a fallback or
  painted a hook the colour its file declares. SHA-256
  `ef7980db1d9cb1df7952705e6c380fd8be0d435e16bf50e9d496bc33fd24636d`.
- **`xl/media/image2.svg` … `image6.svg`** — 854, 380, 319, 360 and 415 bytes of UTF-8, the five SVGs
  of the table above (`ThemeLeafSvg`, `GroupStepsSvg`, `BadgeShapesSvg`, `DashedFrameSvg`,
  `EvenOddRingSvg`). SHA-256 in order:
  `00f75d7c36f0f2770a79c15e4fd144d940633abac9745528ef42c0d0e68a37cd`,
  `49866a1d2e6ba24edf6903c4aca9613990ec9ed4696ce5ec64b562b6bcfb0aa8`,
  `6b6a8ad7e299a243fd6158c1777fc5ef4e9ef8230909b6c3ae28f9869ee8b506`,
  `bc4cf3bbc65bfe7ea1fe6a522222a849085d23a96f3145103eebc01c13a87ded`,
  `c0c4c70e844a6ee118332eeb5a98c07f878db9c4d3d158cd79e48c62160a9532`.

The package also holds `xl/theme/theme1.xml` — the schema-complete theme `CHT/`'s render fixtures
carry, which desktop Excel opens; FS-01 §2.1.1's theme-hook rule needs a colour scheme to resolve
against, and with none every hook here would take the rule's graded fall-through instead — and a
minimal `xl/styles.xml` (one Calibri 11 font), one worksheet with no cells, one drawing and its
relationships (`rId1` the PNG, `rId2`…`rId6` the SVGs).

## Excel verdict

**`opens`** — observed by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20430**, recorded as this fixture's row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json):
the package loaded with no repair prompt. That is a load observation and nothing more — no geometry
or colour here is read off Excel; the rules are FS-01 §2.1.1's, and the probe record behind them is
the unpublished oracle-probe record FS-01-svg-pictures.

## Report

A conversion — deterministic, unlicensed — writes **no** `F-IMG-svg` entry: all five pictures are
`rendered`, which FS-09 §3 drops from a conversion's report. No W41xx, no `F-IMG-picture`, and no
`F-IMG-transcode` for the SVG parts — §2.1's graph stage says nothing about an SVG part an anchored
picture embeds. The file's own rows reach exit **0**; W9001's evaluation notice and W5002's metric
substitution sit beside them on an unlicensed run, and one **W4212** (info) for the picture the break cuts. A diagnose writes `F-IMG-svg` `rendered` count
**5**, one per picture, located `(Icons, A1, "Theme Leaf")` … `(Icons, I1, "Even-Odd Ring")`.

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of the committed bytes, is its own canonical form, and validates (FS-08 §6, §7).
- `tests/Rendlio.Engine.Tests/SvgPicturesConversionTests` — through `ConversionEngine.Convert`: path
  operators inside every icon rectangle and no image XObject in the PDF; the 150 dpi PNG's colours at
  the device pixels the rectangles above put them at, on both pages, and no magenta in page 1's; two runs
  byte-identical; the same bytes under `de-DE` and `tr-TR`; both verbs' rows.
- `tests/Rendlio.Ooxml.Tests/SvgPictureFixtureTests` — the committed bytes are the generator's, every
  part is where this README says, and the reader puts each picture's `asvg:svgBlip` on its frame.

## Expectation at this milestone

Nothing here waits on anything: every construct the five pictures carry is in §2.1.1's `rendered`
table. The golden moves only if that table, the arc rule or the IR's canonical form does.
