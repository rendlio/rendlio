namespace Rendlio.Model;

/// <summary>
/// One <c>a:xfrm</c> — a shape's or a group's transform, exactly as the markup states it
/// (ECMA-376 Part 1 §20.1.7.6; FS-19 §3, §9.1).
/// </summary>
/// <param name="Offset"><c>a:off</c> in EMU, or <see langword="null"/> when the element states none.</param>
/// <param name="Extent"><c>a:ext</c> in EMU, or null.</param>
/// <param name="ChildOffset">
/// <c>a:chOff</c> — the origin of the coordinate space a group's members are written in. Null for
/// every transform that is not a group's: only <c>a:xfrm</c> under an <c>xdr:grpSpPr</c> admits it.
/// </param>
/// <param name="ChildExtent"><c>a:chExt</c> — the size of that space, or null.</param>
/// <param name="Rotation">
/// <c>@rot</c> in 60000ths of a degree, <b>clockwise</b> (FS-00 §6's sign convention), or null when
/// the attribute is absent. Null rather than 0: "the file stated no rotation" and "the file stated
/// zero" are the same on the page and different in the file, and FS-19 §3's composition rule
/// (<b>OPEN-2</b>) fires on a non-zero rotation <em>stated beside a flip</em>.
/// </param>
/// <param name="FlipHorizontal"><c>@flipH</c>, or null when absent.</param>
/// <param name="FlipVertical"><c>@flipV</c>, or null when absent.</param>
/// <remarks>
/// <para><b>Every member is nullable and none is defaulted</b>, for the reason
/// <see cref="DrawingAnchor"/> gives: FS-19 §3 and §9.1 are stated over what a file states, and a
/// zero substituted for an absent <c>a:off</c> would make a transform that states no origin
/// indistinguishable from one that states the origin.</para>
/// <para><b>A top-level frame's own offset and extent do not place it.</b> FS-19 §3: the anchor
/// states where the frame is, and the two disagree in real files as often as they agree
/// (<b>OPEN-1</b>). They are carried because a group's members <em>are</em> placed by them (§9.1)
/// and because the flips and the rotation are read off the same element.</para>
/// </remarks>
public sealed record ShapeTransform(
    EmuVector? Offset,
    EmuVector? Extent,
    EmuVector? ChildOffset,
    EmuVector? ChildExtent,
    int? Rotation,
    bool? FlipHorizontal,
    bool? FlipVertical)
{
    /// <summary>An <c>a:xfrm</c> that states nothing at all.</summary>
    public static ShapeTransform Empty { get; } = new(null, null, null, null, null, null, null);
}

/// <summary>
/// One <c>a:stCxn</c> or <c>a:endCxn</c> — a connector's attachment to a shape's connection site
/// (ECMA-376 Part 1 §20.1.2.2.13; FS-19 §8).
/// </summary>
/// <param name="ShapeId"><c>@id</c> — the <c>xdr:cNvPr/@id</c> of the shape this end attaches to.</param>
/// <param name="SiteIndex"><c>@idx</c> — which entry of that shape's <c>cxnLst</c>.</param>
/// <remarks>
/// <b>Recorded and never used for placement</b> (FS-19 §8). The anchor places the connector, and
/// §2.1 deliberately omits <c>cxnLst</c> from the preset transcription, so there is no site list to
/// resolve <paramref name="SiteIndex"/> against. This is not a deviation and owes no report entry:
/// the rectangle the anchor gives is the rectangle the producer wrote, so nothing is discarded
/// (FS-00 §15 rule 2). The attachment is carried so a later milestone can re-route without
/// re-opening the part.
/// </remarks>
public readonly record struct ShapeConnection(int ShapeId, int SiteIndex);

/// <summary>
/// What a drawing frame's content element states, as one of the three kinds FS-19 reads
/// (<c>xdr:sp</c>, <c>xdr:cxnSp</c>, <c>xdr:grpSp</c>), a picture standing inside a group, or the
/// finished drawing of a diagram.
/// </summary>
/// <remarks>
/// <para>The hierarchy is closed — the constructor is inaccessible outside this assembly — the
/// same shape <see cref="ShapeFill"/> and <see cref="ShapeGeometry"/> take.</para>
/// <para><b><see langword="null"/> is an answer and is not a kind.</b> An anchored picture, a
/// <c>xdr:contentPart</c> and every <c>xdr:graphicFrame</c> but a diagram with a finished drawing
/// carry no content record: FS-19's scope table gives each of the three to another module. What those frames need is already on
/// <see cref="DrawingFrame"/> — the kind, the name, the part names, and for a picture FS-03 §14.1's
/// facts. A picture inside a group has no <see cref="DrawingFrame"/> of its own, so its facts are a
/// <see cref="PictureContent"/>.</para>
/// <para><b>Whether a shape is a text box is <see cref="DrawingFrameKind"/>'s to say</b>, at the
/// frame's level and at a group member's, and is deliberately not restated here: that enum's own
/// remarks argue a kind rather than a flag, and two encodings of one fact are two things that can
/// disagree.</para>
/// </remarks>
public abstract record DrawingContent
{
    private protected DrawingContent()
    {
    }
}

/// <summary><c>xdr:sp</c> — an autoshape or a text box (FS-19 §2–§7).</summary>
/// <param name="Geometry">
/// <c>a:prstGeom</c> or <c>a:custGeom</c>, or <see langword="null"/> when the <c>a:spPr</c> states
/// neither. Unevaluated: FS-19 §2.3's guide language is the geometry engine's.
/// </param>
/// <param name="Transform"><c>a:spPr/a:xfrm</c>, or null when the shape states none.</param>
/// <param name="Fill">
/// The <c>a:spPr</c> fill element, or <see langword="null"/> when it states none — which FS-19 §4's
/// last row defers to <paramref name="StyleReferences"/>, already resolved into this member where
/// one was there to resolve. Null therefore means "this frame states no fill and its style matrix
/// supplied none", which is not <see cref="ShapeFill.NoFill"/>.
/// </param>
/// <param name="Line">
/// <c>a:spPr/a:ln</c>, resolved through <c>a:lnRef</c> the same way, or null when neither states one.
/// </param>
/// <param name="Effects">Which of §6's three effect blocks the shape carries, as flags.</param>
/// <param name="StyleReferences">
/// The frame's <c>xdr:style</c> block as written, or <see langword="null"/> when it states none.
/// Kept beside the resolved <paramref name="Fill"/> and <paramref name="Line"/> for FS-19 §11's
/// <c>detail</c>, which names the rule that fired.
/// </param>
/// <param name="Text">
/// <c>xdr:txBody</c>, or <see langword="null"/> when the shape carries none. An <em>empty</em> body
/// is a body (§7), so null is "no <c>xdr:txBody</c> element" and nothing weaker.
/// </param>
public sealed record ShapeContent(
    ShapeGeometry? Geometry,
    ShapeTransform? Transform,
    ShapeFill? Fill,
    ShapeLine? Line,
    ShapeEffects Effects,
    StyleMatrixReferences? StyleReferences,
    TextBody? Text) : DrawingContent
{
    /// <summary><c>xdr:sp/@textlink</c>: the cell whose text the fields of type <c>TxLink</c> show, or <see langword="null"/>.</summary>
    public string? TextLink { get; init; }

    /// <summary>
    /// <c>dsp:txXfrm</c>, which the shapes of a diagram's finished drawing state: the box of the text in the
    /// space the shape itself is written in, and what the text is turned by beside the shape's own turn
    /// (FS-19 §9.4). <see langword="null"/> for every other shape, whose text box its geometry gives.
    /// </summary>
    public ShapeTransform? TextTransform { get; init; }
}

/// <summary><c>xdr:cxnSp</c> — a connector (FS-19 §8).</summary>
/// <param name="Geometry">The connector's geometry — one of §2.2's connector presets, read as any other.</param>
/// <param name="Transform"><c>a:spPr/a:xfrm</c>, or null.</param>
/// <param name="Fill">The <c>a:spPr</c> fill, resolved through <c>a:fillRef</c>, or null.</param>
/// <param name="Line">
/// <c>a:ln</c>, resolved through <c>a:lnRef</c>, or null. The line is what a connector <em>is</em>
/// (§8), so this is the member that carries the frame.
/// </param>
/// <param name="Effects">Which of §6's three effect blocks the connector carries.</param>
/// <param name="StyleReferences">The <c>xdr:style</c> block as written, or null.</param>
/// <param name="StartConnection"><c>a:stCxn</c>, or null when the connector states none.</param>
/// <param name="EndConnection"><c>a:endCxn</c>, or null.</param>
/// <remarks>
/// <b>No text body</b>: the schema gives <c>xdr:cxnSp</c> none (§7), so there is no member for one
/// and a producer that wrote a <c>txBody</c> inside a connector has written markup the schema
/// forbids, which this reader skips whole with everything else it does not know.
/// </remarks>
public sealed record ConnectorContent(
    ShapeGeometry? Geometry,
    ShapeTransform? Transform,
    ShapeFill? Fill,
    ShapeLine? Line,
    ShapeEffects Effects,
    StyleMatrixReferences? StyleReferences,
    ShapeConnection? StartConnection,
    ShapeConnection? EndConnection) : DrawingContent;

/// <summary><c>xdr:pic</c> inside a group: FS-03 §14.1's facts, and where the picture lies (FS-19 §9.1).</summary>
/// <param name="Transform">
/// <c>xdr:spPr/a:xfrm</c>: the picture's box in the group's child space, its turn and its mirrors; or
/// null when it states none, and then the group gives it no box.
/// </param>
/// <param name="Crop"><c>a:srcRect</c>, as <see cref="DrawingFrame.Crop"/>.</param>
/// <param name="Tiled"><c>a:tile</c>, as <see cref="DrawingFrame.Tiled"/>.</param>
/// <param name="Constructs">Every other construct, as <see cref="DrawingFrame.Constructs"/>.</param>
/// <param name="SvgSource">How the <c>asvg:svgBlip</c> reaches its part, as <see cref="DrawingFrame.SvgSource"/>.</param>
/// <param name="SvgPartName">That part, as <see cref="DrawingFrame.SvgPartName"/>.</param>
/// <remarks>
/// The bytes are named on <see cref="GroupMember"/> itself, where a chart member's are too.
/// <see cref="GroupMember.AsPicture"/> puts the two together again as the frame the picture arm takes.
/// </remarks>
public sealed record PictureContent(
    PictureTransform? Transform,
    PictureCrop? Crop,
    bool Tiled,
    PictureConstructs? Constructs,
    PictureSource SvgSource,
    string? SvgPartName) : DrawingContent;

/// <summary>
/// One member of a group — a frame in every way except that it has no anchor of its own
/// (FS-19 §9.1).
/// </summary>
/// <param name="Kind">
/// Which content element the member is, decided exactly as a frame's is: the element, plus
/// <c>cNvSpPr/@txBox</c> for an <c>xdr:sp</c>.
/// </param>
/// <param name="Graphic">
/// For a <see cref="DrawingFrameKind.GraphicFrame"/> member, what it holds;
/// <see cref="GraphicFrameContent.None"/> for every other kind.
/// </param>
/// <param name="Name"><c>xdr:cNvPr/@name</c> — FS-09 §2's <c>objectId</c> for a member's own entries.</param>
/// <param name="Hidden">
/// <c>xdr:cNvPr/@hidden</c>. A hidden member is not drawn and records <c>skipped</c> (FS-19 §3),
/// which extends FS-03 <b>OPEN-50</b>'s reading from a top-level frame to a nested one.
/// </param>
/// <param name="Content">
/// What the member states — a <see cref="PictureContent"/> for a picture, a <see cref="DiagramContent"/>
/// for a diagram whose finished drawing the file brings — or <see langword="null"/> for any other
/// graphic frame and for a content part, which FS-19's scope table gives to other modules.
/// </param>
/// <param name="ChartPartName">The OPC part name of a chart member's chart, or null.</param>
/// <param name="ImagePartName">The OPC part name of a picture member's bytes, or null.</param>
/// <param name="Source">
/// How a picture member reaches its bytes, read exactly as a top-level frame's is — see
/// <see cref="DrawingFrame.Source"/>. <see cref="PictureSource.None"/> for every other kind.
/// </param>
public sealed record GroupMember(
    DrawingFrameKind Kind,
    GraphicFrameContent Graphic,
    string? Name,
    bool Hidden,
    DrawingContent? Content,
    string? ChartPartName,
    string? ImagePartName,
    PictureSource Source)
{
    /// <summary>Whether the member is a link by itself: <see cref="DrawingFrame.Linked"/> for a member.</summary>
    public bool Linked { get; init; }

    /// <summary>
    /// For a chart or a diagram, the <c>xdr:xfrm</c> its frame states: the box it has in the group's child
    /// space (FS-19 §9.3), or <see langword="null"/> when it states none. A shape's, a picture's and a
    /// group's are in <see cref="Content"/>.
    /// </summary>
    public ShapeTransform? Transform { get; init; }

    /// <summary>
    /// A chart member as the frame FS-05 draws, standing on its group's anchor — as
    /// <see cref="AsPicture"/> does for a picture.
    /// </summary>
    /// <param name="group">The anchored group the member stands in, at whatever depth.</param>
    /// <returns>The frame, or <see langword="null"/> when the member is no chart.</returns>
    public DrawingFrame? AsChart(DrawingFrame group)
    {
        ArgumentNullException.ThrowIfNull(group);

        return Graphic != GraphicFrameContent.Chart
            ? null
            : new DrawingFrame(
                Kind,
                Graphic,
                group.Anchor,
                Name ?? group.Name,
                Hidden,
                ChartPartName,
                ImagePartName: null,
                Source,
                Content: null,
                group.PrintsWithSheet);
    }

    /// <summary>
    /// The embedded object, the control or the picture of the legacy drawing that the member stands for
    /// (FS-01 §4.13), or <see langword="null"/> for every other member. Its transform is the member's, in the
    /// group's child space.
    /// </summary>
    public DrawingFrame? Embedded { get; init; }

    /// <summary>
    /// A picture member, or an embedded object, as the frame FS-03 §14.1 and FS-01 §2.1 speak of, standing on
    /// its group's anchor: the one shape every stage that opens, grades or draws a picture takes.
    /// </summary>
    /// <param name="group">The anchored group the member stands in, at whatever depth.</param>
    /// <returns>The frame, or <see langword="null"/> when the member is neither.</returns>
    /// <remarks>
    /// The anchor is the group's, which is what FS-09 §2's location reads: a member has none, and the
    /// cell a reader looks at is where its group stands. It is not where the picture lies — that is
    /// FS-19 §9.1's mapping of <see cref="PictureContent.Transform"/>.
    /// </remarks>
    public DrawingFrame? AsPicture(DrawingFrame group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (Embedded is { } held)
        {
            return held with
            {
                Anchor = group.Anchor,
                Hidden = Hidden,
                PrintsWithSheet = held.PrintsWithSheet && group.PrintsWithSheet,
            };
        }

        return Content is not PictureContent picture
            ? null
            : new DrawingFrame(
                DrawingFrameKind.Picture,
                GraphicFrameContent.None,
                group.Anchor,
                Name ?? group.Name,
                Hidden,
                ChartPartName: null,
                ImagePartName,
                Source,
                Content: null,
                group.PrintsWithSheet,
                picture.Transform,
                picture.Crop,
                picture.Tiled,
                picture.Constructs,
                picture.SvgSource,
                picture.SvgPartName);
    }
}

/// <summary>
/// The finished drawing a SmartArt diagram's part brings (<c>dsp:drawing</c>), and the background of the
/// diagram (FS-19 §9.4).
/// </summary>
/// <param name="Fill"><c>dgm:bg</c>'s fill: what lies behind the diagram in the whole of its frame, or null.</param>
/// <param name="Line"><c>dgm:whole/a:ln</c>: the outline round the frame, or null.</param>
/// <param name="Effects">The effect blocks of the two.</param>
/// <param name="Members">
/// The shapes, in document order. Their boxes are in EMU from the frame's corner, whatever the size of
/// the frame is.
/// </param>
public sealed record DiagramContent(
    ShapeFill? Fill,
    ShapeLine? Line,
    ShapeEffects Effects,
    IReadOnlyList<GroupMember> Members) : DrawingContent
{
    /// <inheritdoc/>
    public bool Equals(DiagramContent? other) =>
        other is not null
        && Fill == other.Fill
        && Line == other.Line
        && Effects == other.Effects
        && ModelSequence.Equal(Members, other.Members);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Fill, Line, Effects, ModelSequence.Hash(Members));
}

/// <summary><c>xdr:grpSp</c> — a group of shapes, anchored and sized as one frame (FS-19 §9).</summary>
/// <param name="Transform">
/// <c>xdr:grpSpPr/a:xfrm</c>, or <see langword="null"/> when the group states none. This is the one
/// transform §9.1's child-space mapping is stated over — its <c>a:chOff</c> and <c>a:chExt</c> are
/// the space the members' own offsets are written in — so a group whose transform is null maps
/// nothing, and a <c>chExt</c> of zero on either axis makes the mapping undefined (§9.1, W4211).
/// </param>
/// <param name="Fill">
/// The group's own fill, resolved as a shape's is, or null. This is what a member's
/// <see cref="ShapeFill.Group"/> inherits (§4, §9.1) — and the inheritance is deliberately
/// <em>not</em> resolved into the member, so that a member which inherits stays distinguishable
/// from one which restates.
/// </param>
/// <param name="Effects">Which of §6's three effect blocks the group's own properties carry.</param>
/// <param name="Members">
/// The members, in document order, <b>recursively</b>: a nested group is a member whose
/// <see cref="GroupMember.Content"/> is another <see cref="GroupContent"/>. §9.2 paints them in
/// this order.
/// </param>
/// <remarks>
/// <b>No <c>xdr:style</c>.</b> <c>CT_GroupShape</c> declares none — the style matrix is a property
/// of a shape and of a connector — so a group's fill is whatever its <c>xdr:grpSpPr</c> states, and
/// an absent one is null rather than a style reference this record could not carry.
/// </remarks>
public sealed record GroupContent(
    ShapeTransform? Transform,
    ShapeFill? Fill,
    ShapeEffects Effects,
    IReadOnlyList<GroupMember> Members) : DrawingContent
{
    /// <inheritdoc/>
    public bool Equals(GroupContent? other) =>
        other is not null
        && Transform == other.Transform
        && Fill == other.Fill
        && Effects == other.Effects
        && ModelSequence.Equal(Members, other.Members);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(Transform, Fill, Effects, ModelSequence.Hash(Members));
}
