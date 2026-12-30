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
/// image are the same publish for one platform. What only they carry comes in beside it: the .NET runtime
/// of the self-contained archives, and what the image brings of its own.
/// </para>
/// </summary>
/// <param name="Display">The package's path as the caller spelled it, for messages.</param>
/// <param name="Packages">The NuGet packages that left a file in it, as <c>id/version</c> in lower case.</param>
/// <param name="Hashes">SHA-256 of every file in it and of every resource embedded in its assemblies.</param>
/// <param name="Libraries">Every native library in it, with its runtime identifier.</param>
/// <param name="Runtimes">The .NET runtime of each self-contained archive: identifier and version.</param>
/// <param name="Image">The container image, or null when none was given.</param>
internal sealed record ReleaseContents(
    string Display,
    IReadOnlySet<string> Packages,
    IReadOnlySet<string> Hashes,
    IReadOnlyList<ReleaseLibrary> Libraries,
    IReadOnlyList<(string Rid, string Version)> Runtimes,
    ReleaseImage? Image)
{
    /// <summary>Reads the package, the runtime configurations and what was asked of the image.</summary>
    /// <param name="package">The <c>.nupkg</c>.</param>
    /// <param name="display">Its path as the caller spelled it.</param>
    /// <param name="selfContained">One <c>rid</c> and <c>.runtimeconfig.json</c> per archive.</param>
    /// <param name="image">Where the answers of the container image are, or null.</param>
    /// <exception cref="InvalidDataException">One of them is not what it should be.</exception>
    internal static ReleaseContents Read(
        string package,
        string display,
        IReadOnlyList<(string Rid, string Path)> selfContained,
        ImageAnswers? image)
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
            image is null
                ? null
                : ReleaseImage.Read(File.ReadAllLines(image.Files), File.ReadAllLines(image.Runtimes), image.Base));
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

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream((int)entry.Length);
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <summary>The three things a release asks its container image, as the command line gives them.</summary>
/// <param name="Files">The file with what <c>sha256sum</c> printed for the program's folder.</param>
/// <param name="Runtimes">The file with what <c>dotnet --list-runtimes</c> printed.</param>
/// <param name="Base">The image it is built on, <c>name:tag@sha256:digest</c>.</param>
internal sealed record ImageAnswers(string Files, string Runtimes, string Base);

/// <summary>
/// The container image. It holds the same program as the other downloads and brings more: a .NET of its
/// own, whose version is the base image's and not the SDK's, and a Linux system under it.
/// </summary>
/// <param name="Hashes">SHA-256 of every file in the program's folder.</param>
/// <param name="Frameworks">The shared frameworks of its .NET, with their versions.</param>
/// <param name="BaseName">The image it is built on, without tag and digest.</param>
/// <param name="BaseTag">That image's tag.</param>
/// <param name="BaseDigest">Its SHA-256 digest, in hex.</param>
internal sealed record ReleaseImage(
    IReadOnlySet<string> Hashes,
    IReadOnlyList<(string Name, string Version)> Frameworks,
    string BaseName,
    string BaseTag,
    string BaseDigest)
{
    /// <summary>The platform the image is published for, and the only one.</summary>
    internal const string Rid = "linux-x64";

    /// <summary>Reads the three answers.</summary>
    /// <exception cref="InvalidDataException">One of them says nothing.</exception>
    internal static ReleaseImage Read(string[] files, string[] runtimes, string reference)
    {
        HashSet<string> hashes =
            [.. files.Select(static line => line.Split(' ')[0]).Where(static word => word.Length == 64)];
        if (hashes.Count == 0)
        {
            throw new InvalidDataException("the image's file list names no file");
        }

        // Microsoft.NETCore.App 10.0.16 [/usr/share/dotnet/shared/Microsoft.NETCore.App]
        (string Name, string Version)[] frameworks =
        [
            .. runtimes.Select(static line => line.Split(' '))
                .Where(static words => words.Length > 2 && words[2].StartsWith('['))
                .Select(static words => (words[0], words[1])),
        ];
        if (!frameworks.Any(static framework => framework.Name == "Microsoft.NETCore.App"))
        {
            throw new InvalidDataException("the image's list of runtimes names no Microsoft.NETCore.App");
        }

        string[] halves = reference.Split("@sha256:");
        int colon = halves[0].LastIndexOf(':');
        return halves.Length == 2 && halves[1].Length == 64 && colon > halves[0].LastIndexOf('/')
            ? new ReleaseImage(hashes, frameworks, halves[0][..colon], halves[0][(colon + 1)..], halves[1])
            : throw new InvalidDataException($"the image's base is not a name with a tag and a digest: '{reference}'");
    }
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
