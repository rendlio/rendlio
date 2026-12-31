using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The generator behind the FS-02 <c>NUM/*</c> fixture workbooks. Same contract as
/// <c>HostileFileFactory</c>: the committed bytes are what the tests read, and this type exists so
/// they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para><b>Why the writer lives in the harness.</b> This project deliberately references no engine
/// project, which is exactly right for a fixture whose bytes must not follow the code under test —
/// a change to the number-format compiler cannot quietly change its own input. The FS-02 test
/// project compiles this file and <see cref="ZipBuilder"/> in by source, the way
/// <c>tests/Rendlio.Ooxml.Tests</c> already does for <c>HostileFileFactory</c>.</para>
/// <para><b>Deterministic bytes.</b> Entries are written in a fixed order and
/// <see cref="ZipBuilder"/> pins every timestamp to 1980-01-01, so identical inputs give identical
/// files on every machine — which is what lets <c>spec/excel-verdicts.json</c> hash-pin them.</para>
/// </remarks>
internal static partial class NumFixtures
{
    /// <summary>FS-02 §4/§5 — the compile-time diagnostics and their General fallback.</summary>
    internal const string InvalidFormats = "NUM/invalid-formats";

    /// <summary>FS-02 §5 — the compiled-format memo at and past its 10 000-entry capacity.</summary>
    internal const string CacheDeterminism = "NUM/cache-determinism";

    /// <summary>FS-02 §11/§16 — the General algorithm's 11-character budget over numFmtId 0.</summary>
    internal const string General11Char = "NUM/general-11char";

    /// <summary>FS-02 §7 steps 5, 6, 8 and 9 — <c>0 # ?</c> placeholders, carry, and the sign.</summary>
    internal const string Placeholders = "NUM/placeholders";

    /// <summary>FS-02 §7 steps 2 and 7 — trailing-comma scaling and culture grouping.</summary>
    internal const string GroupingScaling = "NUM/grouping-scaling";

    /// <summary>FS-02 §7 step 3 and §4's <c>%</c> row — percent scaling and its literal.</summary>
    internal const string Percent = "NUM/percent";

    /// <summary>FS-02 §10.1–§10.4 — the date/time tokens, both weekday tables, and 12-hour switching.</summary>
    internal const string DateTokens = "NUM/date-tokens";

    /// <summary>FS-02 §6 and §3 — implicit section selection and the empty section.</summary>
    internal const string SectionsBasic = "NUM/sections-basic";

    /// <summary>FS-02 §6 — conditional selection, sign preservation and the no-match hash.</summary>
    internal const string Conditions = "NUM/conditions";

    /// <summary>FS-02 §14 — the named colours and <c>[ColorN]</c> over a workbook palette override.</summary>
    internal const string Colors = "NUM/colors";

    /// <summary>FS-02 §12 — text values, the <c>@</c> placeholder and numeric-through-text.</summary>
    internal const string TextAt = "NUM/text-at";

    /// <summary>FS-02 §13 — <c>TRUE</c>/<c>FALSE</c>, the error literals and the blank cell.</summary>
    internal const string BoolError = "NUM/bool-error";

    /// <summary>FS-02 §10.5 — the elapsed tokens' absorb/modulo/zero-pad math and the 1900 sign.</summary>
    internal const string Elapsed = "NUM/elapsed";

    /// <summary>FS-02 §10.6 — fractional seconds, and the §10.2 step 2 rounding they rest on.</summary>
    internal const string SubSeconds = "NUM/subseconds";

    /// <summary>FS-02 §10.1's 1904 rows and §10.5 rule 4 — the only workbook here with <c>date1904</c>.</summary>
    internal const string Date1904 = "NUM/date1904";

    /// <summary>FS-02 §4's era/calendar rows — the M5 and OUT modifiers, detected and dropped.</summary>
    internal const string CjkEraDetect = "NUM/cjk-era-detect";

    /// <summary>FS-02 §4 and §10.7 — the eras of Japan, two more calendars, and East Asian numerals.</summary>
    internal const string Calendars = "NUM/calendars";

    /// <summary>FS-02 §8 — the engineering snap, the re-round overflow, and the exponent field.</summary>
    internal const string Scientific = "NUM/scientific";

    /// <summary>FS-02 §9 — continued-fraction convergents, fixed denominators, blanking, improper.</summary>
    internal const string Fractions = "NUM/fractions";

    /// <summary>FS-02 §17 — the <c>*</c> fill and <c>_</c> skip segments, and §18 row 50.</summary>
    internal const string FillSkip = "NUM/fill-skip";

    /// <summary>FS-02 §17 rule 1 — which value kinds the column-too-narrow rule may hash.</summary>
    internal const string HashFill = "NUM/hash-fill";

    /// <summary>FS-02 §16 — every implicit built-in id, rendered through the code §16 gives it.</summary>
    internal const string Builtins = "NUM/builtins";

    /// <summary>FS-02 §15 — the <c>[$cur-LCID]</c> modifier's four rules and its currency literal.</summary>
    internal const string LocaleLcid = "NUM/locale-lcid";

    /// <summary>
    /// FS-02 §10.4 — the four designator spellings, each at an AM and a PM hour.
    /// </summary>
    internal const string AmpmCase = "NUM/ampm-case";

    /// <summary>The <c>input.xlsx</c> of a fixture directory.</summary>
    internal const string InputFileName = "input.xlsx";

    /// <summary>The first <c>numFmtId</c> a workbook may define for itself.</summary>
    /// <remarks>
    /// Ids 0–163 are the built-in space (FS-02 §16 pins 0–58; the rest are reserved), so a custom
    /// <c>numFmt</c> starts here — the convention every Excel-written styles part follows.
    /// </remarks>
    internal const int FirstCustomNumberFormatId = 164;

    /// <summary>
    /// The built-in id FS-02 §16 pins to <c>General</c>. Ids 0–49 are implicit, so a workbook uses
    /// this one without declaring a <c>numFmt</c> for it — which is why
    /// <see cref="General11Char"/>'s styles part carries no <c>numFmts</c> element at all.
    /// </summary>
    internal const int GeneralNumberFormatId = 0;

    /// <summary>How many distinct format codes <see cref="CacheDeterminism"/> carries.</summary>
    /// <remarks>
    /// One past FS-02 §5's capacity, so the fixture forces eviction rather than merely filling the
    /// memo — the boundary is the whole point.
    /// </remarks>
    internal const int CacheDeterminismCodeCount = 10_001;

    /// <summary>
    /// How many palette entries <see cref="ColorsPaletteOverride"/> declares, from index 0 on. A
    /// <c>[ColorN]</c> names the indices 8–63 (FS-02 §14), so the last eight keep their defaults.
    /// </summary>
    /// <remarks>
    /// Spelled here rather than referenced from <c>IndexedPalette.LegacyHandoffSize</c> or
    /// <c>NumberFormatLimits.LegacyPaletteSize</c> because this project deliberately references no
    /// engine project: a fixture whose bytes followed a production constant could not falsify it.
    /// </remarks>
    internal const int LegacyPaletteEntryCount = 56;

    /// <summary>
    /// The <c>col/@width</c> <see cref="HashFill"/> declares for column A — narrow enough that
    /// every rendering in it overflows, which is the geometry FS-02 §17 rules 2–4 need.
    /// </summary>
    /// <remarks>
    /// The unit is ECMA-376's: multiples of the normal font's maximum digit width, the number Excel
    /// shows in its own column-width box. Three of them hold nothing this fixture renders —
    /// <c>1234.57</c> is seven characters, <c>1/1/2023</c> eight, <c>#DIV/0!</c> seven — so the
    /// numeric and date cells are the too-narrow case and the text cells are the clip-or-spill one,
    /// side by side under one width. The engine tier asserts none of that (the engine returns an
    /// unhashed rendering and a flag); it is what the FS-03/FS-06 tier will read.
    /// </remarks>
    internal const double HashFillColumnWidth = 3;

    /// <summary>
    /// The <c>col/@width</c> <see cref="FillSkip"/> declares for column A — wide, for the opposite
    /// reason.
    /// </summary>
    /// <remarks>
    /// §17 resolves a fill to <c>floor((A − W) / advance(ch))</c>, so a column that only just holds
    /// the fixed segments resolves every fill in this fixture to nothing, and a narrower one sends
    /// the cell to rule 4's hash — which is <see cref="HashFill"/>'s subject. Twenty leaves room for
    /// the widest code here (<c>_($* #,##0.00_)</c>, eleven characters of fixed segments) and a
    /// visible run of fill beside it.
    /// </remarks>
    internal const double FillSkipColumnWidth = 20;

    /// <summary>The <c>col/@width</c> <see cref="Calendars"/> declares: room for a number in words.</summary>
    internal const double CalendarsColumnWidth = 48;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string RelationshipsPrefix =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>
    /// The value every cell of <see cref="InvalidFormats"/> and <see cref="CacheDeterminism"/>
    /// carries. Those two fixtures are about the code, so one value across every cell makes a
    /// difference between two cells attributable to the code and nothing else.
    /// </summary>
    private const double GrammarProbeValue = 1234.5;

    /// <summary>
    /// The serial every date-bearing cell of <see cref="CjkEraDetect"/> carries: 2023-01-01, a whole
    /// day with no time fraction, so nothing there rests on §10.2's rounding.
    /// <see cref="DateTokenCells"/> uses the same one.
    /// </summary>
    private const double EraProbeSerial = 44927;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for every id whose §16 code is a plain Number section — the
    /// pinned 0–4, and every id taking §16's <c>General</c> fallback. The same value the two grammar
    /// fixtures use, for the same reason: the fixture is about the id, so one value across its
    /// number cells makes a difference between two of them attributable to the id and nothing else.
    /// </summary>
    private const double BuiltinNumberProbe = 1234.5;

    /// <summary>
    /// The negative half of <see cref="BuiltinNumberProbe"/>, carried by a second cell for each of
    /// §16's eight two-section ids (5–8, 37–40). §3's 2-section rule renders it through section 2
    /// on <c>|v|</c> with no automatic minus, which is the only way those codes' parenthesised shape
    /// — and the <c>[Red]</c> four of them carry — is reached at all.
    /// </summary>
    private const double BuiltinNegativeProbe = -1234.5;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for ids 9 and 10. A fraction rather than
    /// <see cref="BuiltinNumberProbe"/> so §7 step 3's ×100 lands inside two digits, and one whose
    /// hundredths differ from its rounded units (45.67 → <c>46%</c>), so <c>0%</c> and <c>0.00%</c>
    /// cannot agree by accident.
    /// </summary>
    private const double BuiltinPercentProbe = 0.4567;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for ids 11 and 48 — <c>NUM/scientific</c>'s own value, so the
    /// engineering snap §8 step 3 makes at <c>i = 3</c> is read here against the same number the
    /// fixture that owns §8 reads it against.
    /// </summary>
    private const double BuiltinScientificProbe = 12200000;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for ids 12 and 13 — <c>NUM/fractions</c>' π, whose two digit
    /// budgets give two different convergents (<c>3 1/7</c> and <c>3 14/99</c>). A value that gave
    /// both ids the same fraction would not tell <c>?/?</c> from <c>??/??</c>.
    /// </summary>
    private const double BuiltinFractionProbe = 3.14159;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for every id whose §16 code is a Date section: the pinned
    /// 14–22, 45 and 46, and the reserved date ids 27–36 and 50–58 taking §16's <c>m/d/yyyy</c>
    /// fallback. 2023-01-01 08:42:27 — <see cref="EraProbeSerial"/>'s day carrying
    /// <c>NUM/elapsed</c>'s time of day, so every field §16's date codes can name (year, month, day,
    /// hour, minute, second, and the 12-hour switch) is a different number.
    /// </summary>
    private const double BuiltinDateProbe = 44927.3628125;

    /// <summary>
    /// <see cref="Builtins"/>'s probe for id 47 alone: 2023-01-01 08:42:48.6, the same day with a
    /// non-zero tenth of a second. <c>mm:ss.0</c> is the one §16 code with a subsecond field, and on
    /// <see cref="BuiltinDateProbe"/> its digit would be <c>0</c> — which cannot tell a rendered
    /// remainder from a hard-coded zero.
    /// </summary>
    private const double BuiltinSubSecondProbe = 44927.3630625;

    /// <summary>
    /// The value on <see cref="Builtins"/>' second cell for id 30 — 2023-03-15, a different date
    /// from <see cref="BuiltinDateProbe"/> so the two cells cannot be told apart only by their id.
    /// Two cells on one reserved id is what makes §16's "emit W2103 once per id" falsifiable.
    /// </summary>
    private const double BuiltinRepeatedReservedProbe = 45000;

    /// <summary>The text <see cref="Builtins"/>' id-49 cell carries — §16's only text code, <c>@</c>.</summary>
    private const string BuiltinTextProbe = "abc";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
    [
        InvalidFormats,
        CacheDeterminism,
        General11Char,
        Placeholders,
        GroupingScaling,
        Percent,
        DateTokens,
        SectionsBasic,
        Conditions,
        Colors,
        TextAt,
        BoolError,
        Elapsed,
        SubSeconds,
        Date1904,
        CjkEraDetect,
        Calendars,
        Scientific,
        Fractions,
        FillSkip,
        HashFill,
        Builtins,
        LocaleLcid,
        AmpmCase,
    ];

    /// <summary>
    /// The fixtures whose <c>expected-strings.json</c> asserts <em>every</em> cell of the workbook.
    /// <see cref="CacheDeterminism"/> is deliberately not one of them: ten thousand codes, a handful
    /// spot-checked by <c>ExpectedStringsFixtureTests</c> and all of them swept by
    /// <c>CacheDeterminismFixtureTests</c>. <see cref="General11Char"/> is asserted cell for
    /// cell too, but over its values rather than its codes, so its double entry is its own
    /// <c>[Fact]</c> rather than this list.
    /// </summary>
    internal static IReadOnlyList<string> FullyAsserted =>
    [
        InvalidFormats,
        Placeholders,
        GroupingScaling,
        Percent,
        DateTokens,
        SectionsBasic,
        Conditions,
        Colors,
        TextAt,
        BoolError,
        Elapsed,
        SubSeconds,
        Date1904,
        CjkEraDetect,
        Calendars,
        Scientific,
        Fractions,
        FillSkip,
        HashFill,
        Builtins,
        LocaleLcid,
        AmpmCase,
    ];

    /// <summary>
    /// The fixtures whose workbook declares <c>workbookPr/@date1904</c> (FS-01 §4.4). Exactly one
    /// does: FS-02 §10.1's two systems are a property of the workbook, so the only way a fixture can
    /// assert the 1904 half is to be a 1904 workbook.
    /// </summary>
    internal static IReadOnlyList<string> Date1904Workbooks => [Date1904];

    /// <summary>
    /// <see cref="General11Char"/>'s values, one per cell from <c>A1</c> down. Every cell carries
    /// the same format — numFmtId 0, which FS-02 §16 pins to <c>General</c> — so a difference
    /// between two cells is attributable to the value and nothing else, the mirror image of
    /// <see cref="InvalidFormatCodes"/>.
    /// </summary>
    /// <remarks>
    /// The order is the fixture's contract: <c>expected-strings.json</c> binds a case to a cell and
    /// <c>ExpectedStringsFixtureTests</c> cross-checks the two lists, so neither can drift. The
    /// first six are FS-02 §18 rows 1–6 in order; the rest are §11's own example and one value per
    /// branch boundary the numbered algorithm has (see the fixture README's table).
    /// </remarks>
    internal static IReadOnlyList<double> General11CharValues { get; } =
    [
        0,
        1234.567,
        1234567890123,
        123456789.123456,
        0.000123456789,
        0.000012345,
        0.00001,
        1,
        99999999999,
        100000000000,
        0.0001,
        0.00009999,
        0.5,
        1.0000000001,
        12345678901.6,
        -123456789.123456,
        -1234567890123,
    ];

    /// <summary>
    /// <see cref="InvalidFormats"/>'s format codes, one per cell from <c>A1</c> down. The order is
    /// the fixture's contract: <c>expected-strings.json</c> binds a case to a cell, and
    /// <c>ExpectedStringsFixtureTests</c> cross-checks the two lists against each other so neither
    /// can drift.
    /// </summary>
    /// <remarks>
    /// Twelve codes: the six grammar violations §5 step 6 rejects, the three decisions §4 records
    /// and renders through (a clamped subsecond, an ignored second fill, dropped era tokens), and
    /// the three boundaries §4's unrecognised-modifier note draws — letters-only bracket content is
    /// dropped and reported, while a non-letters-only bracket and a <c>[ColorN]</c> with an
    /// out-of-range operand stay malformed codes.
    /// </remarks>
    internal static IReadOnlyList<string> InvalidFormatCodes { get; } =
    [
        "0;0;0;0;0",
        "0\"abc",
        new string('0', 300),
        "[>1]0;0;[<0]0",
        "0@",
        "s.0000",
        "*x0*y",
        "ggge\"年\"",
        "B2mm/dd/yyyy",
        "[ENG]0",
        "[123]0",
        "[Color99]0",
    ];

    /// <summary>
    /// <see cref="CacheDeterminism"/>'s format codes: <c>"c0"</c> … <c>"c10000"</c>, each a quoted
    /// literal and therefore a literal-only section (FS-02 §5 step 3), so the fixture asserts a
    /// rendered string rather than only a compiled shape.
    /// </summary>
    internal static IReadOnlyList<string> CacheDeterminismCodes { get; } =
    [
        .. Enumerable.Range(0, CacheDeterminismCodeCount)
            .Select(static index => "\"c" + index.ToString(CultureInfo.InvariantCulture) + "\""),
    ];

    /// <summary>
    /// <see cref="Placeholders"/>'s cells: FS-02 §18 rows 7, 8, 9, 24 and 47, then the cases §7's
    /// own steps state and no §18 row reaches — the <c>.5</c> shape of step 6, step 5's carry, the
    /// surplus run and its right-to-left assignment, the <c>?</c> pads, a forced-zero pad under a
    /// minus, the minus beside a <c>?</c>, a section without an integer placeholder, and a value
    /// that rounds to zero.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> PlaceholderCells { get; } =
    [
        NumFixtureCell.OfNumber("0", 2.5),
        NumFixtureCell.OfNumber("0", -2.5),
        NumFixtureCell.OfNumber("#,##0.00", 1234.567),
        NumFixtureCell.OfNumber("00000000", 12345),
        NumFixtureCell.OfNumber("\"x\"0.0", -5),
        NumFixtureCell.OfNumber("#.##", 0.5),
        NumFixtureCell.OfNumber("0.0", 9.96),
        NumFixtureCell.OfNumber("??.??", 1.5),
        NumFixtureCell.OfNumber("0\"|\"0", 12345),
        NumFixtureCell.OfNumber("000.00", -5),
        NumFixtureCell.OfNumber("??0.0", -5),
        NumFixtureCell.OfNumber(".00", 1234.5),
        NumFixtureCell.OfNumber("0.0", -0.04),
    ];

    /// <summary>
    /// <see cref="GroupingScaling"/>'s cells: FS-02 §18 rows 15 and 16, the <c>#,##0,,</c> spelling
    /// §4 calls out as grouping <em>and</em> ÷10⁶, the group-over-surplus run, and the two shapes
    /// that pin what step 7 counts as an emitted integer digit.
    /// </summary>
    /// <remarks>
    /// <c>#,##0</c> over <c>12345678</c> is asserted twice — once under en-US and once under hi-IN —
    /// from this one cell, so the only thing that differs between the two expectations is the
    /// culture's <c>GroupSizes</c>.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> GroupingScalingCells { get; } =
    [
        NumFixtureCell.OfNumber("#,##0,", 1234567),
        NumFixtureCell.OfNumber("0.0,,", 12345678),
        NumFixtureCell.OfNumber("#,##0,,", 1234567890123),
        NumFixtureCell.OfNumber("#,##0", 12345678),
        NumFixtureCell.OfNumber("#,##0", 5),
        NumFixtureCell.OfNumber("0,000", 5),
    ];

    /// <summary>
    /// <see cref="Percent"/>'s cells: FS-02 §18 rows 13 and 14, <c>%%</c>'s ×10⁴, a quoted <c>%</c>
    /// over row 14's own value so the no-scaling half is a contrast rather than a claim, and a
    /// <c>%</c> left of the digits so its literal position and its scaling are told apart.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> PercentCells { get; } =
    [
        NumFixtureCell.OfNumber("0%", 0.5),
        NumFixtureCell.OfNumber("0.0%", 0.123),
        NumFixtureCell.OfNumber("0%%", 0.005),
        NumFixtureCell.OfNumber("0.0\"%\"", 0.123),
        NumFixtureCell.OfNumber("%0.0", 0.123),
    ];

    /// <summary>
    /// <see cref="TextAt"/>'s cells, one per row from <c>A1</c> down: FS-02 §18 rows 40 and 41
    /// first, then one cell per clause of §12 that a fixture can observe.
    /// </summary>
    /// <remarks>
    /// §12 makes both halves of a case load-bearing — a text section applies to a text value and to
    /// a number under a text-only code — so unlike the three fixtures above this one varies the
    /// value AND the code. The order is the fixture's contract: <c>expected-strings.json</c> binds a
    /// case to a cell and <c>ExpectedStringsFixtureTests</c> cross-checks the two lists.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> TextAtCells { get; } =
    [
        // §18 row 40: selection reaches the fourth section, whose literals surround the text.
        NumFixtureCell.OfText("0.00;;;\"--\"@\"--\"", "abc"),

        // §18 row 41: a number through a text-only code takes §12 rule 4's General substitution.
        NumFixtureCell.OfNumber("\"Qty: \"@", 5),

        // §12 rule 2: each `@` emits the text in full, so two emit it twice.
        NumFixtureCell.OfText("@\"-\"@", "ab"),

        // §12 rule 2's own example: a text section with no `@` shows only its literals.
        NumFixtureCell.OfText(";;;\"hidden\"", "abc"),

        // §12 rule 1: no text section at all, so the text renders verbatim.
        NumFixtureCell.OfText("0.00", "abc"),

        // §14 through a text section: the selected section's colour is the cell's.
        NumFixtureCell.OfText("[Red]\"(\"@\")\"", "abc"),

        // §12 rule 2: fills and skips emit normally, and layout resolves them by width (§17).
        NumFixtureCell.OfText("@*-", "x"),
        NumFixtureCell.OfText("_(@", "x"),

        // §12 rule 4 is §11 verbatim: one value per General branch it can reach.
        NumFixtureCell.OfNumber("@", 1234.567),
        NumFixtureCell.OfNumber("@", 1234567890123),
    ];

    /// <summary>
    /// <see cref="BoolError"/>'s cells, one per row from <c>A1</c> down: FS-02 §18 rows 45 and 46
    /// first, then the remaining thirteen canonical literals, an <c>Unknown</c> error and a blank.
    /// </summary>
    /// <remarks>
    /// §13 ignores the format code entirely for all three kinds, so some cells carry a code that
    /// would render something else if it were consulted — a colour modifier, a text section, a
    /// literal-only section. That is the fixture's second subject: an expectation that holds under
    /// <c>0.00</c> alone could not tell "the format is ignored" from "the format happened not to
    /// matter".
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> BoolErrorCells { get; } =
    [
        // §18 rows 45 and 46, in order.
        NumFixtureCell.OfBoolean("0.00", value: true),
        NumFixtureCell.OfError("0.00", "#DIV/0!"),

        NumFixtureCell.OfBoolean("0.00", value: false),

        // The format ignored "entirely" (§13) reaches the colour modifier too.
        NumFixtureCell.OfBoolean("[Red]\"x\"@", value: true),
        NumFixtureCell.OfBoolean("General", value: false),

        // FS-01 §4.3's remaining thirteen canonical literals, in that table's order.
        NumFixtureCell.OfError("0.00", "#NULL!"),
        NumFixtureCell.OfError("0.00", "#VALUE!"),
        NumFixtureCell.OfError("0.00", "#REF!"),
        NumFixtureCell.OfError("0.00", "#NAME?"),
        NumFixtureCell.OfError("0.00", "#NUM!"),
        NumFixtureCell.OfError("0.00", "#N/A"),
        NumFixtureCell.OfError("0.00", "#GETTING_DATA"),
        NumFixtureCell.OfError("0.00", "#SPILL!"),
        NumFixtureCell.OfError("0.00", "#CALC!"),
        NumFixtureCell.OfError("0.00", "#FIELD!"),
        NumFixtureCell.OfError("0.00", "#CONNECT!"),
        NumFixtureCell.OfError("0.00", "#BLOCKED!"),
        NumFixtureCell.OfError("0.00", "#PYTHON!"),

        // A literal outside the fourteen: FS-01 §4.3 preserves the source text (W1018) and §13
        // renders that, under an ordinary code and under one that would have rendered otherwise.
        NumFixtureCell.OfError("0.00", "#WHAT!"),
        NumFixtureCell.OfError("[Blue]@", "#WHAT!"),

        // §2 and §13: a cell with no `<v>` has empty output whatever its code says.
        NumFixtureCell.OfBlank("0.00"),
        NumFixtureCell.OfBlank("[Red]\"n/a\""),
    ];

    /// <summary>
    /// <see cref="DateTokens"/>'s cells, one per <c>expected-strings.json</c> case and in the same
    /// order: FS-02 §18's seven date rows, §10.3's month-versus-minute matrix, §10.1's two
    /// fictitious dates and the weekday table around them, the negative-serial hash fill, and
    /// §10.4's four designator spellings — <c>AM/PM</c>, <c>A/P</c> and <c>a/p</c> each at an AM
    /// and a PM hour, the lowercase <c>am/pm</c> at a PM hour only (its AM cell is
    /// <see cref="AmpmCase"/>'s, which carries all four spellings at both hours).
    /// </summary>
    /// <remarks>
    /// <para>The serials carrying a time are chosen so the day fraction is an exact short decimal:
    /// <c>44927.3628125</c> is 2023-01-01 08:42:27 and <c>44927.75</c> is 18:00:00, both whole
    /// seconds, so nothing here rests on a value that only nearly lands on the second it claims —
    /// and so are the quarter-day designator values, <c>44927.25</c>, <c>44927.5</c> and
    /// <c>0.5</c>. <c>45000.5209</c> is FS-02 §18 row 35's value and is deliberately NOT one of
    /// those: it is cut to the displayed minute.</para>
    /// <para>Duplicate codes are intentional (<c>m/d/yyyy</c> appears four times over four
    /// serials): the styles part folds them into one <c>numFmt</c> and points every cell's
    /// <c>xf</c> at it, which is also what a real workbook does.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> DateTokenCells { get; } =
    [
        // §18's seven date rows.
        NumFixtureCell.OfNumber("yyyy-mm-dd", 44927),
        NumFixtureCell.OfNumber("m/d/yy h:mm AM/PM", 44927.75),
        NumFixtureCell.OfNumber("mmmmm", 45000),
        NumFixtureCell.OfNumber("m/d/yyyy", 60),
        NumFixtureCell.OfNumber("m/d/yyyy", 0),
        NumFixtureCell.OfNumber("hh:mm:ss", 0.5),
        NumFixtureCell.OfNumber("h:mm", 45000.5209),

        // §10.3's matrix, one serial through all four spellings, plus §10.2's rounding.
        NumFixtureCell.OfNumber("h:mm", 44927.3628125),
        NumFixtureCell.OfNumber("mm:ss", 44927.3628125),
        NumFixtureCell.OfNumber("m/d/yyyy h:mm", 44927.3628125),
        NumFixtureCell.OfNumber("yyyy-mm-dd", 44927.3628125),
        NumFixtureCell.OfNumber("h", 44927.3628125),
        NumFixtureCell.OfNumber("hhh:sss", 44927.3628125),
        NumFixtureCell.OfNumber("ddddd mmmmmm", 44927),

        // §10.1 rule 5's weekday table across the two fictitious dates and their neighbours.
        NumFixtureCell.OfNumber("ddd", 0),
        NumFixtureCell.OfNumber("dddd", 0),
        NumFixtureCell.OfNumber("ddd d mmm yyyy", 59),
        NumFixtureCell.OfNumber("dddd d mmmm yyyy", 60),
        NumFixtureCell.OfNumber("ddd d mmm yyyy", 61),
        NumFixtureCell.OfNumber("dddd, mmmm d, yyyy", 44927),

        // §10.1 rule 1, and the two values that decide whether the ladder reads the rounded serial.
        NumFixtureCell.OfNumber("m/d/yyyy", -1),
        NumFixtureCell.OfNumber("hh:mm", -0.4),
        NumFixtureCell.OfNumber("m/d/yyyy", -0.4),

        // §10.4's switch and its four designator spellings.
        NumFixtureCell.OfNumber("h:mm AM/PM", 44927),
        NumFixtureCell.OfNumber("h:mm AM/PM", 44927.5),
        NumFixtureCell.OfNumber("hh:mm A/P", 44927.25),
        NumFixtureCell.OfNumber("hh:mm A/P", 44927.75),
        NumFixtureCell.OfNumber("hh:mm a/p", 44927.25),
        NumFixtureCell.OfNumber("hh:mm a/p", 44927.75),
        NumFixtureCell.OfNumber("h:mm am/pm", 44927.75),
        NumFixtureCell.OfNumber("h", 44927.75),
    ];

    /// <summary>
    /// <see cref="SectionsBasic"/>'s cells: FS-02 §18 rows 10, 11 and 12, then one cell per clause
    /// of §6 and §3 that no §18 row reaches — the automatic minus a single section carries,
    /// the two-section absolute value that has to supply its own sign, the three-way split of a
    /// three-section code, an empty section hiding a negative, and §3's removal of the text section
    /// from the positional list.
    /// </summary>
    /// <remarks>
    /// Several codes appear over more than one value, and that is the point: a routing rule is only
    /// falsifiable if the same code is seen taking two different branches.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> SectionsBasicCells { get; } =
    [
        NumFixtureCell.OfNumber("#,##0.0;[Red](#,##0.0)", -1234.5),
        NumFixtureCell.OfNumber("#,##0.0", -1234.5),
        NumFixtureCell.OfNumber("0.0;-0.0;\"zero\"", 0),
        NumFixtureCell.OfNumber("0;;", 0),
        NumFixtureCell.OfNumber("0;;", -5),
        NumFixtureCell.OfNumber("0.0;0.0", -5),
        NumFixtureCell.OfNumber("0.0;-0.0", -5),
        NumFixtureCell.OfNumber("0.0;-0.0", 5),
        NumFixtureCell.OfNumber("\"pos\";\"neg\";\"zero\"", 5),
        NumFixtureCell.OfNumber("\"pos\";\"neg\";\"zero\"", -5),
        NumFixtureCell.OfNumber("\"pos\";\"neg\";\"zero\"", 0),
        NumFixtureCell.OfNumber("[Red]0.0;@", -5),
        NumFixtureCell.OfNumber("0.0;-0.0;\"zero\";@", 0),
    ];

    /// <summary>
    /// <see cref="Conditions"/>'s cells: FS-02 §18 rows 37, 38 and 39, then one cell per sub-step of
    /// §6 and per clause of step 3 — the matching first section, sign preservation in both
    /// matching arms, the unconditional fallback reached past a conditional second section, the
    /// no-match hash under colour modifiers, the two equality operators, the raw-value rule probed
    /// in both scaling directions, and the one shape §6's own two readings disagree about
    /// (<b>OPEN-21</b>).
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> ConditionCells { get; } =
    [
        NumFixtureCell.OfNumber("[>=100]\"big\";0", -3),
        NumFixtureCell.OfNumber("[<5]\"low\";[<10]\"mid\"", 7),
        NumFixtureCell.OfNumber("[<5]\"low\";[<10]\"mid\"", 12),
        NumFixtureCell.OfNumber("[<5]\"low\";[<10]\"mid\"", 3),
        NumFixtureCell.OfNumber("[<0]0.0;0.0", -5),
        NumFixtureCell.OfNumber("[>100]\"big\";[<0]0.0", -5),
        NumFixtureCell.OfNumber("[>=100]\"big\";[<0]\"neg\";\"other\"", 5),
        NumFixtureCell.OfNumber("[Red][<5]0;[Blue][<10]0", 12),
        NumFixtureCell.OfNumber("[=0]\"zero\";0.0", 0),
        NumFixtureCell.OfNumber("[<>0]0.0;\"zero\"", 0),
        NumFixtureCell.OfNumber("[>=1000]0.0,;\"small\"", 1500),
        NumFixtureCell.OfNumber("[<1]0%;\"big\"", 0.5),
        NumFixtureCell.OfNumber("0.0;[>100]\"big\"", -5),
    ];

    /// <summary>
    /// <see cref="Colors"/>'s cells: FS-02 §18 row 42, the <c>[ColorN]</c> indexing at
    /// <c>N = 1</c>, 3 and 56, and the case-insensitivity §14 states for both spellings.
    /// </summary>
    /// <remarks>
    /// Every code here is one Excel accepts, deliberately: the two negative boundaries §14 draws —
    /// <c>[ColorN]</c> outside 1–56, and a colour name that is not one of the eight English ones —
    /// are codes desktop Excel refuses to load (measured,
    /// the unpublished oracle-probe record FS-02-num-fixture-load §4), and this workbook has to
    /// stay loadable because its <c>indexedColors</c> override is what the later end-to-end tier
    /// reads. Those two live in <see cref="InvalidFormats"/> and in the compiler's own tests; the
    /// fixture README says so.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> ColorCells { get; } =
    [
        NumFixtureCell.OfNumber("[Blue]0\" units\"", 255),
        NumFixtureCell.OfNumber("[Color3]0", 7),
        NumFixtureCell.OfNumber("[color3]0", 7),
        NumFixtureCell.OfNumber("[rED]0", 7),
        NumFixtureCell.OfNumber("[Color1]0", 7),
        NumFixtureCell.OfNumber("[Color56]0", 7),
    ];

    /// <summary>
    /// <see cref="CjkEraDetect"/>'s cells: FS-02 §4's three modifier rows, one cell per spelling the
    /// table names — <c>g</c>, <c>gg</c>, <c>ggg</c>, <c>e</c>, <c>ee</c>, <c>[DBNum1]</c>–
    /// <c>[DBNum4]</c>, <c>B1</c>, <c>B2</c> and two letters-only bracketed modifiers — each beside
    /// enough of a section for "the token is dropped and the rest renders" to be a rendered string
    /// rather than a claim about a compiled shape, plus the two boundaries §4's note draws.
    /// </summary>
    /// <remarks>
    /// <para><b>No <c>[$-411]</c>, deliberately.</b> §4's era row and §15's locale modifier are two
    /// different token families and two different features; a Japanese LCID beside an era token
    /// would make every case here depend on §15's culture resolution as well. These codes render
    /// under the engine culture, and the <c>"年"</c>/<c>"月"</c>/<c>"日"</c> literals are quoted
    /// literals like any other.</para>
    /// <para><b>The date-bearing codes share one serial</b> (<see cref="EraProbeSerial"/>) and the
    /// number-bearing ones share <see cref="GrammarProbeValue"/>, so a difference between two cells
    /// of the same kind is attributable to the code and nothing else.</para>
    /// <para><b>Excel refuses this workbook, and exactly two of the era/calendar codes are why</b> —
    /// the two that put an era token and a <c>B1</c>/<c>B2</c> in one code
    /// (the unpublished oracle-probe record FS-02-era-fixture-load §3). Every other era,
    /// <c>[DBNumN]</c> and Buddhist-calendar spelling above opens on its own. The four §4-boundary
    /// codes at the end are Excel-refused too, measured across both records: <c>[ENG]0</c>,
    /// <c>[123]0</c> and <c>[Color99]0</c> in <c>FS-02-num-fixture-load.md</c> §4, and
    /// <c>[XYZ]0</c> — which is this fixture's own spelling — in the era record's §3. The fixture
    /// README says what the refusal costs and what it does not.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> CjkEraDetectCells { get; } =
    [
        // §4's era row, one cell per spelling the table names, over a date section that survives it.
        NumFixtureCell.OfNumber("ggge\"年\"m\"月\"d\"日\"", EraProbeSerial),
        NumFixtureCell.OfNumber("gge\"年\"m\"月\"d\"日\"", EraProbeSerial),
        NumFixtureCell.OfNumber("ge\"年\"m\"月\"d\"日\"", EraProbeSerial),
        NumFixtureCell.OfNumber("gggee\"年\"m\"月\"d\"日\"", EraProbeSerial),

        // The section that is nothing but the era token and a literal, and the one that is nothing
        // but the era token: §4's "detected, dropped" taken to both of its ends.
        NumFixtureCell.OfNumber("ee\"年\"", EraProbeSerial),
        NumFixtureCell.OfNumber("gggg\"年\"", EraProbeSerial),
        NumFixtureCell.OfNumber("ggg", EraProbeSerial),

        // §4's [DBNumN] half, over the section kinds a numeral shaper can precede.
        NumFixtureCell.OfNumber("[DBNum1]0", GrammarProbeValue),
        NumFixtureCell.OfNumber("[DBNum2]#,##0.0", GrammarProbeValue),
        NumFixtureCell.OfNumber("[DBNum3]0.00", GrammarProbeValue),
        NumFixtureCell.OfNumber("[DBNum4]m/d/yyyy", EraProbeSerial),

        // §4's B1/B2 row.
        NumFixtureCell.OfNumber("B2mm/dd/yyyy", EraProbeSerial),
        NumFixtureCell.OfNumber("B1yyyy-mm-dd", EraProbeSerial),

        // Two ids from one code, and a repetition, so the report's (id, status) aggregation is
        // exercised at a count above one from a single cell.
        NumFixtureCell.OfNumber("ggge\"年\"B2m\"月\"d\"日\"", EraProbeSerial),
        NumFixtureCell.OfNumber("[DBNum1]B1[DBNum2]0", GrammarProbeValue),

        // §14's colour modifier survives the drop: the two families are independent.
        NumFixtureCell.OfNumber("[Red]ggge\"年\"m\"月\"d\"日\"", EraProbeSerial),

        // §4's unrecognised-bracketed-modifier row and the two boundaries its note draws, which
        // FS-02's Fixtures table asks this fixture for: two letters-only spellings take the era
        // rows' treatment, while a non-letters-only bracket and a recognised form with a bad
        // operand stay malformed codes. All four are also in InvalidFormats, deliberately — the
        // note's point is where the line falls, and a line has to be seen from both sides.
        NumFixtureCell.OfNumber("[ENG]0", GrammarProbeValue),
        NumFixtureCell.OfNumber("[XYZ]0", GrammarProbeValue),
        NumFixtureCell.OfNumber("[123]0", GrammarProbeValue),
        NumFixtureCell.OfNumber("[Color99]0", GrammarProbeValue),

        // The eras are Japan's: the same tokens in the Japanese locale print them, where the cells above
        // print the year. And the Buddhist year beside B2.
        NumFixtureCell.OfNumber("[$-411]ggge\"年\"m\"月\"d\"日\"", EraProbeSerial),
        NumFixtureCell.OfNumber("[$-411]gee\"年\"", EraProbeSerial),
        NumFixtureCell.OfNumber("[$-411][Red]gg", EraProbeSerial),
        NumFixtureCell.OfNumber("d/m/bbbb", EraProbeSerial),
        NumFixtureCell.OfNumber("[DBNum1][$-804]0", 1234.5),
    ];

    /// <summary>
    /// <see cref="Calendars"/>' cells, one per row from <c>A1</c> down: what a locale's own years, months and
    /// numerals look like. Excel opens this one, and <c>expected-strings.json</c> holds what it prints.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> CalendarCells { get; } =
    [
        // The eras of Japan: the year each begins with is 1, and an x-gannen tag writes it 元.
        NumFixtureCell.OfNumber("[$-411]ggge\"年\"m\"月\"d\"日\"", 43585),
        NumFixtureCell.OfNumber("[$-411]ggge\"年\"m\"月\"d\"日\"", 43586),
        NumFixtureCell.OfNumber("[$-ja-JP-x-gannen]ggge\"年\"m\"月\"d\"日\"", 43586),
        NumFixtureCell.OfNumber("[$-411]ge.m.d", 9856),
        NumFixtureCell.OfNumber("[$-411]gge.mm.dd aaa", 45291),
        NumFixtureCell.OfNumber("[$-30411]yy/mm/dd", 45291),

        // The Muslim calendar by its rule and as Saudi Arabia keeps it, with its own names.
        NumFixtureCell.OfNumber("B2d mmmm yyyy", 45061),
        NumFixtureCell.OfNumber("[$-60409]d mmmm yyyy", 45061),
        NumFixtureCell.OfNumber("[$-1170401]B2d mmmm yyyy;@", 45291),
        NumFixtureCell.OfNumber("[$-60409]d mmmm yyyy", 60),

        // The Thai calendar, 543 years ahead.
        NumFixtureCell.OfNumber("[$-41E]d mmmm bbbb", 45061),
        NumFixtureCell.OfNumber("[$-D07041E]d mmmm yyyy;@", 45061),
        NumFixtureCell.OfNumber("d/m/bbbb", 45061),

        // Chinese, Japanese and Korean numerals: digit by digit, or the number written out.
        NumFixtureCell.OfNumber("[DBNum1][$-804]yyyy\"年\"m\"月\"d\"日\"", 45290),
        NumFixtureCell.OfNumber("[DBNum1][$-804]General", 100100.5),
        NumFixtureCell.OfNumber("[DBNum2]\"In words: \"[$-804]General\"元整\"", 1234567),
        NumFixtureCell.OfNumber("[DBNum3][$-804]General", 1234),
        NumFixtureCell.OfNumber("[DBNum2][$-804]0.00", 1234.5),
        NumFixtureCell.OfNumber("[DBNum1][$-404]General", 100001000),
        NumFixtureCell.OfNumber("[DBNum1][$-411]General", 11110),
        NumFixtureCell.OfNumber("[DBNum2][$-411]General", 1234),
        NumFixtureCell.OfNumber("[DBNum1][$-411]h\"時\"mm\"分\"", 0.8506944444444444),
        NumFixtureCell.OfNumber("[DBNum1][$-412]General", 1234),
        NumFixtureCell.OfNumber("[DBNum4][$-804]General", 1234),
        NumFixtureCell.OfNumber("[$-1E000804]General", -15),

        // One locale for a whole code: the first section has it.
        NumFixtureCell.OfNumber("[>44000][$-407]d mmmm;d mmmm", 43586),
        NumFixtureCell.OfNumber("[>44000]0;[$-411]ggge", 43586),
        NumFixtureCell.OfNumber("[>44000][$-7041E]0;[$-409]d mmm yyyy", 43586),
    ];

    /// <summary>
    /// <see cref="FillSkip"/>'s cells, one per row from <c>A1</c> down: FS-02 §18 row 50 first, then
    /// the shapes §17's two paragraphs need a workbook to show — the negative arm row 50's skip
    /// exists to line up with, the accounting code that puts a fill and two skips in one section,
    /// the second <c>*</c> §4 drops (W2108), and a date section carrying both.
    /// </summary>
    /// <remarks>
    /// <para>Every cell is a number, so this fixture takes the one-<c>xf</c>-per-cell writer the §7
    /// fixtures take rather than §12/§13's shared-entry one.</para>
    /// <para><b>The column is deliberately WIDE (<see cref="FillSkipColumnWidth"/>).</b> A fill's
    /// count is <c>floor((A − W) / advance(ch))</c> (§17), so a column only just wide enough for the
    /// fixed segments resolves every one of these fills to nothing — and a column narrower than that
    /// sends the whole cell to §17 rule 4's hash instead, which is
    /// <see cref="HashFill"/>'s subject and not this one. The width is what makes the later
    /// FS-03/FS-06 tier able to observe a fill at all; the engine tier asserted here is
    /// width-independent, because the engine returns the fill unresolved.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> FillSkipCells { get; } =
    [
        // §18 row 50: `1234.57` + ⌴()). The skip is the accounting idiom — it reserves the width of
        // the `)` the negative section below spends on a real one.
        NumFixtureCell.OfNumber("0.00_);(0.00)", 1234.567),

        // …and that negative section, over the same magnitude, so the two cells are the pair the
        // skip exists for: §6 rule 5 hands S[1] |v| with no automatic minus.
        NumFixtureCell.OfNumber("0.00_);(0.00)", -1234.567),

        // The accounting shape FS-02's Fixtures table names for this fixture: one section carrying a
        // skip, a currency literal, a fill and a second skip, in that order.
        NumFixtureCell.OfNumber("_($* #,##0.00_)", 1234.567),

        // §4's `*x` row: "Only the first `*` per section is honoured; later ones emit nothing
        // (W2108)". Asserted end to end here — the fill that survives is the FIRST one, and the
        // dropped one leaves no segment behind.
        NumFixtureCell.OfNumber("_(* #,##0.00*-_)", 1234.567),

        // §10 renders its own section, so its fill and skip handling is a second code path from
        // §7's. Same three segment kinds, same order, a Date class.
        NumFixtureCell.OfNumber("_(m/d/yyyy*-_)", 44927),
    ];

    /// <summary>
    /// <see cref="HashFill"/>'s cells, one per row from <c>A1</c> down: one per value kind §17 rule
    /// 1 rules on, plus the two renderings that already ARE a hash fill (§6 rule 4 and §10.1
    /// rule 1).
    /// </summary>
    /// <remarks>
    /// <para>§17 rule 1 is a rule about the <em>value kind</em> — a number, a date, a boolean and an
    /// error are hashed, a text is not — so like §13's fixture this one varies the value as
    /// well as the code, and four of its cells carry the same <c>0.00</c> on purpose: an expectation
    /// that changed the code as well as the kind could not tell "a text is not hashed" from
    /// "that code does not hash".</para>
    /// <para><b>The column is deliberately NARROW (<see cref="HashFillColumnWidth"/>)</b>, which is
    /// the geometry the later FS-03/FS-06 tier needs and which the engine tier asserted today cannot
    /// see: the engine returns an unhashed rendering and a flag, and §17 rules 2–4 run in layout. The
    /// fixture README records that deferral.</para>
    /// <para>Every error literal here is one desktop Excel loads from a cached <c>t="e"</c> cell
    /// (the unpublished oracle-probe record FS-02-num-fixture-load §9.2), so unlike
    /// <see cref="BoolError"/> this workbook is not a refusal fixture — §13's full list is that
    /// fixture's subject, and §17 rule 1 needs one error and not fifteen.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> HashFillCells { get; } =
    [
        // §17 rule 1's Number half: an ordinary numeric rendering, which layout may replace.
        NumFixtureCell.OfNumber("0.00", 1234.567),

        // Its Date half — §2's biconditional makes the class Date and §1 makes it eligible.
        NumFixtureCell.OfNumber("m/d/yyyy", 44927),

        // "Text is never hashed", on both routes into a text rendering: §12 rule 1's verbatim text
        // under a numeric code, and §12 rule 2's selected text section.
        NumFixtureCell.OfText("0.00", "abc"),
        NumFixtureCell.OfText("@", "abc"),

        // §12 rule 4: a number through a text-only code is class Text, and is printed in full
        // until layout can shorten it as Excel does (OPEN-6).
        NumFixtureCell.OfNumber("@", 1234.567),

        // §13: a boolean is hashed too.
        NumFixtureCell.OfBoolean("0.00", value: true),

        // So is an error. `#DIV/0!` rather than one of the six
        // dynamic-array literals, because those are the ones Excel will not load (§9.2).
        NumFixtureCell.OfError("0.00", "#DIV/0!"),

        // §13's blank: no content at all, so there is nothing for rule 4 to replace.
        NumFixtureCell.OfBlank("0.00"),

        // §17 rule 1's parenthetical, "and per §6/§10 the hash-fill cases". Both of these render a
        // hash fill whatever the column is, and both stay eligible so rule 4 can still narrow them.
        NumFixtureCell.OfNumber("[<5]\"low\";[<10]\"mid\"", 12),
        NumFixtureCell.OfNumber("m/d/yyyy", -1),
    ];

    /// <summary>
    /// <see cref="LocaleLcid"/>'s cells: FS-02 §18 rows 27, 43 and 44, then one cell per clause of
    /// §15 that no §18 row reaches — the currency literal at its two spellings and the bare <c>$</c>
    /// beside them, locales that change no separator, numeral shapes, and rules 1 to 3 alone and composed
    /// with the rule that follows them.
    /// </summary>
    /// <remarks>
    /// <para>The three §18 rows come first, in §18's order. After them the cells are grouped by the
    /// §15 clause each one is about, and every rule is seen taking more than one branch: rule 1
    /// lands once on an LCID rule 4 resolves and once on one rule 3 misses, and rule 2 is reached
    /// both directly and through a rule-1 strip. A rule is only falsifiable if it is watched
    /// choosing.</para>
    /// <para>The last cell is the spelling desktop Excel itself writes,
    /// <c>[$-F800]dddd, mmmm dd, yyyy</c>: the machine's long date, once.</para>
    /// <para>Two values across thirteen cells, both borrowed from §18: <c>1234.5</c> for every
    /// numeric cell (rows 43–44's own value) and serial <c>44927</c> for every date one (row 27's).
    /// A difference between two cells is therefore attributable to the modifier and nothing
    /// else — except <c>44927.75</c> on the one cell that has to show a time.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> LocaleLcidCells { get; } =
    [
        // §18's three locale rows.
        NumFixtureCell.OfNumber("[$-407]dddd, d. mmmm yyyy", 44927),
        NumFixtureCell.OfNumber("[$€-407]#,##0.00", 1234.5),
        NumFixtureCell.OfNumber("[$-409]#,##0.00", 1234.5),

        // §15's opening paragraph: the currency literal is emitted verbatim at the modifier's
        // position — multi-character here, empty in the row-44 cell above — and a bare `$` outside a
        // modifier is always a literal.
        NumFixtureCell.OfNumber("[$USD -409]#,##0.00", 1234.5),
        NumFixtureCell.OfNumber("$#,##0.00", 1234.5),

        // Two locales that change no separator: one of §15.4's engine cultures, and one that is none.
        NumFixtureCell.OfNumber("[$-41F]#,##0.00", 1234.5),
        NumFixtureCell.OfNumber("[$-0463]#,##0.00", 1234.5),

        // §15 rule 1: the numeral shape 04 prints Devanagari digits, whatever the locale.
        NumFixtureCell.OfNumber("[$-04010409]#,##0.00", 1234.5),
        NumFixtureCell.OfNumber("[$-04010463]#,##0.00", 1234.5),

        // §15 rule 2's two system formats, then one with high bits, then the spelling Excel writes.
        NumFixtureCell.OfNumber("[$-F800]", 44927),
        NumFixtureCell.OfNumber("[$-F400]", 44927.75),
        NumFixtureCell.OfNumber("[$-1F800]", 44927),
        NumFixtureCell.OfNumber("[$-F800]dddd, mmmm dd, yyyy", 44927),

        // A calendar the engine does not print, and a locale Excel does not know: the two that report.
        NumFixtureCell.OfNumber("[$-1080000]d/m/yyyy", 44927),
        NumFixtureCell.OfNumber("[$-FFFF]#,##0.00", 1234.5),
    ];

    /// <summary>
    /// <see cref="AmpmCase"/>'s cells: FS-02 §10.4's four designator spellings, each on the same
    /// two serials — <c>44927.25</c> (2023-01-01 06:00) and <c>44927.75</c> (18:00) — so that the
    /// spelling and the half of the day are the only two things that differ between any two cells.
    /// </summary>
    /// <remarks>
    /// <para>The codes are spelled exactly as <see cref="DateTokenCells"/> spells them — <c>h:mm</c>
    /// for the two long designators, <c>hh:mm</c> for the two short ones — so every code here already
    /// has its <c>spec/fuzz-seeds/NumberFormatParser/</c> seed and the two fixtures pin one reading
    /// through one set of codes.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> AmpmCaseCells { get; } =
    [
        // The uppercase spelling, at 06:00 and at 18:00.
        NumFixtureCell.OfNumber("h:mm AM/PM", 44927.25),
        NumFixtureCell.OfNumber("h:mm AM/PM", 44927.75),

        // The lowercase spelling, which prints the same capitals.
        NumFixtureCell.OfNumber("h:mm am/pm", 44927.25),
        NumFixtureCell.OfNumber("h:mm am/pm", 44927.75),

        // The two short designators, which §10.4 renders in the case they are written.
        NumFixtureCell.OfNumber("hh:mm A/P", 44927.25),
        NumFixtureCell.OfNumber("hh:mm A/P", 44927.75),
        NumFixtureCell.OfNumber("hh:mm a/p", 44927.25),
        NumFixtureCell.OfNumber("hh:mm a/p", 44927.75),
    ];

    /// <summary>
    /// The <c>colors/indexedColors/rgbColor/@rgb</c> entries <see cref="Colors"/>'s styles part
    /// declares, in file order — one per index 0–55.
    /// </summary>
    /// <remarks>
    /// <para><b>Every entry is synthetic and spells its own index.</b> Index <c>i</c> is
    /// <c>FF0A<i>ii</i><i>ii</i></c> for <c>ii</c> = <c>i</c> in two hex digits, so
    /// <c>[Color3]</c> resolving to <c>0A0A0AFF</c> reads its index 10 off the value itself. The
    /// alternative — a mostly-default list with one entry moved — would put fifty-five transcribed
    /// copies of FS-01 §6.7.1's palette in this file, and a transcription that can drift from the
    /// hand-off is exactly what the fixture driver's own palette avoids.</para>
    /// <para>Fifty-six entries, not sixty-four: §6.7.1's override replaces the palette from index 0
    /// upward and a missing tail keeps the defaults, which <c>[Color56]</c>, index 63, shows here. A
    /// partial list is a shape desktop Excel loads —
    /// <c>spec/fixtures/STY/indexed-palette/input-override.xlsx</c> carries eight entries and
    /// opens.</para>
    /// </remarks>
    internal static IReadOnlyList<string> ColorsPaletteOverride { get; } =
    [
        .. Enumerable.Range(0, LegacyPaletteEntryCount)
            .Select(static index => "FF0A" + Hex(index) + Hex(index)),
    ];

    /// <summary>
    /// <see cref="Elapsed"/>'s cells: FS-02 §18 rows 32, 33 and 36, then the cases §10.5's own rules
    /// state and no §18 row reaches — rule 2's full modulo chain, rule 3's pad against its own
    /// one-letter contrast, rule 1 at each of its three units, and rule 4's 1900 half on an elapsed
    /// section rather than on row 36's date one.
    /// </summary>
    /// <remarks>
    /// <c>1.3628125</c> is 32:42:27 and <c>0.25</c>, <c>0.75</c> and <c>1.5</c> are exact quarter
    /// days, so every expectation here is a whole number of seconds and nothing rests on a value
    /// that only nearly lands on the second it claims. The same serial appears at two displayed
    /// units on purpose: <c>[h]:mm:ss</c> rounds it at the second and <c>[h]"h "mm"m"</c> at the
    /// minute, which is §10.2 step 1 deciding the unit from the display alone.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> ElapsedCells { get; } =
    [
        // §18's three elapsed rows. Row 36's code is a date section, not an elapsed one — it is
        // here because FS-02's Fixtures table puts it here, beside the elapsed sign rule it shares.
        NumFixtureCell.OfNumber("[h]:mm", 1.5),
        NumFixtureCell.OfNumber("[mm]:ss", 0.75),
        NumFixtureCell.OfNumber("hh:mm", -0.25),

        // Rules 1 and 2: one value through the whole chain, and the same value one unit coarser.
        NumFixtureCell.OfNumber("[h]:mm:ss", 1.3628125),
        NumFixtureCell.OfNumber("[h]\"h \"mm\"m\"", 1.3628125),

        // Rule 3's zero-pad, against the one-letter form over the same value.
        NumFixtureCell.OfNumber("[hh]:mm", 0.25),
        NumFixtureCell.OfNumber("[h]:mm", 0.25),

        // Rule 1 at its other two units.
        NumFixtureCell.OfNumber("[m]", 1.5),
        NumFixtureCell.OfNumber("[s]", 0.75),

        // Rule 4's 1900 half, on an elapsed section.
        NumFixtureCell.OfNumber("[h]:mm", -1.5),
    ];

    /// <summary>
    /// <see cref="SubSeconds"/>'s cells: FS-02 §18 row 34, the midnight rollover §10.2 step 2 exists
    /// for, the value that tells flooring the seconds from rounding them (§10.6), and a subsecond
    /// field on an elapsed section.
    /// </summary>
    /// <remarks>
    /// No code here spells more than three subsecond digits. §4's clamp is W2107 and its cell is
    /// <see cref="InvalidFormats"/>'s <c>s.0000</c>, where FS-02's Fixtures table puts it — and that
    /// is also the fixture whose subject is Excel refusing to load such a code, which this one's
    /// cells must not inherit.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> SubSecondCells { get; } =
    [
        // §18 row 34.
        NumFixtureCell.OfNumber("hh:mm:ss.00", 0.00001),

        // §10.2 step 2's own example: 1900-01-01 23:59:59.6 displayed at the minute rolls into the
        // next day, and the second cell is where that becomes visible as a calendar day.
        NumFixtureCell.OfNumber("hh:mm", 1.99999537037037),
        NumFixtureCell.OfNumber("yyyy-mm-dd hh:mm", 1.99999537037037),

        // §10.6: 2.7 s exactly. The seconds field floors, so it prints 2 — rounding it to an
        // integer would print 3 and the already-rounded tenth beside it.
        NumFixtureCell.OfNumber("hh:mm:ss.0", 0.00003125),

        // §10.6 on an elapsed section: 64 800.86 s, so the two-letter bracket form emits wider than
        // its pad and the fraction is row 34's own.
        NumFixtureCell.OfNumber("[ss].00", 0.75001),
    ];

    /// <summary>
    /// <see cref="Date1904"/>'s cells: four of them, carrying seven cases. The workbook declares
    /// <c>date1904="1"</c>, and three of those cases override it back to 1900 on a cell that also
    /// has a 1904 one — the shape <see cref="GroupingScaling"/> already uses for its two cultures,
    /// so the only thing that differs between a pair of expectations is the date system.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> Date1904Cells { get; } =
    [
        // The 1 462-day offset: one serial, both systems.
        NumFixtureCell.OfNumber("yyyy-mm-dd", 44927),

        // §10.5 rule 4's two halves: the minus under 1904, the hash fill under 1900.
        NumFixtureCell.OfNumber("[h]:mm", -1.5),

        // §10.1 rule 7 against rule 1: a negative serial in a DATE section renders signed under
        // 1904 and is W2106's hash fill under 1900 — two rules, one cell, and only one of them a
        // report entry.
        NumFixtureCell.OfNumber("m/d/yyyy", -1),

        // The 1904 epoch itself, which is a real date where the 1900 system's serial 0 is not.
        NumFixtureCell.OfNumber("dddd d mmmm yyyy", 0),
    ];

    /// <summary>
    /// <see cref="Scientific"/>'s cells: FS-02 §18 rows 17, 18 and 48, then the halves of §8 step 6
    /// no §18 row reaches — <c>E-</c>'s sign suppression in both directions, the exponent's
    /// minimum width and its overflow past it, step 1's zero, and step 6's sign on the mantissa.
    /// </summary>
    /// <remarks>
    /// <c>##0.0E+0</c> appears twice, over a value in the millions and over one at 10⁻⁵, because the
    /// engineering snap is the one place step 3's <c>floor</c> and a truncating division disagree:
    /// they answer alike above 1 and differ by a whole exponent step below it.
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> ScientificCells { get; } =
    [
        NumFixtureCell.OfNumber("0.00E+00", 12200000),
        NumFixtureCell.OfNumber("##0.0E+0", 12200000),
        NumFixtureCell.OfNumber("0.0E+0", 9.999),
        NumFixtureCell.OfNumber("0.00E-00", 12200000),
        NumFixtureCell.OfNumber("0.00E-00", 0.0000122),
        NumFixtureCell.OfNumber("##0.0E+0", 0.0000122),
        NumFixtureCell.OfNumber("0.0E+000", 12200000),
        NumFixtureCell.OfNumber("0.0E+0", 1.22e100),
        NumFixtureCell.OfNumber("0.00E+00", 0),
        NumFixtureCell.OfNumber("0.00E+00", -12200000),
    ];

    /// <summary>
    /// <see cref="Fractions"/>'s cells: FS-02 §18 rows 19–23 and 49, then the shapes §9's steps
    /// state and no §18 row reaches — step 6's improper mode with and without a numerator past its
    /// budget, step 2's fixed-denominator carry under both placeholder spellings, and §7 step 8's
    /// sign with and without an integer digit in front of it.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> FractionCells { get; } =
    [
        NumFixtureCell.OfNumber("# ?/?", 0.5),
        NumFixtureCell.OfNumber("# ?/?", 2.5),
        NumFixtureCell.OfNumber("# ??/??", 3.14159),
        NumFixtureCell.OfNumber("# ?/16", 0.26),
        NumFixtureCell.OfNumber("# ?/?", 5),
        NumFixtureCell.OfNumber("# 0/0", 5),
        NumFixtureCell.OfNumber("?/?", 3.5),
        NumFixtureCell.OfNumber("?/?", 12.5),
        NumFixtureCell.OfNumber("# 0/2", 2.8),
        NumFixtureCell.OfNumber("# ?/2", 2.8),
        NumFixtureCell.OfNumber("# ?/?", -2.5),
        NumFixtureCell.OfNumber("# ?/?", -0.5),
    ];

    /// <summary>
    /// The <c>numFmt</c> elements <see cref="Builtins"/>' styles part declares — exactly one, on
    /// id <b>58</b>. §16's closing sentence is "a workbook that redefines a built-in id via an
    /// explicit <c>numFmt</c> element wins over this table", and this is that workbook: id 58 is a
    /// reserved id whose §16 fallback is <c>m/d/yyyy</c> + W2103, and the cell carrying it renders
    /// the declared code instead, silently.
    /// </summary>
    /// <remarks>
    /// The id is deliberately outside the 0–49 sweep and off the reserved id the sweep's neighbour
    /// case uses (50): a <c>numFmt</c> collides on the id, so overriding one the sweep asserts would
    /// replace that id's §16 code everywhere and the sweep would stop being about §16. 58 is the
    /// last id §16's index reaches, which leaves the whole rest of the table untouched.
    /// </remarks>
    internal static IReadOnlyDictionary<int, string> BuiltinOverrides { get; } =
        new Dictionary<int, string> { [58] = "yyyy-mm-dd" };

    /// <summary>
    /// <see cref="Builtins"/>'s cells, one per row from <c>A1</c> down, each bound to the built-in
    /// <c>numFmtId</c> its <c>cellXfs</c> entry names.
    /// </summary>
    /// <remarks>
    /// <para><b>The order is the fixture's contract</b>, the same way every list here is: rows 1–50
    /// are ids 0–49 ascending — §16's "ids 0–49 are implicit" swept whole — then the negative half
    /// of the eight two-section ids, then the three cells that reach past the sweep (a reserved id
    /// from 50–58, a second cell on one reserved id, and the explicit override).</para>
    /// <para><b>Why the codes are spelled here.</b> The workbook carries <em>ids</em>: apart from
    /// <see cref="BuiltinOverrides"/> its styles part declares no <c>numFmt</c> at all, which is what
    /// makes these cells implicit ids rather than custom formats. A cell's <c>Code</c> is therefore
    /// not what the file says — it is the code FS-02 §16 resolves that cell's id to, transcribed
    /// from the section, and it is here because <c>expected-strings.json</c> binds a case to a code
    /// and the driver cross-checks the two. That this transcription equals the engine's own table is
    /// asserted by <c>BuiltinsFixtureTests</c>; this project references no engine project on purpose
    /// (<see cref="LegacyPaletteEntryCount"/> says why), so the two lists are independent and their
    /// agreement is a fact rather than a tautology.</para>
    /// <para><b>Ids 41–44 carry the accounting codes, read off a live Excel.</b> §16 pins them on
    /// that reading rather than on a transcription of ECMA-376 §18.8.30, and says so; what OPEN-12
    /// forbade — and still forbids — is a code string written from memory, which is a different
    /// thing from one measured. The spelling here is §16's, which is the probe record's §3.1
    /// <c>Range.NumberFormat</c> column; Excel's saved file spells the same codes escaped and
    /// quoted (record §4, and §16.1 on why the table pins the one it does). The four are also the
    /// only cells here whose code has four sections.</para>
    /// <para><b>Ids 32–35 carry id 21's code, not id 14's.</b> §16 resolves every reserved id by
    /// aliasing another built-in id, and Excel's own writer files these four under the long-time
    /// id — so they render a time on the same serial their neighbours render a date on.</para>
    /// </remarks>
    internal static IReadOnlyList<NumBuiltinCase> BuiltinCases { get; } =
    [
        // Ids 0–4: §16's plain Number codes, over one probe.
        NumBuiltinCase.OfNumber(0, "General", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(1, "0", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(2, "0.00", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(3, "#,##0", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(4, "#,##0.00", BuiltinNumberProbe),

        // Ids 5–8: the accounting block's positive half — section 1, including the `_)` skip
        // segment that keeps a positive number's right edge level with a parenthesised negative's.
        NumBuiltinCase.OfNumber(5, "$#,##0_);($#,##0)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(6, "$#,##0_);[Red]($#,##0)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(7, "$#,##0.00_);($#,##0.00)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(8, "$#,##0.00_);[Red]($#,##0.00)", BuiltinNumberProbe),

        // Ids 9–13, 48: the remaining Number-section kinds §16 reaches — percent, scientific at
        // both mantissa widths, and the two fraction budgets.
        NumBuiltinCase.OfNumber(9, "0%", BuiltinPercentProbe),
        NumBuiltinCase.OfNumber(10, "0.00%", BuiltinPercentProbe),
        NumBuiltinCase.OfNumber(11, "0.00E+00", BuiltinScientificProbe),
        NumBuiltinCase.OfNumber(12, "# ?/?", BuiltinFractionProbe),
        NumBuiltinCase.OfNumber(13, "# ??/??", BuiltinFractionProbe),

        // Ids 14–22: §16's date and date-time codes, over one serial.
        NumBuiltinCase.OfNumber(14, "m/d/yyyy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(15, "d-mmm-yy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(16, "d-mmm", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(17, "mmm-yy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(18, "h:mm AM/PM", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(19, "h:mm:ss AM/PM", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(20, "h:mm", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(21, "h:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(22, "m/d/yyyy h:mm", BuiltinDateProbe),

        // Ids 23–26: §16's reserved non-date block — General, and a number to render through it.
        NumBuiltinCase.OfNumber(23, "General", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(24, "General", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(25, "General", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(26, "General", BuiltinNumberProbe),

        // Ids 27–31 and 36: §16's reserved block aliased onto id 14 — the short date, so a serial.
        NumBuiltinCase.OfNumber(27, "m/d/yyyy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(28, "m/d/yyyy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(29, "m/d/yyyy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(30, "m/d/yyyy", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(31, "m/d/yyyy", BuiltinDateProbe),

        // Ids 32–35: the same block, aliased onto id 21 — the long TIME id, not a date. The same
        // serial as its neighbours on purpose: the difference between these four cells and the six
        // around them is the id alone, so the rendering names which alias §16 gives them.
        NumBuiltinCase.OfNumber(32, "h:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(33, "h:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(34, "h:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(35, "h:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(36, "m/d/yyyy", BuiltinDateProbe),

        // Ids 37–40: the second accounting block's positive half. All four end section 1 with the
        // `_)` skip that keeps a positive number's right edge level with a parenthesised negative's
        // — §16's rows, corrected against Excel, where 37 and 38 used to carry a literal space and
        // 39 and 40 nothing at all.
        NumBuiltinCase.OfNumber(37, "#,##0_);(#,##0)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(38, "#,##0_);[Red](#,##0)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(39, "#,##0.00_);(#,##0.00)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(40, "#,##0.00_);[Red](#,##0.00)", BuiltinNumberProbe),

        // Ids 41–44: the accounting formats, and §16's only four-section codes. Each opens with a
        // `_(` skip and a `*` fill, which is why these are the fixture's only cells whose segment
        // list starts with a skip and carries a fill at all.
        NumBuiltinCase.OfNumber(41, "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(42, "_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)", BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(
            43,
            "_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)",
            BuiltinNumberProbe),
        NumBuiltinCase.OfNumber(
            44,
            "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)",
            BuiltinNumberProbe),

        // Ids 45–47: the time-only block. 45 and 47 are both §10.3 cases — an `mm` run whose
        // nearest following date field is `ss`, so minutes — and 46 is §16's one elapsed code.
        NumBuiltinCase.OfNumber(45, "mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(46, "[h]:mm:ss", BuiltinDateProbe),
        NumBuiltinCase.OfNumber(47, "mm:ss.0", BuiltinSubSecondProbe),

        // Ids 48–49: the engineering exponent, and §16's only text code.
        NumBuiltinCase.OfNumber(48, "##0.0E+0", BuiltinScientificProbe),
        NumBuiltinCase.OfText(49, "@", BuiltinTextProbe),

        // The negative half of the two-section ids. Section 2 renders |v| with no automatic minus
        // (§3), so the parentheses are the sign — and four of the eight put the value in [Red].
        NumBuiltinCase.OfNumber(5, "$#,##0_);($#,##0)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(6, "$#,##0_);[Red]($#,##0)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(7, "$#,##0.00_);($#,##0.00)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(8, "$#,##0.00_);[Red]($#,##0.00)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(37, "#,##0_);(#,##0)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(38, "#,##0_);[Red](#,##0)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(39, "#,##0.00_);(#,##0.00)", BuiltinNegativeProbe),
        NumBuiltinCase.OfNumber(40, "#,##0.00_);[Red](#,##0.00)", BuiltinNegativeProbe),

        // Past the sweep. §16 indexes 0–58, so one id from the half of the reserved date block
        // that sits above 49 is here to show the table does not stop where the implicit ids do.
        NumBuiltinCase.OfNumber(50, "m/d/yyyy", BuiltinDateProbe),

        // A second cell on id 30, which is what makes "emit W2103 once per id" falsifiable: two
        // referencing xfs, one warning.
        NumBuiltinCase.OfNumber(30, "m/d/yyyy", BuiltinRepeatedReservedProbe),

        // §16's closing sentence: the declared numFmt on id 58 wins over the fallback that id
        // would otherwise take, and takes its W2103 with it.
        NumBuiltinCase.OfNumber(58, "yyyy-mm-dd", BuiltinDateProbe),
    ];

    /// <summary><see cref="BuiltinCases"/> as the cell list every driver reads.</summary>
    internal static IReadOnlyList<NumFixtureCell> BuiltinCells { get; } =
        [.. BuiltinCases.Select(static one => one.Cell)];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        // §16 leaves this fixture's cells on numFmtId 0, so its styles part declares no numFmt
        // at all and one shared cellXfs entry — a shape Styles() cannot write from cells, and
        // the shape spec/excel-verdicts.json hash-pins.
        General11Char => GeneralPackage(General11CharValues),

        // §14's own fixture is the one workbook here whose styles part declares a palette: FS-01
        // §6.7.1's `colors/indexedColors` override is what makes a `[ColorN]` assertion about the
        // workbook's palette rather than about the default table.
        Colors => Package(ColorCells, ColorsPaletteOverride),
        TextAt => ValuePackage(TextAtCells),
        BoolError => ValuePackage(BoolErrorCells),

        // §17's two fixtures each declare a column width, in opposite directions and for the same
        // reason: the count a fill or a hash resolves to is a function of it. The engine tier reads
        // neither — layout owns §17 rules 2–4 — so the widths are what makes the deferred
        // FS-03/FS-06 tier able to observe anything at all. HashFill's cases vary the value kind, so
        // it takes §12/§13's shared-entry writer; FillSkip's are all numbers and take §7's.
        FillSkip => Package(FillSkipCells, columnWidth: FillSkipColumnWidth),
        Calendars => Package(CalendarCells, columnWidth: CalendarsColumnWidth),
        HashFill => ValuePackage(HashFillCells, HashFillColumnWidth),

        // §16's ids are implicit, so this workbook's cells name them directly and its styles part
        // declares only the one numFmt that overrides one — a shape neither other writer produces.
        Builtins => BuiltinPackage(),
        _ => Package(Cells(fixture), date1904: Date1904Workbooks.Contains(fixture)),
    };

    /// <summary>
    /// A fixture's cells, one per row from <c>A1</c> down. The order is the fixture's contract:
    /// <c>expected-strings.json</c> binds a case to a cell, and <c>ExpectedStringsFixtureTests</c>
    /// cross-checks both the code and the value against this list so neither can drift.
    /// </summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<NumFixtureCell> Cells(string fixture) => fixture switch
    {
        InvalidFormats => Probes(InvalidFormatCodes),
        CacheDeterminism => Probes(CacheDeterminismCodes),
        General11Char => GeneralCells(General11CharValues),
        Placeholders => PlaceholderCells,
        GroupingScaling => GroupingScalingCells,
        Percent => PercentCells,
        DateTokens => DateTokenCells,
        SectionsBasic => SectionsBasicCells,
        Conditions => ConditionCells,
        Colors => ColorCells,
        TextAt => TextAtCells,
        BoolError => BoolErrorCells,
        Elapsed => ElapsedCells,
        SubSeconds => SubSecondCells,
        Date1904 => Date1904Cells,
        CjkEraDetect => CjkEraDetectCells,
        Calendars => CalendarCells,
        Scientific => ScientificCells,
        Fractions => FractionCells,
        FillSkip => FillSkipCells,
        HashFill => HashFillCells,
        Builtins => BuiltinCells,
        LocaleLcid => LocaleLcidCells,
        AmpmCase => AmpmCaseCells,
        _ => throw new ArgumentOutOfRangeException(
            nameof(fixture),
            fixture,
            "Not a NUM fixture this generator produces."),
    };

    /// <summary>
    /// The distinct format codes of a cell list, in first-appearance order — one <c>numFmt</c> and
    /// one <c>cellXfs</c> entry each, which is what a cell's <c>s</c> attribute indexes.
    /// </summary>
    /// <param name="cells">The cells.</param>
    /// <returns>The codes.</returns>
    /// <remarks>
    /// Deduplicated rather than one entry per cell because these fixtures repeat a code on purpose:
    /// <c>NUM/bool-error</c> puts eighteen cells under <c>0.00</c>, and eighteen identical
    /// <c>numFmt</c> elements would be a styles part no writer produces.
    /// </remarks>
    internal static IReadOnlyList<string> DistinctCodes(IReadOnlyList<NumFixtureCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);

        var codes = new List<string>();
        foreach (NumFixtureCell cell in cells)
        {
            if (!codes.Contains(cell.Code, StringComparer.Ordinal))
            {
                codes.Add(cell.Code);
            }
        }

        return codes;
    }

    /// <summary>
    /// The <c>cellXfs</c> index a code landed on — the <c>s</c> attribute of every cell carrying it.
    /// </summary>
    /// <param name="codes">The list <see cref="DistinctCodes"/> produced.</param>
    /// <param name="code">The code.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The code is not one of <paramref name="codes"/>.</exception>
    internal static int StyleIndex(IReadOnlyList<string> codes, string code)
    {
        ArgumentNullException.ThrowIfNull(codes);

        for (int index = 0; index < codes.Count; index++)
        {
            if (string.Equals(codes[index], code, StringComparison.Ordinal))
            {
                return index;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(code), code, "Not one of the fixture's codes.");
    }

    /// <summary>The <c>A1</c>-style reference of the cell carrying the code at an index.</summary>
    /// <param name="index">The index into the fixture's code list.</param>
    /// <returns>The reference, e.g. <c>A1</c>.</returns>
    internal static string CellReference(int index) =>
        "A" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// <see cref="General11Char"/>'s cells: many values under the one code FS-02 §16 resolves
    /// numFmtId 0 to. Unlike every other fixture here these do not write the workbook —
    /// <see cref="GeneralPackage"/> does — they are the binding <c>expected-strings.json</c> is
    /// cross-checked against, which is why the code they name is the resolved one.
    /// </summary>
    private static IReadOnlyList<NumFixtureCell> GeneralCells(IReadOnlyList<double> values) =>
        [.. values.Select(static value => NumFixtureCell.OfNumber("General", value))];

    /// <summary>Every code of a grammar fixture over the one shared probe value.</summary>
    private static IReadOnlyList<NumFixtureCell> Probes(IReadOnlyList<string> codes) =>
        [.. codes.Select(static code => NumFixtureCell.OfNumber(code, GrammarProbeValue))];

    /// <summary>
    /// A workbook with one <c>numFmt</c> per distinct format code, and one <c>cellXfs</c> entry and
    /// one cell per fixture cell — the shape that lets a later end-to-end tier read the same codes
    /// and values out of the file the compile tier asserts against.
    /// </summary>
    private static byte[] Package(
        IReadOnlyList<NumFixtureCell> cells,
        IReadOnlyList<string>? paletteOverride = null,
        bool date1904 = false,
        double? columnWidth = null) =>
        ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(date1904)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", Styles(cells, paletteOverride)),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet(cells, columnWidth)));

    /// <summary>
    /// The same six-part package with the two lists swapped: one <c>cellXfs</c> entry naming
    /// numFmtId 0 and one cell per value, all sharing it. FS-02 §16 makes ids 0–49 implicit, so
    /// there is no <c>numFmts</c> element to write — asserting §11 through the id a workbook uses
    /// without declaring anything, which is how General reaches almost every real cell.
    /// </summary>
    private static byte[] GeneralPackage(IReadOnlyList<double> values) =>
        ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(date1904: false)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", GeneralStyles()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet(values)));

    /// <summary>
    /// The same six-part package for a fixture whose cases vary the value as well as the code
    /// (FS-02 §12, §13): one <c>numFmt</c> and one <c>cellXfs</c> entry per <em>distinct</em> code,
    /// and one cell per case naming the entry its code landed on.
    /// </summary>
    /// <remarks>
    /// No <c>sharedStrings</c> part: text cells are written as <c>t="inlineStr"</c>, which keeps the
    /// case's text in the cell a reader is looking at rather than behind an index into a seventh
    /// part. FS-02 §2 treats <c>s</c>, <c>str</c> and <c>inlineStr</c> as one kind, so the choice is
    /// invisible to what these fixtures assert.
    /// </remarks>
    private static byte[] ValuePackage(
        IReadOnlyList<NumFixtureCell> cells,
        double? columnWidth = null)
    {
        IReadOnlyList<string> codes = DistinctCodes(cells);
        return ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(date1904: false)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", Styles(codes)),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet(cells, codes, columnWidth)));
    }

    /// <summary>
    /// The same six-part package for <see cref="Builtins"/>: one <c>cellXfs</c> entry per case
    /// naming that case's <b>built-in</b> <c>numFmtId</c>, and a <c>numFmts</c> element carrying
    /// only <see cref="BuiltinOverrides"/>.
    /// </summary>
    /// <remarks>
    /// A third writer family rather than a parameter on the other two, because it keys the styles
    /// part by id where they key it by code. §16's fallbacks map several ids onto one code — nine of
    /// this workbook's ids resolve to <c>General</c> and twelve to <c>m/d/yyyy</c> — so a code-keyed
    /// table would collapse each group into one <c>cellXfs</c> entry and the workbook would no longer
    /// say which id each cell used, which is the only thing this fixture is about.
    /// </remarks>
    /// <returns>The container bytes.</returns>
    private static byte[] BuiltinPackage() =>
        ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(date1904: false)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", BuiltinStyles()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", BuiltinSheet()));

    /// <summary>
    /// <see cref="Builtins"/>' styles part. Element order, the single font and the two fills are
    /// byte-identical to the other two writers', so the fixtures differ in the number format and in
    /// nothing else that could explain a different Excel verdict.
    /// </summary>
    /// <returns>The XML.</returns>
    private static string BuiltinStyles()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");

        // The overrides only. Every other id this workbook names is implicit (§16), and declaring
        // one would be exactly the collision §16's closing sentence is about.
        xml.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{BuiltinOverrides.Count}">""");
        foreach ((int id, string code) in BuiltinOverrides.OrderBy(static entry => entry.Key))
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{id}" formatCode="{Escape(code)}"/>""");
        }

        xml.Append("</numFmts>");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{BuiltinCases.Count}">""");
        foreach (NumBuiltinCase one in BuiltinCases)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{one.Id}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="Builtins"/>' sheet: one cell per case, each naming its own <c>cellXfs</c> entry,
    /// each carrying its value in the shape FS-01 §4.3 reads that kind from.
    /// </summary>
    /// <returns>The XML.</returns>
    private static string BuiltinSheet()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\"><sheetData>");
        for (int index = 0; index < BuiltinCases.Count; index++)
        {
            NumFixtureCell cell = BuiltinCases[index].Cell;
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            xml.Append(CultureInfo.InvariantCulture, $"""<c r="{CellReference(index)}" s="{index}"{cell.TypeAttribute}>""");
            xml.Append(cell.Body()).Append("</c></row>");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    private static string ContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        Override(xml, "/xl/workbook.xml", WorkbookContentType);
        Override(xml, "/xl/worksheets/sheet1.xml", WorksheetContentType);
        Override(xml, "/xl/styles.xml", StylesContentType);
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static void Override(StringBuilder xml, string partName, string contentType) =>
        xml.Append("<Override PartName=\"").Append(partName)
            .Append("\" ContentType=\"").Append(contentType).Append("\"/>");

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{RelationshipsPrefix}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    /// <summary>
    /// The workbook part. FS-01 §4.4 reads the date system off <c>workbookPr/@date1904</c>, and the
    /// element is written only for a 1904 fixture: omitting it entirely is what an ordinary
    /// 1900-system workbook does, so the fixtures that came before this parameter are
    /// byte-identical to what they were.
    /// </summary>
    /// <param name="date1904">Whether to declare the 1904 date system.</param>
    /// <returns>The XML.</returns>
    private static string Workbook(bool date1904) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{RelationshipsPrefix}">{(date1904 ? """<workbookPr date1904="1"/>""" : string.Empty)}<sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private static string WorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{RelationshipsPrefix}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{RelationshipsPrefix}/styles" Target="styles.xml"/></Relationships>""";

    private static string Styles(
        IReadOnlyList<NumFixtureCell> cells,
        IReadOnlyList<string>? paletteOverride = null)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");

        // One numFmt per DISTINCT code, in first-appearance order, with the cellXfs entries below
        // pointing at it: `numFmtId` is the styles part's key, so two entries carrying the same code
        // under two ids would be a shape no Excel writes. Two cells needing the same code and
        // different values — FS-02 §18 rows 7 and 8 both write `0` — is exactly what this is for.
        // For a fixture whose codes are all distinct the table is unchanged, byte for byte.
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        var codes = new List<string>(cells.Count);
        foreach (NumFixtureCell cell in cells)
        {
            if (slots.TryAdd(cell.Code, codes.Count))
            {
                codes.Add(cell.Code);
            }
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{codes.Count}">""");
        for (int index = 0; index < codes.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{FirstCustomNumberFormatId + index}" formatCode="{Escape(codes[index])}"/>""");
        }

        xml.Append("</numFmts>");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{cells.Count}">""");
        for (int index = 0; index < cells.Count; index++)
        {
            int numberFormatId = FirstCustomNumberFormatId + slots[cells[index].Code];
            xml.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{numberFormatId}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");

        // CT_Stylesheet's sequence puts `colors` after `dxfs` (and after `tableStyles`, which this
        // package does not write), so the override goes here or nowhere.
        if (paletteOverride is not null)
        {
            xml.Append("<colors><indexedColors>");
            foreach (string rgb in paletteOverride)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<rgbColor rgb="{rgb}"/>""");
            }

            xml.Append("</indexedColors></colors>");
        }

        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The styles part of the other writer family (<see cref="ValuePackage"/>): one <c>numFmt</c>
    /// and one <c>cellXfs</c> entry per <em>distinct</em> code, shared by every cell carrying it.
    /// </summary>
    /// <remarks>
    /// Not the same table as <see cref="Styles(IReadOnlyList{NumFixtureCell}, IReadOnlyList{string})"/>, which writes one
    /// entry per cell so a cell's <c>s</c> is its own index. A §12/§13 fixture repeats a code across
    /// many cells — <see cref="BoolError"/> puts eighteen under <c>0.00</c> — and shares the entry
    /// instead, so its cells name it through <see cref="StyleIndex"/>. Both shapes are hash-pinned
    /// in <c>spec/excel-verdicts.json</c>, which is why the two families each keep their own writer.
    /// </remarks>
    /// <param name="codes">The list <see cref="DistinctCodes"/> produced.</param>
    /// <returns>The XML.</returns>
    private static string Styles(IReadOnlyList<string> codes)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");
        xml.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{codes.Count}">""");
        for (int index = 0; index < codes.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{FirstCustomNumberFormatId + index}" formatCode="{Escape(codes[index])}"/>""");
        }

        xml.Append("</numFmts>");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{codes.Count}">""");
        for (int index = 0; index < codes.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{FirstCustomNumberFormatId + index}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The same styles part with the <c>numFmts</c> element dropped and one <c>cellXfs</c> entry
    /// naming <see cref="GeneralNumberFormatId"/>. Everything else — element order, the single font,
    /// the two fills — is byte-identical to both
    /// <see cref="Styles(IReadOnlyList{NumFixtureCell}, IReadOnlyList{string})"/> overloads, so the fixtures differ in the
    /// number format and in nothing else that could explain a different Excel verdict.
    /// </summary>
    private static string GeneralStyles()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="1"><xf numFmtId="{GeneralNumberFormatId}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>""");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One numeric cell per format code, carrying that cell's own value. The two grammar fixtures
    /// hold one value across every cell (<see cref="GrammarProbeValue"/>) because they are about the
    /// code; the §7 rendering fixtures vary it because the value is half of what each row asserts.
    /// </summary>
    /// <remarks>
    /// The value is written round-trip (<c>"R"</c>) in the invariant culture, which is the grammar
    /// FS-01 §4.3 parses <c>c/v</c> with, so the double a case names and the double the workbook
    /// carries are the same bits.
    /// </remarks>
    private static string Sheet(IReadOnlyList<NumFixtureCell> cells, double? columnWidth = null)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\">");
        Columns(xml, columnWidth);
        xml.Append("<sheetData>");
        for (int index = 0; index < cells.Count; index++)
        {
            string value = cells[index].Number.ToString("R", CultureInfo.InvariantCulture);
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="{CellReference(index)}" s="{index}"><v>{value}</v></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One numeric cell per value, every one carrying the single <c>cellXfs</c> entry
    /// <see cref="GeneralStyles"/> writes.
    /// </summary>
    /// <remarks>
    /// The values are written with <c>"R"</c> under the invariant culture: it is the shortest form
    /// that round-trips back to the same double, so the committed XML says exactly which double the
    /// case asserts about — and FS-01 §4.3 parses <c>&lt;v&gt;</c> with the same culture, so nothing
    /// is lost between the two. An exponent (<c>1E+11</c>) is inside <c>xsd:double</c>'s lexical
    /// space and inside the <c>NumberStyles.Float</c> that reader accepts.
    /// </remarks>
    private static string Sheet(IReadOnlyList<double> values)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\"><sheetData>");
        for (int index = 0; index < values.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="{CellReference(index)}" s="0"><v>{values[index].ToString("R", CultureInfo.InvariantCulture)}</v></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One cell per case, each naming the <c>cellXfs</c> entry its format code landed on and
    /// carrying its own value in the shape FS-01 §4.3 reads that kind from.
    /// </summary>
    private static string Sheet(
        IReadOnlyList<NumFixtureCell> cells,
        IReadOnlyList<string> codes,
        double? columnWidth = null)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\">");
        Columns(xml, columnWidth);
        xml.Append("<sheetData>");
        for (int index = 0; index < cells.Count; index++)
        {
            NumFixtureCell cell = cells[index];
            int style = StyleIndex(codes, cell.Code);
            string body = cell.Body();
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            xml.Append(CultureInfo.InvariantCulture, $"""<c r="{CellReference(index)}" s="{style}"{cell.TypeAttribute}""");

            // A blank cell is an empty element, the way a writer spells "styled, no value" — and
            // FS-02 §2's Blank row is about the absent `<v>`, so there is nothing to put inside.
            xml.Append(body.Length == 0 ? "/>" : ">" + body + "</c>");
            xml.Append("</row>");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The <c>cols</c> element declaring column A's width, or nothing at all when the fixture takes
    /// the default.
    /// </summary>
    /// <remarks>
    /// <para>Only FS-02 §17's two fixtures name a width, and each names it because §17 makes the
    /// count of characters a cell shows a function of it. Every other fixture here asserts a
    /// rendering the column cannot change, so it declares no <c>cols</c> and its bytes are what they
    /// were before this element existed.</para>
    /// <para>Every cell these fixtures write is in column A (<see cref="CellReference"/>), so one
    /// <c>col</c> spanning <c>min="1" max="1"</c> is the whole geometry there is to declare.
    /// <c>customWidth="1"</c> is what tells a reader the width is the file's rather than the
    /// application default. CT_Worksheet's sequence puts <c>cols</c> before <c>sheetData</c>, so it
    /// goes here or nowhere.</para>
    /// </remarks>
    private static void Columns(StringBuilder xml, double? width)
    {
        if (width is not double points)
        {
            return;
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<cols><col min="1" max="1" width="{points.ToString("R", CultureInfo.InvariantCulture)}" customWidth="1"/></cols>""");
    }

    /// <summary>
    /// XML attribute escaping. Format codes routinely carry <c>"</c>, <c>&lt;</c> and <c>&gt;</c> —
    /// a quoted literal, a condition modifier — so this is load-bearing rather than defensive.
    /// </summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);

    /// <summary>An index as two upper-case hex digits, for <see cref="ColorsPaletteOverride"/>.</summary>
    private static string Hex(int value) => value.ToString("X2", CultureInfo.InvariantCulture);
}

/// <summary>Which of FS-01 §4.3's kinds a <see cref="NumFixtureCell"/> carries.</summary>
internal enum NumFixtureCellKind
{
    /// <summary><c>c/@t</c> absent, which FS-02 §2 reads as a Number.</summary>
    Number,

    /// <summary><c>t="inlineStr"</c> — one of §2's three text spellings.</summary>
    Text,

    /// <summary><c>t="b"</c>.</summary>
    Boolean,

    /// <summary><c>t="e"</c>.</summary>
    Error,

    /// <summary>No <c>&lt;v&gt;</c> at all — §2's Blank.</summary>
    Blank,
}

/// <summary>
/// One cell of a fixture whose cases vary the cached value as well as the format code — FS-02 §12's
/// and §13's, where the value kind is half of what the case is about.
/// </summary>
/// <param name="Code">The format code the cell's <c>cellXfs</c> entry names.</param>
/// <param name="Kind">Which of FS-01 §4.3's kinds the cell carries.</param>
/// <param name="Number">The cached value when <paramref name="Kind"/> is Number.</param>
/// <param name="Text">
/// The text when <paramref name="Kind"/> is Text, and the literal when it is Error. Null otherwise.
/// </param>
/// <param name="Boolean">The value when <paramref name="Kind"/> is Boolean.</param>
/// <remarks>
/// A flat record with one factory per kind rather than a hierarchy: the list of these IS the
/// fixture's contract, and it reads as a table when every entry is one call.
/// </remarks>
internal sealed record NumFixtureCell(
    string Code,
    NumFixtureCellKind Kind,
    double Number,
    string? Text,
    bool Boolean)
{
    /// <summary>A numeric cell.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="number">The cached value.</param>
    /// <returns>The cell.</returns>
    internal static NumFixtureCell OfNumber(string code, double number) =>
        new(code, NumFixtureCellKind.Number, number, null, false);

    /// <summary>A text cell, written inline.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="text">The text.</param>
    /// <returns>The cell.</returns>
    internal static NumFixtureCell OfText(string code, string text) =>
        new(code, NumFixtureCellKind.Text, 0, text, false);

    /// <summary>A boolean cell.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="value">The value.</param>
    /// <returns>The cell.</returns>
    internal static NumFixtureCell OfBoolean(string code, bool value) =>
        new(code, NumFixtureCellKind.Boolean, 0, null, value);

    /// <summary>An error cell.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="literal">The error literal, exactly as the file format spells it.</param>
    /// <returns>The cell.</returns>
    internal static NumFixtureCell OfError(string code, string literal) =>
        new(code, NumFixtureCellKind.Error, 0, literal, false);

    /// <summary>A cell with no <c>&lt;v&gt;</c> at all.</summary>
    /// <param name="code">The format code.</param>
    /// <returns>The cell.</returns>
    internal static NumFixtureCell OfBlank(string code) =>
        new(code, NumFixtureCellKind.Blank, 0, null, false);

    /// <summary>The <c>t</c> attribute, or the empty string for the two kinds that need none.</summary>
    internal string TypeAttribute => Kind switch
    {
        NumFixtureCellKind.Text => " t=\"inlineStr\"",
        NumFixtureCellKind.Boolean => " t=\"b\"",
        NumFixtureCellKind.Error => " t=\"e\"",
        _ => string.Empty,
    };

    /// <summary>The cell's child elements.</summary>
    /// <returns>The XML.</returns>
    internal string Body() => Kind switch
    {
        NumFixtureCellKind.Text => $"<is><t>{Escape(Text!)}</t></is>",
        NumFixtureCellKind.Boolean => Boolean ? "<v>1</v>" : "<v>0</v>",
        NumFixtureCellKind.Error => $"<v>{Escape(Text!)}</v>",
        NumFixtureCellKind.Blank => string.Empty,
        _ => $"<v>{Number.ToString("R", CultureInfo.InvariantCulture)}</v>",
    };

    /// <summary>
    /// XML character-data escaping. Narrower than the attribute escaping the styles part needs:
    /// a quote inside element content is an ordinary character.
    /// </summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}

/// <summary>
/// One cell of <see cref="NumFixtures.Builtins"/>: a built-in <c>numFmtId</c>, the code FS-02 §16
/// resolves it to, and the value to render through it.
/// </summary>
/// <param name="Id">
/// The <c>numFmtId</c> the cell's <c>cellXfs</c> entry names. Implicit — the styles part declares no
/// <c>numFmt</c> for it — unless <see cref="NumFixtures.BuiltinOverrides"/> carries it.
/// </param>
/// <param name="Cell">
/// The cell. Its <c>Code</c> is the code §16 resolves <paramref name="Id"/> to (or, for an
/// overridden id, the code the workbook declares), transcribed from the section rather than read off
/// the engine — see <see cref="NumFixtures.BuiltinCases"/>.
/// </param>
/// <remarks>
/// A pair rather than a sixth member on <see cref="NumFixtureCell"/>: an id is meaningful for exactly
/// one fixture, and every other cell list would carry a field it has nothing to put in.
/// </remarks>
internal sealed record NumBuiltinCase(int Id, NumFixtureCell Cell)
{
    /// <summary>A numeric cell under a built-in id.</summary>
    /// <param name="id">The <c>numFmtId</c>.</param>
    /// <param name="code">The code §16 resolves it to.</param>
    /// <param name="number">The cached value.</param>
    /// <returns>The case.</returns>
    internal static NumBuiltinCase OfNumber(int id, string code, double number) =>
        new(id, NumFixtureCell.OfNumber(code, number));

    /// <summary>A text cell under a built-in id.</summary>
    /// <param name="id">The <c>numFmtId</c>.</param>
    /// <param name="code">The code §16 resolves it to.</param>
    /// <param name="text">The text.</param>
    /// <returns>The case.</returns>
    internal static NumBuiltinCase OfText(int id, string code, string text) =>
        new(id, NumFixtureCell.OfText(code, text));
}
