namespace Rendlio.Layout.Tests;

/// <summary>
/// The fixture-side declaration of one DrawingML frame — what <see cref="ShapeFixtures"/> writes
/// <c>xl/drawings/drawingN.xml</c> from, and what FS-19's later phases assert a parsed model
/// against.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these records exist beside <c>Rendlio.Model</c> rather than inside it.</b> The model's
/// shape records are RE-1162 phase 2's; this phase authors the fixtures the whole programme is
/// built on, and CONTRIBUTING.md's "fixtures before implementation" puts them first. A generator that
/// declared its shapes in the model it is meant to certify would be asserting that a reader agrees
/// with itself. So the declaration is here, in the test project, in terms of the ECMA-376 markup it
/// writes — and when phase 2 lands <c>Rendlio.Model</c>'s shape records, its assertion is that a
/// <em>parse</em> of these committed bytes reproduces these declarations. One declaration, two
/// spellings, and the second one arrives later.
/// </para>
/// <para>
/// <b>Every record here is markup vocabulary, not layout vocabulary.</b> Lengths are EMU because the
/// file states EMU; angles are 60000ths of a degree because <c>@rot</c> is; colours are six hex
/// digits because <c>a:srgbClr/@val</c> is. FS-00 §6's points and sRGB are what the engine converts
/// them to, and nothing in this file does that conversion — a fixture that pre-converted would be
/// asserting the conversion it exists to exercise.
/// </para>
/// </remarks>
internal static class ShapeDeclarations
{
    /// <summary>EMU per point (FS-00 §6).</summary>
    internal const long EmuPerPoint = 12700;

    /// <summary>Sixtieth-thousandths of a degree per degree — the unit of <c>@rot</c>.</summary>
    internal const int RotationUnitsPerDegree = 60000;
}

/// <summary>Which <c>xdr:</c> anchor element places a frame (ECMA-376 Part 1 §20.5.2).</summary>
internal enum ShapeAnchorKind
{
    /// <summary><c>xdr:twoCellAnchor</c> — two cell corners.</summary>
    TwoCell,

    /// <summary><c>xdr:oneCellAnchor</c> — one cell corner and an explicit <c>xdr:ext</c>.</summary>
    OneCell,

    /// <summary><c>xdr:absoluteAnchor</c> — an <c>xdr:pos</c> and an <c>xdr:ext</c>.</summary>
    Absolute,
}

/// <summary>Which content element the anchor holds (ECMA-376 Part 1 §20.5.2's object choices).</summary>
internal enum ShapeFrameElement
{
    /// <summary><c>xdr:sp</c>.</summary>
    Shape,

    /// <summary><c>xdr:cxnSp</c>.</summary>
    Connector,

    /// <summary><c>xdr:grpSp</c>.</summary>
    Group,
}

/// <summary>One corner of a cell anchor: the cell, 1-based, and the offset into it in EMU.</summary>
/// <param name="Col1">The column, 1-based. The markup's <c>xdr:col</c> is this less one.</param>
/// <param name="Row1">The row, 1-based. The markup's <c>xdr:row</c> is this less one.</param>
/// <param name="ColOffsetEmu"><c>xdr:colOff</c>.</param>
/// <param name="RowOffsetEmu"><c>xdr:rowOff</c>.</param>
internal readonly record struct ShapeCorner(int Col1, int Row1, long ColOffsetEmu = 0, long RowOffsetEmu = 0);

/// <summary>A point or a size in EMU — an <c>xdr:pos</c>, an <c>xdr:ext</c>, an <c>a:off</c>.</summary>
/// <param name="XEmu">The horizontal component.</param>
/// <param name="YEmu">The vertical component.</param>
internal readonly record struct ShapeEmu(long XEmu, long YEmu);

/// <summary>Where a frame is anchored, exactly as the markup states it (FS-03 §14).</summary>
/// <param name="Kind">Which anchor element.</param>
/// <param name="From"><c>xdr:from</c>, for a cell anchor.</param>
/// <param name="To"><c>xdr:to</c>, for a two-cell anchor.</param>
/// <param name="Position"><c>xdr:pos</c>, for an absolute anchor.</param>
/// <param name="Extent"><c>xdr:ext</c>, for a one-cell or absolute anchor.</param>
/// <param name="PrintsWithSheet">
/// <c>xdr:clientData/@fPrintsWithSheet</c>. <see langword="true"/> writes no attribute — the
/// schema's default is <c>true</c>, and a fixture that stated the default everywhere could not tell
/// a reader that honours the attribute from one that honours only its presence.
/// </param>
internal sealed record ShapeAnchor(
    ShapeAnchorKind Kind,
    ShapeCorner? From = null,
    ShapeCorner? To = null,
    ShapeEmu? Position = null,
    ShapeEmu? Extent = null,
    bool PrintsWithSheet = true)
{
    /// <summary>A two-cell anchor between two cell corners.</summary>
    /// <param name="fromCol1">The from-corner's column, 1-based.</param>
    /// <param name="fromRow1">The from-corner's row, 1-based.</param>
    /// <param name="toCol1">The to-corner's column, 1-based.</param>
    /// <param name="toRow1">The to-corner's row, 1-based.</param>
    /// <returns>The anchor.</returns>
    internal static ShapeAnchor TwoCell(int fromCol1, int fromRow1, int toCol1, int toRow1) => new(
        ShapeAnchorKind.TwoCell,
        From: new ShapeCorner(fromCol1, fromRow1),
        To: new ShapeCorner(toCol1, toRow1));

    /// <summary>A one-cell anchor with an explicit size.</summary>
    /// <param name="col1">The corner's column, 1-based.</param>
    /// <param name="row1">The corner's row, 1-based.</param>
    /// <param name="widthEmu">The <c>xdr:ext/@cx</c>.</param>
    /// <param name="heightEmu">The <c>xdr:ext/@cy</c>.</param>
    /// <returns>The anchor.</returns>
    internal static ShapeAnchor OneCell(int col1, int row1, long widthEmu, long heightEmu) => new(
        ShapeAnchorKind.OneCell,
        From: new ShapeCorner(col1, row1),
        Extent: new ShapeEmu(widthEmu, heightEmu));

    /// <summary>An absolute anchor in sheet coordinates.</summary>
    /// <param name="xEmu">The <c>xdr:pos/@x</c>.</param>
    /// <param name="yEmu">The <c>xdr:pos/@y</c>.</param>
    /// <param name="widthEmu">The <c>xdr:ext/@cx</c>.</param>
    /// <param name="heightEmu">The <c>xdr:ext/@cy</c>.</param>
    /// <returns>The anchor.</returns>
    internal static ShapeAnchor Absolute(long xEmu, long yEmu, long widthEmu, long heightEmu) => new(
        ShapeAnchorKind.Absolute,
        Position: new ShapeEmu(xEmu, yEmu),
        Extent: new ShapeEmu(widthEmu, heightEmu));

    /// <summary>The same anchor with <c>fPrintsWithSheet="0"</c> stated.</summary>
    /// <returns>The anchor.</returns>
    internal ShapeAnchor NotPrinted() => this with { PrintsWithSheet = false };
}

/// <summary>
/// A frame's own <c>a:xfrm</c> — the transform FS-19 §9.1 reads for a group's members and that
/// §3 deliberately does not read for a top-level frame's placement (FS-19 <b>OPEN-1</b>).
/// </summary>
/// <param name="Offset"><c>a:off</c>.</param>
/// <param name="Extent"><c>a:ext</c>.</param>
/// <param name="Rotation"><c>@rot</c>, in 60000ths of a degree, clockwise. Zero writes no attribute.</param>
/// <param name="FlipH"><c>@flipH</c>.</param>
/// <param name="FlipV"><c>@flipV</c>.</param>
/// <param name="ChildOffset"><c>a:chOff</c> — a group's child space origin.</param>
/// <param name="ChildExtent"><c>a:chExt</c> — a group's child space size.</param>
internal sealed record ShapeTransform(
    ShapeEmu Offset,
    ShapeEmu Extent,
    int Rotation = 0,
    bool FlipH = false,
    bool FlipV = false,
    ShapeEmu? ChildOffset = null,
    ShapeEmu? ChildExtent = null);

/// <summary>Which fill element an <c>a:spPr</c> carries (ECMA-376 Part 1 §20.1.8).</summary>
internal enum ShapeFillKind
{
    /// <summary>No fill element at all — the style matrix's <c>a:fillRef</c> decides (FS-19 §4).</summary>
    Absent,

    /// <summary><c>a:noFill</c>.</summary>
    None,

    /// <summary><c>a:solidFill</c>.</summary>
    Solid,

    /// <summary><c>a:gradFill</c> — a two-stop linear gradient.</summary>
    Gradient,

    /// <summary><c>a:pattFill</c>.</summary>
    Pattern,

    /// <summary><c>a:grpFill</c> — inherit the nearest group's fill.</summary>
    Group,
}

/// <summary>A frame's fill, in the markup's own terms.</summary>
/// <param name="Kind">Which element.</param>
/// <param name="Rgb">
/// The foreground colour, six hex digits: <c>a:solidFill/a:srgbClr/@val</c>, the first gradient
/// stop, or <c>a:pattFill/a:fgClr</c>.
/// </param>
/// <param name="SecondRgb">The second gradient stop, or <c>a:pattFill/a:bgClr</c>.</param>
/// <param name="AlphaPercentThousandths">
/// <c>a:alpha/@val</c> on the solid fill's colour, in thousandths of a percent — 50 000 is 50 %.
/// Absent writes no <c>a:alpha</c>.
/// </param>
/// <param name="AngleUnits"><c>a:lin/@ang</c>, in 60000ths of a degree.</param>
/// <param name="PatternPreset"><c>a:pattFill/@prst</c>.</param>
internal sealed record ShapeFill(
    ShapeFillKind Kind,
    string? Rgb = null,
    string? SecondRgb = null,
    int? AlphaPercentThousandths = null,
    int AngleUnits = 0,
    string? PatternPreset = null)
{
    /// <summary>No fill element — the style matrix decides.</summary>
    internal static ShapeFill Absent { get; } = new(ShapeFillKind.Absent);

    /// <summary><c>a:noFill</c>.</summary>
    internal static ShapeFill None { get; } = new(ShapeFillKind.None);

    /// <summary><c>a:grpFill</c>.</summary>
    internal static ShapeFill FromGroup { get; } = new(ShapeFillKind.Group);

    /// <summary>An opaque solid fill.</summary>
    /// <param name="rgb">Six hex digits.</param>
    /// <returns>The fill.</returns>
    internal static ShapeFill Solid(string rgb) => new(ShapeFillKind.Solid, Rgb: rgb);

    /// <summary>A solid fill whose colour carries an <c>a:alpha</c>.</summary>
    /// <param name="rgb">Six hex digits.</param>
    /// <param name="alphaPercentThousandths">The alpha, 50 000 being 50 %.</param>
    /// <returns>The fill.</returns>
    internal static ShapeFill SolidAlpha(string rgb, int alphaPercentThousandths) =>
        new(ShapeFillKind.Solid, Rgb: rgb, AlphaPercentThousandths: alphaPercentThousandths);

    /// <summary>A two-stop linear gradient.</summary>
    /// <param name="fromRgb">The stop at position 0.</param>
    /// <param name="toRgb">The stop at position 100 %.</param>
    /// <param name="angleUnits">The <c>a:lin/@ang</c>, in 60000ths of a degree.</param>
    /// <returns>The fill.</returns>
    internal static ShapeFill Gradient(string fromRgb, string toRgb, int angleUnits) =>
        new(ShapeFillKind.Gradient, Rgb: fromRgb, SecondRgb: toRgb, AngleUnits: angleUnits);

    /// <summary>A preset pattern fill.</summary>
    /// <param name="preset">The <c>ST_PresetPatternVal</c> token.</param>
    /// <param name="foregroundRgb">The <c>a:fgClr</c>.</param>
    /// <param name="backgroundRgb">The <c>a:bgClr</c>.</param>
    /// <returns>The fill.</returns>
    internal static ShapeFill Pattern(string preset, string foregroundRgb, string backgroundRgb) =>
        new(ShapeFillKind.Pattern, Rgb: foregroundRgb, SecondRgb: backgroundRgb, PatternPreset: preset);
}

/// <summary>One line end — <c>a:headEnd</c> or <c>a:tailEnd</c> (ECMA-376 Part 1 §20.1.8.33).</summary>
/// <param name="Type"><c>@type</c>: <c>none</c>, <c>triangle</c>, <c>stealth</c>, <c>diamond</c>, <c>oval</c>, <c>arrow</c>.</param>
/// <param name="Width"><c>@w</c>: <c>sm</c>, <c>med</c>, <c>lg</c>. Absent writes no attribute.</param>
/// <param name="Length"><c>@len</c>: <c>sm</c>, <c>med</c>, <c>lg</c>. Absent writes no attribute.</param>
internal readonly record struct ShapeLineEnd(string Type, string? Width = null, string? Length = null);

/// <summary>A frame's <c>a:ln</c>, in the markup's own terms (ECMA-376 Part 1 §20.1.2.2.24).</summary>
/// <param name="WidthEmu"><c>@w</c>. Absent writes no attribute — FS-19 §5's provisional-default arm.</param>
/// <param name="Cap"><c>@cap</c>: <c>flat</c>, <c>rnd</c>, <c>sq</c>.</param>
/// <param name="Compound"><c>@cmpd</c>: <c>sng</c>, <c>dbl</c>, <c>thickThin</c>, <c>thinThick</c>, <c>tri</c>.</param>
/// <param name="Alignment"><c>@algn</c>: <c>ctr</c>, <c>in</c>.</param>
/// <param name="Rgb">The stroke colour, six hex digits. <see langword="null"/> with <paramref name="NoFill"/> clear defers to the style matrix.</param>
/// <param name="NoFill"><c>a:noFill</c> inside the <c>a:ln</c> — no stroke at all.</param>
/// <param name="PresetDash"><c>a:prstDash/@val</c>.</param>
/// <param name="CustomDash">
/// <c>a:custDash</c>'s stops as <c>(d, sp)</c> pairs in thousandths of a percent of the line width.
/// </param>
/// <param name="Join"><c>a:round</c>, <c>a:bevel</c> or <c>a:miter</c> — the element's local name.</param>
/// <param name="Head"><c>a:headEnd</c>.</param>
/// <param name="Tail"><c>a:tailEnd</c>.</param>
internal sealed record ShapeLine(
    long? WidthEmu = null,
    string? Cap = null,
    string? Compound = null,
    string? Alignment = null,
    string? Rgb = null,
    bool NoFill = false,
    string? PresetDash = null,
    IReadOnlyList<(int D, int Sp)>? CustomDash = null,
    string? Join = null,
    ShapeLineEnd? Head = null,
    ShapeLineEnd? Tail = null);

/// <summary>
/// A frame's <c>xdr:style</c> — the style-matrix references FS-19 §4 resolves an absent fill
/// through (ECMA-376 Part 1 §20.1.4.2).
/// </summary>
/// <param name="LineIndex"><c>a:lnRef/@idx</c>.</param>
/// <param name="FillIndex"><c>a:fillRef/@idx</c>.</param>
/// <param name="EffectIndex"><c>a:effectRef/@idx</c>.</param>
/// <param name="FontScheme"><c>a:fontRef/@idx</c>: <c>none</c>, <c>major</c>, <c>minor</c>.</param>
/// <param name="SchemeColour">
/// The <c>a:schemeClr/@val</c> each reference carries — the colour that substitutes for
/// <c>phClr</c> in the style it resolves to.
/// </param>
internal sealed record ShapeStyleRef(
    int LineIndex,
    int FillIndex,
    int EffectIndex,
    string FontScheme,
    string SchemeColour = "accent1");

/// <summary>One run of a paragraph — <c>a:r</c>, <c>a:br</c> or <c>a:fld</c>.</summary>
/// <param name="Text"><c>a:t</c>. Empty for a break.</param>
/// <param name="Break">The run is an <c>a:br</c> rather than an <c>a:r</c>.</param>
/// <param name="FieldType"><c>a:fld/@type</c> — makes the run an <c>a:fld</c> carrying cached text.</param>
/// <param name="Bold"><c>@b</c>.</param>
/// <param name="Italic"><c>@i</c>.</param>
/// <param name="Underline"><c>@u</c> — the <c>ST_TextUnderlineType</c> token.</param>
/// <param name="Strike"><c>@strike</c> — <c>sngStrike</c> or <c>dblStrike</c>.</param>
/// <param name="Baseline"><c>@baseline</c>, in thousandths of a percent.</param>
/// <param name="SizeHundredths"><c>@sz</c>, in hundredths of a point. Absent writes no attribute.</param>
/// <param name="Rgb">The run colour as <c>a:solidFill/a:srgbClr</c>. Absent writes no fill.</param>
/// <param name="Typeface"><c>a:latin/@typeface</c> — including the theme forms <c>+mn-lt</c> and <c>+mj-lt</c>.</param>
internal sealed record ShapeRun(
    string Text,
    bool Break = false,
    string? FieldType = null,
    bool Bold = false,
    bool Italic = false,
    string? Underline = null,
    string? Strike = null,
    int? Baseline = null,
    int? SizeHundredths = null,
    string? Rgb = null,
    string? Typeface = null);

/// <summary>One paragraph of a text body — <c>a:p</c>.</summary>
/// <param name="Runs">The runs, in order.</param>
/// <param name="Alignment"><c>a:pPr/@algn</c>: <c>l</c>, <c>ctr</c>, <c>r</c>, <c>just</c>, <c>dist</c>.</param>
/// <param name="MarginLeft"><c>a:pPr/@marL</c>, in EMU.</param>
/// <param name="Indent"><c>a:pPr/@indent</c>, in EMU.</param>
/// <param name="LineSpacingPercent"><c>a:lnSpc/a:spcPct/@val</c>, in thousandths of a percent.</param>
/// <param name="SpaceBeforePoints"><c>a:spcBef/a:spcPts/@val</c>, in hundredths of a point.</param>
/// <param name="SpaceAfterPoints"><c>a:spcAft/a:spcPts/@val</c>, in hundredths of a point.</param>
/// <param name="BulletChar"><c>a:buChar/@char</c>.</param>
/// <param name="BulletAutoNumber"><c>a:buAutoNum/@type</c>.</param>
internal sealed record ShapeParagraph(
    IReadOnlyList<ShapeRun> Runs,
    string? Alignment = null,
    int? MarginLeft = null,
    int? Indent = null,
    int? LineSpacingPercent = null,
    int? SpaceBeforePoints = null,
    int? SpaceAfterPoints = null,
    string? BulletChar = null,
    string? BulletAutoNumber = null);

/// <summary>Which autofit element an <c>a:bodyPr</c> carries.</summary>
internal enum ShapeAutofit
{
    /// <summary>No autofit element at all.</summary>
    Absent,

    /// <summary><c>a:noAutofit</c>.</summary>
    None,

    /// <summary><c>a:normAutofit</c>, with a <c>@fontScale</c>.</summary>
    Normal,

    /// <summary><c>a:spAutoFit</c>.</summary>
    Shape,
}

/// <summary>A frame's <c>xdr:txBody</c> (ECMA-376 Part 1 §21.1.2).</summary>
/// <param name="Paragraphs">The paragraphs. Empty writes one empty <c>a:p</c> — an empty body.</param>
/// <param name="Wrap"><c>a:bodyPr/@wrap</c>: <c>square</c> or <c>none</c>.</param>
/// <param name="Anchor"><c>a:bodyPr/@anchor</c>: <c>t</c>, <c>ctr</c>, <c>b</c>, <c>just</c>, <c>dist</c>.</param>
/// <param name="AnchorCentre"><c>a:bodyPr/@anchorCtr</c>.</param>
/// <param name="LeftInsetEmu"><c>@lIns</c>. Absent writes no attribute, taking ECMA's 91440 default.</param>
/// <param name="TopInsetEmu"><c>@tIns</c>. Absent takes ECMA's 45720 default.</param>
/// <param name="RightInsetEmu"><c>@rIns</c>. Absent takes ECMA's 91440 default.</param>
/// <param name="BottomInsetEmu"><c>@bIns</c>. Absent takes ECMA's 45720 default.</param>
/// <param name="Rotation"><c>@rot</c>, in 60000ths of a degree.</param>
/// <param name="Upright"><c>@upright</c>.</param>
/// <param name="Vertical"><c>@vert</c>: <c>horz</c>, <c>vert</c>, <c>vert270</c>, <c>eaVert</c>, ….</param>
/// <param name="VerticalOverflow"><c>@vertOverflow</c>: <c>overflow</c>, <c>ellipsis</c>, <c>clip</c>.</param>
/// <param name="HorizontalOverflow"><c>@horzOverflow</c>: <c>overflow</c>, <c>clip</c>.</param>
/// <param name="Autofit">Which autofit element.</param>
/// <param name="FontScale"><c>a:normAutofit/@fontScale</c>, in thousandths of a percent.</param>
internal sealed record ShapeText(
    IReadOnlyList<ShapeParagraph> Paragraphs,
    string? Wrap = null,
    string? Anchor = null,
    bool AnchorCentre = false,
    long? LeftInsetEmu = null,
    long? TopInsetEmu = null,
    long? RightInsetEmu = null,
    long? BottomInsetEmu = null,
    int Rotation = 0,
    bool? Upright = null,
    string? Vertical = null,
    string? VerticalOverflow = null,
    string? HorizontalOverflow = null,
    ShapeAutofit Autofit = ShapeAutofit.Absent,
    int? FontScale = null)
{
    /// <summary>A body of one unstyled run.</summary>
    /// <param name="text">The run's text.</param>
    /// <returns>The body.</returns>
    internal static ShapeText Of(string text) => new([new ShapeParagraph([new ShapeRun(text)])]);

    /// <summary>A body with no paragraph content at all.</summary>
    internal static ShapeText Empty { get; } = new([]);
}

/// <summary>
/// One declared frame: what element it is, where it is anchored, and every DrawingML property
/// <see cref="ShapeFixtures"/> writes for it.
/// </summary>
/// <param name="Element">Which content element.</param>
/// <param name="Name"><c>xdr:cNvPr/@name</c> — FS-09 §2's <c>objectId</c> for the frame's report location.</param>
/// <param name="Anchor">Where it sits.</param>
/// <param name="Preset"><c>a:prstGeom/@prst</c>. <see langword="null"/> writes no geometry element.</param>
/// <param name="Adjusts"><c>a:avLst</c>'s <c>a:gd</c> entries, as <c>(name, value)</c> pairs for <c>fmla="val N"</c>.</param>
/// <param name="Fill">The fill.</param>
/// <param name="Line">The line. <see langword="null"/> writes no <c>a:ln</c>.</param>
/// <param name="Style">The style-matrix block. <see langword="null"/> writes no <c>xdr:style</c>.</param>
/// <param name="Text">The text body. <see langword="null"/> writes none — which a connector may never carry.</param>
/// <param name="Transform">The frame's own <c>a:xfrm</c>. <see langword="null"/> writes none.</param>
/// <param name="TextBox"><c>xdr:cNvSpPr/@txBox</c> — the one attribute FS-03 §14 splits <c>xdr:sp</c> on.</param>
/// <param name="Hidden"><c>xdr:cNvPr/@hidden</c>.</param>
/// <param name="OuterShadow">An <c>a:effectLst/a:outerShdw</c> on the <c>a:spPr</c>.</param>
/// <param name="Members">A group's members, in document order. Empty for every other element.</param>
/// <param name="StartConnection"><c>a:stCxn</c> as <c>(id, idx)</c> — a connector's start attachment.</param>
/// <param name="EndConnection"><c>a:endCxn</c> as <c>(id, idx)</c>.</param>
/// <param name="AlternateContent">
/// Write the whole anchor twice inside an <c>mc:AlternateContent</c>: an <c>mc:Choice
/// Requires="a14"</c> carrying the frame as declared and an <c>a14:</c> extension, and an
/// <c>mc:Fallback</c> carrying it under a name without <c> (a14)</c>. FS-01 §2.3 understands
/// <c>a14</c> and takes the Choice, as Excel does, and the frame arrives once.
/// </param>
internal sealed record ShapeFrame(
    ShapeFrameElement Element,
    string Name,
    ShapeAnchor Anchor,
    string? Preset = null,
    IReadOnlyList<(string Name, int Value)>? Adjusts = null,
    ShapeFill? Fill = null,
    ShapeLine? Line = null,
    ShapeStyleRef? Style = null,
    ShapeText? Text = null,
    ShapeTransform? Transform = null,
    bool TextBox = false,
    bool Hidden = false,
    bool OuterShadow = false,
    IReadOnlyList<ShapeFrame>? Members = null,
    (int Id, int Index)? StartConnection = null,
    (int Id, int Index)? EndConnection = null,
    bool AlternateContent = false);

/// <summary>One declared sheet of a shape fixture.</summary>
/// <param name="Name">The sheet name.</param>
/// <param name="Frames">The frames its drawing part carries, in document order.</param>
/// <param name="Cells">The cells it states, as <c>(A1 reference, inline string)</c> pairs.</param>
/// <param name="Columns">How many columns the <c>cols</c> span covers.</param>
internal sealed record ShapeSheet(
    string Name,
    IReadOnlyList<ShapeFrame> Frames,
    IReadOnlyList<(string Ref, string Text)> Cells,
    int Columns = 40);
