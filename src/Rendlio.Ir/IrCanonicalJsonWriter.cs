using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// Writes a <see cref="DocumentIr"/> in the canonical form of FS-08 §6. Keys appear in the order
/// the FS-08 §3 records and the §3.1 op table declare them; arrays keep emission order; the
/// optional op fields (<c>dash</c>, <c>cap</c>, <c>join</c>) are written only when they differ
/// from their documented default and a page's <c>links</c> only when it has some, so one document has
/// exactly one canonical form.
/// </summary>
internal static class IrCanonicalJsonWriter
{
    internal static string Write(DocumentIr document)
    {
        var json = new CanonicalJsonBuilder();

        json.StartObject();
        json.Name("irVersion");
        json.String(document.IrVersion);
        json.Name("meta");
        WriteMeta(json, document.Meta);
        json.Name("fonts");
        WriteArray(json, document.Fonts, WriteFont);
        json.Name("images");
        WriteArray(json, document.Images, WriteImage);
        json.Name("pages");
        WriteArray(json, document.Pages, WritePage);
        json.EndObject();

        return json.ToDocumentString();
    }

    private static void WriteMeta(CanonicalJsonBuilder json, IrMeta meta)
    {
        json.StartObject();
        json.Name("engineVersion");
        json.String(meta.EngineVersion);
        json.Name("sourceSha256");
        json.String(meta.SourceSha256);
        json.Name("deterministic");
        json.Bool(meta.Deterministic);
        json.Name("title");
        if (meta.Title is null)
        {
            json.Null();
        }
        else
        {
            json.String(meta.Title);
        }

        json.EndObject();
    }

    private static void WriteFont(CanonicalJsonBuilder json, IrFont font)
    {
        json.StartObject();
        json.Name("id");
        json.Integer(font.Id);
        json.Name("family");
        json.String(font.Family);
        json.Name("weight");
        json.Integer(font.Weight);
        json.Name("italic");
        json.Bool(font.Italic);
        json.Name("sourceSha256");
        json.String(font.SourceSha256);
        json.EndObject();
    }

    private static void WriteImage(CanonicalJsonBuilder json, IrImage image)
    {
        json.StartObject();
        json.Name("id");
        json.Integer(image.Id);
        json.Name("codec");
        json.String(image.Codec);
        json.Name("sha256");
        json.String(image.Sha256);
        json.Name("bytes");
        json.String(Convert.ToBase64String(image.Bytes));
        json.EndObject();
    }

    private static void WritePage(CanonicalJsonBuilder json, IrPage page)
    {
        json.StartObject();
        json.Name("widthPt");
        json.Pt(page.WidthPt);
        json.Name("heightPt");
        json.Pt(page.HeightPt);
        json.Name("ops");
        WriteArray(json, page.Ops, WriteOp);
        if (page.Links is { Count: > 0 } links)
        {
            json.Name("links");
            WriteArray(json, links, WriteLink);
        }

        json.EndObject();
    }

    private static void WriteLink(CanonicalJsonBuilder json, IrLink link)
    {
        json.StartObject();
        json.Name("rect");
        WriteRect(json, link.Rect);
        if (link.Uri is not null)
        {
            json.Name("uri");
            json.String(link.Uri);
        }

        if (link.Target is { } target)
        {
            json.Name("target");
            json.StartObject();
            json.Name("page");
            json.Integer(target.Page);
            json.Name("xPt");
            json.Pt(target.XPt);
            json.Name("yPt");
            json.Pt(target.YPt);
            json.EndObject();
        }

        json.EndObject();
    }

    private static void WriteOp(CanonicalJsonBuilder json, IrOp op)
    {
        json.StartObject();
        json.Name("op");
        json.String(op.Op);

        switch (op)
        {
            case IrSaveOp:
            case IrRestoreOp:
                break;

            case IrClipRectOp clipRect:
                json.Name("rect");
                WriteRect(json, clipRect.Rect);
                break;

            case IrFillRectOp fillRect:
                json.Name("rect");
                WriteRect(json, fillRect.Rect);
                WriteRgba(json, fillRect.Rgba);
                WriteTile(json, fillRect.Tile);
                break;

            case IrLineOp line:
                json.Name("x1");
                json.Pt(line.X1);
                json.Name("y1");
                json.Pt(line.Y1);
                json.Name("x2");
                json.Pt(line.X2);
                json.Name("y2");
                json.Pt(line.Y2);
                WriteRgba(json, line.Rgba);
                json.Name("widthPt");
                json.Pt(line.WidthPt);
                WriteDash(json, line.Dash);
                break;

            case IrFillPathOp fillPath:
                json.Name("path");
                WritePath(json, fillPath.Path);
                WriteRgba(json, fillPath.Rgba);
                json.Name("fillRule");
                json.String(IrTokens.ToToken(fillPath.FillRule));
                WriteTile(json, fillPath.Tile);
                break;

            case IrStrokePathOp strokePath:
                json.Name("path");
                WritePath(json, strokePath.Path);
                WriteRgba(json, strokePath.Rgba);
                json.Name("widthPt");
                json.Pt(strokePath.WidthPt);
                WriteDash(json, strokePath.Dash);
                if (strokePath.Cap != IrLineCap.Butt)
                {
                    json.Name("cap");
                    json.String(IrTokens.ToToken(strokePath.Cap));
                }

                if (strokePath.Join != IrLineJoin.Miter)
                {
                    json.Name("join");
                    json.String(IrTokens.ToToken(strokePath.Join));
                }

                break;

            case IrTextOp text:
                json.Name("fontId");
                json.Integer(text.FontId);
                json.Name("sizePt");
                json.Pt(text.SizePt);
                WriteRgba(json, text.Rgba);
                json.Name("xPt");
                json.Pt(text.XPt);
                json.Name("yBaselinePt");
                json.Pt(text.YBaselinePt);
                json.Name("dir");
                json.String(IrTokens.ToToken(text.Dir));
                json.Name("unicode");
                json.String(text.Unicode);
                json.Name("glyphs");
                WriteArray(json, text.Glyphs, WriteGlyph);
                break;

            case IrImageOp image:
                json.Name("imageId");
                json.Integer(image.ImageId);
                json.Name("rect");
                WriteRect(json, image.Rect);
                break;

            default:
                throw new IrFormatException(FormattableString.Invariant(
                    $"Unknown IR op type '{op.GetType().Name}'. IR 1.0 is frozen at the nine ops of FS-08 §3.1."));
        }

        json.EndObject();
    }

    private static void WriteRect(CanonicalJsonBuilder json, IrRect rect)
    {
        json.StartObject();
        json.Name("x");
        json.Pt(rect.X);
        json.Name("y");
        json.Pt(rect.Y);
        json.Name("w");
        json.Pt(rect.W);
        json.Name("h");
        json.Pt(rect.H);
        json.EndObject();
    }

    private static void WriteGlyph(CanonicalJsonBuilder json, IrGlyph glyph)
    {
        json.StartObject();
        json.Name("gid");
        json.Integer(glyph.Gid);
        json.Name("advPt");
        json.Pt(glyph.AdvPt);
        json.Name("dxPt");
        json.Pt(glyph.DxPt);
        json.Name("dyPt");
        json.Pt(glyph.DyPt);
        json.EndObject();
    }

    private static void WritePath(CanonicalJsonBuilder json, IReadOnlyList<IrPathSeg> path)
    {
        json.StartArray();
        foreach (IrPathSeg seg in path)
        {
            json.StartObject();
            json.Name("cmd");
            json.String(seg.Cmd.ToString());
            json.Name("args");
            json.StartArray();
            foreach (double arg in seg.Args)
            {
                json.Pt(arg);
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();
    }

    private static void WriteRgba(CanonicalJsonBuilder json, uint rgba)
    {
        json.Name("rgba");
        json.String(IrColor.ToHex(rgba));
    }

    private static void WriteTile(CanonicalJsonBuilder json, IrTile? tile)
    {
        if (tile is null)
        {
            return;
        }

        json.Name("tile");
        json.StartObject();
        json.Name("dots");
        json.String(tile.Dots.ToString("x16", CultureInfo.InvariantCulture));
        WriteRgba(json, tile.Rgba);
        json.Name("sizePt");
        json.Pt(tile.SizePt);
        json.Name("x");
        json.Pt(tile.X);
        json.Name("y");
        json.Pt(tile.Y);
        json.EndObject();
    }

    private static void WriteDash(CanonicalJsonBuilder json, IReadOnlyList<double>? dash)
    {
        if (dash is null)
        {
            return;
        }

        json.Name("dash");
        json.StartArray();
        foreach (double length in dash)
        {
            json.Pt(length);
        }

        json.EndArray();
    }

    private static void WriteArray<T>(CanonicalJsonBuilder json, IReadOnlyList<T> items, Action<CanonicalJsonBuilder, T> writeItem)
    {
        json.StartArray();
        foreach (T item in items)
        {
            writeItem(json, item);
        }

        json.EndArray();
    }
}
