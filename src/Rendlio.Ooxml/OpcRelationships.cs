using System.Diagnostics.CodeAnalysis;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>One relationship from a <c>.rels</c> part.</summary>
/// <param name="Id">The <c>Id</c> attribute — how a part's own markup refers to this arrow (<c>r:id</c>).</param>
/// <param name="Type">The relationship-type URI, which is what decides the target's role.</param>
/// <param name="Target">The <c>Target</c> attribute verbatim, before resolution.</param>
/// <param name="External">
/// Whether <c>TargetMode="External"</c>. An external target is not a package part: it is a URI
/// Rendlio records and never dereferences (no network, FS-00 §3 R4).
/// </param>
public sealed record OpcRelationship(string Id, string Type, string Target, bool External);

/// <summary>
/// Reads <c>.rels</c> parts and resolves their targets to package part names.
/// </summary>
/// <remarks>
/// The <c>_rels/</c> naming convention below is the one thing in the walk that <em>is</em>
/// name-based, and legitimately so: ECMA-376 Part 2 §9.3 defines where a part's relationships
/// live as a rule of the package format, not as a producer convention. FS-01 §2's "never by
/// hard-coded part names" is about content parts — <c>xl/workbook.xml</c> and friends — which
/// this type never names.
/// </remarks>
public static class OpcRelationships
{
    private const string RelationshipElement = "Relationship";

    /// <summary>The part holding the package-level relationships — the walk's entry point.</summary>
    public const string PackageRelationshipPart = "_rels/.rels";

    /// <summary>
    /// The name of the part holding <paramref name="sourcePartName"/>'s relationships.
    /// </summary>
    /// <param name="sourcePartName">
    /// A part name, or the empty string for the package itself.
    /// </param>
    /// <returns>The <c>.rels</c> part name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sourcePartName"/> is null.</exception>
    public static string RelationshipPartFor(string sourcePartName)
    {
        ArgumentNullException.ThrowIfNull(sourcePartName);
        if (sourcePartName.Length == 0)
        {
            return PackageRelationshipPart;
        }

        int slash = sourcePartName.LastIndexOf('/');
        string directory = slash < 0 ? string.Empty : sourcePartName[..(slash + 1)];
        string file = slash < 0 ? sourcePartName : sourcePartName[(slash + 1)..];
        return directory + "_rels/" + file + ".rels";
    }

    /// <summary>
    /// Resolves a relationship <c>Target</c> against the part that declared it, the way a
    /// relative URI reference resolves against its base (RFC 3986 §5.2.4).
    /// </summary>
    /// <param name="sourcePartName">The declaring part, or the empty string for the package.</param>
    /// <param name="target">The <c>Target</c> attribute.</param>
    /// <param name="partName">The resolved part name, when the target names one.</param>
    /// <returns>
    /// Whether the target resolves to a valid package part name. False for a target that walks
    /// above the package root, or whose resolved form is not a legal OPC part name — a
    /// relationship is not a licence to name something the container walk would have refused.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool TryResolveTarget(
        string sourcePartName,
        string target,
        [NotNullWhen(true)] out string? partName)
    {
        ArgumentNullException.ThrowIfNull(sourcePartName);
        ArgumentNullException.ThrowIfNull(target);
        partName = null;

        // A fragment addresses a location inside the target, not a different part.
        int hash = target.IndexOf('#', StringComparison.Ordinal);
        ReadOnlySpan<char> path = hash < 0 ? target : target.AsSpan(0, hash);
        if (path.IsEmpty)
        {
            return false;
        }

        var segments = new List<string>();
        if (path[0] != '/')
        {
            // Relative: the base is the declaring part's directory, so its own file name is
            // dropped before the target's segments are applied.
            int slash = sourcePartName.LastIndexOf('/');
            if (slash > 0)
            {
                segments.AddRange(sourcePartName[..slash].Split('/'));
            }
        }
        else
        {
            path = path[1..];
        }

        // Hand-rolled segmentation rather than ReadOnlySpan<char>.Split: this library also
        // targets net8.0, where that overload does not exist.
        int start = 0;
        while (start <= path.Length)
        {
            int slash = path[start..].IndexOf('/');
            int end = slash < 0 ? path.Length : start + slash;
            ReadOnlySpan<char> segment = path[start..end];
            start = end + 1;

            if (segment.IsEmpty || segment is ".")
            {
                continue;
            }

            if (segment is "..")
            {
                if (segments.Count == 0)
                {
                    // Walking above the root. RFC 3986 discards such segments; a package part
                    // name cannot, so this is refused rather than silently flattened.
                    return false;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment.ToString());
        }

        if (segments.Count == 0)
        {
            return false;
        }

        string resolved = string.Join('/', segments);
        if (OpcPartName.ValidateDecoded(resolved) != PartNameRejection.None)
        {
            return false;
        }

        partName = resolved;
        return true;
    }

    /// <summary>
    /// Reads a <c>.rels</c> part. Relationships in the wrong namespace, and any other markup
    /// the part carries, are ignored.
    /// </summary>
    /// <param name="reader">A reader over the <c>.rels</c> part, from <see cref="GuardedXml"/>.</param>
    /// <returns>The relationships, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public static IReadOnlyList<OpcRelationship> Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var relationships = new List<OpcRelationship>();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.LocalName, RelationshipElement, StringComparison.Ordinal)
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.PackageRelationships, StringComparison.Ordinal))
            {
                continue;
            }

            string? id = reader.GetAttribute("Id");
            string? type = reader.GetAttribute("Type");
            string? relationshipTarget = reader.GetAttribute("Target");
            if (id is null || type is null || relationshipTarget is null)
            {
                // OPC requires all three. A relationship missing one addresses nothing, so
                // there is no target to warn about and nothing downstream can reference it.
                continue;
            }

            bool external = string.Equals(
                reader.GetAttribute("TargetMode"),
                "External",
                StringComparison.Ordinal);
            relationships.Add(new OpcRelationship(id, type, relationshipTarget, external));
        }

        return relationships;
    }

    /// <summary>True when a part name is a relationships part rather than content.</summary>
    /// <param name="partName">The part name.</param>
    /// <returns>Whether the name lies under a <c>_rels/</c> directory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is null.</exception>
    public static bool IsRelationshipPart(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        return partName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
    }
}
