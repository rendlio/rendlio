using System.Reflection;
using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// FS-09 §3 and §5 — the convert/diagnose split, and the rule that a diagnose report carries
/// no cell contents. The leak tests here enumerate the report's caller-supplied-text surface
/// channel by channel; the corpus-level leak test over real workbooks belongs to the harness
/// (FS-13), because only a parser can put actual cell text anywhere near this code.
/// </summary>
public sealed class DiagnoseAndPrivacyTests
{
    [Fact]
    public void Convert_mode_lists_only_deviations()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Convert));

        report.Features.Select(static f => f.Status).ShouldNotContain(FeatureStatus.Rendered);
        report.Features.Select(static f => f.Status).ShouldBe(
            [FeatureStatus.Approximated, FeatureStatus.Unsupported, FeatureStatus.Skipped],
            ignoreOrder: true);
    }

    [Fact]
    public void Diagnose_mode_lists_rendered_entries_too()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Diagnose));

        report.Features.Count.ShouldBe(4);
        report.Features.Select(static f => f.Status).ShouldContain(FeatureStatus.Rendered);
    }

    [Fact]
    public void A_diagnose_report_reports_no_pages()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Diagnose, pageCount: 0));

        report.PageCount.ShouldBe(0);
        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(report));
        document.RootElement.GetProperty("pages").GetProperty("count").GetInt32().ShouldBe(0);
    }

    /// <summary>
    /// Every channel through which caller-supplied text can reach a diagnose report, and
    /// whether it surfaces. A channel marked <c>Surfaces: false</c> would be a leak if its
    /// sentinel ever appeared; a channel marked <c>true</c> is structure the schema requires
    /// (a sheet name, an A1 reference, a drawing id, the input file name) and is not cell
    /// content. The point of the table is that the list is exhaustive — see
    /// <see cref="The_report_types_expose_no_text_channel_this_test_does_not_classify"/>.
    /// </summary>
    public static TheoryData<string, bool, string> TextChannels() => new()
    {
        { "sheet-name", true, "sheets[].name — the workbook's own sheet name, required by the schema" },
        { "cell-ref", true, "features[].locations[].ref — an A1 reference, not the cell's value" },
        { "object-id", true, "features[].locations[].objectId — a drawing part id" },
        { "file-name", true, "input.fileName — the caller's own path, omitted for stdin" },
        { "feature-detail", true, "features[].detail — static text the FS module wrote, never a value" },
        { "warning-arg", true, "warnings[].message — a template argument, e.g. a font family" },
        { "option-value", true, "options — the canonicalized echo of the caller's own flags" },
        { "sheet-output", true, "sheets[].output — the file name a --split-sheets run wrote that sheet as, which is built from the caller's own input stem and the workbook's own sheet name" },
    };

    [Theory]
    [MemberData(nameof(TextChannels))]
    public void Each_text_channel_surfaces_only_where_the_schema_says_it_should(
        string channel,
        bool surfaces,
        string why)
    {
        const string Sentinel = "ACME-CONFIDENTIAL-4711";

        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry(Text(channel, "sheet-name", Sentinel, "Summary"), 0, Printed: true)
        {
            Output = Text(channel, "sheet-output", Sentinel, "invoice-00-Summary.pdf"),
        });
        builder.Add(
            Features.F_CHT_Stacked,
            FeatureStatus.Unsupported,
            ReportLocation.ForCell("Summary", Text(channel, "cell-ref", Sentinel, "B7")),
            Text(channel, "feature-detail", Sentinel, "Stacked bar charts are not yet rendered."));
        builder.Add(
            Features.F_PARSE_Macros,
            FeatureStatus.Skipped,
            ReportLocation.ForObject("Summary", Text(channel, "object-id", Sentinel, "vbaProject")));
        builder.Warn("W5001", WarningSeverity.Warn, [Text(channel, "warning-arg", Sentinel, "Aptos Narrow"), "Carlito"]);

        var options = new System.Text.Json.Nodes.JsonObject
        {
            ["out"] = Text(channel, "option-value", Sentinel, "invoice.pdf"),
        };

        string json = CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope(
            ReportMode.Diagnose,
            fileName: Text(channel, "file-name", Sentinel, "invoice.xlsx"),
            pageCount: 0,
            options: options)));

        json.Contains(Sentinel, StringComparison.Ordinal).ShouldBe(
            surfaces,
            $"channel '{channel}' ({why}) should{(surfaces ? string.Empty : " not")} reach the report");
    }

    [Fact]
    public void No_channel_carries_a_cell_value_because_no_api_accepts_one()
    {
        // The positive claim behind FS-09 §5: there is no member anywhere on the accumulator or
        // the envelope that takes a cell's value. Everything a caller can pass is a name, a
        // reference, an id, a count, or FS-module-authored static text — all classified above.
        IEnumerable<string> builderParameters = typeof(ReportBuilder)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(static m => m.GetParameters())
            .Select(static p => p.Name!);

        builderParameters.ShouldBe(
            ["featureId", "status", "location", "detail", "code", "severity", "messageArgs", "location", "sheet", "substitution", "family", "envelope"],
            ignoreOrder: true);
    }

    [Fact]
    public void The_report_types_expose_no_text_channel_this_test_does_not_classify()
    {
        // Guards the theory table above: a new string-typed member on any serialized report
        // type is a new place text can surface, and must be classified before it ships.
        Type[] reportTypes =
        [
            typeof(CompatibilityReport), typeof(EngineInfo), typeof(InputInfo), typeof(SheetEntry),
            typeof(FeatureEntry), typeof(FontSubstitution), typeof(FontReport), typeof(FormulaReport),
            typeof(ReportWarning), typeof(ReportLocation), typeof(ConversionResult), typeof(Timings),
        ];

        string[] textMembers = [.. reportTypes
            .SelectMany(static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static p => p.PropertyType == typeof(string))
                .Select(p => $"{p.DeclaringType!.Name}.{p.Name}"))
            .Order(StringComparer.Ordinal)];

        textMembers.ShouldBe(
        [
            "EngineInfo.ReleaseDate",
            "EngineInfo.Version",
            "FeatureEntry.Detail",
            "FeatureEntry.Id",
            "FontSubstitution.Requested",
            "FontSubstitution.Used",
            "InputInfo.FileName",
            "InputInfo.Sha256",
            "ReportLocation.ObjectId",
            "ReportLocation.Ref",
            "ReportLocation.Sheet",
            "ReportWarning.Code",
            "ReportWarning.Message",
            "SheetEntry.Name",
            "SheetEntry.Output",
        ]);
    }

    [Fact]
    public void Warning_text_is_built_from_a_template_so_a_value_cannot_be_smuggled_into_it()
    {
        // A stage cannot pass a message: only a code plus arguments. The wording is the FS
        // module's, which is what keeps §5's "static text + counts + locations" true.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W1011", WarningSeverity.Info, []);

        builder.Build(ReportFactory.Envelope(ReportMode.Diagnose)).Warnings
            .ShouldHaveSingleItem().Message.ShouldBe("External links are not followed.");
    }

    private static string Text(string channel, string thisChannel, string sentinel, string ordinary) =>
        string.Equals(channel, thisChannel, StringComparison.Ordinal) ? sentinel : ordinary;

    private static ReportBuilder Populated()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_CF_TimePeriod, FeatureStatus.Approximated, ReportLocation.ForSheet("S"), "documented");
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_PARSE_ReportEmit, FeatureStatus.Rendered, ReportLocation.ForSheet("S"));
        return builder;
    }
}
