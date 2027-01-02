using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rendlio.Layout;

/// <summary>
/// The one copy of FS-19 §2.1's preset table the engine draws from:
/// <c>spec/drawing/preset-geometries.json</c> as an embedded resource of this assembly.
/// </summary>
/// <remarks>
/// <para>
/// Embedded rather than read from disk because FS-00 §3 R3 admits I/O in PARSE and EMIT only, and
/// the shape paint pass is neither. It also removes path resolution from the contract entirely:
/// there is no geometries-directory option, no probing order, no deployment in which the
/// definitions are absent or have been edited, and a single-file publish cannot lose them. The
/// same reason and the same shape as <see cref="CfIcons"/>.
/// </para>
/// <para>
/// The parse is lazy and happens once. A conversion of a workbook with no drawing part — or with
/// one holding only pictures and charts — never touches this at all, which matters here more than
/// it does for the icons: the asset is 186 definitions rather than 51 glyphs.
/// </para>
/// </remarks>
internal static class PresetGeometryTable
{
    /// <summary>
    /// The asset's resource name, pinned by the <c>LogicalName</c> in this project's csproj.
    /// </summary>
    internal const string ResourceName = "Rendlio.Layout.preset-geometries.json";

    /// <summary>The path the asset is committed at, for error messages and for the tests.</summary>
    internal const string SourcePath = "spec/drawing/preset-geometries.json";

    /// <summary>The preset whose text rectangle the standard's file states with two sides exchanged.</summary>
    private const string Pie = "pie";

    /// <summary>
    /// The one preset of <c>ST_ShapeType</c> the standard's file leaves out: <c>downArrow</c> with its head at the top,
    /// from the corner and in the direction Excel draws it (FS-19 §2.2, measured at three pairs of adjusts).
    /// </summary>
    private static readonly PresetGeometryDefinition UpArrow = new(
        "upArrow",
        [new("adj1", "val 50000"), new("adj2", "val 50000")],
        [
            new("maxAdj2", "*/ 100000 h ss"),
            new("a1", "pin 0 adj1 100000"),
            new("a2", "pin 0 adj2 maxAdj2"),
            new("y2", "*/ ss a2 100000"),
            new("dx1", "*/ w a1 200000"),
            new("x1", "+- hc 0 dx1"),
            new("x2", "+- hc dx1 0"),
            new("dy1", "*/ x1 y2 wd2"),
            new("y1", "+- y2 0 dy1"),
        ],
        new GeometryTextRect("x1", "y1", "x2", "b"),
        [
            new GeometryPath(
                0,
                0,
                GeometryPathFill.Norm,
                Stroke: true,
                ExtrusionOk: true,
                [
                    new(GeometryCommand.MoveTo, ["l", "y2"]),
                    new(GeometryCommand.LnTo, ["hc", "t"]),
                    new(GeometryCommand.LnTo, ["r", "y2"]),
                    new(GeometryCommand.LnTo, ["x2", "y2"]),
                    new(GeometryCommand.LnTo, ["x2", "b"]),
                    new(GeometryCommand.LnTo, ["x1", "b"]),
                    new(GeometryCommand.LnTo, ["x1", "y2"]),
                    new(GeometryCommand.Close, []),
                ]),
        ]);

    /// <summary>FS-19 §2.1's preset table, parsed.</summary>
    internal static PresetGeometryAsset Asset => Bundled.Value;

    /// <summary>Looks up one preset's definition (FS-19 §2.1).</summary>
    /// <param name="prst">The <c>a:prstGeom/@prst</c> value read from the file.</param>
    /// <param name="definition">The definition, or <see langword="null"/> when no preset has this name.</param>
    /// <returns>
    /// <see langword="false"/> for a name outside <c>ST_ShapeType</c>, which is FS-19 §2.1's
    /// <c>F-LAY-shape-geometry-other</c> arm: nothing is drawn in the outline, W4201 names the
    /// preset, and the frame's text body still draws. The miss is not an error here — the honest
    /// flag is the specified behaviour.
    /// </returns>
    /// <remarks>
    /// Two are not handed out as the standard's file states them, and <see cref="Asset"/> keeps its own words:
    /// <c>pie</c>, whose <c>a:rect</c> is <c>l="il" t="ir" r="it" b="ib"</c>, the top and the right exchanged — Excel
    /// puts the text into the rectangle that <c>it</c> and <c>ir</c> give where they belong (FS-19 §7.1, measured) —
    /// and <c>upArrow</c>, which the file leaves out.
    /// </remarks>
    internal static bool TryGet(
        string prst,
        [NotNullWhen(true)] out PresetGeometryDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(prst);
        if (!Asset.TryGet(prst, out definition))
        {
            definition = prst == UpArrow.Name ? UpArrow : null;
            return definition is not null;
        }

        if (prst == Pie && definition.TextRect is { } stated)
        {
            definition = definition with { TextRect = stated with { Top = stated.Right, Right = stated.Top } };
        }

        return true;
    }

    /// <summary>Reads the embedded asset's bytes.</summary>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">The resource is not embedded in this assembly.</exception>
    internal static byte[] ReadResource() => ReadResource(ResourceName, SourcePath);

    /// <summary>Reads the bytes of an asset that is embedded in this assembly.</summary>
    /// <param name="name">Its resource name.</param>
    /// <param name="path">The path it is committed at.</param>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">The resource is not embedded in this assembly.</exception>
    internal static byte[] ReadResource(string name, string path)
    {
        Assembly self = typeof(PresetGeometryTable).Assembly;

        using Stream stream = self.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(
                $"Rendlio.Layout is missing the embedded resource '{name}'. "
                + $"It is '{path}', pulled in by an EmbeddedResource item in the project file "
                + "that the build must have dropped.");

        // Manifest-resource streams are backed by the loaded image and always report their length,
        // so the whole thing can be sized once. ReadExactly rather than Read: a short read is a
        // corrupt assembly, not something to paper over with a loop that silently returns less.
        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }

    /// <summary>
    /// Holds the one parse of the asset.
    /// </summary>
    /// <remarks>
    /// A nested type rather than a static field on <see cref="PresetGeometryTable"/> itself, for
    /// the reason <c>CfIcons.Bundled</c> gives: static field initialisers run in declaration order,
    /// so an initialiser that reaches other statics is order-dependent in a way nothing in the file
    /// signals. Nesting it makes the order irrelevant and keeps the read lazy.
    /// </remarks>
    private static class Bundled
    {
        internal static PresetGeometryAsset Value { get; } =
            PresetGeometryAsset.Parse(ReadResource(), SourcePath);
    }
}
