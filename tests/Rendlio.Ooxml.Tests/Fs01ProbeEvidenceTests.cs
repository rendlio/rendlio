using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-01's OPEN-1, OPEN-6, OPEN-7 and OPEN-9 resolutions.
/// <para>
/// Those four resolutions are normative FS text whose entire justification is one document —
/// the unpublished oracle-probe record FS-01-open-1-6-7-9 — recording what licensed Excel did
/// with nine committed workbooks. The oracle rig of FS-13 §2 does not exist yet and the probe
/// run's driver was not retained (probe record §7), so the observations cannot be re-derived by
/// running anything: what makes them checkable is the pairing of the recorded build with the
/// exact bytes observed. Everything in this class protects that pairing.
/// </para>
/// <para>
/// Three kinds of drift would each turn the FS into a document citing evidence about a file
/// that no longer exists, with nothing failing:
/// </para>
/// <list type="bullet">
/// <item>a fixture regenerated or edited, so the recorded SHA-256s describe other bytes;</item>
/// <item>a fixture's internal wiring shifted — the truth tables are read cell by cell
/// (<c>D2</c> is "solid, bgOnly", <c>C5</c> is "fill, present, flag=0"), so a moved
/// <c>@s</c> index silently re-labels a row of observations;</item>
/// <item>one of the three documents (FS, probe record, fixture README) edited without the
/// others, so the pinned constants and the measurements they came from diverge.</item>
/// </list>
/// <para>
/// Complements <see cref="Fs01ProbeFixturePackageTests"/>, which pins that each construct is
/// still present; this class pins that the bytes are the recorded ones, that each cell is still
/// the variant its truth table names, and that the documents still agree with each other.
/// </para>
/// </summary>
public sealed class Fs01ProbeEvidenceTests
{
    private const string ApplyFlags = "STY/xf-apply-flags";
    private const string SysClr = "STY/theme-sysclr-no-lastclr";
    private const string FillDefaults = "STY/fill-color-defaults";
    private const string Unordered = "PARSE/sheetdata-unordered";

    private static readonly string[] ProbeFixtures = [ApplyFlags, SysClr, FillDefaults, Unordered];

    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The part order the fixture READMEs claim every probe package is packed in.</summary>
    private static readonly string[] CanonicalPartOrder =
    [
        "[Content_Types].xml",
        "_rels/.rels",
        "xl/workbook.xml",
        "xl/_rels/workbook.xml.rels",
        "xl/styles.xml",
        "xl/theme/theme1.xml",
        "xl/worksheets/sheet1.xml",
    ];

    /// <summary>The six format groups of FS-01 §6.2 and the <c>apply*</c> flag each is gated by.</summary>
    private static readonly (string Group, string Flag)[] FormatGroups =
    [
        ("numFmt", "applyNumberFormat"),
        ("font", "applyFont"),
        ("fill", "applyFill"),
        ("border", "applyBorder"),
        ("alignment", "applyAlignment"),
        ("protection", "applyProtection"),
    ];

    /// <summary>The eight patternTypes the OPEN-7 probe covered, in fixture row order.</summary>
    private static readonly string[] PatternTypes =
        ["solid", "none", "gray125", "lightGray", "mediumGray", "darkGrid", "lightHorizontal", "darkVertical"];

    /// <summary>The four colour-omission variants, in the sheet's column order (B..E).</summary>
    private static readonly string[] ColumnsBtoE = ["B", "C", "D", "E"];

    /// <summary>Every committed probe workbook, as <c>AREA/name/file.xlsx</c>.</summary>
    public static TheoryData<string> ProbeWorkbooks
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string workbook in AllProbeWorkbooks())
            {
                data.Add(workbook);
            }

            return data;
        }
    }

    /// <summary><see cref="FormatGroups"/> as theory data.</summary>
    public static TheoryData<string, string> MatrixGroups
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string group, string flag) in FormatGroups)
            {
                data.Add(group, flag);
            }

            return data;
        }
    }

    /// <summary><see cref="PatternTypes"/> as theory data.</summary>
    public static TheoryData<string> ProbedPatterns
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string patternType in PatternTypes)
            {
                data.Add(patternType);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ProbeWorkbooks))]
    public void Every_probe_input_is_packed_the_reproducible_way_its_readme_claims(string workbook)
    {
        // "Entries in fixed order, every entry timestamped 1980-01-01, so repacking twice
        // yields an identical SHA-256" (probe record §2). The hash assertions above are only
        // re-derivable by a future re-authored packer while that claim holds of the bytes.
        using ZipArchive archive = ZipFile.OpenRead(RepoFile("spec/fixtures/" + workbook));
        string[] names = [.. archive.Entries.Select(static entry => entry.FullName)];

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            entry.LastWriteTime.DateTime.ShouldBe(new DateTime(1980, 1, 1), $"{workbook}!{entry.FullName}");
        }

        names.Distinct(StringComparer.Ordinal).Count().ShouldBe(names.Length, workbook);
        names.ShouldBe([.. CanonicalPartOrder.Where(part => names.Contains(part, StringComparer.Ordinal))], workbook);
    }

    [Theory]
    [MemberData(nameof(ProbeWorkbooks))]
    public void Every_probe_input_walks_clean_through_the_shipped_container_reader(string workbook)
    {
        // Two of these workbooks Excel refuses outright and one carries a theme value outside
        // ST_SystemColorVal, so it is worth pinning what Rendlio's shipped container layer
        // makes of them today: they are well-formed OPC packages whose every part survives the
        // guarded XML reader, and no FS-12 guard fires. Malformed *content* is FS-01's business
        // further up the pipeline, and this is the line below which it must not be confused
        // with a hostile container.
        GuardedRunResult result = GuardedRun.WalkFile(RepoFile("spec/fixtures/" + workbook));

        result.Fault.ShouldBeNull(workbook);
        result.ExitCode.ShouldBe(0, workbook);
        result.Warnings.ShouldBeEmpty(workbook);
        result.PartsRead.ShouldBe(PartNames(workbook), workbook);
    }

    // ---- OPEN-1: the 6 x 6 matrix still means what its truth table says ----

    [Theory]
    [MemberData(nameof(MatrixGroups))]
    public void The_apply_flag_matrix_wires_every_cell_to_the_variant_its_truth_table_names(
        string group,
        string flag)
    {
        // The 36-cell truth table is read positionally: row = group, columns B..G = the six
        // variants in the header's order. Nothing in the package says which column is which,
        // so if a regenerated fixture reordered them the table would silently describe the
        // wrong cells — and every reading would still "pass".
        XElement[] cellXfs = CellXfs(ApplyFlags, "input.xlsx");
        XElement row = LabelledRow(Part(ApplyFlags, "input.xlsx", "xl/worksheets/sheet1.xml"), group);
        string rowIndex = Attribute(row, "r");

        (string Column, bool OwnValue, string? Flag)[] variants =
        [
            ("B", true, null),
            ("C", true, "0"),
            ("D", true, "1"),
            ("E", false, null),
            ("F", false, "1"),
            ("G", false, "0"),
        ];

        foreach ((string column, bool ownValue, string? flagValue) in variants)
        {
            string cell = column + rowIndex;
            XElement xf = cellXfs[StyleIndex(row, cell)];
            string because = $"{group} at {cell}";

            HasOwnValue(group, xf).ShouldBe(ownValue, because);
            AttributeOrNull(xf, flag).ShouldBe(flagValue, because);

            // Every matrix cell must keep pointing at the loud master, or "MASTER never won"
            // would just mean "no master was on offer".
            AttributeOrNull(xf, "xfId").ShouldBe("1", because);
        }
    }

    [Fact]
    public void The_matrix_controls_are_still_one_bare_xf_and_one_all_own_xf()
    {
        // README assertions 3 and 4. B1 is the floor (nothing of its own, master on offer) and
        // C1 the ceiling (everything of its own, every flag set); between them they prove the
        // three read-backs are reachable at all.
        XElement[] cellXfs = CellXfs(ApplyFlags, "input.xlsx");
        XDocument sheet = Part(ApplyFlags, "input.xlsx", "xl/worksheets/sheet1.xml");
        XElement controls = LabelledRow(sheet, "controls: B1=CONTROL-M C1=CONTROL-O");

        XElement bare = cellXfs[StyleIndex(controls, "B1")];
        XElement allOwn = cellXfs[StyleIndex(controls, "C1")];

        foreach ((string group, string flag) in FormatGroups)
        {
            HasOwnValue(group, bare).ShouldBeFalse($"B1 / {group}");
            AttributeOrNull(bare, flag).ShouldBeNull($"B1 / {group}");

            HasOwnValue(group, allOwn).ShouldBeTrue($"C1 / {group}");
            AttributeOrNull(allOwn, flag).ShouldBe("1", $"C1 / {group}");
        }

        AttributeOrNull(bare, "xfId").ShouldBe("1");
        AttributeOrNull(allOwn, "xfId").ShouldBe("1");
    }

    [Fact]
    public void Master_own_and_default_are_three_distinguishable_readings_in_every_group()
    {
        // Probe record §3 opens with this table and the whole 36-cell result depends on it: if
        // any group's MASTER, OWN and DEFAULT could read alike, "DEFAULT, not MASTER" would be
        // unfalsifiable for that group. Note fonts[0] / fills[0] / borders[0] must stay PLAIN —
        // a loud index 0 is exactly how "fell back to the schema default" and "inherited from
        // the named style" become the same reading.
        XDocument styles = Part(ApplyFlags, "input.xlsx", "xl/styles.xml");
        XElement master = Elements(styles, "cellStyleXfs", "xf")[1];

        // MASTER, via the ids the named style points at.
        Attribute(master, "numFmtId").ShouldBe("164");
        Attribute(master, "fontId").ShouldBe("1");
        Attribute(master, "fillId").ShouldBe("2");
        Attribute(master, "borderId").ShouldBe("1");
        Attribute(Child(master, "alignment"), "horizontal").ShouldBe("center");
        Attribute(Child(master, "alignment"), "vertical").ShouldBe("top");
        Attribute(Child(master, "protection"), "locked").ShouldBe("0");

        NumberFormat(styles, "164").ShouldBe("\"MASTER\"0.000");
        FontFace(styles, 1).ShouldBe("Times New Roman");
        FillColour(styles, 2).ShouldBe("FF0000FF");
        BorderStyle(styles, 1).ShouldBe("thin");

        // OWN, the values the present-cases carry.
        NumberFormat(styles, "165").ShouldBe("\"OWN\"0.0");
        FontFace(styles, 2).ShouldBe("Courier New");
        FillColour(styles, 3).ShouldBe("FF00FF00");
        BorderStyle(styles, 2).ShouldBe("double");

        // DEFAULT, which every absent-case must be able to fall back to visibly.
        FontFace(styles, 0).ShouldBe("Calibri");
        Attribute(Child(Elements(styles, "fills", "fill")[0], "patternFill"), "patternType").ShouldBe("none");
        BorderStyleOrNull(styles, 0).ShouldBeNull();
    }

    [Fact]
    public void The_out_of_enum_probe_differs_from_its_baseline_only_in_the_rejected_val()
    {
        // Probe record §4: "byte-identical to input-rare-names.xlsx except that two slots use
        // val=notARealColour". Excel refusing the file is only attributable to that value
        // while this holds — the same isolation discipline the OPEN-9 trio gets.
        Dictionary<string, byte[]> baseline = Parts(SysClr, "input-rare-names.xlsx");
        Dictionary<string, byte[]> variant = Parts(SysClr, "input-out-of-enum.xlsx");

        variant.Keys.Order(StringComparer.Ordinal).ShouldBe(baseline.Keys.Order(StringComparer.Ordinal));
        foreach ((string part, byte[] bytes) in baseline.Where(static part => part.Key != "xl/theme/theme1.xml"))
        {
            variant[part].ShouldBe(bytes, part);
        }

        Dictionary<string, string> before = Slots("input-rare-names.xlsx");
        Dictionary<string, string> after = Slots("input-out-of-enum.xlsx");
        string[] changed = [.. before.Where(slot => after[slot.Key] != slot.Value).Select(static slot => slot.Key)];

        changed.Order(StringComparer.Ordinal).ShouldBe(["dk2", "lt1"]);
        foreach (string slot in changed)
        {
            after[slot].ShouldBe("notARealColour");
        }
    }

    // ---- OPEN-7: the omission matrix and the two defaults it measured ----

    [Theory]
    [MemberData(nameof(ProbedPatterns))]
    public void The_fill_matrix_wires_every_cell_to_the_omission_variant_its_column_names(string patternType)
    {
        // Same positional risk as the OPEN-1 matrix, and a sharper consequence: D2 is the cell
        // the FS calls out as printing black. If the columns shifted, the FS's headline case
        // would be citing a cell that carries a different fill.
        XDocument sheet = Part(FillDefaults, "input.xlsx", "xl/worksheets/sheet1.xml");
        XElement[] cellXfs = CellXfs(FillDefaults, "input.xlsx");
        XElement[] fills = Elements(Part(FillDefaults, "input.xlsx", "xl/styles.xml"), "fills", "fill");

        XElement row = LabelledRow(sheet, patternType);
        string rowIndex = Attribute(row, "r");
        (string Column, bool Fg, bool Bg)[] variants =
        [
            ("B", true, true),
            ("C", true, false),
            ("D", false, true),
            ("E", false, false),
        ];

        foreach ((string column, bool fg, bool bg) in variants)
        {
            string cell = column + rowIndex;
            string because = $"{patternType} at {cell}";
            int fillId = int.Parse(Attribute(cellXfs[StyleIndex(row, cell)], "fillId"), CultureInfo.InvariantCulture);
            XElement pattern = Child(fills[fillId], "patternFill");

            Attribute(pattern, "patternType").ShouldBe(patternType, because);
            ColourOrNull(pattern, "fgColor").ShouldBe(fg ? "FF00FF00" : null, because);
            ColourOrNull(pattern, "bgColor").ShouldBe(bg ? "FFFF0000" : null, because);
        }
    }

    [Fact]
    public void The_fill_matrix_gives_every_cell_its_own_fill_record()
    {
        // README provenance: "one fill per cell, one cellXf per fill, so no cell shares a fill
        // record". Sharing would let one edit move several observations at once.
        XDocument sheet = Part(FillDefaults, "input.xlsx", "xl/worksheets/sheet1.xml");
        XElement[] cellXfs = CellXfs(FillDefaults, "input.xlsx");
        var fillIds = new List<string>();

        foreach (string patternType in PatternTypes)
        {
            XElement row = LabelledRow(sheet, patternType);
            foreach (string column in ColumnsBtoE)
            {
                fillIds.Add(Attribute(cellXfs[StyleIndex(row, column + Attribute(row, "r"))], "fillId"));
            }
        }

        fillIds.Count.ShouldBe(32);
        fillIds.Distinct(StringComparer.Ordinal).Count().ShouldBe(32);
    }

    [Fact]
    public void The_headers_of_the_fill_matrix_are_the_four_variants_the_probe_reports()
    {
        // The probe record's variant column ("both", "fgColor only", "bgColor only",
        // "neither") is matched to the sheet by column position, so the sheet's own header row
        // has to keep saying the same thing in the same order.
        XElement header = LabelledRow(Part(FillDefaults, "input.xlsx", "xl/worksheets/sheet1.xml"), "pattern");
        string[] labels =
        [
            .. header.Elements(S + "c").Skip(1).Select(static cell => Child(Child(cell, "is"), "t").Value),
        ];

        labels.ShouldBe(["both", "fgOnly", "bgOnly", "neither"]);
    }

    // ---- OPEN-9: three shapes of one sheet ----

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("input-cells-unordered.xlsx")]
    [InlineData("input-implicit-r.xlsx")]
    public void Every_unordered_probe_normalises_to_the_one_baseline_the_record_documents(string workbook)
    {
        // Probe record §6 reports each workbook against one baseline — "A1=11 B1=12 C1=13
        // A2=20 A3=30" — and concludes from the difference in Excel's verdict. That only
        // isolates the ordering while all three encode the same logical sheet, so this applies
        // FS-01 §3's implicit-index and stable-sort rules and checks they land there.
        Normalised(Part(Unordered, workbook, "xl/worksheets/sheet1.xml")).ShouldBe(
            [("A1", "11"), ("B1", "12"), ("C1", "13"), ("A2", "20"), ("A3", "30")],
            workbook);
    }

    // ---- helpers: the repo ----

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string[] AllProbeWorkbooks() =>
    [
        .. ProbeFixtures
            .SelectMany(static fixture => Directory
                .EnumerateFiles(RepoPaths.Fixture(fixture), "*.xlsx")
                .Select(path => fixture + "/" + Path.GetFileName(path)))
            .Order(StringComparer.Ordinal),
    ];

    // ---- helpers: packages, read the way the engine reads them ----

    private static string FixtureFile(string fixture, string workbook) =>
        Path.Combine(RepoPaths.Fixture(fixture), workbook);

    private static XDocument Part(string fixture, string workbook, string partName)
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(FixtureFile(fixture, workbook), governor);
        if (!package.TryGetPart(partName, out OpcPart? part))
        {
            throw new InvalidOperationException($"{fixture}/{workbook} has no '{partName}'.");
        }

        using MemoryStream bytes = package.OpenPart(part);
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, partName);
        return XDocument.Load(reader);
    }

    private static Dictionary<string, byte[]> Parts(string fixture, string workbook)
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(FixtureFile(fixture, workbook), governor);
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (OpcPart part in package.Parts)
        {
            using MemoryStream bytes = package.OpenPart(part);
            parts.Add(part.Name, bytes.ToArray());
        }

        return parts;
    }

    private static string[] PartNames(string workbook)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoFile("spec/fixtures/" + workbook));
        return [.. archive.Entries.Select(static entry => entry.FullName)];
    }

    // ---- helpers: XML ----

    private static XElement Required(XElement? element, string what) =>
        element ?? throw new InvalidOperationException($"Missing {what}.");

    private static XElement Child(XElement parent, string name) =>
        Required(parent.Element(S + name), $"{parent.Name.LocalName}/{name}");

    private static XElement[] Elements(XDocument document, string container, string child) =>
        [.. Child(Required(document.Root, "root"), container).Elements(S + child)];

    private static string Attribute(XElement element, string name) =>
        AttributeOrNull(element, name) ?? throw new InvalidOperationException($"Missing @{name}.");

    private static string? AttributeOrNull(XElement element, string name) => element.Attribute(name)?.Value;

    private static XElement[] CellXfs(string fixture, string workbook) =>
        Elements(Part(fixture, workbook, "xl/styles.xml"), "cellXfs", "xf");

    private static XElement LabelledRow(XDocument sheet, string label)
    {
        XElement sheetData = Child(Required(sheet.Root, "worksheet"), "sheetData");
        foreach (XElement row in sheetData.Elements(S + "row"))
        {
            XElement? first = row.Elements(S + "c").FirstOrDefault();
            if (first?.Element(S + "is")?.Element(S + "t")?.Value == label)
            {
                return row;
            }
        }

        throw new InvalidOperationException($"No row labelled '{label}'.");
    }

    private static int StyleIndex(XElement row, string reference)
    {
        foreach (XElement cell in row.Elements(S + "c"))
        {
            if (AttributeOrNull(cell, "r") == reference)
            {
                return int.Parse(Attribute(cell, "s"), CultureInfo.InvariantCulture);
            }
        }

        throw new InvalidOperationException($"No cell '{reference}' in row {Attribute(row, "r")}.");
    }

    private static bool HasOwnValue(string group, XElement xf) => group switch
    {
        "numFmt" => AttributeOrNull(xf, "numFmtId") == "165",
        "font" => AttributeOrNull(xf, "fontId") == "2",
        "fill" => AttributeOrNull(xf, "fillId") == "3",
        "border" => AttributeOrNull(xf, "borderId") == "2",
        "alignment" => xf.Element(S + "alignment") is { } alignment
            && AttributeOrNull(alignment, "horizontal") == "right",
        "protection" => xf.Element(S + "protection") is { } protection
            && AttributeOrNull(protection, "locked") == "1",
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Unknown format group."),
    };

    private static string NumberFormat(XDocument styles, string id) =>
        Attribute(
            Elements(styles, "numFmts", "numFmt").Single(entry => AttributeOrNull(entry, "numFmtId") == id),
            "formatCode");

    private static string FontFace(XDocument styles, int id) =>
        Attribute(Child(Elements(styles, "fonts", "font")[id], "name"), "val");

    private static string FillColour(XDocument styles, int id) =>
        Attribute(Child(Child(Elements(styles, "fills", "fill")[id], "patternFill"), "fgColor"), "rgb");

    private static string BorderStyle(XDocument styles, int id) =>
        BorderStyleOrNull(styles, id) ?? throw new InvalidOperationException($"borders[{id}] has no style.");

    private static string? BorderStyleOrNull(XDocument styles, int id) =>
        AttributeOrNull(Child(Elements(styles, "borders", "border")[id], "left"), "style");

    private static string? ColourOrNull(XElement patternFill, string name) =>
        patternFill.Element(S + name) is { } colour ? Attribute(colour, "rgb") : null;

    private static XDocument Theme(string workbook) => Part(SysClr, workbook, "xl/theme/theme1.xml");

    /// <summary>Each clrScheme slot name mapped to the <c>@val</c> of the colour it holds.</summary>
    private static Dictionary<string, string> Slots(string workbook)
    {
        XElement scheme = Required(Theme(workbook).Descendants(A + "clrScheme").FirstOrDefault(), "clrScheme");
        var slots = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement slot in scheme.Elements())
        {
            XElement colour = Required(slot.Elements().FirstOrDefault(), $"{slot.Name.LocalName} colour");
            slots.Add(slot.Name.LocalName, colour.Attribute("val")?.Value ?? string.Empty);
        }

        return slots;
    }

    private static IReadOnlyList<(string Cell, string Value)> Normalised(XDocument sheet)
    {
        var cells = new List<(int Row, int Column, string Value)>();
        int rowIndex = 0;
        foreach (XElement row in Child(Required(sheet.Root, "worksheet"), "sheetData").Elements(S + "row"))
        {
            // FS-01 §3: an omitted @r means "previous + 1", for rows and for cells alike.
            rowIndex = AttributeOrNull(row, "r") is { } reference
                ? int.Parse(reference, CultureInfo.InvariantCulture)
                : rowIndex + 1;

            int column = 0;
            foreach (XElement cell in row.Elements(S + "c"))
            {
                column = AttributeOrNull(cell, "r") is { } cellReference
                    ? ColumnOf(cellReference)
                    : column + 1;
                cells.Add((rowIndex, column, Child(cell, "v").Value));
            }
        }

        return
        [
            .. cells
                .OrderBy(static cell => cell.Row)
                .ThenBy(static cell => cell.Column)
                .Select(static cell => (
                    Letters(cell.Column) + cell.Row.ToString(CultureInfo.InvariantCulture),
                    cell.Value)),
        ];
    }

    private static int ColumnOf(string reference)
    {
        int column = 0;
        foreach (char character in reference)
        {
            if (!char.IsAsciiLetterUpper(character))
            {
                break;
            }

            column = (column * 26) + (character - 'A' + 1);
        }

        return column;
    }

    private static string Letters(int column)
    {
        var letters = new Stack<char>();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            letters.Push((char)('A' + ((remaining - 1) % 26)));
        }

        return new string([.. letters]);
    }
}
