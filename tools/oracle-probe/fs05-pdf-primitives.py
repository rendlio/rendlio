"""Dump the vector primitives and text spans of a PDF page, in points, as JSON.

The read-out half of `fs05-open-1-13.ps1`. Excel's fixed-format writer emits a chart as ordinary
vector content, so every number the FS-05 probe record quotes is read from the content stream
rather than from a raster: a bar is a filled rectangle, a gridline a stroked two-point path, a
pie slice a fan of cubic Beziers, a marker a small closed figure.

Coordinates are MuPDF page coordinates, which are already FS-00 section 6's: points, origin at the
top-left of the page, y increasing downward. Nothing here scales, rounds or re-orders; the
PowerShell driver does the arithmetic so that the arithmetic is in one place.

    C:\\Python313\\python.exe fs05-pdf-primitives.py <in.pdf> <out.json> [<raster-prefix>]

With a raster prefix, each page is also written as `<prefix>.pageN.png` at 160 dpi. That is not a
convenience: Excel's fixed-format writer emits ROTATED chart text as glyph OUTLINES rather than as
text, so an axis whose labels are angled carries no text spans at all and the only way to read the
label strings is to look at the page. The record says, per row, which of the two it used.

Requires PyMuPDF (`import fitz`). Not a member of `rendlio.sln`: like the driver beside it, it is
dev-time probe tooling and no gate depends on it.
"""

import json
import sys

import fitz


def to_hex(colour):
    """A MuPDF (r, g, b) triple of floats as the #AARRGGBB the driver matches on."""
    if colour is None:
        return ""
    try:
        red, green, blue = colour
    except (TypeError, ValueError):
        return ""
    channels = [max(0, min(255, int(round(component * 255.0)))) for component in (red, green, blue)]
    return "#FF%02X%02X%02X" % tuple(channels)


def span_colour(value):
    """A span colour is an sRGB integer rather than a triple."""
    if value is None:
        return ""
    return "#FF%06X" % (int(value) & 0xFFFFFF)


def point(p):
    return [round(float(p.x), 4), round(float(p.y), 4)]


def convert_item(item):
    """One path item as [command, point, ...]. Commands are MuPDF's own: l, c, re, qu."""
    kind = item[0]
    if kind == "l":
        return ["l", point(item[1]), point(item[2])]
    if kind == "c":
        return ["c", point(item[1]), point(item[2]), point(item[3]), point(item[4])]
    if kind == "re":
        rect = item[1]
        return ["re", [round(rect.x0, 4), round(rect.y0, 4), round(rect.x1, 4), round(rect.y1, 4)]]
    if kind == "qu":
        quad = item[1]
        return ["qu", point(quad.ul), point(quad.ur), point(quad.lr), point(quad.ll)]
    return [str(kind)]


def convert_page(page):
    drawings = []
    for drawing in page.get_drawings():
        rect = drawing["rect"]
        drawings.append(
            {
                "type": drawing.get("type", ""),
                "fill": to_hex(drawing.get("fill")),
                "stroke": to_hex(drawing.get("color")),
                "width": round(float(drawing.get("width") or 0.0), 4),
                "closePath": bool(drawing.get("closePath")),
                "evenOdd": bool(drawing.get("even_odd")),
                "fillOpacity": drawing.get("fill_opacity"),
                "strokeOpacity": drawing.get("stroke_opacity"),
                "rect": [round(rect.x0, 4), round(rect.y0, 4), round(rect.x1, 4), round(rect.y1, 4)],
                "items": [convert_item(item) for item in drawing["items"]],
            }
        )

    spans = []
    text = page.get_text("dict")
    for block in text.get("blocks", []):
        for line in block.get("lines", []):
            for span in line.get("spans", []):
                bbox = span["bbox"]
                origin = span.get("origin", (bbox[0], bbox[3]))
                spans.append(
                    {
                        "text": span.get("text", ""),
                        "font": span.get("font", ""),
                        "size": round(float(span.get("size", 0.0)), 4),
                        "colour": span_colour(span.get("color")),
                        "originX": round(float(origin[0]), 4),
                        "originY": round(float(origin[1]), 4),
                        "left": round(float(bbox[0]), 4),
                        "top": round(float(bbox[1]), 4),
                        "right": round(float(bbox[2]), 4),
                        "bottom": round(float(bbox[3]), 4),
                        "dir": list(line.get("dir", (1.0, 0.0))),
                    }
                )

    images = [
        {
            "rect": [round(r.x0, 4), round(r.y0, 4), round(r.x1, 4), round(r.y1, 4)],
            "name": info[7] if len(info) > 7 else "",
        }
        for info in page.get_images(full=True)
        for r in [page.get_image_bbox(info)]
    ]

    return {
        "number": page.number + 1,
        "width": round(page.rect.width, 4),
        "height": round(page.rect.height, 4),
        "drawings": drawings,
        "spans": spans,
        "images": images,
    }


def main(argv):
    if len(argv) not in (3, 4):
        sys.stderr.write("usage: fs05-pdf-primitives.py <in.pdf> <out.json> [<raster-prefix>]\n")
        return 2
    with fitz.open(argv[1]) as document:
        payload = {
            "file": argv[1],
            "pageCount": document.page_count,
            "pages": [convert_page(page) for page in document],
        }
        if len(argv) == 4:
            for page in document:
                page.get_pixmap(dpi=160).save("%s.page%d.png" % (argv[3], page.number + 1))
    with open(argv[2], "w", encoding="utf-8", newline="\n") as handle:
        json.dump(payload, handle, indent=1)
        handle.write("\n")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
