# `spec/drawing/` — the DrawingML preset geometry and text warp tables

`preset-geometries.json` is the asset FS-19 §2.1 declares normative: the preset shape definitions of
`ST_ShapeType` — adjust defaults, derived guides, text rectangle and creation paths — for all
**186 presets** the standard's own attachment defines. It is the only copy: `src/Rendlio.Layout/Rendlio.Layout.csproj` pulls this file in as an `EmbeddedResource`, so
the engine draws from these bytes with no file I/O at render time (FS-00 §3 R3) and no path to
resolve.

Reader: `src/Rendlio.Layout/PresetGeometryAsset.cs` (shape and strict parse),
`PresetGeometryTable.cs` (the embedded copy), `GeometryGuideEvaluator.cs` (the guide language),
`ShapeOutline.cs` (definition → `IrPathSeg`). Held to FS-19 §2 by `tests/Rendlio.Layout.Tests`.

`text-warps.json` is the same for the **40 warps** of `ST_TextShapeType` (FS-19 §7.7): the curves that the letters of
WordArt are laid between or stand on. It has the same source, the same rule and the same document shape, its entry is
`presetTextWarpDefinitions.xml`, SHA-256 `89640bd4…36acada`, and it was made on 2027-01-01. Its reader is the same, its embedded copy
`src/Rendlio.Layout/TextWarps.cs`, and `TextWarpTests` holds its own SHA-256.

## Provenance — a transcription, not original artwork

**This is the one asset in the tree that is derived from someone else's document**, which is why it
has an ADR and `spec/icons/cf-icons.json` does not. Every value in it is ECMA-376 Part 1's own, in a
different format.

| | |
|---|---|
| Source | ECMA-376 Part 1, 5th edition — Annex H's **informative** electronic attachment |
| Edition | the download page's *"5th edition, December 2016"*; the PDF's title page's *"ECMA-376-1:2016 … October 2016"*. Both, because they disagree |
| Archive | `ECMA-376-1_5th_edition_december_2016.zip`, SHA-256 `9d0bcad9…4d4129` |
| Attachment | `OfficeOpenXML-DrawingMLGeometries.zip`, SHA-256 `a8517838…02abf6` |
| Entry | `presetShapeDefinitions.xml`, SHA-256 `2f7c868d…7b6939` |
| Retrieved | 2026-12-03 |
| Licence footing | `docs/adr/021-preset-geometry-transcription.md` — Ecma's default copyright notice, clause (iv) |

The full digests, the download URL and the derivation rule travel **inside the file**, in its
top-level `provenance` object, so a reader of the asset does not have to find the ADR to learn where
it came from. `PresetGeometryAssetTests` holds the block's claims and holds the file's own SHA-256,
so an edit to a derived table is a red test rather than a silent divergence from the standard it
transcribes.

There is consequently **no** `vendoredAssets` entry in `spec/dependency-policy.json`: ADR-017's test
is that the vendoring machinery covers third-party *components* that ship, and this is a derived
table carrying its own provenance. ADR-021 §"Why no `spec/dependency-policy.json` row" argues it and
names the one-row remedy if review rules the other way.

## Document shape

```jsonc
{
  "assetVersion": 1,                     // the only version this reader understands
  "provenance": { … },                   // see above; scalar members are read, arrays are not
  "presets": {
    "roundRect": {                       // key is the a:prstGeom/@prst value, ordinal, exact case
      "avLst": [                         // omitted where the definition states none
        { "name": "adj", "fmla": "val 16667" }
      ],
      "gdLst": [                         // omitted where the definition states none; ORDER MATTERS
        { "name": "a",  "fmla": "pin 0 adj 50000" },
        { "name": "x1", "fmla": "*/ ss a 100000" }
      ],
      "rect": { "l": "il", "t": "il", "r": "ir", "b": "ib" },   // omitted where absent
      "pathLst": [
        {                                // w, h, fill, stroke, extrusionOk all omitted when absent
          "cmds": [
            { "c": "moveTo", "pts": ["l", "x1"] },
            { "c": "arcTo",  "pts": ["x1", "x1", "cd2", "cd4"] },
            { "c": "close",  "pts": [] }
          ]
        }
      ]
    }
  }
}
```

Unknown members are refused rather than ignored, so a typo in the transcription is a red build and
not silently dropped geometry. So is a duplicate preset key — JSON admits one and
`System.Text.Json` keeps the last, and the *source* has a duplicate of its own (see below), so this
is a shape the file could plausibly acquire.

- **`gdLst` order is meaningful and is preserved.** §20.1.9.11's note: *"the order in which guides
  are specified determines the order in which their values are calculated. For instance it is not
  possible to specify a guide that uses another guides result when that guide has not yet been
  calculated."* The evaluator is a single left-to-right pass, and a guide that references a later one
  refuses the shape rather than being resolved by a second sweep.
- **`pts` is the command's arguments in the standard's own order**: `moveTo` and `lnTo` one `x,y`
  pair, `quadBezTo` two, `cubicBezTo` three, `arcTo` the four attributes `CT_Path2DArcTo` declares
  (`wR hR stAng swAng`), `close` none. Every argument is the *text* the definition wrote, because
  `ST_AdjCoordinate` and `ST_AdjAngle` are each a union of a number and a guide name and only the
  evaluator can tell which one a token is.
- **An omitted attribute means the standard's default**, applied by the reader and not written here:
  `@fill` `norm`, `@stroke` `true`, `@extrusionOk` `true` (ADR-021), `@w`/`@h` absent (the shape
  space, FS-19 §2.3 rule 3). This is what keeps the file a function of the source alone, and therefore what makes
  the digest worth pinning.
- **`ahLst` and `cxnLst` are the only two children dropped** (FS-19 §2.1): an adjust handle is an
  editing affordance and a connection site is FS-19 §8's, read off the shape rather than off the
  preset.

## Coordinate spaces

Two, and the distinction is the standard's own — §20.1.9.9's note: *"the transform coordinate system
is different from a path coordinate system as it is per shape instead of per path within the
shape."*

- **The shape space** is what the guides live in. Its `w` and `h` are the frame box's width and
  height. Excel counts it in EMU (FS-19 §2.3 rule 3); a preset states no length, so this engine evaluates
  one **in points** (FS-00 §6) and a coordinate comes out of the evaluator already in points. `l`/`t` are 0, `r` is `w`, `b` is `h`, +y is downward.
- **The path space** is a path's own `@w` × `@h`, mapped linearly onto the same box. A path that
  declares neither is read in the shape space (FS-19 §2.3 rule 3).

Angles are 60000ths of a degree everywhere, positive clockwise (§20.1.10.3), and every one of them
goes through `Rendlio.Layout.DegreeTrig` rather than `Math.Sin` (FS-19 §2.3 rule 8): `libm` differs
across platforms and a preset's outline must not.

## What the source turned out to be missing

Recorded here as well as in ADR-021 and FS-19, because a reader comparing this file to the
attachment will otherwise find these and suspect the transcription.

- **`upArrow` has no definition.** It is a member of `ST_ShapeType` and the attachment declares 187
  children for 187 enumeration members, omitting it and declaring **`upDownArrow` twice** with
  byte-identical content. The key is absent here, and `PresetGeometryTable` draws the arrow Excel was measured to
  draw. FS-19 §2.2.
- **Four built-in guides the definitions reference are absent from the standard's own table**
  (§20.1.10.76): `wd32` (used 51 times), `hd10` (twice), `wd12` (once) and `hd12` (never). They are
  implemented as `wdN = w/N` and `hdN = h/N`, extending the stated naming scheme. FS-19 **OPEN-28**.
- **Three definitions have a guide with a value too many**: `circularArrow`, `leftCircularArrow` and
  `leftRightCircularArrow` write `+-` with four. They stand here as the attachment has them; the fourth counts for
  nothing (FS-19 §2.3).
- **Five state no text rectangle**: `line`, `lineInv`, `chartPlus`, `chartStar` and `chartX`. FS-19 §7.1 says where their
  text stands.
- **Sixteen presets refuse at an adjust value their own `pin` admits**, because the definition's
  guide chain divides by zero or reaches `at2 0 0` there. All of them draw at their own defaults. FS-19 §2.3 rule 7 has
  the list and the disposition, and `ShapeOutlineTests` holds it.

## Re-taking the transcription

The rule in ADR-021 §Decision item 2 is total, so the file can be re-derived from the attachment by
anyone. What a re-transcription must move, in one commit:

1. `spec/drawing/preset-geometries.json` itself;
2. `provenance.sourceSha256` (and the archive/attachment digests, if the edition changed);
3. `PresetGeometryAssetTests.AssetDigest` and `SourceDigest`;
4. the digests in ADR-021's source table and in this README;
5. FS-19's head note, if the edition moved.

The script that did it the first time is deliberately **not** committed (ADR-021 item 3): what is
committed is the artefact and the rule, so the check is a re-derivation and a comparison rather than
a re-run of this repository's own code.
