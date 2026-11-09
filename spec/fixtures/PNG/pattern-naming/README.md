# PNG/pattern-naming

**Exercises:** FS-07 §10.4 — one file per printed page, `--png-pattern`'s `{stem}`, `{page}` and
`{pages}` tokens, the default `{stem}-{page}.png`, and the refusal a pattern without `{page}` earns
against a multi-page document.
**Feature:** `F-PNG-naming`.
**Owning FS section:** FS-07 §10 (PNG output).

## Intent

A document whose page count is the only thing the rule needs, chosen so that the two questions
§10.4 answers can be told apart from the answers that merely look like them.

**Three pages, not two.** With two pages the last page's number and the page count are the same
number, so `{page}` and `{pages}` expand identically on it and a pattern that used one where it
meant the other would still produce the expected name for half the document. Three pages separate
them everywhere except the last: `{page}` is `1`, `2`, `3` and `{pages}` is `3` on all three.

**Three pages, not one.** §10.4's refusal is conditioned on the document being multi-page — a
pattern lacking `{page}` is refused *because* one name cannot hold several pages — so a fixture
with one page could not exercise it at all. The single-page half of that condition is the branch a
reader assumes away, and it is asserted in the same test class rather than here: it needs no
document, only a page count of 1.

The names this document's page count gives, for the stem `quarterly-report` the assertions use:

| pattern | page 1 | page 2 | page 3 |
|---|---|---|---|
| `{stem}-{page}.png` (the default) | `quarterly-report-1.png` | `quarterly-report-2.png` | `quarterly-report-3.png` |
| `p{page}.png` (FS-10 §2's own example) | `p1.png` | `p2.png` | `p3.png` |
| `{stem}-{page}-of-{pages}.png` | `quarterly-report-1-of-3.png` | `quarterly-report-2-of-3.png` | `quarterly-report-3-of-3.png` |
| `{stem}.png` | — invalid input, exit 3 — | | |

The stem is a value the caller hands in, not something read from a file here: FS-10 §2 defines it
as the input file name's stem and this fixture's input is a display list, so the assertions state
one. It is written with a hyphen in it on purpose — the default pattern joins the stem to the page
number with a hyphen too, so a stem that was being split on one, or a pattern being rebuilt by
splitting rather than by substituting, would show up as a name this table does not contain.

## Inside the page

Every page is 216 × 144 pt (3 in × 2 in — whole inches, so no `ceil` fires at any dpi in FS-07
§10.1's range and nothing about this fixture is also about geometry), carries the opaque white
background PNG output requires (§10.2), and then **as many marks as its page number**: page 1 has
one 36 pt square, page 2 has two, page 3 has three, each 36 pt down from the top and 54 pt apart
along the row.

The counting is the point. What naming promises is that the bytes of page *n* land in the file
named for *n*, and a document whose pages are indistinguishable cannot show that promise being
kept or broken — three identical pages would be named correctly by an emitter that wrote them in
any order at all. Whoever lands the rasteriser can open `quarterly-report-2.png` and count.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
because what it exercises is playback of a `DocumentIr` rather than anything a workbook decides
(`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, and its §13 for the decision). The worked example is
`spec/fixtures/PNG/dpi-scaling/`.

## Provenance

**Nothing here was measured from Excel, and there is no oracle probe behind this fixture.** The
rule is ours: FS-07 §10.4 states the tokens, the default pattern and the one refusal, and FS-10 §2
publishes the option. Excel has no `--png-pattern` and nothing about how it names an export could
settle what ours does, so a probe would have produced evidence about a different question.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` and `images` are empty: naming does not read either, and a font here would add glyph ids
  nobody shaped.
- The page size and the mark colour (`#4472c4`) are the ones `PNG/dpi-scaling` already uses, so the
  two PNG fixtures do not differ anywhere that does not matter.

## Assertions

`tests/Rendlio.Render.Png.Tests/PngNamePatternFixtureTests.cs` — the two the fixture is for, both
over the page count read out of `input.ir.json` rather than a number retyped in the test:

- `DefaultPattern_NamesEveryPageOfTheFixture` — the default `{stem}-{page}.png` gives the three
  names of the table above, in page order.
- `PatternWithoutThePageToken_IsInvalidInputForTheFixture` — `{stem}.png` against this document is
  refused, with `MissingPageToken` and a message that names the page count and the token to add.

and two that hold the fixture and this file to what they claim:

- `Fixture_IsTheDocumentItsReadmeDescribes` — three pages, each 216 × 144 pt, page *k* carrying the
  white background and exactly *k* marks at the coordinates above. Without it the pages could be
  edited into three identical ones and the fixture would keep its name while losing its subject.
- `EveryPatternTheReadmeTabulates_ExpandsTheWayItSays` — every pattern and every name in the table
  above is the rule's own output, and is written in this file. A row that drifted from the rule
  would otherwise mislead every later reader of the fixture, which is what a README is for.

`tests/Rendlio.Render.Png.Tests/PngNamePatternTests.cs` carries the rest of the rule — the other
two token spellings, the single-page branch §10.4 admits, the literal (unpadded) `{page}`, the
refusal an unknown token earns, and the textual expansion that leaves separators alone. Those need
no document: a page count is the whole of the input they take.

`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` holds the input itself to the emitter kind's
contract — valid IR, its own canonical form, LF and no BOM, no empty page — over every
`input.ir.json` it discovers, so this fixture inherited those four the moment it landed.
