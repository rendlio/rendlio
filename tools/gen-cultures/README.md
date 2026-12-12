# gen-cultures — design note

Build-time snapshotter for FS-02 §1's culture data. It reads the ten `CultureSpec` fields from
.NET for the 26 LCIDs of **FS-02 §15.4** and writes `src/Rendlio.NumberFormats/CultureData.g.cs`,
which is **committed**. The engine then never touches `CultureInfo` — that is the whole point:
RENDLIO001/002 and FS-00 §3 R4 make determinism a product feature, and an engine that read the
host's ICU database would render the same workbook differently on a different machine.

**Specification of record: `docs/FS/FS-02-number-formats.md` §1 (the snapshot and the ten fields),
§15.4 (the 26 LCIDs) and §10.1 (proleptic Gregorian, which is why the calendar is forced).**
The regeneration procedure a maintainer follows is the unpublished culture-snapshot note; this README
is the tool's contract.

---

## 1. The determinism rule (read this before wiring anything into CI)

**The committed file is the source of truth. Nothing re-derives it automatically.**

`tools/gen-features` has a `check` verb and CI runs it, because its input — `spec/features.yaml` —
is committed beside its output, so "regenerate and compare" is a closed question. This tool's input
is the *machine's* ICU database. It is not committed, it is not pinned, and it changes with the OS
and with the .NET runtime. A `check` verb here would therefore:

- go red on a Windows or ICU update that has nothing to do with the change under review, and
- make the engine's rendered output a function of whichever runner picked up the job — the exact
  property FS-02 §1 exists to remove.

So there is **no `check` verb**, no MSBuild target, and no CI step. `ProgramTests` asserts the
absence, so adding one means deleting a test that explains why. Regeneration is a deliberate
maintenance step, reviewed as a data diff like any other.

## 2. Project shape

- `tools/gen-cultures/gen-cultures.csproj` — console app, `net10.0`, nullable, warnings-as-errors
  (inherits the repo `Directory.Build.props`). Root namespace `Rendlio.Tools.GenCultures`.
- **`InvariantGlobalization` is `false` here, and only here plus the two test projects that need
  it.** The repo sets it `true` globally so engine executables cannot read host culture data; this
  tool's job is to read it once. Under the repo-wide setting every culture would collapse to the
  invariant one and the snapshot would be 26 copies of en-US.
- **Zero package dependencies.** `System.Globalization` is in the BCL; nothing is added to
  `Directory.Packages.props`, so the FS-00 §5 licence policy is untouched.
- Not analyzer-covered (it is not `src/Rendlio.*`) but MUST behave as if it were: no network, no
  `Process.Start`, no clock, no randomness.
- Tests: `tools/gen-cultures.Tests/` (xUnit + Shouldly, `net10.0`). Both projects are members of
  `rendlio.sln`, so `dotnet build` / `dotnet test` cover them.

## 3. CLI contract

```
usage:
  gen-cultures [generate] [--repo-root <path>]
```

- Default (and only) verb: `generate`.
- Repo root: `--repo-root` if given; otherwise walk up from the current directory to the nearest
  directory holding `rendlio.sln`. Failure:
  `usage: could not locate repo root (no rendlio.sln above {cwd}) — pass --repo-root`, exit 3.
- Summary lines (stdout), where `{icu}` is the ICU version the values came from:
  - file written: `gen-cultures: wrote src/Rendlio.NumberFormats/CultureData.g.cs (26 cultures, ICU {icu})`
  - no change: `gen-cultures: src/Rendlio.NumberFormats/CultureData.g.cs up to date (26 cultures, ICU {icu})`
- Usage errors (stderr): the two above plus `usage: --repo-root requires a value` and
  `usage: unknown argument '{token}' — expected: gen-cultures [generate] [--repo-root <path>]`.
- Exit codes: `0` success · `3` usage error · `4` unexpected exception (prints the stack trace).
  There is no "findings" code, because there is no verb that reports findings.

## 4. Input contract

`CultureTargets.All` — FS-02 §15.4's 26 `(LCID, BCP-47)` pairs, in the FS's order. The **LCIDs come
from the FS, never from `CultureInfo.LCID`**: the runtime's own mapping is a host-dependent lookup,
and on a machine where it disagreed with §15.4 the snapshot would be keyed by the host's opinion
rather than by the specification. `CultureTargetsTests` reads §15.4's coverage sentence out of the
FS and compares it pair for pair, so the two cannot drift.

Per culture the tool reads exactly ten values, and nothing else:

| `CultureSpec` field | Source |
|---|---|
| `Bcp47` | the §15.4 tag, verbatim |
| `DecimalSep` | `NumberFormatInfo.NumberDecimalSeparator` |
| `GroupSep` | `NumberFormatInfo.NumberGroupSeparator` |
| `GroupSizes` | `NumberFormatInfo.NumberGroupSizes` (whole list — hi-IN is `[3,2]`) |
| `MonthNames` | `DateTimeFormatInfo.MonthNames[0..12]`, **Gregorian forced** |
| `MonthAbbr` | `DateTimeFormatInfo.AbbreviatedMonthNames[0..12]`, Gregorian forced |
| `DayNames` | `DateTimeFormatInfo.DayNames`, Sunday first, Gregorian forced |
| `DayAbbr` | `DateTimeFormatInfo.AbbreviatedDayNames`, Gregorian forced |
| `AmDesignator` | `DateTimeFormatInfo.AMDesignator` |
| `PmDesignator` | `DateTimeFormatInfo.PMDesignator` |

**Gregorian is forced, and that is FS-mandated.** FS-02 §10.1 decomposes serials as proleptic
Gregorian in both the 1900 and the 1904 system, so `MonthNames` is indexed by a Gregorian month
number. ar-SA's default calendar is `UmAlQura`, whose month 1 is محرم; without forcing, every ar-SA
date would render the right index into the wrong calendar's names. The reader clones the culture
(`GetCultureInfo` hands back a process-wide cached instance) and sets
`GregorianCalendar(GregorianCalendarTypes.Localized)` — *Localized*, not *USEnglish*, because §10
renders `mmmm` in the section culture's own language.

**Digit shaping is not read.** §15.4's note "ar-SA (numerals kept Latin in M1)" is exactly that:
`NativeDigits` and `DigitSubstitution` are outside the ten fields, so no digit shaping is
snapshotted and none is applied. The *separators* are read verbatim, ar-SA's U+066B and U+066C
included — they are two of the ten fields, and substituting ASCII ones would be an invention.

**Every failure is fatal.** A culture the runtime does not know, one that will not accept the
Gregorian calendar, or a field that comes back the wrong shape throws with the culture named. A
row emitted anyway would bake a wrong value into a file whose whole purpose is to be trusted
without re-derivation, and a row silently missing would make that locale resolve to en-US with no
warning — the one outcome FS-02 §15 does not permit.

## 5. Output contract — `src/Rendlio.NumberFormats/CultureData.g.cs`

UTF-8 **without** BOM, LF endings, trailing newline, 4-space indents (`.editorconfig`'s file-level
rules; the format gate enforces them repo-wide and a generator is not exempt). Cultures appear in
FS-02 §15.4's order, so the file reads as a transcription of the FS and diffs against it line by
line.

- `internal static class CultureData` with `EngineDefault`, `All`, `TryGet(int, out CultureSpec)`
  and `TryGet(string, out CultureSpec)`. `CultureSpec.EnUs` — the one public name §1 published —
  forwards to `EngineDefault`, so there is exactly one en-US instance in the process.
- **Member order is load-bearing.** C# runs static field initializers in textual order, so the 26
  per-culture fields are emitted *before* `All`, `ByLocaleId` and `ByTag`. Reordering them would
  leave the collections holding nulls, at run time, with no diagnostic anywhere.
- **Escaping.** Non-ASCII *whitespace*, control, format and surrogate characters are written as
  `\uXXXX`; everything else is verbatim. Five of the 26 group separators are U+00A0 and two are
  U+202F — an invisible character that renders as a plain space is one a diff cannot be read
  against — while escaping the Cyrillic, CJK and Arabic month names too would make the file
  unreviewable.
- **Identifiers.** A tag maps to its Pascal-cased parts: `en-US` → `EnUs`, `zh-TW` → `ZhTw`.
  Invariant casing always (Turkish-I: a culture-sensitive `ToUpper('i')` is `İ`, which would not
  compile). A collision is a hard failure, not a file that fails to build.
- **Lookup is exact.** An LCID outside the 26 — including §15 rule 1's high-bit forms and rule 2's
  `F800`/`F400` — returns `false`, and the caller takes §15 rule 3: engine culture plus W2104. A
  BCP-47 tag is matched **ordinally**: FS-02 pins no case-folding rule for culture tags, so `en-us`
  misses and is *reported* rather than silently accepted. Widening that is an FS decision.
- **The header carries provenance**: the .NET runtime, the host OS and the ICU version the values
  came from. This is the one place the tool deliberately writes machine-specific text, and the
  reason is §1 above — regenerating on a different OS legitimately changes the data, and a reviewer
  of that diff has to be able to see which database moved. Versions only: no timestamp, no user
  name, no path.

## 6. Acceptance tests

All in `tools/gen-cultures.Tests/`, plus the engine-side half in
`tests/Rendlio.NumberFormats.Tests/CultureDataTests.cs`.

| # | Test | Arrange / assert |
|---|---|---|
| AT-01 | §15.4 drift | The coverage sentence is parsed out of FS-02 and compared to `CultureTargets.All` pair for pair, in order |
| AT-02 | Uniqueness | No two targets share an LCID, a tag or a generated identifier |
| AT-03 | Reads all 26 | Every §15.4 culture reads without a failure, with the field counts §1 declares |
| AT-04 | Gregorian forcing | ar-SA's snapshotted month 1 differs from its default calendar's, and equals the forced-Gregorian one. Guarded: if ar-SA ever defaults to Gregorian, the test says so instead of passing vacuously |
| AT-05 | No cache mutation | Reading ar-SA leaves `GetCultureInfo("ar-SA")`'s calendar unchanged for every later caller |
| AT-06 | Unknown culture | A name the runtime rejects fails by name rather than yielding a silent en-US row |
| AT-07 | Group sizes | hi-IN's list survives whole rather than being truncated to its first entry |
| AT-08 | Golden block | A hand-built row renders the exact text the engine compiles, wrapping and escaping included |
| AT-09 | Initialiser order | The fields precede `All`, `ByLocaleId` and `ByTag` in the rendered text |
| AT-10 | Header | Provenance lines, the do-not-regenerate-in-CI rule, and the pointer to the unpublished culture-snapshot note |
| AT-11 | Culture determinism | Rendering under `tr-TR` is byte-identical to rendering under the ambient culture |
| AT-12 | Mangling / escaping | Table-driven over `Identifier` and `Literal`, including U+00A0, U+202F, RLM, quote and backslash |
| AT-13 | Collision | Two cultures mangling to one identifier fail loudly rather than emitting a file that will not compile |
| AT-14 | Write-if-changed | Second write is a no-op with an unchanged mtime; bytes are BOM-free and LF-only |
| AT-15 | End to end | `generate` against a temp repo root writes all 26 rows and both lookup tables, then reports `up to date` on the second run |
| AT-16 | Usage | Unknown argument, repeated verb, missing option value, unlocatable root, explicit root without the marker |
| AT-17 | No `check` verb | `check` is a usage error — the absence is the contract (§1) |

## 7. How it runs

```bash
dotnet run --project tools/gen-cultures                     # regenerate, from anywhere in the repo
dotnet run --project tools/gen-cultures -- --repo-root .    # explicit root
```

Then review the diff and commit `src/Rendlio.NumberFormats/CultureData.g.cs` — see
the unpublished culture-snapshot note for what to check when the data moves.
