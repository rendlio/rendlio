using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// What a DrawingML text body states about its text, for FS-05 §7's "overridable by
/// <c>c:txPr</c>/<c>c:title/c:tx/c:rich</c> run properties".
/// </summary>
/// <remarks>
/// Every member is nullable and null means <b>the file said nothing</b> — §7's defaults (title
/// 18 pt, labels 10 pt, theme minor latin, dk1) are the renderer's to apply, and a
/// model that applied them here could not tell a file that asked for 10 pt from one that asked
/// for nothing.
/// </remarks>
/// <param name="Family">
/// <c>a:latin/@typeface</c>, verbatim. The theme's major/minor substitution of FS-01 §6.4 is not
/// applied: a typeface of <c>+mn-lt</c> is what the file wrote, and resolving it needs the theme
/// at the point where §7's default would also apply.
/// </param>
/// <param name="SizePt">
/// <c>@sz</c> in <b>points</b> (FS-00 §6), converted from the attribute's hundredths of a point.
/// </param>
/// <param name="Bold"><c>@b</c>, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="Italic"><c>@i</c>, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="Color">
/// The text fill's colour, resolved through FS-01 §6.7.2, or <see langword="null"/> when the body
/// states none this module has a reading for.
/// </param>
/// <param name="RotationDeg">
/// <c>a:bodyPr/@rot</c> in <b>degrees</b>, converted from the attribute's 60 000ths of a degree,
/// or <see langword="null"/> when absent. A <see cref="double"/> rather than an integer because
/// <c>ST_Angle</c> admits a fraction of a degree and rounding one here would be a silent
/// approximation of exactly the value §10's W4010 exists to report.
/// </param>
/// <param name="UnappliedTransforms">
/// As <see cref="FillStyle.UnappliedTransforms"/>, for <paramref name="Color"/>.
/// </param>
/// <param name="SubstitutedSystemColor">
/// As <see cref="FillStyle.SubstitutedSystemColor"/>, for <paramref name="Color"/>.
/// </param>
public sealed record TextProps(
    string? Family,
    double? SizePt,
    bool? Bold,
    bool? Italic,
    Rgba? Color,
    double? RotationDeg,
    bool UnappliedTransforms,
    bool SubstitutedSystemColor)
{
    /// <summary>
    /// Whether the text states a look that is not drawn — a line under or through it, capitals, raised or
    /// lowered letters, spacing between them, an outline or a fill of several colours — or
    /// <see langword="null"/> when it says nothing about any of them.
    /// </summary>
    public bool? Decorated { get; init; }

    /// <summary>
    /// <c>@kern</c>, in points: the smallest size whose pairs of letters are kerned, 0 for none, or
    /// <see langword="null"/> when nothing states it.
    /// </summary>
    public double? KerningPt { get; init; }

    /// <summary>
    /// Whether a <c>c:txPr</c> states all that Excel writes there and looks for in black and white (FS-05 §7.2): the
    /// size, the kerning, a fill and the three typefaces, and how the text lies in its box.
    /// </summary>
    public bool IsWhole { get; init; }
}

/// <summary>
/// One <c>a:r</c> of a chart's rich text — the text, and what the run's own <c>a:rPr</c> states.
/// </summary>
/// <remarks>
/// <b>Not <c>Rendlio.Model.RichRun</c>, deliberately.</b> That record's properties are FS-01 §5's
/// SpreadsheetML <c>rPr</c> vocabulary — <c>UnderlineKind</c>, <c>VertAlignKind</c>,
/// <c>FontScheme</c> — and DrawingML spells the same concepts differently (<c>u="sng"</c> against
/// <c>val="single"</c>, <c>baseline</c> against <c>vertAlign</c>). Carrying an <c>a:rPr</c> in it
/// would mean inventing a mapping between two vocabularies no FS section states, which is the one
/// thing CONTRIBUTING.md's hard rule forbids outright. So a chart's runs carry
/// <see cref="TextProps"/> — the properties FS-05 §7 actually names — and the two record types
/// stay apart because the two formats are.
/// </remarks>
/// <param name="Text">
/// The run's characters, as <c>a:t</c> states them. Concatenated across the <c>a:t</c> children of
/// one <c>a:r</c>, which is one run however the file splits its text nodes.
/// </param>
/// <param name="Props">
/// The run's <c>a:rPr</c>, or <see langword="null"/> when it carries none — a run that overrides
/// nothing, which §7's defaults then reach in full.
/// </param>
public sealed record ChartTextRun(string Text, TextProps? Props)
{
    /// <summary>
    /// Whether the run's paragraph states an <c>a:pPr/a:defRPr</c>, whose properties
    /// <see cref="Props"/> then already carries under the run's own.
    /// </summary>
    /// <remarks>
    /// The element decides more than its attributes: a title whose paragraph has one, even an empty
    /// one, takes the chart's title look for what it does not state, and one without takes DrawingML's
    /// own defaults — Arial, 18 pt, regular (measured, FS-05 §7).
    /// </remarks>
    public bool HasParagraphDefaults { get; init; }

    /// <summary>
    /// The <c>@type</c> of an <c>a:fld</c> — <c>VALUE</c>, <c>CELLRANGE</c>, … — whose text a data label puts
    /// together itself, or <see langword="null"/> for an ordinary run.
    /// </summary>
    public string? Field { get; init; }

    /// <summary>
    /// The cells that a <c>CELLREF</c> field shows, with the copy of what they show out of the label's
    /// <c>c15:dlblFieldTable</c>, or <see langword="null"/> for another run and for a field that is not in that table.
    /// </summary>
    public DataRef? Cells { get; init; }

    /// <summary>The <c>@id</c> of an <c>a:fld</c>, which that table names it by.</summary>
    internal string? FieldId { get; init; }
}

/// <summary>
/// A <c>c:title</c>, at chart level or on an axis (FS-05 §4.2, §5).
/// </summary>
/// <param name="Runs">
/// The runs of <c>c:tx/c:rich</c> in document order, flattened across paragraphs, or
/// <see langword="null"/> when the title states no rich text at all. <b>Null is not the same as
/// empty</b>: null is §4.2's automatic title, whose text the renderer composes from the single
/// series' name, and an empty list is a <c>c:rich</c> that the file wrote with no runs in it.
/// A new paragraph and an <c>a:br</c> are a run of one line break.
/// </param>
/// <param name="Overlay">
/// <c>c:overlay/@val</c>, and <see langword="false"/> when the element is absent, which
/// <see cref="OverlayUnstated"/> then says.
/// </param>
/// <param name="Layout">
/// <c>c:layout/c:manualLayout</c> on the title itself — where it stands (§4.5) — or <see langword="null"/>.
/// </param>
/// <param name="TxPr">
/// <c>c:txPr</c> on the title — the body-level text properties, distinct from the per-run ones in
/// <paramref name="Runs"/> — or <see langword="null"/> when absent.
/// </param>
public sealed record ChartTitle(
    IReadOnlyList<ChartTextRun>? Runs,
    bool Overlay,
    ManualLayout? Layout,
    TextProps? TxPr)
{
    /// <summary>
    /// Whether the title has no <c>c:overlay</c>, so that <see cref="Overlay"/> is not the file's word
    /// (FS-05 §4.9).
    /// </summary>
    public bool OverlayUnstated { get; init; }

    /// <summary>
    /// The turn the title states, in degrees clockwise: <c>a:bodyPr/@rot</c> with what <c>@vert</c> adds to it,
    /// <see cref="double.NaN"/> for letters set one under another, and <see langword="null"/> for none.
    /// </summary>
    public double? TurnDeg { get; init; }

    /// <summary><c>c:spPr</c>'s fill, or <see langword="null"/> — a title has none by default.</summary>
    public FillStyle? Fill { get; init; }

    /// <summary><c>c:spPr/a:ln</c>, or <see langword="null"/> — and no border by default.</summary>
    public LineStyle? Line { get; init; }

    /// <summary><c>c:tx/c:strRef/c:f</c>, the cell the text was taken from, or <see langword="null"/>.</summary>
    public string? Reference { get; init; }

    /// <summary>
    /// The runs to draw, or <see langword="null"/> for a title that states no text, whose words Excel chooses. A text
    /// without a letter is drawn as one blank: it keeps the room of its line (FS-05 §4.9).
    /// </summary>
    internal IReadOnlyList<ChartTextRun>? WrittenRuns =>
        Runs is null || Runs.Any(static run => run.Text.Length > 0)
            ? Runs
            : [(Runs is [var first, ..] ? first : new ChartTextRun(string.Empty, null) { HasParagraphDefaults = true }) with { Text = " " }];
}
