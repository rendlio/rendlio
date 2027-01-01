using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// A link between two parts whose <c>Target</c> is empty costs the page what it led to, and never the workbook
/// (FS-01 §1.4 and §4.11).
/// </summary>
public sealed class EmptyLinkConversionTests
{
    private const string TwoTables = "STY/table-style-filled";

    /// <summary>
    /// One of the two tables of a sheet loses its link. Every text stays where it is, the other table keeps its look, and
    /// the page is the one that a link to a part that is not in the file gives.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_table_whose_link_is_empty_costs_its_own_look_and_nothing_else(bool external)
    {
        string input = Path.Combine(RepoPaths.Fixture(TwoTables), "input.xlsx");
        Link link = LinksOf(input).First(static link => link.Kind == "table");
        using var folder = new OutputDirectory();
        string empty = folder.PathTo("empty.xlsx");
        string missing = folder.PathTo("missing.xlsx");
        link.WriteWith(string.Empty, external, empty);
        link.WriteWith("../tables/none.xml", external: false, missing);

        using ConversionRunResult sound = ConversionRun.Run(emitIr: true, path: input);
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: empty);
        using ConversionRunResult other = ConversionRun.Run(emitIr: true, path: missing);

        run.Outcome.Failure.ShouldBeNull();
        run.Output.FileNames().ShouldBe([ConversionRun.IrName, ConversionRun.DocumentName], ignoreOrder: true);
        (sound.Outcome.ExitCode, run.Outcome.ExitCode, Diagnose(empty)).ShouldBe((0, 2, 2));
        Texts(run).ShouldNotBeEmpty();
        Texts(run).ShouldBe(Texts(sound));
        DisplayList(run).ShouldBe(DisplayList(other));
        Fills(run).ShouldBeInRange(1, Fills(sound) - 1, "the other table alone has its fills");

        string place = "xl/worksheets/sheet1.xml#" + link.Id;
        ReportWarning warning = run.Report.Warnings
            .Where(static warning => warning.Code == ParseWarnings.TableFormattingNotApplied).ShouldHaveSingleItem();
        warning.Message.ShouldBe($"Table formatting on '{place}' not applied.");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe(place);
        run.Report.Features
            .Where(static entry => entry.Id == Features.F_PARSE_Tables && entry.Status == FeatureStatus.Unsupported)
            .ShouldHaveSingleItem()
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(place);
    }

    /// <summary>
    /// Every kind of link that our test workbooks have, each emptied once in the smallest workbook that has it. Exit 5
    /// says "this is a bug in Rendlio Sheets", and a damaged file is none.
    /// </summary>
    [Fact]
    public void No_empty_link_of_any_kind_ends_as_a_bug()
    {
        var kinds = new Dictionary<string, Link>(StringComparer.Ordinal);
        foreach (string input in Directory
            .EnumerateFiles(Path.Combine(RepoPaths.Root, "spec", "fixtures"), "input.xlsx", SearchOption.AllDirectories)
            .OrderBy(static path => new FileInfo(path).Length).ThenBy(static path => path, StringComparer.Ordinal))
        {
            foreach (Link link in LinksOf(input))
            {
                kinds.TryAdd(link.From + " -> " + link.Kind, link);
            }
        }

        kinds.Keys.ShouldContain("xl/worksheets/sheet.xml -> table");
        kinds.Count.ShouldBeGreaterThan(50, "the test workbooks had 60 kinds of links on 1 January 2027");

        using var folder = new OutputDirectory();
        string empty = folder.PathTo("empty.xlsx");
        var bugs = new List<string>();
        foreach ((string kind, Link link) in kinds)
        {
            link.WriteWith(string.Empty, link.External, empty);
            using ConversionRunResult run = ConversionRun.Run(path: empty);
            int diagnosed = Diagnose(empty);
            if (run.Outcome.ExitCode > 3 || diagnosed > 3)
            {
                bugs.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{kind} in {link.Workbook}: convert {run.Outcome.ExitCode}, diagnose {diagnosed}"));
            }
        }

        bugs.ShouldBeEmpty();
    }

    private static int Diagnose(string input) => ConversionEngine.Convert(
        ConversionRun.Request(input, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
        WorkbookInspection.ForFile(input, RecalcEngineSources.None),
        static _ => { }).ExitCode;

    private static DocumentIr Ir(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

    private static List<(string, double, double)> Texts(ConversionRunResult run) =>
    [
        .. Ir(run).Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()
            .Select(static op => (op.Unicode, op.XPt, op.YBaselinePt)),
    ];

    private static int Fills(ConversionRunResult run) =>
        Ir(run).Pages.SelectMany(static page => page.Ops).OfType<IrFillRectOp>().Count();

    /// <summary>The display list of a run: all of it but "meta", where the checksum of the input stands.</summary>
    private static string DisplayList(ConversionRunResult run)
    {
        JsonObject ir = JsonNode.Parse(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)))!.AsObject();
        ir.Remove("meta").ShouldBeTrue();
        return ir.ToJsonString();
    }

    /// <summary>Every link of a workbook, or none where the file is no ZIP.</summary>
    private static List<Link> LinksOf(string workbook)
    {
        var links = new List<Link>();
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(workbook);
            foreach (ZipArchiveEntry entry in archive.Entries
                .Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
            {
                using Stream content = entry.Open();
                links.AddRange(XDocument.Load(content).Root!.Elements().Select(one => new Link(
                    workbook,
                    entry.FullName,
                    (string)one.Attribute("Id")!,
                    ((string)one.Attribute("Type")!).Split('/')[^1],
                    (string?)one.Attribute("TargetMode") == "External")));
            }
        }
        catch (InvalidDataException)
        {
            // Encrypted, or an .xls under this name.
        }

        return links;
    }

    /// <param name="Workbook">The file.</param>
    /// <param name="Rels">The part that the link stands in.</param>
    /// <param name="Id">Its id there.</param>
    /// <param name="Kind">The last word of its type.</param>
    /// <param name="External">Whether it leads out of the file.</param>
    private sealed record Link(string Workbook, string Rels, string Id, string Kind, bool External)
    {
        /// <summary>The part that the link leads from, without the numbers in its name.</summary>
        internal string From => string.Concat(Rels
            .Replace("_rels/", string.Empty, StringComparison.Ordinal)[..^".rels".Length]
            .Where(static letter => !char.IsAsciiDigit(letter)));

        /// <summary>Writes the workbook again with this one link leading elsewhere.</summary>
        internal void WriteWith(string target, bool external, string path)
        {
            using ZipArchive source = ZipFile.OpenRead(Workbook);
            using FileStream file = File.Create(path);
            using var copy = new ZipArchive(file, ZipArchiveMode.Create);
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using Stream from = entry.Open();
                using Stream to = copy.CreateEntry(entry.FullName, CompressionLevel.Fastest).Open();
                if (entry.FullName != Rels)
                {
                    from.CopyTo(to);
                    continue;
                }

                var links = XDocument.Load(from);
                XElement one = links.Root!.Elements().Single(link => (string?)link.Attribute("Id") == Id);
                one.SetAttributeValue("Target", target);
                one.SetAttributeValue("TargetMode", external ? "External" : null);
                links.Save(to);
            }
        }
    }
}
