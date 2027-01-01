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
/// <c>c:autoTitleDeleted/@val</c>, and <see langword="false"/> when absent, which
/// <see cref="AutoTitleUnstated"/> then says.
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
/// <c>c:roundedCorners/@val</c> (§4.1), and <see langword="false"/> when absent, which
/// <see cref="RoundedCornersUnstated"/> then says.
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
    /// <summary>
    /// Whether the part has no <c>c:roundedCorners</c>, so that <see cref="RoundedCorners"/> is not the
    /// file's word: what Excel then draws depends on <see cref="LastEditedByExcel2007"/> (FS-05 §4.9).
    /// </summary>
    public bool RoundedCornersUnstated { get; init; }

    /// <summary>
    /// Whether the part states no <c>c:autoTitleDeleted</c>, so that whether the name of its one series stands
    /// over the chart depends on <see cref="LastEditedByExcel2007"/> (FS-05 §4.9).
    /// </summary>
    public bool AutoTitleUnstated { get; init; }

    /// <summary>
    /// Whether the workbook's <c>fileVersion/@lastEdited</c> is <c>4</c> — Excel 2007's own mark, and what
    /// Excel goes by when a chart part leaves an element out (FS-05 §4.9).
    /// </summary>
    public bool LastEditedByExcel2007 { get; init; }

    /// <summary>
    /// Whether the part states a <c>c14:style</c>, as every Excel since 2010 writes beside <c>c:style</c>:
    /// the title's size and the colour of axes and gridlines go by it too (FS-05 §4.9).
    /// </summary>
    public bool StatesStyle2010 { get; init; }

    /// <summary><c>c:style/@val</c>, 1 to 48, or <see langword="null"/> when the part states none.</summary>
    public int? Style { get; init; }

    /// <summary>
    /// Whether every element of the chart states a whole look — a <c>c:spPr</c> with a fill, a line and an
    /// <c>a:effectLst</c>, and for the axes, the legend and labels a whole <c>c:txPr</c> (<see cref="TextProps.IsWhole"/>) —
    /// as an Excel since 2013 writes them. Only then does it know the colours of its chart style again (FS-05 §7.2).
    /// </summary>
    public bool StatesEveryLook { get; init; }

    /// <summary>
    /// Whether a shape of the chart states an effect — a shadow, a glow, a bevel — which nothing here draws.
    /// </summary>
    public bool StatesEffects { get; init; }

    /// <summary>
    /// The image parts its picture fills name, each once, in the order they are met: what the caller opens for
    /// <see cref="ChartRenderContext.Pictures"/>.
    /// </summary>
    public IReadOnlyList<string> PictureParts { get; init; } = [];

    /// <summary>Whether shapes are drawn inside the chart (<c>c:userShapes</c>), which nothing here draws.</summary>
    public bool StatesUserShapes { get; init; }

    /// <summary>
    /// <c>c:showDLblsOverMax/@val</c>, and <see langword="true"/> when absent: whether a value outside the stated ends of
    /// its axis keeps its data label (FS-05 §4.8). Excel writes 0.
    /// </summary>
    public bool LabelsOverMax { get; init; } = true;

    /// <summary>
    /// <c>c16r3:dispNaAsBlank/@val</c>, and <see langword="false"/> when absent: whether a cell of <c>#N/A</c> is an empty
    /// one. Where it is not, a line runs on over it (FS-05 §6).
    /// </summary>
    public bool NotAvailableAsBlank { get; init; }

    /// <summary>The pivot table a pivot chart stands for, and its field buttons; <see langword="null"/> for any other chart.</summary>
    public PivotChart? Pivot { get; init; }

    /// <summary><c>c:view3D/c:rotY/@val</c> in degrees, or <see langword="null"/>: where a 3-D pie's first slice starts.</summary>
    public double? RotationY { get; init; }

    /// <summary>
    /// <c>c:plotVisOnly/@val</c>: cells in hidden rows and columns are left out of the points. That is so where
    /// the element is absent.
    /// </summary>
    public bool PlotsVisibleOnly { get; init; } = true;

    /// <summary>
    /// Whether the chart is one of a pivot table (<c>c:pivotSource</c>): its points are the table's, without the
    /// grand totals that stand among the cells it names.
    /// </summary>
    public bool IsOfPivotTable { get; init; }
}
