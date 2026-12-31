using System.Globalization;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Opens one OPC part and applies FS-01 §1.4's required-versus-optional rule to whatever goes
/// wrong while reading it.
/// </summary>
/// <remarks>
/// Every SpreadsheetML part read goes through here so the rule is applied once rather than
/// remembered at each call site: a malformed <em>required</em> part ends the run (W1004,
/// <c>invalid-input</c>, exit 3) and a malformed <em>optional</em> one is skipped (W1005, warn)
/// with the conversion continuing. The distinction is data, not code — see
/// <see cref="PartRequirement"/>.
/// </remarks>
public static class PartReader
{
    /// <summary>
    /// Reads a part, returning what <paramref name="parse"/> produced.
    /// </summary>
    /// <param name="package">The open container.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 and FS-12's W8015 land here.</param>
    /// <param name="part">The part to read.</param>
    /// <param name="requirement">Whether a failure ends the run.</param>
    /// <param name="parse">
    /// Reads the part. It is handed a reader already hardened (FS-12 §4) and, when
    /// <paramref name="applyMarkupCompatibility"/> is set, already resolving
    /// <c>mc:AlternateContent</c> (§2.3). <see langword="null"/> says that the part is not what its
    /// relationship calls it, which is handled as a part that could not be read.
    /// </param>
    /// <param name="applyMarkupCompatibility">
    /// Whether to wrap the reader in the §2.3 filter. True for SpreadsheetML parts; false for
    /// the OPC parts — <c>[Content_Types].xml</c> and <c>.rels</c> — where Markup Compatibility
    /// has no meaning.
    /// </param>
    /// <returns>
    /// The parsed value, or <see langword="null"/> when an optional part failed and was skipped.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part declares an encoding §1.4 does not honour — whatever
    /// <paramref name="requirement"/> says — or it is malformed and required: W1004,
    /// <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    public static T? Read<T>(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        OpcPart part,
        PartRequirement requirement,
        Func<XmlReader, T?> parse,
        bool applyMarkupCompatibility = true)
        where T : class =>
        ReadRepaired(package, governor, report, part, requirement, parse, applyMarkupCompatibility, repair: null);

    /// <summary>The same read of a part whose bytes are corrected before they are parsed.</summary>
    /// <param name="package">The container.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="part">The part.</param>
    /// <param name="requirement">What a failure means.</param>
    /// <param name="parse">Reads the part.</param>
    /// <param name="applyMarkupCompatibility">Whether <c>mc:AlternateContent</c> is resolved.</param>
    /// <param name="repair">
    /// Given the bytes, returns those to parse: the same stream, or another one, and then the first is its
    /// to close. <see langword="null"/> for none.
    /// </param>
    /// <returns>What <paramref name="parse"/> returned, or <see langword="null"/> for a part that was skipped.</returns>
    internal static T? ReadRepaired<T>(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        OpcPart part,
        PartRequirement requirement,
        Func<XmlReader, T?> parse,
        bool applyMarkupCompatibility,
        Func<MemoryStream, MemoryStream>? repair)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(parse);

        MemoryStream opened = package.OpenPart(part, report);
        using MemoryStream bytes = repair is null ? opened : repair(opened);

        string? declared = XmlPrologue.ReadDeclaredEncoding(bytes);
        if (!XmlPrologue.IsHonoured(declared))
        {
            // Fatal regardless of the requirement. §1.4 states this as its own unconditional
            // sentence — "any other declared encoding → W1004, exit 3" — and only afterwards
            // introduces the required/optional split, scoped explicitly to "an XmlException in
            // a required part … in an optional part". An unhonoured encoding is not an
            // XmlException and has no skip-and-continue branch: the bytes cannot be decoded at
            // all, so there is nothing to fall back to the way a malformed optional part falls
            // back to being absent. Checked before parsing, because some of these encodings
            // would make XmlReader.Create throw something less specific and others would decode
            // into plausible-looking mojibake.
            throw InvalidContainerException.Identity(
                ParseWarnings.MalformedRequiredPart,
                part.Name,
                DescribeEncoding(declared));
        }

        try
        {
            // One owner. The decorator disposes the reader it wraps, and the guarded reader's
            // CloseInput disposes the part stream, so a `using` on each would claim the same
            // object twice — harmless, but it contradicts the documented ownership.
            XmlReader reader = GuardedXml.CreateReader(bytes, governor, part.Name);
            if (applyMarkupCompatibility)
            {
                reader = AlternateContent.CreateReader(reader, report, part.Name);
            }

            using (reader)
            {
                return parse(reader)
                    ?? Fail<T>(report, part, requirement, "its first element is not the one of such a part");
            }
        }
        catch (XmlException exception)
        {
            // Only XmlException is mapped. A ContainerGuardException from the guards beneath
            // (W8009 DOCTYPE, W8010 depth, W8102 string length) carries its own code and exit
            // code and must travel unchanged — §1.4 is explicit that a DOCTYPE rejection is
            // FS-12's W8009 and not this module's W1004.
            return Fail<T>(report, part, requirement, Describe(exception));
        }
    }

    /// <summary>
    /// Whether a requirement is fatal for a part that is present. <see cref="PartRequirement.RequiredWhenReferenced"/>
    /// is fatal here: a part is only read at all because something referenced it.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <returns>Whether a failure ends the run.</returns>
    public static bool IsFatal(PartRequirement requirement) => requirement != PartRequirement.Optional;

    private static T? Fail<T>(ReportBuilder report, OpcPart part, PartRequirement requirement, string detail)
        where T : class
    {
        if (IsFatal(requirement))
        {
            throw InvalidContainerException.Identity(
                ParseWarnings.MalformedRequiredPart,
                part.Name,
                detail);
        }

        report.Warn(ParseWarnings.MalformedOptionalPart, WarningSeverity.Warn, [part.Name]);
        return null;
    }

    /// <summary>
    /// Describes a parse failure as position, never as the parser's own words.
    /// </summary>
    /// <remarks>
    /// <see cref="XmlException.Message"/> is deliberately not used. It is localised from .NET's
    /// resources, so it would make the report read differently on a German host and break
    /// FS-01 §7's "no locale reads"; and it can quote the offending markup, which FS-09 §5
    /// forbids a <c>detail</c> from carrying. The line and column are integers — deterministic,
    /// culture-free, and the part of the diagnosis that is actually actionable.
    /// </remarks>
    private static string Describe(XmlException exception) => string.Format(
        CultureInfo.InvariantCulture,
        "not well-formed XML at line {0}, column {1}",
        exception.LineNumber,
        exception.LinePosition);

    // An attacker-supplied encoding name is metadata, not content, but it is unbounded in the
    // file, so the report quotes at most enough of it to be recognisable.
    private static string DescribeEncoding(string? declared)
    {
        const int maxLength = 64;
        string name = declared ?? string.Empty;
        if (name.Length > maxLength)
        {
            name = name[..maxLength];
        }

        return string.Format(CultureInfo.InvariantCulture, "unsupported declared encoding '{0}'", name);
    }
}
