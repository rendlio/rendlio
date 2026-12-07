using System.Collections.Immutable;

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
    /// <exception cref="ArgumentException">
    /// A path's command carries the wrong number of arguments for the command it names, or a path
    /// does not begin with a <c>moveTo</c>. Both are shapes the markup cannot have — the schema
    /// fixes each command's <c>pt</c> count and §20.1.9.14 gives a path no current point until a
    /// <c>moveTo</c> — so a caller that produced one has mis-adapted its reader rather than met a
    /// file this module has a disposition for. FS-19 §2.3 rule 7's refusals are for the file's
    /// content; this is about the call.
    /// </exception>
    internal static PresetGeometryDefinition ToDefinition(
        ImmutableArray<GeometryGuide> adjustValues,
        ImmutableArray<GeometryGuide> guides,
        GeometryTextRect? textRect,
        ImmutableArray<GeometryPath> paths)
    {
        foreach (GeometryPath path in paths)
        {
            if (path.Commands.IsDefaultOrEmpty)
            {
                throw new ArgumentException(
                    "A custGeom path with no command draws nothing; omit the path instead.",
                    nameof(paths));
            }

            if (path.Commands[0].Command != GeometryCommand.MoveTo)
            {
                throw new ArgumentException(
                    $"A custGeom path begins with '{path.Commands[0].Command}'; there is no current "
                        + "point until a moveTo gives it one (§20.1.9.14, FS-08 §3.1).",
                    nameof(paths));
            }

            foreach (GeometryPathCommand command in path.Commands)
            {
                int arity = GeometryPathCommand.Arity(command.Command);
                if (command.Args.Length != arity)
                {
                    throw new ArgumentException(
                        FormattableString.Invariant(
                            $"A custGeom '{command.Command}' has {command.Args.Length} argument(s) and takes {arity}."),
                        nameof(paths));
                }
            }
        }

        return new PresetGeometryDefinition(
            Name,
            adjustValues.IsDefault ? [] : adjustValues,
            guides.IsDefault ? [] : guides,
            textRect,
            paths.IsDefault ? [] : paths);
    }
}
