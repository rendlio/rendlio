using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>What <see cref="LegacyDrawingReader"/> found in a sheet's legacy drawing (FS-01 §4.13).</summary>
/// <param name="Pictures">
/// The shapes that show a picture, by which Excel prints embedded objects and ActiveX controls, in the
/// order they are painted in.
/// </param>
/// <param name="Forms">The buttons, check boxes and other form controls, in the order they are painted in.</param>
/// <param name="Notes">The boxes of the notes by the cell each belongs to; none where the sheet prints no notes.</param>
internal sealed record LegacyDrawing(
    IReadOnlyList<LegacyShape> Pictures,
    IReadOnlyList<LegacyForm> Forms,
    IReadOnlyDictionary<CellRef, NoteBox> Notes);

/// <summary>One form control of a legacy drawing (FS-01 §4.15).</summary>
/// <param name="Id">The id of its shape.</param>
/// <param name="Anchor"><c>x:Anchor</c>, or <see langword="null"/> when it is absent or no eight numbers.</param>
/// <param name="Box">
/// The fill and the line, or <see langword="null"/> when it has neither. Its type has no say in them.
/// </param>
/// <param name="Hidden">The style's <c>visibility:hidden</c>.</param>
/// <param name="PrintObject"><c>x:PrintObject</c>; true when absent.</param>
/// <param name="Control">
/// What it is and shows, which counts where no <c>ctrlProp</c> part says so. <see langword="null"/> for a field to
/// write in and for a dialog, which are not drawn.
/// </param>
/// <param name="Constructs">What its fill and its line state and is not drawn, by the names the markup gives them.</param>
internal sealed record LegacyForm(
    string Id,
    DrawingAnchor? Anchor,
    LegacyBox? Box,
    bool Hidden,
    bool PrintObject,
    FormControl? Control,
    IReadOnlyList<string> Constructs);

/// <summary>One shape of a legacy drawing whose <c>x:ClientData/@ObjectType</c> is <c>Pict</c>.</summary>
/// <param name="Id">
/// <c>@o:spid</c>, or <c>@id</c> where it states none: <c>_x0000_s1025</c> for the object whose
/// <c>@shapeId</c> is 1025.
/// </param>
/// <param name="Anchor"><c>x:Anchor</c>, or <see langword="null"/> when it is absent or no eight numbers.</param>
/// <param name="ImageId"><c>v:imagedata/@o:relid</c>, or <see langword="null"/>.</param>
/// <param name="Crop">What <c>v:imagedata</c> cuts off, or <see langword="null"/> for nothing.</param>
/// <param name="Box">The fill and the line, or <see langword="null"/> when it has neither.</param>
/// <param name="Drawn">Whether it has a type. Excel draws nothing of a shape without one.</param>
/// <param name="Hidden">The style's <c>visibility:hidden</c>.</param>
/// <param name="PrintObject"><c>x:PrintObject</c>; true when absent.</param>
/// <param name="Grouped">
/// Whether it stands in a <c>v:group</c>, whose coordinates place it and are not read.
/// </param>
/// <param name="Constructs">
/// What it states beyond these and is not drawn, by the names the markup gives them.
/// </param>
internal sealed record LegacyShape(
    string Id,
    DrawingAnchor? Anchor,
    string? ImageId,
    PictureCrop? Crop,
    LegacyBox? Box,
    bool Drawn,
    bool Hidden,
    bool PrintObject,
    bool Grouped,
    IReadOnlyList<string> Constructs);

/// <summary>A frame of a sheet's drawing part, and what it has to do with the legacy drawing (FS-01 §4.13).</summary>
/// <param name="Frame">The frame.</param>
/// <param name="StandsFor">
/// The legacy shape it stands for, or <see langword="null"/>: the one of the object or control whose
/// <c>@shapeId</c> is the frame's <c>cNvPr/@id</c>, else <c>a14:compatExt/@spid</c>. Such a frame says where
/// among the others that shape is painted, and shows nothing by itself.
/// </param>
/// <param name="Twin">
/// <c>a14:cameraTool/@spid</c>, or <see langword="null"/>. Such a picture is the one that is printed, and
/// the legacy shape of that id is not.
/// </param>
/// <param name="Members">The same of the members of a group at any depth, of those that have such an id.</param>
internal sealed record AnchoredFrame(
    DrawingFrame Frame,
    string? StandsFor,
    string? Twin,
    IReadOnlyDictionary<GroupMember, LegacyLink> Members);

/// <summary>What one content element of a drawing part says about the legacy drawing.</summary>
/// <param name="listed">
/// The legacy shapes of the objects and controls that the sheet lists (<see cref="SheetObjects.Listed"/>), or
/// <see langword="null"/> for none.
/// </param>
/// <param name="members">
/// Where a group enters its members that say something, or <see langword="null"/> for an element that stands
/// in none.
/// </param>
internal sealed class LegacyLink(IReadOnlySet<string>? listed, Dictionary<GroupMember, LegacyLink>? members = null)
{
    private string? _byId;
    private string? _named;

    /// <summary>The same for a member of the group this element is.</summary>
    internal IReadOnlySet<string>? Listed => listed;

    /// <inheritdoc cref="AnchoredFrame.Members"/>
    /// <remarks>By reference: two members of a group may state the same.</remarks>
    internal Dictionary<GroupMember, LegacyLink> Members { get; } = members ?? new(ReferenceEqualityComparer.Instance);

    /// <inheritdoc cref="AnchoredFrame.StandsFor"/>
    /// <remarks>
    /// The id comes first. A strict workbook writes no <c>a14:compatExt</c> for many of its stand-ins, and on
    /// a copied sheet the one it writes still names the shape of the first sheet (FS-03 OPEN-53).
    /// </remarks>
    internal string? StandsFor => _byId ?? _named;

    /// <inheritdoc cref="AnchoredFrame.Twin"/>
    internal string? Twin { get; private set; }

    /// <summary>Reads the <c>@id</c> of an <c>xdr:cNvPr</c>.</summary>
    /// <param name="reader">The reader, on the element.</param>
    internal void ReadId(XmlReader reader)
    {
        if (listed is { Count: > 0 }
            && reader.GetAttribute("id") is { } id
            && SheetObjects.ShapeName(id) is var shape
            && listed.Contains(shape))
        {
            _byId ??= shape;
        }
    }

    /// <summary>
    /// Reads a child of an <c>xdr:cNvPr</c>: <c>a:extLst/a:ext/a14:compatExt</c>.
    /// </summary>
    /// <param name="reader">The reader, on the child.</param>
    /// <returns>Whether the child was an <c>a:extLst</c>, which is then read to its end.</returns>
    internal bool ReadStandIn(XmlReader reader)
    {
        if (!Is(reader, OoxmlNamespaces.DrawingMl, "extLst"))
        {
            return false;
        }

        XmlSubtree.Children(reader, () =>
        {
            if (!Is(reader, OoxmlNamespaces.DrawingMl, "ext"))
            {
                return false;
            }

            XmlSubtree.Children(reader, () =>
            {
                if (Is(reader, OoxmlNamespaces.DrawingMl2010, "compatExt"))
                {
                    _named ??= reader.GetAttribute("spid");
                }

                return false;
            });
            return true;
        });
        return true;
    }

    /// <summary>Looks at any element inside an <c>xdr:pic</c> and takes no step.</summary>
    /// <param name="reader">The reader, on the element.</param>
    internal void VisitPicture(XmlReader reader)
    {
        if (Is(reader, OoxmlNamespaces.DrawingMl2010, "cameraTool"))
        {
            Twin ??= reader.GetAttribute("spid");
        }
    }

    private static bool Is(XmlReader reader, string space, string name) =>
        string.Equals(reader.LocalName, name, StringComparison.Ordinal)
        && string.Equals(reader.NamespaceURI, space, StringComparison.Ordinal);
}
