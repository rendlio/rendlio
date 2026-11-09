using System.Reflection;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The sRGB ICC profile FS-07 §7 row 3 bundles, and the CC0 1.0 text that licenses it. Embedded in
/// this assembly; read from nowhere else, ever.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bundled, never fetched.</b> URS-SEC-02 and FS-00 §3 R3 make the engine offline, and
/// RENDLIO001 makes that analyzer-enforced — so the profile cannot be downloaded at run time, and
/// it is deliberately not downloaded at build time either. It is an <c>EmbeddedResource</c> for the
/// reason FS-06 §2's faces are (ADR-011): a file beside the assembly is a file a deployment can
/// edit and a single-file publish can drop, and either would make FS-07 §5's "made
/// device-independent by a single sRGB OutputIntent" conditional on how Rendlio Sheets was
/// packaged. Provenance, hashes and the licence verification are
/// <c>docs/adr/016-bundled-srgb-icc-profile.md</c> and <c>Assets/manifest.json</c>.
/// </para>
/// <para>
/// <b>The resource names are stated, not computed.</b> They are the runtime contract that
/// <c>Assets/manifest.json</c>'s <c>resource</c> column and <c>BundledIccProfileTests</c> both
/// spell out, and the SDK's default — <c>$(RootNamespace).&lt;dotted path&gt;</c> — happens to
/// produce exactly these strings today, which is what makes leaving it to the default dangerous:
/// renaming <c>Assets/Icc/</c> would silently rename them. Same trap and same treatment as
/// <c>Rendlio.Text</c>'s.
/// </para>
/// <para>
/// <b>Why the bytes are cached and the array is not handed out.</b> The profile is 736 bytes of
/// immutable asset read once per process; <see cref="Bytes"/> is a
/// <see cref="ReadOnlyMemory{T}"/> over that single copy so no caller can alter the profile every
/// later conversion in the process would emit. <c>Rendlio.Text</c>'s faces return a fresh
/// <c>byte[]</c> instead, because their declared handoff type is a mutable array (FS-06 §11.6);
/// this one has no such constraint.
/// </para>
/// </remarks>
internal static class BundledIccProfile
{
    /// <summary>The profile's logical resource name, as <c>Assets/manifest.json</c> records it.</summary>
    internal const string ProfileResourceName = "Rendlio.Render.Pdf.Assets.Icc.sRGB-v2-magic.icc";

    /// <summary>The CC0 1.0 text's logical resource name, likewise.</summary>
    internal const string LicenceResourceName =
        "Rendlio.Render.Pdf.Assets.Licenses.CompactIccProfiles-CC0.txt";

    /// <summary>The provenance manifest's logical resource name, likewise.</summary>
    internal const string ManifestResourceName = "Rendlio.Render.Pdf.Assets.manifest.json";

    /// <summary>
    /// The file name the profile ships under in a distribution, and the name it has upstream. Kept
    /// because <see cref="ProfileResourceName"/> is not a path and the ADR's re-derivation command
    /// names this.
    /// </summary>
    internal const string ProfileFileName = "sRGB-v2-magic.icc";

    private static readonly byte[] ProfileBytes = ReadResource(ProfileResourceName);

    private static readonly IccProfileHeader ParsedHeader = IccProfileHeader.Parse(ProfileBytes);

    /// <summary>The complete profile, byte for byte as vendored.</summary>
    internal static ReadOnlyMemory<byte> Bytes => ProfileBytes;

    /// <summary>
    /// Its header — the six fields <see cref="IccProfileHeader"/> reads, of which FS-07 §7 row 3
    /// needs two.
    /// </summary>
    internal static IccProfileHeader Header => ParsedHeader;

    /// <summary>Reads the CC0 1.0 text out of the assembly, line endings unchanged.</summary>
    /// <returns>The full text.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing from the assembly.</exception>
    internal static string ReadLicenceText() => Encoding.UTF8.GetString(ReadResource(LicenceResourceName));

    /// <summary>Reads the provenance manifest out of the assembly.</summary>
    /// <returns>The manifest JSON.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing from the assembly.</exception>
    internal static string ReadManifestJson() => Encoding.UTF8.GetString(ReadResource(ManifestResourceName));

    /// <summary>Reads one manifest resource of this assembly whole.</summary>
    /// <param name="resourceName">The resource's logical name.</param>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">No resource of that name is embedded.</exception>
    private static byte[] ReadResource(string resourceName)
    {
        Assembly self = typeof(BundledIccProfile).Assembly;

        using Stream stream = self.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Rendlio.Render.Pdf is missing the embedded resource '{resourceName}'. "
                + "Assets/manifest.json lists it, so the build dropped an EmbeddedResource item.");

        // Manifest-resource streams are backed by the loaded image and always report their length,
        // so the whole thing can be sized once. ReadExactly rather than Read: a short read is a
        // corrupt assembly, not something to paper over with a loop that silently returns less.
        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }
}
