using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// One <c>{fillRgba, path}</c> entry of an icon: a single <see cref="IrFillPathOp"/> waiting for the
/// square it will be drawn in.
/// </summary>
/// <param name="Rgba">The layer's colour as 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="Path">The layer's geometry in the icon's 1×1 view box, top-left origin, +y down.</param>
internal sealed record CfIconLayer(uint Rgba, IReadOnlyList<IrPathSeg> Path);

/// <summary>
/// One glyph of FS-04 §5.10's table: an icon id and the layers that draw it, in paint order.
/// </summary>
/// <param name="Id">The icon id, exactly as FS-04 §5.10's table spells it.</param>
/// <param name="Layers">Layers painted first-to-last; a later layer draws over an earlier one.</param>
internal sealed record CfIcon(string Id, IReadOnlyList<CfIconLayer> Layers)
{
    /// <summary>
    /// Maps this glyph's 1×1 view box onto <paramref name="box"/> and returns the fill ops that draw
    /// it there, in paint order.
    /// </summary>
    /// <param name="box">Where the glyph goes, in points — FS-04 §5.10's icon square.</param>
    /// <returns>One <see cref="IrFillPathOp"/> per layer, in paint order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="box"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    /// <remarks>
    /// The affine map is all this does. WHERE the square is and HOW BIG it is are FS-04 §5.10's
    /// rendering paragraph and its size clamp — the evaluation front's, not the asset's — and are
    /// deliberately not decided here; what is decided here is that a glyph is authored in a unit box
    /// with +y down (FS-00 §6), so exactly one place in the engine turns that into points.
    /// </remarks>
    internal IReadOnlyList<IrFillPathOp> ToFillPathOps(IrRect box)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(box.X), false);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(box.Y), false);
        ArgumentOutOfRangeException.ThrowIfNegative(box.W);
        ArgumentOutOfRangeException.ThrowIfNegative(box.H);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(box.W), false);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(box.H), false);

        var ops = new IrFillPathOp[Layers.Count];
        for (int l = 0; l < Layers.Count; l++)
        {
            CfIconLayer layer = Layers[l];
            var placed = new IrPathSeg[layer.Path.Count];
            for (int s = 0; s < layer.Path.Count; s++)
            {
                IrPathSeg segment = layer.Path[s];
                double[] args = new double[segment.Args.Length];
                for (int a = 0; a < args.Length; a++)
                {
                    // Arguments alternate x, y from index 0 for every command the IR has: M and L
                    // are one point, C is three. Z has none, so the loop does not run.
                    args[a] = (a % 2) == 0
                        ? box.X + (segment.Args[a] * box.W)
                        : box.Y + (segment.Args[a] * box.H);
                }

                placed[s] = new IrPathSeg(segment.Cmd, args);
            }

            // Nonzero for every layer: the artwork is layered painter's-algorithm rather than
            // winding-rule, so no glyph relies on a subpath punching a hole through another one and
            // the two rules cannot disagree about any path in the asset. spec/icons/README.md states
            // that as the asset's rule, which is why `fillRule` is not a per-layer field.
            ops[l] = new IrFillPathOp(placed, layer.Rgba, IrFillRule.Nonzero);
        }

        return ops;
    }
}

/// <summary>
/// One built-in set from FS-04 §5.10's table: its <c>ST_IconSetType</c> name and its glyphs in
/// threshold order, lowest → highest.
/// </summary>
/// <param name="Name">The <c>@iconSet</c> value, e.g. <c>3TrafficLights1</c>.</param>
/// <param name="Icons">The set's glyphs, lowest → highest. Index is FS-04 §5.10's <c>idx</c>.</param>
internal sealed record CfIconSet(string Name, IReadOnlyList<CfIcon> Icons);

/// <summary>
/// The parsed form of <c>spec/icons/cf-icons.json</c> — FS-04 §5.10's normative glyph asset.
/// </summary>
/// <remarks>
/// <para>
/// The asset carries both halves of §5.10's table: the geometry per icon id, and which ids each
/// built-in set names in threshold order. Both live in the asset rather than half here and half in a
/// C# table for the reason <c>BundledAssets</c> gives about the font manifest — two copies of a list
/// drift, and the copy that drifts is always the one nobody is looking at. <c>CfIconAssetTests</c>
/// closes the loop the other way, holding the committed asset against §5.10's table transcribed from
/// the FS, so a set that gains a position without the FS saying so is a red build.
/// </para>
/// <para>
/// Parsing is strict and fails loudly. This file ships inside the assembly that reads it, so it is
/// not hostile input and needs none of the FS-12 guard machinery; what it does need is to disagree
/// with the build audibly rather than to hand back a half-populated set that draws the wrong glyph
/// much later. Unknown members are refused for the same reason — a typo in a hand-authored asset
/// would otherwise be silently ignored geometry.
/// </para>
/// </remarks>
internal sealed class CfIconAsset
{
    /// <summary>The only <c>assetVersion</c> this reader understands.</summary>
    internal const int SupportedAssetVersion = 1;

    /// <summary>
    /// Deepest nesting the asset has: root → icons → icon → layers → layer → value, with headroom.
    /// </summary>
    private const int MaxJsonDepth = 8;

    private readonly ImmutableDictionary<string, CfIcon> _byId;
    private readonly ImmutableDictionary<string, CfIconSet> _byName;

    private CfIconAsset(ImmutableArray<CfIcon> icons, ImmutableArray<CfIconSet> sets)
    {
        Icons = icons;
        Sets = sets;
        _byId = icons.ToImmutableDictionary(static icon => icon.Id, StringComparer.Ordinal);
        _byName = sets.ToImmutableDictionary(static set => set.Name, StringComparer.Ordinal);
    }

    /// <summary>Every glyph the asset declares, in ascending ordinal order of <c>id</c>.</summary>
    internal ImmutableArray<CfIcon> Icons { get; }

    /// <summary>Every built-in set, in FS-04 §5.10's table order.</summary>
    internal ImmutableArray<CfIconSet> Sets { get; }

    /// <summary>Looks up a built-in set by its <c>@iconSet</c> name.</summary>
    /// <param name="name">The <c>ST_IconSetType</c> value read from the file.</param>
    /// <param name="set">The set, or <see langword="null"/> when the name is not a built-in one.</param>
    /// <returns><see langword="false"/> for an unknown set — FS-04 §5.10's W2508 case.</returns>
    /// <remarks>
    /// Ordinal, case-SENSITIVE: <c>@iconSet</c> is an XSD enumeration and <c>3trafficlights1</c> is
    /// not one of its values, so a producer that writes it has written something this module cannot
    /// interpret rather than a differently-cased spelling of something it can.
    /// </remarks>
    internal bool TryGetSet(string name, [NotNullWhen(true)] out CfIconSet? set)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out set);
    }

    /// <summary>Looks up one glyph by its icon id.</summary>
    /// <param name="id">The icon id as FS-04 §5.10's table spells it.</param>
    /// <param name="icon">The glyph, or <see langword="null"/> when no such id is declared.</param>
    /// <returns><see langword="true"/> when the asset declares that id.</returns>
    internal bool TryGetIcon(string id, [NotNullWhen(true)] out CfIcon? icon)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _byId.TryGetValue(id, out icon);
    }

    /// <summary>Reads a UTF-8 <c>cf-icons.json</c> document.</summary>
    /// <param name="utf8">The document's bytes.</param>
    /// <param name="origin">What to call the document in an error message.</param>
    /// <returns>The parsed asset.</returns>
    /// <exception cref="InvalidOperationException">
    /// The document is not well-formed JSON, or does not satisfy the shape
    /// <c>spec/icons/README.md</c> documents.
    /// </exception>
    internal static CfIconAsset Parse(ReadOnlySpan<byte> utf8, string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);

        JsonDocumentOptions options = new()
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = MaxJsonDepth,
        };

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8.ToArray(), options);
        }
        catch (JsonException ex)
        {
            throw Malformed(origin, $"it is not well-formed JSON: {ex.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, "the root is not an object");
            }

            RejectUnknownMembers(root, origin, "the root", ["assetVersion", "viewBox", "icons", "sets"]);

            int version = RequiredInt(root, "assetVersion", origin, "the root");
            if (version != SupportedAssetVersion)
            {
                throw Malformed(
                    origin,
                    $"assetVersion is {version.ToString(System.Globalization.CultureInfo.InvariantCulture)}; "
                    + $"this reader understands {SupportedAssetVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }

            ReadViewBox(root, origin);
            ImmutableArray<CfIcon> icons = ReadIcons(root, origin);
            ImmutableArray<CfIconSet> sets = ReadSets(root, origin, icons);
            return new CfIconAsset(icons, sets);
        }
    }

    /// <summary>
    /// Checks the view box is the 1×1 one FS-04 §5.10 states. A single top-level statement rather
    /// than a field on each of the fifty-one icons: the FS gives one box for all of them, and
    /// fifty-one copies of one fact is fifty-one chances for one of them to disagree.
    /// </summary>
    private static void ReadViewBox(JsonElement root, string origin)
    {
        if (!root.TryGetProperty("viewBox", out JsonElement viewBox)
            || viewBox.ValueKind != JsonValueKind.Object)
        {
            throw Malformed(origin, "'viewBox' is missing or is not an object");
        }

        RejectUnknownMembers(viewBox, origin, "viewBox", ["w", "h"]);

        int w = RequiredInt(viewBox, "w", origin, "viewBox");
        int h = RequiredInt(viewBox, "h", origin, "viewBox");
        if (w != 1 || h != 1)
        {
            throw Malformed(
                origin,
                FormattableString.Invariant($"viewBox is {w}×{h}; ")
                    + "FS-04 §5.10 states a 1×1 box, and every path in the asset is authored in it");
        }
    }

    private static ImmutableArray<CfIcon> ReadIcons(JsonElement root, string origin)
    {
        if (!root.TryGetProperty("icons", out JsonElement icons) || icons.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, "'icons' is missing or is not an array");
        }

        ImmutableArray<CfIcon>.Builder built = ImmutableArray.CreateBuilder<CfIcon>();
        string previousId = string.Empty;

        int index = 0;
        foreach (JsonElement element in icons.EnumerateArray())
        {
            string where = FormattableString.Invariant($"icons[{index}]");
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{where} is not an object");
            }

            RejectUnknownMembers(element, origin, where, ["id", "layers"]);

            string id = RequiredString(element, "id", origin, where);
            RequireIconId(id, origin, where);

            // Ascending ordinal, strictly: it is what makes the asset reviewable as a list, and a
            // duplicate id is the same comparison rather than a second pass over the whole set.
            if (string.CompareOrdinal(previousId, id) >= 0)
            {
                throw Malformed(
                    origin,
                    previousId.Length == 0
                        ? $"{where}.id is '{id}', which sorts before the empty string"
                        : $"{where}.id is '{id}', which does not sort strictly after '{previousId}'; "
                            + "icons are in ascending ordinal order of id and no id appears twice");
            }

            previousId = id;
            built.Add(new CfIcon(id, ReadLayers(element, origin, where)));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, "'icons' is empty");
        }

        return built.ToImmutable();
    }

    private static ImmutableArray<CfIconLayer> ReadLayers(JsonElement icon, string origin, string where)
    {
        if (!icon.TryGetProperty("layers", out JsonElement layers) || layers.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, $"{where}.layers is missing or is not an array");
        }

        ImmutableArray<CfIconLayer>.Builder built = ImmutableArray.CreateBuilder<CfIconLayer>();

        int index = 0;
        foreach (JsonElement element in layers.EnumerateArray())
        {
            string layerWhere = FormattableString.Invariant($"{where}.layers[{index}]");
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{layerWhere} is not an object");
            }

            RejectUnknownMembers(element, origin, layerWhere, ["fillRgba", "path"]);
            built.Add(new CfIconLayer(
                ReadFillRgba(element, origin, layerWhere),
                ReadPath(element, origin, layerWhere)));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, $"{where}.layers is empty; an icon that draws nothing is not a glyph");
        }

        return built.ToImmutable();
    }

    /// <summary>
    /// Reads a layer colour, held to the canonical <c>"#rrggbbaa"</c> spelling FS-08 §4 gives — the
    /// same one <see cref="IrColor.ToHex"/> writes. <see cref="IrColor.TryParse"/> accepts either
    /// case; requiring the canonical one keeps the asset from carrying two spellings of one colour,
    /// which a reader diffing the file would have to notice were the same.
    /// </summary>
    private static uint ReadFillRgba(JsonElement layer, string origin, string where)
    {
        string text = RequiredString(layer, "fillRgba", origin, where);
        if (!IrColor.TryParse(text, out uint rgba))
        {
            throw Malformed(origin, $"{where}.fillRgba is '{text}'; expected '#rrggbbaa' (FS-08 §4)");
        }

        string canonical = IrColor.ToHex(rgba);
        return string.Equals(text, canonical, StringComparison.Ordinal)
            ? rgba
            : throw Malformed(
                origin,
                $"{where}.fillRgba is '{text}'; the canonical spelling of that colour is "
                + $"'{canonical}' (FS-08 §4) and the asset states colours canonically");
    }

    /// <summary>
    /// Reads a layer's geometry and holds it to the unit view box. The range check is here rather
    /// than in <see cref="CfIconPathParser"/> because it is this asset's rule, not the IR's: a path
    /// coordinate outside 0…1 is a perfectly valid IR path that would draw outside the icon square
    /// FS-04 §5.10 allots — over the neighbouring cell's content, at whatever size the paint site
    /// happened to choose.
    /// </summary>
    private static ImmutableArray<IrPathSeg> ReadPath(JsonElement layer, string origin, string where)
    {
        string text = RequiredString(layer, "path", origin, where);
        if (!CfIconPathParser.TryParse(text, out IrPathSeg[]? path, out string error))
        {
            throw Malformed(origin, $"{where}.path is not an IR path: {error}");
        }

        foreach (IrPathSeg segment in path)
        {
            foreach (double arg in segment.Args)
            {
                if (arg is < 0.0 or > 1.0)
                {
                    throw Malformed(
                        origin,
                        FormattableString.Invariant($"{where}.path leaves the view box: {arg} is outside 0…1, ")
                            + "and FS-04 §5.10 authors every glyph in a 1×1 box");
                }
            }
        }

        return [.. path];
    }

    private static ImmutableArray<CfIconSet> ReadSets(
        JsonElement root,
        string origin,
        ImmutableArray<CfIcon> icons)
    {
        if (!root.TryGetProperty("sets", out JsonElement sets) || sets.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, "'sets' is missing or is not an array");
        }

        var byId = icons.ToDictionary(static icon => icon.Id, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        ImmutableArray<CfIconSet>.Builder built = ImmutableArray.CreateBuilder<CfIconSet>();

        int index = 0;
        foreach (JsonElement element in sets.EnumerateArray())
        {
            string where = FormattableString.Invariant($"sets[{index}]");
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{where} is not an object");
            }

            RejectUnknownMembers(element, origin, where, ["name", "icons"]);

            string name = RequiredString(element, "name", origin, where);
            if (!seen.Add(name))
            {
                throw Malformed(origin, $"{where}.name is '{name}', which an earlier set already uses");
            }

            if (!element.TryGetProperty("icons", out JsonElement members)
                || members.ValueKind != JsonValueKind.Array)
            {
                throw Malformed(origin, $"{where}.icons is missing or is not an array");
            }

            ImmutableArray<CfIcon>.Builder positions = ImmutableArray.CreateBuilder<CfIcon>();
            int position = 0;
            foreach (JsonElement member in members.EnumerateArray())
            {
                if (member.ValueKind != JsonValueKind.String)
                {
                    throw Malformed(origin, $"{where}.icons[{position}] is not a string");
                }

                string id = member.GetString() ?? string.Empty;
                if (!byId.TryGetValue(id, out CfIcon? icon))
                {
                    throw Malformed(
                        origin,
                        $"{where} ('{name}') names icon '{id}' at position "
                        + $"{position.ToString(System.Globalization.CultureInfo.InvariantCulture)}, "
                        + "which the asset does not declare");
                }

                positions.Add(icon);
                position++;
            }

            if (positions.Count == 0)
            {
                throw Malformed(origin, $"{where} ('{name}') names no icons");
            }

            built.Add(new CfIconSet(name, positions.ToImmutable()));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, "'sets' is empty");
        }

        return built.ToImmutable();
    }

    /// <summary>
    /// Holds an icon id to lowercase letters, digits and single interior hyphens. FS-04 §5.10's
    /// table is written that way throughout, and pinning it keeps a lookup from turning on
    /// whitespace or case that a reader of the table cannot see.
    /// </summary>
    private static void RequireIconId(string id, string origin, string where)
    {
        bool wellFormed = id.Length > 0 && id[0] != '-' && id[^1] != '-';
        for (int i = 0; wellFormed && i < id.Length; i++)
        {
            char c = id[i];
            wellFormed = c switch
            {
                >= 'a' and <= 'z' => true,
                >= '0' and <= '9' => true,
                '-' => id[i - 1] != '-',
                _ => false,
            };
        }

        if (!wellFormed)
        {
            throw Malformed(
                origin,
                $"{where}.id is '{id}'; an icon id is lowercase letters, digits and single interior "
                + "hyphens, as FS-04 §5.10's table spells them");
        }
    }

    private static void RejectUnknownMembers(
        JsonElement element,
        string origin,
        string where,
        string[] known)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!known.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Malformed(
                    origin,
                    $"{where} has an unknown member '{property.Name}'; this reader knows "
                    + $"{string.Join(", ", known)}");
            }
        }
    }

    private static string RequiredString(JsonElement element, string name, string origin, string where)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw Malformed(origin, $"{where}.{name} is missing or is not a string");
        }

        string text = value.GetString() ?? string.Empty;
        return text.Length == 0
            ? throw Malformed(origin, $"{where}.{name} is empty")
            : text;
    }

    private static int RequiredInt(JsonElement element, string name, string origin, string where)
    {
        if (!element.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out int number))
        {
            throw Malformed(origin, $"{where}.{name} is missing or is not a 32-bit integer");
        }

        return number;
    }

    private static InvalidOperationException Malformed(string origin, string detail) =>
        new($"The CF icon asset '{origin}' is malformed: {detail}.");
}
