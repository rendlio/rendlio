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

**Every FS-12 §14.1 M1 target has a directory here.** A directory with no target behind it is
rejected by `tests/Rendlio.Fuzz.Tests`, and the nightly job treats an empty one as a hard error, so
neither an empty nor a placeholder directory is a way to reserve a name — the next `pending` target's
directory lands with its entry point, not before. See `tests/Rendlio.Fuzz/README.md` and
`docs/internal/fuzzing-ops.md` §1.

## Choosing seeds

FS-12 §14.2 seeds from `spec/fixtures/**`, extracted parts included. Three properties matter more
than volume:

1. **Small.** AFL's mutation budget is spent per byte. Every seed here is under 2 KB.
2. **On the boundary.** A corpus of nothing but valid documents leaves the guards unexplored, and
   a corpus of nothing but rejects never reaches the code past them. Each target gets at least one
   clean input, and where a fixture already encodes a specific attack, that too.
3. **Distinct.** The budget is divided across the corpus, so a second seed that starts where
   another already starts buys nothing. No two seeds for one target hold the same bytes, and for
   `NumberFormatParser` no two rows of the provenance table below claim the same format code —
   both enforced, because the table grows by hand as fixtures land and the codes a new fixture
   repeats are the plain ones already here.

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
| `NumberFormatParser` | `literal-c0.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | A clean compile and a completed `Format`: literal-only section, no diagnostic |
| `NumberFormatParser` | `literal-c5000.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | As above; the fixture's three codes differ only in their literal |
| `NumberFormatParser` | `literal-c10000.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | As above |
| `NumberFormatParser` | `general.fmt` | `spec/fixtures/NUM/general-11char/expected-strings.json`, the `formatCode` every case there carries | §11's General algorithm reached through §16's numFmtId 0 — a clean compile, and the only seed whose section is General because the code asked for it |
| `NumberFormatParser` | `five-sections.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §3's four-section cap — W2101, General substituted |
| `NumberFormatParser` | `unterminated-quote.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's quoted-literal scan running off the end — W2101 |
| `NumberFormatParser` | `over-255-units.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's hostile limit — W2109, rejected on the length read before tokenizing |
| `NumberFormatParser` | `condition-on-section-3.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's "a condition on section 3+ is invalid" — W2101 |
| `NumberFormatParser` | `text-at-after-digit.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §3's text-section rule against a mixed section — W2101 |
| `NumberFormatParser` | `subsecond-overlong.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `s.0` row — W2107, precision clamped to 3 digits |
| `NumberFormatParser` | `two-fill-tokens.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `*x` row — W2108, the second fill emits nothing |
| `NumberFormatParser` | `cjk-era.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `g`/`e` era tokens — W2102 twice, tokens dropped |
| `NumberFormatParser` | `thai-calendar-date.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `B2` — W2102 on a Date section |
| `NumberFormatParser` | `lang-modifier.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `[ENG]` rule stated by exclusion — W2102, token dropped |
| `NumberFormatParser` | `bracket-not-letters.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | the same rule's non-letters boundary — W2101, not W2102 |
| `NumberFormatParser` | `color-out-of-range.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §14's `[ColorN]` operand range — W2101, the recognised-form-bad-operand boundary |
| `NumberFormatParser` | `currency-locale.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | §15's `[$€-407]` spelling — a non-empty currency literal, and rule 4's snapshot hit: LCID `0407` resolves to de-DE and replaces the section culture, no diagnostic |
| `NumberFormatParser` | `unknown-locale.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | §15's other spelling, `[$-` LCID `]` with the currency literal empty, and rule 3's miss: LCID `0FFF` is unassigned, so W2104 and the engine culture |
| `NumberFormatParser` | `thai-calendar-bare.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | `B2` with nothing after it — W2102 on a LiteralOnly section, a different path from `thai-calendar-date.fmt` |
| `NumberFormatParser` | `four-section-numeric.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | a clean four-section code — grouping, a skip, `[Red]`, a quoted literal and a text section |
| `NumberFormatParser` | `date-elapsed-fraction.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | a clean three-section code — an Elapsed, a Fraction with a fixed denominator, and a Scientific section |
| `NumberFormatParser` | `lone-surrogate.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | an unpaired high surrogate — W2101, and the proof the decode is total |
| `NumberFormatParser` | `grouping-only.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §7 step 7's grouping over the full digit run, surplus included — a clean compile, no scaling |
| `NumberFormatParser` | `scale-thousands.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §7 step 2's one trailing comma — ÷10³, with §4's `,` reached in both of its meanings by one code |
| `NumberFormatParser` | `grouping-and-scale-millions.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §4's own `,` example — grouping and ÷10⁶ together, the two meanings at their largest separation |
| `NumberFormatParser` | `scale-millions-after-fraction.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | step 2's commas trailing a *fraction* placeholder rather than an integer one |
| `NumberFormatParser` | `grouping-with-forced-pad.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | step 7 counting a forced `0` pad as an emitted integer digit — grouping inside the pad |
| `NumberFormatParser` | `percent-trailing.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | §7 step 3's ×100 scale in its shortest spelling — one placeholder, one `%` |
| `NumberFormatParser` | `percent-after-fraction.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | step 3 with a fraction placeholder, so the scale runs before step 5's rounding |
| `NumberFormatParser` | `percent-twice.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | step 3's per-token multiplication — two `%` tokens, ×10⁴ |
| `NumberFormatParser` | `percent-quoted.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | §4's quoted-literal scan taking a `%` out of step 3 — the boundary a percent seed needs a partner for |
| `NumberFormatParser` | `percent-leading.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | a `%` *before* the placeholders — step 3 scales wherever the token sits, step 10 emits it where it sits |
| `NumberFormatParser` | `one-forced-digit.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 7 — step 5's half-away-from-zero rounding, on the shortest numeric code there is |
| `NumberFormatParser` | `forced-digit-and-fraction.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 5's carry propagating out of the fraction into the integer digits |
| `NumberFormatParser` | `grouping-two-fraction-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 9 — rounding, grouping and two forced fraction digits in one code |
| `NumberFormatParser` | `optional-digits-only.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 6's own example — `#` only, so a zero integer part emits nothing |
| `NumberFormatParser` | `no-integer-placeholder.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | OPEN-18's shape — a section with no integer digit placeholder at all |
| `NumberFormatParser` | `space-pads-both-sides.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §4's `?` on both sides of the decimal — step 6 and step 9's pads at once |
| `NumberFormatParser` | `space-pads-left-of-digit.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | OPEN-16's shape — `?` pads left of the first digit, so step 8's minus has to choose |
| `NumberFormatParser` | `forced-pads-both-sides.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 8's minus against forced `0` pads, which *are* integer digits |
| `NumberFormatParser` | `eight-forced-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 24 — eight forced digits over a five-digit value, so three placeholders pad |
| `NumberFormatParser` | `literal-before-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 47 — step 8's minus landing *after* a leading quoted literal |
| `NumberFormatParser` | `literal-between-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 6's right-to-left assignment, told apart from the two wrong ones by a literal mid-run |
| `NumberFormatParser` | `date-iso.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 25 — §10.1 rule 4's arithmetic, and §10.3 reading `mm` as a month because no hour token precedes it |
| `NumberFormatParser` | `date-time-12-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 26 — §10.4's 12-hour switch and the culture designators, in the one code where §10.3 has to answer month *and* minute |
| `NumberFormatParser` | `month-initial.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's `mmmmm` — the first *grapheme* of the month name rather than its first `char` |
| `NumberFormatParser` | `date-us.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 rows 29–30 — the code both fictitious 1900 dates are asserted through, and the only one whose day token can print `0` |
| `NumberFormatParser` | `time-seconds.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 31 — §10.2 step 1's finest displayed unit at the second, `mm` a minute after an hour token |
| `NumberFormatParser` | `time-hour-minute.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 35 — §10.2 step 2's rounding at the displayed minute, the step's whole point |
| `NumberFormatParser` | `minute-second.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's other direction — `mm` is a minute before a seconds token, in a section with no hour at all |
| `NumberFormatParser` | `date-time-24-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's matrix at its widest — one section where the first `m` is a month and the second a minute |
| `NumberFormatParser` | `hour-only.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.2 step 1 above the minute — a section that rounds to the whole hour, which is what makes step 2 visible |
| `NumberFormatParser` | `overlong-runs.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10's "a run of three or more behaves as the two-run", on the numeric hour and second tokens |
| `NumberFormatParser` | `overlong-name-runs.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same rule where the two-run is already a name — `ddddd` is `dddd`, `mmmmmm` is `mmmm` |
| `NumberFormatParser` | `weekday-abbr.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.1's weekday table through the abbreviated name, at serial 0 — where there is no real weekday to compute |
| `NumberFormatParser` | `weekday-full.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same table through the full name |
| `NumberFormatParser` | `weekday-and-date-abbr.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the weekday table beside the date it comes from, across the leap-bug ladder's serial 59/60 step |
| `NumberFormatParser` | `weekday-and-date-full.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same pairing spelled out — the fictitious 1900-02-29 with its table weekday and its month name |
| `NumberFormatParser` | `long-date-us.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | ECMA-376's long-date shape, and the only date seed carrying a literal `,` inside the section |
| `NumberFormatParser` | `time-hour-minute-padded.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.1 rule 1's hash fill reached from a *date* section (a negative serial under 1900), and `hh` where `h` would not pad |
| `NumberFormatParser` | `time-12-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.4's `AM/PM` with no date field in the section — the switch is the section's, not the date's |
| `NumberFormatParser` | `designator-upper-short.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.4's `A/P` — the short designator rendered as written, upper case |
| `NumberFormatParser` | `designator-lower-short.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same token lower case, which is what makes "as written" observable rather than assumed |
| `NumberFormatParser` | `designator-lower-long.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | OPEN-7's shape — a lower-case `am/pm`, shipped as the culture designators until the probe says otherwise |

Reproduce any extracted seed with:

```bash
python -c "import zipfile,sys; sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(sys.argv[2]))" \
  spec/fixtures/PARSE/report-locations-truncate/input.xlsx xl/workbook.xml \
  > spec/fuzz-seeds/WorkbookXml/minimal-workbook.xml
```

### The four hand-authored part seeds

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

### The `NumberFormatParser` corpus

The one target whose input is not part bytes (FS-12 §14.1). A seed here is **an FS-02 format code
encoded as UTF-16LE with no BOM** — not UTF-8, and not a text file in any editor's default sense.
That is the target's decoder, not a convention: it reinterprets each byte pair as a UTF-16 code unit
rather than transcoding, so AFL can put a lone surrogate or any other ill-formed sequence into a
format code. A BOM would be U+FEFF *inside* the code and would change what compiles; an odd trailing
byte is zero-extended into a final code unit rather than dropped.

Re-derive one, or add one, with:

```bash
python -c "import sys; open(sys.argv[1],'wb').write(sys.argv[2].encode('utf-16-le'))" \
  spec/fuzz-seeds/NumberFormatParser/two-fill-tokens.fmt '*x0*y'
```

**Fifty-eight of the sixty-four are quoted from the NUM fixtures.** FS-12 §14.2 seeds from
`spec/fixtures/**`, and for this target the unit that crosses is a `formatCode` rather than a part,
so the seed is checked by decoding it and comparing the code — a byte comparison would be comparing
an encoding against a JSON string literal. `Every_format_code_in_the_NUM_fixtures_has_a_seed` holds
the invariant in the other direction: a NUM fixture that later carries a code with no seed fails the
build, which is the moment someone decides whether the corpus should follow.

**Six have no fixture behind them**, and are the same kind of debt as the four hand-authored part
seeds above: FS-02 §4 and §15 name shapes the six committed NUM fixtures do not carry — both
spellings of the locale modifier, a bare `B2`, an unpaired surrogate — and two clean multi-section
codes, which were the whole of this corpus's reach into the §4 token grammar until §7's rendering
fixtures landed twenty-one clean numeric codes beside them and §10's landed twenty-one date ones. Like the part seeds, they assert nothing
and are **not spec fixtures**: no Excel behaviour is claimed for them, and none is inferred from
them.

**Why the hostile locale seed uses an LCID no culture has.** `currency-locale.fmt` (`[$€-407]`) was
this corpus's only W2104 seed, and it stopped being one the day §15.4's culture snapshot landed and
made `0407` resolve — the seed still parsed, still compiled, and reached nothing. Re-pointing it at
another real locale would only re-arm that for the next snapshot growth, so the miss is now carried
by `unknown-locale.fmt` and its `0FFF`: `src/Rendlio.NumberFormats/CultureData.g.cs` is generated
from FS-02 §15.4's list of *real* .NET cultures, so an unassigned LCID cannot enter it. The
resolvable code is kept as a clean seed rather than discarded, because a locale modifier that
actually resolves is a path nothing else in this corpus reaches.

## Adding a seed

1. Drop the file in `spec/fuzz-seeds/<Target>/`.
2. Add a row to the table above, with its provenance and what it reaches. A seed nobody can
   re-derive is a seed nobody will dare to change.
3. Run `dotnet test tests/Rendlio.Fuzz.Tests` — it replays every seed, plus fixed truncations and
   byte flips of each, and fails if anything escapes the target's declared exception set.

Byte-exactness matters: `.gitattributes` marks this tree `-text`, so git performs no end-of-line
translation on it and a seed's bytes are identical on every checkout.
