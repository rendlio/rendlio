using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The other half of the FS-12 OPEN-2 measurement: parts that a real producer can legitimately
/// write and that compress far better than ordinary workbook XML. The ratio guard's whole
/// premise is that it never fires on legitimate input, so the floor cannot be settled by
/// measuring average workbooks — it has to be measured against the most compressible thing the
/// file format actually permits.
/// </summary>
/// <remarks>
/// <para>Every generator here is legal SpreadsheetML per ECMA-376 Part 1, and each one names
/// the clause that makes it legal where that is not obvious — notably that <c>r</c> is
/// <em>optional</em> on both <c>row</c> and <c>c</c> (§18.3.1.73, §18.3.1.4), which is what
/// lets a producer emit a perfectly periodic grid.</para>
/// <para>Each case is a container holding just the part under measurement. The ratio guard is
/// per-entry and consults nothing else in the package, so an OPC scaffold around it would add
/// bytes to the ledger without adding evidence — the same reason
/// <c>GuardedPackageTests</c> builds its ratio inputs as single-entry archives.</para>
/// </remarks>
internal static class LegitimateWorkbooks
{
    /// <summary>Uncompressed size each case is grown to: four times the shipped 1 MiB floor.</summary>
    internal const int TargetBytes = 4 * 1024 * 1024;

    private const string SheetOpen =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""";

    private const string SheetClose = "</sheetData></worksheet>";

    /// <summary>One measurement case: a label, the part name, and the container bytes.</summary>
    /// <param name="Label">Identifies the case in the ledger.</param>
    /// <param name="PartName">The part the bytes are stored under.</param>
    /// <param name="Why">One line on what makes this the worst legitimate case of its kind.</param>
    /// <param name="Container">The container bytes.</param>
    internal sealed record Case(string Label, string PartName, string Why, byte[] Container);

    /// <summary>Every case, in a fixed order so two ledgers can be diffed.</summary>
    /// <returns>The cases.</returns>
    internal static IReadOnlyList<Case> All() =>
    [
        Build(
            "worksheet-dense-numeric",
            "xl/worksheets/sheet1.xml",
            "ordinary dense numeric grid — the control case",
            DenseNumericSheet()),
        Build(
            "worksheet-dense-shared-refs",
            "xl/worksheets/sheet1.xml",
            "dense grid of shared-string references, the commonest large-sheet shape",
            DenseSharedRefSheet()),
        Build(
            "worksheet-constant-no-refs",
            "xl/worksheets/sheet1.xml",
            "one repeated value with r omitted (ECMA-376 §18.3.1.4/§18.3.1.73) — perfectly periodic",
            ConstantNoRefSheet()),
        Build(
            "worksheet-empty-styled-cells",
            "xl/worksheets/sheet1.xml",
            "a styled but valueless grid, what a formatted-but-empty template exports as",
            EmptyStyledSheet()),
        Build(
            "worksheet-pretty-printed",
            "xl/worksheets/sheet1.xml",
            "indented output — long whitespace runs on every line",
            PrettyPrintedSheet()),
        Build(
            "worksheet-head-compressible-tail-dense",
            "xl/worksheets/sheet1.xml",
            "periodic first 2 MiB then dense data: the prefix ratio the guard sees far exceeds the part's own",
            HeadCompressibleTailDenseSheet()),
        Build(
            "worksheet-merged-ranges",
            "xl/worksheets/sheet1.xml",
            "100,000 mergeCell records, the FS-12 §5 cap, and nothing else",
            MergedRangeSheet()),
        Build(
            "sharedstrings-empty-items",
            "xl/sharedStrings.xml",
            "a shared-string table of empty items — the most periodic legal table there is",
            SharedStrings("<si><t/></si>")),
        Build(
            "sharedstrings-repeated-items",
            "xl/sharedStrings.xml",
            "a shared-string table that repeats one phrase, what an un-deduplicated export writes",
            SharedStrings("<si><t>Not applicable</t></si>")),
        Build(
            "sharedstrings-max-length-strings",
            "xl/sharedStrings.xml",
            "items at the format's own 32,767-character cap, each a single repeated character",
            MaxLengthSharedStrings()),
        Build(
            "calcchain-sequential",
            "xl/calcChain.xml",
            "a calculation chain over a whole column — incrementing indices, nothing else",
            CalcChain()),
        Build(
            "styles-max-cellxfs",
            "xl/styles.xml",
            "65,490 cellXfs records, the format's own style cap, all near-identical",
            MaxStyles()),
    ];

    private static Case Build(string label, string partName, string why, string content) =>
        new(label, partName, why, ZipBuilder.Build(ZipEntrySpec.Text(partName, content)));

    private static string DenseNumericSheet() => Sheet(static (builder, row) =>
    {
        builder.Append("<row r=\"").Append(row).Append("\" spans=\"1:20\">");
        for (int column = 1; column <= 20; column++)
        {
            // Values vary the way real data does; the digits are the entropy deflate cannot
            // squeeze out, which is why an ordinary grid sits an order of magnitude under the cap.
            long scaled = ((long)row * 7919) + (column * 104_729);
            builder.Append("<c r=\"").Append(Reference(column, row)).Append("\" s=\"1\"><v>")
                .Append((scaled / 100).ToString(CultureInfo.InvariantCulture))
                .Append('.')
                .Append((scaled % 100).ToString("D2", CultureInfo.InvariantCulture))
                .Append("</v></c>");
        }

        builder.Append("</row>");
    });

    private static string DenseSharedRefSheet() => Sheet(static (builder, row) =>
    {
        builder.Append("<row r=\"").Append(row).Append("\" spans=\"1:20\">");
        for (int column = 1; column <= 20; column++)
        {
            builder.Append("<c r=\"").Append(Reference(column, row)).Append("\" t=\"s\"><v>")
                .Append(((row * 20) + column) % 1000)
                .Append("</v></c>");
        }

        builder.Append("</row>");
    });

    private static string ConstantNoRefSheet() => Sheet(static (builder, _) =>
    {
        // No r on the row and none on the cells: position is implied by document order, so the
        // producer is free to omit them and the part becomes one repeated block.
        builder.Append("<row>");
        for (int column = 1; column <= 20; column++)
        {
            builder.Append("<c t=\"s\"><v>0</v></c>");
        }

        builder.Append("</row>");
    });

    private static string EmptyStyledSheet() => Sheet(static (builder, row) =>
    {
        builder.Append("<row r=\"").Append(row).Append("\" spans=\"1:20\" s=\"3\" customFormat=\"1\">");
        for (int column = 1; column <= 20; column++)
        {
            builder.Append("<c r=\"").Append(Reference(column, row)).Append("\" s=\"3\"/>");
        }

        builder.Append("</row>");
    });

    private static string PrettyPrintedSheet() => Sheet(static (builder, row) =>
    {
        builder.Append("\n    <row r=\"").Append(row).Append("\" spans=\"1:8\">");
        for (int column = 1; column <= 8; column++)
        {
            builder.Append("\n      <c r=\"").Append(Reference(column, row)).Append("\" s=\"1\">")
                .Append("\n        <v>").Append((row * 8) + column).Append("</v>")
                .Append("\n      </c>");
        }

        builder.Append("\n    </row>");
    });

    private static string HeadCompressibleTailDenseSheet()
    {
        var builder = new StringBuilder(TargetBytes + (TargetBytes / 2));
        builder.Append(SheetOpen);

        // Half the target as one periodic block, then the rest as ordinary data. At the 1 MiB
        // floor the guard's first sample lands inside the head, where the running ratio is the
        // head's, not the part's — which is the whole reason the floor is a tuning knob.
        int row = 1;
        int headEnd = builder.Length + (TargetBytes / 2);
        while (builder.Length < headEnd)
        {
            builder.Append("<row><c t=\"s\"><v>0</v></c></row>");
            row++;
        }

        while (builder.Length < TargetBytes + (TargetBytes / 2))
        {
            builder.Append("<row r=\"").Append(row).Append("\" spans=\"1:20\">");
            for (int column = 1; column <= 20; column++)
            {
                long scaled = ((long)row * 7919) + (column * 104_729);
                builder.Append("<c r=\"").Append(Reference(column, row)).Append("\" s=\"1\"><v>")
                    .Append((scaled / 100).ToString(CultureInfo.InvariantCulture))
                    .Append('.')
                    .Append((scaled % 100).ToString("D2", CultureInfo.InvariantCulture))
                    .Append("</v></c>");
            }

            builder.Append("</row>");
            row++;
        }

        builder.Append(SheetClose);
        return builder.ToString();
    }

    private static string MergedRangeSheet()
    {
        var builder = new StringBuilder(4 * 1024 * 1024);
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/><mergeCells count="100000">""");
        for (int row = 1; row <= 100_000; row++)
        {
            builder.Append("<mergeCell ref=\"A").Append(row).Append(":D").Append(row).Append("\"/>");
        }

        builder.Append("</mergeCells></worksheet>");
        return builder.ToString();
    }

    private static string SharedStrings(string item)
    {
        var builder = new StringBuilder(TargetBytes + 256);
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        while (builder.Length < TargetBytes)
        {
            builder.Append(item);
        }

        builder.Append("</sst>");
        return builder.ToString();
    }

    private static string MaxLengthSharedStrings()
    {
        // FS-12 §5 caps a single string at 32,767 characters, the file format's own limit, so
        // this is the longest legal item — and one repeated character is the most compressible
        // content it can hold.
        var builder = new StringBuilder(TargetBytes + 65_536);
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        while (builder.Length < TargetBytes)
        {
            builder.Append("<si><t>").Append('x', 32_767).Append("</t></si>");
        }

        builder.Append("</sst>");
        return builder.ToString();
    }

    private static string CalcChain()
    {
        var builder = new StringBuilder(TargetBytes + 256);
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><calcChain xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        int row = 1;
        while (builder.Length < TargetBytes)
        {
            builder.Append("<c r=\"A").Append(row).Append("\" i=\"1\"/>");
            row++;
        }

        builder.Append("</calcChain>");
        return builder.ToString();
    }

    private static string MaxStyles()
    {
        var builder = new StringBuilder(6 * 1024 * 1024);
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cellXfs count="65490">""");
        for (int index = 0; index < 65_490; index++)
        {
            builder.Append("<xf numFmtId=\"").Append(index % 164)
                .Append("\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>");
        }

        builder.Append("</cellXfs></styleSheet>");
        return builder.ToString();
    }

    private static string Sheet(Action<StringBuilder, int> appendRow)
    {
        var builder = new StringBuilder(TargetBytes + 4096);
        builder.Append(SheetOpen);
        int row = 1;
        while (builder.Length < TargetBytes)
        {
            appendRow(builder, row);
            row++;
        }

        builder.Append(SheetClose);
        return builder.ToString();
    }

    /// <summary>An A1-style reference, the way a producer writes one.</summary>
    private static string Reference(int column, int row)
    {
        Span<char> letters = stackalloc char[3];
        int index = letters.Length;
        int remaining = column;
        while (remaining > 0)
        {
            int digit = (remaining - 1) % 26;
            letters[--index] = (char)('A' + digit);
            remaining = (remaining - 1) / 26;
        }

        return string.Concat(letters[index..], row.ToString(CultureInfo.InvariantCulture));
    }
}
