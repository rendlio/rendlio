using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The one place in Rendlio that creates an <see cref="XmlReader"/> (FS-12 §4, FS-01 §1.4).
/// Every XML part goes through here, so a new parser cannot forget the hardening — there is
/// nowhere else to forget it.
/// </summary>
/// <remarks>
/// FS-12 §13 makes that a mechanical guarantee via analyzer RENDLIO005, which turns every
/// other <c>XmlReader.Create</c>, <c>XDocument</c>/<c>XElement</c> load or parse, and
/// <c>XmlDocument</c> load into a build error. The rule ships in
/// <c>src/Rendlio.Analyzers</c> and is attached to every project under <c>src/</c> by
/// <c>src/Directory.Build.props</c>, at severity error: this type is the exemption, so
/// "single entry point" is compiled, not reviewed. The one legal call is
/// <see cref="CreateReader(Stream, ResourceGovernor, string)"/> below.
/// </remarks>
public static class GuardedXml
{
    /// <summary>
    /// The shared settings of FS-01 §1.4, verbatim. Exposed so a test can assert the hardening
    /// rather than infer it from behaviour.
    /// </summary>
    /// <returns>A fresh settings instance; <see cref="XmlReaderSettings"/> is mutable, so callers never share one.</returns>
    public static XmlReaderSettings CreateSettings() => new()
    {
        // Any DOCTYPE rejects the part (FS-12 §4.1) — this single setting covers XXE (T4) and
        // billion-laughs (T5) categorically, because no entity is ever expanded.
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = 0,
        CheckCharacters = true,
        IgnoreProcessingInstructions = true,
        CloseInput = true,
    };

    /// <summary>
    /// Creates the guarded reader for one OPC part.
    /// </summary>
    /// <param name="stream">
    /// The part's decompressed bytes, from <see cref="GuardedPackage.OpenPart(OpcPart)"/>. The
    /// reader takes ownership and closes it.
    /// </param>
    /// <param name="governor">The run's governor: supplies the depth and string-length caps and takes the checkpoints.</param>
    /// <param name="partName">
    /// The OPC part name. FS-12 §4's sketch of this factory takes only the stream and the
    /// governor, but every warning it can raise (W8009, W8010, W8102) names the part in its
    /// message template, so the name is part of the contract.
    /// </param>
    /// <returns>The reader. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static XmlReader CreateReader(Stream stream, ResourceGovernor governor, string partName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(partName);

        return new GuardedXmlReader(
            XmlReader.Create(stream, CreateSettings()),
            stream,
            governor,
            partName);
    }
}
