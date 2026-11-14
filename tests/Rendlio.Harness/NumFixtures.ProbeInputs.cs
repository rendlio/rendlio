using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The FS-02 <b>probe-tier</b> inputs: the workbooks seven of the eight open decisions queued to
/// the FS-13 §2 oracle rig (OPEN-1, 2, 3, 5, 6, 8, 9) need before their Discovery task can run,
/// written into <c>corpus/probe/FS-02/&lt;id&gt;/input.xlsx</c> rather than under
/// <c>spec/fixtures/NUM/</c>.
/// </summary>
/// <remarks>
/// <para><b>Why a second tier and not seven more fixtures.</b> Every one of these carries a cell
/// whose expectation is deliberately <em>not</em> pinned anywhere — the tie a fraction breaks, the
/// text section a value takes, the character a too-narrow column prints — because pinning it would
/// make an unmeasured reading look measured (<c>spec/fixtures/NUM/fractions/README.md</c> and
/// <c>NUM/text-at/README.md</c> both say so in terms). A directory under <c>spec/fixtures/NUM/</c>
/// has to carry an <c>expected-strings.json</c> with at least one case and a row in FS-02's
/// Fixtures table, so a probe input that must assert nothing cannot live there. It lives in
/// <c>corpus/probe/</c> — FS-13 §1.2's probe tier, which <c>.gitignore</c> keeps out of the tree
/// and which is mirrored by nothing and scored by nothing — and what IS
/// committed is this generator, the SHA-256 of what it writes and the load verdict Excel gave those
/// bytes — <c>docs/internal/oracle-probes/FS-02-num-fixture-load.md</c> §13. Six of the seven open;
/// the seventh, <see cref="TextSectionsProbe"/>, is refused whole, and §13.1 of that record attributes
/// the refusal to every code carrying two text sections — an input that exists and cannot be printed,
/// which is a fact about Excel's file loader the record states and this generator keeps the bytes
/// of. The one input of the eight that is also a gating assertion, OPEN-7's <see cref="AmpmCase"/>,
/// is a fixture instead.</para>
/// <para><b>Two writer shapes.</b> Five of the seven are a committed fixture's own cell list plus
/// one cell or under one width, and take the fixture writers unchanged. Two need what no fixture
/// writer has — a second font (OPEN-1) and three columns at three widths (OPEN-3) — and take the
/// grid writer below, which is the first in this file to declare more than one <c>font</c> or more
/// than one <c>col</c>. The fixture writers are untouched, byte for byte: every committed
/// <c>NUM/*</c> workbook is hash-pinned by <c>spec/excel-verdicts.json</c>.</para>
/// <para><b>Same determinism contract as the fixtures.</b> Stored, not deflated, fixed entry order,
/// 1980-01-01 timestamps, every number written in the invariant culture — so the bytes the load
/// probe opened are the bytes any later run regenerates, and <c>NumProbeInputTests</c> holds the
/// generator to the record's SHA-256 table under a hostile ambient culture too.</para>
/// </remarks>
internal static partial class NumFixtures
{
    /// <summary>The git-ignored directory the probe-tier inputs are written under, repo-relative.</summary>
    internal const string ProbeInputRoot = "corpus/probe/FS-02";

    /// <summary>
    /// FS-02 OPEN-1 — the width of the <c>?</c> pad. The id FS-02's task names, carried as the
    /// directory name: Calibri and Arial rows over a <c>??.??</c> column and a <c># ??/??</c> column,
    /// each padded cell beside the digit-width reference its pad is measured against.
    /// </summary>
    internal const string PadWidthProbe = "pad-width";

    /// <summary>
    /// FS-02 OPEN-2 — the fraction tie-break. The two exact ties a one-digit denominator budget can
    /// reach from a cell value, one of them behind an integer part, beside the same values under the
    /// two-digit budget where they are exact rather than tied.
    /// </summary>
    internal const string FractionTiesProbe = "fraction-ties";

    /// <summary>
    /// FS-02 OPEN-3 — the no-match conditional fill. The id FS-02's task names, carried as the
    /// directory name: §6 step 1.4's no-match code over three columns at three widths, with a hashing
    /// and a matching control in each.
    /// </summary>
    internal const string CondNoMatchProbe = "cond-nomatch";

    /// <summary>
    /// FS-02 OPEN-5 — an error value in a too-narrow column. <see cref="HashFill"/>'s ten cells at
    /// the one-character width the row's task names.
    /// </summary>
    internal const string ErrorOneCharProbe = "error-one-char";

    /// <summary>
    /// FS-02 OPEN-6 half (b) — which text section a value takes when a code holds several. The
    /// multi-text-section codes <see cref="TextAt"/> deliberately carries none of, over text and
    /// numeric values, with the row's own three numeric routing controls beside them. Desktop Excel
    /// <b>refuses</b> this file at 16.0.20326.20112, and the refusal is the two-text-section shape
    /// itself (the load record's §13.1); it is kept so the bytes that were refused stay re-derivable.
    /// </summary>
    internal const string TextSectionsProbe = "text-sections";

    /// <summary>
    /// FS-02 OPEN-8 — two <c>*</c> fills in one section. <see cref="FillSkip"/>'s five cells plus the
    /// bare <c>*x0*y</c> the row's task names, in a workbook Excel opens — the committed spelling
    /// sits in <see cref="InvalidFormats"/>, which Excel refuses whole.
    /// </summary>
    internal const string DoubleFillProbe = "double-fill";

    /// <summary>
    /// FS-02 OPEN-9 — the system formats' expansion. <see cref="LocaleLcid"/>'s thirteen cells plus
    /// <c>[$-F400]h:mm:ss AM/PM</c>, the fourth code the row's task names and the one no committed
    /// workbook carried.
    /// </summary>
    internal const string SystemTimeProbe = "system-time";

    /// <summary>
    /// The <c>col/@width</c> both <see cref="PadWidthProbe"/> columns declare: room for the widest
    /// rendering there — <c>???.???</c>'s two pads a side, and <c># ???/???</c>'s literal space, two
    /// numerator pads and two denominator pads around <c>1/2</c> — with every pad visible, in either
    /// font.
    /// </summary>
    internal const double PadWidthColumnWidth = 12;

    /// <summary>
    /// The <c>col/@width</c> <see cref="ErrorOneCharProbe"/> declares — the "1-character column"
    /// FS-02 OPEN-5's task names, where <see cref="HashFill"/> declares three.
    /// </summary>
    internal const double OneCharacterColumnWidth = 1;

    /// <summary>
    /// The three <c>col/@width</c>s <see cref="CondNoMatchProbe"/> declares, one per column: the
    /// width <see cref="HashFill"/> uses, one wide enough for the hashing control's seven characters
    /// but not for the twenty a fill to the column would print, and one wide enough for both.
    /// </summary>
    /// <remarks>
    /// Chosen so the two readings OPEN-3 asks about print differently in two of the three columns: a
    /// fill resolved to the column prints about 8 and 20 <c>#</c> where a fixed literal prints 5 in
    /// each, and only the 3-wide column cannot tell them apart — which is why <see cref="HashFill"/>
    /// alone, at that one width, could not answer the row.
    /// </remarks>
    internal static IReadOnlyList<double> CondNoMatchColumnWidths { get; } = [3, 8, 20];

    /// <summary>Every probe-tier input this generator writes, in FS-02's row order.</summary>
    internal static IReadOnlyList<string> ProbeInputs =>
    [
        PadWidthProbe,
        FractionTiesProbe,
        CondNoMatchProbe,
        ErrorOneCharProbe,
        TextSectionsProbe,
        DoubleFillProbe,
        SystemTimeProbe,
    ];

    /// <summary>The two fonts <see cref="PadWidthProbe"/> declares, in <c>fontId</c> order.</summary>
    /// <remarks>
    /// Calibri first, so the Normal style — <c>cellStyleXfs</c>' one entry, <c>fontId="0"</c> —
    /// stays the font every other NUM workbook has, and the column-width unit (multiples of the
    /// Normal font's maximum digit width) does not move between this workbook and those.
    /// </remarks>
    internal static IReadOnlyList<string> PadWidthFonts { get; } = ["Calibri", "Arial"];

    /// <summary>
    /// <see cref="PadWidthProbe"/>'s cells: for each font, four rows over two columns. Column A is
    /// the <c>??.??</c> family on <c>1.5</c>, column B the <c># ??/??</c> family on <c>0.5</c>; the
    /// rows are the padded code, the same code with two pads a side, the unpadded control, and the
    /// digit-width reference.
    /// </summary>
    /// <remarks>
    /// <para>A number is right-aligned under general alignment (FS-02 §17), so a trailing pad shows
    /// as the digits sitting left of where the control's digits sit, and a forced <c>0</c> shows the
    /// same way by one digit width. The pad's width is therefore read off the page as a ratio: the
    /// shift between rows 1 and 3 over the shift between rows 4 and 3, once per font — which is what
    /// OPEN-1's task calls measuring glyph x-positions, with the reference the task did not name
    /// supplied beside it. Two pads a side (row 2) check the shift is linear in the pad count.</para>
    /// <para>What FS-02 asserts about every one of these cells is already pinned — the segment list,
    /// with the pad as a space segment (<c>NUM/placeholders</c> <c>A8</c>, <c>NUM/fractions</c>) —
    /// and does not depend on the font, which is why this is a probe input and not a fixture.</para>
    /// </remarks>
    internal static IReadOnlyList<NumProbeCell> PadWidthCells { get; } = BuildPadWidthCells();

    /// <summary>
    /// <see cref="FractionTiesProbe"/>'s cells, one per row from <c>A1</c> down.
    /// </summary>
    /// <remarks>
    /// <para><c>0.3875</c> is §9 step 3.4's own example — exactly halfway between the convergent
    /// <c>2/5</c> and the semiconvergent <c>3/8</c> — and <c>0.6125</c> is its mirror, halfway between
    /// <c>3/5</c> and <c>5/8</c>. They are the <b>only</b> two ties a one-digit denominator budget
    /// can reach from a cell value: a step-3.4 tie is equidistant from two Farey neighbours
    /// <c>p₁/q₁</c> and <c>p₂/q₂</c>, so its lowest-terms denominator is <c>2·q₁·q₂</c> with
    /// <c>q₁ + q₂ &gt; Dmax</c> and <c>gcd(q₁, q₂) = 1</c>; a cell value is a double read as a
    /// 15-digit decimal, so that denominator has to divide a power of ten, and at <c>Dmax = 9</c> the
    /// only coprime pair of <c>2ᵃ5ᵇ</c> denominators summing past nine is <c>(5, 8)</c>. <c>2.3875</c>
    /// is the first tie behind an integer part.</para>
    /// <para>At <c>Dmax = 99</c> there is <b>no</b> such pair — the <c>2ᵃ5ᵇ</c> numbers up to 99 that
    /// sum past 99 all share a factor — so no cell value is a <c># ??/??</c> tie, and OPEN-2's task
    /// cannot be run for that code as written. The three <c># ??/??</c> cells here are the controls
    /// that show it: the two tie values are exact (<c>31/80</c>, <c>49/80</c>) under the wider budget,
    /// and π's fraction is the ordinary non-tie where the semiconvergent wins by about seven times
    /// (<c>NUM/fractions</c> <c>A3</c>). <c>0.5</c> under <c># ?/?</c> is the exact-convergent control.</para>
    /// <para>The value each cell carries is the double nearest the decimal named, written round-trip;
    /// what Excel does with that double under these codes is the row's whole question, and nothing
    /// here asserts it.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> FractionTieCells { get; } =
    [
        NumFixtureCell.OfNumber("# ?/?", 0.3875),
        NumFixtureCell.OfNumber("# ?/?", 0.6125),
        NumFixtureCell.OfNumber("# ?/?", 2.3875),
        NumFixtureCell.OfNumber("# ??/??", 0.3875),
        NumFixtureCell.OfNumber("# ??/??", 0.6125),
        NumFixtureCell.OfNumber("# ??/??", 3.14159),
        NumFixtureCell.OfNumber("# ?/?", 0.5),
    ];

    /// <summary>
    /// <see cref="CondNoMatchProbe"/>'s cells: three rows over the three
    /// <see cref="CondNoMatchColumnWidths"/> columns, one font.
    /// </summary>
    /// <remarks>
    /// Row 1 is <see cref="HashFill"/> <c>A9</c>'s code and value — <c>[&lt;5]"low";[&lt;10]"mid"</c>
    /// on <c>12</c>, every section conditional and none matching, §6 step 1.4's hash fill and W2105 —
    /// in each of the three columns. Row 2 is the hashing control, <c>0.00</c> on <c>1234.567</c>:
    /// too wide for the 3-wide column, so rule 4's hash prints there and the number prints in the
    /// other two, which is what tells a reader how wide each column actually printed. Row 3 is the
    /// matching control, the same conditional code on <c>3</c>, which selects section 1 and prints
    /// <c>low</c> — so a page on which row 1 shows <c>#</c> is showing the no-match path and not a
    /// code Excel declined to apply.
    /// </remarks>
    internal static IReadOnlyList<NumProbeCell> CondNoMatchCells { get; } = BuildCondNoMatchCells();

    /// <summary>
    /// <see cref="TextSectionsProbe"/>'s cells, one per row from <c>A1</c> down: OPEN-6 half (b),
    /// which text section a value takes when a code holds several, over the codes
    /// <see cref="TextAt"/> carries none of — plus the three numeric routing cases the row's own text
    /// settles from §3 and §6, as controls.
    /// </summary>
    /// <remarks>
    /// <para>The two text sections carry different literals (<c>"one:"</c>, <c>"two:"</c>) so the
    /// page says which one was taken; <c>0;@;@</c>, the row's own spelling, cannot, and is here as
    /// the cell that spells the row. <c>"one:"@;"two:"@</c> appears on a text and on a number,
    /// because §3 routes a numeric value through a text-only code too and the row asks which
    /// section a <em>value</em> takes.</para>
    /// <para>None of these is asserted by any fixture, and that is deliberate: the shipped reading
    /// (§3, "text values use the first text section") is pinned in <c>TextSectionTests</c>, where the
    /// prose can say it is §3's sentence and not a measurement — <c>NUM/text-at</c>'s README states
    /// the same decision. Half (a), a number through <c>@</c> in a column too narrow for it, is
    /// <see cref="HashFill"/> <c>A5</c> at <see cref="HashFillColumnWidth"/> and is not repeated.</para>
    /// <para><b>Excel refuses the file.</b> Bisected one code per workbook: every code here with two
    /// text sections is refused at file level, over a text cell and over a number, and the single
    /// text-section control opens — the load record's §13.1. So half (b) as FS-02's task words it has
    /// no input the rig's export path can open; what the rig does about that is the FS's decision, and
    /// nothing here changes the shipped reading.</para>
    /// </remarks>
    internal static IReadOnlyList<NumFixtureCell> TextSectionCells { get; } =
    [
        // One text section, the control: there is nothing to choose.
        NumFixtureCell.OfText("0;\"one:\"@", "abc"),

        // Two text sections, in the second and third positions, then in the third and fourth.
        NumFixtureCell.OfText("0;\"one:\"@;\"two:\"@", "abc"),
        NumFixtureCell.OfText("0;0;\"one:\"@;\"two:\"@", "abc"),

        // Only text sections, over a text and over a number (§3's General substitution).
        NumFixtureCell.OfText("\"one:\"@;\"two:\"@", "abc"),
        NumFixtureCell.OfNumber("\"one:\"@;\"two:\"@", 5),

        // The row's own spelling, over a text.
        NumFixtureCell.OfText("0;@;@", "abc"),

        // The three numeric routings OPEN-6's own row settles from §3 and §6 — not in question,
        // and here so the page shows them beside the cells that are.
        NumFixtureCell.OfNumber("0;@;@", -5),
        NumFixtureCell.OfNumber("0;0;@;@", 0),
        NumFixtureCell.OfNumber("[<0]0;@;@", 5),
    ];

    /// <summary>
    /// <see cref="DoubleFillProbe"/>'s cells: <see cref="FillSkipCells"/> unchanged, then the bare
    /// <c>*x0*y</c> OPEN-8's task names on <see cref="GrammarProbeValue"/> — the same code and value
    /// <see cref="InvalidFormats"/> carries at its <c>A7</c>, moved into a workbook Excel opens.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> DoubleFillCells { get; } =
    [
        .. FillSkipCells,
        NumFixtureCell.OfNumber("*x0*y", GrammarProbeValue),
    ];

    /// <summary>
    /// <see cref="SystemTimeProbe"/>'s cells: <see cref="LocaleLcidCells"/> unchanged, then
    /// <c>[$-F400]h:mm:ss AM/PM</c> — the system time modifier beside the pattern §15 rule 2 expands
    /// it to — on <c>44927.75</c>, the same 18:00 serial <c>NUM/locale-lcid</c> <c>A11</c> shows the
    /// bare modifier on.
    /// </summary>
    internal static IReadOnlyList<NumFixtureCell> SystemTimeCells { get; } =
    [
        .. LocaleLcidCells,
        NumFixtureCell.OfNumber("[$-F400]h:mm:ss AM/PM", 44927.75),
    ];

    /// <summary>The repo-relative path of a probe-tier input's workbook.</summary>
    /// <param name="probe">One of <see cref="ProbeInputs"/>.</param>
    /// <returns>The path, forward-slashed.</returns>
    internal static string ProbeInputPath(string probe) => ProbeInputRoot + "/" + probe + "/" + InputFileName;

    /// <summary>Builds a probe-tier input's <c>input.xlsx</c>.</summary>
    /// <param name="probe">One of <see cref="ProbeInputs"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] BuildProbeInput(string probe) => probe switch
    {
        PadWidthProbe => GridPackage(
            PadWidthCells,
            PadWidthFonts,
            [new NumProbeColumn(1, PadWidthColumnWidth), new NumProbeColumn(2, PadWidthColumnWidth)]),
        FractionTiesProbe => Package(FractionTieCells),
        CondNoMatchProbe => GridPackage(
            CondNoMatchCells,
            [PadWidthFonts[0]],
            [.. CondNoMatchColumnWidths.Select(static (width, index) => new NumProbeColumn(index + 1, width))]),
        ErrorOneCharProbe => ValuePackage(HashFillCells, OneCharacterColumnWidth),
        TextSectionsProbe => ValuePackage(TextSectionCells),
        DoubleFillProbe => Package(DoubleFillCells, columnWidth: FillSkipColumnWidth),
        SystemTimeProbe => Package(SystemTimeCells),
        _ => throw new ArgumentOutOfRangeException(
            nameof(probe),
            probe,
            "Not an FS-02 probe-tier input this generator produces."),
    };

    private static List<NumProbeCell> BuildPadWidthCells()
    {
        // Column A: the `??.??` family on 1.5. Column B: the `# ??/??` family on 0.5. Row by row —
        // the pads, two pads a side, the unpadded control, the digit-width reference.
        (string Decimal, string Fraction)[] rows =
        [
            ("??.??", "# ??/??"),
            ("???.???", "# ???/???"),
            ("0.0", "# ?/?"),
            ("00.0", "# 00/00"),
        ];

        var cells = new List<NumProbeCell>(rows.Length * PadWidthFonts.Count * 2);
        for (int font = 0; font < PadWidthFonts.Count; font++)
        {
            for (int index = 0; index < rows.Length; index++)
            {
                int row = (font * rows.Length) + index + 1;
                cells.Add(new NumProbeCell(1, row, NumFixtureCell.OfNumber(rows[index].Decimal, 1.5), font));
                cells.Add(new NumProbeCell(2, row, NumFixtureCell.OfNumber(rows[index].Fraction, 0.5), font));
            }
        }

        return cells;
    }

    private static List<NumProbeCell> BuildCondNoMatchCells()
    {
        const string noMatch = "[<5]\"low\";[<10]\"mid\"";
        NumFixtureCell[] rows =
        [
            NumFixtureCell.OfNumber(noMatch, 12),
            NumFixtureCell.OfNumber("0.00", 1234.567),
            NumFixtureCell.OfNumber(noMatch, 3),
        ];

        var cells = new List<NumProbeCell>(rows.Length * CondNoMatchColumnWidths.Count);
        for (int index = 0; index < rows.Length; index++)
        {
            for (int column = 1; column <= CondNoMatchColumnWidths.Count; column++)
            {
                cells.Add(new NumProbeCell(column, index + 1, rows[index]));
            }
        }

        return cells;
    }

    /// <summary>
    /// The six-part package for a probe input laid out as a grid: several columns, each with its
    /// own width, several fonts, and one <c>cellXfs</c> entry per distinct (code, font) pair.
    /// </summary>
    /// <remarks>
    /// The two fixture writer families each key the styles part by code alone and put every cell in
    /// column A under one font, which is what every committed <c>NUM/*</c> workbook is and what
    /// <c>spec/excel-verdicts.json</c> hash-pins. This writer is deliberately separate rather than a
    /// parameter on those, so the fixtures' bytes cannot move when a probe input needs a shape they
    /// do not.
    /// </remarks>
    private static byte[] GridPackage(
        IReadOnlyList<NumProbeCell> cells,
        IReadOnlyList<string> fonts,
        IReadOnlyList<NumProbeColumn> columns)
    {
        NumProbeCell[] ordered = [.. cells.OrderBy(static cell => cell.Row).ThenBy(static cell => cell.Column)];
        IReadOnlyList<string> codes = DistinctCodes([.. ordered.Select(static cell => cell.Cell)]);
        IReadOnlyList<(int Code, int Font)> xfs = DistinctStyles(ordered, codes);

        return ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(date1904: false)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", GridStyles(codes, fonts, xfs)),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", GridSheet(ordered, codes, xfs, columns)));
    }

    /// <summary>
    /// The distinct (code index, font index) pairs of a grid, in first-appearance order — one
    /// <c>cellXfs</c> entry each.
    /// </summary>
    private static List<(int Code, int Font)> DistinctStyles(
        IReadOnlyList<NumProbeCell> ordered,
        IReadOnlyList<string> codes)
    {
        var styles = new List<(int Code, int Font)>();
        foreach (NumProbeCell cell in ordered)
        {
            (int, int) style = (StyleIndex(codes, cell.Cell.Code), cell.Font);
            if (!styles.Contains(style))
            {
                styles.Add(style);
            }
        }

        return styles;
    }

    /// <summary>The <c>cellXfs</c> index a grid cell's (code, font) pair landed on.</summary>
    private static int GridStyleIndex(
        IReadOnlyList<(int Code, int Font)> xfs,
        IReadOnlyList<string> codes,
        NumProbeCell cell)
    {
        (int, int) style = (StyleIndex(codes, cell.Cell.Code), cell.Font);
        for (int index = 0; index < xfs.Count; index++)
        {
            if (xfs[index] == style)
            {
                return index;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(cell), cell, "Not a (code, font) pair of this grid.");
    }

    private static string GridStyles(
        IReadOnlyList<string> codes,
        IReadOnlyList<string> fonts,
        IReadOnlyList<(int Code, int Font)> xfs)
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

        // The one element the fixture writers never vary: every font is 11 pt, so the only thing
        // that differs between two fonts here is the face — which is OPEN-1's whole variable.
        xml.Append(CultureInfo.InvariantCulture, $"""<fonts count="{fonts.Count}">""");
        foreach (string font in fonts)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<font><sz val="11"/><name val="{Escape(font)}"/></font>""");
        }

        xml.Append("</fonts>");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{xfs.Count}">""");
        foreach ((int code, int font) in xfs)
        {
            // applyFont only where the entry departs from the Normal style's font, the way the
            // fixture writers' entries — all on fontId 0 — carry no applyFont at all.
            string applyFont = font == 0 ? string.Empty : " applyFont=\"1\"";
            xml.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{FirstCustomNumberFormatId + code}" fontId="{font}" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"{applyFont}/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    private static string GridSheet(
        IReadOnlyList<NumProbeCell> ordered,
        IReadOnlyList<string> codes,
        IReadOnlyList<(int Code, int Font)> xfs,
        IReadOnlyList<NumProbeColumn> columns)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\">");

        // One `col` per declared column, in column order; CT_Worksheet puts `cols` before
        // `sheetData`, exactly as the fixtures' single-column element sits.
        xml.Append("<cols>");
        foreach (NumProbeColumn column in columns.OrderBy(static column => column.Column))
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<col min="{column.Column}" max="{column.Column}" width="{column.Width.ToString("R", CultureInfo.InvariantCulture)}" customWidth="1"/>""");
        }

        xml.Append("</cols><sheetData>");

        int currentRow = 0;
        foreach (NumProbeCell cell in ordered)
        {
            if (cell.Row != currentRow)
            {
                if (currentRow != 0)
                {
                    xml.Append("</row>");
                }

                currentRow = cell.Row;
                xml.Append(CultureInfo.InvariantCulture, $"""<row r="{currentRow}">""");
            }

            string body = cell.Cell.Body();
            xml.Append(CultureInfo.InvariantCulture, $"""<c r="{cell.Reference}" s="{GridStyleIndex(xfs, codes, cell)}"{cell.Cell.TypeAttribute}""");
            xml.Append(body.Length == 0 ? "/>" : ">" + body + "</c>");
        }

        if (currentRow != 0)
        {
            xml.Append("</row>");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }
}

/// <summary>One column of a grid-shaped probe input and the width it declares.</summary>
/// <param name="Column">The 1-based column index (1 is <c>A</c>).</param>
/// <param name="Width">The <c>col/@width</c>, in multiples of the Normal font's maximum digit width.</param>
internal sealed record NumProbeColumn(int Column, double Width);

/// <summary>One cell of a grid-shaped probe input: where it sits, what it carries, which font.</summary>
/// <param name="Column">The 1-based column index (1 is <c>A</c>); at most 26.</param>
/// <param name="Row">The 1-based row.</param>
/// <param name="Cell">The format code and value, as a fixture cell spells them.</param>
/// <param name="Font">The index into the workbook's font list; 0 is the Normal style's font.</param>
internal sealed record NumProbeCell(int Column, int Row, NumFixtureCell Cell, int Font = 0)
{
    /// <summary>The <c>A1</c>-style reference.</summary>
    internal string Reference => Column is >= 1 and <= 26
        ? ((char)('A' + Column - 1)).ToString() + Row.ToString(CultureInfo.InvariantCulture)
        : throw new ArgumentOutOfRangeException(nameof(Column), Column, "A grid probe input stays within columns A–Z.");
}
