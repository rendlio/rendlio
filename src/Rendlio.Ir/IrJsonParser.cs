using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Ir;

/// <summary>
/// Reads IR JSON back into a <see cref="DocumentIr"/>. The reader is deliberately strict — it is
/// the other half of a golden-file oracle: unknown members, duplicate members, unknown <c>op</c>
/// tokens and unknown enum tokens are all hard failures (FS-08 §3.1). It is lenient only where
/// FS-08 §6 says two forms are valid: member order is free, an absent optional member takes its
/// documented default, colors may use either hex case, and image bytes may be base64 or the
/// harness <c>$file:</c> externalization.
/// </summary>
internal static class IrJsonParser
{
    // IR nesting is fixed by the schema and bottoms out at eight levels
    // (document → pages → page → ops → op → path → segment → args), so this is a hostile-input
    // guard rather than a limit any real document can reach (FS-12 spirit).
    private const int MaxJsonDepth = 64;

    internal static DocumentIr Read(ReadOnlyMemory<byte> utf8Json, IrJsonReadOptions options)
    {
        JsonDocumentOptions documentOptions = new()
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = MaxJsonDepth,
        };

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Json, documentOptions);
        }
        catch (JsonException ex)
        {
            throw new IrFormatException("The IR document is not well-formed JSON: " + ex.Message, ex);
        }

        using (document)
        {
            return ReadDocument(document.RootElement, options);
        }
    }

    private static DocumentIr ReadDocument(JsonElement element, IrJsonReadOptions options)
    {
        const string path = "";
        RequireObject(element, "the IR document");

        string? irVersion = null;
        IrMeta? meta = null;
        IReadOnlyList<IrFont>? fonts = null;
        IReadOnlyList<IrImage>? images = null;
        IReadOnlyList<IrPage>? pages = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "irVersion":
                    RejectDuplicate(irVersion is not null, path, property.Name);
                    irVersion = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "meta":
                    RejectDuplicate(meta is not null, path, property.Name);
                    meta = ReadMeta(property.Value, Member(path, property.Name));
                    break;

                case "fonts":
                    RejectDuplicate(fonts is not null, path, property.Name);
                    fonts = ReadList(property.Value, Member(path, property.Name), static (e, p) => ReadFont(e, p));
                    break;

                case "images":
                    RejectDuplicate(images is not null, path, property.Name);
                    images = ReadList(property.Value, Member(path, property.Name), (e, p) => ReadImage(e, p, options));
                    break;

                case "pages":
                    RejectDuplicate(pages is not null, path, property.Name);
                    pages = ReadList(property.Value, Member(path, property.Name), static (e, p) => ReadPage(e, p));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new DocumentIr(
            Require(irVersion, path, "irVersion"),
            Require(meta, path, "meta"),
            Require(fonts, path, "fonts"),
            Require(images, path, "images"),
            Require(pages, path, "pages"));
    }

    private static IrMeta ReadMeta(JsonElement element, string path)
    {
        RequireObject(element, path);

        string? engineVersion = null;
        string? sourceSha256 = null;
        bool? deterministic = null;
        string? title = null;
        bool titleSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "engineVersion":
                    RejectDuplicate(engineVersion is not null, path, property.Name);
                    engineVersion = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "sourceSha256":
                    RejectDuplicate(sourceSha256 is not null, path, property.Name);
                    sourceSha256 = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "deterministic":
                    RejectDuplicate(deterministic.HasValue, path, property.Name);
                    deterministic = ReadBoolean(property.Value, Member(path, property.Name));
                    break;

                case "title":
                    RejectDuplicate(titleSeen, path, property.Name);
                    titleSeen = true;
                    title = ReadNullableString(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrMeta(
            Require(engineVersion, path, "engineVersion"),
            Require(sourceSha256, path, "sourceSha256"),
            Require(deterministic, path, "deterministic"),
            title);
    }

    private static IrFont ReadFont(JsonElement element, string path)
    {
        RequireObject(element, path);

        int? id = null;
        string? family = null;
        int? weight = null;
        bool? italic = null;
        string? sourceSha256 = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "id":
                    RejectDuplicate(id.HasValue, path, property.Name);
                    id = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "family":
                    RejectDuplicate(family is not null, path, property.Name);
                    family = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "weight":
                    RejectDuplicate(weight.HasValue, path, property.Name);
                    weight = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "italic":
                    RejectDuplicate(italic.HasValue, path, property.Name);
                    italic = ReadBoolean(property.Value, Member(path, property.Name));
                    break;

                case "sourceSha256":
                    RejectDuplicate(sourceSha256 is not null, path, property.Name);
                    sourceSha256 = ReadString(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrFont(
            Require(id, path, "id"),
            Require(family, path, "family"),
            Require(weight, path, "weight"),
            Require(italic, path, "italic"),
            Require(sourceSha256, path, "sourceSha256"));
    }

    private static IrImage ReadImage(JsonElement element, string path, IrJsonReadOptions options)
    {
        RequireObject(element, path);

        int? id = null;
        string? codec = null;
        string? sha256 = null;
        byte[]? bytes = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "id":
                    RejectDuplicate(id.HasValue, path, property.Name);
                    id = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "codec":
                    RejectDuplicate(codec is not null, path, property.Name);
                    codec = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "sha256":
                    RejectDuplicate(sha256 is not null, path, property.Name);
                    sha256 = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "bytes":
                    RejectDuplicate(bytes is not null, path, property.Name);
                    bytes = ReadImageBytes(property.Value, Member(path, property.Name), options);
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrImage(
            Require(id, path, "id"),
            Require(codec, path, "codec"),
            Require(sha256, path, "sha256"),
            Require(bytes, path, "bytes"));
    }

    private static IrPage ReadPage(JsonElement element, string path)
    {
        RequireObject(element, path);

        double? widthPt = null;
        double? heightPt = null;
        IReadOnlyList<IrOp>? ops = null;
        IReadOnlyList<IrLink>? links = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "widthPt":
                    RejectDuplicate(widthPt.HasValue, path, property.Name);
                    widthPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "heightPt":
                    RejectDuplicate(heightPt.HasValue, path, property.Name);
                    heightPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "ops":
                    RejectDuplicate(ops is not null, path, property.Name);
                    ops = ReadList(property.Value, Member(path, property.Name), static (e, p) => ReadOp(e, p));
                    break;

                case "links":
                    RejectDuplicate(links is not null, path, property.Name);
                    links = ReadList(property.Value, Member(path, property.Name), static (e, p) => ReadLink(e, p));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrPage(
            Require(widthPt, path, "widthPt"),
            Require(heightPt, path, "heightPt"),
            Require(ops, path, "ops"),
            links);
    }

    private static IrLink ReadLink(JsonElement element, string path)
    {
        RequireObject(element, path);

        IrRect? rect = null;
        string? uri = null;
        IrDestination? target = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "rect":
                    RejectDuplicate(rect.HasValue, path, property.Name);
                    rect = ReadRect(property.Value, Member(path, property.Name));
                    break;

                case "uri":
                    RejectDuplicate(uri is not null, path, property.Name);
                    uri = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "target":
                    RejectDuplicate(target is not null, path, property.Name);
                    target = ReadDestination(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrLink(Require(rect, path, "rect"), uri, target);
    }

    private static IrDestination ReadDestination(JsonElement element, string path)
    {
        RequireObject(element, path);

        int? page = null;
        double? xPt = null;
        double? yPt = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "page":
                    RejectDuplicate(page.HasValue, path, property.Name);
                    page = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "xPt":
                    RejectDuplicate(xPt.HasValue, path, property.Name);
                    xPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "yPt":
                    RejectDuplicate(yPt.HasValue, path, property.Name);
                    yPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrDestination(
            Require(page, path, "page"),
            Require(xPt, path, "xPt"),
            Require(yPt, path, "yPt"));
    }

    private static IrOp ReadOp(JsonElement element, string path)
    {
        RequireObject(element, path);

        if (!element.TryGetProperty("op", out JsonElement opElement))
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"{Describe(path)}: missing required member 'op' — every IR op carries its discriminator (FS-08 §3.1)."));
        }

        string op = ReadString(opElement, Member(path, "op"));

        return op switch
        {
            IrOpNames.Save => ReadStateOp(element, path, new IrSaveOp()),
            IrOpNames.Restore => ReadStateOp(element, path, new IrRestoreOp()),
            IrOpNames.ClipRect => ReadClipRectOp(element, path),
            IrOpNames.FillRect => ReadFillRectOp(element, path),
            IrOpNames.Line => ReadLineOp(element, path),
            IrOpNames.FillPath => ReadFillPathOp(element, path),
            IrOpNames.StrokePath => ReadStrokePathOp(element, path),
            IrOpNames.Text => ReadTextOp(element, path),
            IrOpNames.Image => ReadImageOp(element, path),
            _ => throw new IrFormatException(FormattableString.Invariant(
                $"{Describe(path)}: unknown op '{op}'. IR 1.0 is frozen at the nine ops of FS-08 §3.1 and consumers reject anything else.")),
        };
    }

    private static IrOp ReadStateOp(JsonElement element, string path, IrOp op)
    {
        bool opSeen = false;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!string.Equals(property.Name, "op", StringComparison.Ordinal))
            {
                throw UnknownMember(path, property.Name);
            }

            RejectDuplicate(opSeen, path, property.Name);
            opSeen = true;
        }

        return op;
    }

    private static IrClipRectOp ReadClipRectOp(JsonElement element, string path)
    {
        IrRect? rect = null;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "rect":
                    RejectDuplicate(rect.HasValue, path, property.Name);
                    rect = ReadRect(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrClipRectOp(Require(rect, path, "rect"));
    }

    private static IrFillRectOp ReadFillRectOp(JsonElement element, string path)
    {
        IrRect? rect = null;
        uint? rgba = null;
        IrTile? tile = null;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "rect":
                    RejectDuplicate(rect.HasValue, path, property.Name);
                    rect = ReadRect(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "tile":
                    RejectDuplicate(tile is not null, path, property.Name);
                    tile = ReadTile(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrFillRectOp(Require(rect, path, "rect"), Require(rgba, path, "rgba")) { Tile = tile };
    }

    private static IrTile ReadTile(JsonElement element, string path)
    {
        RequireObject(element, path);

        ulong? dots = null;
        uint? rgba = null;
        double? sizePt = null;
        double? x = null;
        double? y = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "dots":
                    RejectDuplicate(dots.HasValue, path, property.Name);
                    dots = ReadDots(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "sizePt":
                    RejectDuplicate(sizePt.HasValue, path, property.Name);
                    sizePt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "x":
                    RejectDuplicate(x.HasValue, path, property.Name);
                    x = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "y":
                    RejectDuplicate(y.HasValue, path, property.Name);
                    y = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrTile(
            Require(dots, path, "dots"),
            Require(rgba, path, "rgba"),
            Require(sizePt, path, "sizePt"),
            Require(x, path, "x"),
            Require(y, path, "y"));
    }

    private static ulong ReadDots(JsonElement element, string path)
    {
        string text = ReadString(element, path);
        return text.Length == 16
            && text.All(static digit => char.IsAsciiDigit(digit) || digit is >= 'a' and <= 'f')
            && ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong dots)
                ? dots
                : throw new IrFormatException(FormattableString.Invariant(
                    $"{Describe(path)}: '{text}' is not eight rows of eight dots, as sixteen lowercase hexadecimal digits (FS-08 §3.1)."));
    }

    private static IrLineOp ReadLineOp(JsonElement element, string path)
    {
        double? x1 = null;
        double? y1 = null;
        double? x2 = null;
        double? y2 = null;
        uint? rgba = null;
        double? widthPt = null;
        IReadOnlyList<double>? dash = null;
        bool dashSeen = false;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "x1":
                    RejectDuplicate(x1.HasValue, path, property.Name);
                    x1 = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "y1":
                    RejectDuplicate(y1.HasValue, path, property.Name);
                    y1 = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "x2":
                    RejectDuplicate(x2.HasValue, path, property.Name);
                    x2 = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "y2":
                    RejectDuplicate(y2.HasValue, path, property.Name);
                    y2 = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "widthPt":
                    RejectDuplicate(widthPt.HasValue, path, property.Name);
                    widthPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "dash":
                    RejectDuplicate(dashSeen, path, property.Name);
                    dashSeen = true;
                    dash = ReadDash(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrLineOp(
            Require(x1, path, "x1"),
            Require(y1, path, "y1"),
            Require(x2, path, "x2"),
            Require(y2, path, "y2"),
            Require(rgba, path, "rgba"),
            Require(widthPt, path, "widthPt"),
            dash);
    }

    private static IrFillPathOp ReadFillPathOp(JsonElement element, string path)
    {
        IReadOnlyList<IrPathSeg>? segments = null;
        uint? rgba = null;
        IrFillRule? fillRule = null;
        IrTile? tile = null;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "path":
                    RejectDuplicate(segments is not null, path, property.Name);
                    segments = ReadPath(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "fillRule":
                    RejectDuplicate(fillRule.HasValue, path, property.Name);
                    fillRule = IrTokens.ParseFillRule(
                        ReadString(property.Value, Member(path, property.Name)),
                        Describe(Member(path, property.Name)));
                    break;

                case "tile":
                    RejectDuplicate(tile is not null, path, property.Name);
                    tile = ReadTile(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrFillPathOp(
            Require(segments, path, "path"),
            Require(rgba, path, "rgba"),
            Require(fillRule, path, "fillRule"))
        {
            Tile = tile,
        };
    }

    private static IrStrokePathOp ReadStrokePathOp(JsonElement element, string path)
    {
        IReadOnlyList<IrPathSeg>? segments = null;
        uint? rgba = null;
        double? widthPt = null;
        IReadOnlyList<double>? dash = null;
        IrLineCap cap = IrLineCap.Butt;
        IrLineJoin join = IrLineJoin.Miter;
        bool dashSeen = false;
        bool capSeen = false;
        bool joinSeen = false;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "path":
                    RejectDuplicate(segments is not null, path, property.Name);
                    segments = ReadPath(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "widthPt":
                    RejectDuplicate(widthPt.HasValue, path, property.Name);
                    widthPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "dash":
                    RejectDuplicate(dashSeen, path, property.Name);
                    dashSeen = true;
                    dash = ReadDash(property.Value, Member(path, property.Name));
                    break;

                case "cap":
                    RejectDuplicate(capSeen, path, property.Name);
                    capSeen = true;
                    cap = IrTokens.ParseLineCap(
                        ReadString(property.Value, Member(path, property.Name)),
                        Describe(Member(path, property.Name)));
                    break;

                case "join":
                    RejectDuplicate(joinSeen, path, property.Name);
                    joinSeen = true;
                    join = IrTokens.ParseLineJoin(
                        ReadString(property.Value, Member(path, property.Name)),
                        Describe(Member(path, property.Name)));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrStrokePathOp(
            Require(segments, path, "path"),
            Require(rgba, path, "rgba"),
            Require(widthPt, path, "widthPt"),
            dash,
            cap,
            join);
    }

    private static IrTextOp ReadTextOp(JsonElement element, string path)
    {
        int? fontId = null;
        double? sizePt = null;
        uint? rgba = null;
        double? xPt = null;
        double? yBaselinePt = null;
        IrTextDirection? dir = null;
        string? unicode = null;
        IReadOnlyList<IrGlyph>? glyphs = null;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "fontId":
                    RejectDuplicate(fontId.HasValue, path, property.Name);
                    fontId = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "sizePt":
                    RejectDuplicate(sizePt.HasValue, path, property.Name);
                    sizePt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "rgba":
                    RejectDuplicate(rgba.HasValue, path, property.Name);
                    rgba = ReadRgba(property.Value, Member(path, property.Name));
                    break;

                case "xPt":
                    RejectDuplicate(xPt.HasValue, path, property.Name);
                    xPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "yBaselinePt":
                    RejectDuplicate(yBaselinePt.HasValue, path, property.Name);
                    yBaselinePt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "dir":
                    RejectDuplicate(dir.HasValue, path, property.Name);
                    dir = IrTokens.ParseTextDirection(
                        ReadString(property.Value, Member(path, property.Name)),
                        Describe(Member(path, property.Name)));
                    break;

                case "unicode":
                    RejectDuplicate(unicode is not null, path, property.Name);
                    unicode = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "glyphs":
                    RejectDuplicate(glyphs is not null, path, property.Name);
                    glyphs = ReadList(property.Value, Member(path, property.Name), static (e, p) => ReadGlyph(e, p));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrTextOp(
            Require(fontId, path, "fontId"),
            Require(sizePt, path, "sizePt"),
            Require(rgba, path, "rgba"),
            Require(xPt, path, "xPt"),
            Require(yBaselinePt, path, "yBaselinePt"),
            Require(dir, path, "dir"),
            Require(unicode, path, "unicode"),
            Require(glyphs, path, "glyphs"));
    }

    private static IrImageOp ReadImageOp(JsonElement element, string path)
    {
        int? imageId = null;
        IrRect? rect = null;
        bool opSeen = false;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "op":
                    RejectDuplicate(opSeen, path, property.Name);
                    opSeen = true;
                    break;

                case "imageId":
                    RejectDuplicate(imageId.HasValue, path, property.Name);
                    imageId = ReadInt32(property.Value, Member(path, property.Name));
                    break;

                case "rect":
                    RejectDuplicate(rect.HasValue, path, property.Name);
                    rect = ReadRect(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrImageOp(Require(imageId, path, "imageId"), Require(rect, path, "rect"));
    }

    private static IrRect ReadRect(JsonElement element, string path)
    {
        RequireObject(element, path);

        double? x = null;
        double? y = null;
        double? w = null;
        double? h = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "x":
                    RejectDuplicate(x.HasValue, path, property.Name);
                    x = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "y":
                    RejectDuplicate(y.HasValue, path, property.Name);
                    y = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "w":
                    RejectDuplicate(w.HasValue, path, property.Name);
                    w = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "h":
                    RejectDuplicate(h.HasValue, path, property.Name);
                    h = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrRect(
            Require(x, path, "x"),
            Require(y, path, "y"),
            Require(w, path, "w"),
            Require(h, path, "h"));
    }

    private static IrGlyph ReadGlyph(JsonElement element, string path)
    {
        RequireObject(element, path);

        ushort? gid = null;
        double? advPt = null;
        double? dxPt = null;
        double? dyPt = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "gid":
                    RejectDuplicate(gid.HasValue, path, property.Name);
                    gid = ReadUInt16(property.Value, Member(path, property.Name));
                    break;

                case "advPt":
                    RejectDuplicate(advPt.HasValue, path, property.Name);
                    advPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "dxPt":
                    RejectDuplicate(dxPt.HasValue, path, property.Name);
                    dxPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                case "dyPt":
                    RejectDuplicate(dyPt.HasValue, path, property.Name);
                    dyPt = ReadDouble(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        return new IrGlyph(
            Require(gid, path, "gid"),
            Require(advPt, path, "advPt"),
            Require(dxPt, path, "dxPt"),
            Require(dyPt, path, "dyPt"));
    }

    private static List<IrPathSeg> ReadPath(JsonElement element, string path) =>
        ReadList(element, path, static (e, p) => ReadPathSeg(e, p));

    private static IrPathSeg ReadPathSeg(JsonElement element, string path)
    {
        RequireObject(element, path);

        string? cmd = null;
        double[]? args = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "cmd":
                    RejectDuplicate(cmd is not null, path, property.Name);
                    cmd = ReadString(property.Value, Member(path, property.Name));
                    break;

                case "args":
                    RejectDuplicate(args is not null, path, property.Name);
                    args = ReadDoubleArray(property.Value, Member(path, property.Name));
                    break;

                default:
                    throw UnknownMember(path, property.Name);
            }
        }

        string command = Require(cmd, path, "cmd");
        if (command.Length != 1)
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"{Describe(Member(path, "cmd"))}: '{command}' is not a path command; expected one of M, L, C, Z (FS-08 §3.1)."));
        }

        return new IrPathSeg(command[0], Require(args, path, "args"));
    }

    private static double[]? ReadDash(JsonElement element, string path) =>
        element.ValueKind == JsonValueKind.Null ? null : ReadDoubleArray(element, path);

    private static double[] ReadDoubleArray(JsonElement element, string path)
    {
        RequireArray(element, path);

        List<double> values = [];
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            values.Add(ReadDouble(item, Index(path, index)));
            index++;
        }

        return [.. values];
    }

    private static byte[] ReadImageBytes(JsonElement element, string path, IrJsonReadOptions options)
    {
        string text = ReadString(element, path);

        if (text.StartsWith(IrJson.ExternalImagePrefix, StringComparison.Ordinal))
        {
            string reference = text[IrJson.ExternalImagePrefix.Length..];
            Func<string, byte[]>? resolver = options.ExternalImageResolver;
            if (resolver is null)
            {
                throw new IrFormatException(FormattableString.Invariant(
                    $"{Describe(path)}: '{text}' is the externalized image form; set IrJsonReadOptions.ExternalImageResolver to resolve it (FS-08 §6)."));
            }

            byte[]? resolved = resolver(reference);
            if (resolved is null)
            {
                throw new IrFormatException(FormattableString.Invariant(
                    $"{Describe(path)}: IrJsonReadOptions.ExternalImageResolver returned null for '{reference}'; it must return the image bytes or throw."));
            }

            return resolved;
        }

        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException ex)
        {
            throw new IrFormatException(
                FormattableString.Invariant($"{Describe(path)}: image bytes are neither base64 nor a '{IrJson.ExternalImagePrefix}' reference (FS-08 §6)."),
                ex);
        }
    }

    private static List<T> ReadList<T>(JsonElement element, string path, Func<JsonElement, string, T> readItem)
    {
        RequireArray(element, path);

        List<T> items = [];
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            items.Add(readItem(item, Index(path, index)));
            index++;
        }

        return items;
    }

    private static string ReadString(JsonElement element, string path) =>
        element.ValueKind == JsonValueKind.String
            ? ReadText(element)
            : throw WrongKind(path, element.ValueKind, "a string");

    private static string ReadText(JsonElement element)
    {
        try
        {
            return element.GetString()!;
        }
        catch (InvalidOperationException)
        {
            // Why: System.Text.Json refuses a string whose escapes name half a surrogate pair, and
            // the writer puts such a half there (FS-08 §6.1 rule 3).
            return Unescape(element.GetRawText());
        }
    }

    /// <summary>
    /// The text of a JSON string the parser has accepted: one UTF-16 code unit for each
    /// <c>\uXXXX</c>, whether or not its other half follows.
    /// </summary>
    /// <param name="raw">The string as the document spells it, its quotes included.</param>
    private static string Unescape(string raw)
    {
        const int hexDigits = 4;

        StringBuilder text = new(raw.Length);
        for (int index = 1; index < raw.Length - 1; index++)
        {
            if (raw[index] != '\\')
            {
                text.Append(raw[index]);
                continue;
            }

            index++;
            switch (raw[index])
            {
                case 'b':
                    text.Append('\b');
                    break;
                case 'f':
                    text.Append('\f');
                    break;
                case 'n':
                    text.Append('\n');
                    break;
                case 'r':
                    text.Append('\r');
                    break;
                case 't':
                    text.Append('\t');
                    break;
                case 'u':
                    text.Append((char)ushort.Parse(
                        raw.AsSpan(index + 1, hexDigits),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture));
                    index += hexDigits;
                    break;
                default:
                    // The quote, the backslash and the slash stand for themselves.
                    text.Append(raw[index]);
                    break;
            }
        }

        return text.ToString();
    }

    private static string? ReadNullableString(JsonElement element, string path) =>
        element.ValueKind == JsonValueKind.Null ? null : ReadString(element, path);

    private static bool ReadBoolean(JsonElement element, string path) => element.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw WrongKind(path, element.ValueKind, "a boolean"),
    };

    private static double ReadDouble(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw WrongKind(path, element.ValueKind, "a number");
        }

        return element.GetDouble();
    }

    private static int ReadInt32(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
        {
            throw WrongKind(path, element.ValueKind, "a 32-bit integer");
        }

        return value;
    }

    private static ushort ReadUInt16(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetUInt16(out ushort value))
        {
            throw WrongKind(path, element.ValueKind, "a glyph id in 0..65535");
        }

        return value;
    }

    private static uint ReadRgba(JsonElement element, string path)
    {
        string text = ReadString(element, path);
        if (!IrColor.TryParse(text, out uint rgba))
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"{Describe(path)}: '{text}' is not an IR color; expected '#rrggbbaa' (FS-08 §4)."));
        }

        return rgba;
    }

    private static void RequireObject(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw WrongKind(path, element.ValueKind, "an object");
        }
    }

    private static void RequireArray(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw WrongKind(path, element.ValueKind, "an array");
        }
    }

    private static T Require<T>(T? value, string path, string member)
        where T : class =>
        value ?? throw MissingMember(path, member);

    private static T Require<T>(T? value, string path, string member)
        where T : struct =>
        value ?? throw MissingMember(path, member);

    private static void RejectDuplicate(bool alreadySeen, string path, string member)
    {
        if (alreadySeen)
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"{Describe(path)}: member '{member}' appears more than once."));
        }
    }

    private static IrFormatException MissingMember(string path, string member) =>
        new(FormattableString.Invariant($"{Describe(path)}: missing required member '{member}' (FS-08 §3)."));

    private static IrFormatException UnknownMember(string path, string member) =>
        new(FormattableString.Invariant(
            $"{Describe(path)}: unknown member '{member}'. IR 1.0 is frozen at the FS-08 §3 type set."));

    private static IrFormatException WrongKind(string path, JsonValueKind actual, string expected) =>
        new(FormattableString.Invariant($"{Describe(path)}: expected {expected} but found {actual}."));

    private static string Member(string path, string name) => path.Length == 0 ? name : path + "." + name;

    private static string Index(string path, int index) => FormattableString.Invariant($"{path}[{index}]");

    private static string Describe(string path) => path.Length == 0 ? "the IR document" : path;
}
