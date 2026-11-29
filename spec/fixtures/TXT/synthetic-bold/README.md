# `TXT/synthetic-bold`

**Exercises** — FS-06 §14.1: a family whose only face is Regular is asked for in **Bold**, so §1's
style preference order returns the Regular face and both FS-07 back-ends embolden its outlines
rather than drawing the request away. Until RE-1150 this workbook rendered in plain Regular with
nothing on the page to show that bold had been asked for.

**Feature ids** — `F-TXT-synthetic-style`, `F-TXT-resolution`, `F-TXT-fonts-dir`.

**Warning codes** — `W5009` (info).

The `F-TXT-synthetic-style` occurrence is `approximated`, not `rendered`: the text **is** drawn, and
it is drawn with a documented deviation, because a stroked outline is not the weight a type designer
drew (FS-09 §3). The occurrence is visible under `--diagnose` only for the `rendered` entries beside
it — FS-09 §3's convert-mode filter drops `rendered` from a conversion report — so the suites below
build their reports in Diagnose mode and assert the pipeline rather than the filter.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, three cells of `0123456789`, whose style records name `Rendlio Fixture Sans` in Regular (`A1`), in Bold at 11 pt (`A2`) and in Bold at 24 pt (`A3`) |
| `fonts/RendlioFixtureSans-Outlined-Regular.ttf` | the family the workbook asks for — **Regular only**, so the Bold cells have no face to match |

**Why two sizes and not one.** FS-06 §14.1 makes the emboldening pen `sizePt / 32`, so `A2` wants
0.34375 pt of stroke and `A3` wants 0.75 pt. One cell cannot tell that rule apart from a fixed
width, or from a width taken off something other than the run's own size; two cells at a 1 : 2.18
ratio can, and that is the whole reason `A3` exists.

**Why digits and not letters.** The face this generator writes covers `.notdef` and the ten digits
and nothing else (`TextFixtures.DefaultCoverage`), so a cell of letters would be ten `.notdef`
boxes. A fixture whose subject is ink cannot be spelled in glyphs the face does not have.

**Why this face has outlines when its `TXT/resolve-fonts-dir` sibling does not.** Every other
fixture face in this tree draws nothing — `glyf` is empty and `loca` is all zeroes — because nothing
about FS-06 §1 turns on an outline: a non-zero glyph id is what §6.4 and §10 read as "covered". §14
is the first rule that needs ink, because an emboldening is a stroke laid over a filled outline and
an oblique is a shear of one. A face with nothing to draw renders this workbook to the same bytes
whatever the back-ends do, which is agreement for the wrong reason. So these two fixtures ship
`SansOutlinedRegular`: the same family, the same tables, and one 350-unit square per glyph in a
1000-unit em. A square is the right shape — it has the vertical edges a shear displaces and the
corners §14.1's round join exists for — and 350 against an advance of 500 leaves the gap neither
synthesis closes, so a rendered page still reads as ten separate glyphs.

**Why the Regular cell is there.** `A1` asks for the face the family actually ships, so it
resolves with no downgrade, no `W5009` and no `F-TXT-synthetic-style` occurrence at all. It is the
control: it holds the two Bold cells to being about the *missing face* rather than about this
family, this workbook or this generator.

## Provenance of the face

**Written byte by byte; not vendored, and not derived from anything.** The generator is
`tests/Rendlio.Text.Tests/TextFixtures.cs` over the sfnt writer in
`tests/Rendlio.Text.Tests/SyntheticSfnt.cs`, and
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

The face is a complete TrueType file of eleven glyphs, every one of them the same square, every
advance 500/1000 em; `name` IDs 1 and 16 say `Rendlio Fixture Sans` and ID 2 says `Regular`;
`OS/2.fsSelection` sets REGULAR (`0x0040`) with `head.macStyle` at `0`, so the two style sources
agree that **no bold face exists here**. That agreement is the fixture's premise, and
`TXT/resolve-fonts-dir`'s README records the rest of the face's construction and its licence
position: written for this repository, deriving nothing from any third-party font, so no upstream
licence attaches and it needs no row in `spec/dependency-policy.json`.

The family name is one no vendor ships, so a host's own font set can never satisfy the Bold request
by accident and turn this fixture green for the wrong reason.

## Assertions

`tests/Rendlio.Text.Tests/SyntheticStyleFixtureTests.cs`, class `SyntheticBoldFixtureTests`:

| case | what it pins |
|---|---|
| the Regular cell | `Synthetic` is `None`, no `W5009`, and no `F-TXT-synthetic-style` occurrence — the control that makes the rows below about the absent face |
| the Bold cells | `Source = UserDir`, family honoured, `UsedBold` false, `SubstitutionReason` null and `fonts.substitutions[]` empty — plus `W5009` (info) and `ResolvedFont.Synthetic == SyntheticStyle.Bold` |
| the report entry | one `F-TXT-synthetic-style` occurrence, `approximated`, whose detail names the **emboldening** and cites FS-06 §14.1 — a back-end-neutral statement of what was synthesised, not of what was missing |
| both sizes are one font | the two Bold cells memoise to a single `FontKey`, so they share one `fonts[]` row and one set of flags; the per-run size is what separates their stroke widths, not a second resolution |

`tests/Rendlio.Text.Tests/SyntheticStyleFontIdentityTests.cs` pins the rule that makes a per-font
handoff able to carry this at all: FS-06 §1 assigns one `IrFontId` per **way a face is drawn** —
used family, weight, slant, digest *and* §14's flags — so `A1`'s regular request and `A2`'s bold
request, which reach the same face, are **two** ids. Without that they would be one, both back-ends
would ask about it and be told `None`, and this whole fixture would render as its control.

The two back-ends' output for the same run is pinned where each back-end lives, because neither
suite may reference the other (FS-00 §3 R1):

- `tests/Rendlio.Render.Pdf.Tests/PdfSyntheticStyleTests.cs` — `2 Tr` inside the text object, the
  `sizePt / 32` `w` beside its `[] 0 d`, `1 J`, `1 j`, the stroking colour written as well as the
  fill, and the matching `0 Tr` before `ET`. The width row runs at two sizes so a fixed stroke
  reddens.
- `tests/Rendlio.Render.Png.Tests/PngSyntheticStyleTests.cs` — the rasterised page against the same
  page drawn unemboldened, so a back-end that took the flag and did nothing reddens on pixels
  rather than on a spelling.

Both of those hand themselves the flag, because the seam is what their front is allowed to know.
What joins the three — the resolution deciding, the subsetter carrying and each back-end being told
— is pinned once, from this workbook's own bytes, in
`tests/Rendlio.Engine.Tests/SyntheticStyleConversionTests.cs`: the assembly that may reference both
fronts converts this file and reads the emboldening back out of the emitted PDF's content stream and
the emitted PNG's pixels. Without it, an engine that resolved the flag correctly and then handed
`None` to both back-ends would draw every page unemboldened with nothing in the tree to say so.

## Excel verdict

Desktop Excel opens this workbook. It is an ordinary hand-authored package of the shape its `TXT/`
siblings carry — content types, package and workbook relationships, one worksheet, a style table
and a schema-complete theme part (`a:ea`/`a:cs` beside `a:latin`, every `a:fmtScheme` style list at
`CT_StyleMatrix`'s minimum of three entries) — and nothing in it is meant to be refused: a `<b/>`
toggle over a font name the host does not have is the commonest thing a workbook can say. The row
in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.

**What the verdict does and does not say.** It says Excel **loads** these bytes, which is a
file-level fact (`tools/oracle-probe/README.md` §2). It says nothing about how heavy Excel's own
synthetic bold is — that is a reading of what Excel *prints*, it needs the FS-13 §2.1 oracle rig,
and it is **FS-06 OPEN-20**. The `1/32` em this fixture pins is OPEN-20's documented fallback and
this fixture exists partly so that a re-measurement has something to move.
