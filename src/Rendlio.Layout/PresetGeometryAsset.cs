using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Rendlio.Layout;

/// <summary>
/// One <c>a:gd</c> — a name and the formula whose result is assigned to it (ECMA-376 Part 1
/// §20.1.9.11).
/// </summary>
/// <param name="Name">The guide's name, as other formulas and path points reference it.</param>
/// <param name="Formula">The <c>@fmla</c> text: an operator and its arguments, space separated.</param>
/// <remarks>
/// Declaration order is meaningful and is preserved: §20.1.9.11's note says outright that "the
/// order in which guides are specified determines the order in which their values are calculated",
/// so a guide may only reference one already evaluated.
/// </remarks>
internal sealed record GeometryGuide(string Name, string Formula);

/// <summary>
/// A preset's text rectangle — <c>a:rect</c>'s four edges as guide expressions (ECMA-376 Part 1
/// §20.1.9.22).
/// </summary>
/// <param name="Left">The <c>@l</c> expression.</param>
/// <param name="Top">The <c>@t</c> expression.</param>
/// <param name="Right">The <c>@r</c> expression.</param>
/// <param name="Bottom">The <c>@b</c> expression.</param>
/// <remarks>
/// FS-19 §7.1 is the consumer. All four attributes are <c>use="required"</c> on
/// <c>CT_GeomRect</c>, so a definition that states the element states all four; a definition that
/// states no element at all has no entry here, and §20.1.9.22's own default — "the bounding box for
/// the shape" — is what FS-19 §7.1's first arm gives it.
/// </remarks>
internal sealed record GeometryTextRect(string Left, string Top, string Right, string Bottom);

/// <summary>
/// <c>ST_PathFillMode</c> — how a path contributes to the shape's fill (FS-19 §2.1, §4).
/// </summary>
internal enum GeometryPathFill
{
    /// <summary>
    /// <c>norm</c>. The path fills with the shape's own fill. The attribute's default
    /// (ECMA-376 Part 1 §20.1.9.15: "If this attribute is omitted, a value of 'norm' is assumed").
    /// </summary>
    Norm,

    /// <summary><c>none</c>. The path contributes nothing to the fill.</summary>
    None,

    /// <summary><c>lighten</c>. A shading mode; FS-19 §2.1 puts a preset that uses one in tier 2.</summary>
    Lighten,

    /// <summary><c>lightenLess</c>. A shading mode.</summary>
    LightenLess,

    /// <summary><c>darken</c>. A shading mode.</summary>
    Darken,

    /// <summary><c>darkenLess</c>. A shading mode.</summary>
    DarkenLess,
}

/// <summary>
/// One of the six path commands FS-19 §2.1 admits (ECMA-376 Part 1 §20.1.9.4, .6, .7, .13, .14, .21).
/// </summary>
internal enum GeometryCommand
{
    /// <summary><c>moveTo</c>: one point. Starts a subpath without drawing (§20.1.9.14).</summary>
    MoveTo,

    /// <summary><c>lnTo</c>: one point. A straight line from the current point (§20.1.9.13).</summary>
    LnTo,

    /// <summary><c>arcTo</c>: <c>wR</c>, <c>hR</c>, <c>stAng</c>, <c>swAng</c> (§20.1.9.4).</summary>
    ArcTo,

    /// <summary><c>quadBezTo</c>: two points, control then end (§20.1.9.21).</summary>
    QuadBezTo,

    /// <summary><c>cubicBezTo</c>: three points, two controls then end (§20.1.9.7).</summary>
    CubicBezTo,

    /// <summary><c>close</c>: no arguments (§20.1.9.6).</summary>
    Close,
}

/// <summary>
/// One path command and its arguments, each argument still the guide expression or literal the
/// definition wrote.
/// </summary>
/// <param name="Command">Which command.</param>
/// <param name="Args">
/// The arguments in the standard's own order — <c>moveTo</c> and <c>lnTo</c> one <c>x,y</c> pair,
/// <c>quadBezTo</c> two, <c>cubicBezTo</c> three, <c>arcTo</c> the four attributes
/// <c>CT_Path2DArcTo</c> declares (<c>wR hR stAng swAng</c>), <c>close</c> none.
/// </param>
internal sealed record GeometryPathCommand(GeometryCommand Command, ImmutableArray<string> Args)
{
    /// <summary>How many arguments each command takes.</summary>
    /// <param name="command">The command.</param>
    /// <returns>The arity.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="command"/> is not one of the six. The asset reader is the caller that wants
    /// this: the table ships inside the assembly that reads it, so a command it cannot name is a
    /// defect here rather than a file's content.
    /// </exception>
    internal static int Arity(GeometryCommand command) =>
        TryArity(command, out int arity)
            ? arity
            : throw new ArgumentOutOfRangeException(nameof(command), command, "not a path command");

    /// <summary>How many arguments a command takes, without throwing on one outside the six.</summary>
    /// <param name="command">The command.</param>
    /// <param name="arity">The arity, or <c>-1</c> when the command is not one of the six.</param>
    /// <returns><see langword="true"/> when the command is one of the six.</returns>
    /// <remarks>
    /// What <see cref="ShapeOutline"/>'s walk asks, because a command outside the six is one of
    /// FS-19 §2.3 rule 7's malformed-path refusals there rather than a throw (FS-12 §4).
    /// </remarks>
    internal static bool TryArity(GeometryCommand command, out int arity)
    {
        arity = command switch
        {
            GeometryCommand.MoveTo or GeometryCommand.LnTo => 2,
            GeometryCommand.ArcTo or GeometryCommand.QuadBezTo => 4,
            GeometryCommand.CubicBezTo => 6,
            GeometryCommand.Close => 0,
            _ => -1,
        };

        return arity >= 0;
    }
}

/// <summary>
/// One <c>a:path</c> — a creation path in its own coordinate space (ECMA-376 Part 1 §20.1.9.15).
/// </summary>
/// <param name="Width">
/// <c>@w</c>, the maximum x of the path coordinate system, or <c>0</c> when the attribute is
/// absent — which is <c>CT_Path2D</c>'s own schema default and, per FS-19 OPEN-29, the value that
/// makes the path's points the shape coordinate system's.
/// </param>
/// <param name="Height"><c>@h</c>, the maximum y, or <c>0</c> when absent.</param>
/// <param name="Fill"><c>@fill</c>, defaulted to <see cref="GeometryPathFill.Norm"/>.</param>
/// <param name="Stroke"><c>@stroke</c>, defaulted to <see langword="true"/>.</param>
/// <param name="ExtrusionOk"><c>@extrusionOk</c>, defaulted to <see langword="false"/>.</param>
/// <param name="Commands">The commands, in document order.</param>
/// <remarks>
/// <b><c>ExtrusionOk</c> is carried and read by nothing.</b> FS-19 §6 draws no 3-D at all, so the
/// attribute has no consumer in this engine; it is transcribed because FS-19 §2.1 lists it, and
/// because the asset is a projection of the attachment rather than of what this module happens to
/// use. Its default is the one place the standard's prose and its own schema disagree: §20.1.9.15
/// says "If this attribute is omitted then a value of 0, or false is assumed" while
/// <c>CT_Path2D</c> declares <c>default="true"</c>. The prose's is taken, because FS-19 §2.1's own
/// example shape writes <c>false</c>, and because nothing here reads it either way — the
/// discrepancy is recorded in <c>docs/adr/021-preset-geometry-transcription.md</c> rather than
/// resolved, since resolving it would be a decision about a value with no consumer.
/// </remarks>
internal sealed record GeometryPath(
    int Width,
    int Height,
    GeometryPathFill Fill,
    bool Stroke,
    bool ExtrusionOk,
    ImmutableArray<GeometryPathCommand> Commands);

/// <summary>
/// One <c>presetShapeDefinition</c> as <c>spec/drawing/preset-geometries.json</c> carries it: the
/// adjust values, the guides, the text rectangle and the creation paths of one <c>ST_ShapeType</c>
/// member (FS-19 §2.1).
/// </summary>
/// <param name="Name">The <c>a:prstGeom/@prst</c> value this definition belongs to.</param>
/// <param name="AdjustValues"><c>a:avLst</c>'s guides — each a <c>val</c> formula (§20.1.9.5).</param>
/// <param name="Guides"><c>a:gdLst</c>'s guides, in the order they must be evaluated.</param>
/// <param name="TextRect"><c>a:rect</c>, or <see langword="null"/> when the definition states none.</param>
/// <param name="Paths"><c>a:pathLst</c>'s paths, in paint order (§20.1.9.15: later over earlier).</param>
internal sealed record PresetGeometryDefinition(
    string Name,
    ImmutableArray<GeometryGuide> AdjustValues,
    ImmutableArray<GeometryGuide> Guides,
    GeometryTextRect? TextRect,
    ImmutableArray<GeometryPath> Paths);

/// <summary>
/// The parsed form of <c>spec/drawing/preset-geometries.json</c> — FS-19 §2.1's preset table, and
/// the transcription of ECMA-376 Part 1's <c>presetShapeDefinitions.xml</c> that
/// <c>docs/adr/021-preset-geometry-transcription.md</c> records the provenance of.
/// </summary>
/// <remarks>
/// <para>
/// <b>The asset is the table.</b> FS-19 §2.1 names the JSON file as the place the definitions live,
/// so this type holds no geometry of its own and no per-preset special case: a preset is drawn from
/// its entry or it is not in tier 1, and §2.1's second arm — <c>F-LAY-shape-geometry-other</c>,
/// <c>unsupported</c>, W4201, the preset named — is what the painter does with a name
/// <see cref="TryGet"/> misses. That is why the miss is a <see langword="bool"/> and not a throw.
/// </para>
/// <para>
/// <b>Parsing is strict and fails loudly</b>, exactly as <c>CfIconAsset</c>'s does and for the same
/// reason: this file ships inside the assembly that reads it, so it is not hostile input and needs
/// none of the FS-12 guard machinery, but it must disagree with the build audibly rather than hand
/// back a half-populated table that draws the wrong outline much later. Unknown members are refused
/// too — a typo in the transcription would otherwise be silently dropped geometry.
/// </para>
/// <para>
/// <b>The strictness helpers are this reader's own</b>, and are deliberately not shared with
/// <c>CfIconAsset</c>'s: the two documents have no member in common, each refusal message names its
/// own asset, and this reader needs kinds that one does not (optional members, booleans, nested
/// arrays of objects). Folding the overlap into one helper is a change to a file this front does not
/// otherwise touch, so it is left to its own — RE-1239's result names it.
/// </para>
/// </remarks>
internal sealed class PresetGeometryAsset
{
    /// <summary>The only <c>assetVersion</c> this reader understands.</summary>
    internal const int SupportedAssetVersion = 1;

    /// <summary>
    /// Deepest nesting the asset has: root → presets → preset → pathLst → path → cmds → cmd →
    /// pts → value, with headroom.
    /// </summary>
    private const int MaxJsonDepth = 12;

    private static readonly string[] RootMembers = ["assetVersion", "provenance", "presets"];

    private static readonly string[] PresetMembers = ["avLst", "gdLst", "rect", "pathLst"];

    private static readonly string[] GuideMembers = ["name", "fmla"];

    private static readonly string[] RectMembers = ["l", "t", "r", "b"];

    private static readonly string[] PathMembers = ["w", "h", "fill", "stroke", "extrusionOk", "cmds"];

    private static readonly string[] CommandMembers = ["c", "pts"];

    private readonly ImmutableDictionary<string, PresetGeometryDefinition> _byName;

    private PresetGeometryAsset(
        ImmutableArray<PresetGeometryDefinition> presets,
        ImmutableDictionary<string, string> provenance)
    {
        Presets = presets;
        Provenance = provenance;
        _byName = presets.ToImmutableDictionary(static p => p.Name, StringComparer.Ordinal);
    }

    /// <summary>Every definition the asset carries, in the order the document declares them.</summary>
    internal ImmutableArray<PresetGeometryDefinition> Presets { get; }

    /// <summary>
    /// The asset's <c>provenance</c> block, flattened to string values — the scalar members only.
    /// </summary>
    /// <remarks>
    /// Carried so a test can hold the committed file to the source it claims, and so an operator
    /// reading a diagnostic can see which edition of the standard the outlines came from. Arrays
    /// and nested objects in the block are skipped rather than stringified: the members that matter
    /// to a reader are the URL, the two digests and the edition, and a flattened list would invent a
    /// separator no document states.
    /// </remarks>
    internal ImmutableDictionary<string, string> Provenance { get; }

    /// <summary>Looks up one preset's definition by its <c>@prst</c> value.</summary>
    /// <param name="prst">The <c>ST_ShapeType</c> value read from the file.</param>
    /// <param name="definition">The definition, or <see langword="null"/> when it is not in tier 1.</param>
    /// <returns><see langword="false"/> for a preset outside the table — FS-19 §2.1's W4201 case.</returns>
    /// <remarks>
    /// Ordinal, case-SENSITIVE: <c>@prst</c> is an XSD enumeration and <c>RoundRect</c> is not one
    /// of its values, so a producer that writes it has written something this module cannot
    /// interpret rather than a differently-cased spelling of something it can. The same reason and
    /// the same wording as <c>CfIconAsset.TryGetSet</c>.
    /// </remarks>
    internal bool TryGet(string prst, [NotNullWhen(true)] out PresetGeometryDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(prst);
        return _byName.TryGetValue(prst, out definition);
    }

    /// <summary>Reads a UTF-8 <c>preset-geometries.json</c> document.</summary>
    /// <param name="utf8">The document's bytes.</param>
    /// <param name="origin">What to call the document in an error message.</param>
    /// <returns>The parsed asset.</returns>
    /// <exception cref="InvalidOperationException">
    /// The document is not well-formed JSON, or does not satisfy the shape
    /// <c>spec/drawing/README.md</c> documents.
    /// </exception>
    internal static PresetGeometryAsset Parse(ReadOnlySpan<byte> utf8, string origin)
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

            RejectUnknownMembers(root, origin, "the root", RootMembers);

            int version = RequiredInt(root, "assetVersion", origin, "the root");
            if (version != SupportedAssetVersion)
            {
                throw Malformed(
                    origin,
                    FormattableString.Invariant($"assetVersion is {version}; ")
                        + FormattableString.Invariant(
                            $"this reader understands {SupportedAssetVersion}"));
            }

            ImmutableDictionary<string, string> provenance = ReadProvenance(root, origin);
            ImmutableArray<PresetGeometryDefinition> presets = ReadPresets(root, origin);
            return new PresetGeometryAsset(presets, provenance);
        }
    }

    /// <summary>Reads the scalar members of the <c>provenance</c> block.</summary>
    private static ImmutableDictionary<string, string> ReadProvenance(JsonElement root, string origin)
    {
        if (!root.TryGetProperty("provenance", out JsonElement block)
            || block.ValueKind != JsonValueKind.Object)
        {
            throw Malformed(origin, "'provenance' is missing or is not an object");
        }

        ImmutableDictionary<string, string>.Builder built =
            ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);

        foreach (JsonProperty property in block.EnumerateObject())
        {
            string? value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",

                // An array or a nested object is a member whose reader would have to invent a
                // separator; ADR-021 and the README carry those, and nothing in the engine reads
                // them.
                _ => null,
            };

            if (value is not null)
            {
                built[property.Name] = value;
            }
        }

        // Named rather than counted: these four are what make the file's claim about its source
        // checkable, and a transcription that lost one of them would still parse.
        foreach (string required in (string[])["sourceFile", "sourceSha256", "edition", "derivation"])
        {
            if (!built.ContainsKey(required))
            {
                throw Malformed(origin, $"provenance.{required} is missing or is not a scalar");
            }
        }

        return built.ToImmutable();
    }

    private static ImmutableArray<PresetGeometryDefinition> ReadPresets(JsonElement root, string origin)
    {
        if (!root.TryGetProperty("presets", out JsonElement presets)
            || presets.ValueKind != JsonValueKind.Object)
        {
            throw Malformed(origin, "'presets' is missing or is not an object");
        }

        ImmutableArray<PresetGeometryDefinition>.Builder built =
            ImmutableArray.CreateBuilder<PresetGeometryDefinition>();
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (JsonProperty property in presets.EnumerateObject())
        {
            string name = property.Name;
            string where = $"presets.{name}";

            if (name.Length == 0)
            {
                throw Malformed(origin, "presets has an entry with an empty name");
            }

            if (!seen.Add(name))
            {
                // JSON admits a duplicate key and System.Text.Json keeps the last; the source
                // attachment has one such duplicate of its own (upDownArrow), so a transcription
                // that emitted a name twice is a thing that could happen and must not be resolved
                // by whichever copy came last.
                throw Malformed(origin, $"presets declares '{name}' more than once");
            }

            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{where} is not an object");
            }

            built.Add(ReadPreset(name, property.Value, origin, where));
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, "'presets' is empty");
        }

        return built.ToImmutable();
    }

    private static PresetGeometryDefinition ReadPreset(
        string name,
        JsonElement element,
        string origin,
        string where)
    {
        RejectUnknownMembers(element, origin, where, PresetMembers);

        ImmutableArray<GeometryGuide> adjusts = ReadGuides(element, "avLst", origin, where);
        ImmutableArray<GeometryGuide> guides = ReadGuides(element, "gdLst", origin, where);
        GeometryTextRect? rect = ReadTextRect(element, origin, where);
        ImmutableArray<GeometryPath> paths = ReadPaths(element, origin, where);

        return new PresetGeometryDefinition(name, adjusts, guides, rect, paths);
    }

    private static ImmutableArray<GeometryGuide> ReadGuides(
        JsonElement preset,
        string member,
        string origin,
        string where)
    {
        if (!preset.TryGetProperty(member, out JsonElement list))
        {
            // Absent is the common case: the attachment states avLst on 122 of its 187 definitions
            // and gdLst on 172, and a definition with no adjust or no derived guide simply omits
            // the element. An empty array is the same thing said longer.
            return [];
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, $"{where}.{member} is not an array");
        }

        ImmutableArray<GeometryGuide>.Builder built = ImmutableArray.CreateBuilder<GeometryGuide>();
        int index = 0;
        foreach (JsonElement row in list.EnumerateArray())
        {
            string rowWhere = FormattableString.Invariant($"{where}.{member}[{index}]");
            if (row.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{rowWhere} is not an object");
            }

            RejectUnknownMembers(row, origin, rowWhere, GuideMembers);
            built.Add(new GeometryGuide(
                RequiredString(row, "name", origin, rowWhere),
                RequiredString(row, "fmla", origin, rowWhere)));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, $"{where}.{member} is present and empty; omit the member instead");
        }

        return built.ToImmutable();
    }

    private static GeometryTextRect? ReadTextRect(JsonElement preset, string origin, string where)
    {
        if (!preset.TryGetProperty("rect", out JsonElement rect))
        {
            // The key is omitted where the definition states no a:rect, which FS-19 §7.1's first
            // arm and §20.1.9.22's own default ("the bounding box for the shape") then supply. Two
            // tier-1 presets are in that position: line and lineInv.
            return null;
        }

        if (rect.ValueKind != JsonValueKind.Object)
        {
            throw Malformed(origin, $"{where}.rect is not an object");
        }

        RejectUnknownMembers(rect, origin, $"{where}.rect", RectMembers);
        return new GeometryTextRect(
            RequiredString(rect, "l", origin, $"{where}.rect"),
            RequiredString(rect, "t", origin, $"{where}.rect"),
            RequiredString(rect, "r", origin, $"{where}.rect"),
            RequiredString(rect, "b", origin, $"{where}.rect"));
    }

    private static ImmutableArray<GeometryPath> ReadPaths(JsonElement preset, string origin, string where)
    {
        if (!preset.TryGetProperty("pathLst", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, $"{where}.pathLst is missing or is not an array");
        }

        ImmutableArray<GeometryPath>.Builder built = ImmutableArray.CreateBuilder<GeometryPath>();
        int index = 0;
        foreach (JsonElement path in list.EnumerateArray())
        {
            string pathWhere = FormattableString.Invariant($"{where}.pathLst[{index}]");
            if (path.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{pathWhere} is not an object");
            }

            RejectUnknownMembers(path, origin, pathWhere, PathMembers);
            built.Add(new GeometryPath(
                OptionalNonNegativeInt(path, "w", origin, pathWhere),
                OptionalNonNegativeInt(path, "h", origin, pathWhere),
                ReadFillMode(path, origin, pathWhere),
                OptionalBool(path, "stroke", origin, pathWhere, @default: true),
                OptionalBool(path, "extrusionOk", origin, pathWhere, @default: false),
                ReadCommands(path, origin, pathWhere)));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, $"{where}.pathLst is empty; a preset with no path draws nothing");
        }

        return built.ToImmutable();
    }

    private static GeometryPathFill ReadFillMode(JsonElement path, string origin, string where)
    {
        if (!path.TryGetProperty("fill", out JsonElement fill))
        {
            // §20.1.9.15: "If this attribute is omitted, a value of 'norm' is assumed."
            return GeometryPathFill.Norm;
        }

        if (fill.ValueKind != JsonValueKind.String)
        {
            throw Malformed(origin, $"{where}.fill is not a string");
        }

        return fill.GetString() switch
        {
            "norm" => GeometryPathFill.Norm,
            "none" => GeometryPathFill.None,
            "lighten" => GeometryPathFill.Lighten,
            "lightenLess" => GeometryPathFill.LightenLess,
            "darken" => GeometryPathFill.Darken,
            "darkenLess" => GeometryPathFill.DarkenLess,
            string other => throw Malformed(
                origin,
                $"{where}.fill is '{other}', which is not an ST_PathFillMode value"),
            null => throw Malformed(origin, $"{where}.fill is null"),
        };
    }

    private static ImmutableArray<GeometryPathCommand> ReadCommands(
        JsonElement path,
        string origin,
        string where)
    {
        if (!path.TryGetProperty("cmds", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, $"{where}.cmds is missing or is not an array");
        }

        ImmutableArray<GeometryPathCommand>.Builder built =
            ImmutableArray.CreateBuilder<GeometryPathCommand>();
        int index = 0;
        foreach (JsonElement command in list.EnumerateArray())
        {
            string cmdWhere = FormattableString.Invariant($"{where}.cmds[{index}]");
            if (command.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(origin, $"{cmdWhere} is not an object");
            }

            RejectUnknownMembers(command, origin, cmdWhere, CommandMembers);

            string token = RequiredString(command, "c", origin, cmdWhere);
            GeometryCommand kind = token switch
            {
                "moveTo" => GeometryCommand.MoveTo,
                "lnTo" => GeometryCommand.LnTo,
                "arcTo" => GeometryCommand.ArcTo,
                "quadBezTo" => GeometryCommand.QuadBezTo,
                "cubicBezTo" => GeometryCommand.CubicBezTo,
                "close" => GeometryCommand.Close,
                _ => throw Malformed(
                    origin,
                    $"{cmdWhere}.c is '{token}'; FS-19 §2.1 admits moveTo, lnTo, arcTo, quadBezTo, "
                        + "cubicBezTo and close"),
            };

            ImmutableArray<string> args = ReadArgs(command, origin, cmdWhere);
            int arity = GeometryPathCommand.Arity(kind);
            if (args.Length != arity)
            {
                throw Malformed(
                    origin,
                    FormattableString.Invariant(
                        $"{cmdWhere} is '{token}' with {args.Length} argument(s); it takes {arity}"));
            }

            built.Add(new GeometryPathCommand(kind, args));
            index++;
        }

        if (built.Count == 0)
        {
            throw Malformed(origin, $"{where}.cmds is empty; a path with no command draws nothing");
        }

        if (built[0].Command != GeometryCommand.MoveTo)
        {
            // A creation path has no current point until a moveTo gives it one (§20.1.9.14), and
            // FS-08 §3.1 says the same of the IR path this becomes. Refused here so that neither
            // ShapeOutline nor IrValidator has to describe a path that cannot exist.
            throw Malformed(
                origin,
                $"{where}.cmds[0] is '{built[0].Command}'; a path begins with moveTo — there is no "
                    + "current point otherwise (§20.1.9.14, FS-08 §3.1)");
        }

        return built.ToImmutable();
    }

    private static ImmutableArray<string> ReadArgs(JsonElement command, string origin, string where)
    {
        if (!command.TryGetProperty("pts", out JsonElement pts) || pts.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(origin, $"{where}.pts is missing or is not an array");
        }

        ImmutableArray<string>.Builder built = ImmutableArray.CreateBuilder<string>();
        int index = 0;
        foreach (JsonElement arg in pts.EnumerateArray())
        {
            if (arg.ValueKind != JsonValueKind.String)
            {
                throw Malformed(origin, FormattableString.Invariant($"{where}.pts[{index}] is not a string"));
            }

            string text = arg.GetString() ?? string.Empty;
            if (text.Length == 0)
            {
                throw Malformed(origin, FormattableString.Invariant($"{where}.pts[{index}] is empty"));
            }

            built.Add(text);
            index++;
        }

        return built.ToImmutable();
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

    private static int OptionalNonNegativeInt(JsonElement element, string name, string origin, string where)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < 0)
        {
            throw Malformed(
                origin,
                $"{where}.{name} is not a non-negative 32-bit integer; @w and @h are "
                    + "ST_PositiveCoordinate");
        }

        return number;
    }

    private static bool OptionalBool(
        JsonElement element,
        string name,
        string origin,
        string where,
        bool @default)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return @default;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Malformed(origin, $"{where}.{name} is not a boolean"),
        };
    }

    private static InvalidOperationException Malformed(string origin, string detail) =>
        new($"The preset geometry asset '{origin}' is malformed: {detail}.");
}
