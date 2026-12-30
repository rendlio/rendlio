namespace Rendlio.Charts;

/// <summary>
/// <c>c:dispBlanksAs</c> — what FS-05 §6 does with a blank point.
/// </summary>
public enum DisplayBlanks
{
    /// <summary>A token outside the three §6 names. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary>The point is omitted: polylines break into runs, bar slots are empty.</summary>
    Gap,

    /// <summary>Zero is substituted for the blank.</summary>
    Zero,

    /// <summary>A straight segment connects the numeric neighbours (line/scatter only).</summary>
    Span,
}

/// <summary>
/// One ChartML part as FS-05 §1 lists its structure: <c>c:chartSpace</c>, its <c>c:chart</c>, and
/// the two style elements the chart area itself carries.
/// </summary>
/// <remarks>
/// <para><b>What the file states, never what the renderer will do with it.</b> Every member is
/// nullable or defaulted-to-absent, and <b>no FS-05 default is applied here</b>: a chart with no
/// <c>c:legend</c> carries <see cref="Legend"/> null rather than §4.3's "position r, overlay 0",
/// and a <c>c:barChart</c> with no <c>c:gapWidth</c> carries null rather than §3.1's 150. The
/// renderer owns the defaults because the renderer is where FS-05 states them, and a model that
/// applied them could not tell "the file said 150" from "the file said nothing" — and 150 is what
/// §3.1's default for the second case was measured to be, alongside an absent <c>c:overlap</c>
/// resolving to 0 (the unpublished oracle-probe record FS-05-open-1-13 §4). It is the same rule
/// <c>Rendlio.Ooxml.DrawingFrame</c> follows for an anchor.</para>
/// <para><b>Enumerations carry an <c>Unknown</c> arm rather than dropping the element.</b> Every
/// rule FS-05 states over these tokens branches on a named value against everything else — §3.1's
/// "grouping clustered or absent", §12's "stacked or percentStacked", §4.3's legend positions —
/// so <c>Unknown</c> is exactly the "everything else" those rules already have a reading for, and
/// a member left absent could not be told from an element the file never wrote. What a token
/// outside FS-05's vocabulary owes the compat report is <b>FS-05 Open 16</b>; nothing is reported
/// for one at this milestone, because nothing is rendered from it either.</para>
/// <para><b>Two runs over one part produce equal models</b> (FS-00 §3 R4). Every member is an
/// immutable record, a list built in document order, or a value type; nothing here is a hash set
/// or a dictionary whose enumeration order would be an implementation detail.</para>
/// </remarks>
/// <param name="PartName">
/// The OPC part name this model was read from — the key <c>Rendlio.Ooxml.DrawingFrame.ChartPartName</c>
/// carries, and the <c>objectId</c> FS-09 §2 gives a chart-level report entry.
/// </param>
/// <param name="AreaFill">
/// <c>c:chartSpace/c:spPr</c>'s fill (FS-05 §4.1's chart-area fill), or <see langword="null"/>
/// when the part states none.
/// </param>
/// <param name="AreaLine">
/// <c>c:chartSpace/c:spPr/a:ln</c> (§4.1's chart border), or <see langword="null"/> when absent.
/// </param>
/// <param name="TxPr">
/// <c>c:chartSpace/c:txPr</c> — the chart-wide text defaults §7 lets a file override, or
/// <see langword="null"/> when absent.
/// </param>
/// <param name="Title">
/// <c>c:chart/c:title</c>, or <see langword="null"/> when the element is absent. §4.2's automatic
/// title is the renderer's to compose: absent here means the element was absent, not that no
/// title will be drawn.
/// </param>
/// <param name="AutoTitleDeleted">
/// <c>c:autoTitleDeleted/@val</c>, defaulting to <see langword="false"/> when the element is
/// absent — which is the schema's own default and the value §4.2's rule is written against.
/// </param>
/// <param name="PlotArea">The <c>c:plotArea</c>, never null: §1 makes it the chart's content.</param>
/// <param name="Legend"><c>c:legend</c>, or <see langword="null"/> when the chart declares none.</param>
/// <param name="DispBlanksAs">
/// <c>c:dispBlanksAs/@val</c>, or <see langword="null"/> when the element is absent — §6's default
/// <c>gap</c> is the renderer's to apply.
/// </param>
/// <param name="HasStylePart">
/// Whether the part's own relationships reach a chart style or colour-style part
/// (<c>chartStyleN.xml</c>, <c>colorsN.xml</c>). §1 ignores those parts at M1S and §7's W4018 is
/// the sentence they earn, so what the model carries is their presence and not their content.
/// </param>
/// <param name="RoundedCorners">
/// <c>c:roundedCorners/@val</c>, defaulting to <see langword="false"/> when absent. §4.1 renders
/// the chart area square whatever it says and reports the deviation; the flag is here so that
/// report can be made from the model rather than from a second read.
/// </param>
public sealed record ChartSpace(
    string PartName,
    FillStyle? AreaFill,
    LineStyle? AreaLine,
    TextProps? TxPr,
    ChartTitle? Title,
    bool AutoTitleDeleted,
    PlotArea PlotArea,
    ChartLegend? Legend,
    DisplayBlanks? DispBlanksAs,
    bool HasStylePart,
    bool RoundedCorners)
{
    /// <summary>Whether the part carries a <c>c:roundedCorners</c> at all.</summary>
    /// <remarks>
    /// An absent element is not a <c>false</c> one: desktop Excel rounds a chart that leaves it out,
    /// unless Excel 2007 wrote the part (FS-05 §4.9).
    /// </remarks>
    public bool StatesRoundedCorners { get; init; }

    /// <summary>
    /// Whether the part carries a <c>c:lang</c>, which every version of Excel writes and other writers
    /// rarely do — FS-05 §4.9's evidence that Excel itself wrote the chart.
    /// </summary>
    public bool StatesLanguage { get; init; }
}
