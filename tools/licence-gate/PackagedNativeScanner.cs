using System.Text;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Reads the prebuilt native libraries out of the local NuGet cache: which of the packages a
/// <c>src/</c> project resolves bring one, and which of the recorded texts each library contains.
/// Facts only, as every scanner here; what they mean is <see cref="PolicyEvaluator"/>'s. A package
/// that is not in the cache is left out, and <c>--require-nuspec</c> reports it (DEP013).
/// </summary>
internal static class PackagedNativeScanner
{
    /// <summary>Adds what the cache under <paramref name="packagesRoot"/> holds to <paramref name="native"/>.</summary>
    internal static NativeInventory Scan(
        string packagesRoot,
        DependencyPolicy policy,
        DependencyGraph graph,
        NativeInventory native)
    {
        var packages = new List<NativePackage>();
        var images = new List<NativeImage>();
        foreach (PackageUse use in PolicyEvaluator.DistinctPackages(
            graph with { Uses = [.. graph.Uses.Where(static use => use.IsSrcProject)] }))
        {
            string directory = Path.Combine(
                packagesRoot,
                use.Id.ToLowerInvariant(),
                use.Version.ToLowerInvariant());
            string[] files = NativeFiles(directory);
            if (files.Length == 0)
            {
                continue;
            }

            packages.Add(new NativePackage(use.Id, use.Version, use.LockFile));
            foreach (PackagedNative entry in policy.PackagedNatives
                .Where(entry => entry.Packages.Contains(use.Id, StringComparer.OrdinalIgnoreCase)))
            {
                string[] probes = [.. entry.Parts.SelectMany(static part => part.Probes).Distinct(StringComparer.Ordinal)];
                images.AddRange(files.Select(file => Read(entry.Id, use, directory, file, probes)));
            }
        }

        return native with { Packages = packages, Images = images };
    }

    /// <summary>Every <c>runtimes/&lt;rid&gt;/native/</c> file of one package, in ordinal order.</summary>
    private static string[] NativeFiles(string packageDirectory)
    {
        string runtimes = Path.Combine(packageDirectory, "runtimes");
        return Directory.Exists(runtimes)
            ?
            [
                .. Directory.EnumerateDirectories(runtimes)
                    .Select(static rid => Path.Combine(rid, "native"))
                    .Where(Directory.Exists)
                    .SelectMany(Directory.EnumerateFiles)
                    .Order(StringComparer.Ordinal),
            ]
            : [];
    }

    private static NativeImage Read(string library, PackageUse use, string directory, string file, string[] probes)
    {
        byte[] bytes = File.ReadAllBytes(file);
        string relative = RepoLocator.Relative(directory, file);
        string rid = relative.Split('/')[1];
        return new NativeImage(
            library,
            rid.Split('-')[0],
            $"{use.Id} {use.Version}: {relative}",
            new HashSet<string>(
                probes.Where(probe => bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(probe)) >= 0),
                StringComparer.Ordinal));
    }
}
