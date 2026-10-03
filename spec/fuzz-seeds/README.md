# `spec/fuzz-seeds/` — starting corpora for the FS-12 §14 fuzz targets

One directory per harness target, holding the inputs `afl-fuzz -i` starts from:

```
spec/fuzz-seeds/<Target>/<seed>
```

`<Target>` matches the harness target name exactly — the same string in
`tests/Rendlio.Fuzz/FuzzTargets.cs`, in the `.github/workflows/fuzz-nightly.yml` matrix, and here.
The nightly job fails the whole target outright when its seed directory is missing, and
`tests/Rendlio.Fuzz.Tests` asserts the three-way agreement on every PR so that failure is never
the first time anyone notices.

**Every file in a target directory is a seed.** `afl-fuzz` feeds the directory wholesale, so
nothing else may live in one — that is why this README sits at the root rather than one per
target.

**There is one FS-12 §14.1 M1 target with no directory here: `NumberFormatParser`.** That is not an
oversight and it must not be "fixed" by creating an empty or placeholder one —
`tests/Rendlio.Fuzz.Tests` rejects a seed directory with no target behind it, and the nightly job
treats an empty one as a hard error. The target has no entry point yet (it needs FS-02's
format-string parser); its directory lands with it. See `tests/Rendlio.Fuzz/README.md` and
`docs/internal/fuzzing-ops.md` §1.

## Choosing seeds

FS-12 §14.2 seeds from `spec/fixtures/**`, extracted parts included. Two properties matter more
than volume:

1. **Small.** AFL's mutation budget is spent per byte. Every seed here is under 2 KB.
2. **On the boundary.** A corpus of nothing but valid documents leaves the guards unexplored, and
   a corpus of nothing but rejects never reaches the code past them. Each target gets at least one
   clean input, and where a fixture already encodes a specific attack, that too.

Deliberately *not* seeded: `spec/fixtures/SEC/ratio-bomb/`. Its `xl/sharedStrings.xml` inflates to
4 MB from 4 KB, and paying that on every execution would cost more fuzzing throughput than the
one ratio-guard branch it reaches is worth. The guard has a fixture; it does not need a seed.

## What is here, and where it came from

| Target | Seed | Provenance | Reaches |
|---|---|---|---|
| `OoxmlPackage` | `minimal-workbook.xlsx` | `spec/fixtures/PARSE/report-locations-truncate/input.xlsx`, byte-for-byte | The full §3 walk over a valid 5-part container |
| `OoxmlPackage` | `traversal-part-names.xlsx` | `spec/fixtures/SEC/zip-slip/input.xlsx`, byte-for-byte | §3.2 part-name validation — W8005 (`../../evil.xml`, `%2e%2e%2f…`) |
| `WorkbookXml` | `minimal-workbook.xml` | `xl/workbook.xml` extracted from the PARSE fixture above | A clean read to EOF |
| `SheetXml` | `minimal-sheet1.xml` | `xl/worksheets/sheet1.xml` from the PARSE fixture above | 25 rows of `<c><f>` — a clean read to EOF |
| `SheetXml` | `deep-nesting-sheet1.xml` | `xl/worksheets/sheet1.xml` from `spec/fixtures/SEC/deep-xml/` | §4.2 depth cap — W8010 |
| `SheetXml` | `doctype-sheet1.xml` | `xl/worksheets/sheet1.xml` from `spec/fixtures/SEC/xxe/` | §4.1 DTD prohibition and its W8009-vs-W1004 classification |
| `StylesXml` | `minimal-styles.xml` | Hand-authored (see below) | A clean read to EOF |
| `SharedStrings` | `minimal-sharedStrings.xml` | Hand-authored (see below) | A clean read to EOF, including `<r>`/`rPr` rich runs and `xml:space` |
| `CalcChainXml` | `minimal-calcChain.xml` | Hand-authored (see below) | A clean read to EOF over a `<c>` chain using every attribute the part defines (`r`, `i`, `s`, `l`, `t`, `a`) |
| `DrawingXml` | `minimal-drawing1.xml` | Hand-authored (see below) | A clean read to EOF over all three anchor kinds (`twoCellAnchor`, `oneCellAnchor`, `absoluteAnchor`) across two namespaces |

Reproduce any extracted seed with:

```bash
python -c "import zipfile,sys; sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(sys.argv[2]))" \
  spec/fixtures/PARSE/report-locations-truncate/input.xlsx xl/workbook.xml \
  > spec/fuzz-seeds/WorkbookXml/minimal-workbook.xml
```

### The four hand-authored seeds

FS-12 §14.2 seeds from `spec/fixtures/**`, and for four targets the tree cannot supply the part:
no committed fixture contains an `xl/styles.xml` a target wants, an `xl/calcChain.xml`, or any
`xl/drawings/` part at all, and the only `xl/sharedStrings.xml` in the tree is the ratio bomb this
README declines to seed. Those four seeds are therefore written by hand: minimal, well-formed
skeletons using ECMA-376 element names — `styleSheet`/`numFmts`/`fonts`/`cellXfs`,
`sst`/`si`/`r`/`rPr`/`t`, `calcChain`/`c`, and `xdr:wsDr` with the three anchor kinds — with the
shapes a parser will eventually look for, so AFL's mutations land somewhere meaningful.

`minimal-drawing1.xml` is also the only seed carrying two namespaces (`xdr:` and `a:`), which is
what makes it worth having before its parser exists: prefix handling, `xmlns` resolution and
qualified attribute names are guard-side work in `GuardedXml`, not parser-side.

They assert nothing and they are **not spec fixtures** — no Excel behaviour is claimed for them,
and none is inferred from them. When a `spec/fixtures/**` workbook carrying a real styles,
shared-strings, calc-chain or drawing part lands, replace the corresponding seed with its
extracted part, move its row into the derived table in
`tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs`, and shrink the count that test pins.

## Adding a seed

1. Drop the file in `spec/fuzz-seeds/<Target>/`.
2. Add a row to the table above, with its provenance and what it reaches. A seed nobody can
   re-derive is a seed nobody will dare to change.
3. Run `dotnet test tests/Rendlio.Fuzz.Tests` — it replays every seed, plus fixed truncations and
   byte flips of each, and fails if anything escapes the target's declared exception set.

Byte-exactness matters: `.gitattributes` marks this tree `-text`, so git performs no end-of-line
translation on it and a seed's bytes are identical on every checkout.
