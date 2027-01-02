namespace Rendlio.Model;

/// <summary>
/// Which <c>xdr:</c> anchor element placed a frame on the sheet (ECMA-376 Part 1 §20.5.2.1,
/// §20.5.2.16, §20.5.2.33; FS-03 §14's three bullets).
/// </summary>
/// <remarks>
/// The kind decides which members of <see cref="DrawingAnchor"/> are populated, and FS-03 §14
/// states a different rectangle for each — so it is carried rather than inferred from which
/// members happen to be null.
/// </remarks>
public enum DrawingAnchorKind
{
    /// <summary>
    /// <c>xdr:oneCellAnchor</c>: a top-left cell with an offset, and an explicit
    /// <c>xdr:ext</c> size that does not track the grid.
    /// </summary>
    OneCell,

    /// <summary>
    /// <c>xdr:twoCellAnchor</c>: both corners anchored to a cell with an offset, so the
    /// rectangle tracks row and column sizing.
    /// </summary>
    TwoCell,

    /// <summary>
    /// <c>xdr:absoluteAnchor</c>: an <c>xdr:pos</c> and an <c>xdr:ext</c> in sheet coordinates,
    /// anchored to no cell at all.
    /// </summary>
    Absolute,
}

/// <summary>
/// What a drawing frame <em>is</em> — the child element of the anchor that carries the content
/// (ECMA-376 Part 1 §20.5.2's <c>EG_ObjectChoices</c>).
/// </summary>
/// <remarks>
/// Every one of them occupies its anchor rectangle, so FS-03 §4.2(e) and §14 treat them
/// identically. The kind exists because the modules that draw them do not: FS-05 owns the chart
/// arm, the images front owns <see cref="Picture"/>, and the shape front owns the rest.
/// </remarks>
public enum DrawingFrameKind
{
    /// <summary>
    /// An anchor whose content element is none of the ones below — including an anchor with no
    /// content child at all, which is schema-invalid and still occupies its rectangle.
    /// </summary>
    Unknown,

    /// <summary><c>xdr:pic</c> — an anchored picture, whose bytes are an <c>image</c> part.</summary>
    Picture,

    /// <summary>
    /// <c>xdr:sp</c> whose <c>xdr:cNvSpPr/@txBox</c> is unset — an autoshape, preset or custom
    /// geometry. FS-03 §14's <c>F-LAY-shape</c>.
    /// </summary>
    Shape,

    /// <summary>
    /// <c>xdr:sp</c> whose <c>xdr:cNvSpPr/@txBox</c> is set — a text box. FS-03 §14's
    /// <c>F-LAY-textbox</c>, which that section's table distinguishes from <see cref="Shape"/> by
    /// exactly this attribute and by nothing else. The two are separate kinds rather than one kind
    /// and a flag for the reason this enum exists at all: a consumer that has to ask which members
    /// are populated to learn what a frame is has been handed the wrong model.
    /// </summary>
    TextBox,

    /// <summary><c>xdr:cxnSp</c> — a connector.</summary>
    Connector,

    /// <summary><c>xdr:grpSp</c> — a group of shapes, anchored and sized as one frame.</summary>
    GroupShape,

    /// <summary>
    /// <c>xdr:graphicFrame</c> — a frame holding foreign graphic data; see
    /// <see cref="DrawingFrame.Graphic"/> for which.
    /// </summary>
    GraphicFrame,

    /// <summary><c>xdr:contentPart</c> — an ISF/ink content part.</summary>
    ContentPart,

    /// <summary>
    /// An embedded object, an ActiveX control or a picture of the sheet's legacy drawing: a box with a
    /// fill and a line, <see cref="DrawingFrame.Box"/>, and a picture on it (FS-03 §14.3).
    /// </summary>
    EmbeddedObject,

    /// <summary>A form control, such as a check box, a list or a button (FS-03 §14.4): <see cref="DrawingFrame.Control"/>.</summary>
    FormControl,
}

/// <summary>
/// What a <see cref="DrawingFrameKind.GraphicFrame"/> holds, decided from
/// <c>a:graphicData/@uri</c> and from nothing else.
/// </summary>
public enum GraphicFrameContent
{
    /// <summary>The frame is not a <see cref="DrawingFrameKind.GraphicFrame"/>.</summary>
    None,

    /// <summary>A chart (FS-05). The <c>@uri</c> is the ChartML namespace.</summary>
    Chart,

    /// <summary>A SmartArt diagram.</summary>
    SmartArt,

    /// <summary>
    /// A slicer: the buttons that filter a table or a pivot table. The file holds it in an
    /// <c>mc:Choice</c> beside a text box for programs that do not know it.
    /// </summary>
    Slicer,

    /// <summary>
    /// One of the newer kinds of chart, a treemap or a waterfall for example (FS-05 §1's <c>chartEx</c>). Nothing
    /// draws it, and FS-05 §12 reports it by its part.
    /// </summary>
    NewerChart,

    /// <summary>A table, an OLE object, or any other <c>@uri</c> — including an absent one.</summary>
    Other,

    /// <summary>A timeline: the strip of dates that filters a pivot table. The file holds it as it holds a slicer.</summary>
    Timeline,
}

/// <summary>
/// How a <see cref="DrawingFrameKind.Picture"/> frame reaches its bytes — which of
/// <c>a:blip</c>'s two relationship attributes the file wrote, and whether the package holds what
/// it addresses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is carried rather than inferred from <see cref="DrawingFrame.ImagePartName"/>.</b>
/// That member is <see langword="null"/> for three different files — a picture with no
/// <c>a:blip</c>, one whose <c>@r:embed</c> addresses a part the package does not hold, and one
/// that states <c>@r:link</c> and has no bytes in the package at all — and FS-01 §2.1 owes each of
/// them a different sentence. A consumer that had to ask "null, but why?" would be re-deriving a
/// fact the reader already had and threw away.
/// </para>
/// <para>
/// <b>The precedence is this engine's reading, not a rule quoted from §2.1</b>, because the schema
/// admits both attributes on one <c>a:blip</c> and no FS section says which wins:
/// <c>@r:embed</c> is looked at first, and <c>@r:link</c> is only read when the file wrote no
/// <c>@r:embed</c>. FS-01 <b>OPEN-43</b> records that, with the rest of the linked-picture
/// question.
/// </para>
/// </remarks>
public enum PictureSource
{
    /// <summary>
    /// The frame is not a picture, or it is a picture whose <c>xdr:blipFill</c> carries no
    /// <c>a:blip</c> at all. Value zero, so a frame of any other kind claims nothing.
    /// </summary>
    None,

    /// <summary>
    /// <c>a:blip/@r:embed</c> resolved to a part the package holds:
    /// <see cref="DrawingFrame.ImagePartName"/> is that part's name.
    /// </summary>
    Embedded,

    /// <summary>
    /// The <c>a:blip</c> states <c>@r:link</c> and no <c>@r:embed</c>: the picture's bytes live
    /// outside the package, on a file system this engine never touches (FS-12 §12 rule 2's
    /// neighbouring principle — no input path reaches the host). Nothing can be drawn for it at
    /// any milestone.
    /// </summary>
    Linked,

    /// <summary>
    /// The <c>a:blip</c> states an <c>@r:embed</c> that resolves to nothing — the drawing part's
    /// relationships do not declare that id, or they declare it against a target the container
    /// does not hold. The package promises a picture it does not carry.
    /// </summary>
    Dangling,
}

/// <summary>
/// What a picture's own <c>xdr:spPr/a:xfrm</c> states about turning it — its rotation and its two
/// mirrors (ECMA-376 Part 1 §20.1.7.6; FS-03 §14.1) — and the extent it was authored at, and nothing
/// about where it sits.
/// </summary>
/// <param name="Rotation">
/// <c>@rot</c> in 60000ths of a degree, <b>clockwise</b> in the sheet's y-down space, exactly as
/// written; <c>0</c> when the attribute is absent. Not normalised: <c>21600000</c> is a whole turn and
/// is carried as the file wrote it, because which turns are the identity is the consumer's question.
/// </param>
/// <param name="FlipHorizontal"><c>@flipH</c>; <see langword="false"/> when absent.</param>
/// <param name="FlipVertical"><c>@flipV</c>; <see langword="false"/> when absent.</param>
/// <param name="Extent">
/// <c>a:ext</c> in EMU — the size the picture was authored at — or <see langword="null"/> when the
/// element states none. Optional, so that a transform stating no extent is written the way it was
/// before RE-1254 read one.
/// </param>
/// <param name="Offset">
/// <c>a:off</c> in EMU, for a picture inside a group and for no other: the corner of its box in the
/// group's child space (FS-19 §9.1). <see langword="null"/> for an anchored picture, whose rectangle
/// is its anchor's, and for a grouped one whose element states none.
/// </param>
/// <remarks>
/// <para>
/// <b>An anchored picture's <c>a:off</c> is not carried and its <c>a:ext</c> places nothing, and that is
/// FS-03 §14 rather than an omission.</b> A top-level picture's rectangle is its anchor's, and §14.1
/// measured the element as the <em>unrotated</em> box that a rotation then turns about its centre — so
/// the box's own numbers place nothing a renderer may use. What the element decides is the turn and the mirrors.
/// </para>
/// <para>
/// <b>The model's units, not a renderer's.</b> Like <see cref="ShapeTransform"/>, the angle stays in
/// the file's 60000ths of a degree: nothing here is evaluated, and a conversion to degrees is a
/// decision about rounding that belongs to the module that draws.
/// </para>
/// </remarks>
public readonly record struct PictureTransform(
    int Rotation,
    bool FlipHorizontal,
    bool FlipVertical,
    EmuVector? Extent = null,
    EmuVector? Offset = null);

/// <summary>
/// A picture's <c>xdr:blipFill/a:srcRect</c>: how much of the <em>source raster</em> is cut away on
/// each side before it fills its frame (ECMA-376 Part 1 §20.1.8.55; FS-03 §14.1).
/// </summary>
/// <param name="Left">
/// <c>@l</c> in thousandths of a percent of the source raster's width — <c>25000</c> is a quarter —
/// exactly as written; <c>0</c> when the attribute is absent. Negative values are legal markup (an
/// outset rather than a crop) and are carried as written.
/// </param>
/// <param name="Top"><c>@t</c>, of the source raster's height, the same way.</param>
/// <param name="Right"><c>@r</c>, of its width.</param>
/// <param name="Bottom"><c>@b</c>, of its height.</param>
/// <remarks>
/// FS-03 §14.1 states what the four mean, measured: fractions of the source's extent, with the
/// frame rectangle already the cropped one — so the rectangle the whole raster would occupy is
/// recovered from the frame and these four, and is the consumer's to compute.
/// </remarks>
public readonly record struct PictureCrop(int Left, int Top, int Right, int Bottom)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(Left, Top, Right, Bottom);
}

/// <summary>
/// Every other construct an anchored picture's own content element states that changes how it
/// paints — beyond its turn (<see cref="PictureTransform"/>), its crop (<see cref="PictureCrop"/>)
/// and whether it tiles — each by the name the markup gives it, in document order (FS-03 §14.1).
/// </summary>
/// <param name="Elements">
/// The names of those no rule states, each spelled as the markup spells it: an <c>a:blip</c> effect
/// child <paramref name="Recolour"/> does not carry (<c>a:duotone</c>, <c>a:alphaRepl</c>, …, the
/// rest of <c>EG_Effect</c>, one stated twice or with a value outside its rule, and
/// anything else the blip states but <c>a:extLst</c>); and <c>a14:imgProps</c>, the blip extension
/// that carries Office's artistic effects.
/// </param>
/// <param name="Recolour">
/// The blip effects FS-03 §14.1 states as arithmetic on the picture's samples, or
/// <see langword="null"/>. A picture that states neither a name nor one of these, and is a plain
/// rectangle, carries no record.
/// </param>
/// <remarks>
/// <para>
/// <b>Names, not values, for what is not drawn.</b> What every consumer needs from these is that
/// they are there and what they are called, so that a picture drawn without one says so (FS-00 §3
/// R2); a name is the whole of that and commits the model to no reading of a construct no section
/// states.
/// </para>
/// <para>
/// <b>What is not here.</b> <c>xdr:spPr/a:extLst</c> — Office's <c>a14:hiddenFill</c> and
/// <c>a14:hiddenLine</c> persist a fill or a line the user turned off, and print nothing — and the
/// blip's other extensions, among them <c>a14:useLocalDpi</c> (no paint) and <c>asvg:svgBlip</c>,
/// whose SVG alternative FS-01 §2.1.1 owns and <see cref="DrawingFrame.SvgSource"/> carries.
/// </para>
/// <para>
/// A record rather than a bare list so that <see cref="DrawingFrame"/>'s value equality keeps
/// holding: two reads of one picture are equal frames, and a list compares by reference.
/// </para>
/// </remarks>
public sealed record PictureConstructs(IReadOnlyList<string> Elements, PictureRecolour? Recolour = null)
{
    /// <summary>What the picture is cut to, framed with and stands on, or null for a plain rectangle.</summary>
    public PictureLook? Look { get; init; }

    /// <inheritdoc/>
    public bool Equals(PictureConstructs? other) =>
        other is not null
        && ModelSequence.Equal(Elements, other.Elements)
        && Recolour == other.Recolour
        && Look == other.Look;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(ModelSequence.Hash(Elements), Recolour, Look);
}

/// <summary>
/// What a picture's own <c>xdr:spPr</c> and <c>xdr:style</c> make of it, and how it lies in its box
/// (FS-03 §14.5). The theme's part is resolved, as it is for a shape.
/// </summary>
/// <param name="Geometry">What it is cut to, or null for the rectangle of its box.</param>
/// <param name="Fill">The fill behind it, or null.</param>
/// <param name="Line">The line around it, or null.</param>
/// <param name="Effects">Its effects.</param>
/// <param name="FillRect"><c>a:stretch/a:fillRect</c> where a side is stated, or null.</param>
/// <param name="Tile"><c>a:tile</c>, or null.</param>
public sealed record PictureLook(
    ShapeGeometry? Geometry = null,
    ShapeFill? Fill = null,
    ShapeLine? Line = null,
    ShapeEffects Effects = default,
    PictureCrop? FillRect = null,
    BlipTile? Tile = null);

/// <summary>
/// The effects of a picture's <c>a:blip</c> that FS-03 §14.1 states as arithmetic on its samples. The
/// order they act in is fixed — the order of the members here — and not the markup's.
/// </summary>
/// <param name="Key"><c>a:clrChange</c>: one colour of the source given another, or none; or null.</param>
/// <param name="Greyscale"><c>a:grayscl</c>.</param>
/// <param name="Threshold"><c>a:biLevel/@thresh</c>, 0 to 100000; or null.</param>
/// <param name="Luminance"><c>a:lum</c>, or null.</param>
/// <param name="Alpha"><c>a:alphaModFix/@amt</c>, 0 to 100000; or null.</param>
public sealed record PictureRecolour(
    PictureColourKey? Key = null,
    bool Greyscale = false,
    int? Threshold = null,
    PictureLuminance? Luminance = null,
    int? Alpha = null)
{
    /// <summary>The elements that stated them, by the names the markup gives them.</summary>
    public IReadOnlyList<string> Elements =>
    [
        .. Key is null ? (string[])[] : ["a:clrChange"],
        .. Greyscale ? (string[])["a:grayscl"] : [],
        .. Threshold is null ? (string[])[] : ["a:biLevel"],
        .. Luminance is null ? (string[])[] : ["a:lum"],
        .. Alpha is null ? (string[])[] : ["a:alphaModFix"],
    ];
}

/// <summary><c>a:clrChange</c>: the colour a source sample has, and what it becomes.</summary>
/// <param name="From"><c>a:clrFrom</c>, opaque.</param>
/// <param name="To"><c>a:clrTo</c>, whose alpha is what is left of the sample's.</param>
public readonly record struct PictureColourKey(Rgba From, Rgba To);

/// <summary><c>a:lum</c>'s two attributes, in thousandths of a percent.</summary>
/// <param name="Bright"><c>@bright</c>, −100000 to 100000.</param>
/// <param name="Contrast"><c>@contrast</c>, −100000 up to but not including 100000.</param>
public readonly record struct PictureLuminance(int Bright, int Contrast);

/// <summary>
/// One corner of a cell-relative anchor: the cell it hangs off, and the offset into that cell
/// (<c>xdr:from</c> / <c>xdr:to</c>).
/// </summary>
/// <param name="Col1">
/// The column, <b>1-based</b> — <c>A</c> is 1. The markup's <c>xdr:col</c> is 0-based and the
/// reader adds one, so that this address is the same numeral the rest of the model uses
/// (<see cref="CellRef.Col1"/>).
/// </param>
/// <param name="ColOffsetEmu">
/// <c>xdr:colOff</c>: how far into that column the corner sits, in EMU. Never negative in a
/// file a producer wrote; carried as written, because FS-03 §14 adds it unconditionally.
/// </param>
/// <param name="Row1">The row, <b>1-based</b>, from a 0-based <c>xdr:row</c> the same way.</param>
/// <param name="RowOffsetEmu"><c>xdr:rowOff</c>: the offset into that row, in EMU.</param>
public readonly record struct DrawingAnchorCell(int Col1, long ColOffsetEmu, int Row1, long RowOffsetEmu);

/// <summary>A point or a size in English Metric Units — FS-00 §6's <c>pt = emu / 12700</c>.</summary>
/// <param name="XEmu">The horizontal component: <c>@x</c> of an <c>xdr:pos</c>, or <c>@cx</c> of an <c>xdr:ext</c>.</param>
/// <param name="YEmu">The vertical component: <c>@y</c>, or <c>@cy</c>.</param>
public readonly record struct EmuVector(long XEmu, long YEmu);

/// <summary>
/// Where one drawing frame is anchored, exactly as the markup states it (FS-03 §14). Nothing
/// here is in points: the EMU → point conversion and the grid walk are the layout module's.
/// </summary>
/// <param name="Kind">Which anchor element this is; it decides which of the rest are populated.</param>
/// <param name="From">
/// <c>xdr:from</c> — the top-left corner, for <see cref="DrawingAnchorKind.OneCell"/> and
/// <see cref="DrawingAnchorKind.TwoCell"/>. <see langword="null"/> for an absolute anchor, and
/// for a cell anchor whose <c>xdr:from</c> the file omitted.
/// </param>
/// <param name="To">
/// <c>xdr:to</c> — the bottom-right corner, for <see cref="DrawingAnchorKind.TwoCell"/> alone.
/// </param>
/// <param name="Position">
/// <c>xdr:pos</c> — the top-left corner in sheet coordinates, for
/// <see cref="DrawingAnchorKind.Absolute"/> alone.
/// </param>
/// <param name="Extent">
/// <c>xdr:ext</c> — the frame's size, for <see cref="DrawingAnchorKind.OneCell"/> and
/// <see cref="DrawingAnchorKind.Absolute"/>. A two-cell anchor states no <c>xdr:ext</c>: §14
/// derives its size from the two corners instead.
/// </param>
/// <remarks>
/// <b>Every member is nullable and none is defaulted.</b> A file is free to omit any of them,
/// and FS-03 §14 is stated over the ones that are present; inventing a zero for an absent
/// <c>xdr:ext</c> would make a frame that states no size indistinguishable from one that states
/// an empty one, and the two reach §4.2(e) differently.
/// </remarks>
public sealed record DrawingAnchor(
    DrawingAnchorKind Kind,
    DrawingAnchorCell? From,
    DrawingAnchorCell? To,
    EmuVector? Position,
    EmuVector? Extent);

/// <summary>The fill and the line of a shape of the legacy drawing (FS-01 §4.13).</summary>
/// <param name="Fill">The fill, or <see langword="null"/> for none.</param>
/// <param name="Line">The colour of the line, or <see langword="null"/> for none.</param>
/// <param name="LineWidthPt">How wide the line is, in points.</param>
public sealed record LegacyBox(Rgba? Fill, Rgba? Line, double LineWidthPt);

/// <summary>
/// One anchored frame of a sheet's DrawingML part (<c>xl/drawings/drawingN.xml</c>), read for
/// FS-03 §4.2(e) and §14.
/// </summary>
/// <param name="Kind">Which content element the anchor holds.</param>
/// <param name="Graphic">
/// For a <see cref="DrawingFrameKind.GraphicFrame"/>, what it holds;
/// <see cref="GraphicFrameContent.None"/> for every other kind.
/// </param>
/// <param name="Anchor">Where the frame sits, in the markup's own terms.</param>
/// <param name="Name">
/// <c>xdr:cNvPr/@name</c> — the name Excel shows in the selection pane, or
/// <see langword="null"/> when the frame states none. Carried for report locations: FS-09 §2's
/// <c>objectId</c> is the only field that can name a frame, and a frame has no cell reference.
/// </param>
/// <param name="Hidden">
/// <c>xdr:cNvPr/@hidden</c>. A hidden frame is not drawn and does not extend the printed extent
/// — see FS-03 <b>OPEN-50</b>, which records that §14 states no rule for it and what was
/// implemented instead.
/// </param>
/// <param name="ChartPartName">
/// The OPC part name of the chart this frame holds, resolved through the drawing part's own
/// relationships, or <see langword="null"/> when the frame holds no chart or the relationship
/// is dangling. The resolved name rather than the <c>r:id</c>: an <c>r:id</c> is only meaningful
/// beside the part that declared it, and a dangling one is already W1003 where the graph was
/// built.
/// </param>
/// <param name="ImagePartName">
/// The OPC part name of the picture's bytes — <c>a:blip/@r:embed</c> resolved the same way — or
/// <see langword="null"/> when the frame is not a picture, embeds nothing, or links to an
/// external image. Non-<see langword="null"/> exactly when <paramref name="Source"/> is
/// <see cref="PictureSource.Embedded"/>.
/// </param>
/// <param name="Source">
/// How a picture frame reaches its bytes, and whether the package holds them: the three ways
/// <paramref name="ImagePartName"/> can be <see langword="null"/> told apart, so that FS-01 §2.1
/// can give each the sentence it owes. <see cref="PictureSource.None"/> for every frame that is
/// not a picture.
/// </param>
/// <param name="Content">
/// What the frame's content element states — its geometry, transform, fill, line, effects, style
/// references and text body (FS-19 §1), or a diagram's finished drawing (§9.4) — or
/// <see langword="null"/> for a picture, any other graphic frame, a content part and an anchor with
/// no content child at all. FS-19's scope table gives each of
/// those to another module, so a record here would be model shape landed ahead of the section that
/// states it (FS-00 §15 rule 2).
/// </param>
/// <param name="PrintsWithSheet">
/// <c>xdr:clientData/@fPrintsWithSheet</c>; <see langword="true"/> when the attribute is absent,
/// which is the schema's own default. A frame that states <c>0</c> is <b>not drawn</b> and that is
/// <em>faithful</em> rather than a deviation — the standard says the frame does not print. Each
/// module that draws a kind grades it in its own words: FS-19 §10.2 gives a shape a
/// <c>rendered</c> occurrence with a <c>detail</c>, and FS-03 §14.1 gives a picture a
/// <c>skipped</c> one, both without a warning.
/// </param>
/// <param name="Transform">
/// For a <see cref="DrawingFrameKind.Picture"/>, the rotation, the mirrors and the authored extent its
/// own <c>xdr:spPr/a:xfrm</c> states, or <see langword="null"/> when it states no <c>a:xfrm</c>;
/// <see langword="null"/> for every other kind, whose transform — where FS-19 reads one — is on
/// <paramref name="Content"/>. Optional, with the five below, so that a frame of a kind that
/// carries none of the six is written the way it was before RE-1248 read them.
/// </param>
/// <param name="Crop">
/// For a picture, its <c>xdr:blipFill/a:srcRect</c> as written, or <see langword="null"/> when the
/// fill states none; <see langword="null"/> for every other kind.
/// </param>
/// <param name="Constructs">
/// For a picture, every other construct its own content element states that changes how it paints
/// (<see cref="PictureConstructs"/> lists which), or <see langword="null"/> when it states none —
/// which is the ordinary picture, and every frame of another kind.
/// </param>
/// <param name="SvgSource">
/// For an anchored picture, how the <c>asvg:svgBlip</c> inside its own <c>a:blip</c> reaches the
/// SVG part FS-01 §2.1.1 draws (RE-1254) — the same four readings <paramref name="Source"/> gives
/// the blip beside it: <see cref="PictureSource.None"/> when the blip carries no
/// <c>asvg:svgBlip</c> (every picture that is not an SVG picture, and every frame of another kind),
/// <see cref="PictureSource.Embedded"/> when its <c>@r:embed</c> resolves, and
/// <see cref="PictureSource.Dangling"/> or <see cref="PictureSource.Linked"/> when the package does
/// not hold the part. A picture whose value is not <see cref="PictureSource.None"/> is an <em>SVG
/// picture</em>, and §2.1.1 is what it is reported under, whichever of its two payloads is drawn.
/// </param>
/// <param name="SvgPartName">
/// The OPC part name of the SVG, resolved through the drawing part's own relationships exactly as
/// <paramref name="ImagePartName"/> is, or <see langword="null"/> when the picture carries no
/// <c>asvg:svgBlip</c> or the one it carries reaches no part. Non-<see langword="null"/> exactly
/// when <paramref name="SvgSource"/> is <see cref="PictureSource.Embedded"/>.
/// </param>
/// <remarks>
/// <para>
/// <b>What this record carries.</b> The anchor, so the frame's rectangle can join FS-03 §4.2(e)'s
/// used-range union; enough identity (<paramref name="Kind"/>, <paramref name="Name"/>, the two
/// part names) for the modules that draw a picture or a chart to attach without re-opening the
/// part; since RE-1162 phase 2, the DrawingML the frame's own content element states
/// (<paramref name="Content"/>) — FS-19 §1's list, read into <see cref="DrawingContent"/>; and,
/// since RE-1248, the facts FS-03 §14.1 states for a picture's own content element
/// (<paramref name="Transform"/>, <paramref name="Crop"/>) and what else
/// it carries (<paramref name="Constructs"/>); and, since RE-1254, the SVG
/// alternative an Office-written picture carries beside its PNG blip
/// (<paramref name="SvgSource"/>, <paramref name="SvgPartName"/>).
/// <b>Nothing here is evaluated or drawn</b>: the geometry is unevaluated (FS-19 §2.3), the
/// transform places nothing (§3), and the z-order is the list's own order (§9.2).
/// </para>
/// <para>
/// <b><c>@editAs</c> is not carried.</b> FS-03 §14: "<c>@editAs</c> has no print semantics and is
/// ignored." A member for it would be a fact the model states and no consumer may read. FS-19 §1
/// restates that this module does not widen it.
/// </para>
/// </remarks>
public sealed record DrawingFrame(
    DrawingFrameKind Kind,
    GraphicFrameContent Graphic,
    DrawingAnchor Anchor,
    string? Name,
    bool Hidden,
    string? ChartPartName,
    string? ImagePartName,
    PictureSource Source,
    DrawingContent? Content,
    bool PrintsWithSheet,
    PictureTransform? Transform = null,
    PictureCrop? Crop = null,
    PictureConstructs? Constructs = null,
    PictureSource SvgSource = PictureSource.None,
    string? SvgPartName = null)
{
    /// <summary>
    /// Whether the frame's own <c>xdr:cNvPr</c> states an <c>a:hlinkClick</c>: the whole picture or shape is
    /// a link (FS-03 §15.3). Of a group, the group's own; a member has <see cref="GroupMember.Linked"/>.
    /// </summary>
    public bool Linked { get; init; }

    /// <summary>
    /// The fill and the line of an <see cref="DrawingFrameKind.EmbeddedObject"/> or a
    /// <see cref="DrawingFrameKind.FormControl"/>, or <see langword="null"/> when it has neither. A frame of any
    /// other kind has none.
    /// </summary>
    public LegacyBox? Box { get; init; }

    /// <summary>
    /// The slicer or the timeline a frame of these two kinds shows: its key in <see cref="WorkbookModel.Slicers"/> or
    /// <see cref="WorkbookModel.Timelines"/>. <see langword="null"/> when the file names none.
    /// </summary>
    public string? SlicerName { get; init; }

    /// <summary>
    /// Whether the frame prints as Excel prints it on a sheet in black and white (FS-03 §5.5): its picture or its chart
    /// in grey. No file states it of a frame: the layout sets it, for the frame it draws.
    /// </summary>
    public bool InBlackAndWhite { get; init; }

    /// <summary>What a <see cref="DrawingFrameKind.FormControl"/> is and shows; <see langword="null"/> for every other kind.</summary>
    public FormControl? Control { get; init; }
}
