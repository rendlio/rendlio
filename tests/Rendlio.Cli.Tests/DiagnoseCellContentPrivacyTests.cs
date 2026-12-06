using System.IO.Compression;
using System.Text.Json;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5 — a report "must not include cell contents" — asserted on the two surfaces a user
/// actually reads, over the one committed workbook whose cells reach every FS-01 §4.3 branch that
/// holds a cell's own characters at the moment it reports: <c>spec/fixtures/PARSE/cell-types-all/</c>
/// driven through <c>sheets diagnose</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>Rendlio.Ooxml.Tests</c>' <c>WorksheetReaderTests.No_part_of_the_report_carries_a_cells_own_text</c>
/// makes the same statement one layer down, over a synthetic sheet and a report sealed in process.
/// What this class adds is the composition the defect was observed through — the serializer's
/// document and the FS-10 §6 stderr block FS-09 §7 derives from it — over the workbook the report
/// names. A template with no hole is not the same fact as a command that prints no value, and it
/// was the command that was seen leaking.
/// </para>
/// <para>
/// The gap this fills was a specific one, and it is worth naming so it is not reopened.
/// <see cref="CliDiagnoseFixtureTests.No_cell_contents_reach_the_report_or_the_summary"/> already
/// drives <c>diagnose</c> with <c>--report</c> and sweeps both surfaces — but over
/// <c>PARSE/cli-diagnose</c>, whose workbook has no cells at all, and for the markup tokens
/// <c>&lt;v&gt;</c>, <c>sheetData</c> and <c>inlineStr</c> rather than for a value. It was green
/// throughout the period this leak shipped, and no arrangement of it could have been otherwise: a
/// workbook with no cells cannot leak a cell. This class is the same sweep over a workbook that
/// has them.
/// </para>
/// <para>
/// It is one fixture's regression net and not the FS-09 §5 CI sentinel gate: that gate and its
/// <c>PARSE/report-diagnose-privacy</c> fixture stay REPORT-front scope, and this class neither
/// adds a fixture nor sweeps across them.
/// </para>
/// </remarks>
public sealed class DiagnoseCellContentPrivacyTests : IDisposable
{
    private const string Fixture = "PARSE/cell-types-all";

    private static readonly int Warnings = ReportStatus.Warnings.ToExitCode();

    /// <summary>
    /// What the five reporting branches say, verbatim: the code, FS-09 §6's location, and a
    /// sentence that is the rule rather than the reading.
    /// </summary>
    /// <remarks>
    /// The glyph that precedes each line is deliberately not part of the expectation —
    /// <c>SummaryGlyphs</c> picks it from the host's capabilities, and this class is about what the
    /// line says, not how it is decorated. <c>W2010</c> is the control: its value is
    /// <c>c/@t</c>'s attribute token, which is a producer's and stays quoted, so a fix that simply
    /// stripped every value from every message fails here.
    /// </remarks>
    private static readonly (string Code, string Cell, string Message)[] Reported =
    [
        ("W1017", "B1", "Shared-string index out of range; blank used."),
        ("W1018", "O2", "Unknown error literal rendered as text."),
        ("W1019", "I1", "Unparseable numeric value rendered as text."),
        ("W1022", "K1", "ISO date outside date-system range; rendered as text."),
        ("W2010", "L1", "Unknown enum value 'zzz' on c/@t; default used."),
    ];

    /// <summary>
    /// The fixture's cell text that a whole-document sweep can state soundly: each is long enough,
    /// or carries enough non-digits, that the report cannot produce it for a legitimate reason.
    /// </summary>
    /// <remarks>
    /// Four of these are the values the fixed templates used to carry — <c>I1</c>'s, <c>O2</c>'s
    /// and <c>K1</c>'s here, <c>B1</c>'s in <see cref="Ambiguous"/> — and the rest are cells that
    /// are read successfully today. Sweeping those too costs nothing and makes the class a forward
    /// guard: FS-09 §5 forbids publishing a cell's contents, not merely publishing the ones a
    /// branch failed on. <c>inline-text</c> is carried by an <c>is</c> element, which is the half
    /// of §5's sentence a <c>v</c>-only sweep would miss.
    /// </remarks>
    private static readonly string[] Distinctive =
    [
        "not-a-number",
        "#WHAT!",
        "1899-12-31",
        "2026-03-05T06:00:00",
        "shared-zero",
        "cached-string",
        "inline-text",
        "-1.25E+2",
    ];

    /// <summary>
    /// FS-01 §4.3's fourteen error literals, which row 2 carries and which are cell contents like
    /// any other value.
    /// </summary>
    /// <remarks>
    /// Nothing quotes them today — <c>W1018</c> fires only for a literal outside this set. They are
    /// swept anyway, because the rule is about where the characters came from and not about
    /// whether the engine recognised them.
    /// </remarks>
    private static readonly string[] ErrorLiterals =
    [
        "#NULL!", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?", "#NUM!", "#N/A",
        "#GETTING_DATA", "#SPILL!", "#CALC!", "#FIELD!", "#CONNECT!", "#BLOCKED!", "#PYTHON!",
    ];

    /// <summary>
    /// The fixture's remaining cell text, which only the message-and-detail sweep can state.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both are too short to search a whole document for, and the reason is measurable rather than
    /// theoretical. <c>99</c> is <c>B1</c>'s <c>v</c> and the value <c>W1017</c> used to quote —
    /// and it occurs in this input's own <c>input.sha256</c>, which is 64 arbitrary hex digits the
    /// report is required to carry. <c>42.5</c> is <c>G1</c>'s, and <c>timings</c> are fractional
    /// doubles, so a run taking 142.5 ms would produce those characters honestly.
    /// </para>
    /// <para>
    /// So they are swept over <c>message</c> and <c>detail</c> instead — which is no weaker than it
    /// looks, because those two are exactly the nouns FS-09 §5's sentence uses: "<c>detail</c>
    /// strings and <c>message</c> templates are static text + counts + locations, plus the markup
    /// tokens a producer wrote". What the
    /// narrower sweep gives up is a leak through some third field, and
    /// <see cref="Distinctive"/> covers that channel with the values that can state it.
    /// </para>
    /// </remarks>
    private static readonly string[] Ambiguous = ["99", "42.5"];

    /// <summary>The fixture's parts that carry cell text: the sheet, and the table it points into.</summary>
    private static readonly string[] CellBearingParts =
        ["xl/worksheets/sheet1.xml", "xl/sharedStrings.xml"];

    private readonly string _scratch;
    private readonly string _input;

    public DiagnoseCellContentPrivacyTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-diagnose-privacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);

        // Copied, so the report and the headline name `input.xlsx` rather than a path inside the
        // checkout, and so nothing this class writes lands in the working tree.
        _input = Path.Combine(_scratch, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput(Fixture), _input);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Fact]
    public void The_summary_and_the_report_name_the_loss_and_the_cell_but_never_the_cells_text()
    {
        string reportPath = Path.Combine(_scratch, "report.json");
        var run = CliRun.Of("sheets", "diagnose", _input, "--report", reportPath);

        run.ExitCode.ShouldBe(Warnings);

        // Not vacuous, asserted before the sweep: all five branches fired, each at the cell the
        // fixture's README names. Without this the sweep below would pass just as well on a build
        // that stopped reporting these cells at all, or on a fixture edited so they no longer
        // reach the branches — which is the way a privacy sweep quietly stops being one.
        string report = File.ReadAllText(reportPath);
        foreach ((string code, string cell, string message) in Reported)
        {
            run.Diagnostics.ShouldContain(
                $"{code} [Types!{cell}] {message}",
                Case.Sensitive,
                $"FS-10 §6 prints one line per warning, and {code}'s says what was lost and where.");

            report.ShouldContain($"\"{code}\"", Case.Sensitive, $"{code} is in the report too.");
        }

        // The document the user receives and the block they read on the way past, swept whole.
        foreach (string value in (string[])[.. Distinctive, .. ErrorLiterals])
        {
            report.ShouldNotContain(value, Case.Sensitive);
            run.Diagnostics.ShouldNotContain(value, Case.Sensitive);
        }

        // The two the whole-document read cannot state, over FS-09 §5's own two nouns.
        foreach (string published in MessagesAndDetails(report))
        {
            foreach (string value in Ambiguous)
            {
                published.ShouldNotContain(value, Case.Sensitive);
            }
        }

        // And the control, so that dropping every value everywhere cannot pass as this fix: an
        // attribute's token is a producer's and is still quoted, in both surfaces.
        report.ShouldContain("zzz", Case.Sensitive, "c/@t's value is markup, which FS-09 §5 permits.");
        run.Diagnostics.ShouldContain("zzz", Case.Sensitive);
    }

    [Fact]
    public void Every_value_this_class_sweeps_for_is_still_a_value_the_fixture_carries()
    {
        // The guard on the guard. Every string above is a transcription of this workbook's
        // contents, and a transcription rots silently in the one direction that matters: regenerate
        // the fixture with `not-a-number` spelled differently and the sweep above still passes,
        // having stopped searching for anything. Reading the workbook's own parts is what keeps the
        // list answerable to the bytes rather than to a README.
        string carried = FixtureCellText();

        foreach (string value in (string[])[.. Distinctive, .. ErrorLiterals, .. Ambiguous])
        {
            carried.ShouldContain(
                value,
                Case.Sensitive,
                $"'{value}' is swept for as one of this fixture's cell values; it is no longer in "
                + "its sheet or its shared strings, so the sweep that names it is now searching "
                + "for nothing.");
        }
    }

    /// <summary>Every <c>message</c> and every <c>detail</c> the report publishes.</summary>
    /// <param name="report">The report document.</param>
    /// <returns>The strings FS-09 §5 constrains by name.</returns>
    private static string[] MessagesAndDetails(string report)
    {
        using var document = JsonDocument.Parse(report);
        JsonElement root = document.RootElement;

        string[] published =
        [
            .. root.GetProperty("warnings").EnumerateArray()
                .Select(static warning => warning.GetProperty("message").GetString())
                .OfType<string>(),
            .. root.GetProperty("features").EnumerateArray()
                .Select(static entry =>
                    entry.TryGetProperty("detail", out JsonElement detail) ? detail.GetString() : null)
                .OfType<string>(),
        ];

        // A sweep over an empty list states nothing, and this report has both kinds.
        published.ShouldNotBeEmpty();
        return published;
    }

    /// <summary>The fixture's cell-bearing parts, as text.</summary>
    /// <returns>The sheet and the shared-string table, concatenated.</returns>
    /// <remarks>
    /// Read from the committed <c>.xlsx</c> rather than from the copy in the scratch directory, so
    /// this stays a statement about what is in the repository.
    /// </remarks>
    private static string FixtureCellText()
    {
        using ZipArchive package = ZipFile.OpenRead(CliTestPaths.FixtureInput(Fixture));

        return string.Join(
            '\n',
            CellBearingParts.Select(part =>
            {
                ZipArchiveEntry entry = package.GetEntry(part)
                    ?? throw new InvalidOperationException($"{Fixture} has no {part}.");

                using var reader = new StreamReader(entry.Open());
                return reader.ReadToEnd();
            }));
    }
}
