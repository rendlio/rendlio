using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// What a finished release holds, read out of the finished files. A bill of materials written from the
/// dependency graph alone names what was resolved, and a package can be resolved and leave no file:
/// 1.0.2's list named one such package and six test files (<c>docs/adr/022</c>).
/// <para>
/// The tool package is the one that is read, because it is the whole: each archive and the container
/// image are the same publish for one platform. What only they carry comes in beside it, the .NET runtime
/// of the self-contained archives and the files of the image.
/// </para>
/// </summary>
/// <param name="Display">The package's path as the caller spelled it, for messages.</param>
/// <param name="Packages">The NuGet packages that left a file in it, as <c>id/version</c> in lower case.</param>
/// <param name="Hashes">SHA-256 of every file in it and of every resource embedded in its assemblies.</param>
/// <param name="Libraries">Every native library in it, with its runtime identifier.</param>
/// <param name="Runtimes">The .NET runtime of each self-contained archive: identifier and version.</param>
/// <param name="ImageHashes">SHA-256 of every file the container image carries, or empty when none was given.</param>
internal sealed record ReleaseContents(
    string Display,
    IReadOnlySet<string> Packages,
    IReadOnlySet<string> Hashes,
    IReadOnlyList<ReleaseLibrary> Libraries,
    IReadOnlyList<(string Rid, string Version)> Runtimes,
    IReadOnlySet<string> ImageHashes)
{
    /// <summary>Reads the package, the runtime configurations and the image's file list.</summary>
    /// <param name="package">The <c>.nupkg</c>.</param>
    /// <param name="display">Its path as the caller spelled it.</param>
    /// <param name="selfContained">One <c>rid</c> and <c>.runtimeconfig.json</c> per archive.</param>
    /// <param name="imageFiles">What <c>sha256sum</c> printed for the files of the image, or null.</param>
    /// <exception cref="InvalidDataException">One of them is not what it should be.</exception>
    internal static ReleaseContents Read(
        string package,
        string display,
        IReadOnlyList<(string Rid, string Path)> selfContained,
        string? imageFiles)
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var libraries = new List<ReleaseLibrary>();
        HashSet<string>? packages = null;

        using ZipArchive archive = ZipFile.OpenRead(package);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.Name.Length > 0))
        {
            byte[] bytes = ReadAll(entry);
            hashes.Add(Sha256(bytes));

            string[] parts = entry.FullName.Split('/');
            if (parts.Length > 3 && parts[^4] == "runtimes" && parts[^2] == "native")
            {
                libraries.Add(new ReleaseLibrary(parts[^3], entry.Name, bytes));
            }
            else if (entry.Name.EndsWith(".deps.json", StringComparison.Ordinal))
            {
                packages = PackagesWithFiles(bytes);
            }
            else if (entry.Name.EndsWith(".dll", StringComparison.Ordinal))
            {
                hashes.UnionWith(ResourceHashes(bytes));
            }
        }

        return new ReleaseContents(
            display,
            packages ?? throw new InvalidDataException("no .deps.json in the package"),
            hashes,
            libraries,
            [.. selfContained.Select(static one => (one.Rid, RuntimeVersion(one.Path)))],
            imageFiles is null ? new HashSet<string>() : ListedHashes(File.ReadAllLines(imageFiles)));
    }

    /// <summary>The packages of a <c>.deps.json</c> that have at least one file to load.</summary>
    private static HashSet<string> PackagesWithFiles(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        JsonElement libraries = root.GetProperty("libraries");
        return
        [
            .. root.GetProperty("targets").EnumerateObject()
                .SelectMany(static target => target.Value.EnumerateObject())
                .Where(library => libraries.GetProperty(library.Name).GetProperty("type").GetString() == "package")
                .Where(static library => library.Value.EnumerateObject().Any(static group =>
                    group.Name is "runtime" or "native" or "resources" or "runtimeTargets"
                    && group.Value.EnumerateObject().Any()))
                .Select(static library => library.Name.ToLowerInvariant()),
        ];
    }

    /// <summary>SHA-256 of every resource embedded in an assembly; none for a native library.</summary>
    private static List<string> ResourceHashes(byte[] assembly)
    {
        var hashes = new List<string>();
        using var image = new PEReader(new MemoryStream(assembly));
        if (!image.HasMetadata || image.PEHeaders.CorHeader is not { ResourcesDirectory.Size: > 0 } header)
        {
            return hashes;
        }

        MetadataReader metadata = image.GetMetadataReader();
        PEMemoryBlock section = image.GetSectionData(header.ResourcesDirectory.RelativeVirtualAddress);
        foreach (ManifestResource resource in metadata.ManifestResources.Select(metadata.GetManifestResource)
            .Where(static resource => resource.Implementation.IsNil))
        {
            BlobReader reader = section.GetReader((int)resource.Offset, section.Length - (int)resource.Offset);
            hashes.Add(Sha256(reader.ReadBytes(reader.ReadInt32())));
        }

        return hashes;
    }

    /// <summary>The version of the runtime a self-contained publish carries inside itself.</summary>
    private static string RuntimeVersion(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.TryGetProperty("runtimeOptions", out JsonElement options)
            && options.TryGetProperty("includedFrameworks", out JsonElement frameworks)
            && frameworks.EnumerateArray().FirstOrDefault(static framework =>
                framework.GetProperty("name").GetString() == "Microsoft.NETCore.App") is { ValueKind: JsonValueKind.Object } core
            && core.GetProperty("version").GetString() is { Length: > 0 } version
            ? version
            : throw new InvalidDataException("a runtime configuration that includes no Microsoft.NETCore.App is not of a self-contained publish");
    }

    private static HashSet<string> ListedHashes(string[] lines)
    {
        HashSet<string> hashes =
            [.. lines.Select(static line => line.Split(' ')[0]).Where(static word => word.Length == 64)];
        return hashes.Count > 0 ? hashes : throw new InvalidDataException("the image's file list names no file");
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream((int)entry.Length);
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <summary>One native library of a release.</summary>
/// <param name="Rid">The runtime identifier of its folder.</param>
/// <param name="Name">Its file name.</param>
/// <param name="Bytes">Its content.</param>
internal sealed record ReleaseLibrary(string Rid, string Name, byte[] Bytes)
{
    /// <summary>Whether this is the library a crate of that name builds, as each platform spells it.</summary>
    internal bool IsBuiltFrom(string crate)
    {
        string stem = crate.Replace('-', '_');
        return Path.GetFileNameWithoutExtension(Name) is { } name && (name == stem || name == "lib" + stem);
    }

    /// <summary>
    /// Whether the library names a source file of that crate, which Rust writes for every place that can
    /// panic. A crate without one can still be linked, so only the presence proves something.
    /// </summary>
    internal bool NamesSourceOf(CrateAttestation crate)
    {
        ReadOnlySpan<byte> library = Bytes;
        string folder = $"{crate.Name}-{crate.Version}";
        return library.IndexOf(System.Text.Encoding.ASCII.GetBytes($"/{folder}/")) >= 0
            || library.IndexOf(System.Text.Encoding.ASCII.GetBytes($"\\{folder}\\")) >= 0;
    }

    /// <summary>SHA-256 of the file.</summary>
    internal string Hash => Convert.ToHexStringLower(SHA256.HashData(Bytes));
}
