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

    /// <summary>A table, an OLE object, or any other <c>@uri</c> — including an absent one.</summary>
    Other,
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
/// references and text body (FS-19 §1) — or <see langword="null"/> for a picture, a graphic frame,
/// a content part and an anchor with no content child at all. FS-19's scope table gives each of
/// those to another module, so a record here would be model shape landed ahead of the section that
/// states it (FS-00 §15 rule 2).
/// </param>
/// <param name="PrintsWithSheet">
/// <c>xdr:clientData/@fPrintsWithSheet</c>; <see langword="true"/> when the attribute is absent,
/// which is the schema's own default. A frame that states <c>0</c> is <b>not drawn</b> and that is
/// <em>faithful</em> rather than a deviation — the standard says the frame does not print — so
/// FS-19 §10.2 gives it a <c>rendered</c> occurrence with a <c>detail</c> and no warning.
/// </param>
/// <remarks>
/// <para>
/// <b>What this record carries.</b> The anchor, so the frame's rectangle can join FS-03 §4.2(e)'s
/// used-range union; enough identity (<paramref name="Kind"/>, <paramref name="Name"/>, the two
/// part names) for the modules that draw a picture or a chart to attach without re-opening the
/// part; and, since RE-1162 phase 2, the DrawingML the frame's own content element states
/// (<paramref name="Content"/>) — FS-19 §1's list, read into <see cref="DrawingContent"/>.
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
    bool PrintsWithSheet);
