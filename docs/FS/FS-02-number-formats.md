# FS-02 — Number, Date and Text Format Engine

**Purpose.** This module specifies `Rendlio.NumberFormats`: the engine that turns a cell's cached value plus its resolved number-format code into the exact display string (with colour, fill and skip metadata) that Excel would show and print. It is the single most fidelity-critical module: every visible cell value flows through it. It consumes format codes resolved by FS-01 (styles: `cellXfs/@numFmtId` → built-in table or `styleSheet/numFmts/numFmt/@formatCode`) and cached values from FS-01/Rendlio.Ooxml (`c/v`, `c/@t`), and feeds FS-03 (layout) with formatted segments, value class (alignment), and hash-fill eligibility.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M1 | Full four-section format grammar; all digit/date/text tokens; grouping and trailing-comma scaling; percent; scientific; fractions (variable + fixed denominator); colour modifiers (8 named + `[Color1..56]`); condition modifiers; locale modifiers `[$-LCID]` incl. currency literals; complete date/time tokens incl. elapsed `[h]/[mm]/[ss]` and fractional seconds; exact General algorithm; text `@` sections; boolean/error passthrough; `#####` fill rule; alignment classes; built-in numFmtId table 0–58; 1900/1904 date systems incl. leap bug; compiled-format caching; `--culture` engine culture | Recalculation (values always cached, URS M1) |
| M4 | No change (recalculated values from Rendlio.Recalc flow through the same engine unchanged) | — |
| M5 | CJK era tokens `g/gg/ggg/e/ee`, `[DBNum1..4]` numeral shaping; hardened non-Gregorian name data | — |
| OUT | — | Thai/Buddhist calendar `B1`/`B2` (detected, reported `unsupported`); natural-language `[ENG]`-style modifiers, and any other **bracketed letters-only** modifier §4's grammar table does not recognise (detected, token dropped, reported `unsupported` — §4). Bracketed content that is *not* letters-only and matches no recognised form is a malformed code, not an unsupported modifier: W2101 → General (§4) |

All M1 behaviour below is normative and complete enough to implement directly. Anything Excel-observable that is not fully pinned here is listed in Open decisions with a discovery task.

## 1. Position in the pipeline and API surface

`Rendlio.Layout` calls the engine once per rendered cell occurrence. The engine is pure and thread-safe: no globals, no clock, no randomness (determinism contract, FS-00).

```csharp
public enum CellValueKind { Blank, Number, Text, Boolean, Error }
public enum ExcelError { Null, Div0, Value, Ref, Name, Num, NA,
    GettingData, Spill, Calc, Field, Connect, Blocked, Python, Unknown }   // = FS-01 §4.3 CellError, the canonical 15 kinds
public readonly record struct CellValue(CellValueKind Kind, double Number, string? Text, ExcelError Error, bool Boolean);

public enum ValueClass { Number, Date, Text, Boolean, Error, Blank }

public abstract record OutSegment;
public sealed record OutText(string Text) : OutSegment;          // literal glyph run
public sealed record OutFill(char Ch) : OutSegment;              // '*x' — repeat Ch to fill remaining cell width (layout resolves count, min 0)
public sealed record OutSkip(char Ch) : OutSegment;              // '_x' — advance by the width of Ch in the cell font; emits no glyphs

public sealed record FormatResult(
    IReadOnlyList<OutSegment> Segments,
    uint? ColorOverride,             // 0xRRGGBBAA from [Red] etc.; null = use font colour from FS-01
    ValueClass Class,                // drives general-alignment and hash eligibility
    bool NumericHashEligible,        // true for Number/Date renderings (see §17)
    IReadOnlyList<FormatDiagnostic> Diagnostics);   // this occurrence's decisions; see "Reporting" below

// The module's report channel. Plain data only — no Rendlio.Report type crosses this boundary.
// DiagnosticStatus and DiagnosticSeverity are the subsets of FS-09's vocabularies this module can
// produce, spelled locally rather than referencing Rendlio.Report's FeatureStatus/WarningSeverity;
// the adapter maps each value 1:1 onto those (see "Reporting" below). The omissions are deliberate,
// not gaps: FeatureStatus.Rendered and .Skipped — a faithful rendering emits no diagnostic at all,
// and nothing this module does is outside conversion semantics — and WarningSeverity.Error, which
// no row of the Warning codes table carries.
public enum DiagnosticStatus { Approximated, Unsupported }
public enum DiagnosticSeverity { Info, Warn }

// One member per decision this FS names. Open for growth: a child landing a W21xx emitter adds the
// member(s) its Warning-codes row needs, one per distinct feature the row reports against.
// Every member states three things — its W21xx code, the Features.* id the adapter reports it
// against (or "no id"), and the status that goes with it — so the adapter looks each up instead of
// deriving it. This list is the exhaustive index; the § on each line is where the value was pinned.
public enum DiagnosticKind {
    InvalidFormatCode,              // W2101 | no id                | Status = null | §5 step 6
    CjkEraModifier,                 // W2102 | F-NUM-cjk-era        | Unsupported   | §4
    ThaiCalendarModifier,           // W2102 | F-NUM-thai-calendar  | Unsupported   | §4
    UnrecognisedBracketedModifier,  // W2102 | F-NUM-lang-modifier  | Unsupported   | §4
    LocaleHighBitsStripped,         // W2103 | F-NUM-locale         | Approximated  | §15 rule 1
                                    //   (§16's reserved-id half of W2103, and all of W2112
                                    //    and W2113, are NOT members of this enum: all three
                                    //    fire upstream of Compile — §5's carrier table)
    UnknownLocaleId,                // W2104 | no id                | Status = null | §15 rule 3
    NoConditionalSectionMatched,    // W2105 | no id                | Status = null | §6 step 1.4
    NegativeDateUnder1900,          // W2106 | no id                | Status = null | §10.1 / §10.5
    SubSecondPrecisionClamped,      // W2107 | no id                | Status = null | §4 (`s.0` row)
    ExtraFillTokenIgnored,          // W2108 | no id                | Status = null | §4 (`*x` row)
    FormatCodeTooLong,              // W2109 | no id                | Status = null | §4 Hostile limits
    SystemFormatExpanded,           // W2110 | F-NUM-locale         | Approximated  | §15 rule 2
    DateSerialOutOfRange }          // W2111 | no id                | Status = null | §10.1 rule 6

public sealed record FormatDiagnostic(
    DiagnosticKind Kind,                 // what was decided; maps to at most one feature id
    string Code,                         // the W21xx code from the §"Warning codes" table
    DiagnosticStatus? Status,            // null = warning only, no feature status to record
    IReadOnlyList<object?> MessageArgs); // template hole VALUES, in the order the table prints
                                         // them, unformatted — see Reporting consequence 3

public interface INumberFormatEngine
{
    // palette = the resolved 56-entry legacy indexed palette (indices 0–55, incl. any
    // workbook indexedColors override), supplied by FS-01 at hand-off (FS-01 §6.7.1)
    // so [ColorN] resolves (§14) while Rendlio.NumberFormats stays model-free.
    CompiledFormat Compile(string formatCode, CultureSpec culture, bool date1904,
                           IReadOnlyList<uint> palette);        // cached, see §5
    FormatResult Format(in CellValue value, CompiledFormat format);
}
```

Inputs fixed elsewhere: `date1904` from `xl/workbook.xml` `workbookPr/@date1904`; engine culture from CLI `--culture` (default `en-US`); format code string and the resolved legacy palette from FS-01. Colour override flows into the IR by layout writing `TextRun.rgba = ColorOverride ?? fontColor` (FS-08).

**Colours cross this boundary as bare `uint`.** `Rendlio.NumberFormats` is a leaf library with no project references (FS-00 §4), so it may not name a colour type owned by `Rendlio.Ir` or `Rendlio.Model`; colours enter and leave it as FS-00 §6's sRGB RGBA `uint` `0xRRGGBBAA`, which is exactly the hand-off shape FS-01 §6.7.1 publishes as `IndexedPalette.LegacyValues`. The module references no other Rendlio project.

**Reporting — the module returns diagnostics, it does not hold a `ReportBuilder`.** Every decision this module makes that FS-09 must publish travels out in the return value, as `FormatDiagnostic` on `CompiledFormat` (compile-time) or `FormatResult` (per-occurrence). The caller — FS-03 layout / `Rendlio.Engine`, which does reference `Rendlio.Report` — maps each diagnostic onto `ReportBuilder.Warn(code, severity, messageArgs, location)` and, when `Status` is non-null, `ReportBuilder.Add(featureId, status, location)`. This does not contradict FS-09 §6's "thread-safe accumulator **passed through all stages**": `Rendlio.NumberFormats` is a leaf *library called by* a stage, not a pipeline stage of its own, and the accumulator still reaches every stage — including the FS-03 layout stage that calls this module and performs the mapping. Four consequences, all normative:

1. **The feature-id mapping lives in the caller, not here.** `DiagnosticKind` is split finely enough that each member maps to **at most one** `Features.*` constant — one member per distinct feature a code reports against, which is why the single code W2102 has three members — because RENDLIO003 requires the id to be a generated `Features.*` reference *at the call site*, and a module-local table forwarding an id as a string is the indirection that rule exists to refuse. A member whose row records no feature status maps to none and carries `Status = null`. **Which id and which status each member carries is pinned by the § that defines it and restated exhaustively, one line per member, in the `DiagnosticKind` comments above** — the adapter looks it up, it never derives it. Five of the thirteen members carry an id and a status, across four ids (`F-NUM-cjk-era`, `F-NUM-thai-calendar`, `F-NUM-lang-modifier`, and `F-NUM-locale` for both §15 rules 1 and 2); the other eight carry `Status = null`, and for those the W21xx warning *is* the report entry for that path — which satisfies FS-00's no-silent-approximation rule, a `Warn` being a `ReportBuilder` entry like any other. That reading is what settles the two code-rejection paths, W2101 and W2109: an unusable format code is not an occurrence of any NUM feature, so there is nothing to grade `approximated`, and grading the substituted `General` program — whose own rendering is faithful — would be false. This is the merged `ColorDeviations` shape: `ColorResolver.Resolve` returns deviation flags from reference-free `Rendlio.Model` and `ColorReader` maps each to its `Features.*` constant where the markup was read (`src/Rendlio.Ooxml/ColorReader.cs`). Each child that lands a W21xx emitter adds its own `DiagnosticKind` member alongside its row in the Warning codes table; the enum grows with the front rather than being frozen here.
2. **Warning templates stay in this module, the `WarningMessageTable` does not.** FS-09 §6 requires a code → template table whose wording lives beside the owning module's code table. `WarningMessageDefinition`/`WarningMessageTable` are `Rendlio.Report` types, so `Rendlio.NumberFormats` publishes the W2100–W2199 rows as plain `(string Code, DiagnosticSeverity Severity, string Template)` triples next to the `DiagnosticKind` declaration, verbatim from the Warning codes table below — severity rides in the triple because `ReportBuilder.Warn` takes it and that table is where it is decided — and the same thin adapter in the referencing project builds the `WarningMessageTable` from them. The wording is still owned and versioned here; only the table's construction moves. `Rendlio.Ooxml`'s `ParseWarnings` is the in-module form of the same table and is not a counter-example — that project references `Rendlio.Report` and is not a leaf.
3. **Message arguments travel unformatted.** `MessageArgs` is `IReadOnlyList<object?>` — verbatim the parameter type of `ReportBuilder.Warn` — and each element is the hole's *value*, not a string this module rendered: W2104's `{lcid}` is the `int`, W2105's `{value}` the `double`. Two reasons, both binding. `WarningMessageTable.Format` applies `string.Format` under `CultureInfo.InvariantCulture` on purpose, because "a warning that reads differently on a German host would break golden fixtures" (`src/Rendlio.Report/WarningMessageTable.cs`); pre-stringifying here would move that conversion inside the one module in the pipeline that holds a `--culture` `CultureSpec`, putting it on the wrong side of a deliberate determinism chokepoint (FS-00 §3 R4). And a pre-stringified argument silently disables the format specifiers the Warning codes table below uses — `string` is not `IFormattable`, so W2104's `0x{lcid:X4}` prints `0x409` rather than `0x0409` the moment the argument arrives as `"409"`, making the documented wording unreachable. Pass the value; the table formats it.
4. **A diagnostic in a return value cannot be dropped**, which is the reason this shape was chosen over the alternative below; `Diagnostics` is never null and is empty when the module rendered the occurrence faithfully.

*Rejected alternative, recorded so it is not re-litigated.* The other candidate was to amend FS-00 §4 to name `Rendlio.Report` as the one reference a leaf engine module may take, and give the engine a `NumberFormatEngine(ReportBuilder)` constructor. It creates no cycle (`Rendlio.Report` is itself reference-free) and it satisfies FS-09 §6 literally, but it was rejected on three grounds: FS-00 governs and its leaf sentence is demonstrably satisfiable as written, so the bar for editing the governing architecture doc — that the constraint is *wrong* — is not met; the repo's practice is already more conservative than FS-00's text, in that `Rendlio.Model` is not even in the leaf list yet was deliberately kept reference-free for this exact problem ("a design goal, not a happy accident", an internal design note); and a `ReportBuilder` field would give the engine mutable shared state and bind an engine instance to one conversion, contradicting "the engine is pure" above and making the §5 cache something other than a pure memo.

Culture data snapshot (determinism): the engine never reads OS/ICU culture data at run time. A build-time generator snapshots the required fields from .NET 10 for the supported LCID set (§15 rule 4's 26) into a **committed generated source file**, `src/Rendlio.NumberFormats/CultureData.g.cs`, written by `tools/gen-cultures`:

```csharp
public sealed record CultureSpec(
    string Bcp47, string DecimalSep, string GroupSep, int[] GroupSizes,   // e.g. [3] en-US, [3,2] hi-IN
    string[] MonthNames, string[] MonthAbbr, string[] DayNames, string[] DayAbbr,
    string AmDesignator, string PmDesignator);
```

Generated C# rather than an embedded resource, and **committed rather than regenerated**: both halves are determinism decisions, not conveniences. Plain constants need no parsing step at run time, are visible to the analyzers (which do read generated code) and diff as data in review. And the committed file is the source of truth — nothing re-derives it during a build and CI must never regenerate-and-diff it, because ICU data varies by OS and ICU version, so such a gate would both go red on unrelated OS updates and make rendered output a function of the build machine, which is the coupling this snapshot exists to remove. Regeneration is a manual maintenance step; the generated header records the .NET runtime, host OS and ICU version the values came from. Procedure and review checklist: the unpublished culture-snapshot note.

Month and day names are snapshotted with the **Gregorian calendar forced**, whatever a culture's default calendar is. §10.1 decomposes serials as proleptic Gregorian in both date systems, so those arrays are indexed by a Gregorian month number; fa-IR's default is the Persian calendar (and ar-SA's was UmAlQura before newer CLDR data made it Gregorian), and without the forcing every such date would render the right index into a different calendar's names. §15.4's "ar-SA (numerals kept Latin in M1)" is about numerals only: digit shaping is neither snapshotted nor applied, while the separators are snapshotted verbatim like every other field.

## 2. Value model and classification

| Cached value (`c/@t`) | CellValueKind | Default handling |
|---|---|---|
| none or `n` | Number | full engine below |
| `s` (shared string), `str`, `inlineStr` | Text | §12 |
| `b` | Boolean | §13 — bypasses format |
| `e` | Error | §13 — bypasses format |
| absent `<v>` | Blank | empty output, class Blank |

Dates are not a storage type: a Number becomes class `Date` iff the applied section is a date/elapsed section (§10).

## 3. Format string structure: sections

A format code is 1–4 sections separated by `;` (a `;` inside `"…"` or after `\` does not split). Section count semantics **without explicit conditions**:

| Count | Section 1 | Section 2 | Section 3 | Section 4 |
|---|---|---|---|---|
| 1 | all numbers (minus sign auto-emitted for negatives) | — | — | — |
| 2 | v ≥ 0 | v < 0, applied to \|v\| — **no automatic minus**; the section must supply `-` or `()` itself | — | — |
| 3 | v > 0 | v < 0, applied to \|v\| (no auto minus) | v = 0 | — |
| 4 | v > 0 | v < 0 (\|v\|) | v = 0 | text |

An empty section (e.g. `0;;` zero section) renders the empty string — the value is hidden. More than 4 sections → invalid format (W2101, fall back to General).

**Text sections.** A section containing `@` is a text section. Text sections are removed from the numeric positional list above — **every one of them, not only the one a text value takes**, so `0;@;@` has `k = 1` and `0;0;@;@` has `k = 2`; numeric selection runs over the remaining sections in order. Text values use the first text section; if none exists, text renders as-is (its own characters, class Text). If **only** text sections exist, a numeric value is first converted to its General string (§11) and that string substitutes each `@` (class Text). Subtle mixed orderings are fixture-verified (OPEN-6).

## 4. Token grammar

Tokens are recognised per section, longest-match, left to right. Everything not matching a token below is invalid (W2101 → General fallback).

| Token | Meaning |
|---|---|
| `0` | Digit placeholder; pads with `0` when no significant digit |
| `#` | Digit placeholder; pads with nothing |
| `?` | Digit placeholder; pads with a space segment (width: OPEN-1) so decimals/fractions align |
| `.` | Decimal point; emitted as the culture's `DecimalSep`. Only the first `.` in the numeric body is the decimal point; later `.` are literals |
| `,` | Between two integer digit placeholders → enables grouping. Immediately after the **last** integer digit placeholder (one or more, before `.`, `E`, `%`, `/` or section end) → each such comma divides the value by 1000 (§7 step 2). Elsewhere → literal comma |
| `%` | Each occurrence multiplies the value by 100 and emits the literal `%` at its position (quoted `"%"` does not scale) |
| `E+` `E-` `e+` `e-` | Scientific notation marker (§8). `E+` always emits exponent sign; `E-` emits sign only when negative. The marker character is emitted as written in the code |
| `/` | In a numeric section with digit placeholders on both sides → fraction separator (§9). In date sections and elsewhere → literal |
| `*x` | Fill: repeat character `x` to fill remaining cell width (`OutFill`). Only the first `*` per section is honoured; later ones emit nothing (W2108, info; OPEN-8) |
| `_x` | Skip: advance by the width of `x` without drawing (`OutSkip`) — used to align `()` accounting formats |
| `\x` | Emit `x` literally. Dangling `\` at section end is dropped |
| `"lit"` | Emit contents literally (no token recognition inside). Unterminated quote → invalid (W2101) |
| `@` | Text placeholder (§12). `@` in a section that also contains digit or date tokens → invalid (W2101) |
| `$ + - / ( ) : space ! ^ & ' ~ { } < > =` | Literal without quoting |
| `General` (case-insensitive) | Render the value per §11 at this position |
| `[Black] [Blue] [Cyan] [Green] [Magenta] [Red] [White] [Yellow]`, `[ColorN]` | Colour modifier (§14) |
| `[<op><number>]` | Condition modifier, op ∈ `< <= > >= = <>`, number = optional sign, digits, optional `.digits`, optional `E±digits` (§6) |
| `[$text-LCID]` | Locale/currency modifier (§15) |
| `y yy yyy yyyy…` | Year: 1–2 `y` → 2-digit; ≥3 → 4-digit |
| `m…` (run 1–2) | Month number or minute — disambiguation §10.3 |
| `mmm mmmm mmmmm` | Month abbr / full name / first grapheme of full name; runs ≥6 behave as `mmmm` |
| `d dd` | Day 1–31 / zero-padded |
| `ddd dddd` | Day abbr / full name; runs ≥5 behave as `dddd` |
| `h hh` | Hour (24h, or 12h when AM/PM present); runs ≥3 behave as `hh` |
| `s ss` | Second; runs ≥3 behave as `ss` |
| `s.0` `ss.00` `ss.000` | Fractional seconds, 1–3 decimals; >3 clamps to 3 (W2107) |
| `[h] [hh] [m] [mm] [s] [ss]` | Elapsed hours/minutes/seconds (§10.5) |
| `AM/PM` (any letter case), `A/P`, `a/p` | 12-hour switch + designator (§10.4) |
| `g gg ggg e ee`, `[DBNum1..4]` | CJK era / numeral shaping — M5. In M1: detected, section renders with these tokens dropped, feature `F-NUM-cjk-era` reported `unsupported`, W2102 |
| `B1 B2` | Thai/Buddhist calendar — OUT. Detected, dropped, reported `unsupported`, W2102 |
| `[` letters `]` not matching any bracketed form above | Unrecognised bracketed modifier — the `[ENG]`-style natural-language family and anything else in **letters-only** brackets this table does not name — OUT. Detected, token dropped, the section otherwise renders, reported `unsupported` against `F-NUM-lang-modifier`, W2102. See the note below |

**Unrecognised bracketed modifiers (the `[ENG]` rule), stated by exclusion.** FS-02's Scope lists `[ENG]`-style natural-language modifiers as OUT but *detected and reported*, and that is only reachable if the grammar can match them. Their full set is not pinned anywhere this FS can cite, and enumerating it from memory would be a guess — so the row is defined by what this table **does** recognise: a bracketed token whose content is letters and which matches none of the bracketed forms above (colour name, `[ColorN]`, condition, `[$…-LCID]`, elapsed `[h]/[mm]/[ss]`, `[DBNumN]`) is an unrecognised modifier and takes the `B1`/`B2` treatment. Three boundaries this deliberately does not cross:

- **A recognised form with a bad operand stays W2101 → General.** `[Color99]` (§14, N outside 1–56), a malformed condition, a malformed `[$…]`: the grammar matched, the operand did not. Those are invalid codes, not unsupported modifiers, and the distinction is what keeps W2101 meaningful.
- **The widening is intentional and is the decision, not a slip.** By exclusion this row also catches a bracketed token that is simply a typo. Dropping one token and rendering the rest of the section, with an `unsupported` status naming it, is a smaller fidelity loss and a more informative report than discarding a 95 %-renderable code for `General` — and it is the treatment `B1`/`B2` already get for the same reason. What Excel actually *prints* for such a code is **OPEN-11**; until that is measured this is the documented fallback, not a claim about Excel.
- **Bracketed content that is not letters-only stays W2101 → General.** `[ENG2]`, `[??]`, `[123]`. The exclusion is scoped to letters because the `[ENG]` family is a natural-language *name* family; widening the row to arbitrary bracketed bytes would swallow codes that are merely malformed, which is the same line the `[Color99]` boundary draws. The **Scope OUT row is quantified identically**, so the two statements say one thing and neither promises a treatment this grammar cannot reach. If OPEN-11 finds that Excel accepts non-letter spellings in this family, its measured grammar replaces this row and the Scope row together.

This row reports against `F-NUM-lang-modifier`, an id of its own rather than an existing one: `F-NUM-thai-calendar` is the wrong name for it, and `F-NUM-locale` is the `[$cur-LCID]` syntax, whose `supported` occurrences must not be diluted by `unsupported` ones from a different syntax. The tokenizer never spells it: under §1's reporting contract the module emits `DiagnosticKind.UnrecognisedBracketedModifier` and never names a `Features.*` constant, which the report adapter on the FS-03 side does.

**Hostile limits.** Format code > 255 UTF-16 units → invalid (W2109 → General). This limit and §5's 10 000-entry cache capacity are both registered in **FS-12 §5**'s canonical limit registry as FS-02-owned rows — FS-12 §5 is where an operator looks a limit up, this module defines and enforces it — and **neither takes a `RENDLIO_MAX_*` override**: raising the 255 cap on one machine would make the same workbook render differently there than elsewhere (FS-00 §3 R4), and the cache capacity is output-neutral, so an override would change nothing observable. FS-12 §5 carries the full ruling. At most one condition on each of sections 1–2; a condition on section 3+ → invalid (W2101).

## 5. Compilation: grammar → `CompiledFormat`, and caching

```csharp
public sealed record CompiledFormat(FormatSection[] Sections, bool HasConditions, int TextSectionIndex /* -1 none */,
    IReadOnlyList<FormatDiagnostic> Diagnostics /* compile-time; a property of the cache key, see Caching */,
    bool Date1904 /* the third component of the cache key, carried because §10.1 needs it at Format time */,
    string FormatCode /* the code compiled, verbatim; also a property of the cache key — see below */);
public enum SectionKind { Number, Scientific, Fraction, Date, Elapsed, Text, General, LiteralOnly }
public sealed record SectionCondition(CondOp Op, double Operand);
public sealed record FormatSection(
    SectionCondition? Condition, SectionKind Kind, FormatToken[] Tokens,
    NumberSpec? Number, CultureSpec Culture /* section culture: [$-LCID] else engine */,
    uint? Color, bool TwelveHour, bool Elapsed1904Negatable);

public abstract record FormatToken;
public sealed record DigitToken(char Placeholder, DigitZone Zone) : FormatToken;   // Zone: Int, Frac, Exp, FracNum, FracDen
public sealed record LiteralToken(string Text) : FormatToken;
public sealed record FillToken(char Ch) : FormatToken;
public sealed record SkipToken(char Ch) : FormatToken;
public sealed record DecimalPointToken : FormatToken;
public sealed record PercentToken : FormatToken;
public sealed record ExponentToken(bool AlwaysSign, char Marker, int MinDigits) : FormatToken;
public sealed record FractionSlashToken : FormatToken;
public sealed record TextAtToken : FormatToken;
public sealed record GeneralToken : FormatToken;
public sealed record DateToken(DateField Field, int Length) : FormatToken;
public enum DateField { Year, MonthNum, MonthAbbr, MonthFull, MonthInitial, DayNum, DayAbbr, DayFull,
    Hour, Minute, Second, SubSecond, AmPm, ApShort, ElapsedHour, ElapsedMinute, ElapsedSecond }

public sealed record NumberSpec(int IntPlaceholders, int FracPlaceholders, bool Grouping, int ScaleCommas,
    int PercentCount, int ExpDigits, FractionSpec? Fraction);
public sealed record FractionSpec(int NumDigits, int DenDigits, int? FixedDenominator, bool HasIntegerPart, bool ZeroForced /* '0' placeholders present */);
```

Compilation steps: (1) split sections honouring quotes/escapes; (2) tokenize each section per §4; (3) classify `SectionKind` — Date/Elapsed if any DateToken, Text if `@`, Fraction if FractionSlashToken, Scientific if ExponentToken, LiteralOnly if no placeholders at all, else Number; (4) run the m/mm disambiguation pass (§10.3); (5) pre-compute `NumberSpec` (placeholder counts, grouping flag, trailing-scale commas, percent count); (6) validate; on any violation record a W2101 `FormatDiagnostic` on `CompiledFormat.Diagnostics` and substitute the compiled `General` program. That diagnostic carries **`Status = null`**: an invalid format code is not an occurrence of any NUM feature, so there is nothing to grade `approximated`, and grading the substituted `General` program — which renders faithfully on its own terms — would be false. The W2101 warning is this path's whole report entry (§1 consequence 1; §4's W2109 rejection is the same shape). The module records; the caller reports, once per distinct format code per conversion (see Caching).

`CompiledFormat.Date1904` carries the third component of the cache key onto the program itself: §10.1's serial mapping is a different function under each date system and `Format` takes only the value and the program, so the program has to say which system it was compiled for. It stores nothing new — `FormatSection.Elapsed1904Negatable` is `Kind == Elapsed && Date1904` precomputed — and it cannot disagree with the key that produced it.

**Caching.** `Compile` memoises in a `ConcurrentDictionary` keyed by `(formatCode, culture.Bcp47, date1904)` — the palette is workbook-constant, so it does not enter the key (the cache lives per conversion) — capacity **10 000 entries** with LRU eviction (hostile files can carry thousands of distinct custom formats; eviction is silent). Compiled programs are immutable and shared across threads. The capacity is registered in FS-12 §5's limit registry as an FS-02-owned row and takes **no `RENDLIO_MAX_*` override** — the ruling and its reasoning are in §4's Hostile limits paragraph.

**Caching vs diagnostics (normative — the cache must not change what the report says).** `CompiledFormat.Diagnostics` is a deterministic function of the cache key, so it is complete, immutable and safe to cache: a cache hit returns the same list and **loses nothing**. Reporting is the caller's, and the caller reports a `CompiledFormat`'s diagnostics **exactly once per distinct cache key per conversion** — it holds a per-conversion set of already-reported keys and reports only on first sight. Two consequences that must hold:

- A cache **hit** re-reports nothing. FS-09 §6 aggregates `(featureId, status)` into a `count` with up to 20 locations, so re-reporting per rendered cell would inflate a published count — a wrong number in the compat report, not a cosmetic issue.
- A cache **eviction** followed by a recompile re-reports nothing either, because the already-reported set is the caller's and is never evicted. This is what makes the capacity output-neutral, and it is the premise of the no-override ruling above: change the capacity and the report is byte-identical.

**`FormatCode` on the compiled program, and why it is a field rather than a caller's argument.** Every compile-time diagnostic can fill its own `'{code}'` hole from `Compile`'s own argument, so the record above did not need the code for them. W2105 is the one that does: it rides on `FormatResult` (the carrier table below), its template is `Value {value} matched no conditional section in '{code}'; cell hashed`, and `Format(in CellValue, CompiledFormat)` receives only a value and a compiled program. §1 consequence 3 requires the hole *values* to leave this module unformatted, so the code has to be reachable from the program — splitting a template's arguments between the module and its caller would put half of one message on each side of the reporting seam and make the published wording unbuildable from either. It is the key's first component, so it is a property of the cache key exactly as `Diagnostics` is: a cache hit returns the same string, and nothing about caching changes.

Which code rides where, exhaustively over the Warning codes table:

| Diagnostic | Carrier | Reported |
|---|---|---|
| W2101, W2102, W2107, W2108, W2109 | `CompiledFormat.Diagnostics` | once per distinct cache key per conversion |
| W2104, W2110, and W2103's LCID-high-bits half (§15 rules 1–3) | `CompiledFormat.Diagnostics` | once per distinct cache key per conversion |
| W2103's reserved-built-in-id half (§16.2), W2112 (§16.3) and W2113 (§16.4) | none of them — all three fire at **id → code** resolution, which is upstream of `Compile` | once per distinct `numFmtId` per conversion, by **FS-01 §6.3**'s id → code resolution in `Rendlio.Ooxml` — which references `Rendlio.Report` and is not a leaf. Nothing in `Rendlio.NumberFormats` emits either, and neither has a `DiagnosticKind` member. The first two are independent: an id can owe both, and a reserved id aliasing a machine-composed one does (§16.3). The **last two are exclusive** — they are the two answers to one question, and §16.4 states which an id takes |
| W2105, W2106, W2111 | `FormatResult.Diagnostics` | every occurrence; FS-09 §6's aggregation collapses them, and each carries its own cell location |

**"Per conversion" reads "per run", and a `diagnose` is the other run.** FS-09 §5 gives `rendlio sheets diagnose` a pass over this module: it compiles the code every cell carrying a value names, once per code, and publishes what `CompiledFormat.Diagnostics` carries at the first cell that carried the code — so every row above whose carrier is the compiled program reaches a diagnose report at the cadence stated, counting codes rather than cells. What the two runs can differ on is the set of codes, never the cadence: a conversion reports the codes of the cells it lays out and a diagnose those of every cell the file holds a value in, so a code that only cells no page lays out carry is reported by the diagnose alone — FS-09 §5 states it among the places the two verbs part — while a code no cell names, or only blank cells name, is compiled by neither, §13 rendering a blank as nothing whatever its code. The `FormatResult.Diagnostics` row does **not** reach a diagnose: those are a reading of a *value* under a code, FS-09 §2 attributes each to the cell that carried it, and a run that formats no value has none. The id → code row is upstream of `Compile` and is published by FS-01 §6.3's read, which both verbs run. Nothing here is a second cadence; it is this one asked of a run that formats no value.

## 6. Section selection algorithm (numbered, normative)

Input: numeric value `v`, non-text sections `S[0..k-1]` in original order (**every** text section removed, §3 — so no `S[i]` is ever a text section and no sub-step below can select one).

1. If any of `S[0]`, `S[1]` carries an explicit condition → **conditional mode**:
   1. If `S[0]` has condition `C0` and `C0(v)` is true → apply `S[0]` to `v` **sign-preserved**.
   2. Else if `S[1]` exists and has condition `C1` and `C1(v)` → apply `S[1]` to `v` sign-preserved.
   3. Else if a later unconditional section exists (first of `S[1]`/`S[2]` without a condition) → apply it to `v` sign-preserved. *(Unmatched-negative minus-sign rule: in conditional mode the value is never negated by selection; a negative value therefore renders with an automatic leading `-` per §7 step 8 — e.g. `[>=100]"big";0` with −3 → `-3`.)*
   4. Else (every section conditional, none matched) → output is a hash fill: `Segments = [OutFill('#')]`, `NumericHashEligible = true`, emit W2105. Char count resolved by layout (OPEN-3).
2. Otherwise **implicit mode**:
   1. k = 1 → apply `S[0]` to `v` (auto minus for negatives per §7 step 8).
   2. k = 2 → `v ≥ 0`: apply `S[0]` to `v`; `v < 0`: apply `S[1]` to `|v|` (no auto minus — sign must come from section literals).
   3. k ≥ 3 → `v > 0`: `S[0]`(v); `v < 0`: `S[1]`(|v|); `v = 0`: `S[2]`(0).
3. Condition evaluation uses the raw (unscaled) value `v` with IEEE comparison; `<>` is `!=`; `=` uses exact double equality.

## 7. Numeric rendering (plain Number sections)

All decimal work is done on a 15-significant-digit decimal string, never on doubles, to reproduce Excel's display arithmetic:

**decimal15(x):** (1) `x.ToString("R", invariant)`; (2) parse to (sign, digits, exponent); (3) if more than 15 significant digits, round half-away-from-zero at the 15th; (4) return the exact decimal triple. All subsequent scaling/rounding is exact decimal-string arithmetic.

**Where the triple is taken (normative; reconciles the sentence above with the step order below).** Steps 2 and 3 are written as arithmetic on `v'` and step 4 names the triple, which read as a sequence would scale in binary first. They do not: the double is converted by `decimal15` **once**, before either scaling, and each trailing comma and each `%` is then an exponent shift on the triple — so `×100^PercentCount ÷ 1000^ScaleCommas` is the single exact shift `×10^(2·PercentCount − 3·ScaleCommas)`, in either order. This is what "never on doubles" requires, and it is the only reading under which step 2's ÷1000 is exact. The two orders agree wherever the binary division is exact, so every §18 row holds under either; where they differ this one is the exact answer. The same rule governs §8 step 1, which enters at "after §7 steps 1–4".

Render steps for value `v` under section `S`:

1. `v' = v` (already negated by §6 where applicable).
2. Trailing-comma scaling: `v' = v' / 1000^ScaleCommas`. (Rule of §4: only commas immediately after the last integer digit placeholder scale; `#,##0,,` has grouping **and** ÷10⁶.)
3. Percent: `v' = v' × 100^PercentCount`.
4. `D = decimal15(v')`.
5. Round `D` half-away-from-zero to `FracPlaceholders` fraction digits; carries propagate into the integer digits naturally (e.g. `9.96` under `0.0` → `10.0`).
6. Integer emission, right-to-left assignment: the rightmost integer placeholder gets the rightmost digit, and so on; **all surplus high-order digits are emitted at the leftmost integer placeholder** as one run. `0` pads missing positions with `0`; `?` pads with a space segment; `#` pads with nothing. If the integer part is zero and the format supplies no forced integer digit (`#.##` style), no integer digit is emitted (0.5 → `.5`). A section with **no** integer digit placeholder at all (`.00`) has no site this step names for the digits; the value-preserving fallback ships and **OPEN-18** carries the probe.
7. Grouping: if `Grouping`, insert the culture `GroupSep` between emitted integer digits at positions given by `GroupSizes` counted from the right over the full digit run (surplus digits included): en-US `1234567` under `#,##0` → `1,234,567`.
8. Sign: if the value being rendered is negative, emit `-` immediately before the first character of the numeric core (first integer digit, or the decimal point when no integer digit) — after any leading literals: `"x"0.0` on −5 → `x-5.0`. Two things this wording leaves open ship as documented fallbacks: which character the minus precedes when `?` pads sit left of the first digit (**OPEN-16**), and whether "the value being rendered" is the cell's value or step 5's rounded one — i.e. whether −0.04 under `0.0` prints `-0.0` (**OPEN-17**).
9. Fraction digits left-to-right per placeholder; `0` forces, `?` space-pads, `#` drops trailing insignificant zeros beyond the rounded digits.
10. Literals, fills and skips are emitted at their token positions. Percent tokens emit `%` where they sit.
11. Sections with **no** digit placeholders (LiteralOnly, e.g. `"n/a"` or `;;;`) emit only their literals — the value is not shown.

## 8. Scientific notation

Let `i = IntPlaceholders` in the mantissa (before `.`), `f = FracPlaceholders`, `xd = ExponentToken.MinDigits`.

1. `v' = value after §7 steps 1–4`. If `v' = 0`: mantissa 0, exponent 0.
2. `e0 = floor(log10(|v'|))` computed on the decimal15 digits (position of first significant digit), not via floating log.
3. `exp = i × floor(e0 / i)` — for `i = 1` this is plain normalised scientific; for `i = 3` (`##0.0E+0`) exponents snap to multiples of 3 (engineering).
4. `mant = v' / 10^exp` (decimal shift), rounded half-away to `f` fraction digits.
5. If `|mant| ≥ 10^i` after rounding: `mant /= 10^i`, `exp += i`, re-round.
6. Emit mantissa per §7 steps 6–9; emit the marker char as written; emit exponent sign (`E+`: always; `E-`: only if negative); emit `|exp|` zero-padded to `xd` digits (more digits emitted if needed).

## 9. Fractions

Applies when the section has `FractionSlashToken`. Definitions: `HasIntegerPart` = integer digit placeholders exist before the fraction group; digit budgets `NumDigits`, `DenDigits`; optional `FixedDenominator` when the code has literal digits after `/` (e.g. `?/16`).

None of the six steps below has a decimal point, so a section that puts an **integer** digit placeholder to the right of one — `0.0 ?/?`, `#,##0.00 ?/?` — is rejected as a grammar violation (W2101 → General, **OPEN-15**): the placeholder still counts into `IntPlaceholders`, and §7 step 6's right-to-left assignment would fill it, printing 2.5 as `0.2 1/2` and 1234.5 as `1,2.34 1/2` — a different number with no W21xx code to report it. A point with no integer placeholder to its right moves no digit between slots and stays legal: it is §7 step 8's second sign site (`#. ?/?` on −0.5 is `-. 1/2`, step 1) and it may sit between the integer part and the numerator (`?.?/?` on 2.5 is `2.1/2`).

1. Work on `a = |v'|` (sign per §6/§7 step 8). If `HasIntegerPart`: `i = floor(a)`, `f = a − i`; else `i = 0`, `f = a` (improper fraction). Step 8's parenthetical names §7's own two sign sites and a fraction has a third: where no integer digit is shown (`# ?/?` on −0.5) the **numerator's first digit** is its main clause's "first character of the numeric core" — dropping the minus for want of a site the parenthetical names would be a wrong value with no W21xx code to report it, which FS-00 §3 forbids. Which character the minus precedes here is measured by **OPEN-16**, the row that owns step 8's placement wherever the parenthetical does not reach.
2. **Fixed denominator `den`:** `num = roundHalfAway(f × den)`. If `num = den`: `num = 0`, carry `i += 1`.
3. **Variable denominator:** `Dmax = 10^DenDigits − 1`. Best rational approximation of `f` by continued fractions:
   1. `p0=0, q0=1; p1=1, q1=0; x = f` (exact decimal → rational on the 15-digit value).
   2. Loop: `a_k = floor(x)`; `p2 = a_k·p1 + p0`; `q2 = a_k·q1 + q0`; if `q2 > Dmax` break; shift (`p0,q0 ← p1,q1; p1,q1 ← p2,q2`); if `x = a_k` break (exact); `x = 1/(x − a_k)`.
   3. If the loop broke on `q2 > Dmax`: compute the largest semiconvergent `j = floor((Dmax − q0)/q1)`, candidate `(p0 + j·p1)/(q0 + j·q1)`.
   4. `best` = whichever of convergent `p1/q1` and the semiconvergent is closer to `f`; on an exact tie choose the smaller denominator (tie behaviour fixture-verified, OPEN-2).
   5. If `best = 1/1`: carry `i += 1`, numerator 0.
4. If numerator = 0 (including `f = 0`): with `?` placeholders the whole fraction area (numerator, `/`, denominator, surrounding `?`) is replaced by `OutSkip` segments of the corresponding characters — `5` under `# ?/?` prints as `5` followed by blank space, keeping columns aligned. With `0` placeholders the fraction is forced: `5` under `# 0/0` → `5 0/1`.
5. Padding: numerator `?` pads on the **left**, denominator `?` pads on the **right** (alignment); `#` pads nothing; `0` pads zeros. A denominator `0` is a digit rather than a blank, so the digit run's right edge sits at or past the **rightmost denominator `0`**: `?/00` on 0.5 prints `1/02`, and leaving that `0` to pad after the digits would print `1/20` — a wrong value with no W21xx code to report it, which FS-00 §3 forbids. How far the run shifts, and what the placeholders left of it emit, is **OPEN-24**: the minimal shift ships, each remaining placeholder padding per its own character, so `?/?0` on 0.5 is `1/·2` and `#/#0` is `1/2`.
6. Improper mode (`?/?` with no integer part): approximate `a` itself; the numerator may exceed its digit budget and is emitted in full (e.g. 3.5 under `??/??` → `7/2`). Steps 2 and 3.5's carries do **not** run in this mode: `i += 1` has no placeholder to reach and carrying would take the value with it, so the fraction keeps the whole value (`?/2` on 0.8 is `2/2`). That reading and its probe are **OPEN-23**.

## 10. Date and time rendering

### 10.1 Serial mapping

1904 system (`date1904=1`): date = 1904-01-01 + `floor(serial)` days, proleptic Gregorian; weekday = table `[Fri,Sat,Sun,Mon,Tue,Wed,Thu][serial mod 7]`. Negative serials are legal in 1904 and display with a leading `-` — in date sections as well as elapsed ones (rule 7 below, §10.5 rule 4).

1900 system: reproduce Excel's leap bug exactly:

1. `serial < 0` → the whole cell renders as hash fill, W2106 (`NumericHashEligible` true). **Confirmed** (Excel 16.0.20326.20100): RE-34's 1900 control hash-filled every negative it was given — −0.5, −1, −1.5, −2.25, −1×10⁻⁷ and −36 — under every date and elapsed code it carried. Evidence the unpublished oracle-probe record FS-01-open-4-10 §7. **The `serial` this rule tests is the value the cell carries, read ahead of §10.2 step 2 and not step 2's rounded count.** That is what the −1×10⁻⁷ row measures: step 2 rounds that magnitude to zero at every unit either kind of section can display, so a rule 1 applied to the rounded serial would find it non-negative and print `1/0/1900` for a value Excel refuses. The two readings agree on every other value in the grid and part only below half a displayed unit, which is why the row was needed. Rule 7 and §10.5 rule 4 read their own sign off `v` in the same place and for the same reason, so all three ask one question of one number. §10.2 step 2's remaining unmeasured half is its **non-negative** arm's day-level rounding, and that alone is **OPEN-20**.
2. `0 ≤ serial < 60` → date = 1899-12-31 + serial days; `serial = 0` is the fictitious 1900-01-**00**: year 1900, month 1, day token renders `0`.
3. `serial = 60` → the fictitious 1900-02-29: month 2, day 29.
4. `serial > 60` → date = 1899-12-30 + serial days (real Gregorian from 1900-03-01 on).
5. Weekday for **all** 1900-system serials: `[Sat,Sun,Mon,Tue,Wed,Thu,Fri][serial mod 7]` (Excel believes 1900-01-01 was a Sunday; this table reproduces that, and coincides with real weekdays from serial 61 on).
6. **Serials with no calendar date that rules 1–5 do not word** — `serial > 2 958 465` (1900) or `serial > 2 957 003` (1904), both of which are 9999-12-31 — render as hash fill, **W2111** (`NumericHashEligible` true). This rule is the remainder of FS-01 §4.4, the normative serial mapping rules 1–4 restate: that function returns `InvalidDate` for these two cases as well as for rule 1's, and above the bound rule 4's unbounded `1899-12-30 + serial` would otherwise run on into years no `yyyy` token can print. Rule 1 words the 1900-negative half and rule 7 the 1904-negative one, so this rule is what leaves nothing silent. Both of its cases remain unmeasured: **OPEN-19**. **A negative serial under 1904 in a date section used to be a third case of this rule and is not one any more** — RE-34 measured it, Excel renders it, and rule 7 words what it renders.

7. **1904 only: a negative serial renders behind a leading `-`, in a date section as in an elapsed one.** Emit the minus ahead of the **whole** rendering — so a section opening with a literal renders it before that literal — then apply the rules above to `|S|`. This is §10.5 rule 4's own rule reaching date sections, and both are **Excel-verified**: RE-34 read a 7×7 value×format grid back out of licensed Excel in each date system, and under 1904 `-1` prints `-1/2/1904` under `m/d/yyyy`, `-36` prints `-2/6/1904`, `-2.25` prints `-1/3/1904`, `-0.5` and `-1×10⁻⁷` both print `-1/1/1904`, and `d-mmm-yy` gives `-2-Jan-04`, `-6-Feb-04`, `-3-Jan-04` and `-1-Jan-04` for the same values. The 1900 control hash-filled every one of them under every code, so rule 1's asymmetry with this rule is observed rather than assumed. Evidence the unpublished oracle-probe record FS-01-open-4-10 §7, at Excel 16.0.20326.20100. Two things that grid pins, and this rule therefore words:
   - **The sign is read off `v` itself, ahead of §10.2 step 2.** `-1×10⁻⁷` rounds to a magnitude of zero at every unit either kind of section can display and still prints `-1/1/1904` and `-0:00`, so a rounding that loses the magnitude does not lose the minus with it.
   - **The serial `|S|` maps through is `floor(|S|)` — §10.1's own operator — and not §10.2 step 2's nearer day.** `-1.5` prints the date of serial 1 and `-0.5` the date of serial 0, where rounding to the nearer day gives serials 2 and 1. Step 2's stated reason for existing is a *displayed* time carrying into the day, and a date-only section displays none; a section that does display one keeps step 2 at that finer unit, so `u = 86 400 s` is the only unit at which the two arms differ. Step 2's **non-negative** arm is untouched here and ships as written — **OPEN-20**, which this grid now bears on from one side. The grid carries no negative whose day fraction is above ½, so it does not tell `floor` apart from a rounding whose ties go toward zero; **OPEN-20** carries that too, and `-1.75` under `m/d/yyyy` is the cell that settles it.

   FS-01 §4.4's `S < 0 → InvalidDate` gate is **not** narrowed by this rule and does not need to be. The mapping is asked about `|S|`, which is non-negative — exactly as §10.5 rule 4 has always asked it about `|t|` without §4.4 moving. What a negative serial *means* on a calendar is unchanged (nothing, in either system); what moved is what a date section *prints* for one, which is §10's business. The other consumer of that gate, the CF module's `timePeriod` evaluation, is therefore untouched (FS-04 §5.7 and its OPEN 21 (a)).

### 10.2 Rounding and decomposition (numbered)

1. Finest displayed unit `u`: subsecond token `.0..000` → `10⁻ⁿ s`; else any `s` → 1 s; else any minute → 60 s; else any hour → 3600 s; else 86400 s (date-only). One unit per section: a section spelling a **second** subsecond field is W2101 → General at compile time (OPEN-15), because two fields ask this step for two units at once.
2. `t = roundHalfAway(v × 86400 / u) × u / 86400` — rounding **before** decomposition so 23:59:59.6 under `hh:mm` correctly rolls to the next day. The step is unconditional, so it also runs at step 1's `u = 86400 s`: a **date-only** code rounds its serial to the nearer day, and `44927.75` therefore prints `2023-01-02` under `yyyy-mm-dd` and `1/1/2023 18:00` under `m/d/yyyy h:mm`. That composition is what ships and is unmeasured — **OPEN-20**. **The step never decides a sign.** §10.1 rule 1, §10.1 rule 7 and §10.5 rule 4 all read `v`'s sign ahead of this step, so a magnitude this rounding takes to zero neither renders a 1900 negative nor drops a 1904 minus (measured: −1×10⁻⁷ hashes under 1900 and prints `-1/1/1904` and `-0:00` under 1904). A consequence worth naming: step 3's `floor(t)` therefore never sees a negative `t`, because rule 1 has refused one arm and rule 7 has taken the sign off the other, so at step 3 `floor` and plain truncation coincide.
3. `serial = floor(t)`; `dayFrac = t − serial`; map serial per §10.1.
4. `secOfDay = dayFrac × 86400` (exact after step 2). `h24 = floor(secOfDay/3600)`, `min = floor(secOfDay/60) mod 60`, `sec = floor(secOfDay) mod 60`, `subsec = secOfDay − floor(secOfDay)` rendered to n digits (already rounded).

### 10.3 `m` vs `mm` disambiguation (numbered, exact)

1. List the section's date-field tokens in order, ignoring literals, fills, skips and bracket modifiers other than elapsed tokens.
2. For each `m` run of length 1–2: it is **minutes** iff (a) the nearest date-field token before it is an hour token (`h`, `hh`, `[h]`, `[hh]`), **or** (b) the nearest date-field token after it is a seconds token (`s`, `ss`, or a subsecond token). Otherwise it is **month number**.
3. Runs of length ≥3 are always month names (§4 table). `[m]`/`[mm]` are always elapsed minutes.

Examples: `h:mm` → minutes; `mm:ss` → minutes; `m/d/yyyy h:mm` → first run month, second minutes; `yyyy-mm-dd` → month.

### 10.4 12-hour switching

If the section contains `AM/PM`, `A/P` or `a/p` anywhere, all hour tokens render 12-hour: `h12 = ((h24 + 11) mod 12) + 1`. `AM/PM` (any letter case in the code) renders the culture designators (`AM`/`PM` in en-US); lowercase-designator behaviour is fixture-verified (OPEN-7). `A/P` renders `A`/`P` and `a/p` renders `a`/`p` (case as written). Without any such token, `h` renders 0–23.

### 10.5 Elapsed `[h] [mm] [ss]` with rollover math

1. The **first** elapsed token in the section absorbs all higher units: `[h]` → `floor(t × 24)`; `[m]` → `floor(t × 1440)`; `[s]` → `floor(t × 86400)` (t from §10.2 step 2).
2. Subsequent smaller-unit tokens are modulo their parent: after `[h]`, `mm` = `floor(t×1440) mod 60`, `ss` = `floor(t×86400) mod 60`; after `[mm]`, `ss` = `floor(t×86400) mod 60`.
3. Two-letter bracket forms zero-pad to 2 digits; values wider than the pad emit in full (`[h]:mm` on 1.5 → `36:00`).
4. Negative `t`: 1900 system → hash fill W2106; 1904 system → emit `-` then rules 1–3 on `|t|`. The sign is emitted ahead of the **whole** rendering, so a section opening with a literal renders the `-` before it. **Both arms are Excel-verified.** RE-34 read a 7×7 value×format grid back out of licensed Excel in each date system: under 1904 `-1.5` prints `-36:00` under `[h]:mm`, `-2160:00` under `[mm]:ss` and `-36:00:00` under `[h]:mm:ss`; under 1900 every negative hash-filled under every elapsed code. Evidence the unpublished oracle-probe record FS-01-open-4-10 §7, at Excel 16.0.20326.20100 — which also found this rule's rule reaching **date** sections, where **§10.1 rule 7** now words it. The sign is read off `v` ahead of §10.2 step 2 for the reason rule 7 gives, and **on both arms**: `-1×10⁻⁷` counts zero units at every elapsed unit and still prints `-0:00` under 1904 and still hash-fills under 1900, so neither arm may be decided from step 2's count.
5. **The section's other time tokens are rule 2's rule, applied to the spellings rule 2 does not name.** A plain `h`/`hh` renders `floor(t×24) mod 24`, a plain `m`/`mm` (minutes per §10.3) `floor(t×1440) mod 60`, a plain `s`/`ss` `floor(t×86400) mod 60`, and a §10.6 subsecond field the already-rounded remainder — which are §10.2 step 4's own fields, because `24·floor(t)`, `1440·floor(t)` and `86400·floor(t)` are multiples of 24, 60 and 60. An elapsed token that is **not** the first is reduced the same way, so `[mm]:[h]` counts every minute and then reads the hours modulo the day. §10.4's designators render from that hour of day and a plain hour token beside them switches to 12-hour, while an **elapsed** token never does: §10.4's `h12` is defined on `h24` and rule 1's absorbing count is not it. Nothing is lost on either reading — both numbers are the value — so there is no W21xx code here and none is emitted. **OPEN-22.**
6. **A calendar field in an elapsed section is invalid** (W2101 → General, §5 step 6): a year, month (§10.3), day-of-month or weekday token. Rule 1's first elapsed token absorbs every unit above its own, so such a token asks to display days the section has already counted into its hours, minutes or seconds — the same value shown twice, with no W21xx code able to report it, which FS-00 §3's no-silent-approximation rule forbids. It is the same shape as OPEN-15's rejections and is reported the same way; the fourth section of four is Text however it is spelled (§3's count table) and is untouched. **OPEN-22.**
7. **§10.1 rule 6's bound is not reached from an elapsed section, and the bound that replaces it is a magnitude bound.** Rule 6 words a serial with no *calendar date* and gives as its reason a year no year token could print; rule 6 above leaves an elapsed section with no calendar field to render, so §10.2 step 3's mapping through §10.1 is vacuous for it and rules 1–3 print their count past rule 6's bound — `[h]` on 3 000 000 is `72000000`, where `yyyy-mm-dd` on the same serial is hash fill and W2111. What bounds it instead is **`|v| < 10⁷`**, the magnitude §10.2 step 2's arithmetic is defined over: at its finest unit (10⁻³ s) the step counts `|v| × 86 400 000` milliseconds, and 10⁷ is the largest power of ten that keeps that product inside an exact 15-digit decimal. The bound is the same for every unit — the step does not vary it by section — so `[h]` on 9 999 999 is `239999976` and `[h]` on 10 000 000 is hash fill and W2111, the treatment §10.1 rule 6 gives a serial it cannot map. It is a bound of this arithmetic and not a measured Excel limit: **OPEN-22.**

### 10.6 Fractional seconds

`ss.00` renders seconds then the culture decimal separator then n rounded subsecond digits. When a subsecond token is present, seconds do **not** round to integers (the §10.2 rounding already happened at 10⁻ⁿ s).

## 11. The `General` algorithm (numbered, exact)

Applies to numFmtId 0, to `General` tokens, and to numeric→text conversion (§3, §12). Budget: 11 characters for digits plus decimal point; the minus sign is excluded from the budget (assumption verified by OPEN-4).

1. `v = 0` → `0`.
2. `D = decimal15(v)`; work on `a = |v|` with sign re-attached at the end.
3. **Integer branch:** if `D` is integral and has ≤ 11 integer digits → emit the integer digits.
4. **Decimal branch:** if `a ≥ 1e-4` (i.e. first significant digit at position ≥ 10⁻⁴) and the integer digit count `ip ≤ 11`:
   1. Available fraction digits `fd = 11 − ip − 1` (for `a < 1`, `ip = 1` for the leading `0`). If `fd < 0` → `fd = 0`.
   2. Round half-away-from-zero at `fd` fraction digits; if the carry makes the integer part exceed 11 digits → go to step 5.
   3. Trim trailing zeros, then a trailing decimal point. If the result is all zeros (rounded away) → go to step 5. Emit.
5. **Scientific branch** (also for integral values with > 11 digits and for `a < 1e-4`):
   1. Normalise: `exp = floor(log10 a)` on decimal digits, `mant = a / 10^exp`.
   2. Exponent part `X = 'E' + sign + max(2, digits(|exp|))` digits, zero-padded to 2.
   3. Mantissa digits: `md = 11 − len(X) − 1` fraction digits at most (i.e. total chars ≤ 11); round mantissa half-away at `md`; if it rounds to 10, `mant = 1`, `exp += 1`, recompute.
   4. Trim trailing zeros and trailing point in the mantissa (`0.00001` → `1E-05`). Emit.
6. Re-attach `-` for negatives.

Results (fixtures): `1234.567` → `1234.567`; `123456789.123456` → `123456789.1`; `0.000123456789` → `0.000123457`; `0.000012345` → `1.2345E-05`; `1234567890123` → `1.23457E+12`.

Note: Excel's on-screen General also adapts to column width (shrinking decimals). Rendlio reproduces the **print** behaviour: the full-width General string above, then the §17 hash rule if it does not fit. This matches Excel's printed output.

## 12. Text values and `@`

1. Select the text section per §3. No text section → emit the text verbatim, class Text.
2. In the text section, each `@` emits the cell text (multiple `@` each emit it in full); literals/fills/skips emit normally; a text section with no `@` (e.g. `;;;"hidden"`) shows only its literals — the text value is hidden.
3. Rich-text strings (FS-01) keep their run formatting; the format engine treats the concatenated text as the `@` substitution and layout re-applies runs — a text section with literals around `@` demotes runs to the cell font (matching Excel).
4. Numeric value routed to a text section (text-only format): substitute the number's General string (§11) for `@`; resulting class is Text (left-aligned); hash-on-overflow behaviour is OPEN-5/OPEN-6.

## 13. Booleans, errors, blanks

- Boolean: render literal `TRUE`/`FALSE` (invariant, never localised), ignoring the format code entirely. Class Boolean (centred under general alignment). Never hash-filled.
- Error: render the canonical literal ignoring the format — the full FS-01 §4.3 list: `#NULL!`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#GETTING_DATA`, `#SPILL!`, `#CALC!`, `#FIELD!`, `#CONNECT!`, `#BLOCKED!`, `#PYTHON!`; kind `Unknown` renders the source text preserved by FS-01 (§4.3, W1018). Class Error (centred). Narrow-column behaviour is OPEN-5 (M1 default: clip, never hash).
- Blank: empty segment list, class Blank.

## 14. Colour modifiers

Named colours map to fixed sRGB (these are the classic palette values, not theme colours):

| Modifier | sRGB | Modifier | sRGB |
|---|---|---|---|
| `[Black]` | #000000 | `[Magenta]` | #FF00FF |
| `[White]` | #FFFFFF | `[Yellow]` | #FFFF00 |
| `[Red]` | #FF0000 | `[Cyan]` | #00FFFF |
| `[Green]` | #00FF00 | `[Blue]` | #0000FF |

`[ColorN]`, N = 1…56, resolves to entry `N − 1` of the 56-entry legacy palette passed to `Compile` (§1) — FS-01 supplies it already resolved, including any workbook-level `styleSheet/colors/indexedColors` override (FS-01 §6.7.1). N outside 1–56 → invalid (W2101). The selected section's colour lands in `FormatResult.ColorOverride`; layout writes it into `TextRun.rgba`, overriding the font colour for the whole cell text (fills and the `#` hash fill included). Colour names are case-insensitive; locale colour names other than English are not recognised (matches stored file format).

## 15. Locale modifiers `[$-409]` / `[$€-407]`

Syntax: `[$` currency-literal `-` LCID-hex `]`. The currency literal (possibly empty, possibly multi-char, e.g. `USD `) is emitted verbatim at the modifier's position. The LCID selects the **section culture**: when present, that LCID's `CultureSpec` (decimal separator, group separator, group sizes, month/day names, AM/PM designators) is used for the section; otherwise the engine culture (default `en-US`; CLI `--culture`) applies. A bare `$` outside a modifier is always a literal dollar sign.

1. Parse LCID as hex. If value > 0xFFFF, the high bits encode calendar/numeral-system variants: strip to the low 16 bits, emit W2103, and report the occurrence against **`F-NUM-locale`** as `approximated` (§1's `DiagnosticKind.LocaleHighBitsStripped`).
2. Special LCIDs: `[$-F800]` (system long date) → expand to `dddd, mmmm dd, yyyy`; `[$-F400]` (system time) → `h:mm:ss AM/PM`; both in the engine culture, W2110, and **`F-NUM-locale`** `approximated` (§1's `DiagnosticKind.SystemFormatExpanded`; exact per-culture expansion: OPEN-9).
3. Unknown/unsupported LCID → engine culture, W2104 — **no feature status**: `DiagnosticKind.UnknownLocaleId` carries `Status = null` (§1 consequence 1), so the warning is this path's whole report entry.
4. Snapshot coverage (M1): 0409 en-US, 0809 en-GB, 0C09 en-AU, 1009 en-CA, 0407 de-DE, 0807 de-CH, 040C fr-FR, 100C fr-CH, 0410 it-IT, 0810 it-CH, 0C0A es-ES, 0416 pt-BR, 0413 nl-NL, 0419 ru-RU, 0415 pl-PL, 041D sv-SE, 0406 da-DK, 0414 nb-NO, 040B fi-FI, 0411 ja-JP, 0412 ko-KR, 0804 zh-CN, 0404 zh-TW, 0439 hi-IN, 0401 ar-SA (numerals kept Latin in M1), 041F tr-TR. Others fall to rule 3.

## 16. Built-in numFmtId table (ECMA-376 §18.8.30)

Ids 0–49 are implicit (no `numFmt` element): a workbook may use them without declaring them. Rendlio pins the **36 ids printed below** to these code strings for determinism; the section culture then localises separators/names. This section is the **complete index for the id space 0–58**, and it answers that space two ways and no third — an id is either printed in the table below or **aliased onto one that is** by the reserved-block paragraph after it. No other document enumerates the set:

| Id | Code | Id | Code |
|---|---|---|---|
| 0 | `General` | 18 | `h:mm AM/PM` |
| 1 | `0` | 19 | `h:mm:ss AM/PM` |
| 2 | `0.00` | 20 | `h:mm` |
| 3 | `#,##0` | 21 | `h:mm:ss` |
| 4 | `#,##0.00` | 22 | `m/d/yy h:mm` |
| 5 | `$#,##0_);($#,##0)` | 37 | `#,##0_);(#,##0)` |
| 6 | `$#,##0_);[Red]($#,##0)` | 38 | `#,##0_);[Red](#,##0)` |
| 7 | `$#,##0.00_);($#,##0.00)` | 39 | `#,##0.00_);(#,##0.00)` |
| 8 | `$#,##0.00_);[Red]($#,##0.00)` | 40 | `#,##0.00_);[Red](#,##0.00)` |
| 9 | `0%` | 41 | `_(* #,##0_);_(* (#,##0);_(* "-"_);_(@_)` |
| 10 | `0.00%` | 42 | `_($* #,##0_);_($* (#,##0);_($* "-"_);_(@_)` |
| 11 | `0.00E+00` | 43 | `_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)` |
| 12 | `# ?/?` | 44 | `_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)` |
| 13 | `# ??/??` | 45 | `mm:ss` |
| 14 | `m/d/yyyy` | 46 | `[h]:mm:ss` |
| 15 | `d-mmm-yy` | 47 | `mm:ss.0` |
| 16 | `d-mmm` | 48 | `##0.0E+0` |
| 17 | `mmm-yy` | 49 | `@` |

A workbook that redefines a built-in id via an explicit `numFmt` element wins over this table, silently.

### 16.1 Where these strings come from, and where they are the oracle's rather than the standard's

ECMA-376 §18.8.30 is the source of most rows above. **Nine are not**, and this subsection says which and why, because a reader who assumes the whole table is one transcription will mis-file the next disagreement they find.

RE-34 opened the committed `NUM/builtins` workbook in licensed Excel and read every id back, then cross-checked the whole id space a second way — by saving the workbook through Excel and reading which id its own writer filed each cell under. The two directions partition the space identically. Record: the unpublished oracle-probe record FS-01-open-4-10, at Excel **16.0.20326.20100** on a dev workstation, before FS-13 §2's rig was commissioned — it was registered on 2026-11-27 (RE-1143; `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**), a different build — so every reading below is stated against the build it was taken at, and a run on the registered rig re-takes the record rather than editing it.

- **Ids 37–40 and 47 are pinned to the oracle, against the standard.** §18.8.30's rows print a literal space before the `;` for 37 and 38, nothing at all for 39 and 40, and `mmss.0` for 47; Excel resolves all four of 37–40 with a `_)` skip and 47 with a colon. **This table pins Excel's spelling, and the reason is that this is a renderer**: both differences are visible on the page, so pinning the standard would mean printing something Excel does not. §17 reads a literal space as content, and id 47's colon is a printed character — Excel shows `42:48.6` for the serial `mmss.0` renders as `4248.6`. The choice was not made on preference: the regional sweep put all five ids on the lever and **none of them moved**, so this is not a locale variant of the standard's rows but a plain disagreement with them, and a renderer resolves that toward the thing it renders like. (The colon does **not** change what `mm` means: §10.3 step 1 ignores literals, so both spellings classify it as minutes by step 2(b)'s following `ss`. The difference is the separator character, not the field.)
- **Ids 41–44 are pinned to the oracle, with no standard row to check against.** They are the accounting formats. This FS has never had a citable transcription of §18.8.30's four rows — which is why they shipped unpinned until now — so the cross-check that settled 37–40 and 47 cannot be run for these four, and **that gap is what remains of OPEN-12**. What replaced the guess is not a better guess: the four strings above are the record's **§3.1** reading — `Range.NumberFormat` off a cell carrying each id — which is the column every other row in this table was checked against, and it is the route OPEN-12's task named as sanctioned. Excel's own writer **corroborates** them: saving the workbook materialises all four as explicit `numFmt` elements (record **§4**), so they are also spelled out in a file rather than only inferred from a rendered cell. It spells them differently, and a reader following that citation must expect the difference rather than read it as a disagreement — the file escapes the parentheses and quotes the currency symbol, `_("$"* #,##0_);_("$"* \(#,##0\);…` for id 42 against this table's `_($* #,##0_);_($* (#,##0);…`. **The two are one code**: §4's token grammar emits `\(` and `"$"` as exactly the literals `(` and `$` are. This table pins the object-model spelling, for the same reason ids **5–8** are pinned in it — their file spelling escapes identically (record §4) and one transcription of one column is what keeps the 36 rows comparable. If a transcription of §18.8.30 later contradicts one of these rows, it is resolved the way 37–40 and 47 were resolved above and this bullet is where that is recorded.
- **The remaining 27 rows are §18.8.30's transcription**, unchanged, and 21 of them round-trip through Excel to their own id. The six that do not — 14, 15, 16, 20, 21, 22 — are §16.3's, and they disagree with Excel for a third reason again, which is neither of the two above.

### 16.2 The reserved ids alias other built-in ids

Ids 23–36 and 50–58 are reserved/locale-specific (CJK and Thai date formats). M1 does not give them codes of their own: each **aliases** one of the ids printed above, emits W2103 once per id, and reports `approximated`. M5 replaces this with real CJK data. The `F-NUM-builtin` registry title ("built-in numFmtId 0–58 table incl. reserved fallback") stays accurate under that reading: an alias *is* the fallback, and every id in the space takes one or is printed.

| reserved ids | alias | so they render as |
|---|---|---|
| 23–26 | id **0** | `General` |
| 27–31, 36, 50–58 | id **14** | the short date |
| 32–35 | id **21** | the long time |

**The three groups are Excel's own writer's, not a partition invented here.** Saving a workbook that uses these ids renumbers every one of them: Excel's own writer renumbers 23–26 onto id **0**, 27–31/36/50 onto id **14**, and 32–35 onto id 21. That is a literal pin in Excel's file format rather than an inference from a rendered string, read on an `en-US` box with no language pack in play (probe record §4). Two consequences a reader should not have to derive:

- **32–35 are TIME ids.** Until RE-34 this section said "they are all date ids in the reserved CJK block", and that sentence was false for four of them: a cell Excel resolves to a long time rendered here as a date. Correcting the *kind* needs no rig, for the reason just given. Correcting the *string* is a different question and is answered by the alias rather than by a measurement — see §16.3, which is why this table names an id and not a code.
- **51–57 were reached by no probe** in either direction: the sweep workbook carries 50 and 58 and nothing between. Id **58** is in it and is still not a reading of the reserved block — that cell (`A61`) is the workbook's one declared `numFmt`, so the sentence closing §16's table makes the file win over it, and both directions saw the declared code rather than a reserved meaning: Excel's writer moved it into the custom range (id **164**), which is what it does with a code that is no id's built-in. So the whole of 51–58 keeps its standing grouping with 50 until a rig measures it, which is FS-01 **OPEN-37** along with what a ja-JP Excel makes of the whole block.

**An alias is a code, not a second table.** A reserved id takes the aliased id's code *and everything true of that code*, including §16.3's machine-dependence — 32–35 inherit id 21's, and 27–31/36/50–58 inherit id 14's. That is the whole reason this table is written as ids: spelling the alias as a string would let the two drift apart, when the measurement says they are one answer reached twice.

### 16.3 Thirteen pinned ids have no single code, and pinning one is reported

Six of the ids above — **5–8, 42 and 44** — are composed by Excel from the machine's **currency symbol**; seven — **14–17, 20, 21 and 22** — from its **short-date and time patterns**. Measured, not suspected: the probe varied those four regional settings on a live Excel across three passes (the third restores and verifies), watched 24 ids, and exactly these thirteen followed the lever. Ids 18, 19, 37–41, 43 and 45–47 sat on the same sweep and did not move.

**Pinning one string per id is right and is not what changes.** FS-00 §3 R4 forbids the engine a machine to read, so a deterministic renderer must choose, and this table's rows for these thirteen are that choice. What changes is that the choice is no longer **silent**: a workbook authored where the short date is `dd/MM/yyyy` renders through `m/d/yyyy` here, and until now neither module said so (FS-01 §6.3), which is exactly the shape FS-00 §3's no-silent-approximation rule exists to catch.

**The rule.** At id → code resolution — the same point W2103 fires, per §5's carrier table — an effective id that is machine-composed, whether pinned directly or reached through §16.2's alias, emits **W2112** once per distinct id per conversion and records `F-NUM-builtin` as `approximated`. A workbook's own `numFmt` suppresses it, as it suppresses everything else in this section: the file said what it wanted, so nothing was composed from a machine.

**That rule is what happens when nobody says which machine.** §16.4 is the other half: a run that passes `--regional-profile` states the machine, ten of these thirteen ids are **composed** from it rather than pinned, and those ten take **W2113** and no `approximated` occurrence instead. Everything below is about the pin, and stays exactly true of an id §16.4 cannot answer.

Six things follow, and they are stated rather than left to be derived:

- **W2103 and W2112 are independent, and one id can owe both.** They are different facts: W2103 says a code was substituted for want of data, W2112 says one of several equally real codes was chosen. A reserved id aliasing a machine-composed one is both, and says both.
- **The rule is over id → code resolution, not over one caller.** The style read is where most ids are resolved, and §5's carrier table books it there. A conditional-format `dxf` that names a `numFmtId` and no code is resolved somewhere the style read cannot reach — it cannot tell a dxf a CF rule uses from one a table style uses (FS-04 Open 25) — so that front raises W2112 too, per rule rather than per id, exactly as it already raises W2103. It does **not** grade `F-CF-dxf` for it: the dxf asked for an id and got that id's code, so nothing of its own composition was approximated, and the warning rides alone under §1's `Status = null` shape.
- **W2112 is `info`, not `warn`.** Ids 14 and 22 are the ordinary date formats, so this fires on very nearly every real workbook, and a `warn` there would drown W2103's genuine substitutions. The severity is not what carries the fidelity claim — the `approximated` occurrence beside it is.
- **A workbook with a date exits 1, not 0 — and since 2026-11-27 it is the occurrence that says so, not the warning.** FS-09 §4 gained a severity floor (RE-1148): an `info` warning no longer reaches the verdict, so W2112 itself is now silent as far as the exit code is concerned, and the `approximated` occurrence beside it is the whole of the 1. The outcome is unchanged and the reason is worth having stated, because the two were previously indistinguishable and the bullet above already said which of them carries the fidelity claim. That is the intended reading of FS-00 §3 and not a side effect: the report states a deviation that was always occurring, and the exit code follows the report rather than the other way round.
- **What would make it 0, and why that is not this module's to do.** `F-NUM-builtin` is `approximated` because one of several equally real codes was chosen for a machine-composed id — so the approximation is a *pin against an unknown regional profile*, and it stops being one the moment the profile is known. The settled shape (RE-1148 ruling 4) is that a machine-composed id resolved under a matching regional profile becomes **`rendered`** with the chosen code as its `detail`, in convert mode, and stays `approximated` until the regional-profile front lands. Stated here so the two fronts agree in writing rather than by coincidence: **nothing in this module may quietly re-grade the occurrence before that**, because the only thing that would make the grade honest is the profile.
- **Ids 32–35's string is inherited, not measured.** The only code the probe observed for those four is id 21's, and id 21 is one of the thirteen — but 32–35 were **outside** the regional sweep, so one pass cannot separate "32–35 track id 21, machine-dependence and all" from "32–35 are a fixed code that coincides with id 21's on this box". §16.2's alias is what answers it, and W2112 is what stops the answer being a silent pin of a fourteenth string. Putting 32–35 on the lever is the gap **OPEN-25** is narrowed to; the record's §8 names it.

**Two of this subsection's three groups of rows — ids 5–8, ids 41–44, and the date and time ids — bite less than they look, and it is worth saying why.** Excel **materialises** an explicit `numFmt` for ids 5–8 and 41–44 when it saves — for six of the eight that means the currency string is written into the file, and ids 41 and 43, which carry no currency symbol, are written out beside their currency-bearing twins anyway. So for a workbook Excel produced, those eight cells reach this table's rows **not at all**: the explicit `numFmt` wins by the override sentence above, and the rows are read only for a hand-authored file that omits it. The date and time ids are the opposite case: Excel leaves 14–17 and 20–22 implicit, so this table's string is what renders, and those seven are what §16.3 is really about.

### 16.4 A regional profile composes ten of the thirteen, and the pin stays for the rest

FS-00 §3 R4 forbids the engine a machine to read. It does not forbid a **host** to state one. `--regional-profile` (FS-10 §2) is that statement: the host resolves a preset, a `windows-default:<culture>` derivation or a file the user wrote into a flat record of one machine's regional settings, hands it in as a value, and this section composes from it instead of pinning. Determinism is untouched — two runs with the same profile compose the same codes on every box, which is the property a pinned string was protecting in the first place.

**What composes, and from what.** The rules are the unpublished oracle-probe record FS-01-open-4-10 §6.1's, and nothing beyond them:

| ids | composed from | measured |
|---|---|---|
| 5, 6, 7, 8, 42, 44 | the profile's currency symbol, in place of §16's `$` | §6, both passes — `$` → `ZZZ` moved and nothing else in the code did |
| 14 | the profile's short-date pattern, verbatim, with the month field lowercased into §10's spelling | §6, both passes — `dd/MM/yyyy` → `dd/mm/yyyy`, `yyyy.MM.dd` → `yyyy.mm.dd` |
| 20, 21 | the hour field's **width** from the profile's short- and long-time patterns, the profile's time separator, and `mm` / `mm:ss`; any AM/PM designator is dropped | §6, both passes — `HH:mm` → `hh:mm`, `h.mm tt` → `h:mm` |
| 22 | id 14's code, a space, id 20's code | §6, both passes |

Four consequences, stated rather than left to be derived:

- **Ids 15, 16 and 17 are not composed, and their absence is the honest answer rather than an omission.** §6.2 records that their separator moved with the lever *and* that "the function from settings to separator is **not** established by this probe" — pass 1's short date was separated with `/` and those three used `-`. Composing them would put a second guess on top of §16's, so a profile leaves the pin standing for them, they keep reporting it as a pin (W2112), and a workbook touching one still records `F-NUM-builtin` `approximated` however good the profile is. **OPEN-27** carries the discovery task.
- **The currency symbol is quoted when §4 would not read it as a literal.** §4's unquoted-literal set is `$+-():! ^&'~{}<>=`, so `$` composes verbatim — which is why an `en-US` profile reproduces §16's own rows for 5–8, 42 and 44 character for character — and `CHF`, `€` and `¥` compose as `"CHF"`, `"€"`, `"¥"`. A letter left unquoted would be read as a **field**: `CHF#,##0` carries an `h`, §10.3 classifies the section as a time, and the cell prints a time where a currency belongs. §6 read `ZZZ` unquoted off Excel's object model and this section departs from that spelling knowingly — the two print identical glyphs, Excel's own *file* spelling quotes the symbol as well (§16.1), and only one of them renders a number.
- **Id 22 differs from §16's pinned row even under an `en-US` profile**, and that is the measurement rather than a defect. §16 pins `m/d/yy h:mm`, an ECMA-376 transcription; the probe read `dd/mm/yyyy hh:mm` from a machine whose short date was `dd/MM/yyyy`, so id 22 carries the short date's **own** year width. An `en-US` profile therefore composes `m/d/yyyy h:mm`. §16's row is one machine's answer and this is another's.
- **A pattern with no measured translation is refused, not approximated.** An era designator, a one- or three-character year field, a time pattern with no hour, a **short** time whose minute field — or a **long** time whose minute or second field — is absent or is not the two-character one all four readings carried, a currency symbol carrying a `"` that §4 cannot escape — each is a usage error naming the field (FS-10 §2, exit 3). The gate follows what the id needs: id 20 composes `mm` and asks the pattern for an hour and a minute, id 21 composes `mm:ss` and asks for a second as well, so `HH:mm` is a short time and not a long one — which is the shape every preset in the tree carries. Two is the width §6 read on both passes, and emitting it over a pattern that said `m` would state a width the machine did not. Day and month **widths** need no such gate and are copied verbatim: §4's grammar table defines every run length including the over-long ones, so there is no unmeasured case to refuse. Rendering something invented out of an untranslatable pattern is what FS-00 §3 R2 forbids, and a profile is a value a user typed, so refusing it at the boundary costs a run that had not started.

**What is reported.** At the same id → code resolution as W2112, an id this section composed emits **W2113** once per distinct id per conversion, naming the profile and the composed code, at `info`. It records **no** `F-NUM-builtin` occurrence: nothing was approximated — the machine's own answer was used — and grading `rendered` here would be this stage vouching for a rendering it never performs, which is the argument §16.3 already makes about a fixed pin. So a workbook whose only machine-composed ids a profile answers exits 0 where the same workbook without a profile exits 1, and that is the intended reading rather than a side effect: the deviation the exit code was reporting is the one the profile removed. W2112 and W2113 are exclusive per id, and a workbook can carry both, because ids 15–17 always take the first.

**What a profile does *not* reach**, so that a reader does not infer it:

- **A workbook's own format codes are untouched.** A `/` or a `:` inside a code the file declares is a literal (§4, §10.3) and stays one; the profile's separators are not substituted into it. Whether Excel substitutes the machine's date separator into a *custom* code's `/` is **OPEN-28** — unmeasured, with the literal reading as the documented fallback.
- **A conditional-format `dxf` that names a bare `@numFmtId`** still resolves through §16's pin and still reports W2112. That front is FS-04 Open 25's, it is not on the profile's path today, and the shape is one Excel's own writer does not produce. Stated here rather than left to be discovered, and tracked as a follow-up rather than left silent.
- **Everything the profile records that no id follows** — the long-date pattern, the list separator, the date separator, the two currency placement patterns, the AM/PM designators, the first day of the week, and the decimal and group separators. They are carried because a profile is a record of a machine and a partial record is one nobody can re-take a reading against; the two that look like they should compose, `decimalSeparator` and `groupSeparator`, are `--culture`'s job (§15.4), and composing them here would give one run two answers.

## 17. Fill `*`, skip `_`, the `#####` rule, and alignment

**Fill.** `OutFill(ch)`: layout computes `n = floor(remainingCellWidth / advance(ch))`, `n ≥ 0`, and expands to `n` copies at that position, after all fixed segments are measured. One fill per section (§4).

**Skip.** `OutSkip(ch)`: layout adds `advance(ch)` in the cell font to the pen position; no glyphs, no underline/strikethrough coverage.

**Column-too-narrow rule (numbered):**

1. Applies only when `NumericHashEligible` (class Number or Date, and per §6/§10 the hash-fill cases). Text is never hashed — it clips or spills per FS-03. Booleans are never hashed; errors per OPEN-5 (M1: clip).
2. After formatting, layout measures the fixed segments' width `W` (fills counted at 0) in the cell font and computes available content width `A` (column width minus padding and indent, FS-03).
3. If `W ≤ A` → render normally.
4. Else replace the entire cell display with `#` repeated `max(1, floor(A / advance('#')))` times, clipped to the cell. `ColorOverride` still applies. **Where the comparison that chose the hash is Excel's own**, the compat report is unaffected — hashing is faithful Excel behaviour there, not a fidelity loss, and neither this module nor layout records anything for it.

   **That scope is not the whole of rule 3's `else`, and the difference is reported.** Rule 2's `W` is summed from unhinted advances and its `A` descends from a column Excel sized with GDI-hinted, whole-pixel ones (FS-03 §2.1), so the two sides of rule 3's test are not measured the same way and a `W` that exceeds `A` by less than that divergence is no evidence that Excel's own test would have. FS-03 §8.1 holds the arithmetic — a provisional **hinting budget** of 1 px per summed advance at 96 dpi, bounded below one whole advance of the display so the clip cannot remove a glyph and print a different number — and declines to call this rule for a cell inside it, drawing the number clipped instead and recording `F-NUM-hash-fill` `approximated` with **W3022**. A cell FS-03 §8.2 aligns `fill` is the exception and reaches this rule as written, because that row draws only whole copies and a number wider than its box would draw none. That is FS-03 making rule 1/2/3's decision "of which — if either — to call", below; nothing in this module changes, and a cell past the budget reaches rule 4 exactly as written. FS-03 **OPEN-57** owns the budget and the rig measurement that would replace it.

**Who computes what.** The arithmetic of the Fill paragraph and of rule 4 is **FS-02's**, as a pure function of numbers layout passes in: `Rendlio.NumberFormats.SegmentFillResolver` exposes `Resolve(segments, A, advance)` for the fill and `HashFill(A, advance)` for rule 4's replacement display. **FS-03** computes `A` and rule 2's `W`, supplies the cell-font `advance` function, and makes the rule 1/2/3 decision of which — if either — to call. This keeps §1's leaf rule intact: the resolver names no font and no FS-03 or FS-06 type, and it measures nothing the `advance` argument does not hand it. Two consequences worth stating rather than deriving. A display that already *is* a fill — §6 step 1.4's and §10.1 rules 1 and 6's `[OutFill('#')]` — resolves through the **Fill** paragraph, so its count is `floor(A / advance('#'))` and may be 0; rule 4's `max(1, …)` is for the display it *replaces*. And a `*` fill and rule 4's hash are the only two places a count is width-derived, so a section carrying two `*` has no count rule at all — which is why §4 honours the first and reports W2108 for the rest (**OPEN-8**), and why the resolver refuses a display carrying two.

**Alignment interaction.** When the cell's horizontal alignment is `general` (FS-01), layout aligns by `FormatResult.Class`: Number and Date → right; Text → left; Boolean and Error → centre; Blank → no content. Explicit alignment always wins over the class.

## 18. Worked examples (normative; each row becomes a fixture assertion verified against real Excel)

Engine culture en-US, 1900 date system unless stated. `·` marks a required space; `⌴(x)` marks an `OutSkip` of char x.

| # | Value | Format code | Expected output |
|---|---|---|---|
| 1 | 0 | `General` | `0` |
| 2 | 1234.567 | `General` | `1234.567` |
| 3 | 1234567890123 | `General` | `1.23457E+12` |
| 4 | 123456789.123456 | `General` | `123456789.1` |
| 5 | 0.000123456789 | `General` | `0.000123457` |
| 6 | 0.000012345 | `General` | `1.2345E-05` |
| 7 | 2.5 | `0` | `3` |
| 8 | -2.5 | `0` | `-3` |
| 9 | 1234.567 | `#,##0.00` | `1,234.57` |
| 10 | -1234.5 | `#,##0.0;[Red](#,##0.0)` | `(1,234.5)` in #FF0000 |
| 11 | 0 | `0.0;-0.0;"zero"` | `zero` |
| 12 | 0 | `0;;` | (empty string) |
| 13 | 0.5 | `0%` | `50%` |
| 14 | 0.123 | `0.0%` | `12.3%` |
| 15 | 1234567 | `#,##0,` | `1,235` |
| 16 | 12345678 | `0.0,,` | `12.3` |
| 17 | 12200000 | `0.00E+00` | `1.22E+07` |
| 18 | 12200000 | `##0.0E+0` | `12.2E+6` |
| 19 | 0.5 | `# ?/?` | `·1/2` |
| 20 | 2.5 | `# ?/?` | `2·1/2` |
| 21 | 3.14159 | `# ??/??` | `3·14/99` |
| 22 | 0.26 | `# ?/16` | `·4/16` |
| 23 | 5 | `# ?/?` | `5` + `⌴( )⌴(?)⌴(/)⌴(?)` (fraction blanked) |
| 24 | 12345 | `00000000` | `00012345` |
| 25 | 44927 | `yyyy-mm-dd` | `2023-01-01` |
| 26 | 44927.75 | `m/d/yy h:mm AM/PM` | `1/1/23 6:00 PM` |
| 27 | 44927 | `[$-407]dddd, d. mmmm yyyy` | `Sonntag, 1. Januar 2023` |
| 28 | 45000 | `mmmmm` | `M` |
| 29 | 60 | `m/d/yyyy` | `2/29/1900` (leap bug) |
| 30 | 0 | `m/d/yyyy` | `1/0/1900` |
| 31 | 0.5 | `hh:mm:ss` | `12:00:00` |
| 32 | 1.5 | `[h]:mm` | `36:00` |
| 33 | 0.75 | `[mm]:ss` | `1080:00` |
| 34 | 0.00001 | `hh:mm:ss.00` | `00:00:00.86` |
| 35 | 45000.5209 | `h:mm` | `12:30` |
| 36 | -0.25 | `hh:mm` | hash fill (`#…`) + W2106 |
| 37 | -3 | `[>=100]"big";0` | `-3` (fallback, sign preserved) |
| 38 | 7 | `[<5]"low";[<10]"mid"` | `mid` |
| 39 | 12 | `[<5]"low";[<10]"mid"` | hash fill + W2105 |
| 40 | `abc` (text) | `0.00;;;"--"@"--"` | `--abc--` |
| 41 | 5 | `"Qty: "@` | `Qty: 5` (class Text) |
| 42 | 255 | `[Blue]0" units"` | `255 units` in #0000FF |
| 43 | 1234.5 | `[$€-407]#,##0.00` | `€1.234,50` |
| 44 | 1234.5 | `[$-409]#,##0.00` | `1,234.50` |
| 45 | TRUE | `0.00` | `TRUE` (centred) |
| 46 | #DIV/0! | `0.00` | `#DIV/0!` (centred) |
| 47 | -5 | `"x"0.0` | `x-5.0` |
| 48 | 9.999 | `0.0E+0` | `1.0E+1` |
| 49 | 5 | `# 0/0` | `5 0/1` |
| 50 | 1234.567 | `0.00_);(0.00)` | `1234.57` + `⌴())` |

## Feature registry entries

All ids live in `spec/features.yaml`; statuses per occurrence use the FS-09 vocabulary.

| Id | Title | Milestone |
|---|---|---|
| F-NUM-sections | 1–4 section selection incl. empty sections | M1 |
| F-NUM-placeholders | `0 # ?` digit placeholders, decimal point | M1 |
| F-NUM-grouping | Thousands grouping incl. culture group sizes | M1 |
| F-NUM-scaling | Trailing-comma ÷1000 scaling | M1 |
| F-NUM-percent | `%` scaling and literal | M1 |
| F-NUM-scientific | `E+ E-` incl. engineering exponent snapping | M1 |
| F-NUM-fraction | Variable and fixed-denominator fractions | M1 |
| F-NUM-color | `[Red]` named + `[ColorN]` indexed colours | M1 |
| F-NUM-condition | `[>=100]` conditions and fallback rules | M1 |
| F-NUM-locale | `[$cur-LCID]` culture + currency literal | M1 |
| F-NUM-date | Date/time tokens incl. m/mm disambiguation | M1 |
| F-NUM-elapsed | `[h] [mm] [ss]` elapsed with rollover | M1 |
| F-NUM-subsecond | Fractional seconds `s.0`–`ss.000` | M1 |
| F-NUM-general | Exact General algorithm | M1 |
| F-NUM-text | `@` text sections, numeric-through-text | M1 |
| F-NUM-bool-error | TRUE/FALSE and error literal passthrough | M1 |
| F-NUM-hash-fill | `#####` too-narrow fill for numerics | M1 |
| F-NUM-fill-skip | `*` fill and `_` skip segments | M1 |
| F-NUM-builtin | Built-in numFmtId 0–58 table incl. reserved fallback | M1 |
| F-NUM-date1904 | 1904 date system incl. negative elapsed | M1 |
| F-NUM-cjk-era | Era tokens `g/e`, `[DBNum1..4]` | M5 (detected+reported from M1) |
| F-NUM-thai-calendar | `B1`/`B2` Buddhist calendar | OUT (detected+reported) |
| F-NUM-lang-modifier | `[ENG]`-style and other unrecognised bracketed modifiers (detected, dropped) | OUT (detected+reported) |

## Warning codes

FS-02 owns sub-range **W2100–W2199** of the W2xxx styles/number-format range.

| Code | Severity | Message template | When |
|---|---|---|---|
| W2101 | warn | Invalid number format code '{code}': {reason}; General used | Any grammar violation in §4/§5 (bad section count, unterminated quote, @ mixed with digits, condition on section 3+, ColorN out of range) |
| W2102 | warn | Format modifier '{token}' not supported; token ignored | `g/gg/ggg/e/ee`, `[DBNumN]` (M1), `B1`/`B2`, or an unrecognised bracketed modifier (§4) encountered |
| W2103 | warn | Built-in numFmtId {id} approximated with '{code}' | Ids 23–36/50–58 (reserved, §16.2) without workbook override; LCID with calendar/numeral high bits stripped |
| W2104 | info | Unknown locale id 0x{lcid:X4}; engine culture '{culture}' used | LCID outside snapshot set |
| W2105 | warn | Value {value} matched no conditional section in '{code}'; cell hashed | §6 step 1.4 |
| W2106 | warn | Negative date/time value under 1900 date system; cell hashed | §10.1/§10.5 |
| W2107 | info | Fractional-second precision clamped to 3 digits | Subsecond token longer than `.000` |
| W2108 | info | Additional '*' fill tokens ignored (one per section) | Second and later `*` in a section |
| W2109 | warn | Format code longer than 255 UTF-16 units rejected; General used | Hostile-limit breach (§4; registered FS-12 §5) |
| W2110 | info | System format [$-{{F800\|F400}}] expanded to fixed pattern | §15 rule 2 |
| W2111 | warn | Date/time value {value} is outside the renderable serial range for the workbook date system; cell hashed | §10.1 rule 6 — past 9999-12-31 in either system (OPEN-19). A negative serial under 1904 is **not** this code's: rule 7 renders it, signed |
| W2112 | info | Built-in numFmtId {id} has no single code; pinned to '{code}' | Ids 5–8/14–17/20–22/42/44 (machine-composed, §16.3) and every reserved id aliasing one of them, without workbook override — and, under `--regional-profile`, only the ids §16.4 leaves pinned |
| W2113 | info | Built-in numFmtId {id} composed from regional profile '{name}' as '{code}' | The ids §16.4 composes from a `--regional-profile` — 5–8, 14, 20–22, 42, 44 and every reserved id aliasing one of them — without workbook override. Exclusive with W2112 per id, and unlike it records no occurrence |

## Fixtures

All under `spec/fixtures/NUM/<id>/`, in one of two shapes. The usual one is a **workbook** fixture: `input.xlsx` + `expected.ir.json` and/or expected-strings assertions + `README.md`, and rows 1–50 of §18 are distributed across these and asserted verbatim. The second is a **codes-and-values** fixture: `expected.json` + `README.md` and no workbook, for a claim whose subject is a format code and the value it prints rather than a file — §16.4's two regional-profile rows are the whole of that shape today, and each README states why it has no workbook (a committed `input.xlsx` needs an `spec/excel-verdicts.json` verdict, and a verdict needs the FS-13 §2 rig, which is not commissioned). A codes-and-values fixture claims no §18 row; `Fs02BatteryAuditTests` checks the shape it is in rather than assuming the first.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| NUM/sections-basic | F-NUM-sections | rows 10–12; empty-section hiding; 2-section abs-value negatives |
| NUM/placeholders | F-NUM-placeholders | rows 7–9, 24, 47; `?` pad segments present; sign placement after literals |
| NUM/grouping-scaling | F-NUM-grouping, F-NUM-scaling | rows 15–16; `#,##0,,` grouping+÷10⁶; hi-IN `[3,2]` group sizes |
| NUM/percent | F-NUM-percent | rows 13–14; `%%` ×10⁴; quoted `%` does not scale |
| NUM/scientific | F-NUM-scientific | rows 17–18, 48; E- sign suppression; exponent min-digit padding |
| NUM/fractions | F-NUM-fraction | rows 19–23, 49; π→`3 14/99`; blanked-fraction skip segments; improper `7/2` |
| NUM/colors | F-NUM-color | row 42; `[Color3]`→indexed 2; TextRun.rgba override in IR |
| NUM/conditions | F-NUM-condition | rows 37–39; sign preservation in conditional mode; W2105 on no-match |
| NUM/locale-lcid | F-NUM-locale | rows 27, 43–44; the currency literal at both its spellings and the bare `$` beside them; §15.4's 26-culture boundary in both directions (`041F` resolves, `0463` does not); rule 1's high-bit strip (W2103) onto each side of the lookup that follows it; rule 3's miss (W2104); rule 2's two system formats (W2110) alone, composed with rule 1, and in the `[$-F800]dddd, mmmm dd, yyyy` spelling Excel itself writes — **OPEN-9**'s shape, and the one row whose expected string is a documented fallback rather than a measured verdict |
| NUM/date-tokens | F-NUM-date | rows 25–26, 28–31 and 35 — row 27 is `NUM/locale-lcid`'s, because its `[$-407]` is a §15 modifier and not a date token; §10.3's disambiguation matrix (`h:mm`, `mm:ss`, `m/d/yyyy h:mm`, `yyyy-mm-dd`) over one serial; `mmmmm`; §10.1's weekday table across serials 0, 59, 60 and 61, so both fictitious dates and their real neighbours are pinned; §10.2 step 2's rounding at the displayed hour; a negative serial (W2106) beside one that rounds back to serial 0, which is what fixes the order of §10.2 step 3 and §10.1 rule 1; §10.4's four designator spellings — `AM/PM`, `A/P` and `a/p` at an AM and a PM hour each, `am/pm` at a PM hour only — its AM cell is `NUM/ampm-case`'s, which carries all four spellings at both hours |
| NUM/ampm-case | F-NUM-date | §10.4's four designator spellings, each at an AM and a PM hour on one pair of serials, so the spelling and the half of the day are the only two variables — the input **OPEN-7**'s task names, and the first of the two committed sites that pin the lowercase reading (the second is `NUM/date-tokens` `A30`); no §18 row is claimed, and the expected strings are §10.4's own sentence rather than a measurement |
| NUM/elapsed | F-NUM-elapsed | rows 32–33, 36; rule 1 at each of its three units; rule 2's whole modulo chain over one value (`[h]:mm:ss` on `1.3628125` → `32:42:27`), and the same value one displayed unit coarser; rule 3's pad against its own one-letter contrast (`[hh]:mm` and `[h]:mm` on `0.25`); rule 4's 1900 half on an elapsed section, which row 36's date section cannot show. The 1904 minus is `NUM/date1904`'s, beside the hash fill it is the other half of |
| NUM/subseconds | F-NUM-subsecond | row 34; no double-rounding of seconds (2.7 s under `hh:mm:ss.0` → `00:00:02.7`); midnight rollover 23:59:59.6→`hh:mm`, and the same value under `yyyy-mm-dd hh:mm` where the rolled minute moves the calendar day; §10.6 on an elapsed section (`[ss].00`). No code here spells a clamped subsecond run — W2107's cell is `NUM/invalid-formats`' `s.0000`, this table's row below, and that fixture's subject is Excel refusing such a code |
| NUM/general-11char | F-NUM-general | rows 1–6; integer/decimal/scientific switchovers; trailing-zero trimming |
| NUM/text-at | F-NUM-text | rows 40–41; multiple `@`; text hidden by literal-only text section |
| NUM/bool-error | F-NUM-bool-error | rows 45–46; centred alignment class in IR |
| NUM/hash-fill | F-NUM-hash-fill | rule 1's eligibility per value kind — numeric and date true, text/boolean/error false — and rule 4's hash count, `max(1, floor(A / advance('#')))`, at and below one glyph. The two halves land at different tiers: eligibility is a `FormatResult` field and is asserted on the fixture's cases, while the count needs `A` and a font, so it is asserted over a stub advance function and the narrow-column rendering waits on FS-03/FS-06 (the fixture's README records that) |
| NUM/fill-skip | F-NUM-fill-skip | row 50; accounting `_($* #,##0.00_)` produces Fill+Skip segments; second `*` ignored (W2108) |
| NUM/builtins | F-NUM-builtin | every id 0–49 renders per §16, partitioned as §16 partitions them: the **36 printed ids** against their code strings (id 47 = `mm:ss.0`, 37–40 carrying the `_)` skip, 41–44 the four-section accounting codes), and the **14 aliased ids** against §16.2's aliases — 23–26 → id 0's `General`, 27–31/36 → id 14's `m/d/yyyy`, and **32–35 → id 21's `h:mm:ss`**, a time on the same serial their neighbours render a date on (reserved id 30 asserts W2103). The sweep's cells name the ids **implicitly** — the workbook declares no `numFmt` for any of them — and three cells reach past it: one reserved id from the half of the block above 49 (50 → id 14), a **second** cell on one reserved id, which is what makes "emit W2103 once per id" falsifiable, and §16's override sentence over a *reserved* id (a declared `numFmt` on 58 wins and silences both the W2103 and the W2112 that id would earn — the arm `STY/numfmt-builtin-ids` cannot reach, because it overrides a pinned id). The eight two-section ids (5–8, 37–40) are probed from **both** sides: the positive pins section 1 including all eight ids' `_)` skip, and the negative pins §6's section-2 selection, §3's absolute-value rendering with no automatic minus, and §14's `[Red]` on 6, 8, 38 and 40 — with `colorOverride` stated explicitly, `null` included, on every case in the file. No §18 row is claimed here; the W2103 and W2112 halves are emitted upstream of `Compile` (§5's carrier table) and are asserted against the real style read |
| NUM/date1904 | F-NUM-date1904 | the only workbook in the repo declaring `workbookPr/@date1904`; three of its four cells are asserted under **both** systems, so the date system is the only variable. One serial 1 462 days apart (`44927` → `2027-01-02` under 1904, `2023-01-01` under 1900); §10.5 rule 4's two halves on one cell (`-1.5` under `[h]:mm` → `-36:00`, and hash fill + W2106 under 1900); §10.1 rule 7 against rule 1 on one cell (`-1` under `m/d/yyyy` → `-1/2/1904` under 1904, hash fill + W2106 under 1900 — one value, two rules, and only one of them a report entry); and the 1904 epoch, which is a real date where 1900's serial 0 is not |
| NUM/cjk-era-detect | F-NUM-cjk-era, F-NUM-thai-calendar, F-NUM-lang-modifier | `ggge"年"` and `B2` detected → status unsupported + W2102, rendering drops tokens; `[ENG]` and one non-`[ENG]` letters-only bracketed modifier take the same path (§4), while `[Color99]` and a non-letters-only bracket (`[123]`) both stay W2101 → General — the two boundaries §4's note draws |
| NUM/invalid-formats | grammar, and every compile-time diagnostic | 5-section code, unterminated quote, 300-char code, condition on section 3, `@`+digits → W2101/W2109 and the §5 step 6 substitute; `s.0000` → W2107; `*x0*y` → W2108; `ggge"年"` and `B2mm/dd/yyyy` → W2102 with the tokens dropped; and the two boundaries §4's unrecognised-modifier note draws — `[ENG]` dropped and reported, `[123]` and `[Color99]` merely malformed |
| NUM/regional-profile-en-us-dash | F-NUM-builtin | §16.4's composition for the machine the compatibility report §1 was written about — an `en-US` box whose short date is `M-d-yy`. Ten rows, one per composed id: the code the profile composes and what that code prints. Row **14** is the report's own sentence — serial 46276 is 2026-09-11 and prints `9-11-26` where §16's pin prints `9/11/2026`. Ids 15–17 stay pinned (**OPEN-27**) and are listed as such. The currency rows land back on §16's strings, which is what makes the composition falsifiable rather than merely different. **No `input.xlsx`**: the claim is a code and a value, and a committed workbook would need an `spec/excel-verdicts.json` row that needs the uncommissioned FS-13 §2 rig — the wiring half is proved end to end against `STY/numfmt-builtin-ids`, which already has a verdict |
| NUM/regional-profile-de-ch | F-NUM-builtin | §16.4's composition where the currency symbol and the date shape both move. Holds two things the row above cannot: that a symbol outside §4's unquoted-literal set is **quoted** — an unquoted `CHF#,##0` carries an `h` and §10.3 reads the section as a time, which is what it did before the rule was anchored to §4 — and that `--culture` and `--regional-profile` stay separate inputs, since `CHF1’235` is the profile's symbol beside the culture's U+2019 group separator. Same absence of an `input.xlsx`, for the same reason, and the same `pinned` list |
| NUM/cache-determinism | caching | 10 001 distinct codes: output stable across runs and threads, cache bounded at §5's capacity, a recompile after eviction identical. Byte-identical PDF across two runs with `--deterministic` is a second tier of the same fixture, over the whole pipeline rather than this module, and is live — the fixture's README names the suite that carries each tier |

## Traceability

| URS clause (quoted) | Coverage in this FS |
|---|---|
| M1 committed: "full number/date/custom format engine (locale-aware)" | Entire module (§3–§16) |
| M1 committed: "cached-value rendering only" | §1, §2 (engine consumes `c/v` only; no evaluation) |
| M1 committed: "cell styles" interplay | §14 `[ColorN]` via FS-01 palette; §17 alignment classes |
| M1 committed: "hostile-file limits" | §4's 255-UTF-16-unit code limit, §5's 10 000-entry cache cap, W2109 — both registered as FS-02-owned rows in **FS-12 §5**'s canonical limit registry, both ruled **no `RENDLIO_MAX_*` override** (reasoning there and in §4) |
| "deterministic output mode" | §1 culture snapshot; no clock/randomness; NUM/cache-determinism |
| Differentiator 2: "machine-readable compatibility report … no silent approximation" | Every fallback path emits a W21xx warning. The paths that grade a named feature carry its status too — `approximated` (§15 rules 1–2, §16) or `unsupported` (§4's modifier rows); the paths that grade none carry `Status = null` and the warning alone, which is still a `ReportBuilder` entry at the decision point. §1's `DiagnosticKind` is the exhaustive per-member index of which is which, so nothing is silent and nothing is derived. All of it leaves the module as `FormatDiagnostic` on `CompiledFormat`/`FormatResult` — §1's reporting contract, which keeps the module a leaf (FS-00 §4) while making a dropped diagnostic impossible |
| CLI `--culture` (FS-10) | §1, §15 engine-culture rule |

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| OPEN-1 | Width of the `?` pad: plain space vs digit-width space in Excel's print output. §4's `?` row ships meanwhile — the pad is a space segment, and only its *width* is unmeasured | Build fixture `NUM/pad-width` (Calibri + Arial, `??.??` and `# ??/??` columns), print to PDF from Excel, measure glyph x-positions, encode the observed pad width. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run, because FS-13 §2.1's rig was not commissioned at the time — it was registered on 2026-11-27, RE-1143, and `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**; the input did not exist then and does now — `corpus/probe/FS-02/pad-width/`, in FS-13 §1.2's git-ignored probe tier, written by `tests/Rendlio.Harness/NumFixtures.ProbeInputs.cs` and load-probed on 2026-11-12 (RE-925) — so the row waits on the rig alone: the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-2 | Fraction tie-break when convergent and semiconvergent are equidistant. §9 step 3.4 ships meanwhile — the smaller denominator wins, pinned on 0.3875, which is exactly halfway between the convergent 2/5 and the semiconvergent 3/8 | Construct values with exact ties for `# ?/?` and `# ??/??` in Excel, record chosen fractions, pin the rule. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run: this row's answer is a string rather than a geometry, so a dev-box reading would be informative and *unpinned*, which is the shape the RE-34 precedent forbids. Input (RE-925, probe tier): `corpus/probe/FS-02/fraction-ties/` — the two exact ties a one-digit denominator budget can reach from a cell value, beside their controls. The unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-3 | No-match conditional display: exact fill character and count vs literal `#####` behaviour on print. §6 step 1.4 ships meanwhile — `OutFill('#')` plus **W2105**, so the approximation is reported rather than silent | Fixture `NUM/cond-nomatch` printed at 3 column widths; record output. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run, because FS-13 §2.1's rig was not commissioned at the time — it was registered on 2026-11-27, RE-1143, and `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**; the input did not exist then and does now — `corpus/probe/FS-02/cond-nomatch/` (RE-925, probe tier): the no-match code over three columns at three widths, with a hashing and a matching control in each — so the row waits on the rig alone: the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-4 | General: is the minus sign inside or outside the 11-char budget; behaviour at `99999999999.5` and similar boundary values | Fixture `NUM/general-edge` with ±boundary values; record exact strings |
| OPEN-5 | Error values in too-narrow columns: hash, clip, or shrink. §13's error row ships meanwhile, and §17 rule 1 says the same from the other side — clip, never hash, with `NumericHashEligible = false` so nothing downstream may hash it | Fixture with `#DIV/0!` in a 1-character column, print, observe. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run, because FS-13 §2.1's rig was not commissioned at the time — it was registered on 2026-11-27, RE-1143, and `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**. Input (RE-925, probe tier): `corpus/probe/FS-02/error-one-char/` — `NUM/hash-fill`'s ten cells at the one-character width this task names. The unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-6 | Numeric value through `@` section: hash on overflow? ordering rules for multiple text sections (`0;@;@`). **What this row does *not* cover: whether a second text section stays in §6's positional list.** It does not, and that is §3's and §6's own normative text rather than anything unmeasured — "text sections are removed", plural, and §6's input line says the same — so `0;@;@` on −5 is §6 step 2.1 and renders `-5`, `0;0;@;@` on 0 is step 2.2's `v ≥ 0` arm and renders `0`, and `[<0]0;@;@` on a value matching no condition reaches step 1.4's hash because 1.3 has no later *positional* section to find. The reading under which only the first text section left the list made all three throw out of `Format`; it was the implementation's, never the FS's. What stays open here is the pair below | Fixture matrix of mixed @/numeric sections; record selection and overflow behaviour. Two questions, both about a **text** rendering and neither about §6's list: (a) what Excel prints for a numeric-through-`@` cell in a column too narrow for it — §17 rule 1 ships class Text and `NumericHashEligible = false`, so nothing downstream may hash it; (b) which text section a *value* takes when a program holds several — §3's "text values use the first text section" ships, pinned in `TextSectionTests` rather than in a fixture, so an unmeasured ordering cannot read as a measured one. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run, because FS-13 §2.1's rig was not commissioned at the time and (a) is a print — it was registered on 2026-11-27, RE-1143, and `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**. Inputs (RE-925): (a) is `NUM/hash-fill` `A5`, which Excel opens; (b)'s is `corpus/probe/FS-02/text-sections/` (probe tier), which desktop Excel **refuses to load** — at build 16.0.20326.20112 every code carrying two text sections, or a text section that is not the last, is refused at file level, one code per workbook — so (b) as this task words it has no loadable input, and how the rig puts the question is a method decision the record's §4.4 leaves to a follow-up; a load fact, not a reading: the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-7 | Rendering of lowercase `am/pm` token (uppercase vs lowercase designators). §10.4's sentence ships meanwhile — any letter case renders the culture designators — and **two** fixtures pin that reading, so both move if the probe finds otherwise | Fixture `NUM/ampm-case` with all four token spellings; the second pinned site is `NUM/date-tokens` `A30` (`h:mm am/pm` on `44927.75` → `6:00 PM`), whose README names this row. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run: the designators are the culture's, so the row needs a rig whose Office display languages are *registered*, not merely a machine with Excel on it, and `NUM/ampm-case` did not exist then. It does since RE-925 — all four spellings at both hours, a workbook Excel loads (`spec/excel-verdicts.json`) and nothing in it a reading — so the row waits on the rig alone. The unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-8 | Excel behaviour for 2+ `*` fills in one section. §4's `*x` row ships meanwhile — only the first `*` per section is honoured and later ones emit nothing, reporting **W2108** | Fixture with `*x0*y`; observe which fill wins on print. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run, because FS-13 §2.1's rig was not commissioned at the time — it was registered on 2026-11-27, RE-1143, and `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**. Input (RE-925, probe tier): `corpus/probe/FS-02/double-fill/` — `NUM/fill-skip`'s five cells plus the bare `*x0*y`, in a workbook Excel loads. The unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-9 | **Exact expansion of `[$-F800]`/`[$-F400]` per culture, and whether the expansion replaces the section's other tokens or is spliced in at the modifier's position.** Rule 2 pins one fixed pattern for each and says it renders in the engine culture; it does not say where the pattern goes, and the two readings differ on the spelling desktop Excel itself writes — `[$-F800]dddd, mmmm dd, yyyy`, which under the splice reading prints the long date twice. The **splice ships**, on the reading that §15's own "at the modifier's position" is the only placement the section says anything about and that replacing tokens the workbook wrote would be a fidelity loss with no W-code to report it, which FS-00 §3 forbids. Both readings emit W2110 and grade `F-NUM-locale` `approximated`, so nothing is silent either way | Print fixtures on en-US and de-DE Excel installs carrying `[$-F800]`, `[$-F400]`, `[$-F800]dddd, mmmm dd, yyyy` and `[$-F400]h:mm:ss AM/PM` — the bare modifier and the modifier beside its own pattern; record what each cell prints; extend §15 rule 2 with the measured pattern table and the measured placement, and re-point `NUM/locale-lcid`'s four system-format cases at it. **Queued to the FS-13 §2 rig and refused** — dispatched 2026-11-06 and not run: the task names two locales, so the row needs a rig whose Office display languages are *registered*, and the pattern half is a per-culture constant no single-culture box can answer. Input (RE-925, probe tier): `corpus/probe/FS-02/system-time/` — `NUM/locale-lcid`'s thirteen cells plus `[$-F400]h:mm:ss AM/PM`, the fourth code this task names. The unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 |
| OPEN-10 | Lakh grouping (`hi-IN`, `[$-439]`) digit grouping in Excel print vs `#,##0` code | Fixture with hi-IN LCID formats; record separator positions |
| OPEN-11 | What Excel prints for an `[ENG]`-style natural-language modifier, and which bracketed spellings it accepts at all. §4 ships the documented fallback (token dropped, W2102, `unsupported`) meanwhile | Probe workbook carrying `[ENG]` and neighbouring bracketed spellings against a numeric and a date section; print to PDF from Excel via the oracle rig; record the printed strings and which spellings Excel rejects outright; replace §4's by-exclusion row — and the Scope OUT row quantified against it — with the measured grammar |
| OPEN-12 | ~~The ECMA-376 §18.8.30 code strings for built-in numFmtIds **41–44**.~~ ~~**Read out of the oracle** (Excel 16.0.20326.20100) and not yet transcribed.~~ **Transcribed and shipped.** §16 pins all four — 41 `_(* #,##0_);_(* (#,##0);_(* "-"_);_(@_)`, 42 `_($* #,##0_);_($* (#,##0);_($* "-"_);_(@_)`, 43 `_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)`, 44 `_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)` — on the oracle reading, which this row's task named as one of its two sanctioned routes and is the one that was available. Read a second way as well: Excel **materialises** all four as explicit `numFmt` elements when it saves, so these are its own writer's strings, not an inference from a rendered cell. **42 and 44 carry the machine's currency symbol** and are therefore in §16.3's machine-composed set, which 41 and 43 are not. What is **narrowed and still open**: the cross-check against ECMA-376 §18.8.30 itself. This FS has no citable transcription of those four rows and none is reachable from this tree, so the check that settled 37–40 and 47 — standard against oracle, with §16 saying which it pins — could not be run for these. §16.1 records that gap where a reader meets the strings | Obtain §18.8.30's four rows from the standard and compare them with the pinned strings above. If they agree, strike this row. If they disagree, resolve it the way §16.1 resolves 37–40 and 47 — the renderer pins what Excel prints — and record the standard's row beside it. Clean room: never from a competitor's source, never from memory; a remembered row is what this decision has forbidden from the start and the prohibition does not lapse because the id is now pinned from elsewhere. Evidence for the shipped strings: the unpublished oracle-probe record FS-01-open-4-10 §§3–5; driver `tools/oracle-probe/fs01-open-4-10.ps1` |
| OPEN-13 | **Letter case in the token spellings §4 prints.** §4 annotates case-insensitivity where it applies — `General`, `AM/PM` "any letter case", §14's "colour names are case-insensitive" — and is silent for every other row, so the tokenizer matches those as written: `YYYY`, `[H]`, `[DBnum1]` and `b2` are not the tokens `yyyy`, `[h]`, `[DBNum1]` and `B2`. They take §4's own documented fallbacks instead (letters-only bracket content → dropped, W2102; anything else → W2101 → General), so nothing is silent — but a workbook writing an uppercase date code loses the whole code to General. Same shape as FS-01 OPEN-18(b), where "§4.2 writes column letters as A–Z" is implemented uppercase-only rather than widened by inference | Probe workbook carrying each token of §4's table in lower, upper and mixed case, against a numeric and a date section; print to PDF from Excel via the oracle rig; record which spellings Excel honours and extend the affected §4 rows with the measured case rule. Clean room: never from a competitor's source, never from memory |
| OPEN-14 | **Which trailing commas divide by 1000.** §4's `,` row measures the scaling run from the *last **integer** digit placeholder* and lists `.`, `E`, `%`, `/` and section end as its terminators — but §18 row 16 is normative and Excel-verified (`12345678` under `0.0,,` → `12.3`), and it only holds if the run is measured from the last digit placeholder of **either** zone. Implemented that way, since §18 wins; two spellings the two readings disagree about therefore ship unmeasured: `#,##0, "K"` (the comma is followed by a literal, not one of §4's terminators, so it renders as a comma) and `0,.0` (the comma follows the last *integer* placeholder but not the last one, so it does not scale) | Probe workbook with `#,##0,`, `#,##0,,`, `0.0,,`, `#,##0, "K"`, `#,##0,"K"`, `0,.0` and `#,##0,%` over a value in the millions; print to PDF from Excel via the oracle rig; record which commas scaled and which printed; replace §4's `,` row with the measured rule and re-point this row's fixtures at it |
| OPEN-15 | **Eleven degenerate token combinations §4's table neither spells nor forbids** — seven of them a shape the §5 compiled model has exactly one slot for, and four a token whose only algorithm the section's kind never runs: a second colour modifier in a section, a second exponent marker, a second fraction separator, a second §10.6 subsecond field in one section (§10.2 step 1 gives the whole section one displayed unit to round at, so two fields ask it to round at two units at once: `ss.0-ss.000` rounds at 10⁻¹ s and would print three digits of the result, `ss.000-ss.0` the reverse — one width silently wrong either way), `General` beside a token that renders or scales the value (a digit, a date field or a `%`), a scientific section with no mantissa integer placeholder (`E+0`, `.0E+0` — §8 step 3 divides by that count), a `*` or `_` at section end with no character to apply to (§4 pins the dangling `\` as *dropped* and says nothing about these two), an exponent marker beside a fraction separator (§5 step 3 classifies that section by its slash, and §9's six steps have no exponent for the marker to land in), an **integer** digit placeholder to the right of a decimal point in a fraction section (`0.0 ?/?`, `#,##0.00 ?/?` — §9's six steps have no decimal point either, and §5's zone split reads the point only when there is no slash, so the placeholder counts into `IntPlaceholders` and §7 step 6 fills it: 2.5 would print `0.2 1/2`, a different number), and — in a section §5 step 3 classifies **Date or Elapsed** — either an exponent marker or a digit placeholder (neither §8 nor §7 ever runs on such a section, and §10 renders date fields, literals, fills, skips and a percent and no marker or placeholder at all; §4 already refuses the placeholder's literal spelling, `d/16`, because the slash it would need to be a denominator is a literal beside a date field). Those two and the subsecond row are scoped to the classification rather than to the date field, so the fourth section of four — Text however it is spelled, §3's count table — keeps whatever it carries: placeholders there are OPEN-6's row, and rejecting the code over them would take the three ordinary sections beside it down too. All eleven are implemented as W2101 → General, on the reading that §4's "everything not matching a token below is invalid" plus a model with one slot makes them grammar violations: each is reported, none is silent, and each has a test naming its reason. What Excel does with them is unmeasured | One probe workbook per row, each carrying that one construct beside an otherwise ordinary code; open and print from Excel via the oracle rig; record which spellings Excel accepts, what it prints for those, and whether a repetition is first-wins or last-wins. Then either pin the measured treatment in §4 or keep W2101 and say in the row that it was measured. No verdict exists today: the unpublished oracle-probe record FS-02-num-fixture-load probed none of these eleven — its §4 covers the codes `NUM/invalid-formats` carries, and none of them is one of these |
| OPEN-16 | **Where §7 step 8's minus goes when `?` pads sit left of the first integer digit.** The step's main clause says "immediately before the first character of the numeric core" — which, under `??0.0`, is the leftmost pad — while its own parenthetical says "first integer digit, or the decimal point when no integer digit", and a `?` pad is neither. The two readings coincide for every `0` and `#` spelling, §18 row 47 included, because those pad with a digit or with nothing; `?` is the only placeholder that puts a character the parenthetical does not name in front of the sign. The **parenthetical ships**, on the reading that it is the step's operational gloss: `??0.0` on −5 renders `··-5.0` and `??.??` on −0.5 renders `··-.5·`. No W-code either way — both readings are faithful renderings of the same value, so there is no fidelity loss to report. **§9's fractions raise the same question one step further out**, and this row owns them too: `# ?/?` on −0.5 shows no integer digit and no decimal point, so the parenthetical names no site at all rather than an inapplicable one, and §9 step 1 ships the main clause's reading — the numerator's first digit, `·-1/2` | Probe workbook with `??0.0`, `??.??`, `_-??0.0` and `??0.00` over a negative value under −1, −5 and −5000, so the pad count varies, plus `# ?/?`, `# ??/??` and `?/?` over −0.5 and −0.02 for the fraction shape; print to PDF from Excel via the oracle rig and record the minus's x-position against the digits' — and, for the fractions, whether the minus precedes the numerator, the pad run, or is dropped. Then pin the measured placement in step 8 and §9 step 1, and re-point `NUM/placeholders` `A11` and `NUM/fractions` `A12` at it |
| OPEN-17 | **Whether §7 step 8's "the value being rendered" is the cell's value or step 5's rounded one.** The two differ for a value that rounds away to zero: −0.04 under `0.0` is `-0.0` under the first reading and `0.0` under the second, and so is −0.4 under `0`. The **rounded value ships**, on the reading that steps 6, 7 and 9 all emit exactly that value, so step 8 speaks about the same thing its neighbours do — and a `-0` is a sign nothing in the FS asks to be shown. No W-code: the value is displayed to the precision the code asked for either way | Probe workbook with `0`, `0.0`, `0.00` and `#,##0.0` over −0.4, −0.04, −0.004 and −0.5 (the half-away boundary, where the sign must survive); print to PDF from Excel via the oracle rig and record which strings carry a minus. Then pin the measured rule in step 8 and re-point `NUM/placeholders` `A13` at it |
| OPEN-18 | **What a Number section with no integer digit placeholder does with the integer digits.** §7 step 6 emits all surplus high-order digits "at the leftmost integer placeholder", and `.00`, `.0%` and `.0,` have none — §4's grammar admits them and §5 step 3 classifies them Number, so the step has a value and nowhere named to put it. Read strictly the digits are dropped and `1234.5` prints `.50`, which is a fidelity loss with no W21xx code to report it and therefore forbidden by FS-00 §3's no-silent-approximation rule; so the **value-preserving reading ships** — the digits are emitted where the numeric core begins, immediately before the decimal point, which is what a single leading `#` would have produced. No W-code: nothing is lost, so there is nothing to report | Probe workbook with `.00`, `.0`, `.0%` and `#.00` over 1234.5, 0.5 and −1234.5; print to PDF from Excel via the oracle rig and record whether the integer digits appear, and whether Excel accepts the codes at all. Then pin the measured treatment in step 6 — or, if Excel rejects the spelling, move it to §4's grammar as a W2101 and re-point `NUM/placeholders` `A12` at that |
| OPEN-19 | **What Excel prints for a date-formatted serial past 9999-12-31** — `serial > 2 958 465` (1900) or `> 2 957 003` (1904), the bound FS-01 §4.4 stops at. §10.1 rule 6 ships the documented fallback — hash fill and W2111, the same shape rule 1 gives the 1900-negative case that *is* pinned — because the bound is §4.4's and the treatment is the only one §10 spells for a serial with no date. The readings ruled out are that Excel clamps to 9999-12-31 and that it prints a year past 9999. ~~And a negative serial under 1904 in a date section.~~ **That half is measured and moved**: Excel prints `-1/2/1904` for −1 under `m/d/yyyy`, the reading this row had listed as ruled out — that a 1904 date section prints a negative-serial date the way §10.5 rule 4 prints a negative elapsed one — so it is **§10.1 rule 7** now and no longer this row's or rule 6's. The 1900 control hash-filled every negative, confirming rule 1 | Half done, and the done half is landed. The 1904-negative half: the unpublished oracle-probe record FS-01-open-4-10 §7, driver `tools/oracle-probe/fs01-open-4-10.ps1 -Verb serials`, at Excel 16.0.20326.20100 — measured by RE-34, moved into rule 7 by RE-778, with `NUM/date1904` `A3` and W2111's coverage moved in the same commit. Still owed: a probe workbook carrying 2 958 466, 2 957 004 and 1E15 under `m/d/yyyy`, `dddd` and `yyyy` in a 1900 and a 1904 copy — extend the `serials` verb's grid, which already authors both copies — recording what each cell prints and whether the column width changes it. Then either pin the measured treatment in §10.1 rule 6 or keep W2111 and say in this row that it was measured |
| OPEN-20 | **Whether §10.2 step 2's rounding really applies at `u = 86 400 s`** — whether a **date-only** code rounds its serial to the nearer day or truncates the day fraction. **Narrowed by RE-864 to the non-negative arm**: every negative is now §10.1 rule 1's or rule 7's before step 2 is consulted, so what is left of this row is the composition over values ≥ 0. Step 1 gives a date-only section `u = 86 400 s` and step 2 is unconditional, so the rounding ships: `44927.75` under `yyyy-mm-dd` prints `2023-01-02`, while the same serial under `m/d/yyyy h:mm` prints `1/1/2023 18:00` — an unrelated time token in the code moves the displayed calendar day. FS-01 §4.4's `days = floor(S)` does not contradict it: §4.4's closing sentence hands FS-02 "all display rounding", so §4.4 floors a serial step 2 has already rounded. But step 2's stated rationale is a *displayed time* carrying into the day (23:59:59.6 under `hh:mm`), which a date-only code has none of, and neither a §18 row nor an Excel verdict stands behind the composition. **One** golden pins it meanwhile — `NUM/invalid-formats` `A9` (`1234.5` under `mm/dd/yyyy` → `05/19/1903`) — and that README names this row. **RE-34's grid bears on this row from the 1904-negative side, and it says the day-level rounding is not there.** Under §10.1 rule 7 a negative 1904 serial prints `-` then the rendering of its magnitude, and Excel prints the date of serial 1 for −1.5 and the date of serial 0 for −0.5 and −1×10⁻⁷ — the whole days in the magnitude, where step 2's nearer day gives serials 2, 1 and 0. Rule 7 therefore words `floor` on **its** arm and step 2 keeps the rounding on the non-negative one, which is the asymmetry this row also owns. Two things the grid does not settle: whether the **non-negative** arm floors the same way (its own reading of `44927.75` transported through rule 7 says it does, which is an inference and not a measurement), and whether rule 7's arm is `floor` or a rounding whose ties go toward zero — no negative in the grid has a day fraction above ½. ~~Hash-filling `-1×10⁻⁷` under 1900 is a third reading of the same composition, which `A23`'s golden gets wrong.~~ **Measured and moved** (RE-864): rule 1's subject is `v`, the grid's own 1900 column is the measurement, and `NUM/date-tokens` `A23` — this row's former second golden, printing `1/0/1900` for `-0.4` — is a hash fill with W2106 | Probe workbook carrying `m/d/yyyy`, `yyyy-mm-dd` and `dddd` over serials whose fraction sits either side of `.5` — `44927.4`, `44927.5`, `44927.75`, `60.6` and `-1.75` — in a 1900 and a 1904 copy; open and print from Excel via the oracle rig; record which calendar day each cell prints. `-1.75` is the cell that tells rule 7's `floor` from a tie-toward-zero rounding. ~~`-0.4` tells rule 1's subject.~~ That half is **answered and needs no cell**: the 1900 column of RE-34's existing grid hash-filled −1×10⁻⁷, a magnitude step 2 rounds away at every unit, so the subject is `v`. Then either pin the measured treatment in §10.2 step 2 or keep the rounding and say in this row that it was measured |
| OPEN-21 | **Whether §6 step 1.4 fires when `S[0]` is unconditional and every conditional section failed to match.** `0.0;[>100]"big"` on −5 is the shape: step 1 puts it in conditional mode (`S[1]` carries a condition), 1.1 does not apply because `S[0]` has no condition, 1.2 fails, and 1.3 searches only *later* sections for an unconditional one — so the algorithm arrives at 1.4, whose own parenthetical ("every section conditional, none matched") does not describe this code. The two readings are the step's literal control flow and its parenthetical: hash the cell, or fall back to the unconditional `S[0]` that 1.3 declined to look at. **The literal Else ships** — hash fill and W2105 — on two grounds: 1.3's "later" is explicit and narrowing it further would be reading past the text, and the falling-back reading renders a section the algorithm never selected with no W-code to say so, which FS-00 §3's no-silent-approximation rule forbids. Nothing is silent either way this row is resolved | Probe workbook with `0.00;[>100]0.00`, `0.00;[>100]"big"`, `[Red]0.00;[>100]"big"` and `0.00;[>100]0.00;"zero"` over a value that matches no condition (and, as the control, one that matches); print to PDF from Excel via the oracle rig and record whether Excel prints the first section or a `#` fill. Then either pin the measured rule in step 1.4 — widening 1.3's "later" to "any" if Excel falls back — or keep the hash and say in the step that it was measured, and re-point `NUM/conditions` `A13` at it |
| OPEN-22 | **What Excel does with an elapsed section carrying a token §10.5 rules 1–4 do not word** — a second bracket form (`[mm]:[h]`), a plain hour or a designator beside an elapsed token, a calendar field, and a value past §10.1 rule 6's bound. §10.5 rules 5–7 ship the readings: every unit token after rule 1's first one is reduced modulo its parent, which for `h`, `m`, `s` and a subsecond field is §10.2 step 4's own field; §10.4's `h12` reaches a plain hour and a designator but never an elapsed count, because it is defined on `h24`; a calendar field is W2101 → General, because rule 1 has already absorbed the days it would print and showing them twice has no W21xx code; and rule 6's calendar bound is not reached at all, so `[h]` prints a count `yyyy-mm-dd` would hash — while `|v| < 10⁷` still bounds it, which is **this module's arithmetic and not a measured Excel limit**: rule 7's magnitude bound is the largest power of ten §10.2 step 2 can count at its finest unit, so `[h]` renders at 9 999 999 and hashes with W2111 at 10 000 000, and where Excel's own ceiling sits is unknown. The readings it rules out are that a second `[h]` prints the total hours again, that `[h]:mm AM/PM` 12-hour-switches the elapsed count, that `[h] d` prints both, that an elapsed section stops at 9999-12-31, and that it keeps counting past 10⁷ days | Probe workbook carrying `[h]:[mm]`, `[mm]:[h]`, `[h]:mm AM/PM`, `[h] h:mm AM/PM`, `[h] d`, `[h] yyyy`, `[s]:mm` and `[h]` over 1.3628125, 1.75, 3 000 000, 9 999 999 and 10 000 000, in a 1900 and a 1904 copy; open and print from Excel via the oracle rig; record what each cell prints, where Excel's own magnitude ceiling for an elapsed count sits, and which codes it refuses outright. Then either pin the measured treatment in §10.5 rules 5–7 or keep them and say in this row that they were measured. The pinned sites are `ElapsedRenderingTests` — whose `Rule_7_bounds_an_elapsed_section_by_magnitude_not_by_the_calendar` holds the 10⁷ edge — and `spec/fixtures/NUM/elapsed/README.md`, which names this row |
| OPEN-23 | **Whether §9's carries run in step 6's improper mode, where there is no integer placeholder to carry into.** Step 2 carries when `num = den` and step 3.5 carries when `best = 1/1`, both writing `i += 1` — and step 6's improper mode has set `i = 0` precisely because the section has no integer digit placeholder, so nothing shows `i` and the carry would take the value with it: `?/2` on 0.8 would render `0/2`, and `??/??` on 1.0 nothing at all. Steps 1–3 decompose `a` into an integer part and a remainder, and both carries move the remainder back into that integer part; step 6 does not decompose at all — it approximates `a` itself — so the **carries do not run there**, which is the reading under which the fraction still carries the whole value. `?/2` on 0.8 therefore ships as `2/2` and `??/??` on 1.0 as `1/1`. No W-code: nothing is lost, so there is nothing to report | Probe workbook with `?/?`, `??/??`, `?/2` and `?/16` over 0.8, 1.0, 0.97 and 2.0 — values whose best approximation under the budget is exactly 1 — beside the same codes with an integer placeholder as controls; print to PDF from Excel via the oracle rig and record whether the improper cells show the fraction, an integer, or nothing. Then pin the measured rule in step 6 and re-point `NUM/fractions` and `FractionSectionRenderingTests` at it |
| OPEN-24 | **Where the denominator's digits sit when a `0` placeholder stands to the right of them, and what the placeholders left of them emit.** §9 step 5 states the side for `?` only and says a `0` "pads zeros" without naming one, and the denominator field is otherwise left-aligned — so `?/?0` on 0.5 has one digit, two placeholders, and a `0` that cannot be blank. Leaving that `0` to pad prints `1/20`, a wrong value with no W21xx code to report it, which FS-00 §3 forbids; so the digit run's right edge must reach the rightmost `0`. Two readings survive that and disagree on the rest: the **minimal shift ships**, every placeholder the run does not reach padding per its own character (`?` a space, `#` nothing, `0` a zero — step 5's own vocabulary), so `?/?0` on 0.5 is `1/·2`, `#/#0` is `1/2` and `?/0?` stays `1/2·`; right-aligning the whole field whenever it carries a `0` would print `1/02` for all three. No W-code either way — both are faithful renderings of denominator 2, so there is no fidelity loss to report | Probe workbook with `# ?/?0`, `# #/#0`, `# ?/0?`, `# ?/00` and `# 00/00` over 0.5, 0.26 and 3.14159 — values whose denominator is narrower than the field it is written into — plus `# ?/? 0` for a `0` separated from the run by a literal; print to PDF from Excel via the oracle rig and record the digits' and the pads' x-positions. Then pin the measured rule in step 5 and re-point `FractionSectionRenderingTests.A_zero_denominator_placeholder_pads_on_the_left_so_the_number_survives` at it |
| OPEN-25 | ~~**Thirteen built-in ids have no single code, and §16 pins one for each without saying so**, and nine more ids disagree with §16 for two other reasons.~~ **All three parts implemented; one measurement gap left.** (a) §16.3 now states the rule: an effective id that is machine-composed — 5–8, 14–17, 20–22, 42, 44, or any reserved id aliasing one of them — emits **W2112** once per distinct id and records `F-NUM-builtin` as `approximated`, at the id → code resolution §5's carrier table already puts W2103 at. Pinning one string per id is unchanged and still right (FS-00 §3 R4); what changed is that it is no longer silent. (b) §16 pins `_)` for 37–40 and `mm:ss.0` for 47 — the oracle over ECMA-376's rows — and §16.1 says which it pins and why, as this row required. (c) §16.2 moves 32–35 off the reserved *date* fallback onto id **21**, and the whole reserved block is now expressed as an **alias onto another built-in id** rather than as two fallback code strings, which is the form Excel's own renumbering was measured in. What is **narrowed and still open**: 32–35 were never on the regional lever, so whether they *track* id 21 (machine-dependence and all) or merely coincide with it on the probe box is unmeasured. §16.2 answers it by alias and §16.3 reports it under (a) — which is what this row required instead of a fresh pin — but the alias is a decision, not a reading | Re-take the regional sweep with **32–35 in its watch list**: `pwsh -File tools/oracle-probe/fs01-open-4-10.ps1 -Verb regional`, whose three passes restore the machine and verify the restore. If the four move with id 21, §16.2's alias is confirmed as a reading and this row is struck; if they do not, they are a fixed code and §16 pins it directly with 32–35 leaving §16.3's set. The record's §8 names the gap. Evidence for everything shipped: the unpublished oracle-probe record FS-01-open-4-10 §§3–6, at Excel 16.0.20326.20100 on a dev workstation, before FS-13 §2's rig was commissioned — it was registered on 2026-11-27 (RE-1143; `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**), so a run on the registered rig re-takes the record rather than editing it, and would re-open every part of this row. Related: **OPEN-12** (41–44's codes, two of them machine-composed by the same measurement) and **FS-01 OPEN-37** (the CJK ids under a CJK locale, and 51–57, unmeasurable without a ja-JP rig) |
| OPEN-26 | **What the engine culture does with a well-formed BCP-47 tag §15.4 does not carry.** §1 and §15 make the engine culture the value every other locale rule falls back to — rule 3 sends an unknown *section* LCID to it, and a section with no `[$-LCID]` uses it outright — so §15.4's 26 rows are the whole of what this engine can render a locale from. What no rule says is what happens when the *engine* culture is the one with no row: FS-10 §2's `--culture en-NZ` names a real locale the snapshot has never carried, and rule 3's remedy is circular for it, because the culture it falls back to is the one that is missing. Three answers are possible and only one is excluded outright — a silent fall back to en-US, which FS-00 §3's no-silent-approximation rule forbids; the other two are a usage error and a fall back carrying a warning code of its own, which this table has not got (W2104 is an LCID's, and its `0x{lcid:X4}` hole cannot hold a tag) | Ask the first user who needs a locale outside §15.4, and settle at the same time whether the answer is to widen the snapshot instead — `tools/gen-cultures` can emit any locale .NET carries, so the table's size is a review cost and not a technical limit, and the regeneration procedure in the unpublished culture-snapshot note is the whole of the work. **Implemented meanwhile: a refusal.** `rendlio sheets convert --culture <tag>` and `rendlio sheets diagnose --culture <tag>` accept exactly §15.4's 26 tags, matched ordinally, and refuse anything else with **exit 3** naming the accepted set (FS-10 §4). It is the branch that mints no warning code, writes no document from a locale the engine cannot honour, and can be relaxed later without breaking FS-10 §9's stability promise — where accepting a tag now and refusing it after first public release could not. The set is published as `EngineCultures.SupportedTags` so the boundary is this snapshot and never the host's ICU build, which differs between the two platforms this repo gates on |
| OPEN-27 | **How Excel derives ids 15, 16 and 17's separator from the regional settings.** §16.3's lever moved all three — `dd-mmm-yy`, `dd-mmm` and `mmm-yy` became `dd.mmm.yy`, `dd.mmm` and `mmm.yy` when `sShortDate` went to `yyyy.MM.dd` — so they follow the machine. But it is **not** a copy of the short date's separator: in pass 1 the short date was `dd/MM/yyyy`, separator `/`, and these three used `-`. One pass cannot separate "the separator is `sDate`" from "it is the short date's separator under some transform" or from "it is a setting the sweep never touched", so §16.4 composes **nothing** for them, §16's pin stands, and it is reported as a pin. The same gap has a second half: ids 20 and 21's separator did **not** follow `sShortTime`/`sTimeFormat` — pass 2's patterns separate with `.` and both ids came back with `:` — and the probe never varied `sTime`, which sat at `:` for all three passes, so "the separator is `sTime`" and "the separator is fixed at `:`" are both consistent with every reading. §16.4 composes those two from the profile's `timeSeparator`, which is the hypothesis a profile can express where a fixed colon is not; no shipped preset turns on the answer, because every one of them carries `:` | Re-take `pwsh -File tools/oracle-probe/fs01-open-4-10.ps1 -Verb regional` with **`sDate` and `sTime` on the lever beside the four patterns**, and 15–17 and 20–21 in the watch list. Four cells settle it: `sDate` moved with `sShortDate` held, `sShortDate` moved with `sDate` held, and the same pair for `sTime` and `sShortTime`. If 15–17 follow `sDate`, §16.4 composes them from the profile's `dateSeparator` and this row is struck; if they follow neither, they are a fixed code and §16 pins it directly, with 15–17 leaving §16.3's set. Evidence for what is shipped: the unpublished oracle-probe record FS-01-open-4-10 §§1.1, 6, 6.1 and 6.2, at Excel 16.0.20326.20100 on an uncommissioned rig (FS-13 §2), replayed cell for cell by `RegionalCompositionTests`. Related: **OPEN-25** (32–35 on the same lever) and **OPEN-28** |
| OPEN-28 | **Whether Excel substitutes the machine's date separator into a `/` inside a workbook's *own* `numFmt` code.** §4 and §10.3 read `/` and `:` in a date section as literals, and §16.4 composes only the built-in ids, so a custom code `m/d/yyyy` prints ASCII slashes on every machine here. On Windows the `/` of a *regional* date pattern is a placeholder that `sDate` substitutes at display time, which is why the question arises at all: if Excel applies that substitution to a declared format code too, a workbook authored on the operator's `M-d-yy` box prints `9-11-26` from a custom code as well, where this renderer prints `9/11/26`. §16.3's sweep watched **built-in ids only** and says nothing either way. Documented fallback, implemented: a `/` and a `:` in a declared code are **literals**, substituted by nothing — §4's reading, and the conservative one, because it prints what the file says | On the FS-13 §2 rig: one workbook with two cells carrying the same serial, one on built-in id 14 and one on a declared `numFmt` of `m/d/yyyy`, read back through `Range.Text` under `sDate = "/"` and then under `sDate = "-"`, restoring and verifying as §6's three passes do. If the declared code's cell moves with the lever, §4 gains a rule for `/` and `:` in a date section and this renderer needs the profile's separators on that path; if it does not, strike this row and §4's literal reading is confirmed as a reading rather than a fallback. Related: **OPEN-27** |
