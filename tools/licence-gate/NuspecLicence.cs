using System.Xml;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// What a restored package on disk says about its own licence — the automated half of the
/// licence check. The policy file holds the reviewer's attestation; this holds the package's
/// own claim, and DEP011 fires when the two disagree. That is the check that catches a
/// relicensing (FluentAssertions v8 went from Apache-2.0 to a paid commercial licence) rather
/// than trusting a manifest nobody re-reads.
/// </summary>
/// <param name="Expression">
/// The SPDX expression from <c>&lt;license type="expression"&gt;</c>, or <see langword="null"/>
/// when the package declares its licence some other way (a licence file, or the legacy
/// <c>licenseUrl</c>). Only an expression is machine-comparable.
/// </param>
/// <param name="DeclaresNothing">
/// True when the nuspec carries no licence information at all — no expression, no licence file,
/// no URL. Such a package cannot satisfy FS-00 §5 under any attestation (DEP012).
/// </param>
internal sealed record NuspecLicence(string? Expression, bool DeclaresNothing)
{
    /// <summary>Cache-lookup key for a package: <c>id/version</c>, lowercased invariantly.</summary>
    internal static string KeyFor(string id, string version) =>
        $"{id.ToLowerInvariant()}/{version.ToLowerInvariant()}";

    /// <summary>
    /// True when <paramref name="recorded"/> is a licence this package's own expression permits.
    /// A disjunction (<c>MIT OR Apache-2.0</c>) is a choice, so matching any disjunct is enough;
    /// a conjunction (<c>MIT AND OFL-1.1</c>) is not, and must be recorded verbatim.
    /// </summary>
    internal bool Permits(string recorded)
    {
        if (Expression is null)
        {
            return true;
        }

        if (string.Equals(Expression, recorded, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (string disjunct in Expression.Split(" OR ", StringSplitOptions.TrimEntries))
        {
            if (string.Equals(disjunct.Trim('(', ')', ' '), recorded, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Resolves nuspec licences out of the local NuGet cache. No network: the cache is populated by
/// the restore that has to happen before the gate runs anyway, which keeps the gate offline and
/// deterministic.
/// </summary>
internal static class NuspecLicenceReader
{
    /// <summary>
    /// Reads the licence declaration for every package in <paramref name="packages"/> that is
    /// present in the local cache. Packages that are absent are simply left out of the result —
    /// <c>--require-nuspec</c> is what turns that into a DEP013 finding.
    /// </summary>
    internal static Dictionary<string, NuspecLicence> Read(
        string packagesRoot,
        IEnumerable<PackageUse> packages)
    {
        var found = new Dictionary<string, NuspecLicence>(StringComparer.Ordinal);
        foreach (PackageUse package in packages)
        {
            if (package.Version.Length == 0 || found.ContainsKey(package.CacheKey))
            {
                continue;
            }

            if (TryRead(packagesRoot, package.Id, package.Version, out NuspecLicence licence))
            {
                found[package.CacheKey] = licence;
            }
        }

        return found;
    }

    /// <summary>
    /// The local package cache root: <c>NUGET_PACKAGES</c> when set (CI images and containers set
    /// it), otherwise <c>~/.nuget/packages</c>.
    /// </summary>
    internal static string PackagesRoot()
    {
        string? configured = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".nuget",
                "packages")
            : configured;
    }

    private static bool TryRead(string packagesRoot, string id, string version, out NuspecLicence licence)
    {
        licence = new NuspecLicence(null, DeclaresNothing: false);
        string lower = id.ToLowerInvariant();
        string path = Path.Combine(packagesRoot, lower, version.ToLowerInvariant(), lower + ".nuspec");
        if (!File.Exists(path))
        {
            return false;
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            CloseInput = true,
        };

        try
        {
            using var reader = XmlReader.Create(path, settings);
            string? expression = null;
            bool sawAnyLicenceInfo = false;

            // ReadElementContentAsString already leaves the reader on the NEXT node, so the loop
            // must not Read() again after it — <license> and <licenseUrl> are adjacent siblings
            // in a real nuspec and the second one would be skipped.
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (string.Equals(reader.Name, "license", StringComparison.Ordinal))
                {
                    bool isExpression = string.Equals(
                        reader.GetAttribute("type"),
                        "expression",
                        StringComparison.Ordinal);
                    string value = reader.ReadElementContentAsString().Trim();
                    if (value.Length > 0)
                    {
                        sawAnyLicenceInfo = true;
                        if (isExpression)
                        {
                            expression = value;
                        }
                    }
                }
                else if (string.Equals(reader.Name, "licenseUrl", StringComparison.Ordinal))
                {
                    sawAnyLicenceInfo |= reader.ReadElementContentAsString().Trim().Length > 0;
                }
                else
                {
                    reader.Read();
                }
            }

            licence = new NuspecLicence(expression, DeclaresNothing: !sawAnyLicenceInfo);
            return true;
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
        {
            // An unreadable cache entry must not fail the gate: --require-nuspec turns a missing
            // cross-check into DEP013, which is the honest signal, rather than a hard error here.
            return false;
        }
    }
}
