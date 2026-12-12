using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// One feature tag of a synthetic corpus entry, with the constructs that justify writing it.
/// </summary>
/// <param name="FeatureId">The id from <c>spec/features.yaml</c>.</param>
/// <param name="Markers">
/// Literal strings that must occur in the generated package — either in a part's text or as a part
/// name. They are the tag's evidence: <c>CorpusBatchTests</c> asserts every one of them, so a
/// construct dropped from a plan reds a test instead of leaving a sidecar claiming something the
/// workbook no longer holds.
/// </param>
internal sealed record CorpusTag(string FeatureId, IReadOnlyList<string> Markers);

/// <summary>One entry of the synthetic batch — a workbook plus everything its sidecar states.</summary>
/// <param name="Id">The <c>PUB-nnnn</c> id, which is also the entry directory's name.</param>
/// <param name="Title">The sidecar title, and the key <see cref="CorpusBatchPlans.Plan"/> switches on.</param>
/// <param name="Locale">BCP-47; becomes <c>--culture</c> on the candidate render (FS-13 §1.3).</param>
/// <param name="MacroEnabled">Whether the entry holds <c>workbook.xlsm</c> rather than <c>workbook.xlsx</c>.</param>
/// <param name="Notes">The sidecar's <c>notes</c> — what the file is for, in one sentence.</param>
/// <param name="Tags">Its feature tags, each with its evidence.</param>
internal sealed record CorpusBatchEntry(
    string Id,
    string Title,
    string Locale,
    bool MacroEnabled,
    string Notes,
    IReadOnlyList<CorpusTag> Tags)
{
    /// <summary>Which of FS-13 §1.2's two workbook spellings this entry holds.</summary>
    internal string WorkbookFileName => MacroEnabled ? "workbook.xlsm" : "workbook.xlsx";

    /// <summary>The tag ids, ordinal, as the sidecar lists them.</summary>
    internal IReadOnlyList<string> Features =>
        [.. Tags.Select(static tag => tag.FeatureId).Order(StringComparer.Ordinal)];
}

/// <summary>One row of the FS-13 §4.1 smoke set.</summary>
/// <param name="Id">The corpus id, from either batch.</param>
/// <param name="Area">The feature area this pick is the set's cover for.</param>
/// <param name="Reason">Why this file and not another — one line, §4.1's justification.</param>
internal sealed record CorpusSmokePick(string Id, string Area, string Reason);

/// <summary>
/// The synthetic corpus batch of FS-13 §1.7 — the gap-closure files, the RUBRIC §8 honest-flagging
/// population, and the §4.1 smoke selection over the whole mirror.
/// </summary>
/// <remarks>
/// <para><strong>This type is the batch's source of truth, and it is in git.</strong> The corpus
/// mirror is not (FS-13 §1.1: <c>corpus/</c> is git-ignored), so every decision about it that a
/// later run has to reproduce — which files exist, what each one contains, what its sidecar says,
/// which files are in the smoke set — lives here or in the batch record among
/// the unpublished corpus-intake records. A decision that lived only in the mirror would be lost the
/// first time a worktree was removed.</para>
/// <para><strong>The tag rule.</strong> A feature id is written into a sidecar when the workbook we
/// authored contains the construct the feature names, and never otherwise. Two consequences worth
/// stating: nothing here is tagged with a feature whose behaviour is a property of the render
/// rather than of the input (<c>F-PDF-*</c>, <c>F-PNG-*</c>, the CLI and licensing ids), and
/// <c>F-LAY-spill</c> and <c>F-NUM-hash-fill</c> are not tagged either even though these files are
/// ours — both are decided by measurement in layout, this build has no layout stage, and a tag
/// nothing can confirm is a claim rather than a record.</para>
/// <para><strong>What is deliberately here and not avoided:</strong> nine workbooks default to
/// Aptos — the count is <see cref="CorpusBatchPlans.AptosTitles"/>'s and the floor under it is
/// <c>CorpusBatchTests.A_quarter_of_the_batch_defaults_to_Aptos</c>, so a number written here that
/// disagrees with either is wrong rather than stale. Aptos has no OFL metric equivalent and
/// produces a loud substitution warning on the <c>ofl-only</c> profile. That warning is the product
/// behaving correctly, and a corpus authored around the hard case would measure a font mix nobody
/// has.</para>
/// </remarks>
internal static class CorpusBatch
{
    /// <summary>The date every sidecar in this batch records.</summary>
    /// <remarks>
    /// A constant rather than a clock reading: this assembly has none (the same rule
    /// <c>Rendlio.Harness.Cli</c> lives by), and a sidecar whose <c>addedDate</c> moved with the
    /// wall clock would make two runs of the writer disagree about a file neither changed.
    /// </remarks>
    internal const string AddedDate = "2026-08-30";

    /// <summary>The sidecar's <c>source.origin</c> for every entry.</summary>
    internal const string Origin = "Rendlio Sheets synthetic corpus batch 2 (RE-668)";

    /// <summary>The environment variable that lets the writer touch the mirror.</summary>
    internal const string WriteSwitch = "RENDLIO_WRITE_CORPUS";

    /// <summary>Every entry of the batch, in id order.</summary>
    internal static IReadOnlyList<CorpusBatchEntry> All { get; } = Build();

    /// <summary>
    /// The FS-13 §4.1 smoke set over the whole public mirror — thirty-one files, at least one per
    /// feature area a corpus file can carry, every one size class S.
    /// </summary>
    /// <remarks>
    /// <para>Four of the registry's thirteen areas have no row and cannot have one: <c>PDF</c> and
    /// <c>PNG</c> name properties of the render rather than of any input, and <c>LIC</c> and
    /// <c>SEC</c> name engine options and runtime guards. §4.1's "one per feature area minimum" is
    /// met for the nine areas a workbook can select.</para>
    /// <para>Thirteen rows are real-world files from the Apache POI batch and eighteen are this
    /// batch's own. A smoke set drawn only from files we authored would never notice a regression
    /// on a shape we did not think to write.</para>
    /// <para><strong>The <c>Area</c> a row claims is a claim about the file's tags, not about its
    /// name.</strong> <c>PUB-0291</c> was picked for <c>IMG</c> off <c>picture-and-shape-same-size</c>
    /// and carries no <c>F-IMG-*</c> id at all — its image-adjacent tags are <c>F-PDF-images</c> and
    /// <c>F-SEC-image-guard</c>, two of the areas no workbook can select. That is the first batch's
    /// own rule ("tags were not guessed from file names") broken in the curation rather than in the
    /// tagging, and <c>CorpusSmokeSetTests.Every_smoke_pick_covers_the_area_it_claims</c> is what
    /// now stops it. The row is relabelled to the area it actually carries, and <c>IMG</c>'s cover
    /// is a real-world file that carries <c>F-IMG-metafile</c>.</para>
    /// </remarks>
    internal static IReadOnlyList<CorpusSmokePick> SmokeSet { get; } =
    [
        // --- Apache POI batch 1: real-world shapes, smallest first. ---
        new("PUB-0134", "PARSE", "1.9 KB — the smallest real workbook in the mirror; the floor for pipeline overhead"),
        new("PUB-0326", "STY", "3.0 KB carrying indexed colours, fonts and xf resolution together"),
        new("PUB-0165", "NUM", "General, grouping and digit placeholders on a 4.3 KB sheet"),
        new("PUB-0254", "NUM", "built-in ids, dates and error literals — the other half of NUM, still 5.2 KB"),
        new("PUB-0169", "REC", "cached values beside a legacy CSE array, 4.8 KB"),
        new("PUB-0146", "LAY", "de-CH: a non-English locale on the smallest such file, 6.6 KB"),
        new("PUB-0013", "PARSE", "8.2 KB .xlsm — the macro-enabled entry shape, on a real file"),
        new("PUB-0151", "CF", "conditional formats over number formats, 8.2 KB"),
        new("PUB-0237", "CHT", "a real chart: line, markers, both axes, legend — 10.1 KB"),
        new("PUB-0030", "TXT", "zh-CN, 51 tags in 11 KB — the densest small file in the mirror"),
        new("PUB-0291", "LAY", "es-ES, 12 LAY tags in 13.2 KB, and the set's only non-chart worksheet drawing"),
        new("PUB-0297", "TXT", "ar-SA right-to-left, 14.5 KB — the widest text path a smoke run reaches"),
        new("PUB-0029", "IMG", "the densest real-world image cover: F-IMG-metafile, 51 tags in 24.5 KB — the most of the nine"),

        // --- This batch: the constructs the gap closure added, and the flagging population. ---
        new("PUB-0329", "CF", "the eight under-covered CF families at their first spelling"),
        new("PUB-0331", "CF", "the same families across three sheets, with a colour scale and a data bar"),
        new("PUB-0332", "LAY", "centerContinuous, fill, stacked text, header/footer variants, print errors"),
        new("PUB-0334", "LAY", "the same print surface on an Aptos default — the substitution warning is the point"),
        new("PUB-0335", "NUM", "conditions, elapsed, scaling and sub-seconds in one style table"),
        new("PUB-0337", "NUM", "the same four families on a de-DE workbook"),
        new("PUB-0338", "REC", "a dynamic-array spill with its cell metadata, and a formula with no cache"),
        new("PUB-0341", "TXT", "strikethrough on a cell font and on a rich run, beside rotation 255"),
        new("PUB-0343", "TXT", "the same runs on an Aptos default"),
        new("PUB-0344", "PARSE", ".xlsm with a VBA project part — F-PARSE-macros, one OUT tag and nothing else"),
        new("PUB-0345", "PARSE", "a listObject table — one M4 tag and nothing else"),
        new("PUB-0346", "STY", "linear and path gradient fills — one M4 tag and nothing else"),
        new("PUB-0348", "LAY", "a comments part — one M6 tag and nothing else"),
        new("PUB-0351", "CHT", "a pie chart with title and legend deleted — one M1S tag and nothing else"),
        new("PUB-0353", "IMG", "a BMP raster — the one non-JPEG/PNG image in the batch"),
        new("PUB-0357", "PARSE", "ja-JP furigana guide text — one M5 tag and nothing else"),
        new("PUB-0358", "CHT", "nine stretch tags on one file: the per-tag half of the RUBRIC §8 check"),
        new("PUB-0359", "PARSE", "four OUT tags on one .xlsm: macros, validation, external links, pivot cache"),
    ];

    /// <summary>The ids in the smoke set, ordinal.</summary>
    internal static IReadOnlyList<string> SmokeIds { get; } =
        [.. SmokeSet.Select(static pick => pick.Id).Order(StringComparer.Ordinal)];

    /// <summary>The entry with that id.</summary>
    /// <param name="id">A <c>PUB-nnnn</c> id of this batch.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The batch has no such entry.</exception>
    internal static CorpusBatchEntry Entry(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return All.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            ?? throw new ArgumentOutOfRangeException(nameof(id), id, "The batch has no such entry.");
    }

    /// <summary>The workbook bytes of one entry.</summary>
    /// <param name="id">The entry's id.</param>
    /// <returns>The package bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    internal static byte[] Workbook(string id) => CorpusWorkbookFactory.Build(CorpusBatchPlans.Plan(Entry(id).Title));

    /// <summary>The entry's <c>meta.yaml</c>, exactly as the mirror holds it.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="workbook">Its workbook bytes, which fix the <c>sha256</c> and the size class.</param>
    /// <returns>The sidecar text, LF-terminated.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// The field order is FS-13 §1.3's, key for key. <c>source.kind</c> is <c>synthetic</c> for
    /// every entry — we wrote the bytes, so there is no permission to evidence and no licence to
    /// check (§1.3 rules 4 and 5 apply to the other two kinds), which is why <c>url</c>,
    /// <c>licence</c> and <c>permissionRef</c> are all null.
    /// </remarks>
    internal static string Sidecar(CorpusBatchEntry entry, byte[] workbook)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(workbook);

        var yaml = new StringBuilder();
        yaml.Append("id: ").Append(entry.Id).Append('\n');
        yaml.Append("title: ").Append(entry.Title).Append('\n');
        yaml.Append("source:\n");
        yaml.Append("  kind: synthetic\n");
        yaml.Append("  origin: \"").Append(Origin).Append("\"\n");
        yaml.Append("  url: null\n");
        yaml.Append("  licence: null\n");
        yaml.Append("  permissionRef: null\n");
        yaml.Append("sha256: \"").Append(Sha256(workbook)).Append("\"\n");
        yaml.Append("sizeClass: ").Append(SizeBand(workbook.LongLength)).Append('\n');
        yaml.Append("locale: ").Append(entry.Locale).Append('\n');
        yaml.Append("features:\n");
        foreach (string feature in entry.Features)
        {
            yaml.Append("  - ").Append(feature).Append('\n');
        }

        yaml.Append("smoke: ")
            .Append(SmokeIds.Contains(entry.Id, StringComparer.Ordinal) ? "true" : "false")
            .Append('\n');
        yaml.Append("addedDate: ").Append(AddedDate).Append('\n');
        yaml.Append("notes: \"").Append(entry.Notes).Append("\"\n");
        return yaml.ToString();
    }

    /// <summary>The lower-case hex SHA-256 of the bytes, as the sidecar records it.</summary>
    /// <param name="bytes">The workbook.</param>
    /// <returns>64 hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static string Sha256(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    /// The FS-13 §1.4 band a workbook of that length falls in.
    /// </summary>
    /// <param name="bytes">The workbook's length.</param>
    /// <returns>One of <c>S</c>, <c>M</c>, <c>L</c>, <c>XL</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytes"/> is negative.</exception>
    /// <remarks>
    /// Computed here rather than borrowed from <c>Rendlio.Harness.Cli.SizeClasses</c>, which is a
    /// different assembly this project deliberately does not reference. The duplication is the
    /// point: <c>harness validate</c> re-derives the band from the bytes and reports a
    /// disagreement (FS-13 <c>OPEN-10</c>), so two independent readings of §1.4 have to agree
    /// before a sidecar is admitted.
    /// </remarks>
    internal static string SizeBand(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        return bytes switch
        {
            <= 256L * 1024 => "S",
            <= 2L * 1024 * 1024 => "M",
            <= 16L * 1024 * 1024 => "L",
            _ => "XL",
        };
    }

    private static CorpusTag Tag(string featureId, params string[] markers) => new(featureId, markers);

    /// <summary>
    /// The tags every entry carries, with the construct that justifies each.
    /// </summary>
    /// <param name="fontName">The workbook's default font, which is the font-resolution evidence.</param>
    /// <returns>The base tags.</returns>
    private static IEnumerable<CorpusTag> BaseTags(string fontName)
    {
        string font = "<name val=\"" + fontName + "\"/>";
        return
        [
            Tag("F-PARSE-container", "[Content_Types].xml"),
            Tag("F-PARSE-workbook", "<sheets>"),
            Tag("F-PARSE-worksheet", "<sheetData>"),
            Tag("F-PARSE-cell-values", "<c r=\"A1\""),
            Tag("F-PARSE-xml-hardening", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"),
            Tag("F-STY-fonts", "<fonts count="),
            Tag("F-STY-fills-pattern", "patternType=\"gray125\""),
            Tag("F-STY-borders", "<borders count="),
            Tag("F-STY-xf-resolution", "<cellStyleXfs count=\"1\">"),
            Tag("F-STY-numfmt-table", "<cellXfs count="),
            Tag("F-NUM-general", "numFmtId=\"0\""),
            Tag("F-LAY-margins", "<pageMargins left="),
            Tag("F-LAY-paper", "<pageSetup paperSize=\"9\""),
            Tag("F-LAY-centering", "<printOptions horizontalCentered=\"1\"/>"),
            Tag("F-LAY-col-width", "customWidth=\"1\""),
            Tag("F-LAY-col-default", "defaultColWidth="),
            Tag("F-LAY-row-height", "defaultRowHeight="),
            Tag("F-TXT-resolution", font),
            Tag("F-TXT-metric-subst", font),
        ];
    }

    private static CorpusBatchEntry Gap(
        string id,
        string title,
        string locale,
        string notes,
        params CorpusTag[] tags) =>
        new(
            id,
            title,
            locale,
            MacroEnabled: false,
            notes,
            [.. BaseTags(CorpusBatchPlans.FontFor(title)), .. tags]);

    private static IReadOnlyList<CorpusBatchEntry> Build()
    {
        CorpusTag inlineStrings = Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">");
        CorpusTag builtinDate = Tag("F-NUM-builtin", "numFmtId=\"14\"");
        CorpusTag dateTokens = Tag("F-NUM-date", "numFmtId=\"14\"");
        CorpusTag errorLiterals = Tag("F-NUM-bool-error", "t=\"e\"");
        CorpusTag styleDifferential = Tag("F-STY-dxf", "<dxfs count=\"4\">");
        CorpusTag ruleDifferential = Tag("F-CF-dxf", "dxfId=\"0\"");
        CorpusTag blanks = Tag("F-CF-blanks", "type=\"containsBlanks\"", "type=\"notContainsBlanks\"");
        CorpusTag errors = Tag("F-CF-errors", "type=\"containsErrors\"", "type=\"notContainsErrors\"");
        CorpusTag aboveAverage = Tag("F-CF-above-avg", "type=\"aboveAverage\"");
        CorpusTag duplicates = Tag("F-CF-dup-unique", "type=\"duplicateValues\"", "type=\"uniqueValues\"");
        CorpusTag top10 = Tag("F-CF-top10", "type=\"top10\"");

        return
        [
            // ---------------------------------------------------- CF gaps ----
            Gap(
                "PUB-0329",
                "cf-gap-rules-baseline",
                "en-US",
                "FS-04's eight under-covered rule families at their first spelling, over one sheet.",
                blanks,
                errors,
                aboveAverage,
                duplicates,
                top10,
                Tag("F-CF-icon-set", "<iconSet iconSet=\"3TrafficLights1\">"),
                Tag("F-CF-text-match", "type=\"containsText\"", "type=\"beginsWith\""),
                Tag("F-CF-time-period", "timePeriod=\"today\""),
                ruleDifferential,
                styleDifferential,
                inlineStrings,
                builtinDate,
                dateTokens,
                errorLiterals),
            Gap(
                "PUB-0330",
                "cf-gap-rules-variants",
                "en-US",
                "The same eight families at their other spelling, with stopIfTrue in play.",
                blanks,
                errors,
                aboveAverage,
                duplicates,
                top10,
                Tag("F-CF-icon-set", "<iconSet iconSet=\"4Arrows\">"),
                Tag("F-CF-text-match", "type=\"notContainsText\"", "type=\"endsWith\""),
                Tag("F-CF-time-period", "timePeriod=\"lastMonth\""),
                ruleDifferential,
                styleDifferential,
                inlineStrings,
                builtinDate,
                dateTokens,
                errorLiterals),
            Gap(
                "PUB-0331",
                "cf-gap-rules-multisheet",
                "en-US",
                "The same families split across three sheets, beside a colour scale and a data bar.",
                blanks,
                errors,
                aboveAverage,
                duplicates,
                top10,
                Tag("F-CF-icon-set", "<iconSet iconSet=\"5Rating\">"),
                Tag("F-CF-text-match", "type=\"containsText\""),
                Tag("F-CF-time-period", "timePeriod=\"yesterday\"", "timePeriod=\"last7Days\""),
                Tag("F-CF-cellis", "type=\"cellIs\""),
                Tag("F-CF-color-scale", "type=\"colorScale\""),
                Tag("F-CF-data-bar", "type=\"dataBar\""),
                ruleDifferential,
                styleDifferential,
                inlineStrings,
                builtinDate,
                dateTokens,
                errorLiterals),

            // --------------------------------------------------- LAY gaps ----
            LayEntry("PUB-0332", "lay-gap-print-baseline", "blank"),
            LayEntry("PUB-0333", "lay-gap-print-variants", "dash"),
            LayEntry("PUB-0334", "lay-gap-print-aptos", "NA"),

            // --------------------------------------------------- NUM gaps ----
            NumEntry(
                "PUB-0335",
                "num-gap-formats-baseline",
                "en-US",
                "[&gt;=100]",
                "[h]:mm:ss",
                "formatCode=\"#,##0,\"",
                "hh:mm:ss.000",
                ";[&lt;100]"),
            NumEntry(
                "PUB-0336",
                "num-gap-formats-variants",
                "en-US",
                "[&lt;0]",
                "[mm]:ss",
                "0.0,,",
                "mm:ss.0",
                ";[&gt;=0]",
                Tag("F-NUM-color", "[Red]")),
            NumEntry(
                "PUB-0337",
                "num-gap-formats-de",
                "de-DE",
                "[&gt;=1000]",
                "[ss].0",
                "#,##0.0,",
                "h:mm:ss.00",
                ";[&lt;1000]",
                Tag("F-NUM-grouping", "#,##0.0")),

            // --------------------------------------------------- REC gaps ----
            RecEntry("PUB-0338", "rec-gap-cache-baseline", "en-US", "SEQUENCE(3)"),
            RecEntry("PUB-0339", "rec-gap-cache-variants", "en-US", "UNIQUE(A2:A4)"),
            RecEntry("PUB-0340", "rec-gap-cache-multisheet", "en-US", "SORT(C2:C4)"),

            // --------------------------------------------------- TXT gaps ----
            TxtEntry("PUB-0341", "txt-gap-runs-baseline", "single"),
            TxtEntry("PUB-0342", "txt-gap-runs-variants", "double"),
            TxtEntry("PUB-0343", "txt-gap-runs-aptos", "singleAccounting"),

            // ------------------------------- honest flagging: one tag each ---
            Flag(
                "PUB-0344",
                "flag-macros-only",
                "en-US",
                macroEnabled: true,
                "A VBA project part and nothing else beyond M1 — the OUT-milestone F-PARSE-macros alone.",
                Tag("F-PARSE-macros", "xl/vbaProject.bin", "2006/relationships/vbaProject")),
            Flag(
                "PUB-0345",
                "flag-tables-only",
                "en-US",
                macroEnabled: false,
                "A listObject table part and nothing else beyond M1 — F-PARSE-tables alone.",
                Tag("F-PARSE-tables", "xl/tables/table1.xml", "<tablePart r:id=\"rId1\"/>")),
            Flag(
                "PUB-0346",
                "flag-gradient-only",
                "en-US",
                macroEnabled: false,
                "Linear and path gradient fills and nothing else beyond M1 — F-STY-fills-gradient alone.",
                Tag("F-STY-fills-gradient", "<gradientFill degree=\"45\">", "<gradientFill type=\"path\"")),
            Flag(
                "PUB-0347",
                "flag-data-validation-only",
                "en-US",
                macroEnabled: false,
                "A list and a decimal data validation and nothing else beyond M1 — F-PARSE-data-validation alone.",
                Tag("F-PARSE-data-validation", "<dataValidations count=\"2\">")),
            Flag(
                "PUB-0348",
                "flag-comments-only",
                "en-US",
                macroEnabled: false,
                "A comments part and nothing else beyond M1 — the M6 F-LAY-comments-print alone.",
                Tag("F-LAY-comments-print", "xl/comments1.xml", "<commentList>")),
            Flag(
                "PUB-0349",
                "flag-ole-object-only",
                "en-US",
                macroEnabled: false,
                "An embedded OLE object part and nothing else beyond M1 — F-PARSE-embedded-objects alone.",
                Tag(
                    "F-PARSE-embedded-objects",
                    "xl/embeddings/oleObject1.bin",
                    "<oleObject progId=\"Package\"")),
            Flag(
                "PUB-0350",
                "flag-pivot-cache-only",
                "en-US",
                macroEnabled: false,
                "A pivot cache definition and nothing else beyond M1 — the OUT F-PARSE-pivot-refresh alone.",
                Tag(
                    "F-PARSE-pivot-refresh",
                    "xl/pivotCache/pivotCacheDefinition1.xml",
                    "<pivotCaches>")),
            Flag(
                "PUB-0351",
                "flag-chart-pie-only",
                "en-US",
                macroEnabled: false,
                "A pie chart with its title and legend deleted, so the stretch surface is one tag.",
                Tag("F-CHT-pie", "<c:pieChart>")),
            Flag(
                "PUB-0352",
                "flag-chart-column-only",
                "en-US",
                macroEnabled: false,
                "A clustered column chart on bare axes — three M1S tags and no fourth.",
                Tag("F-CHT-column-clustered", "<c:barChart>", "<c:barDir val=\"col\"/>"),
                Tag("F-CHT-axis-category", "<c:catAx>"),
                Tag("F-CHT-axis-value", "<c:valAx>")),
            Flag(
                "PUB-0353",
                "flag-image-bmp-only",
                "en-US",
                macroEnabled: false,
                "A BMP raster in a worksheet drawing — the one non-JPEG/PNG image in the batch.",
                Tag("F-IMG-transcode", "xl/media/image1.bmp", "<xdr:pic>")),
            Flag(
                "PUB-0354",
                "flag-hyperlinks-only",
                "en-US",
                macroEnabled: false,
                "An external and an internal hyperlink and nothing else beyond M1 — F-PARSE-hyperlinks alone.",
                Tag("F-PARSE-hyperlinks", "<hyperlinks>", "TargetMode=\"External\"")),
            Flag(
                "PUB-0355",
                "flag-halign-justify-only",
                "en-US",
                macroEnabled: false,
                "Justified and distributed alignment and nothing else beyond M1 — F-LAY-halign-justify alone.",
                Tag(
                    "F-LAY-halign-justify",
                    "horizontal=\"justify\"",
                    "vertical=\"justify\"",
                    "horizontal=\"distributed\"")),
            Flag(
                "PUB-0356",
                "flag-bw-draft-only",
                "en-US",
                macroEnabled: false,
                "blackAndWhite and draft on pageSetup and nothing else beyond M1 — the M5 F-LAY-bw-draft alone.",
                Tag("F-LAY-bw-draft", "blackAndWhite=\"1\"", "draft=\"1\"")),
            Flag(
                "PUB-0357",
                "flag-phonetic-only",
                "ja-JP",
                macroEnabled: false,
                "Furigana guide text in two shared strings — the M5 F-PARSE-phonetic alone.",
                Tag(
                    "F-PARSE-phonetic",
                    "<rPh sb=\"0\" eb=\"2\">",
                    "<phoneticPr fontId=\"0\" type=\"Hiragana\"/>",
                    "ph=\"1\""),
                Tag("F-PARSE-shared-strings", "<sst xmlns=")),

            // ------------------------------ honest flagging: mixed tag sets --
            Flag(
                "PUB-0358",
                "flag-mixed-charts-image",
                "en-US",
                macroEnabled: false,
                "Nine stretch tags on one file: a line chart with markers, both axes, gridlines, an axis format, a title and a legend, beside a BMP raster.",
                Tag("F-CHT-line", "<c:lineChart>"),
                Tag("F-CHT-markers", "<c:symbol val=\"circle\"/>"),
                Tag("F-CHT-axis-category", "<c:catAx>"),
                Tag("F-CHT-axis-value", "<c:valAx>"),
                Tag("F-CHT-axis-numfmt", "<c:numFmt formatCode=\"#,##0\" sourceLinked=\"0\"/>"),
                Tag("F-CHT-gridlines", "<c:majorGridlines/>"),
                Tag("F-CHT-title", "<c:title>"),
                Tag("F-CHT-legend", "<c:legend>"),
                Tag("F-IMG-transcode", "xl/media/image1.bmp", "<xdr:pic>")),
            Flag(
                "PUB-0359",
                "flag-mixed-out-parts",
                "en-US",
                macroEnabled: true,
                "Four OUT-milestone tags on one .xlsm: a VBA project, data validations, an external link and a pivot cache.",
                Tag("F-PARSE-macros", "xl/vbaProject.bin", "2006/relationships/vbaProject"),
                Tag("F-PARSE-data-validation", "<dataValidations count=\"2\">"),
                Tag("F-PARSE-external-links-detect", "xl/externalLinks/externalLink1.xml"),
                Tag("F-PARSE-external-links-refresh", "<externalReferences>"),
                Tag("F-PARSE-pivot-refresh", "xl/pivotCache/pivotCacheDefinition1.xml", "<pivotCaches>")),
            Flag(
                "PUB-0360",
                "flag-mixed-m4-surface",
                "en-US",
                macroEnabled: false,
                "Four M4 tags on one file: a listObject table, a hyperlink, a gradient fill and justified text.",
                Tag("F-PARSE-tables", "xl/tables/table1.xml", "<tablePart r:id=\"rId1\"/>"),
                Tag("F-PARSE-hyperlinks", "<hyperlinks>", "TargetMode=\"External\""),
                Tag("F-STY-fills-gradient", "<gradientFill degree=\"90\">"),
                Tag(
                    "F-LAY-halign-justify",
                    "horizontal=\"justify\"",
                    "vertical=\"distributed\"")),
        ];
    }

    private static CorpusBatchEntry LayEntry(string id, string title, string errors) =>
        Gap(
            id,
            title,
            "en-US",
            "FS-03's under-covered print surface: centre-continuous and fill alignment, stacked text, a variant header/footer, pageSetup/@errors=" + errors + ", and a sheet background image.",
            Tag("F-LAY-halign-cc", "horizontal=\"centerContinuous\""),
            Tag("F-LAY-halign-fill", "horizontal=\"fill\""),
            Tag("F-LAY-stacked", "textRotation=\"255\""),
            Tag("F-TXT-vertical", "textRotation=\"255\""),
            Tag("F-LAY-hf-variants", "differentOddEven=\"1\"", "differentFirst=\"1\""),
            Tag("F-LAY-hf", "<oddHeader>", "<firstFooter>"),
            Tag("F-LAY-print-errors", "errors=\"" + errors + "\""),
            Tag("F-LAY-background", "<picture r:id=\"rId1\"/>", "xl/media/image1.png"),
            Tag("F-LAY-valign", "vertical=\"center\""),
            Tag("F-STY-alignment", "<alignment horizontal=\"centerContinuous\"/>"),
            Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">"));

    private static CorpusBatchEntry NumEntry(
        string id,
        string title,
        string locale,
        string condition,
        string elapsed,
        string scaling,
        string subSecond,
        string sections,
        params CorpusTag[] extra) =>
        Gap(
            id,
            title,
            locale,
            "FS-02's four under-covered token families in one style table: a two-section conditional code, elapsed time, trailing-comma scaling and sub-seconds.",
            [
                Tag("F-NUM-condition", condition),
                Tag("F-NUM-elapsed", elapsed),
                Tag("F-NUM-scaling", scaling),
                Tag("F-NUM-subsecond", subSecond),
                Tag("F-NUM-sections", sections),
                Tag("F-NUM-builtin", "numFmtId=\"14\""),
                Tag("F-NUM-date", "numFmtId=\"14\""),
                Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">"),
                .. extra,
            ]);

    private static CorpusBatchEntry RecEntry(
        string id,
        string title,
        string locale,
        string spill) =>
        Gap(
            id,
            title,
            locale,
            "FS-11's two under-covered cache cases: a dynamic-array spill with its cell metadata (" + spill + "), and a formula cell carrying no cached value.",
            Tag("F-REC-dynamic-array-cached", "xl/metadata.xml", "cm=\"1\"", "t=\"array\""),
            Tag("F-REC-missing-cache", "<c r=\"E2\"><f>C2+C3</f></c>"),
            Tag("F-REC-cached-values", "<f t=\"shared\" ref=\"D2:D4\" si=\"0\">C2*2</f><v>20</v>"),
            Tag("F-REC-shared-formula", "t=\"shared\""),
            Tag("F-PARSE-formula-cached", "<f t=\"array\""),
            Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">"));

    private static CorpusBatchEntry TxtEntry(string id, string title, string underline) =>
        Gap(
            id,
            title,
            "en-US",
            "FS-06's two under-covered run properties: strikethrough on a cell font and inside a rich run, and rotation 255 — the one rotation that stacks glyphs.",
            Tag("F-TXT-strike", "<strike/>"),
            Tag("F-TXT-vertical", "textRotation=\"255\""),
            Tag("F-LAY-stacked", "textRotation=\"255\""),
            Tag("F-TXT-underline", "<u val=\"" + underline + "\"/>"),
            Tag("F-PARSE-shared-strings", "<sst xmlns="),
            Tag("F-PARSE-rich-text", "<r><rPr><strike/>"),
            Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">"),
            Tag("F-LAY-halign", "horizontal=\"center\""),
            Tag("F-STY-alignment", "<alignment textRotation=\"255\""));

    private static CorpusBatchEntry Flag(
        string id,
        string title,
        string locale,
        bool macroEnabled,
        string notes,
        params CorpusTag[] tags) =>
        new(
            id,
            title,
            locale,
            macroEnabled,
            notes,
            [
                .. BaseTags(CorpusBatchPlans.FontFor(title)),
                Tag("F-STY-alignment", "<alignment horizontal=\"center\"/>"),
                Tag("F-LAY-halign", "horizontal=\"center\""),
                Tag("F-PARSE-inline-strings", "<is><t xml:space=\"preserve\">"),
                .. tags,
            ]);
}
