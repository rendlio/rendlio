using System.Reflection;

namespace Rendlio.Layout;

/// <summary>
/// The one copy of FS-04 §5.10's glyph asset the engine renders from: <c>spec/icons/cf-icons.json</c>
/// as an embedded resource of this assembly.
/// </summary>
/// <remarks>
/// <para>
/// Embedded rather than read from disk because FS-00 §3 R3 admits I/O in PARSE and EMIT only, and
/// the CF paint pass is neither. It also removes path resolution from the contract entirely: there
/// is no search order to document, no deployment in which the glyphs are absent or have been edited,
/// and a single-file publish cannot lose them.
/// </para>
/// <para>
/// The parse is lazy and happens once. A conversion of a workbook with no icon-set rule — the common
/// case — never touches this at all.
/// </para>
/// </remarks>
internal static class CfIcons
{
    /// <summary>
    /// The asset's resource name, pinned by the <c>LogicalName</c> in this project's csproj.
    /// </summary>
    internal const string ResourceName = "Rendlio.Layout.cf-icons.json";

    /// <summary>The path the asset is committed at, for error messages and for the tests.</summary>
    internal const string SourcePath = "spec/icons/cf-icons.json";

    /// <summary>FS-04 §5.10's glyph table, parsed.</summary>
    internal static CfIconAsset Asset => Bundled.Value;

    /// <summary>Reads the embedded asset's bytes.</summary>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">The resource is not embedded in this assembly.</exception>
    internal static byte[] ReadResource()
    {
        Assembly self = typeof(CfIcons).Assembly;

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
    /// A nested type rather than a static field on <see cref="CfIcons"/> itself, for the reason
    /// <c>BundledAssets.Manifest</c> gives: static field initialisers run in declaration order, so an
    /// initialiser that reaches other statics is order-dependent in a way nothing in the file
    /// signals. Nesting it makes the order irrelevant and keeps the read lazy.
    /// </remarks>
    private static class Bundled
    {
        internal static CfIconAsset Value { get; } = CfIconAsset.Parse(ReadResource(), SourcePath);
    }
}
