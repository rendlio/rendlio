using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// The table styles that come with Excel, which a workbook only names: <c>spec/table-styles/built-in.json</c>, read
/// out of Excel (FS-01 §6.9), as an embedded resource of this assembly.
/// </summary>
/// <remarks>
/// They state colours of the theme and no others, so what one looks like is the workbook's own matter. The file is
/// read once, for the first workbook that has a table.
/// </remarks>
internal static class BuiltInTableStyles
{
    /// <summary>The resource's name, pinned by the <c>LogicalName</c> in this project's csproj.</summary>
    internal const string ResourceName = "Rendlio.Ooxml.built-in-table-styles.json";

    /// <summary>The two lists of the file. A table may ask for a pivot table's style, and gets it (measured).</summary>
    private static readonly string[] Lists = ["tables", "pivotTables"];

    private static readonly Lazy<ImmutableArray<Style>> All = new(Load);

    /// <summary>
    /// The colours these styles have in a workbook without a theme: Excel 16.0.20625 takes the ones of its own newest
    /// theme, "Office" of 2023 (measured, the book <c>no-theme</c> of <c>tools/oracle-probe/fs01-table-paint.py</c>).
    /// </summary>
    private static readonly ResolvedTheme ThemeOfNone = new(
        [
            Rgba.Black,
            Rgba.White,
            Rgba.FromRgb(0x0E, 0x28, 0x41),
            Rgba.FromRgb(0xE8, 0xE8, 0xE8),
            Rgba.FromRgb(0x15, 0x60, 0x82),
            Rgba.FromRgb(0xE9, 0x71, 0x32),
            Rgba.FromRgb(0x19, 0x6B, 0x24),
            Rgba.FromRgb(0x0F, 0x9E, 0xD5),
            Rgba.FromRgb(0xA0, 0x2B, 0x93),
            Rgba.FromRgb(0x4E, 0xA7, 0x2E),
            Rgba.FromRgb(0x46, 0x78, 0x86),
            Rgba.FromRgb(0x96, 0x60, 0x7D),
        ],
        majorLatinTypeface: null,
        minorLatinTypeface: null);

    /// <summary>The styles a workbook declares, and Excel's own: where two have one name, Excel's is the one.</summary>
    /// <param name="own">The styles the workbook declares.</param>
    /// <param name="theme">Its theme, or <see langword="null"/> when it has none.</param>
    /// <param name="palette">Its palette.</param>
    /// <returns>Both, by name.</returns>
    internal static ImmutableDictionary<string, TableStyle> Beside(
        ImmutableDictionary<string, TableStyle> own,
        ResolvedTheme? theme,
        IndexedPalette palette)
    {
        var styles = own.ToBuilder();
        foreach (Style style in All.Value)
        {
            styles[style.Name] = new TableStyle(
                style.Name,
                [.. style.Parts.Select(part => new TableStyleElement(part.Key, part.Value.Format(Resolved)))]);
        }

        return styles.ToImmutable();

        Rgba Resolved(ColorAttributes color) =>
            ColorResolver.Resolve(color, ColorContext.TextOrBorder, theme ?? ThemeOfNone, palette).Color;
    }

    private static ImmutableArray<Style> Load()
    {
        using Stream stream = typeof(BuiltInTableStyles).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource '{ResourceName}' is missing.");
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. Lists
                .SelectMany(list => document.RootElement.GetProperty(list).EnumerateObject())
                .Select(static style => new Style(style.Name, Parts(style.Value))),
        ];
    }

    private static ImmutableSortedDictionary<TableStylePart, Look> Parts(JsonElement style) => style
        .EnumerateObject()
        .Where(static one => TableStyleParts.Named(one.Name) is not null)
        .ToImmutableSortedDictionary(
            static one => TableStyleParts.Named(one.Name)!.Value,
            static one => new Look(
                one.Value.TryGetProperty("bold", out JsonElement bold) ? bold.GetBoolean() : null,
                one.Value.TryGetProperty("text", out JsonElement text) ? Color(text) : null,
                one.Value.TryGetProperty("fill", out JsonElement fill) ? Color(fill) : null,
                one.Value.TryGetProperty("lines", out JsonElement lines)
                    ? lines.EnumerateObject().ToImmutableDictionary(static line => line.Name, static line => Line(line.Value))
                    : null));

    private static (BorderStyle Style, ColorAttributes? Color) Line(JsonElement line) => (
        Enum.Parse<BorderStyle>(line.GetProperty("style").GetString()!, ignoreCase: true),
        line.TryGetProperty("theme", out _) ? Color(line) : null);

    private static ColorAttributes Color(JsonElement color) => ColorAttributes.None with
    {
        Theme = color.GetProperty("theme").GetInt32().ToString(CultureInfo.InvariantCulture),
        Tint = color.TryGetProperty("tint", out JsonElement tint) ? tint.GetRawText() : null,
    };

    private sealed record Style(string Name, ImmutableSortedDictionary<TableStylePart, Look> Parts);

    /// <summary>What the file says of one part, in the file's own words.</summary>
    private sealed record Look(
        bool? Bold,
        ColorAttributes? Text,
        ColorAttributes? Fill,
        ImmutableDictionary<string, (BorderStyle Style, ColorAttributes? Color)>? Lines)
    {
        /// <summary>The same as a <c>dxf</c> would say it, once the colours are resolved.</summary>
        internal DxfRecord Format(Func<ColorAttributes, Rgba> resolved)
        {
            return DxfRecord.None with
            {
                Font = Bold is null && Text is null
                    ? null
                    : DxfFont.None with { Bold = Bold, Color = Text is { } text ? resolved(text) : null },
                Fill = Fill is { } fill
                    ? DxfFill.None with { Pattern = PatternType.Solid, Background = resolved(fill) }
                    : null,
                Border = Lines is null
                    ? null
                    : DxfBorder.None with
                    {
                        Left = Edge("left"),
                        Right = Edge("right"),
                        Top = Edge("top"),
                        Bottom = Edge("bottom"),
                        Vertical = Edge("vertical"),
                        Horizontal = Edge("horizontal"),
                    },
            };

            BorderEdge? Edge(string side) => Lines.TryGetValue(side, out (BorderStyle Style, ColorAttributes? Color) line)
                ? new BorderEdge(line.Style, line.Color is { } color ? resolved(color) : null)
                : null;
        }
    }
}
