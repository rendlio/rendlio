namespace Rendlio.Model;

/// <summary>
/// One <c>a:gd</c> — a named guide or adjust value and its formula, <b>unevaluated</b>
/// (ECMA-376 Part 1 §20.1.9.11; FS-19 §2.3).
/// </summary>
/// <param name="Name"><c>@name</c>, as written.</param>
/// <param name="Formula">
/// <c>@fmla</c>, <b>exactly as written</b> — <c>"val 16667"</c>, <c>"*/ ss a 100000"</c>. FS-19
/// §2.3's guide language is evaluated by RE-1162 phase 3 in <c>Rendlio.Layout</c>, so the reader
/// carries the string and not a parse of it: the model stage has no geometry engine, and one that
/// pre-parsed here would have to invent an answer for a formula phase 3 refuses (§2.3 rule 7).
/// </param>
public readonly record struct GeometryGuide(string Name, string Formula);

/// <summary>
/// A shape's text rectangle — an <c>a:rect</c>'s four guide expressions (FS-19 §2.1, §7.1).
/// </summary>
/// <param name="Left"><c>@l</c>, a guide expression as written.</param>
/// <param name="Top"><c>@t</c>.</param>
/// <param name="Right"><c>@r</c>.</param>
/// <param name="Bottom"><c>@b</c>.</param>
public readonly record struct GeometryRectangle(string Left, string Top, string Right, string Bottom);

/// <summary>
/// Which command an <c>a:path</c> child is — FS-19 §2.1's six-element vocabulary
/// (ECMA-376 Part 1 §20.1.9.16 and the elements around it).
/// </summary>
public enum PathCommandKind
{
    /// <summary>An element outside the six below; see <see cref="PathCommand.Element"/> for which.</summary>
    Other,

    /// <summary><c>a:moveTo</c> — one point.</summary>
    MoveTo,

    /// <summary><c>a:lnTo</c> — one point.</summary>
    LineTo,

    /// <summary><c>a:arcTo</c> — <c>@wR</c>, <c>@hR</c>, <c>@stAng</c>, <c>@swAng</c>.</summary>
    ArcTo,

    /// <summary><c>a:quadBezTo</c> — two points.</summary>
    QuadraticBezierTo,

    /// <summary><c>a:cubicBezTo</c> — three points.</summary>
    CubicBezierTo,

    /// <summary><c>a:close</c> — no arguments.</summary>
    Close,
}

/// <summary>One command of an <c>a:path</c>, arguments unevaluated (FS-19 §2.1).</summary>
/// <param name="Kind">Which command.</param>
/// <param name="Element">
/// The element's local name as the file wrote it. Carried even for the six named kinds so that a
/// <see cref="PathCommandKind.Other"/> is nameable and a consumer never has to map back.
/// </param>
/// <param name="Arguments">
/// The command's arguments as guide expressions, in the order the standard states them: for a
/// point-bearing command, each <c>a:pt</c>'s <c>@x</c> then <c>@y</c> in document order; for
/// <see cref="PathCommandKind.ArcTo"/>, <c>@wR</c>, <c>@hR</c>, <c>@stAng</c>, <c>@swAng</c>; for
/// <see cref="PathCommandKind.Close"/>, empty. An attribute the file omitted contributes no entry,
/// so a malformed command arrives short rather than padded with a value nothing stated.
/// </param>
public sealed record PathCommand(PathCommandKind Kind, string Element, IReadOnlyList<string> Arguments)
{
    /// <inheritdoc/>
    public bool Equals(PathCommand? other) =>
        other is not null
        && Kind == other.Kind
        && string.Equals(Element, other.Element, StringComparison.Ordinal)
        && ModelSequence.Equal(Arguments, other.Arguments);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(Kind, Element, ModelSequence.Hash(Arguments));
}

/// <summary>
/// <c>a:path/@fill</c> — <c>ST_PathFillMode</c> (FS-19 §2.1's fill-mode rule).
/// </summary>
/// <remarks>
/// <see cref="Normal"/> is the schema default and is therefore first. The four shading modes are
/// the reason §2.1's tier-1 table is smaller than <c>ST_ShapeType</c>: each asks for a factor the
/// standard does not give (FS-19 <b>OPEN-5</b>), and inventing one is the guess CONTRIBUTING.md forbids.
/// </remarks>
public enum PathFillMode
{
    /// <summary><c>norm</c> — the shape's own fill.</summary>
    Normal,

    /// <summary><c>none</c> — the path contributes nothing to the fill.</summary>
    None,

    /// <summary><c>lighten</c>.</summary>
    Lighten,

    /// <summary><c>lightenLess</c>.</summary>
    LightenLess,

    /// <summary><c>darken</c>.</summary>
    Darken,

    /// <summary><c>darkenLess</c>.</summary>
    DarkenLess,
}

/// <summary>One <c>a:path</c> of a custom geometry (FS-19 §2.1).</summary>
/// <param name="Width"><c>@w</c> — the path's own coordinate width in EMU, or null when absent.</param>
/// <param name="Height"><c>@h</c>, or null when absent.</param>
/// <param name="Fill"><c>@fill</c>; <see cref="PathFillMode.Normal"/> when absent.</param>
/// <param name="Stroke"><c>@stroke</c>; the schema default is <see langword="true"/>.</param>
/// <param name="ExtrusionOk"><c>@extrusionOk</c>; the schema default is <see langword="true"/>.</param>
/// <param name="Commands">The path's commands, in document order.</param>
public sealed record GeometryPath(
    long? Width,
    long? Height,
    PathFillMode Fill,
    bool Stroke,
    bool ExtrusionOk,
    IReadOnlyList<PathCommand> Commands)
{
    /// <inheritdoc/>
    public bool Equals(GeometryPath? other) =>
        other is not null
        && Width == other.Width
        && Height == other.Height
        && Fill == other.Fill
        && Stroke == other.Stroke
        && ExtrusionOk == other.ExtrusionOk
        && ModelSequence.Equal(Commands, other.Commands);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(Width, Height, Fill, Stroke, ExtrusionOk, ModelSequence.Hash(Commands));
}

/// <summary>
/// A shape's geometry element, as one of the two kinds <c>EG_Geometry</c> admits (FS-19 §2).
/// </summary>
/// <remarks>
/// <para>The hierarchy is closed — the constructor is inaccessible outside this assembly — the same
/// shape <see cref="Fill"/> and <see cref="CellValue"/> take: <c>a:prstGeom</c> and
/// <c>a:custGeom</c> are the whole vocabulary, and a third would need FS-19 §2 edited first.</para>
/// <para><b>Nothing here is evaluated.</b> FS-19 §2.3's guide language, the path coordinate mapping
/// and the <c>≤ 90°</c> arc flattening are RE-1162 phase 3's, in <c>Rendlio.Layout</c>; this model
/// carries what the part states so that phase has something to evaluate without re-opening it.</para>
/// </remarks>
public abstract record ShapeGeometry
{
    private protected ShapeGeometry()
    {
    }

    /// <summary><c>a:prstGeom</c> — one of <c>ST_ShapeType</c>'s presets (FS-19 §2.1).</summary>
    /// <param name="Name">
    /// <c>@prst</c>, as written. <b>Not checked against FS-19 §2.2's tier-1 table here</b>: the
    /// table is <c>spec/drawing/preset-geometries.json</c>'s, which RE-1162 phase 3 transcribes,
    /// and a reader that pre-judged the preset would be holding half of §2.1's rule.
    /// </param>
    /// <param name="Adjustments">
    /// <c>a:avLst</c>'s <c>a:gd</c> entries, in document order. Empty for a preset that states no
    /// <c>a:avLst</c> and equally for one that states an empty one. <b>An override naming a guide
    /// the preset does not define is kept</b> — which of them survive is §2.3 rule 2's question and
    /// therefore the evaluator's.
    /// </param>
    public sealed record Preset(string Name, IReadOnlyList<GeometryGuide> Adjustments) : ShapeGeometry
    {
        /// <inheritdoc/>
        public bool Equals(Preset? other) =>
            other is not null
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && ModelSequence.Equal(Adjustments, other.Adjustments);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Name, ModelSequence.Hash(Adjustments));
    }

    /// <summary><c>a:custGeom</c> — the shape's own paths (FS-19 §2.3 rule 6).</summary>
    /// <param name="Adjustments"><c>a:avLst</c>'s entries, in document order.</param>
    /// <param name="Guides"><c>a:gdLst</c>'s entries, in document order — §2.3 evaluates them left to right.</param>
    /// <param name="TextRectangle">
    /// <c>a:rect</c>, or <see langword="null"/> when the geometry states none — which FS-19 §7.1
    /// answers with the frame box (<b>OPEN-22</b>).
    /// </param>
    /// <param name="Paths"><c>a:pathLst</c>'s paths, in document order. Empty when the list is.</param>
    public sealed record Custom(
        IReadOnlyList<GeometryGuide> Adjustments,
        IReadOnlyList<GeometryGuide> Guides,
        GeometryRectangle? TextRectangle,
        IReadOnlyList<GeometryPath> Paths) : ShapeGeometry
    {
        /// <inheritdoc/>
        public bool Equals(Custom? other) =>
            other is not null
            && ModelSequence.Equal(Adjustments, other.Adjustments)
            && ModelSequence.Equal(Guides, other.Guides)
            && TextRectangle == other.TextRectangle
            && ModelSequence.Equal(Paths, other.Paths);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(
            ModelSequence.Hash(Adjustments),
            ModelSequence.Hash(Guides),
            TextRectangle,
            ModelSequence.Hash(Paths));
    }
}
