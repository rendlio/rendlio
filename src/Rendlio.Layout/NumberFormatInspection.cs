using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-09 §5's fourth diagnose pass: FS-02's format-code diagnostics over the style table's codes,
/// once per code, with no cell formatted and no page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a diagnose owes these</b> (RE-1458, FS-09 §5, FS-09 OPEN-6). FS-02's
/// <c>DiagnosticKind</c> members that carry a status are decided while a code is
/// <em>compiled</em> — a CJK era modifier, a Thai calendar modifier, a bracketed modifier the
/// grammar does not recognise — so <c>F-NUM-cjk-era</c>, <c>F-NUM-thai-calendar</c> and
/// <c>F-NUM-lang-modifier</c> are facts about <c>styles.xml</c> and not about any cell's value.
/// They were nonetheless reachable only from a conversion, which meant a workbook whose only
/// unsupported construct was a format code exited 2 from <c>convert</c> and 0 from <c>diagnose</c>:
/// FS-09 §4 gives exit 2 one meaning, "this file contains content Rendlio Sheets would not fully
/// render", and two verdicts for one file is the silence FS-00 §7 calls a defect.
/// </para>
/// <para>
/// <b>It is the conversion's own seam, asked a question with no cell in it.</b>
/// <c>CellDisplayFormatter</c> is FS-03 §8's adapter onto FS-02 and already publishes a compiled
/// program's diagnostics exactly once per distinct code per run (FS-02 §5's "Caching vs
/// diagnostics"); what this front adds is the <em>set</em> of codes to compile when no cell pass will
/// supply them. So the mapping from a <c>DiagnosticKind</c> to a <c>Features.*</c> id is written
/// once, in the switch FS-02 §1 asks for, and a member that grows a status is a hard failure on both
/// paths rather than on one.
/// </para>
/// <para>
/// <b>What it cannot report, and why that is right.</b> A diagnostic that belongs to an
/// <em>occurrence</em> — FS-02's reading of a particular value under a particular code — is not
/// reachable without a cell, and this pass does not invent one. <c>F-NUM-locale</c> reaches the
/// report from either side, because <c>LocaleHighBitsStripped</c> and <c>SystemFormatExpanded</c> are
/// compile-time facts; anything FS-02 attributes to a value stays a conversion's.
/// </para>
/// <para>
/// <b>Privacy (ENG-12, FS-09 §5).</b> FS-02's templates interpolate the format code's own
/// characters — a modifier a producer wrote into <c>styles.xml</c> — which is the markup-token class
/// §5 admits and not a cell's value. No cell is read on this path at all: the input is the style
/// table.
/// </para>
/// </remarks>
public static class NumberFormatInspection
{
    /// <summary>
    /// Compiles every format code the style table can hand a cell and publishes FS-02's
    /// compile-time diagnostics for each.
    /// </summary>
    /// <param name="styles">The workbook's style table — <c>cellXfs</c> and its <c>numFmts</c>.</param>
    /// <param name="culture">The run's culture (FS-02 §15.4's snapshot).</param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <param name="report">The run accumulator; FS-02's warnings and occurrences land here.</param>
    /// <param name="location">
    /// Where the entries are attributed — a workbook-level part name, since a run that formats no
    /// cell has no cell to name.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// No <c>regionalProfile</c> parameter, because FS-10 §3 gives <c>diagnose</c> no such row: the
    /// run resolves FS-02 §16's pinned codes, which is the same value <c>WorkbookLoading.Load</c> was
    /// handed for this run's style read, so the code this pass compiles is the code that read
    /// reported.
    /// </remarks>
    public static void Classify(
        StyleTable styles,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report,
        ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(location);

        new CellDisplayFormatter(styles, culture, dateSystem, report).ClassifyStyleCodes(location);
    }
}
