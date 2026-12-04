# SEC/images-count

**Exercises:** FS-12 §11 item 1 — the per-sheet image cap (`RENDLIO_MAX_IMAGES_PER_SHEET`, default
1,000). Threat **T11** (image decompression bomb), by count rather than by size.

**Registered under:** `F-SEC-image-guard` (FS-12 — "pre-decode image bounds check and per-sheet
count cap"), beside [`image-100mp`](../image-100mp/README.md).

**Expected outcome:** **W8105**, `result.status = "resource-limit"`, **exit 4**, no output.

**Generated, not committed.** The drawing part is 1,500 anchors of roughly 450 bytes each — some
650 KB packed stored, several times the 200 KB `spec/fixtures/README.md` allows a committed input —
so this directory holds [`gen.json`](gen.json) (the parameters) and no `input.xlsx`, per FS-12
§Fixtures and the generated-fixture kind in `docs/FEATURE-REGISTRY-TOOLING.md` §6.5.

Deflating it to fit is not an option and the reason is the tree's, not this fixture's: 1,500
near-identical anchors compress by two orders of magnitude, and a deflated package's bytes are a
property of the .NET runtime that produced them — so the committed hash would move on a
regeneration that changed nothing.

## Intent

[`image-100mp`](../image-100mp/README.md) is one image claiming an enormous decode.
This is the other half of the same threat: **1,500 ordinary images**, none of them individually
suspicious, all on one sheet. Every one of them is a decode a back-end will eventually perform and
a pixel buffer it will eventually allocate, and no per-image cap can see the aggregate — which is
why FS-12 §11 states two guards and not one.

The workbook anchors **1,500 `oneCellAnchor` pictures over exactly one media part.** That is
deliberate and is the shape the cap is written for: §11 item 1 counts what a sheet *anchors*, not
how many distinct payloads a package carries, because the cost is per decode and a picture used a
thousand times is a thousand decodes. A file that reached the same count by carrying 1,500 separate
media parts would be a container-budget test as much as an image one — it would meet
`RENDLIO_MAX_ZIP_ENTRIES` and the uncompressed-total cap on the way — and the assertion would be
about the wrong guard.

1,500 against a default of 1,000 is half again the cap: the breach happens at the thousand-and-first
anchor and 499 more remain behind it, so a reader stopping *early* is distinguishable from a reader
that merely finished and then counted.

## The package

One sheet, `Swarm`. No cells, no styles, no theme — the parts that are not the subject are the ones
to leave out, and four of the tree's five hand-written themes turned out to be packages desktop
Excel refuses (`spec/fixtures/README.md` §3).

| part | declared as | anchored by |
|---|---|---|
| `xl/media/image1.png` | `Default Extension="png"` → `image/png` | `Picture 2` … `Picture 1501`, one `oneCellAnchor` each |

The PNG is an honest 1 × 1 red pixel — 68 bytes — so the *only* hostile quantity in the file is the
anchor count. Each anchor sits one row further down than the last, so none of them overlaps and
none leaves the addressable grid; each is 0.1 inch square (`xdr:ext` of 91 440 EMU).

Every other FS-12 §5 quantity stays well inside its cap: nine entries, every one stored at a 1:1
ratio, the whole package under a megabyte, element depth a property of the markup's shape rather
than of its size.

## Where the cap is charged, and why there

`Rendlio.Ooxml.DrawingReader.Parse`, as each anchor resolves — which is FS-12 §11 item 1's own
wording, "during drawing parse". Charged as the frames arrive rather than over the finished list,
so a part declaring a million pictures is refused after a thousand and one instead of after a
million frames exist; `MergedCellsReader` counts declarations rather than accepted ranges for the
same reason.

Two readings the site settles, both stated here so they are not re-litigated:

- **Pictures, not anchors.** A sheet of shapes costs no decode and so costs nothing against this
  budget, and a picture inside an `xdr:grpSp` is a member of a *group* frame — the reader does not
  descend into one — so it is not counted either.
- **Hidden counts.** T11's cost is the decode and `@hidden` is a display property the producer
  wrote; a file that hid a thousand bombs would otherwise walk straight through the cap. That the
  images module then declines to *open* a hidden frame's part (FS-03 OPEN-50) is a different
  question from how many a file declares.

## Provenance

Written at test time by `tests/Rendlio.Images.Tests/ImageGuardFixtures.cs`, packed **stored**
(`ZipBuilder.BuildStored`). Nothing there reads the engine: the cap the workbook is measured
against comes from `ResourceLimitRegistry` at assertion time, so the generator cannot be tuned to
the limit it is meant to breach, and
`ImageGuardFixtureTests.Both_fixtures_are_past_the_caps_they_are_aimed_at` is where a moved default
reddens.

## Excel

**No row in [`spec/excel-verdicts.json`](../../excel-verdicts.json), and none is owed.** That
ledger carries one row per *committed* workbook under `spec/`; this directory commits none. The
sibling `image-100mp` does commit one and does carry a row.

## Assertions

| what | where |
|---|---|
| `gen.json` states the parameters the generator uses | `Rendlio.Images.Tests.ImageGuardFixtureTests.The_generated_fixture_declares_the_parameters_it_is_built_with` |
| the directory carries `README.md` + `gen.json` and no `input.xlsx` | `…ImageGuardFixtureTests.Each_fixture_carries_the_files_its_kind_requires` |
| it really is past the 200 KB committed ceiling | `…ImageGuardFixtureTests.The_generated_fixture_is_past_the_committed_size_ceiling` |
| W8105, `resource-limit`, exit 4, media empty | `Rendlio.Images.Tests.MediaNormalisationTests.The_per_sheet_image_cap_ends_the_run_at_exit_4` |
| a sheet exactly at the cap is accepted | `…MediaNormalisationTests.A_sheet_exactly_at_the_cap_is_accepted` |
| the cap counts pictures and not every anchor | `…MediaNormalisationTests.The_cap_counts_pictures_and_not_every_anchor` |
| every entry is stored | `…ImageGuardFixtureTests.Every_entry_is_stored` |
