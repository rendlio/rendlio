using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-19 §9.4's way from a SmartArt frame to its finished drawing.
/// </summary>
/// <remarks>
/// <para>
/// The frame names four parts, and none of them says where a shape stands: the data, the layout, the colours
/// and the style. Excel lays the diagram out from them, and writes the result beside them as a fifth part of
/// ordinary shapes. The data names that part, in an extension, by a relationship <em>of the drawing part</em>:
/// <c>dgm:extLst/a:ext/dsp:dataModelExt/@relId</c>.
/// </para>
/// <para>
/// A diagram is read once for every frame that names it, so that a file whose frames share one large drawing
/// pays the run's time and memory for each of them, as if it had written the shapes out.
/// </para>
/// </remarks>
internal static class DiagramParts
{
    /// <summary>Reads the diagram a frame names.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; a malformed part is W1005 there.</param>
    /// <param name="sheetName">The sheet the frame stands on.</param>
    /// <param name="source">The drawing part, whose relationships the two ids are.</param>
    /// <param name="dataId"><c>dgm:relIds/@r:dm</c>.</param>
    /// <param name="theme">The workbook's theme, or null.</param>
    /// <returns>
    /// The diagram, or <see langword="null"/> when the file brings no finished drawing of it, or one without a
    /// shape: nothing can be drawn then, and the frame is reported as it was.
    /// </returns>
    internal static DiagramContent? Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string sheetName,
        string source,
        string dataId,
        ResolvedTheme? theme)
    {
        if (graph.Related(source, dataId)?.Part is not { } dataPart
            || Read(dataPart, (reader, drawingMl) => ReadData(reader, drawingMl)) is not { DrawingId: { } drawingId } data
            || graph.Related(source, drawingId)?.Part is not { } drawingPart)
        {
            return null;
        }

        IReadOnlyList<GroupMember>? members = PartReader.Read(
            package,
            governor,
            report,
            drawingPart,
            PartRequirement.Optional,
            reader => DrawingReader.ParseDiagram(
                reader,
                report,
                ReportLocation.ForObject(null, drawingPart.Name),
                sheetName,
                governor,
                id => graph.Related(drawingPart.Name, id)?.Part?.Name,
                theme));

        return members is { Count: > 0 } ? new DiagramContent(data.Fill, data.Line, data.Effects, members) : null;

        T? Read<T>(OpcPart part, Func<XmlReader, DrawingMlReader, T> parse)
            where T : class =>
            PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.Optional,
                reader => parse(
                    reader,
                    new DrawingMlReader(
                        report,
                        ReportLocation.ForObject(null, part.Name),
                        theme,
                        id => graph.Related(part.Name, id)?.Part?.Name)));
    }

    /// <summary>What the diagram's data says about how it looks: its background, and where the drawing is.</summary>
    /// <param name="DrawingId"><c>dsp:dataModelExt/@relId</c>, or null.</param>
    /// <param name="Fill"><c>dgm:bg</c>'s fill.</param>
    /// <param name="Line"><c>dgm:whole/a:ln</c>.</param>
    /// <param name="Effects">The effect blocks of the two.</param>
    private sealed record Data(string? DrawingId, ShapeFill? Fill, ShapeLine? Line, ShapeEffects Effects);

    private static Data ReadData(XmlReader reader, DrawingMlReader drawingMl)
    {
        string? drawing = null;
        ShapeFill? fill = null;
        ShapeLine? line = null;
        StatedEffects effects = default;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!IsDiagram(reader, "dataModel"))
            {
                XmlSubtree.Skip(reader);
                continue;
            }

            XmlSubtree.Children(reader, () =>
            {
                if (IsDiagram(reader, "bg") || IsDiagram(reader, "whole"))
                {
                    XmlSubtree.Children(reader, Look);
                    return true;
                }

                if (IsDiagram(reader, "extLst"))
                {
                    XmlSubtree.Children(reader, () =>
                    {
                        XmlSubtree.Children(reader, () =>
                        {
                            if (reader.NamespaceURI == OoxmlNamespaces.DiagramShapes && reader.LocalName == "dataModelExt")
                            {
                                drawing ??= reader.GetAttribute("relId");
                            }

                            return false;
                        });
                        return true;
                    });
                    return true;
                }

                return false;
            });
        }

        return new Data(drawing, fill, line, effects.Over(ShapeEffects.None));

        bool Look()
        {
            if (reader.NamespaceURI != OoxmlNamespaces.DrawingMl)
            {
                return false;
            }

            if (DrawingMlReader.IsFill(reader.LocalName))
            {
                fill ??= drawingMl.ReadFill(reader);
                return true;
            }

            if (reader.LocalName == "ln")
            {
                line ??= drawingMl.ReadLine(reader);
                return true;
            }

            bool consumed;
            (effects, consumed) = drawingMl.Effects(reader, effects);
            return consumed;
        }
    }

    private static bool IsDiagram(XmlReader reader, string name) =>
        reader.NamespaceURI == OoxmlNamespaces.DiagramDrawing && reader.LocalName == name;
}
