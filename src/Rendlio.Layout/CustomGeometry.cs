using System.Collections.Immutable;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// An <c>a:custGeom</c> as this module reads it: the same four parts a preset definition has, so
/// FS-19 §2.3 rule 6's "<c>custGeom</c> is evaluated by the same machinery" is one code path and not
/// two (ECMA-376 Part 1 §20.1.9.8).
/// </summary>
/// <remarks>
/// <para>
/// <b>A small DTO mirroring the markup, deliberately.</b> This front has no reader: RE-1162 phase 2
/// is what publishes a drawing's shapes off <c>Rendlio.Ooxml</c>, and it runs in parallel with this
/// one. So the input is defined here in the shape the markup has — guides, adjustments, a text
/// rectangle and paths as command tokens with argument strings — and phase 4a adapts the model
/// record onto it. The seam is the DTO rather than the model type for two reasons that outlast the
/// parallelism: FS-00 §4 puts LAYOUT at stage 5, so naming a Drawing model record here would tie
/// the geometry engine to the shape of stage 1's output; and the arguments have to arrive as the
/// <em>text</em> the file wrote, because <c>ST_AdjCoordinate</c> is a union of a number and a guide
/// name and only the evaluator can tell which one a token is.
/// </para>
/// <para>
/// <b>Nothing here is preset-specific</b>, which is why <see cref="ToDefinition"/> produces a
/// <see cref="PresetGeometryDefinition"/> rather than a parallel type: the record is named for the
/// table it was written for, but its four fields are exactly DrawingML's geometry, and a custom
/// geometry differs only in where the <c>pathLst</c> came from. FS-19 §2.3 rule 6 reports both
/// under <c>F-LAY-shape</c> for the same reason.
/// </para>
/// </remarks>
internal static class CustomGeometry
{
    /// <summary>
    /// The name a custom geometry is reported and diagnosed under.
    /// </summary>
    /// <remarks>
    /// Not a <c>ST_ShapeType</c> value — no <c>@prst</c> exists for a custom geometry — and chosen
    /// to be one: a refusal's detail names the geometry it came from, and
    /// <c>custGeom</c> is what the file called it.
    /// </remarks>
    internal const string Name = "custGeom";

    /// <summary>
    /// The shape coordinate space of a custom geometry is EMU, 12,700 to the point (FS-19 §2.3 rule 3): a path
    /// without a grid of its own states its points in them, and a formula its lengths.
    /// </summary>
    internal const double UnitsPerPoint = 12_700.0;

    /// <summary>
    /// Builds a definition from an <c>a:custGeom</c>'s own parts.
    /// </summary>
    /// <param name="adjustValues">
    /// <c>a:avLst</c>'s guides, in document order — each a <c>val</c> formula (§20.1.9.5). Empty
    /// when the element is absent or empty, which is the common case in a real file.
    /// </param>
    /// <param name="guides"><c>a:gdLst</c>'s guides, in the order they must be evaluated.</param>
    /// <param name="textRect"><c>a:rect</c>, or <see langword="null"/> when the markup states none.</param>
    /// <param name="paths"><c>a:pathLst</c>'s paths, in paint order.</param>
    /// <returns>The definition, ready for <see cref="ShapeOutline.TryBuild"/>.</returns>
    /// <remarks>
    /// <para>
    /// <b>Nothing here screens the paths, deliberately.</b> An <c>a:pathLst</c> is the file's own
    /// content, and FS-19 §2.3 rule 7 gives this module one disposition for content it cannot walk:
    /// a <see cref="GeometryRefusal"/> from <see cref="ShapeOutline.TryBuild"/> at the command it
    /// stops on, not an exception a hostile file could reach at will (FS-12 §4). The two shapes a
    /// screen here would have rejected are both shapes the markup admits, which is the reason:
    /// §20.1.9.15's schema fragment declares <c>CT_Path2D</c> as an <c>xsd:choice</c> with
    /// <c>minOccurs="0" maxOccurs="unbounded"</c> over the six commands, so a path with no commands
    /// and a path whose first command is not a <c>moveTo</c> are both writable by a conformant
    /// producer. The empty one draws nothing and yields no subpath; the other refuses the shape
    /// under <b>FS-19 OPEN-33</b>, because what Excel draws without a current point is not known
    /// here and is not invented.
    /// </para>
    /// <para>
    /// <b><see cref="PresetGeometryAsset"/> keeps the opposite disposition for the same two shapes</b>,
    /// and its own remarks say why: that table ships inside the assembly that reads it, so a
    /// malformed asset is a defect in this repository and is thrown at load rather than reported.
    /// The asymmetry is the input, not the check.
    /// </para>
    /// </remarks>
    internal static PresetGeometryDefinition ToDefinition(
        ImmutableArray<GeometryGuide> adjustValues,
        ImmutableArray<GeometryGuide> guides,
        GeometryTextRect? textRect,
        ImmutableArray<GeometryPath> paths)
    {
        return new PresetGeometryDefinition(
            Name,
            adjustValues.IsDefault ? [] : adjustValues,
            guides.IsDefault ? [] : guides,
            textRect,
            paths.IsDefault ? [] : paths)
        {
            UnitsPerPoint = UnitsPerPoint,
        };
    }
}
