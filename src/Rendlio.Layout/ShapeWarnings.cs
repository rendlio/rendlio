using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One row of FS-19's Warning-codes table, as plain data.
/// </summary>
/// <remarks>
/// The shape <see cref="LayoutWarning"/> takes, and for the same reasons: severity rides in the row
/// because <see cref="ReportBuilder.Warn"/> takes it and FS-19's table is where it is decided, and
/// the type is internal because every emitter of a W42xx code is a sibling FS-19 child inside this
/// assembly. What leaves the assembly is <see cref="ShapeWarnings.Messages"/>.
/// </remarks>
/// <param name="Code">The W42xx code.</param>
/// <param name="Severity">The severity FS-19's table assigns the row.</param>
/// <param name="Template">The message template, as a composite format string.</param>
/// <param name="Cadence">How often FS-19's <em>When</em> column says the row may be raised.</param>
internal sealed record ShapeWarning(
    string Code,
    WarningSeverity Severity,
    string Template,
    ShapeWarningCadence Cadence);

/// <summary>
/// How often FS-19's Warning-codes table says one of its rows may be raised — the <em>When</em>
/// column's cadence, as data.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read off the column, not decided here.</b> FS-19's table states a cadence for most of its
/// rows ("per frame", "once per sheet") and states none for the rest; its Warning-codes section
/// resolves the silence — a row that states no cadence carries an <c>{objectId}</c> and is raised at
/// the object its sentence names, which inside a group is the <em>member</em>. So the column has
/// three values and this enum has three members, and <c>Fs19WarningTableTests</c> parses the column
/// and compares.
/// </para>
/// <para>
/// <b>It is load-bearing for one caller.</b> <c>ShapeFramePainter</c> plans an anchored frame and
/// walks every shape inside it, so a group holding two shadowed members reaches §6's rule twice; the
/// cadence is what turns the second reach into no second row. Without it "once per frame — not once
/// per effect" is true of a bare shape and false of a group, which is the one case FS-19 §6's
/// sentence exists to cover.
/// </para>
/// </remarks>
internal enum ShapeWarningCadence
{
    /// <summary>
    /// Once for the anchored frame, however many shapes inside it fire the rule. The first firing's
    /// arguments are the ones reported, which is FS-09 §6's own rule for a <c>detail</c>.
    /// </summary>
    PerFrame,

    /// <summary>
    /// Once for each object the sentence names — a frame, or a member inside one. Every row in this
    /// class carries an <c>{objectId}</c>, which is what makes the second row a different sentence
    /// rather than a repeat of the first.
    /// </summary>
    PerObject,

    /// <summary>Once for the sheet, carrying a count of the frames it is about.</summary>
    PerSheet,
}

/// <summary>
/// The FS-19 warning table: every code the drawing-shapes module owns, with the wording FS-19
/// publishes for it. FS-19 owns <b>W4201–W4299</b>, the third partition of FS-00 §8's
/// <c>W4xxx</c> row (FS-05 has W4001–W4099 and FS-01 W4101–W4199).
/// </summary>
/// <remarks>
/// <para><b>Registered before anything raises one, and that is deliberate.</b> RE-1228 is FS-19's
/// spec-and-fixtures phase: it writes the module, the registry rows and the five fixtures, and
/// renders nothing. The table lands with the text rather than with the first emitter because
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner — so "these
/// sixteen codes collide with neither FS-05's nor FS-01's half of the W4xxx range" is a claim only
/// a registered table can be held to, and holding it now is what stops a later child discovering the
/// collision at composition time in whichever run happens to compose both tables first. The
/// rendering children of this front therefore <em>emit</em> these codes; they do not re-register
/// them.</para>
/// <para><b>In-module rather than a leaf's row list</b>, the shape <see cref="LayoutWarnings"/>
/// already takes: this project references <c>Rendlio.Report</c>, so the table is built here.</para>
/// <para><b>Templates are the FS text verbatim.</b> The only mechanical change is the placeholder
/// spelling: FS-19 writes named holes (<c>{preset}</c>, <c>{count}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order. Nothing else is reworded — <c>Fs19WarningTableTests</c> compares every row against FS-19's
/// own table, in FS order, in both directions.</para>
/// </remarks>
public static class ShapeWarnings
{
    /// <summary>§2.1: a preset geometry of a name the standard does not know; nothing drawn in its outline.</summary>
    public const string PresetNotImplemented = "W4201";

    /// <summary>§4: a gradient fill banded into strips.</summary>
    public const string GradientBanded = "W4202";

    /// <summary>§4.1: a pattern fill of a name the format does not have, painted flat.</summary>
    public const string PatternTextureNotDrawn = "W4203";

    /// <summary>§4: an <c>a:blipFill</c>; nothing painted at M1.</summary>
    public const string PictureFillNotRendered = "W4204";

    /// <summary>§6: an effect without a rule, <c>a:scene3d</c>, <c>a:sp3d</c>, or what an effect makes of a text.</summary>
    public const string EffectsNotRendered = "W4205";

    /// <summary>§5.1: an <c>a:prstDash/@val</c> that is none of the eleven the schema lists.</summary>
    public const string DashPresetUnknown = "W4206";

    /// <summary>§5.2: an arrowhead approximation the section names in the detail.</summary>
    /// <remarks>
    /// The detail carries the arm because one sentence cannot cover both. §5.2 fits
    /// <c>triangle</c>, <c>stealth</c>, <c>diamond</c> and <c>oval</c> exactly — residual zero over
    /// 144 cells — so for those four the deviation is the head's outline and not its size; it
    /// deliberately gives <c>arrow</c> no rule, so that one is approximated on the size as well.
    /// </remarks>
    public const string ArrowheadApproximated = "W4207";

    /// <summary>§7.5: shape text emitted as glyph outlines, once per sheet with a count.</summary>
    public const string ShapeRunsOutlined = "W4208";

    /// <summary>§7.2–§7.5: a text approximation the section names in the detail.</summary>
    public const string TextApproximated = "W4209";

    /// <summary>§2.3 rule 7: a guide that cannot be evaluated; the shape refuses.</summary>
    public const string GeometryNotEvaluable = "W4210";

    /// <summary>§9.1: a frame this module cannot place; skipped.</summary>
    public const string FrameSkipped = "W4211";

    /// <summary>§10.1: frames cut by a page break, once per sheet with a count.</summary>
    public const string FrameCutByPageBreak = "W4212";

    /// <summary>§10.1: a frame the title band repeats, drawn once per page it reaches.</summary>
    public const string FrameOverTitleBand = "W4213";

    /// <summary>§10.1: a frame past the print area, clipped to the page's content block.</summary>
    public const string FramePastPrintArea = "W4214";

    /// <summary>
    /// §5: a stroke approximation — a compound or inset-aligned line drawn as one centred stroke.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="TextApproximated"/> because a line deviation is not a text one: the
    /// shape it is about need carry no text body at all, and the census counts 280 <c>@cmpd</c>
    /// attributes, so a shared "Text in …" wording would be a false sentence on a hot path — in the
    /// one place FS-00 §3 R2 requires the deviation be stated truthfully.
    /// </remarks>
    public const string LineApproximated = "W4215";

    /// <summary>§3: a transform approximation. Nothing raises it since §3's order is measured at every angle.</summary>
    /// <remarks>Split from <see cref="TextApproximated"/> for <see cref="LineApproximated"/>'s reason.</remarks>
    public const string TransformApproximated = "W4216";

    /// <summary>Every row of FS-19's Warning-codes table, in the order that table lists them.</summary>
    internal static IReadOnlyList<ShapeWarning> Rows { get; } =
    [
        new(
            PresetNotImplemented,
            WarningSeverity.Warn,
            "Shape preset '{0}' not implemented; outline not drawn",
            ShapeWarningCadence.PerFrame),
        new(
            GradientBanded,
            WarningSeverity.Info,
            "Gradient fill banded into strips; strips: {0}",
            ShapeWarningCadence.PerFrame),
        new(
            PatternTextureNotDrawn,
            WarningSeverity.Info,
            "Pattern '{0}' is none of the format; its foreground colour is painted flat",
            ShapeWarningCadence.PerFrame),
        new(
            PictureFillNotRendered,
            WarningSeverity.Warn,
            "Picture fill not rendered; shape drawn without it",
            ShapeWarningCadence.PerFrame),
        new(
            EffectsNotRendered,
            WarningSeverity.Info,
            "Shape effects or 3-D not rendered in full",
            ShapeWarningCadence.PerFrame),
        new(
            DashPresetUnknown,
            WarningSeverity.Info,
            "Dash preset '{0}' is not a known one; line drawn continuous",
            ShapeWarningCadence.PerFrame),
        new(
            ArrowheadApproximated,
            WarningSeverity.Info,
            "Arrowhead '{0}' approximated: {1}",
            ShapeWarningCadence.PerFrame),
        new(
            ShapeRunsOutlined,
            WarningSeverity.Info,
            "Text of shapes emitted as outlines; not text-extractable; runs: {0}",
            ShapeWarningCadence.PerSheet),
        new(
            TextApproximated,
            WarningSeverity.Info,
            "Text in '{0}' approximated: {1}",
            ShapeWarningCadence.PerObject),
        new(
            GeometryNotEvaluable,
            WarningSeverity.Warn,
            "Custom geometry in '{0}' could not be evaluated: {1}",
            ShapeWarningCadence.PerObject),
        new(
            FrameSkipped,
            WarningSeverity.Warn,
            "Drawing frame '{0}' skipped: {1}",
            ShapeWarningCadence.PerObject),
        new(
            FrameCutByPageBreak,
            WarningSeverity.Info,
            "Drawing frames cut by a page break; drawn clipped per page; frames: {0}",
            ShapeWarningCadence.PerSheet),
        new(
            FrameOverTitleBand,
            WarningSeverity.Info,
            "Drawing frame '{0}' repeated with its title band; drawn once per page it reaches",
            ShapeWarningCadence.PerFrame),
        new(
            FramePastPrintArea,
            WarningSeverity.Info,
            "Drawing frame '{0}' past the print area drawn clipped to the page's content block",
            ShapeWarningCadence.PerFrame),
        new(
            LineApproximated,
            WarningSeverity.Info,
            "Line of '{0}' approximated: {1}",
            ShapeWarningCadence.PerObject),
        new(
            TransformApproximated,
            WarningSeverity.Info,
            "Transform of '{0}' approximated: {1}",
            ShapeWarningCadence.PerObject),
    ];

    /// <summary>The FS-19 warning-code table (W42xx), built from the rows FS-19 publishes.</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
        Rows.Select(static row => new WarningMessageDefinition(row.Code, row.Template)));

    /// <summary>
    /// The severity FS-19's table assigns a code, as <see cref="ReportBuilder.Warn"/> wants it.
    /// </summary>
    /// <param name="code">A W42xx code.</param>
    /// <returns>The severity from FS-19's own row.</returns>
    /// <exception cref="ArgumentException">The code is not one FS-19 publishes.</exception>
    internal static WarningSeverity Severity(string code) => Row(code).Severity;

    /// <summary>
    /// The cadence FS-19's <em>When</em> column states for a code, as the emitter wants it.
    /// </summary>
    /// <param name="code">A W42xx code.</param>
    /// <returns>The cadence from FS-19's own row.</returns>
    /// <exception cref="ArgumentException">The code is not one FS-19 publishes.</exception>
    internal static ShapeWarningCadence Cadence(string code) => Row(code).Cadence;

    /// <summary>FS-19's row for one code.</summary>
    private static ShapeWarning Row(string code)
    {
        foreach (ShapeWarning row in Rows)
        {
            if (string.Equals(row.Code, code, StringComparison.Ordinal))
            {
                return row;
            }
        }

        throw new ArgumentException(
            $"Warning code '{code}' is not in FS-19's table. FS-00 §8 gives W4201-W4299 to FS-19; "
                + "add the row to FS-19's own Warning-codes table first, then here.",
            nameof(code));
    }
}
