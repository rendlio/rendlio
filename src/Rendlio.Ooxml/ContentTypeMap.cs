using System.Collections.Frozen;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The main-workbook content types FS-01 §1.1 accepts, and the one it names to refuse.
/// </summary>
public static class MainPartContentTypes
{
    /// <summary>An <c>.xlsx</c> workbook.</summary>
    public const string Workbook =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    /// <summary>An <c>.xltx</c> template. FS-01 §1.1: parsed identically to a workbook.</summary>
    public const string Template =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml";

    /// <summary>An <c>.xlsm</c> macro-enabled workbook. Macros are detected, never executed (§2.2).</summary>
    public const string MacroEnabledWorkbook = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";

    /// <summary>An <c>.xltm</c> macro-enabled template, parsed identically to a workbook.</summary>
    public const string MacroEnabledTemplate = "application/vnd.ms-excel.template.macroEnabled.main+xml";

    /// <summary>
    /// An <c>.xlsb</c> binary workbook — OUT of scope (FS-01 Scope), and a demand-gated input-filter
    /// candidate rather than a refusal that can never change. It is named here so the refusal can be
    /// specific: W1006 with the format and its remedy, rather than the generic W1003
    /// "unknown content type" path.
    /// </summary>
    public const string BinaryWorkbook = "application/vnd.ms-excel.sheet.binary.macroEnabled.main+xml";

    /// <summary>
    /// The four accepted types. Compared ordinal-case-insensitively: a media type's
    /// type/subtype is case-insensitive (RFC 2045 §5.1) and these are pure ASCII.
    /// </summary>
    public static FrozenSet<string> Accepted { get; } = new[]
    {
        Workbook,
        Template,
        MacroEnabledWorkbook,
        MacroEnabledTemplate,
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a content type is one Rendlio parses as a workbook.</summary>
    /// <param name="contentType">The declared content type, or null when the package declares none.</param>
    /// <returns>Whether it is accepted.</returns>
    public static bool IsAccepted(string? contentType) =>
        contentType is not null && Accepted.Contains(contentType);

    /// <summary>Whether a content type is the binary <c>.xlsb</c> main part.</summary>
    /// <param name="contentType">The declared content type, or null.</param>
    /// <returns>Whether it is the <c>.xlsb</c> main part.</returns>
    public static bool IsBinaryWorkbook(string? contentType) =>
        contentType is not null
        && string.Equals(contentType, BinaryWorkbook, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// <c>[Content_Types].xml</c>: the extension defaults and per-part overrides that say what each
/// part in the package is. FS-01 §2 starts the walk here because a part's content type is what
/// makes the main workbook part identifiable without trusting its name.
/// </summary>
public sealed class ContentTypeMap
{
    private readonly FrozenDictionary<string, string> _defaults;
    private readonly FrozenDictionary<string, string> _overrides;

    private ContentTypeMap(
        FrozenDictionary<string, string> defaults,
        FrozenDictionary<string, string> overrides)
    {
        _defaults = defaults;
        _overrides = overrides;
    }

    /// <summary>The part name of the content-types stream. Fixed by OPC, not by convention.</summary>
    public const string PartName = "[Content_Types].xml";

    /// <summary>A map declaring nothing. Every lookup returns null.</summary>
    public static ContentTypeMap Empty { get; } = new(
        FrozenDictionary<string, string>.Empty,
        FrozenDictionary<string, string>.Empty);

    /// <summary>Reads the content-types stream.</summary>
    /// <param name="reader">A reader over the part, from <see cref="GuardedXml"/>.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public static ContentTypeMap Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        // Extensions fold ASCII-case-insensitively; part names use OPC equivalence, the same
        // comparer the container walk keyed its parts with.
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(OpcPartName.Comparer);

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.ContentTypes, StringComparison.Ordinal))
            {
                continue;
            }

            string? contentType = reader.GetAttribute("ContentType");
            if (contentType is null)
            {
                continue;
            }

            if (string.Equals(reader.LocalName, "Default", StringComparison.Ordinal))
            {
                string? extension = reader.GetAttribute("Extension");
                if (extension is not null)
                {
                    // First declaration wins. OPC forbids duplicates outright, and picking the
                    // first is the only choice that does not let a later line retype a part.
                    defaults.TryAdd(extension, contentType);
                }

                continue;
            }

            if (!string.Equals(reader.LocalName, "Override", StringComparison.Ordinal))
            {
                continue;
            }

            string? partName = reader.GetAttribute("PartName");
            if (partName is not null && partName.Length > 1 && partName[0] == '/')
            {
                // PartName is written package-absolute ("/xl/workbook.xml"); the walk's names
                // are not, so the leading slash comes off here rather than at every lookup.
                overrides.TryAdd(partName[1..], contentType);
            }
        }

        return new ContentTypeMap(
            defaults.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            overrides.ToFrozenDictionary(OpcPartName.Comparer));
    }

    /// <summary>The declared content type of a part: its override, else its extension default.</summary>
    /// <param name="partName">The part name, as the container walk spells it.</param>
    /// <returns>The content type, or <see langword="null"/> when the package declares none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is null.</exception>
    public string? For(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);

        if (_overrides.TryGetValue(partName, out string? declared))
        {
            return declared;
        }

        string extension = ExtensionOf(partName);

        return extension.Length > 0 && _defaults.TryGetValue(extension, out string? byExtension)
            ? byExtension
            : null;
    }

    /// <summary>
    /// A part name's extension, without the dot: the text after the last dot in the last
    /// <em>segment</em>, or the empty string when the name has none.
    /// </summary>
    /// <param name="partName">The part name, as the container walk spells it.</param>
    /// <returns>The extension, or the empty string.</returns>
    /// <remarks>
    /// The last segment, not the whole name: searching the whole name reads
    /// <c>xl/v1.2/sheet</c> as having the extension <c>2/sheet</c>. For <see cref="For"/> the
    /// lookup would miss and return null anyway, but for the wrong reason — and
    /// <see cref="MediaParts"/> reads the extension as a value rather than as a lookup key, where
    /// the difference shows.
    /// </remarks>
    internal static string ExtensionOf(string partName)
    {
        int slash = partName.LastIndexOf('/');
        int dot = partName.LastIndexOf('.');

        return dot <= slash || dot == partName.Length - 1 ? string.Empty : partName[(dot + 1)..];
    }
}
