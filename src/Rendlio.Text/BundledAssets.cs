using System.Collections.Immutable;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Rendlio.Text;

/// <summary>
/// Reads the FS-06 §2 bundled assets out of this assembly's manifest resources, and the
/// <c>Assets/manifest.json</c> that says what they are.
/// </summary>
/// <remarks>
/// <para>
/// The manifest is the single description of the vendored set: which faces exist, which family and
/// style each is, which upstream release it came from and what its bytes hash to
/// (<c>docs/adr/011-bundled-fonts-carlito-caladea.md</c>). It is read here rather than transcribed
/// into a C# table because two copies of a bill of materials drift, and the copy that drifts is
/// always the one nobody is looking at. <c>BundledAssetsTests</c> closes the loop the other way,
/// asserting every row against the bytes it claims and against the assembly's actual resource set,
/// so a re-vendoring that skips the manifest is a red build and so is the reverse.
/// </para>
/// <para>
/// Parsing is deliberately narrow. This file ships inside the assembly that reads it, so it is not
/// hostile input and needs none of the FS-12 guard machinery; what it does need is to fail loudly
/// and immediately when it disagrees with the build, rather than to hand back a half-populated set
/// that resolves fonts wrongly much later.
/// </para>
/// </remarks>
internal static class BundledAssets
{
    /// <summary>The manifest's own resource name, pinned by the <c>LogicalName</c> in the csproj.</summary>
    internal const string ManifestResourceName = "Rendlio.Text.Assets.manifest.json";

    /// <summary>The only <c>manifestVersion</c> this reader understands.</summary>
    private const int SupportedManifestVersion = 1;

    /// <summary>Characters in a lowercase-hex SHA-256 digest.</summary>
    private const int Sha256HexLength = 64;

    /// <summary>Deepest nesting the manifest has: root → components → component → value.</summary>
    private const int MaxJsonDepth = 8;

    /// <summary>The twenty-six faces, in manifest order (FS-06 §2).</summary>
    internal static ImmutableArray<BundledFontFace> Faces => Manifest.Faces;

    /// <summary>The five SIL OFL 1.1 texts, in manifest order (FS-06 §2).</summary>
    internal static ImmutableArray<BundledLicence> Licences => Manifest.Licences;

    /// <summary>Reads one manifest resource of this assembly in full.</summary>
    /// <param name="resourceName">The resource's logical name.</param>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">No resource of that name is embedded.</exception>
    internal static byte[] ReadResource(string resourceName)
    {
        Assembly self = typeof(BundledAssets).Assembly;

        using Stream stream = self.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Rendlio.Text is missing the embedded resource '{resourceName}'. "
                + "Assets/manifest.json lists it, so the build dropped an EmbeddedResource item.");

        // Manifest-resource streams are backed by the loaded image and always report their length,
        // so the whole thing can be sized once. ReadExactly rather than Read: a short read is a
        // corrupt assembly, not something to paper over with a loop that silently returns less.
        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }

    /// <summary>Reads one manifest resource of this assembly as UTF-8 text.</summary>
    /// <param name="resourceName">The resource's logical name.</param>
    /// <returns>The decoded text, line endings unchanged.</returns>
    /// <exception cref="InvalidOperationException">No resource of that name is embedded.</exception>
    internal static string ReadResourceText(string resourceName) =>
        Encoding.UTF8.GetString(ReadResource(resourceName));

    private static (ImmutableArray<BundledFontFace> Faces, ImmutableArray<BundledLicence> Licences) ReadManifest()
    {
        JsonDocumentOptions options = new()
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = MaxJsonDepth,
        };

        using var document = JsonDocument.Parse(ReadResource(ManifestResourceName), options);
        JsonElement root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("the root is not an object");
        }

        int version = RequiredInt(root, "manifestVersion");
        if (version != SupportedManifestVersion)
        {
            throw Malformed($"manifestVersion is {version}; this reader understands {SupportedManifestVersion}");
        }

        if (!root.TryGetProperty("components", out JsonElement components)
            || components.ValueKind != JsonValueKind.Array)
        {
            throw Malformed("'components' is missing or is not an array");
        }

        ImmutableArray<BundledFontFace>.Builder faces = ImmutableArray.CreateBuilder<BundledFontFace>();
        ImmutableArray<BundledLicence>.Builder licences = ImmutableArray.CreateBuilder<BundledLicence>();

        int index = 0;
        foreach (JsonElement component in components.EnumerateArray())
        {
            if (component.ValueKind != JsonValueKind.Object)
            {
                throw Malformed($"components[{index}] is not an object");
            }

            string kind = RequiredString(component, "kind", index);
            string family = RequiredString(component, "family", index);
            string licence = RequiredString(component, "licence", index);
            string resource = RequiredString(component, "resource", index);
            string sha256 = RequiredSha256(component, index);

            switch (kind)
            {
                case "font":
                    faces.Add(new BundledFontFace(
                        family,
                        RequiredBool(component, "bold", index),
                        RequiredBool(component, "italic", index),
                        RequiredString(component, "version", index),
                        licence,
                        LeafOf(RequiredString(component, "licenceFile", index)),
                        sha256,
                        resource));
                    break;

                case "licence":
                    licences.Add(new BundledLicence(
                        family,
                        licence,
                        LeafOf(RequiredString(component, "file", index)),
                        RequiredString(component, "copyright", index),
                        resource));
                    break;

                default:
                    throw Malformed($"components[{index}].kind is '{kind}'; expected 'font' or 'licence'");
            }

            index++;
        }

        return (faces.ToImmutable(), licences.ToImmutable());
    }

    /// <summary>
    /// The last segment of a manifest <c>file</c> path — the name the text ships under in a
    /// distribution's flat <c>licenses/</c> directory.
    /// </summary>
    /// <remarks>
    /// Split on <c>'/'</c> by hand rather than with <c>Path.GetFileName</c>, which also treats
    /// <c>'\'</c> as a separator on Windows and not on Linux (docs/DEVELOPMENT.md §6 row 2).
    /// Manifest paths are always forward-slashed, so the hand-rolled version has one answer
    /// everywhere and the framework one would have two.
    /// </remarks>
    private static string LeafOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string RequiredString(JsonElement element, string name, int index)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw Malformed($"components[{index}].{name} is missing or is not a string");
        }

        string text = value.GetString() ?? string.Empty;
        return text.Length == 0
            ? throw Malformed($"components[{index}].{name} is empty")
            : text;
    }

    private static bool RequiredBool(JsonElement element, string name, int index)
    {
        if (!element.TryGetProperty(name, out JsonElement value)
            || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
        {
            throw Malformed($"components[{index}].{name} is missing or is not a boolean");
        }

        return value.GetBoolean();
    }

    private static int RequiredInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out int number))
        {
            throw Malformed($"'{name}' is missing or is not a 32-bit integer");
        }

        return number;
    }

    private static string RequiredSha256(JsonElement element, int index)
    {
        string digest = RequiredString(element, "sha256", index);

        if (digest.Length != Sha256HexLength)
        {
            throw Malformed($"components[{index}].sha256 is {digest.Length} characters; expected {Sha256HexLength}");
        }

        foreach (char c in digest)
        {
            // Lowercase only. FS-08 §3 spells fonts[].sourceSha256 as lowercase hex, and this
            // value reaches it unchanged, so an uppercase digest here would serialize an IR that
            // differs from another machine's over nothing but case.
            if (c is (< '0' or > '9') and (< 'a' or > 'f'))
            {
                throw Malformed($"components[{index}].sha256 is not lowercase hex");
            }
        }

        return digest;
    }

    private static InvalidOperationException Malformed(string detail) =>
        new($"The embedded '{ManifestResourceName}' is malformed: {detail}.");

    /// <summary>
    /// Holds the one parse of the manifest.
    /// </summary>
    /// <remarks>
    /// A nested type rather than a static field on <see cref="BundledAssets"/> itself, for the
    /// reason <c>SandboxPolicy.ProcessPolicy</c> gives: static field initialisers run in
    /// declaration order, so an initialiser that reaches other statics is order-dependent in a way
    /// nothing in the file signals. Nesting it makes the order irrelevant and keeps the read lazy —
    /// a conversion that resolves every font from <c>--fonts-dir</c> never parses this at all.
    /// </remarks>
    private static class Manifest
    {
        private static readonly (ImmutableArray<BundledFontFace> Faces, ImmutableArray<BundledLicence> Licences) Contents =
            ReadManifest();

        internal static ImmutableArray<BundledFontFace> Faces => Contents.Faces;

        internal static ImmutableArray<BundledLicence> Licences => Contents.Licences;
    }
}
