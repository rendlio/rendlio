using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ooxml;

namespace Rendlio.Tools.Fs12Probe;

/// <summary>
/// The OPEN-7 measurement (FS-12 §3.1): how often ordinary container corruption ends up in the
/// "declared Deflate, is not Deflate" bucket, and what the shipped walk reports when it does.
/// </summary>
/// <remarks>
/// <para>Every variant is a pure function of a pristine container, a corruption model and an
/// offset — there is no randomness, so two runs of this verb produce identical tables and the
/// numbers can be re-derived from the report alone.</para>
/// <para>Two sweeps, because they answer different halves of the question. The whole-file sweep
/// over a committed workbook gives the unconditional distribution: what a single flipped bit
/// anywhere in a real <c>.xlsx</c> does. The entry-data sweep over a synthetic workbook with
/// realistic part sizes gives the conditional distribution: given that the damage landed inside
/// a deflate stream, how does the walk classify it.</para>
/// </remarks>
internal static class ZipCorruptionProbe
{
    /// <summary>The committed workbook used for the whole-file sweep.</summary>
    private const string FixtureRelativePath = "spec/fixtures/PARSE/report-locations-truncate/input.xlsx";

    /// <summary>Rows in the synthetic sheet — enough compressed data for a meaningful sweep.</summary>
    private const int SyntheticRows = 4_000;

    /// <summary>Upper bound on variants per (corpus, model) pair; the stride is derived from it.</summary>
    private const int MaxVariantsPerModel = 6_000;

    /// <summary>Length of the burst model's damaged run — one disk sector.</summary>
    private const int BurstBytes = 512;

    /// <summary>
    /// The marker the walk's OPEN-7 fallback puts in W8008's first template argument. A
    /// consumer has to string-match it because the warning code itself does not carry the
    /// distinction — which is the substance of the open decision.
    /// </summary>
    private const string UndecodableMarker = "undecodable Deflate";

    internal static int Run()
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot is null)
        {
            Console.Error.WriteLine("could not locate the repo root (no rendlio.sln above the current directory)");
            return 2;
        }

        string fixturePath = Path.Combine(repoRoot, FixtureRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fixturePath))
        {
            Console.Error.WriteLine($"fixture not found: {fixturePath}");
            return 2;
        }

        byte[] real = File.ReadAllBytes(fixturePath);
        byte[] synthetic = BuildSyntheticWorkbook();

        Console.WriteLine("## Corpora");
        Console.WriteLine();
        Console.WriteLine("| corpus | source | bytes | parts | deflated entry-data bytes |");
        Console.WriteLine("|---|---|---:|---:|---:|");
        WriteCorpusRow("real", FixtureRelativePath, real);
        WriteCorpusRow("synthetic", $"built in-process, {Format(SyntheticRows)}-row sheet", synthetic);
        Console.WriteLine();

        Console.WriteLine("## Sweep A — whole file, committed workbook");
        Console.WriteLine();
        Console.WriteLine(
            "Every offset in the file is a candidate, so ZIP structure (end-of-central-directory, "
                + "the central directory, local headers, part names) is in scope alongside entry data. "
                + "This is the unconditional distribution.");
        Console.WriteLine();
        SweepAndReport(real, EntireFile(real));

        Console.WriteLine("## Sweep B — deflated entry data only, synthetic workbook");
        Console.WriteLine();
        Console.WriteLine(
            "Only the compressed payload of each Deflate entry is a candidate, so every variant is "
                + "a container that passes steps 1-4 and 6 of FS-12 §3.1 and fails, or does not fail, "
                + "at step 5. This is the conditional distribution the open decision asks for.");
        Console.WriteLine();
        SweepAndReport(synthetic, DeflateDataRanges(synthetic));

        return 0;
    }

    private static void WriteCorpusRow(string name, string source, byte[] bytes)
    {
        List<Range> ranges = DeflateDataRanges(bytes);
        long dataBytes = ranges.Sum(range => (long)(range.End.Value - range.Start.Value));
        Console.WriteLine(
            $"| {name} | {source} | {Format(bytes.Length)} | {Format(ranges.Count)} | {Format(dataBytes)} |");
    }

    /// <summary>
    /// Runs all three corruption models over the candidate offsets and prints the outcome
    /// histogram. Buckets are printed in descending count so the dominant outcome is the first
    /// row of each column.
    /// </summary>
    private static void SweepAndReport(byte[] pristine, List<Range> candidates)
    {
        Dictionary<string, byte[]> expected = InflateAll(pristine);
        long offsets = candidates.Sum(range => (long)(range.End.Value - range.Start.Value));

        var models = new (string Name, Func<byte[], int, bool> Apply)[]
        {
            ("bit-flip (XOR 0x01)", static (bytes, offset) => Xor(bytes, offset, 0x01)),
            ("byte-invert (XOR 0xFF)", static (bytes, offset) => Xor(bytes, offset, 0xFF)),
            ($"zero-burst ({BurstBytes} B)", static (bytes, offset) => Zero(bytes, offset, BurstBytes)),
        };

        var counts = new Dictionary<string, long[]>(StringComparer.Ordinal);
        long[] totals = new long[models.Length];
        int[] strides = new int[models.Length];

        for (int model = 0; model < models.Length; model++)
        {
            int stride = Stride(offsets, models[model].Name);
            strides[model] = stride;

            foreach (Range range in candidates)
            {
                for (int offset = range.Start.Value; offset < range.End.Value; offset += stride)
                {
                    byte[] variant = (byte[])pristine.Clone();
                    if (!models[model].Apply(variant, offset))
                    {
                        continue;
                    }

                    string bucket = Classify(variant, expected);
                    if (!counts.TryGetValue(bucket, out long[]? row))
                    {
                        row = new long[models.Length];
                        counts[bucket] = row;
                    }

                    row[model]++;
                    totals[model]++;
                }
            }
        }

        Console.Write("| outcome");
        for (int model = 0; model < models.Length; model++)
        {
            Console.Write($" | {models[model].Name} (stride {Format(strides[model])})");
        }

        Console.WriteLine(" |");
        Console.WriteLine("|---" + string.Concat(Enumerable.Repeat("|---:", models.Length)) + "|");

        foreach ((string bucket, long[] row) in counts.OrderByDescending(pair => pair.Value.Sum())
            .ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            Console.Write($"| {bucket}");
            for (int model = 0; model < models.Length; model++)
            {
                Console.Write($" | {Share(row[model], totals[model])}");
            }

            Console.WriteLine(" |");
        }

        Console.Write("| **variants**");
        foreach (long total in totals)
        {
            Console.Write($" | **{Format(total)}**");
        }

        Console.WriteLine(" |");
        Console.WriteLine();
    }

    /// <summary>
    /// Runs one corrupted container through the shipped walk and names the outcome. A framework
    /// exception type reaching this method is an FS-12 §1.4 breach, so it gets its own bucket
    /// rather than being folded into the guard's own codes.
    /// </summary>
    private static string Classify(byte[] variant, Dictionary<string, byte[]> expected)
    {
        try
        {
            using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
            using var stream = new MemoryStream(variant, writable: false);
            using var package = GuardedPackage.Open(stream, governor);

            bool differs = package.Parts.Count != expected.Count;
            foreach (OpcPart part in package.Parts)
            {
                using MemoryStream content = package.OpenPart(part);
                if (!expected.TryGetValue(part.Name, out byte[]? pristine)
                    || !content.ToArray().AsSpan().SequenceEqual(pristine))
                {
                    differs = true;
                }
            }

            return differs
                ? "inflated, declared length, content differs (a conversion names it: W8015)"
                : "inflated, content identical";
        }
        catch (ContainerGuardException guard)
        {
            string code = guard.Fault.Code;
            if (code.Equals(SecurityWarnings.UndecodableEntryData, StringComparison.Ordinal))
            {
                return "W8014 (damaged: undecodable deflate)";
            }

            if (code.Equals(SecurityWarnings.UnsupportedZipFeature, StringComparison.Ordinal))
            {
                // Before OPEN-7 was settled, W8008 carried both causes and the only way to
                // separate them was to read its prose. Kept so this sweep still splits the
                // buckets when it is pointed at a build from before the W8014 row existed —
                // which is how the two rates in the decision record were measured.
                bool undecodable = guard.Fault.MessageArgs.Count > 0
                    && guard.Fault.MessageArgs[0] is string detail
                    && detail.Contains(UndecodableMarker, StringComparison.Ordinal);

                return undecodable
                    ? "W8008 (damaged, pre-W8014 overload)"
                    : "W8008 (unsupported ZIP feature)";
            }

            return code;
        }
        catch (Exception unexpected)
        {
            return "escaped: " + unexpected.GetType().Name;
        }
    }

    /// <summary>The pristine inflated bytes of every part, for the silent-corruption comparison.</summary>
    private static Dictionary<string, byte[]> InflateAll(byte[] container)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        foreach (OpcPart part in package.Parts)
        {
            using MemoryStream content = package.OpenPart(part);
            parts[part.Name] = content.ToArray();
        }

        return parts;
    }

    private static bool Xor(byte[] bytes, int offset, byte mask)
    {
        bytes[offset] ^= mask;
        return true;
    }

    private static bool Zero(byte[] bytes, int offset, int length)
    {
        int end = Math.Min(offset + length, bytes.Length);
        Array.Clear(bytes, offset, end - offset);
        return end > offset;
    }

    /// <summary>
    /// One candidate every <c>stride</c> bytes, chosen so a model never exceeds
    /// <see cref="MaxVariantsPerModel"/>. Derived from the corpus size alone, so it is stable
    /// across runs and is printed beside every column.
    /// </summary>
    private static int Stride(long candidateBytes, string model)
    {
        // The burst model damages 512 bytes at a time; stepping it by one byte would measure the
        // same damage 512 times over.
        long step = model.StartsWith("zero-burst", StringComparison.Ordinal) ? BurstBytes : 1L;
        long needed = (candidateBytes + step - 1) / step;
        long extra = (needed + MaxVariantsPerModel - 1) / MaxVariantsPerModel;
        return (int)(step * Math.Max(1, extra));
    }

    private static List<Range> EntireFile(byte[] bytes) => [new Range(0, bytes.Length)];

    /// <summary>
    /// The compressed-payload range of every Deflate entry, found by walking the local headers
    /// from the start of the file. Only ever applied to containers this tool wrote or to a
    /// committed fixture, so the simple contiguous walk is sound; anything unexpected throws
    /// rather than guessing an offset.
    /// </summary>
    private static List<Range> DeflateDataRanges(byte[] bytes)
    {
        var ranges = new List<Range>();
        int cursor = 0;

        while (cursor + 30 <= bytes.Length && ReadUInt32(bytes, cursor) == 0x04034B50)
        {
            ushort flags = ReadUInt16(bytes, cursor + 6);
            ushort method = ReadUInt16(bytes, cursor + 8);
            uint compressed = ReadUInt32(bytes, cursor + 18);
            ushort nameLength = ReadUInt16(bytes, cursor + 26);
            ushort extraLength = ReadUInt16(bytes, cursor + 28);

            if ((flags & 0x0008) != 0)
            {
                throw new InvalidOperationException(
                    "The container uses data descriptors, so entry sizes are not in the local header; "
                        + "this probe only sweeps containers whose local headers carry their sizes.");
            }

            int data = cursor + 30 + nameLength + extraLength;
            if (data + compressed > bytes.Length)
            {
                throw new InvalidOperationException($"Entry data at {data} runs past the end of the container.");
            }

            if (method == 8 && compressed > 0)
            {
                ranges.Add(new Range(data, data + (int)compressed));
            }

            cursor = data + (int)compressed;
        }

        if (ranges.Count == 0)
        {
            throw new InvalidOperationException("The container holds no Deflate entry with a payload to corrupt.");
        }

        return ranges;
    }

    /// <summary>
    /// A minimal but genuine workbook, big enough that its sheet part carries several tens of
    /// kilobytes of deflate output. Written with <see cref="ZipArchive"/> — a dev-time tool may
    /// use the framework's writer; FS-12 §3.1's "one parser" rule governs the read path.
    /// </summary>
    private static byte[] BuildSyntheticWorkbook()
    {
        var sheet = new StringBuilder();
        sheet.Append(
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>
            """);
        for (int row = 1; row <= SyntheticRows; row++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            sheet.Append(CultureInfo.InvariantCulture, $"<c r=\"A{row}\"><v>{row}</v></c>");
            sheet.Append(CultureInfo.InvariantCulture, $"<c r=\"B{row}\"><v>{row * 1.5:0.000}</v></c>");
            sheet.Append(
                CultureInfo.InvariantCulture,
                $"<c r=\"C{row}\" t=\"inlineStr\"><is><t>Row {row} of the FS-12 OPEN-7 corpus</t></is></c>");
            sheet.Append("</row>");
        }

        sheet.Append("</sheetData></worksheet>");

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "[Content_Types].xml", ContentTypes);
            Add(archive, "_rels/.rels", RootRelationships);
            Add(archive, "xl/workbook.xml", Workbook);
            Add(archive, "xl/_rels/workbook.xml.rels", WorkbookRelationships);
            Add(archive, "xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return buffer.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    private const string ContentTypes = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>
        """;

    private const string RootRelationships = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
        """;

    private const string Workbook = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>
        """;

    private const string WorkbookRelationships = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
        """;

    private static ushort ReadUInt16(byte[] bytes, int offset) =>
        (ushort)(bytes[offset] | (bytes[offset + 1] << 8));

    private static uint ReadUInt32(byte[] bytes, int offset) =>
        (uint)(bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24));

    private static string Share(long count, long total)
    {
        if (count == 0)
        {
            return "—";
        }

        double percent = total == 0 ? 0 : 100.0 * count / total;
        return string.Create(CultureInfo.InvariantCulture, $"{count:N0} ({percent:0.0}%)");
    }

    private static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Walks up from the current directory to the directory holding <c>rendlio.sln</c>.</summary>
    private static string? FindRepoRoot()
    {
        for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory());
            directory is not null;
            directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
