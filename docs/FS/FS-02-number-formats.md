# FS-02 — Number, Date and Text Format Engine

**Purpose.** This module specifies `Rendlio.NumberFormats`: the engine that turns a cell's cached value plus its resolved number-format code into the exact display string (with colour, fill and skip metadata) that Excel would show and print. It is the single most fidelity-critical module: every visible cell value flows through it. It consumes format codes resolved by FS-01 (styles: `cellXfs/@numFmtId` → built-in table or `styleSheet/numFmts/numFmt/@formatCode`) and cached values from FS-01/Rendlio.Ooxml (`c/v`, `c/@t`), and feeds FS-03 (layout) with formatted segments, value class (alignment), and hash-fill eligibility.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M1 | Full four-section format grammar; all digit/date/text tokens; grouping and trailing-comma scaling; percent; scientific; fractions (variable + fixed denominator); colour modifiers (8 named + `[Color1..56]`); condition modifiers; locale modifiers `[$-LCID]` incl. currency literals; complete date/time tokens incl. elapsed `[h]/[mm]/[ss]` and fractional seconds; exact General algorithm; text `@` sections; boolean/error passthrough; `#####` fill rule; alignment classes; built-in numFmtId table 0–58; 1900/1904 date systems incl. leap bug; the eras of Japan, the Muslim and the Thai calendar (§10.7) and the numerals of `[DBNum1..4]` (§4); compiled-format caching; `--culture` engine culture | Recalculation (values always cached, URS M1) |
| M4 | No change (recalculated values from Rendlio.Recalc flow through the same engine unchanged) | — |
| M5 | An era or a `[DBNumN]` in a code that names no locale, under a Japanese, Chinese or Korean `--culture` (detected, reported `unsupported` — §4); the calendars §10.7 does not print | — |
| OUT | — | Natural-language `[ENG]`-style modifiers, and any other **bracketed letters-only** modifier §4's grammar table does not recognise (detected, token dropped, reported `unsupported` — §4). Bracketed content that is *not* letters-only and matches no recognised form is a malformed code, not an unsupported modifier: W2101 → General (§4) |

**Where the rules come from.** On 2026-12-29 the whole list of number formats was read in Excel 16.0.20625 (`en-US` settings) by `tools/oracle-probe/fs02-number-formats.ps1`: 2,928 format codes, of which Excel refuses 300, the names of 2,931 locale ids, and 52 values at 24 column widths. A sample of 159 cells was also printed and said the same. On 2026-12-30 and 31 the eras, the calendars and the numerals were read the same way, in 654 more codes, of which Excel refuses 5. §3–§13 and §15 state what was read, and `spec/excel-strings/number-formats.tsv` holds 24,528 cells, which a test compares with the engine one by one. What Excel refuses to load it says nothing about; such a code is W2101.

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
    UnrecognisedBracketedModifier,  // W2102 | F-NUM-lang-modifier  | Unsupported   | §4
    LocaleHighBitsStripped,         // W2103 | F-NUM-locale         | Approximated  | §15 rule 1
                                    //   (§16's reserved-id half of W2103, and all of W2112
                                    //    and W2113, are NOT members of this enum: all three
                                    //    fire upstream of Compile — §5's carrier table)
    UnknownLocaleId,                // W2104 | no id                | Status = null | §15 rule 3
    NoConditionalSectionMatched,    // W2105 | no id                | Status = null | §6 rule 4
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
    // palette = the resolved 56-entry legacy indexed palette (indices 8–63, incl. any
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

1. **The feature-id mapping lives in the caller, not here.** `DiagnosticKind` is split finely enough that each member maps to **at most one** `Features.*` constant — one member per distinct feature a code reports against, which is why the single code W2102 has two members — because RENDLIO003 requires the id to be a generated `Features.*` reference *at the call site*, and a module-local table forwarding an id as a string is the indirection that rule exists to refuse. A member whose row records no feature status maps to none and carries `Status = null`. **Which id and which status each member carries is pinned by the § that defines it and restated exhaustively, one line per member, in the `DiagnosticKind` comments above** — the adapter looks it up, it never derives it. Four of the twelve members carry an id and a status, across three ids (`F-NUM-cjk-era`, `F-NUM-lang-modifier`, and `F-NUM-locale` for both §15 rules 1 and 2); the other eight carry `Status = null`, and for those the W21xx warning *is* the report entry for that path — which satisfies FS-00's no-silent-approximation rule, a `Warn` being a `ReportBuilder` entry like any other. That reading is what settles the two code-rejection paths, W2101 and W2109: an unusable format code is not an occurrence of any NUM feature, so there is nothing to grade `approximated`, and grading the substituted `General` program — whose own rendering is faithful — would be false. This is the merged `ColorDeviations` shape: `ColorResolver.Resolve` returns deviation flags from reference-free `Rendlio.Model` and `ColorReader` maps each to its `Features.*` constant where the markup was read (`src/Rendlio.Ooxml/ColorReader.cs`). Each child that lands a W21xx emitter adds its own `DiagnosticKind` member alongside its row in the Warning codes table; the enum grows with the front rather than being frozen here.
2. **Warning templates stay in this module, the `WarningMessageTable` does not.** FS-09 §6 requires a code → template table whose wording lives beside the owning module's code table. `WarningMessageDefinition`/`WarningMessageTable` are `Rendlio.Report` types, so `Rendlio.NumberFormats` publishes the W2100–W2199 rows as plain `(string Code, DiagnosticSeverity Severity, string Template)` triples next to the `DiagnosticKind` declaration, verbatim from the Warning codes table below — severity rides in the triple because `ReportBuilder.Warn` takes it and that table is where it is decided — and the same thin adapter in the referencing project builds the `WarningMessageTable` from them. The wording is still owned and versioned here; only the table's construction moves. `Rendlio.Ooxml`'s `ParseWarnings` is the in-module form of the same table and is not a counter-example — that project references `Rendlio.Report` and is not a leaf.
3. **Message arguments travel unformatted.** `MessageArgs` is `IReadOnlyList<object?>` — verbatim the parameter type of `ReportBuilder.Warn` — and each element is the hole's *value*, not a string this module rendered: W2104's `{locale}` is the locale as the code spells it. Never what a cell holds (FS-09 §5). Two reasons, both binding. `WarningMessageTable.Format` applies `string.Format` under `CultureInfo.InvariantCulture` on purpose, because "a warning that reads differently on a German host would break golden fixtures" (`src/Rendlio.Report/WarningMessageTable.cs`); pre-stringifying here would move that conversion inside the one module in the pipeline that holds a `--culture` `CultureSpec`, putting it on the wrong side of a deliberate determinism chokepoint (FS-00 §3 R4). And a pre-stringified argument silently disables any format specifier a row of the Warning codes table below may carry — `string` is not `IFormattable`, so a hole written `{0:X4}` prints `409` rather than `0409` the moment the argument arrives as `"409"`. No row carries one today. Pass the value; the table formats it.
4. **A diagnostic in a return value cannot be dropped**, which is the reason this shape was chosen over the alternative below; `Diagnostics` is never null and is empty when the module rendered the occurrence faithfully.

*Rejected alternative, recorded so it is not re-litigated.* The other candidate was to amend FS-00 §4 to name `Rendlio.Report` as the one reference a leaf engine module may take, and give the engine a `NumberFormatEngine(ReportBuilder)` constructor. It creates no cycle (`Rendlio.Report` is itself reference-free) and it satisfies FS-09 §6 literally, but it was rejected on three grounds: FS-00 governs and its leaf sentence is demonstrably satisfiable as written, so the bar for editing the governing architecture doc — that the constraint is *wrong* — is not met; the repo's practice is already more conservative than FS-00's text, in that `Rendlio.Model` is not even in the leaf list yet was deliberately kept reference-free for this exact problem ("a design goal, not a happy accident", an internal design note); and a `ReportBuilder` field would give the engine mutable shared state and bind an engine instance to one conversion, contradicting "the engine is pure" above and making the §5 cache something other than a pure memo.

Culture data (determinism): the engine never reads OS or ICU culture data at run time. It carries three committed tables:

- **The engine cultures** (§15.4's 27), `src/Rendlio.NumberFormats/CultureData.g.cs`, written by `tools/gen-cultures`: the separators and the group sizes from .NET, the names from the table below.
- **The names**, `src/Rendlio.NumberFormats/excel-locale-names.tsv`: months, abbreviated months, days, abbreviated days and the AM/PM designators as Excel prints them, for each of the 269 locales it knows. They are Windows' own and differ from ICU's in a third of the locales: Excel's German March is `Mrz`, its Spanish January `ene.`, its Russian one `Январь`.
- **The names of the other calendars** (§10.7), `src/Rendlio.NumberFormats/excel-calendar-names.tsv`, read the same way.

```csharp
public sealed record CultureSpec(
    string Bcp47, string DecimalSep, string GroupSep, int[] GroupSizes,   // e.g. [3] en-US, [3,2] hi-IN
    string[] MonthNames, string[] MonthAbbr, string[] DayNames, string[] DayAbbr,
    string AmDesignator, string PmDesignator);
```

The files are committed and are the source of truth: nothing re-derives them during a build, and CI must never regenerate-and-diff them, because their sources vary by machine. The month names of the first two are those of our calendar in every locale.

## 2. Value model and classification

| Cached value (`c/@t`) | CellValueKind | Default handling |
|---|---|---|
| none or `n` | Number | full engine below |
| `s` (shared string), `str`, `inlineStr` | Text | §12 |
| `b` | Boolean | §13 — the text section, if there is one |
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

An empty section that carries a colour or a condition is `General`: `0.00;[Red]` prints −5 as `5` in red. The empty code is `General` too, under whatever id a cell has it (§16). Two places are not cells: a rule with an empty code states no format (FS-04 §6), and an axis or a label of a chart with one of its own shows no number (FS-05 §4.8, §5).

**Text sections.** A section containing `@` is a text section, and so is the fourth of four. Text sections are removed from the numeric list above, **every one of them**; numeric selection runs over the rest in order. A text value uses the first text section; without one it is printed as it is. If a code has **only** text sections, a number is printed as `General` (§11) without the literals the section writes: 5 under `"Qty: "@` is `5`.

Excel loads a text section only in the last place, and only one: `0;@;@` and `@;0` are refused. For files another program wrote, the rule above decides.

## 4. Token grammar

Tokens are recognised per section, longest-match, left to right, **in any letter case**. A character no token claims is a **literal**, so `€0`, `0 °`, `0x`, `0 kr` need no quotes. The exceptions are the letters Excel refuses or folds onto a date letter — `E`, `N`, and `È É Ê Ë Ñ Ð Ý ÿ Š Ș` in both cases — which are invalid (W2101 → General fallback).

| Token | Meaning |
|---|---|
| `0` | Digit placeholder; pads with `0` when no significant digit |
| `#` | Digit placeholder; pads with nothing |
| `?` | Digit placeholder; pads with the room of one digit, `OutSkip('0')`, so that decimals and fractions align |
| `.` | Decimal point; emitted as the culture's `DecimalSep`. Only the first `.` is the decimal point; later `.` are literals. In a date section it is a literal, except in the subsecond row below |
| `,` | Right after the last digit placeholder, and right before the decimal point after an integer placeholder: each comma divides the value by 1000, **whatever follows it** (`#,##0,"K"`, `0.0,,\ "M"`, `0,.0`). Right before an integer placeholder, with another one before it: grouping. Otherwise between two placeholders, and in a scientific section: nothing. Behind a fraction: invalid. Elsewhere: a literal comma |
| `%` | Multiplies the value by 100 and emits `%`, each time. In a scientific, `General` or literal-only section it only emits. Quoted `"%"` does not scale |
| `E+` `E-` | Scientific notation marker (§8), beside a digit placeholder. `E+` always emits the exponent's sign; `E-` only a minus. Excel refuses `e+` and `e-` there; the marker is emitted as written. In a section without a placeholder a small `e` is the year and the sign behind it a literal (`[$-411]ge-m-d`, §10.7), and a capital one beside a date field is invalid |
| `/` | In a numeric section with digit placeholders on both sides → fraction separator (§9). In date sections and elsewhere → literal |
| `1`–`9` | After a fraction's `/`: a fixed denominator (§9). In a date section: invalid. Elsewhere: a literal, so `24/7` prints `24/7`; right behind a `/` with no digit before it (`/5`) and with two of them (`1/2/3`): invalid |
| `*x` | Fill: repeat character `x` to fill the remaining cell width (`OutFill`). Of several in a section only the last one counts (W2108, info) |
| `_x` | Skip: advance by the width of `x` without drawing (`OutSkip`) — used to align `()` accounting formats |
| `\x` | Emit `x` literally. Dangling `\` at section end is dropped |
| `"lit"` | Emit contents literally (no token recognition inside). Unterminated quote → invalid (W2101) |
| `@` | Text placeholder (§12). `@` in a section that also contains digit or date tokens → invalid (W2101) |
| `General` | Render the value per §11 at this position. Beside a digit, a date, a `.`, a `/` or a second `General` → invalid |
| `[Black] [Blue] [Cyan] [Green] [Magenta] [Red] [White] [Yellow]`, `[ColorN]` | Colour modifier (§14) |
| `[<op><number>]` | Condition modifier, op ∈ `< <= > >= = <>`; the number may start with its point and stand between blanks (§6) |
| `[$text-locale]` | Locale/currency modifier (§15) |
| `y yy yyy yyyy…` | Year: 1–2 `y` → 2-digit; ≥3 → 4-digit |
| `m…` (run 1–2) | Month number or minute — disambiguation §10.3 |
| `mmm mmmm mmmmm` | Month abbr / full name / first character of full name; runs ≥6 behave as `mmmm` |
| `d dd` | Day 1–31 / zero-padded |
| `ddd dddd` | Day abbr / full name; runs ≥5 behave as `dddd`. `aaa` and `aaaa` are the same two |
| `h hh` | Hour (24h, or 12h when AM/PM present); runs ≥3 behave as `hh` |
| `s ss` | Second; runs ≥3 behave as `ss` |
| `s.0` `ss.00` `ss.000` | Fractional seconds, 1–3 decimals; >3 clamps to 3 (W2107; Excel refuses it) |
| `[h] [m] [s]`, any run length | Elapsed hours/minutes/seconds, padded to the run length (§10.5) |
| `AM/PM`, `A/P` | 12-hour switch + designator (§10.4) |
| `g gg ggg e ee`, `[DBNum1..4]` | The eras of Japan (§10.7): where none is printed, `e` is the four-digit year and `g` prints nothing. And the numerals of Japanese, Chinese and Korean, in the section that writes the modifier: see below. Under a Japanese, Chinese or Korean engine culture, in a code that names no locale, the numerals are dropped, and in a Japanese one the eras: feature `F-NUM-cjk-era` reported `unsupported`, W2102. What such a machine prints there is not measured |
| `B1 B2` | Our calendar and the Muslim one, for the section that writes it (§10.7). Behind a `[$…]` they say nothing. Excel refuses `B2` anywhere but at the front; the engine takes it wherever it stands |
| `b bb bbb bbbb` | The Buddhist year, of two digits or, from `bbb` on, of four (§10.7) |
| `[` letters `]` not matching any bracketed form above | Unrecognised bracketed modifier — anything in **letters-only** brackets this table does not name — OUT. Excel refuses it. Token dropped, the section otherwise renders, reported `unsupported` against `F-NUM-lang-modifier`, W2102. See the note below |

**Numerals: `[DBNumN]`.** The digit and the language of the code's locale name a numeral shape, one of those §15 rule 1 numbers; a shape in the LCID itself wins (`[DBNum1][$-2000804]0` prints Arabic digits). Read in Excel 16.0.20625 on 2026-12-30:

| Locale | `[DBNum1]` | `[DBNum2]` | `[DBNum3]` |
|---|---|---|---|
| Japanese | 1B: `〇一二三`, `十百千`, `万億兆` | 1C: `〇壱弐参`, `拾百阡`, `萬億兆` | 1D: `０１２３`, `十百千`, `万億兆` |
| Chinese, also without a country (`4`, `zh`, `zh-Hans`) | 1E: `○一二三`, `十百千`, `万亿兆` | 1F: `零壹贰叁`, `拾佰仟`, `万亿兆` | 20: `０１２３`, `十百千`, `万亿兆` |
| Chinese of Taiwan, Hong Kong and Macao, and `zh-Hant` | 21: `○一二三`, `十百千`, `萬億兆` | 22: `零壹貳參`, `拾佰仟`, `萬億兆` | 23: `０１２３`, `十百千`, `萬億兆` |
| Korean | 24: `０一二三`, `十百千`, `万億兆` | 25: `零壹貳參`, `拾百阡`, `萬億兆` | 26: `０１２３`, `十百千`, `万億兆` |

1. **A digit placeholder prints digits,** one by one: `[DBNum1][$-804]0.00` on 1234.5 is `一二三四.五○`. So does a year of four digits: `二○二三年`.
2. **`General` writes the number out,** and digits behind the decimal separator: `[DBNum1][$-804]General` on 44927.75 is `四万四千九百二十七.七五`. An elapsed count does the same. In Chinese one zero stands for the places left out before a digit, those of its own group of four: `一千○一`, but `一亿一千`. In Japanese `[DBNum1]` and `[DBNum3]`, and in Korean `[DBNum3]`, no one stands before ten, hundred and thousand: `千百`. More than sixteen digits print the first of them one by one before `兆`.
3. **A field of a date** — month, day, hour, minute, second, a year of two digits, the year of an era — is written out from 10 to 99, `[DBNum1]` without a one before ten: `十二月三十日`, `壹拾贰月叁拾日`. `[DBNum3]` prints its digits.
4. **`General` keeps all fifteen digits** of the number and not §11's eleven characters, in every locale: `[DBNum1]General` on 1234.567891234 is `1234.567891234`. A number that would need 255 characters and more prints §11's string, in ASCII digits.
5. `[DBNum4]` has ASCII digits. It asks for rule 4 only where the code names no locale.
6. In every other language, and without a locale, the numerals stay ASCII ones. Two `[DBNumN]` in a section are invalid (W2101): Excel refuses them.

**Unrecognised bracketed modifiers (the `[ENG]` rule), stated by exclusion.** FS-02's Scope lists `[ENG]`-style natural-language modifiers as OUT but *detected and reported*, and that is only reachable if the grammar can match them. Their full set is not pinned anywhere this FS can cite, and enumerating it from memory would be a guess — so the row is defined by what this table **does** recognise: a bracketed token whose content is letters and which matches none of the bracketed forms above (colour name, `[ColorN]`, condition, `[$…-LCID]`, elapsed `[h]/[mm]/[ss]`, `[DBNumN]`) is an unrecognised modifier. Three boundaries this deliberately does not cross:

- **A recognised form with a bad operand stays W2101 → General.** `[Color99]` (§14, N outside 1–56), a malformed condition, a malformed `[$…]`: the grammar matched, the operand did not. Those are invalid codes, not unsupported modifiers, and the distinction is what keeps W2101 meaningful.
- **The widening is intentional and is the decision, not a slip.** By exclusion this row also catches a bracketed token that is simply a typo. Dropping one token and rendering the rest of the section, with an `unsupported` status naming it, is a smaller fidelity loss and a more informative report than discarding a 95 %-renderable code for `General`. Excel refuses to load every such code tried (`[ENG]`, `[Purple]`, `[Rot]`), so this decides only for files another program wrote.
- **Bracketed content that is not letters-only stays W2101 → General.** `[ENG2]`, `[??]`, `[123]`. The exclusion is scoped to letters because the `[ENG]` family is a natural-language *name* family; widening the row to arbitrary bracketed bytes would swallow codes that are merely malformed, which is the same line the `[Color99]` boundary draws. The **Scope OUT row is quantified identically**, so the two statements say one thing and neither promises a treatment this grammar cannot reach.

This row reports against `F-NUM-lang-modifier`, an id of its own rather than an existing one: `F-NUM-locale` is the `[$cur-LCID]` syntax, whose `supported` occurrences must not be diluted by `unsupported` ones from a different syntax. The tokenizer never spells it: under §1's reporting contract the module emits `DiagnosticKind.UnrecognisedBracketedModifier` and never names a `Features.*` constant, which the report adapter on the FS-03 side does.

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

Compilation steps: (1) split sections honouring quotes/escapes; (2) tokenize each section per §4; (3) classify `SectionKind` — Date/Elapsed if any DateToken, Text if `@`, Fraction if FractionSlashToken, Scientific if ExponentToken, General if GeneralToken, Number if a placeholder or a decimal point, else LiteralOnly; (4) run the m/mm disambiguation pass (§10.3); (5) pre-compute `NumberSpec` (placeholder counts, grouping flag, trailing-scale commas, percent count); (6) validate; on any violation record a W2101 `FormatDiagnostic` on `CompiledFormat.Diagnostics` and substitute the compiled `General` program. That diagnostic carries **`Status = null`**: an invalid format code is not an occurrence of any NUM feature, so there is nothing to grade `approximated`, and grading the substituted `General` program — which renders faithfully on its own terms — would be false. The W2101 warning is this path's whole report entry (§1 consequence 1; §4's W2109 rejection is the same shape). The module records; the caller reports, once per distinct format code per conversion (see Caching).

`CompiledFormat.Date1904` carries the third component of the cache key onto the program itself: §10.1's serial mapping is a different function under each date system and `Format` takes only the value and the program, so the program has to say which system it was compiled for. It stores nothing new — `FormatSection.Elapsed1904Negatable` is `Kind == Elapsed && Date1904` precomputed — and it cannot disagree with the key that produced it.

**Caching.** `Compile` memoises in a `ConcurrentDictionary` keyed by `(formatCode, culture.Bcp47, date1904)` — the palette is workbook-constant, so it does not enter the key (the cache lives per conversion) — capacity **10 000 entries** with LRU eviction (hostile files can carry thousands of distinct custom formats; eviction is silent). Compiled programs are immutable and shared across threads. The capacity is registered in FS-12 §5's limit registry as an FS-02-owned row and takes **no `RENDLIO_MAX_*` override** — the ruling and its reasoning are in §4's Hostile limits paragraph.

**Caching vs diagnostics (normative — the cache must not change what the report says).** `CompiledFormat.Diagnostics` is a deterministic function of the cache key, so it is complete, immutable and safe to cache: a cache hit returns the same list and **loses nothing**. Reporting is the caller's, and the caller reports a `CompiledFormat`'s diagnostics **exactly once per distinct cache key per conversion** — it holds a per-conversion set of already-reported keys and reports only on first sight. Two consequences that must hold:

- A cache **hit** re-reports nothing. FS-09 §6 aggregates `(featureId, status)` into a `count` with up to 20 locations, so re-reporting per rendered cell would inflate a published count — a wrong number in the compat report, not a cosmetic issue.
- A cache **eviction** followed by a recompile re-reports nothing either, because the already-reported set is the caller's and is never evicted. This is what makes the capacity output-neutral, and it is the premise of the no-override ruling above: change the capacity and the report is byte-identical.

**`FormatCode` on the compiled program, and why it is a field rather than a caller's argument.** Every compile-time diagnostic can fill its own `'{code}'` hole from `Compile`'s own argument, so the record above did not need the code for them. W2105 is the one that does: it rides on `FormatResult` (the carrier table below), its template quotes the code, and `Format(in CellValue, CompiledFormat)` receives only a value and a compiled program. §1 consequence 3 requires the hole *values* to leave this module unformatted, so the code has to be reachable from the program — splitting a template's arguments between the module and its caller would put half of one message on each side of the reporting seam and make the published wording unbuildable from either. It is the key's first component, so it is a property of the cache key exactly as `Diagnostics` is: a cache hit returns the same string, and nothing about caching changes.

Which code rides where, exhaustively over the Warning codes table:

| Diagnostic | Carrier | Reported |
|---|---|---|
| W2101, W2102, W2107, W2108, W2109 | `CompiledFormat.Diagnostics` | once per distinct cache key per conversion |
| W2104, W2110, and W2103's LCID-high-bits half (§15 rules 1–3) | `CompiledFormat.Diagnostics` | once per distinct cache key per conversion |
| W2103's reserved-built-in-id half (§16.2), W2112 (§16.3) and W2113 (§16.4) | none of them — all three fire at **id → code** resolution, which is upstream of `Compile` | once per distinct `numFmtId` per conversion, by **FS-01 §6.3**'s id → code resolution in `Rendlio.Ooxml` — which references `Rendlio.Report` and is not a leaf. Nothing in `Rendlio.NumberFormats` emits either, and neither has a `DiagnosticKind` member. The first two are independent: an id can owe both, and a reserved id aliasing a machine-composed one does (§16.3). The **last two are exclusive** — they are the two answers to one question, and §16.4 states which an id takes |
| W2105, W2106, W2111 | `FormatResult.Diagnostics` | every occurrence; FS-09 §6's aggregation collapses them, and each carries its own cell location |

**A `diagnose` reports the same codes at the same cadence,** because it is a conversion that writes nothing (FS-09 §5).

## 6. Section selection and the minus sign (numbered, normative)

Input: numeric value `v`, non-text sections `S[0..k-1]` in original order (**every** text section removed, §3). A section always prints the magnitude `|v|`. Whether a `-` stands before it is decided here, and it stands **before the whole section, its literals, pads, skips and fills included**: `"$"#,##0` on −5 is `-$5`, `_($* #,##0_)` on −5 starts with `-`, `??0.0` on −5 is `-  5.0`.

1. `S[0]` takes `v` when its condition holds. Without one it takes `v ≥ 0` when k = 2 and `S[1]` has no condition either, everything when k = 1, and `v > 0` otherwise.
2. Else `S[1]` takes `v` when its condition holds. Without one it takes what is left when k = 2, and `v < 0` when k ≥ 3.
3. Else `S[2]` takes `v`.
4. Else no section does. A code with **one** section and nothing beside it prints `v` as `General`: `[>100]"big"` on 5 is `5`. With two numeric sections, a text section beside the one, or one that is `General` and nothing else (`[>100]General`, `[>100][Red]`, `[>100]`; measured 2027-01-02, 36 codes), the cell is a hash fill: `Segments = [OutFill('#')]`, `NumericHashEligible = true`, emit W2105.
5. A negative `v` gets the minus, except
   1. in a section whose own condition only negatives can meet (`<c` with c ≤ 0, `<=c` or `=c` with c < 0) — unless that section stands alone beside a text section, or alone and is `General` and nothing else: −5 is `-5` under `[<0]General` and `5 kg` under `[<0]General" kg"`;
   2. in `S[1]` of a code where neither it nor `S[0]` has a condition, and in `S[1]` of k ≥ 3 when it has none;
   3. in the `S[1]` or the `General` that takes the rest after a condition `>c`, `>=c` or `<c` with c ≤ 0, or `<=c` or `<>c` with c < 0.
6. The minus is not printed when a plain number or an improper fraction rounds to zero: −0.04 under `0.0` is `0.0`. It is printed before a literal-only section (`"lit"` on −5 is `-lit`), a fraction with an integer part (`# ?/?` on −0.02 is `-0`) and every date the 1904 system shows.
7. Conditions are tested on the raw value `v`; `<>` is `!=`; `=` uses exact double equality.

## 7. Numeric rendering (plain Number sections)

All decimal work is done on a 15-significant-digit decimal string, never on doubles, to reproduce Excel's display arithmetic:

**decimal15(x):** (1) `x.ToString("R", invariant)`; (2) parse to (sign, digits, exponent); (3) if more than 15 significant digits, round half-away-from-zero at the 15th; (4) return the exact decimal triple. All subsequent scaling/rounding is exact decimal-string arithmetic, and each scaling comma and each `%` is an exponent shift on the triple.

Render steps for the magnitude `v` under section `S`:

1. `D = decimal15(v)`, shifted by `100^PercentCount / 1000^ScaleCommas` (§4's comma row).
2. Round `D` half-away-from-zero to `FracPlaceholders` fraction digits; carries propagate into the integer digits naturally (e.g. `9.96` under `0.0` → `10.0`).
3. Integer digits go to the integer placeholders from the right; **all surplus high-order digits are emitted at the leftmost integer placeholder** as one run. An empty `0` prints `0`, an empty `?` leaves the room of one digit, an empty `#` nothing. An integer part of zero has no digit of its own (`#.##` on 0.5 → `.5`).
4. A section with a decimal point and no integer placeholder prints the integer digits before the point: 1234.5 under `.00` is `1234.50`.
5. Grouping: the culture's `GroupSep` stands between the digits at positions given by `GroupSizes` counted from the right. Beside an empty `?` it is a space, so `?,???` prints 5 as five characters.
6. Fraction digits left-to-right per placeholder. **Past the last significant digit of the rounded value** a `0` prints `0`, a `?` leaves a digit's room, and a `#` prints nothing, wherever it stands: 1 under `0.##0` is `1.0`, and 1.5 is `1.50`.
7. Literals, fills and skips are emitted at their token positions. Percent tokens emit `%` where they sit.
8. Sections with **no** digit placeholders (LiteralOnly, e.g. `"n/a"` or `;;;`) emit only their literals — the value is not shown.

## 8. Scientific notation

Let `i = IntPlaceholders` in the mantissa (before `.`), `f = FracPlaceholders`. Commas and `%` do not scale here.

1. Zero: exponent 0, and every integer placeholder prints `0` — `##0.0E+0` on 0 is `000.0E+0`.
2. `e0 = floor(log10(|v|))` computed on the decimal15 digits (position of first significant digit), not via floating log.
3. `exp = i × floor(e0 / i)` — for `i = 1` this is plain normalised scientific; for `i = 3` (`##0.0E+0`) exponents snap to multiples of 3 (engineering). For `i = 0` (`.0E+0`) `exp = e0 + 1`, and the mantissa is below 1. A mantissa with no digit at all (`E+0`, `.E+0`) is invalid.
4. `mant = v / 10^exp` (decimal shift), rounded half-away to `f` fraction digits.
5. If the rounding carries the mantissa to `10^i`, it moves to the next exponent and is rounded again.
6. Emit the mantissa per §7 steps 3–6; emit the marker char as written; emit the exponent's sign and digits at the exponent's placeholders, which pad as §7's do (`0.0E+?0` on 12 is `1.2E+ 1`).

## 9. Fractions

Applies when the section has `FractionSlashToken`. The numerator is the run of placeholders before the slash, the denominator the one behind it, literals between them and the slash allowed; `HasIntegerPart` = integer digit placeholders stand before the numerator. A `FixedDenominator` is written in digits after the `/` (`?/16`). A decimal point in the section, and digits after the denominator's own run, are invalid (W2101): Excel refuses the usual spellings and scrambles the rest. So is a fixed denominator above 32768: Excel refuses one of six digits, and prints other numbers for `# ?/32769` to `# ?/99999`.

1. `a = |v|`, with percents applied; 0 when they carry it past a double. If `HasIntegerPart`: `i = floor(a)`, `f = a − i`; else `f = a` (improper fraction).
2. **Fixed denominator `den`:** `num = floor(f × den + ½)`, 0 past 9.99999999999999E+307. Its digits print in the section's numerals, one by one: `[DBNum1][$-804]# ?/16` on 1.25 is `一 四/一六`. Above 32767 the cell is a hash fill, `?/2` on 16384 for one, unless step 4 carries it.
3. **Variable denominator:** the last convergent `p/q` of the continued fraction of `f` with `q ≤ 10^DenDigits − 1`, **computed in doubles**: `a_k = floor(x)`, `x = 1/(x − a_k)`. Excel takes no semiconvergent (π under `# ??/??` is `3  1/7 `), and its rounding shows: 0.81 is `64/79`. This is one of the few places the arithmetic is not §7's; it reproduced 1,020 of 1,020 cells. An improper fraction of 2,147,483,647 or more is a hash fill (999,999,999 is not; what lies between was not read).
4. If `num = den` and there is an integer part: `i += 1`, `num = 0`.
5. If `num = 0` beside an integer part and the numerator has no `0`: the fraction is **not shown**. When the code writes a `?` in it, everything from the integer digits to the denominator keeps its room (`5` under `# ?/?` takes the room of `5 0/0`); when it does not, it closes up (`5` under `# #/#` is `5`). The integer part then prints `0` for zero.
6. If the fraction is shown and the integer part is zero: `#` prints no digit, and what separates it from the numerator goes with it — a blank for each character when the numerator starts with `?`, nothing otherwise (`# ?/?` on 0.5 is ` 1/2`, `# 0/0` is `1/2`). A `0` in the integer part keeps both (`0 1/2`).
7. Numerator digits stand to the right in their placeholders. Denominator digits stand to the left when its first placeholder is `?` — a `0` behind them then prints `0`, so 1/2 under `# ?/?0` is `1/20`, in Excel as here — and to the right otherwise.
8. An improper fraction always shows its numerator, zero included: `?/?` on 0 is `0/1`.

The hash fills are Excel's own, so nothing is reported for them.

## 10. Date and time rendering

### 10.1 Serial mapping

1904 system (`date1904=1`): date = 1904-01-01 + `floor(serial)` days, proleptic Gregorian; weekday = table `[Fri,Sat,Sun,Mon,Tue,Wed,Thu][serial mod 7]`.

1900 system: reproduce Excel's leap bug exactly:

1. `v < 0` → the whole cell renders as hash fill, W2106 (`NumericHashEligible` true), **whichever section the code gives it**: `[h]:mm;-[h]:mm` on −0.25 is a hash fill. The one exception is a bare elapsed count (§10.5 rule 4).
2. `0 ≤ serial < 60` → date = 1899-12-31 + serial days; `serial = 0` is the fictitious 1900-01-**00**: year 1900, month 1, day token renders `0`.
3. `serial = 60` → the fictitious 1900-02-29: month 2, day 29.
4. `serial > 60` → date = 1899-12-30 + serial days (real Gregorian from 1900-03-01 on).
5. Weekday for **all** 1900-system serials: `[Sat,Sun,Mon,Tue,Wed,Thu,Fri][serial mod 7]` (Excel believes 1900-01-01 was a Sunday; this table reproduces that, and coincides with real weekdays from serial 61 on).
6. `serial > 2 958 465` (1900) or `serial > 2 957 003` (1904), both of which are 9999-12-31 → hash fill, **W2111** (`NumericHashEligible` true). So does serial 60 in a Muslim calendar (§10.7), which has no 29 February 1900; in a strict workbook 60 has its date there and 0 and 1, the last two days of 1899, have none.
7. **1904 only: a negative serial prints the date of `|v|`**, with §6's minus: −1 under `m/d/yyyy` is `-1/2/1904`, and under `m/d/yyyy;m/d/yyyy` it is `1/2/1904`.
8. **A strict workbook** (`conformance="strict"`, FS-01 §4.4) has a plainer calendar. In its 1900 system rules 2 and 3 do not hold: the date is 1899-12-30 + serial days from serial 0 on, so 0 is Saturday, 30 December 1899, and 60 is 28 February 1900. In its 1904 system rule 1 holds instead of rule 7: a negative date or time is a hash fill, and a bare elapsed count is still shown.

### 10.2 Rounding and decomposition (numbered)

1. `v` is rounded to a **whole second** — or to 10⁻ⁿ s when the section shows n subsecond digits, the longest run deciding — half up, on the time of day alone. A rounding up to 24:00:00 is the next day.
2. Every field is then **cut**, never rounded: 18:00 on a day is that day under `m/d/yyyy`, 23:59:59 is `23:59` under `h:mm`, and 30 s before midnight is still the day before.
3. `h24 = floor(sec/3600)`, `min = floor(sec/60) mod 60`, and so on. A shorter subsecond field beside a longer one is cut from it.

At exact half seconds Excel's own floating-point error decides (0.5 s and 1.5 s go up, 2.5 s goes down); the engine always goes up.

### 10.3 `m` vs `mm` disambiguation (numbered, exact)

1. Runs of length ≥3 are always month names, `[m]` always elapsed minutes. A run of 1–2 is **minutes** when
   1. an hour (`h`, `[h]`) or a second stands before it and no minutes stand between that field and it — whatever else does: `h d m` is hour, day, minutes; or
   2. the next date field is a second (`s`, not `[s]`).
2. A second that directly follows its minutes starts nothing new: in `h:mm:ss m` the last `m` is the month.

Examples: `h:mm` → minutes; `mm:ss` → minutes; `m/d/yyyy h:mm` → first run month, second minutes; `yyyy-mm-dd` → month; `h:mm h:mm` → minutes twice; `h:mm m` → minutes, month.

### 10.4 12-hour switching

If the section contains `AM/PM` or `A/P` anywhere, all hour tokens render 12-hour: `h12 = ((h24 + 11) mod 12) + 1`. `AM/PM` in any letter case renders the culture's designators (`AM`/`PM` in en-US, for `am/pm` too). `A/P` renders its own two letters in the case the code writes, `h:mm a/P` included — but the culture's designators when a `[$-…]` modifier names the section's locale. Without any such token, `h` renders 0–23.

### 10.5 Elapsed `[h] [m] [s]` with rollover math

1. The elapsed field counts everything since serial 0: `[h]` = `floor(t × 24)`, `[m]` = `floor(t × 1440)`, `[s]` = `floor(t × 86400)`, `t` rounded per §10.2.
2. Plain `m` and `s` after it are the minute and second of the hour and minute. A year, a month or a day beside it is the date's own (`[h] d` on 1.75 is `42 1`).
3. The run length is the least number of digits (`[hh]:mm` on 0.25 → `06:00`, `[h]:mm` on 1.5 → `36:00`).
4. **A bare count** — elapsed fields and literals, no other date field — needs no calendar: it prints for a negative (`[h]` on −0.25 is `-6`, in the 1900 system too) and past the year 9999. The engine counts below 10¹⁴ days, which keeps the seconds inside 64 bits; from there on the cell is a hash fill, W2111. With any other field §10.1 rules 1, 6 and 8 apply.
5. An elapsed field after another date field, two of them, and an `h` after `[h]`, `[m]` or `[s]`, an `m` (minutes) after `[m]` or `[s]` or an `s` after `[s]` are invalid (W2101): Excel refuses `[h]:[mm]` and `[h]:mm AM/PM` and prints numbers that are no time for `d [h]`.

### 10.6 Fractional seconds

`ss.00` renders seconds then the culture decimal separator then n subsecond digits, rounded per §10.2.

### 10.7 Other calendars

The third byte of the LCID in a `[$-…]` names the calendar: `[$-60409]` is calendar 06 with an English locale. Read in Excel 16.0.20625 on 2026-12-30 and 31, each day from 0 to 109,999 for the eras and the two Muslim calendars, and every 97th from there to the year 9999: `CalendarDaysTests` holds each of them.

| Calendar | Years | Months and days | Names of months and days |
|---|---|---|---|
| none, 00, 01, 80 | ours | ours | the locale's |
| 02, 0D | ours | ours | English in every locale; AM and PM stay the locale's |
| 03, the eras of Japan | `y`, however long, is the year of the era in two digits; `g` and `e` as below | ours | English, and the locale's in Japanese |
| 07, Thai | `y` and `b` 543 years ahead of ours; `e` ours | ours | its own |
| 06, and `B2`: Muslim, by rule | Muslim | Muslim | its own |
| 17, Muslim, of Saudi Arabia | Muslim | Muslim | its own |
| every other one | ours, W2103 (§15 rule 1) | ours | the locale's |

1. **The eras of Japan** print in the Japanese locale, unless its LCID names another calendar, and in calendar 03 whatever the locale. `g` is the letter of the era, `gg` the first sign of its name, `ggg` and longer the name; `e` is its year, `ee` and longer in two digits. Meiji `M 明治`, from 1868; Taishō `T 大正`, from 30 July 1912; Shōwa `S 昭和`, from 25 December 1926; Heisei `H 平成`, from 8 January 1989; Reiwa `R 令和`, from 1 May 2019. `[$-411]ggge"年"m"月"d"日"` on 45291 is `令和5年12月31日`. **A `y` behind a `g`,** whatever stands between the two in their section, is the year of the era as well, in two digits however many `y` the code writes: `[$-411]gggyy` on 45061 is `令和05`; one in front of the `g` is our year. In the Japanese locale under another calendar, and in that of Taiwan, `g` prints nothing, and the `y` behind it is what `e` is there, the whole year: `[$-404]ggyy/m/d` on 45061 is `2023/5/15`. In every other locale, `[$-C04]` and `[$-zh-Hant]` among them, a `g` changes no `y`.
2. **The first year of an era is `1`.** Where the tag ends in `-x-gannen` (`[$-ja-JP-x-gannen]`) it is `元` once the section has written `gg` or `ggg`, however many digits it asks for; under numerals that write a field out (§4) a single one, `一` or `壱`. With `g` alone it stays a number.
3. **The Muslim calendar by rule** has months of thirty and of twenty-nine days by turns, and in the years 2, 5, 7, 10, 13, 15, 18, 21, 24, 26 and 29 of every thirty a thirtieth day in the last month. Serial 61 is 29 Shawwal 1317. That of Saudi Arabia has the months of its own table from 1318 to 1450 (`MuslimCalendar.cs`), and before and after them the rule. Serial 0 is taken for 1, and serial 60 fills the cell with `#` (§10.1 rule 6). A strict workbook (§10.1 rule 8) counts straight on: serial 2, 1 January 1900, is 29 Sha'ban 1317, 60 is 28 Shawwal, and 0 and 1 fill the cell. The 1904 system names the same days.
4. **`B2`** asks for the first of the two in its own section, with Arabic names, and says nothing behind a `[$…]`, whatever that holds. Where a weekday opens the section, `B2dddd`, the days before 1 March 1900 have the one they really had; under `[$-60409]` they have §10.1 rule 5's. Excel has rule 5's as well behind another field, `B2d dddd`, or behind a `[$…]` with a locale, `B2[$-409]dddd`; and in a section without a locale that has a weekday's and a month's name it prints some of them wrong: `B2dddd, dd mmmm, yyyy` has the weekday a second time in the place of the month. The engine does neither: under `B2` those days keep the weekday they had, and both names are right.
5. **`b`** is the year of the section's calendar and 543 more: `d/m/bbbb` on 45061 is `15/5/2566`, and `B2bbbb` is 1987. In a section with a `[$…]` it is that calendar's year as it stands, 543 years ahead in the Thai one alone: `[$-41E]d mmmm bbbb` is `15 พฤษภาคม 2023`.
6. The names stand in `excel-calendar-names.tsv`, for a locale of its own, for a code that names none, and for every other one.

## 11. The `General` algorithm (numbered, exact)

Applies to numFmtId 0, to `General` tokens, and to numeric→text conversion (§3, §12). Budget: 11 characters for digits plus decimal point; the minus sign is outside the budget.

1. `v = 0` → `0`.
2. `D = decimal15(v)`; work on the magnitude `a`.
3. **Integer branch:** if `D` is integral and has ≤ 11 integer digits → emit the integer digits.
4. **Decimal branch:** if `a ≥ 1e-4` and the integer digit count `ip ≤ 11`:
   1. Available fraction digits `fd = 11 − ip − 1` (for `a < 1`, `ip = 1` for the leading `0`). If `fd < 0` → `fd = 0`.
   2. Round half-away-from-zero at `fd` fraction digits; if the carry makes the integer part exceed 11 digits → go to step 6.
   3. Trim trailing zeros, then a trailing decimal point. If the result is all zeros (rounded away) → go to step 6. Emit.
5. **Small numbers:** if `a < 1e-4` and **all** its digits fit, at most 9 of them after the point → emit them: `0.00001`, `0.000012345`, `0.000000001`.
6. **Scientific branch** (everything else):
   1. Normalise: `exp = floor(log10 a)` on decimal digits, `mant = a / 10^exp`.
   2. Exponent part `X = 'E' + sign + max(2, digits(|exp|))` digits, zero-padded to 2.
   3. Mantissa digits: `md = 11 − len(X) − 1` fraction digits at most (i.e. total chars ≤ 11); round mantissa half-away at `md`; if it rounds to 10, `mant = 1`, `exp += 1`, recompute.
   4. Trim trailing zeros and trailing point in the mantissa. Emit.

Results (fixtures): `1234.567` → `1234.567`; `123456789.123456` → `123456789.1`; `0.000123456789` → `0.000123457`; `0.000012345` → `0.000012345`; `0.0000123456789` → `1.23457E-05`; `1234567890123` → `1.23457E+12`.

This is the string of a column wide enough for it. **In a narrower one** the same steps run with the number of characters the column holds, `n`, in place of 11; FS-03 §8.1 counts them, and a minus is not one of them.

- The point counts as a character, whatever its width: 0.333333333 is `0.33333` at `n` = 7.
- The mantissa keeps one digit at least: 123456 is `1E+05` at `n` = 5.
- Where the decimals end before the first digit of the number and the scientific form fits, that is printed: 0.00051 is `0.0005` at `n` = 6, `5E-04` at 5 and `0` at 4 (measured on 2027-01-02, 14 values in 9 widths).
- Where the scientific form does not fit either, a value below 1 is written as the 0 it rounds to (`-0` for a negative one), and any other prints as `#` (§17).
- A column that holds no character prints a value of one character all the same, 0.1 as `0` and 1.5 as `2`, but not a value below 1e-4 or a negative one.

**Measured:** 41 values at 24 widths, `spec/excel-strings/narrow-columns.tsv`, every one as here.

**A code that says more than `General`** has its number shortened in the same way, and `n` is what has room beside all that the code writes: 1234.5678 under `General" kg"` is `1234.6 kg` where six digits have room before the blank. Apart from that:

- A negative number that comes to 0 is printed as the code prints a zero: without the minus, and through the third section where there is one, and in the colour of the section that prints it, where that states one. Under `General` itself it stays `-0`. A positive one stays in its own section.
- A negative number of 0.0001 up to 10,000 that has no room for a digit comes to 0 too, where it is less than half of the next above it of 1, 10, 100, 1,000 and 10,000 (−3250 under `General" kg"` is `0 kg`, −7250 is `#`), and where a whole character is missing even for what stands beside it, always: −5 under `General;"minus "General` is `0` in a column of two characters. Every other one is `#`: a number of five digits never prints as a zero.
- A number that `[DBNum1]` to `[DBNum3]` write is not shortened: it keeps all its digits or prints as `#`.

Measured on 2027-01-02 (Excel 16.0.20625): 22 codes with 9 values in 17 widths, in Calibri 11 and in Arial 10, 6,732 cells. Three of them read otherwise here, all of 12345678901.5: under `General_)_)` it has one `#` more in a column of each font, and under `"Qty: "General` it is hashed in one where Excel has room for `Qty: 1E+10`. Which negative numbers come to 0 was read off 7,840 cells more (13 codes and 42 numbers, typed and calculated), none of them otherwise here. Beside a `_x` a negative number that comes to 0 can leave the narrowest columns empty in Excel where it is a `0` here: −1/3 under `_(General` and under `[<0]General_)`. Stacked, where a literal leaves room for fewer digits than stand before the point, Excel rounds these: −5715.0464 under `"ab "General` ends in `5720` there, and in `5715` here.

## 12. Text values and `@`

1. Select the text section per §3. No text section → emit the text verbatim, class Text.
2. In the text section, each `@` emits the cell text (multiple `@` each emit it in full), and so does a `General`; literals/fills/skips emit normally; a text section with neither (e.g. `;;;"hidden"`) shows only its literals — the text value is hidden.
3. Rich-text strings (FS-01) keep their run formatting; the format engine treats the concatenated text as the `@` substitution and layout re-applies runs — a text section with literals around `@` demotes runs to the cell font (matching Excel).
4. A number under a code of text sections alone is its General string (§3, §11), class Text (left-aligned). In a column too narrow for it, it is shortened and then hashed like a number under `General` (§17 rule 1, FS-03 §8.1), but for this (measured, RE-1484, 16 values in 16 widths): a negative number that comes to nothing prints `0` and not `-0`; one whose sign takes all the room there is prints `0` or `#` by its size, as §11 has it for the longer codes (measured on 2027-01-02); and a column without room for one digit stays empty. An indent counts as it does there.

## 13. Booleans, errors, blanks

- Boolean: the word `TRUE`/`FALSE` (invariant, never localised), **through the text section** when the code has one: `;;;` hides it and `"= "@` prints `= TRUE`. Class Boolean (centred under general alignment).
- Error: render the canonical literal ignoring the format — the full FS-01 §4.3 list: `#NULL!`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#GETTING_DATA`, `#SPILL!`, `#CALC!`, `#FIELD!`, `#CONNECT!`, `#BLOCKED!`, `#PYTHON!`; kind `Unknown` renders the source text preserved by FS-01 (§4.3, W1018). Class Error (centred).
- Blank: empty segment list, class Blank.

## 14. Colour modifiers

Named colours map to fixed sRGB (these are the classic palette values, not theme colours):

| Modifier | sRGB | Modifier | sRGB |
|---|---|---|---|
| `[Black]` | #000000 | `[Magenta]` | #FF00FF |
| `[White]` | #FFFFFF | `[Yellow]` | #FFFF00 |
| `[Red]` | #FF0000 | `[Cyan]` | #00FFFF |
| `[Green]` | #00FF00 | `[Blue]` | #0000FF |

`[ColorN]`, N = 1…56, is index `N + 7` of the workbook's palette (FS-01 §6.7.1): `[Color1]` is index 8, `[Color10]` index 17 (`008000`), `[Color56]` index 63. `Compile` (§1) is passed these 56 entries, so there it is entry `N − 1`; FS-01 supplies them already resolved, including any workbook-level `styleSheet/colors/indexedColors` override. The eight names above keep their colours under such an override. Read in Excel 16.0.20625 on 2026-12-30: all 56 and the eight names, under the default palette and under lists of 8, 16, 56, 64 and 70 entries. N outside 1–56 → invalid (W2101); Excel does not open a workbook that has one.

A section's colour is for what that section prints. Two cases beside it, read on the same day: a text or a boolean under a code without a text section takes the colour of the first section when that is `General` and nothing else beside a colour or a condition (`[Red]General;0` on `words` is red; `[Red]0`, `[Red]General" x"`, `[Red]""General`, `[Red]B1General` and a `[$…]` of any kind, `[Red][$-400]General`, on it are not; a `[DBNum1]` does not count), and a number under a code of text sections alone (§12 rule 4) takes none (`[Red]@` on 5 is in the font's colour). An error value never takes one. `STY/numfmt-colors` holds this as Excel prints it, but for the text beside `General`, which `TextSectionTests` holds; `NUM/colors` holds the palette of a workbook's own.

The selected section's colour lands in `FormatResult.ColorOverride`; layout writes it into `TextRun.rgba`, overriding the font colour for the whole cell text (fills and the `#` hash fill included). Colour names are case-insensitive; locale colour names other than English are not recognised (matches stored file format).

## 15. Locale modifiers `[$-409]` / `[$€-407]`

Syntax: `[$` currency `-` locale `,` numerals `]`. The currency (possibly empty, possibly multi-char, e.g. `USD `) is what stands before the **first** `-`, and is emitted verbatim at the modifier's position; `[$€]` alone is a currency. The locale is an LCID in hexadecimal (`407`) or a language tag in any letter case (`de-DE`, `fr`). It names the **months, days and AM/PM designators**, and chooses the eras (§10.7) and the numerals (§4): separators and group sizes stay the engine culture's (default `en-US`; CLI `--culture`), so `[$€-407]#,##0.00` prints `€1,234.50` under an `en-US` culture. A bare `$` outside a modifier is always a literal dollar sign.

**The `[$…]` of the first section is the locale of the whole code.** One in a later section prints its currency; of its locale, its shape and its calendar nothing is read, and nothing reported. `[>44000]0;[$-411]ggge` prints 2019 on 43586, and `[>44000][$-407]d mmmm;d mmmm` prints `1 Mai`. What only a tag asks for a section takes from the first one when it has a tag of its own: the Thai `y`, the `元` of a first year, `b` without the 543 years (§10.7), and a system format (rule 2). `[DBNumN]` and `B2` belong to their own section. Read on 2026-12-31.

1. The high half of an LCID — or the number after the comma, `[$-en-US,200]` — carries a numeral shape and a calendar. Before a comma Excel reads a tag alone, no LCID. The shape is printed: `[$-2000401]0` on 123 is `١٢٣`, digits of the value only, and the shapes 1B to 26 write a number out as §4 says, and 27 in Hangul: `영일이삼`, `십백천`, `만억조`. No bundled font has the digits 1 to 9 of any shape, nor the month and day names of 78 of rule 4's 269 locales: the page shows placeholders for them and the report names the cell (W5004), unless a font that has them is given (FS-06 §6.4). §10.7 has the calendars that are printed. Every other one is not: the date of our calendar is printed, W2103, and the occurrence reported against **`F-NUM-locale`** as `approximated` (§1's `DiagnosticKind.LocaleHighBitsStripped`).
2. System formats: a section carrying `[$-F800]` or `[$-x-sysdate]` prints the machine's long date, and one carrying `[$-F400]` or `[$-x-systime]` the machine's time, **in place of the whole section** — nothing else the section writes is printed, the pattern beside the modifier included. The section keeps its condition and its colour; one that carries an `@` is a text section and prints its text. With a regional profile (§16.4) the pattern is that machine's `longDate` or `longTime`, and nothing is reported. Without one it is an `en-US` machine's, `dddd, mmmm d, yyyy` and `h:mm:ss AM/PM`, in the engine culture, W2110, and **`F-NUM-locale`** `approximated` (§1's `DiagnosticKind.SystemFormatExpanded`). Read in Excel 16.0.20625, `en-US`, on 2026-12-29: `[$-F800]dddd, mmmm dd, yyyy` on 44927 prints `Sunday, January 1, 2023`, once.
3. A locale Excel does not know → engine culture, W2104 — **no feature status**: `DiagnosticKind.UnknownLocaleId` carries `Status = null` (§1 consequence 1), so the warning is this path's whole report entry. `400`, `800` and `C00` mean the machine's own locale, `0` names none, and `1` and `2` are Excel's two euro formats (`[$€-1]`, `[$€-2]`): the engine culture answers all six, unreported.
4. Engine cultures (M1): 0409 en-US, 0809 en-GB, 0C09 en-AU, 1009 en-CA, 0407 de-DE, 0807 de-CH, 040C fr-FR, 100C fr-CH, 0410 it-IT, 0810 it-CH, 0C0A es-ES, 0416 pt-BR, 0413 nl-NL, 0419 ru-RU, 0415 pl-PL, 041D sv-SE, 0406 da-DK, 0414 nb-NO, 040B fi-FI, 0411 ja-JP, 0412 ko-KR, 0804 zh-CN, 0404 zh-TW, 0439 hi-IN, 0401 ar-SA, 041F tr-TR, 0418 ro-RO. These are what `--culture` accepts (OPEN-26). A section's locale is not limited to them: it is looked up among the 269 of `excel-locale-names.tsv`, a language without a region being its first region, `zh-Hans-CN` being `zh-CN`, and `FCxx` a language whose months take another form in a date (`[$-FC19]d mmmm` → `15 января`).

## 16. Built-in numFmtId table (ECMA-376 §18.8.30)

Ids 0–49 are implicit (no `numFmt` element): a workbook may use them without declaring them. Rendlio pins the **36 ids printed below** to these code strings for determinism; the section culture then localises separators/names. This section is the **complete index for the id space 0–58**, and it answers that space two ways and no third — an id is either printed in the table below or **aliased onto one that is** by the reserved-block paragraph after it. No other document enumerates the set:

| Id | Code | Id | Code |
|---|---|---|---|
| 0 | `General` | 18 | `h:mm AM/PM` |
| 1 | `0` | 19 | `h:mm:ss AM/PM` |
| 2 | `0.00` | 20 | `h:mm` |
| 3 | `#,##0` | 21 | `h:mm:ss` |
| 4 | `#,##0.00` | 22 | `m/d/yyyy h:mm` |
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

A workbook that redefines a built-in id via an explicit `numFmt` element wins over this table, silently; with an empty `formatCode` the id is `General`. Id 0 is no exception, **but in a workbook without an entry in `cellStyles` the first cell format, and each one that says the same, is `General`** whatever its id is and whatever `numFmts` says of it, and only the others take the code for id 0 (FS-01 §6.2). With an entry, whatever its name, the code counts in every cell. Measured on 2027-01-02 (Excel 16.0.20625): ids 0 to 163 redefined with a code, with `General` and with an empty one, and id 0 in cells of 17 formats, in workbooks with and without `cellStyles`. ClosedXML writes an empty code for id 0 into the workbooks it builds (read in those of 0.102.2, 0.104.2 and 0.105.1).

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

**The rule.** At id → code resolution — the same point W2103 fires, per §5's carrier table — an effective id that is machine-composed, whether pinned directly or reached through §16.2's alias, emits **W2112** once per distinct id per conversion. It records no `F-NUM-builtin` occurrence. A workbook's own `numFmt` suppresses it, as it suppresses everything else in this section: the file said what it wanted, so nothing was composed from a machine.

**That rule is what happens when nobody says which machine.** §16.4 is the other half: a run that passes `--regional-profile` states the machine, ten of these thirteen ids are **composed** from it rather than pinned, and those ten take **W2113** instead. Everything below is about the pin, and stays exactly true of an id §16.4 cannot answer.

Five things follow, and they are stated rather than left to be derived:

- **W2103 and W2112 are independent, and one id can owe both.** They are different facts: W2103 says a code was substituted for want of data, W2112 says one of several equally real codes was chosen. A reserved id aliasing a machine-composed one is both, and says both.
- **The rule is over id → code resolution, not over one caller.** The style read is where most ids are resolved, and §5's carrier table books it there. A conditional-format `dxf` that names a `numFmtId` and no code is resolved somewhere the style read cannot reach — it cannot tell a dxf a CF rule uses from one a table style uses (FS-04 Open 25) — so that front raises W2112 too, per rule rather than per id, exactly as it already raises W2103. It does **not** grade `F-CF-dxf` for it: the dxf asked for an id and got that id's code, so nothing of its own composition was approximated, and the warning rides alone under §1's `Status = null` shape.
- **W2112 is `info`, not `warn`.** Ids 14 and 22 are the ordinary date formats, so this fires on very nearly every real workbook, and a `warn` there would drown W2103's genuine substitutions. It says which of several real codes was printed, not that the page is wrong.
- **A workbook with a plain date and nothing else to report exits 0** (RE-828, 2026-12-29). Until then a pinned id also recorded `F-NUM-builtin` as `approximated`, and FS-09 §4 made that a 1: 41 of 360 public test workbooks carried the entry and 12 of them ended with 1 for nothing else. The entry was wrong about the page, which is the only ground FS-09 §3 admits for a grade. The file names an id and states no code; Excel has no single code for that id; and the string printed is one Excel itself prints, on a machine with those settings. There is nothing the file states that the page departs from. What is left is a question about the reader's machine, and it is still answered in every report, in both modes: W2112 names the id and the string, and §16.4 is how a run states another machine. An **aliased** id (§16.2) is a different case and keeps its `approximated`: there a code was substituted for want of data.
- **Ids 32–35's string is inherited, not measured.** The only code the probe observed for those four is id 21's, and id 21 is one of the thirteen — but 32–35 were **outside** the regional sweep, so one pass cannot separate "32–35 track id 21, machine-dependence and all" from "32–35 are a fixed code that coincides with id 21's on this box". §16.2's alias is what answers it, and W2112 is what stops the answer being a silent pin of a fourteenth string. Putting 32–35 on the lever is the gap **OPEN-25** is narrowed to; the record's §8 names it.

**Two of this subsection's three groups of rows — ids 5–8, ids 41–44, and the date and time ids — bite less than they look, and it is worth saying why.** Excel **materialises** an explicit `numFmt` for ids 5–8 and 41–44 when it saves — for six of the eight that means the currency string is written into the file, and ids 41 and 43, which carry no currency symbol, are written out beside their currency-bearing twins anyway. So for a workbook Excel produced, those eight cells reach this table's rows **not at all**: the explicit `numFmt` wins by the override sentence above, and the rows are read only for a hand-authored file that omits it. The date and time ids are the opposite case: Excel leaves 14–17 and 20–22 implicit, so this table's string is what renders, and those seven are what §16.3 is really about.

### 16.4 A regional profile composes ten of the thirteen, and the pin stays for the rest

FS-00 §3 R4 forbids the engine a machine to read. It does not forbid a **host** to state one. `--regional-profile` (FS-10 §2) is that statement: the host resolves a preset, a `windows-default:<culture>` derivation or a file the user wrote into a flat record of one machine's regional settings, hands it in as a value, and this section composes from it instead of pinning. Determinism is untouched — two runs with the same profile compose the same codes on every box, which is the property a pinned string was protecting in the first place.

**What composes, and from what.** The rules are the unpublished oracle-probe record FS-01-open-4-10 §6.1's, and nothing beyond them:

| ids | composed from | measured |
|---|---|---|
| 5, 6, 7, 8, 42, 44 | the profile's currency symbol, in place of §16's `$` | §6, both passes — `$` → `ZZZ` moved and nothing else in the code did |
| 14 | the profile's short-date pattern, verbatim, with the month field lowercased into §10's spelling and a character that means something in a code (`*`, `_`, a digit) escaped, so that it prints as itself | §6, both passes — `dd/MM/yyyy` → `dd/mm/yyyy`, `yyyy.MM.dd` → `yyyy.mm.dd`. The escape was not read from Excel; Windows prints such a character as it stands (`GetDateFormatEx`, 2026-12-29) |
| 20, 21 | the hour field's **width** from the profile's short- and long-time patterns, the profile's time separator, and `mm` / `mm:ss`; any AM/PM designator is dropped | §6, both passes — `HH:mm` → `hh:mm`, `h.mm tt` → `h:mm` |
| 22 | id 14's code, a space, id 20's code | §6, both passes |

Four consequences, stated rather than left to be derived:

- **Ids 15, 16 and 17 are not composed, and their absence is the honest answer rather than an omission.** §6.2 records that their separator moved with the lever *and* that "the function from settings to separator is **not** established by this probe" — pass 1's short date was separated with `/` and those three used `-`. Composing them would put a second guess on top of §16's, so a profile leaves the pin standing for them, and they keep reporting it as a pin (W2112) however good the profile is. **OPEN-27** carries the discovery task.
- **The currency symbol is quoted when §4 would not read it as a literal.** §4's unquoted-literal set is `$+-():! ^&'~{}<>=`, so `$` composes verbatim — which is why an `en-US` profile reproduces §16's own rows for 5–8, 42 and 44 character for character — and `CHF`, `€` and `¥` compose as `"CHF"`, `"€"`, `"¥"`. A letter left unquoted would be read as a **field**: `CHF#,##0` carries an `h`, §10.3 classifies the section as a time, and the cell prints a time where a currency belongs. §6 read `ZZZ` unquoted off Excel's object model and this section departs from that spelling knowingly — the two print identical glyphs, Excel's own *file* spelling quotes the symbol as well (§16.1), and only one of them renders a number.
- **Id 22 is the short date and the short time**, with the short date's own year width. §16's row is an `en-US` machine's, `m/d/yyyy h:mm`, read there on 2026-12-29; ECMA-376's `m/d/yy h:mm` is not what Excel prints.
- **A pattern with no measured translation is refused, not approximated.** An era designator, a one- or three-character year field, a time pattern with no hour, a **short** time whose minute field — or a **long** time whose minute or second field — is absent or is not the two-character one all four readings carried, a currency symbol carrying a `"` that §4 cannot escape — each is a usage error naming the field (FS-10 §2, exit 3). The gate follows what the id needs: id 20 composes `mm` and asks the pattern for an hour and a minute, id 21 composes `mm:ss` and asks for a second as well, so `HH:mm` is a short time and not a long one — which is the shape every preset in the tree carries. Two is the width §6 read on both passes, and emitting it over a pattern that said `m` would state a width the machine did not. Day and month **widths** need no such gate and are copied verbatim: §4's grammar table defines every run length including the over-long ones, so there is no unmeasured case to refuse. Rendering something invented out of an untranslatable pattern is what FS-00 §3 R2 forbids, and a profile is a value a user typed, so refusing it at the boundary costs a run that had not started.

**What is reported.** At the same id → code resolution as W2112, an id this section composed emits **W2113** once per distinct id per conversion, naming the profile and the composed code, at `info`. Like a pin it records **no** `F-NUM-builtin` occurrence: nothing was approximated, and grading `rendered` here would be this stage vouching for a rendering it never performs. So neither code moves the exit code; what a profile moves is the printed string and which of the two codes names it. A string of another width can print as `####` where the pinned one did not, or the other way round (FS-03 §8.1). W2112 and W2113 are exclusive per id, and a workbook can carry both, because ids 15–17 always take the first.

**What a profile does *not* reach**, so that a reader does not infer it:

- **A workbook's own format codes are untouched**, except the two system formats, which print the profile's `longDate` and `longTime` (§15 rule 2). A `/` or a `:` inside a code the file declares is a literal (§4, §10.3) and stays one; the profile's separators are not substituted into it. Whether Excel substitutes the machine's date separator into a *custom* code's `/` is **OPEN-28** — unmeasured, with the literal reading as the documented fallback.
- **A conditional-format `dxf` that names a bare `@numFmtId`** is composed from the profile like a cell's own id, and reports W2113 for it as the style read does. Without a profile it takes §16's pin and W2112. A dxf that states a code has that code (FS-04 Open 25 is about the shape, which Excel's own writer does not produce).
- **Everything the profile records that no id follows** — the list separator, the date separator, the two currency placement patterns, the AM/PM designators, the first day of the week, and the decimal and group separators. They are carried because a profile is a record of a machine and a partial record is one nobody can re-take a reading against; the two that look like they should compose, `decimalSeparator` and `groupSeparator`, are `--culture`'s job (§15.4), and composing them here would give one run two answers.

## 17. Fill `*`, skip `_`, the `#####` rule, and alignment

**Fill.** `OutFill(ch)`: layout computes `n = floor(remainingCellWidth / advance(ch))`, `n ≥ 0`, and expands to `n` copies at that position, after all fixed segments are measured. One fill per section (§4). **The whole display has at most 255 characters**, a skip counted as one and the copies among them: in a wider cell, as a range merged over many columns is one, Excel ends the fill there and leaves the rest empty (measured, RE-1966, build `16.0.20625`, 2026-12-31: five codes in ranges of up to 16,384 columns). A fill whose character has no width, `*` before a U+200B, is none: the display prints as without it.

**Skip.** `OutSkip(ch)`: layout adds `advance(ch)` in the cell font to the pen position; no glyphs, no underline/strikethrough coverage. In a cell that wraps, and under the alignment `fill`, every skip is as wide as a blank, whatever it names (FS-03 §8.5, §8.2).

**Column-too-narrow rule (numbered):**

1. Applies only when `NumericHashEligible`: a number, a date, a boolean and an error, and per §6/§10 the hash-fill cases; a number under `@` too. A text is hashed for its width only where its section has something before a fill, as `@*.` for the dots of a table of contents has: too long for its column, `A longer text` is `#####` there, in a cell that wraps too. Behind an indent, under `*.@`, sized down or under the alignment `fill` it is not (measured, RE-1966: 18 codes in up to sixteen alignments), and every other text clips or spills per FS-03. In a column of three characters Excel prints `##` for `#DIV/0!` and for `TRUE` (read and printed, 2026-12-29). **A formatted value of more than 255 characters is `#` in every column**, a skip counted as one: a number, a date, and a text whose section says anything beside `@` or `General`, such as `@" kg"`, `@_)`, `@* ` and also `[Blue]@`, `[$-409]@` and `""@`, which add nothing one sees. A text under `@` or `General` and nothing else prints whole, and so does one under a code without a section for texts (measured with 300 characters under 23 codes, RE-1484).
2. After formatting, layout measures the fixed segments' width `W` (fills counted at 0) in the cell font and compares it with the room `A` the column leaves. Both are counted as Excel counts them, in whole pixels of the printer (FS-03 §8.1).
3. If `W ≤ A` → render normally.
4. Else replace the entire cell display with `#` repeated `floor(A / advance('#'))` times, 255 times at the most — at least once for a number under `General` that was typed in; under any other code, for the result of a formula, and for `TRUE` or an error, a column with no room for one `#` stays empty. Where the display has a skip, the `#` in the place of that character is left out (FS-03 §8.1). `ColorOverride` still applies. The compat report is unaffected: hashing is what Excel does, and neither this module nor layout records anything for it.

**Who computes what.** The arithmetic of the Fill paragraph and of rule 4 is **FS-02's**, as a pure function of numbers layout passes in: `Rendlio.NumberFormats.SegmentFillResolver` exposes `Resolve(segments, A, advance)` for the fill and `HashFill(A, advance)` for rule 4's replacement display. **FS-03** computes `A` and rule 2's `W`, supplies the cell-font `advance` function, and makes the rule 1/2/3 decision of which — if either — to call. This keeps §1's leaf rule intact: the resolver names no font and no FS-03 or FS-06 type, and it measures nothing the `advance` argument does not hand it. Two consequences worth stating rather than deriving. A display that already *is* a fill — §6 rule 4's and §10.1 rules 1 and 6's `[OutFill('#')]` — resolves through the **Fill** paragraph, so its count is `floor(A / advance('#'))` and may be 0; rule 4's least count is for the display it *replaces*. And a `*` fill and rule 4's hash are the only two places a count is width-derived, so a section carrying two `*` has no count rule at all — which is why §4 keeps the last and reports W2108 for the rest, and why the resolver refuses a display carrying two.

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
| 6 | 0.000012345 | `General` | `0.000012345` |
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
| 21 | 3.14159 | `# ??/??` | `3·` + `⌴(0)` + `1/7` + `⌴(0)` |
| 22 | 0.26 | `# ?/16` | `·4/16` |
| 23 | 5 | `# ?/?` | `5·` + `⌴(0)⌴(/)⌴(0)` (fraction not shown) |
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
| 41 | 5 | `"Qty: "@` | `5` (class Text) |
| 42 | 255 | `[Blue]0" units"` | `255 units` in #0000FF |
| 43 | 1234.5 | `[$€-407]#,##0.00` | `€1,234.50` |
| 44 | 1234.5 | `[$-409]#,##0.00` | `1,234.50` |
| 45 | TRUE | `0.00` | `TRUE` (centred) |
| 46 | #DIV/0! | `0.00` | `#DIV/0!` (centred) |
| 47 | -5 | `"x"0.0` | `-x5.0` |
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
| F-NUM-cjk-era | Era tokens `g/e`, `[DBNum1..4]` | M1 |
| F-NUM-thai-calendar | Hijri and Buddhist calendars (`B2`, `b`) | M1 |
| F-NUM-lang-modifier | `[ENG]`-style and other unrecognised bracketed modifiers (detected, dropped) | OUT (detected+reported) |

## Warning codes

FS-02 owns sub-range **W2100–W2199** of the W2xxx styles/number-format range.

| Code | Severity | Message template | When |
|---|---|---|---|
| W2101 | warn | Invalid number format code '{code}': {reason}; General used | Any grammar violation in §4/§5 (bad section count, unterminated quote, @ mixed with digits, condition on section 3+, ColorN out of range) |
| W2102 | warn | Format modifier '{token}' not supported; token ignored | An era or a `[DBNumN]` without a locale under a Japanese, Chinese or Korean engine culture, or an unrecognised bracketed modifier (§4) |
| W2103 | warn | Number format {id} approximated with '{code}' | Ids 23–36/50–58 (reserved, §16.2) without workbook override; LCID with a calendar the engine does not print (§15 rule 1) |
| W2104 | info | Unknown locale id {locale}; engine culture '{culture}' used | A locale Excel does not know (§15 rule 3) |
| W2105 | warn | No condition of the number format '{code}' takes the value of the cell; the cell shows # | §6 rule 4 |
| W2106 | warn | Negative date or time, which the workbook's date system does not have; the cell shows # | §10.1 rules 1 and 8, §10.5 |
| W2107 | info | Fractional-second precision clamped to 3 digits | Subsecond token longer than `.000` |
| W2108 | info | Additional '*' fill tokens ignored (one per section) | More than one `*` in a section |
| W2109 | warn | Format code longer than 255 UTF-16 units rejected; General used | Hostile-limit breach (§4; registered FS-12 §5) |
| W2110 | info | System format [$-{{F800\|F400}}] expanded to fixed pattern | §15 rule 2 |
| W2111 | warn | The value of the cell has no date in the calendar of its number format; the cell shows # | §10.1 rule 6 — past 9999-12-31 in either system, and serial 60 in a Muslim calendar, or 0 and 1 in a strict workbook. A negative serial under 1904 is **not** this code's: rule 7 renders it, signed, and in a strict workbook it is W2106 |
| W2112 | info | Built-in numFmtId {id} has no single code; pinned to '{code}' | Ids 5–8/14–17/20–22/42/44 (machine-composed, §16.3) and every reserved id aliasing one of them, without workbook override — and, under `--regional-profile`, only the ids §16.4 leaves pinned |
| W2113 | info | Built-in numFmtId {id} composed from regional profile '{name}' as '{code}' | The ids §16.4 composes from a `--regional-profile` — 5–8, 14, 20–22, 42, 44 and every reserved id aliasing one of them — without workbook override. Exclusive with W2112 per id |

## Fixtures

All under `spec/fixtures/NUM/<id>/`, in one of two shapes. The usual one is a **workbook** fixture: `input.xlsx` + `expected.ir.json` and/or expected-strings assertions + `README.md`, and rows 1–50 of §18 are distributed across these and asserted verbatim. The second is a **codes-and-values** fixture: `expected.json` + `README.md` and no workbook, for a claim whose subject is a format code and the value it prints rather than a file — §16.4's two regional-profile rows are the whole of that shape today, and each README states why it has no workbook (a committed `input.xlsx` needs an `spec/excel-verdicts.json` verdict, and a verdict needs the FS-13 §2 rig, which is not commissioned). A codes-and-values fixture claims no §18 row.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| NUM/sections-basic | F-NUM-sections | rows 10–12; empty-section hiding; 2-section abs-value negatives |
| NUM/placeholders | F-NUM-placeholders | rows 7–9, 24, 47; `?` pad segments present; sign placement after literals |
| NUM/grouping-scaling | F-NUM-grouping, F-NUM-scaling | rows 15–16; `#,##0,,` grouping+÷10⁶; hi-IN `[3,2]` group sizes |
| NUM/percent | F-NUM-percent | rows 13–14; `%%` ×10⁴; quoted `%` does not scale |
| NUM/scientific | F-NUM-scientific | rows 17–18, 48; E- sign suppression; exponent min-digit padding |
| NUM/fractions | F-NUM-fraction | rows 19–23, 49; π→`3  1/7 `; the hidden fraction's room; improper `7/2` |
| NUM/colors | F-NUM-color | row 42; `[Color3]`→indexed 10 of the workbook's own palette; TextRun.rgba override in IR |
| NUM/conditions | F-NUM-condition | rows 37–39; no minus where only negatives meet the condition; W2105 on no-match |
| NUM/locale-lcid | F-NUM-locale | rows 27, 43–44; the currency literal at both its spellings and the bare `$` beside them; locales that change no separator; rule 1's numeral shape, and a calendar it does not print (W2103); rule 3's miss (W2104); rule 2's two system formats (W2110) alone, with high bits, and in the `[$-F800]dddd, mmmm dd, yyyy` spelling Excel itself writes, which prints the date once |
| NUM/date-tokens | F-NUM-date | rows 25–26, 28–31 and 35 — row 27 is `NUM/locale-lcid`'s, because its `[$-407]` is a §15 modifier and not a date token; §10.3's disambiguation matrix (`h:mm`, `mm:ss`, `m/d/yyyy h:mm`, `yyyy-mm-dd`) over one serial; `mmmmm`; §10.1's weekday table across serials 0, 59, 60 and 61, so both fictitious dates and their real neighbours are pinned; §10.2 rule 2's cut at the displayed hour; a negative serial (W2106) beside one that rounds to zero; §10.4's four designator spellings — `AM/PM`, `A/P` and `a/p` at an AM and a PM hour each, `am/pm` at a PM hour only — its AM cell is `NUM/ampm-case`'s, which carries all four spellings at both hours |
| NUM/ampm-case | F-NUM-date | §10.4's four designator spellings, each at an AM and a PM hour |
| NUM/elapsed | F-NUM-elapsed | rows 32–33, 36; rule 1 at each of its three units; rule 2's whole modulo chain over one value (`[h]:mm:ss` on `1.3628125` → `32:42:27`), and the same value one displayed unit coarser; rule 3's pad against its own one-letter contrast (`[hh]:mm` and `[h]:mm` on `0.25`); rule 4's 1900 half on an elapsed section, which row 36's date section cannot show. The 1904 minus is `NUM/date1904`'s, beside the hash fill it is the other half of |
| NUM/subseconds | F-NUM-subsecond | row 34; no double-rounding of seconds (2.7 s under `hh:mm:ss.0` → `00:00:02.7`); midnight rollover 23:59:59.6→`hh:mm`, and the same value under `yyyy-mm-dd hh:mm` where the rolled minute moves the calendar day; §10.6 on an elapsed section (`[ss].00`). No code here spells a clamped subsecond run — W2107's cell is `NUM/invalid-formats`' `s.0000`, this table's row below, and that fixture's subject is Excel refusing such a code |
| NUM/general-11char | F-NUM-general | rows 1–6; integer/decimal/scientific switchovers; trailing-zero trimming |
| NUM/text-at | F-NUM-text | rows 40–41; multiple `@`; text hidden by literal-only text section |
| NUM/bool-error | F-NUM-bool-error | rows 45–46; centred alignment class in IR |
| NUM/hash-fill | F-NUM-hash-fill | rule 1's eligibility per value kind — everything true but text and a blank — and rule 4's hash count, `max(1, floor(A / advance('#')))`, at and below one glyph. The two halves land at different tiers: eligibility is a `FormatResult` field and is asserted on the fixture's cases, while the count needs `A` and a font, so it is asserted over a stub advance function and the narrow-column rendering waits on FS-03/FS-06 (the fixture's README records that) |
| NUM/fill-skip | F-NUM-fill-skip | row 50; accounting `_($* #,##0.00_)` produces Fill+Skip segments; of two `*` the last one counts (W2108) |
| NUM/builtins | F-NUM-builtin | every id 0–49 renders per §16, partitioned as §16 partitions them: the **36 printed ids** against their code strings (id 47 = `mm:ss.0`, 37–40 carrying the `_)` skip, 41–44 the four-section accounting codes), and the **14 aliased ids** against §16.2's aliases — 23–26 → id 0's `General`, 27–31/36 → id 14's `m/d/yyyy`, and **32–35 → id 21's `h:mm:ss`**, a time on the same serial their neighbours render a date on (reserved id 30 asserts W2103). The sweep's cells name the ids **implicitly** — the workbook declares no `numFmt` for any of them — and three cells reach past it: one reserved id from the half of the block above 49 (50 → id 14), a **second** cell on one reserved id, which is what makes "emit W2103 once per id" falsifiable, and §16's override sentence over a *reserved* id (a declared `numFmt` on 58 wins and silences both the W2103 and the W2112 that id would earn — the arm `STY/numfmt-builtin-ids` cannot reach, because it overrides a pinned id). The eight two-section ids (5–8, 37–40) are probed from **both** sides: the positive pins section 1 including all eight ids' `_)` skip, and the negative pins §6's section-2 selection, §3's absolute-value rendering with no automatic minus, and §14's `[Red]` on 6, 8, 38 and 40 — with `colorOverride` stated explicitly, `null` included, on every case in the file. No §18 row is claimed here; the W2103 and W2112 halves are emitted upstream of `Compile` (§5's carrier table) and are asserted against the real style read |
| NUM/date1904 | F-NUM-date1904 | the only workbook in the repo declaring `workbookPr/@date1904`; three of its four cells are asserted under **both** systems, so the date system is the only variable. One serial 1 462 days apart (`44927` → `2027-01-02` under 1904, `2023-01-01` under 1900); §10.5 rule 4's two halves on one cell (`-1.5` under `[h]:mm` → `-36:00`, and hash fill + W2106 under 1900); §10.1 rule 7 against rule 1 on one cell (`-1` under `m/d/yyyy` → `-1/2/1904` under 1904, hash fill + W2106 under 1900 — one value, two rules, and only one of them a report entry); and the 1904 epoch, which is a real date where 1900's serial 0 is not |
| NUM/cjk-era-detect | F-NUM-cjk-era, F-NUM-thai-calendar, F-NUM-lang-modifier | the era letters without a locale, printed as in Excel; an era in Japan, `[DBNumN]` in China, `B2` and `b`; `[ENG]` and one non-`[ENG]` letters-only bracketed modifier → status unsupported + W2102, the token dropped (§4), while `[Color99]` and a non-letters-only bracket (`[123]`) both stay W2101 → General — the two boundaries §4's note draws |
| NUM/calendars | F-NUM-cjk-era, F-NUM-thai-calendar | §10.7 and §4's numerals in a workbook Excel opens, each cell as Excel prints it: the first day of an era and the day before it, `元`, calendar 03; both Muslim calendars, with Arabic and with English names, and the day they do not have; the Thai years; the numerals of the four locales under `General`, a placeholder and a date; one locale for a whole code |
| NUM/invalid-formats | grammar, and every compile-time diagnostic | 5-section code, unterminated quote, 300-char code, condition on section 3, `@`+digits → W2101/W2109 and the §5 step 6 substitute; `s.0000` → W2107; `*x0*y` → W2108; and the two boundaries §4's unrecognised-modifier note draws — `[ENG]` dropped and reported, `[123]` and `[Color99]` merely malformed |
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
| OPEN-1 | ~~How wide is an empty `?` on paper?~~ As wide as a digit: `0.0?` and `0.0_0` print 1.2 on the same spot, in Calibri 11 and in Arial 20 (§4) | Done, 2026-12-29 |
| OPEN-2 | ~~Which fraction Excel takes on a tie.~~ The last convergent, in doubles; there is no tie to break (§9 step 3) | Done, 2026-12-29 |
| OPEN-3 | How many `#` a cell no section takes prints. **Measured:** as many as the column holds, like any hash fill (`.Text` at 60 and 150 characters wide). Open: the count at a given width, which is §17's and FS-03's | FS-03 OPEN-57 |
| OPEN-4 | ~~General: is the minus inside the 11-character budget?~~ Outside it: −99999999999 prints in full (§11) | Done, 2026-12-29 |
| OPEN-5 | ~~Error values in too-narrow columns: hash, clip, or shrink.~~ Hashed, and so is a boolean (§17 rule 1) | Done, 2026-12-29 |
| ~~OPEN-6~~ **RESOLVED** (RE-1484) | A number under `@` in a column too narrow for it. | Excel shortens it like any `General` number, 1234.567 to `1235` at six characters, and hashes it when that does not help; so does this engine (§12 rule 4). ~~Which text section a value takes when a code has several~~: Excel refuses to load such a code. |
| OPEN-7 | ~~Does `am/pm` print lowercase designators?~~ No (§10.4) | Done, 2026-12-29 |
| OPEN-8 | ~~Which of two `*` fills in one section wins.~~ The last (§4) | Done, 2026-12-29 |
| OPEN-9 | ~~What `[$-F800]` and `[$-F400]` print, and whether it replaces the section's other tokens.~~ **Measured 2026-12-29** in Excel 16.0.20625 with `en-US` settings: the machine's own long date or time, once, in place of the whole section. §15 rule 2 says so | Done |
| OPEN-10 | ~~Does `[$-439]` group in lakhs?~~ No: the locale changes no separator and no group size (§15) | Done, 2026-12-29 |
| OPEN-11 | ~~What does Excel print for `[ENG]` and its like?~~ It refuses to load them (§4) | Done, 2026-12-29 |
| OPEN-12 | ~~The ECMA-376 §18.8.30 code strings for built-in numFmtIds **41–44**.~~ ~~**Read out of the oracle** (Excel 16.0.20326.20100) and not yet transcribed.~~ **Transcribed and shipped.** §16 pins all four — 41 `_(* #,##0_);_(* (#,##0);_(* "-"_);_(@_)`, 42 `_($* #,##0_);_($* (#,##0);_($* "-"_);_(@_)`, 43 `_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)`, 44 `_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)` — on the oracle reading, which this row's task named as one of its two sanctioned routes and is the one that was available. Read a second way as well: Excel **materialises** all four as explicit `numFmt` elements when it saves, so these are its own writer's strings, not an inference from a rendered cell. **42 and 44 carry the machine's currency symbol** and are therefore in §16.3's machine-composed set, which 41 and 43 are not. What is **narrowed and still open**: the cross-check against ECMA-376 §18.8.30 itself. This FS has no citable transcription of those four rows and none is reachable from this tree, so the check that settled 37–40 and 47 — standard against oracle, with §16 saying which it pins — could not be run for these. §16.1 records that gap where a reader meets the strings | Obtain §18.8.30's four rows from the standard and compare them with the pinned strings above. If they agree, strike this row. If they disagree, resolve it the way §16.1 resolves 37–40 and 47 — the renderer pins what Excel prints — and record the standard's row beside it. Clean room: never from a competitor's source, never from memory; a remembered row is what this decision has forbidden from the start and the prohibition does not lapse because the id is now pinned from elsewhere. Evidence for the shipped strings: the unpublished oracle-probe record FS-01-open-4-10 §§3–5; driver `tools/oracle-probe/fs01-open-4-10.ps1` |
| OPEN-13 | ~~Which spellings does Excel read in another letter case?~~ All of them, `e+` excepted (§4) | Done, 2026-12-29 |
| OPEN-14 | ~~Which commas divide by 1000?~~ The ones right behind the last placeholder, whatever follows, and the ones right before the point (§4) | Done, 2026-12-29 |
| OPEN-15 | ~~Eleven degenerate token combinations.~~ Refused by Excel, or printed as §4, §8, §9 and §10 now say | Done, 2026-12-29 |
| OPEN-16 | ~~Where does the minus stand beside a `?` pad?~~ Before the whole section (§6) | Done, 2026-12-29 |
| OPEN-17 | ~~Does a number that rounds to zero keep its minus?~~ No (§6 rule 6) | Done, 2026-12-29 |
| OPEN-18 | ~~What does `.00` do with the integer digits?~~ It prints them (§7 step 4) | Done, 2026-12-29 |
| OPEN-19 | ~~What does a serial past 9999-12-31 print?~~ A hash fill (§10.1 rule 6) | Done, 2026-12-29 |
| OPEN-20 | ~~Does a date-only code round its serial to the nearer day?~~ No: the value is rounded to the second and cut (§10.2). `44927.75` under `yyyy-mm-dd` is `2023-01-01` | Done, 2026-12-29 |
| OPEN-21 | ~~What happens when no section takes a value?~~ §6 rules 1 and 4 | Done, 2026-12-29 |
| OPEN-22 | ~~What does an elapsed section do with other fields, negatives and large values?~~ §10.5 | Done, 2026-12-29 |
| OPEN-23 | ~~Do the carries run in an improper fraction?~~ No (§9 step 4) | Done, 2026-12-29 |
| OPEN-24 | ~~Where do a denominator's digits stand beside a `0`?~~ §9 step 7 | Done, 2026-12-29 |
| OPEN-25 | ~~**Thirteen built-in ids have no single code, and §16 pins one for each without saying so**, and nine more ids disagree with §16 for two other reasons.~~ **All three parts implemented; one measurement gap left.** (a) §16.3 now states the rule: an effective id that is machine-composed — 5–8, 14–17, 20–22, 42, 44, or any reserved id aliasing one of them — emits **W2112** once per distinct id, at the id → code resolution §5's carrier table already puts W2103 at. Pinning one string per id is unchanged and still right (FS-00 §3 R4); what changed is that it is no longer silent. (b) §16 pins `_)` for 37–40 and `mm:ss.0` for 47 — the oracle over ECMA-376's rows — and §16.1 says which it pins and why, as this row required. (c) §16.2 moves 32–35 off the reserved *date* fallback onto id **21**, and the whole reserved block is now expressed as an **alias onto another built-in id** rather than as two fallback code strings, which is the form Excel's own renumbering was measured in. What is **narrowed and still open**: 32–35 were never on the regional lever, so whether they *track* id 21 (machine-dependence and all) or merely coincide with it on the probe box is unmeasured. §16.2 answers it by alias and §16.3 reports it under (a) — which is what this row required instead of a fresh pin — but the alias is a decision, not a reading | Re-take the regional sweep with **32–35 in its watch list**: `pwsh -File tools/oracle-probe/fs01-open-4-10.ps1 -Verb regional`, whose three passes restore the machine and verify the restore. If the four move with id 21, §16.2's alias is confirmed as a reading and this row is struck; if they do not, they are a fixed code and §16 pins it directly with 32–35 leaving §16.3's set. The record's §8 names the gap. Evidence for everything shipped: the unpublished oracle-probe record FS-01-open-4-10 §§3–6, at Excel 16.0.20326.20100 on a dev workstation, before FS-13 §2's rig was commissioned — it was registered on 2026-11-27 (RE-1143; `docs/ops/oracle-rig.md` §1 pins **16.0.20326.20144-CC**), so a run on the registered rig re-takes the record rather than editing it, and would re-open every part of this row. Related: **OPEN-12** (41–44's codes, two of them machine-composed by the same measurement) and **FS-01 OPEN-37** (the CJK ids under a CJK locale, and 51–57, unmeasurable without a ja-JP rig) |
| OPEN-26 | **What the engine culture does with a well-formed BCP-47 tag §15.4 does not carry.** §1 and §15 make the engine culture the value every other locale rule falls back to — rule 3 sends an unknown *section* LCID to it, and a section with no `[$-LCID]` uses it outright — so §15.4's 27 rows are the whole of what this engine can render a locale from. What no rule says is what happens when the *engine* culture is the one with no row: FS-10 §2's `--culture en-NZ` names a real locale the snapshot has never carried, and rule 3's remedy is circular for it, because the culture it falls back to is the one that is missing. Three answers are possible and only one is excluded outright — a silent fall back to en-US, which FS-00 §3's no-silent-approximation rule forbids; the other two are a usage error and a fall back carrying a warning code of its own, which this table has not got (W2104 names a section's locale and says that the engine culture is used, and here it is the engine culture that is missing) | Ask the first user who needs a locale outside §15.4, and settle at the same time whether the answer is to widen the snapshot instead — `tools/gen-cultures` can emit any locale .NET carries, so the table's size is a review cost and not a technical limit, and the regeneration procedure in the unpublished culture-snapshot note is the whole of the work. **Implemented meanwhile: a refusal.** `rendlio sheets convert --culture <tag>` and `rendlio sheets diagnose --culture <tag>` accept exactly §15.4's 27 tags, matched ordinally, and refuse anything else with **exit 3** naming the accepted set (FS-10 §4). It is the branch that mints no warning code, writes no document from a locale the engine cannot honour, and can be relaxed later without breaking FS-10 §9's stability promise — where accepting a tag now and refusing it after first public release could not. The set is published as `EngineCultures.SupportedTags` so the boundary is this snapshot and never the host's ICU build, which differs between the two platforms this repo gates on |
| OPEN-27 | **How Excel derives ids 15, 16 and 17's separator from the regional settings.** §16.3's lever moved all three — `dd-mmm-yy`, `dd-mmm` and `mmm-yy` became `dd.mmm.yy`, `dd.mmm` and `mmm.yy` when `sShortDate` went to `yyyy.MM.dd` — so they follow the machine. But it is **not** a copy of the short date's separator: in pass 1 the short date was `dd/MM/yyyy`, separator `/`, and these three used `-`. One pass cannot separate "the separator is `sDate`" from "it is the short date's separator under some transform" or from "it is a setting the sweep never touched", so §16.4 composes **nothing** for them, §16's pin stands, and it is reported as a pin. The same gap has a second half: ids 20 and 21's separator did **not** follow `sShortTime`/`sTimeFormat` — pass 2's patterns separate with `.` and both ids came back with `:` — and the probe never varied `sTime`, which sat at `:` for all three passes, so "the separator is `sTime`" and "the separator is fixed at `:`" are both consistent with every reading. §16.4 composes those two from the profile's `timeSeparator`, which is the hypothesis a profile can express where a fixed colon is not; no shipped preset turns on the answer, because every one of them carries `:` | Re-take `pwsh -File tools/oracle-probe/fs01-open-4-10.ps1 -Verb regional` with **`sDate` and `sTime` on the lever beside the four patterns**, and 15–17 and 20–21 in the watch list. Four cells settle it: `sDate` moved with `sShortDate` held, `sShortDate` moved with `sDate` held, and the same pair for `sTime` and `sShortTime`. If 15–17 follow `sDate`, §16.4 composes them from the profile's `dateSeparator` and this row is struck; if they follow neither, they are a fixed code and §16 pins it directly, with 15–17 leaving §16.3's set. Evidence for what is shipped: the unpublished oracle-probe record FS-01-open-4-10 §§1.1, 6, 6.1 and 6.2, at Excel 16.0.20326.20100 on an uncommissioned rig (FS-13 §2), replayed cell for cell by `RegionalCompositionTests`. Related: **OPEN-25** (32–35 on the same lever) and **OPEN-28** |
| OPEN-28 | **Whether Excel substitutes the machine's date separator into a `/` inside a workbook's *own* `numFmt` code.** §4 and §10.3 read `/` and `:` in a date section as literals, and §16.4 composes only the built-in ids, so a custom code `m/d/yyyy` prints ASCII slashes on every machine here. On Windows the `/` of a *regional* date pattern is a placeholder that `sDate` substitutes at display time, which is why the question arises at all: if Excel applies that substitution to a declared format code too, a workbook authored on the operator's `M-d-yy` box prints `9-11-26` from a custom code as well, where this renderer prints `9/11/26`. §16.3's sweep watched **built-in ids only** and says nothing either way. Documented fallback, implemented: a `/` and a `:` in a declared code are **literals**, substituted by nothing — §4's reading, and the conservative one, because it prints what the file says | On the FS-13 §2 rig: one workbook with two cells carrying the same serial, one on built-in id 14 and one on a declared `numFmt` of `m/d/yyyy`, read back through `Range.Text` under `sDate = "/"` and then under `sDate = "-"`, restoring and verifying as §6's three passes do. If the declared code's cell moves with the lever, §4 gains a rule for `/` and `:` in a date section and this renderer needs the profile's separators on that path; if it does not, strike this row and §4's literal reading is confirmed as a reading rather than a fallback. Related: **OPEN-27** |
| OPEN-29 | ~~`General` in a column too narrow for §11's string~~: shortened as Excel does it (§11, FS-03 §8.1) | Done, 2026-12-29 (RE-1890) |
