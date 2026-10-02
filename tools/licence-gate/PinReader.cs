using System.Xml;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Reads the <c>PackageVersion</c> pins out of <c>Directory.Packages.props</c>. Central package
/// management means the pin, not the project file, is where a dependency decision is actually
/// taken — so the gate requires a recorded licence for every pin, including pins nothing
/// references yet. That is the moment a reviewer can still say no.
/// </summary>
internal static class PinReader
{
    /// <summary>Parses the pins file. Shape problems become DEP001 findings rather than exceptions.</summary>
    /// <param name="xml">The props file's text.</param>
    /// <param name="findings">Collects DEP001 findings.</param>
    internal static IReadOnlyList<PinnedPackage> Read(string xml, List<Finding> findings)
    {
        var pins = new List<PinnedPackage>();

        // DtdProcessing.Prohibit + no resolver: the same XXE posture RENDLIO005 requires of the
        // engine's own readers. A props file has no legitimate DTD.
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
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element
                    || !string.Equals(reader.Name, "PackageVersion", StringComparison.Ordinal))
                {
                    continue;
                }

                string? id = reader.GetAttribute("Include");
                if (!string.IsNullOrWhiteSpace(id))
                {
                    pins.Add(new PinnedPackage(id, reader.GetAttribute("Version") ?? string.Empty));
                }
            }
        }
        catch (XmlException ex)
        {
            findings.Add(Finding.At(
                Message.PinsRelativePath,
                Message.Dep001CannotRead(Message.PinsRelativePath, ex.Message)));
        }

        return pins;
    }

    /// <summary>
    /// Reads the pins file from the repo root. A missing file is a DEP001 finding, not an empty
    /// pin list: this repo sets <c>ManagePackageVersionsCentrally</c> repo-wide, so the file's
    /// absence means the gate silently lost a whole input surface — and a fail-closed tool must
    /// not report clean on inputs it never read.
    /// </summary>
    internal static IReadOnlyList<PinnedPackage> Load(string repoRoot, List<Finding> findings)
    {
        string path = RepoLocator.Absolute(repoRoot, Message.PinsRelativePath);
        if (!File.Exists(path))
        {
            findings.Add(Finding.At(Message.PinsRelativePath, Message.Dep001NoPinsFile()));
            return [];
        }

        try
        {
            return Read(File.ReadAllText(path), findings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            findings.Add(Finding.At(
                Message.PinsRelativePath,
                Message.Dep001CannotRead(Message.PinsRelativePath, ex.Message)));
            return [];
        }
    }
}
