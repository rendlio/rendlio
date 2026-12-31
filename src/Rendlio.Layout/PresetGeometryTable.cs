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
/// it does for the icons: the asset is 121 definitions rather than 51 glyphs.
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

    /// <summary>FS-19 §2.1's preset table, parsed.</summary>
    internal static PresetGeometryAsset Asset => Bundled.Value;

    /// <summary>Looks up one preset's definition — FS-19 §2.1's tier-1 test.</summary>
    /// <param name="prst">The <c>a:prstGeom/@prst</c> value read from the file.</param>
    /// <param name="definition">The definition, or <see langword="null"/> when it is not in tier 1.</param>
    /// <returns>
    /// <see langword="false"/> for a preset the table does not carry, which is FS-19 §2.1's
    /// <c>F-LAY-shape-geometry-other</c> arm: nothing is drawn in the outline, W4201 names the
    /// preset, and the frame's text body still draws. The miss is not an error here — the honest
    /// flag is the specified behaviour.
    /// </returns>
    /// <remarks>
    /// One entry is not handed out as the standard states it: <c>pie</c>, whose <c>a:rect</c> is
    /// <c>l="il" t="ir" r="it" b="ib"</c>, the top and the right exchanged. Excel puts the text into the rectangle
    /// that <c>it</c> and <c>ir</c> give where they belong (FS-19 §7.1, measured). <see cref="Asset"/> keeps the
    /// standard's own words.
    /// </remarks>
    internal static bool TryGet(
        string prst,
        [NotNullWhen(true)] out PresetGeometryDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(prst);
        if (!Asset.TryGet(prst, out definition))
        {
            return false;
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
    internal static byte[] ReadResource()
    {
        Assembly self = typeof(PresetGeometryTable).Assembly;

        using Stream stream = self.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Rendlio.Layout is missing the embedded resource '{ResourceName}'. "
                + $"It is '{SourcePath}', pulled in by an EmbeddedResource item in the project file "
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
