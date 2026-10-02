using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-01 §2.1/§2.2 part tables: a relationship type, the role it confers, how
/// much of the target is read, and whether malformed content is fatal.
/// </summary>
/// <param name="Type">The full relationship-type URI, as written in a <c>.rels</c> part.</param>
/// <param name="Role">What the target is.</param>
/// <param name="ReadMode">How much of it FS-01 §2.1 reads.</param>
/// <param name="Requirement">Whether malformed content is W1004 or W1005 (§1.4).</param>
public sealed record RelationshipDefinition(
    string Type,
    PartRole Role,
    PartReadMode ReadMode,
    PartRequirement Requirement);

/// <summary>
/// The FS-01 §2.1 and §2.2 part tables as data, keyed by relationship type. This is the whole
/// of "walk by relationship type": a part's role is whatever the registry says the arrow
/// pointing at it means, and a type absent from the table is <see cref="PartRole.Unknown"/>
/// (W1009) rather than a name to guess at.
/// </summary>
public static class RelationshipRegistry
{
    /// <summary>
    /// The prefix FS-01 §2.1 factors out of its "relationship type" column, whose entries are
    /// the suffixes after it.
    /// </summary>
    public const string OfficeDocumentPrefix =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>The prefix for relationships the OPC package itself defines, rather than the format.</summary>
    public const string PackagePrefix = "http://schemas.openxmlformats.org/package/2006/relationships/";

    /// <summary>The prefix for the Microsoft extension relationships FS-01 §2.2 names in full.</summary>
    public const string MicrosoftOfficePrefix = "http://schemas.microsoft.com/office/";

    private static readonly ImmutableArray<RelationshipDefinition> Rows =
    [
        // §2.1 — parts read into the model.
        Office("officeDocument", PartRole.Workbook, PartReadMode.Streamed, PartRequirement.Required),
        Office("worksheet", PartRole.Worksheet, PartReadMode.Streamed, PartRequirement.RequiredWhenReferenced),
        Office(
            "sharedStrings",
            PartRole.SharedStrings,
            PartReadMode.Streamed,
            PartRequirement.RequiredWhenReferenced),
        Office("styles", PartRole.Styles, PartReadMode.FullyParsed, PartRequirement.Required),
        Office("theme", PartRole.Theme, PartReadMode.FullyParsed, PartRequirement.Optional),
        Office("hyperlink", PartRole.Hyperlink, PartReadMode.MetadataOnly, PartRequirement.Optional),
        Office("drawing", PartRole.Drawing, PartReadMode.Recorded, PartRequirement.Optional),
        Office("chart", PartRole.Chart, PartReadMode.Recorded, PartRequirement.Optional),
        Office("image", PartRole.Image, PartReadMode.Recorded, PartRequirement.Optional),
        new(
            PackagePrefix + "metadata/core-properties",
            PartRole.CoreProperties,
            PartReadMode.MetadataOnly,
            PartRequirement.Optional),

        // §2.2 — detected and reported only. Never executed, never followed: the read mode is
        // Detected for every row here, which is what makes "never followed" structural rather
        // than a rule each reader has to remember.
        new(
            MicrosoftOfficePrefix + "2006/relationships/vbaProject",
            PartRole.VbaProject,
            PartReadMode.Detected,
            PartRequirement.Optional),
        Office("externalLink", PartRole.ExternalLink, PartReadMode.Detected, PartRequirement.Optional),
        Office("connections", PartRole.Connections, PartReadMode.Detected, PartRequirement.Optional),
        Office(
            "pivotCacheDefinition",
            PartRole.PivotCacheDefinition,
            PartReadMode.Detected,
            PartRequirement.Optional),
        Office("customXml", PartRole.CustomXml, PartReadMode.Detected, PartRequirement.Optional),
        Office("comments", PartRole.Comments, PartReadMode.Detected, PartRequirement.Optional),
        new(
            MicrosoftOfficePrefix + "2017/10/relationships/threadedComment",
            PartRole.Comments,
            PartReadMode.Detected,
            PartRequirement.Optional),
        Office("vmlDrawing", PartRole.VmlDrawing, PartReadMode.Detected, PartRequirement.Optional),
        Office("table", PartRole.Table, PartReadMode.Detected, PartRequirement.Optional),
        Office("oleObject", PartRole.EmbeddedObject, PartReadMode.Detected, PartRequirement.Optional),
        Office("control", PartRole.EmbeddedObject, PartReadMode.Detected, PartRequirement.Optional),
        Office("calcChain", PartRole.CalcChain, PartReadMode.Detected, PartRequirement.Optional),
    ];

    // Relationship-type URIs are compared case-sensitively: they are XML attribute values, not
    // part names, so the OPC case-folding rule of FS-12 §3.2 does not reach them.
    private static readonly FrozenDictionary<string, RelationshipDefinition> ByType =
        Rows.ToFrozenDictionary(static row => row.Type, StringComparer.Ordinal);

    /// <summary>Every row, in FS-01 §2.1-then-§2.2 table order.</summary>
    /// <remarks>
    /// An <see cref="ImmutableArray{T}"/> rather than an array, for the reason
    /// <see cref="ResourceLimitRegistry.All"/> gives: a static table handed out as
    /// <see cref="IReadOnlyList{T}"/> can be cast back and rewritten process-wide, and this one
    /// decides which parts are followed.
    /// </remarks>
    public static IReadOnlyList<RelationshipDefinition> All => Rows;

    /// <summary>Resolves a relationship type to its row.</summary>
    /// <param name="type">The relationship-type URI from the <c>.rels</c> part.</param>
    /// <returns>The row, or <see langword="null"/> when FS-01 §2 does not list the type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public static RelationshipDefinition? Find(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ByType.TryGetValue(type, out RelationshipDefinition? row) ? row : null;
    }

    /// <summary>The row for a role, when exactly one type confers it.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The first row conferring <paramref name="role"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No row confers <paramref name="role"/>.</exception>
    public static RelationshipDefinition For(PartRole role)
    {
        foreach (RelationshipDefinition row in Rows)
        {
            if (row.Role == role)
            {
                return row;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(role), role, null);
    }

    private static RelationshipDefinition Office(
        string suffix,
        PartRole role,
        PartReadMode readMode,
        PartRequirement requirement) =>
        new(OfficeDocumentPrefix + suffix, role, readMode, requirement);
}
