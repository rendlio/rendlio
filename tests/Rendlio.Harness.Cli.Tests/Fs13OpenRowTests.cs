namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13's Open-decisions ids, and the citations that resolve against them.
/// </summary>
/// <remarks>
/// <para>An <c>OPEN-n</c> id is a published cross-reference, and one of them is <em>printed</em>: the
/// rejection an operator reads when a candidate holds a part no parser can read ends with the id of
/// the row that decided its fate. A citation resolving to somebody else's row sends that reader to a
/// decision about something else, and nothing in this repo would notice — no gate enumerates
/// Open-row ids, and the id is a plain string on both sides of the reference.</para>
/// <para><strong>The failure is not hypothetical.</strong> Two branches amending one FS module both
/// take the next free number, and the merge that brings them together is silent about the collision:
/// both rows are real, and keeping both is the natural resolution. FS-12's table paid for that four
/// times before <c>Fs12RatioContractTests</c> pinned uniqueness there, and this module's three newest
/// rows were renumbered by hand across seventeen sites during this change for the same reason.
/// Uniqueness is one half of the invariant. The other half is that a citation names the decision the
/// code implements, which is what a renumber gets silently wrong and what uniqueness alone cannot
/// see — the id a stale citation lands on exists, it just belongs to someone else.</para>
/// <para>Read as text rather than through a markdown parser, for the reason <see cref="HrnTableTests"/>
/// gives. The rows are not split into cells either: one of them escapes a pipe inside its prose, so
/// a cell count is a property of the wording rather than of the table.</para>
/// </remarks>
public sealed class Fs13OpenRowTests
{
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string Tool = "tests/Rendlio.Harness.Cli";
    private const string Suite = "tests/Rendlio.Harness.Cli.Tests";
    private const string Pipeline = "tests/Rendlio.Harness.Pipeline";
    private const string Runner = "tests/Rendlio.Harness.OracleRunner";
    private const string Marker = "OPEN-";
    private const string MalformedPart = "not well-formed XML";

    /// <summary>
    /// Every Open row this tool implements: the id, a phrase out of the decision that row states, and
    /// one file that cites it.
    /// </summary>
    private static readonly (string Id, string Subject, string CitingFile)[] Implemented =
    [
        ("OPEN-2", "Excel update channel pin", "OracleBaseline.cs"),
        ("OPEN-4", "chart/CF structural adjudication", "ScoreRun.cs"),
        ("OPEN-5", "storage hardening", "ConfidentialIsolation.cs"),
        ("OPEN-6", "EULA benchmark-clause clearance", "CompetitorRun.cs"),
        ("OPEN-9", "is present and workbook.xlsx is not", "CorpusValidator.cs"),
        ("OPEN-10", "declared sizeClass agrees with the workbook", "CorpusValidator.cs"),
        ("OPEN-11", "Where source.permissionRef resolves", "CorpusValidator.cs"),
        ("OPEN-13", MalformedPart, "HostileFileScreen.cs"),
        ("OPEN-14", "The grammar of the operator staging tree's NOTES.md", "StagingNotes.cs"),
        ("OPEN-15", "appearing in a public CI log", "ConfidentialIsolation.cs"),
        ("OPEN-16", "nowhere to be exported to", "README.md"),
        ("OPEN-24", "a page step 4 could not measure", "README.md"),
        ("OPEN-26", "carries mc:AlternateContent", "WorkbookProbeReader.cs"),
        ("OPEN-28", "Which directory a second engine's run writes into", "CompetitorRun.cs"),
        ("OPEN-29", "scope of the release under test", "README.md"),
        ("OPEN-30", "establishes that a font was substituted", "README.md"),
        ("OPEN-31", "is an independent disjunct or an example of a band letter worsening", "NightlyGate.cs"),
        ("OPEN-32", "Which engine version's runs §5 aggregates", "ExportBenchmarksRun.cs"),
        ("OPEN-34", "Where a confidential band baseline lives", "NightlyRun.cs"),
        ("OPEN-35", "How large the locale bias of a §1.8 battery score is", "BatteryRun.cs"),
        ("OPEN-36", "cannot rasterise for its size", "ScoreRun.cs"),
        ("OPEN-37", "How long a scoring run gives one corpus file", "ScoreRun.cs"),
        ("OPEN-38", "battery and §2.4's rebaseline carry §3's per-file budget", "BatteryRun.cs"),
    ];

    /// <summary>
    /// The same pinning for the Open rows implemented in <c>tests/Rendlio.Harness.Pipeline</c>, which
    /// the census above does not scan.
    /// </summary>
    /// <remarks>
    /// <para><strong>Why a second list rather than a wider scan.</strong> <see cref="CensusFiles"/>
    /// covers the files whose citations an operator or a maintainer follows, and the equality
    /// assertion over it — every <c>OPEN-n</c> cited under <see cref="Tool"/> is pinned here — is
    /// what makes a new citation an entry in the same change. The pipeline project cites seventeen of
    /// FS-13's rows as this is written, most of them decisions other fronts took and none of them printed to an
    /// operator, so folding it into that equality would put this suite in the way of every one of
    /// those fronts for no guarantee it does not already have.</para>
    /// <para>What is worth having there is the half uniqueness cannot see, for the rows <em>this</em>
    /// front owns: <c>OPEN-25</c>, <c>OPEN-27</c>, <c>OPEN-33</c> and <c>OPEN-36</c> were each appended
    /// at the end of the table, which is where a concurrent front appends too and so where a renumber is likeliest
    /// to land — as one since has, and the row it moved was the newcomer's, now <c>OPEN-28</c> in the
    /// census above. They get the subject pin below and no equality —
    /// so a pipeline-side citation of somebody else's row is out of scope here and stays out, which
    /// is the trade, stated rather than left to be discovered.</para>
    /// </remarks>
    private static readonly (string Id, string Subject, string CitingFile)[] PipelineImplemented =
    [
        ("OPEN-25", "blocks whose @sqref names the same rectangle", "WorkbookProbes.cs"),
        ("OPEN-27", "clips a CF range to the grid metrics it was given", "WorkbookProbes.cs"),
        ("OPEN-33", "answers for a worksheet it did not export", "SheetPageCounts.cs"),
        ("OPEN-36", "cannot rasterise for its size", "PdfRaster.cs"),
    ];

    /// <summary>
    /// The same again for <c>tests/Rendlio.Harness.OracleRunner</c>, which the census also does not
    /// scan.
    /// </summary>
    /// <remarks>
    /// One row as this is written, and it arrived with the project's first Open citation at all
    /// (RE-1487). Same trade as the pipeline list above and for the same reason: the equality scan
    /// stays on <see cref="Tool"/>, and what a citation outside it gets is the half uniqueness
    /// cannot see — that the row it lands on is about what the code does. This row is one of the
    /// appended-at-the-end kind, so it is exactly the kind a concurrent front renumbers.
    /// </remarks>
    private static readonly (string Id, string Subject, string CitingFile)[] RunnerImplemented =
    [
        ("OPEN-39", "mean the instance is gone", "RigLoss.cs"),
    ];

    /// <summary>One row of FS-13's Open-decisions table.</summary>
    /// <param name="Id">The <c>OPEN-n</c> id in its first cell.</param>
    /// <param name="Text">The whole row, backticks stripped, so a phrase matches it as prose.</param>
    private sealed record OpenRow(string Id, string Text);

    /// <summary>One <c>OPEN-n</c> occurrence.</summary>
    /// <param name="Origin">The repo-relative file it is in, or a label when it is not in a file.</param>
    /// <param name="Id">The id cited.</param>
    /// <param name="Module">The FS module the citation names, or null when it names none.</param>
    private sealed record Citation(string Origin, string Id, string? Module);

    /// <summary>The rows above, one per theory case.</summary>
    public static TheoryData<string, string, string> ImplementedRows => Rows(Implemented);

    /// <summary>The pipeline's rows, one per theory case.</summary>
    public static TheoryData<string, string, string> PipelineImplementedRows => Rows(PipelineImplemented);

    /// <summary>The export runner's rows, one per theory case.</summary>
    public static TheoryData<string, string, string> RunnerImplementedRows => Rows(RunnerImplemented);

    [Fact]
    public void The_open_decision_ids_are_distinct()
    {
        List<OpenRow> rows = OpenRows();

        // Self-check first: a heading rename or a change to the row grammar would otherwise leave the
        // assertion below asserting nothing, which is the shape a census fails in silently.
        rows.Count.ShouldBeGreaterThanOrEqualTo(
            15,
            $"{Fs13} declared 15 Open rows when this was written. Fewer means the table was not found.");

        string[] duplicated =
        [
            .. rows
                .GroupBy(row => row.Id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .Order(StringComparer.Ordinal),
        ];

        duplicated.ShouldBeEmpty(
            "Two decisions wearing one id is a citation that silently redirects. The number alone is "
                + "not the fix: renumber the newer row and sweep every site that cites it, including "
                + "the runtime strings.");
    }

    [Fact]
    public void Every_open_id_the_harness_cites_is_a_row_fs13_declares()
    {
        var declared = new HashSet<string>(OpenRows().Select(row => row.Id), StringComparer.Ordinal);
        List<Citation> citations = [.. CensusFiles().SelectMany(Scan)];

        // Positive control. A scan that matched nothing would pass every assertion below, and the
        // wrappers it strips — `OPEN-11` in markdown, <c>OPEN-11</c> in an XML doc comment — are the
        // shapes most of these citations wear.
        citations.Count.ShouldBeGreaterThanOrEqualTo(30, "the citation scan found almost nothing");
        citations.Select(citation => citation.Origin).Distinct(StringComparer.Ordinal).Count()
            .ShouldBeGreaterThanOrEqualTo(8, "the citation scan read almost no files");

        // A citation naming another module would be resolved against FS-13's table below. There is no
        // such citation today: this tool is FS-13's, and every Open row it names is FS-13's.
        string[] foreign =
        [
            .. citations
                .Where(citation => citation.Module is not null
                    && !string.Equals(citation.Module, "FS-13", StringComparison.Ordinal))
                .Select(citation => citation.Origin + ": " + citation.Module + " " + citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        foreign.ShouldBeEmpty(
            "A cross-module Open citation would be resolved against FS-13's table here and pass while "
                + "naming a row in another module. Teach this census which table to read before "
                + "writing one.");

        string[] undeclared =
        [
            .. citations
                .Where(citation => !declared.Contains(citation.Id))
                .Select(citation => citation.Origin + ": " + citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        undeclared.ShouldBeEmpty($"citations of rows {Fs13} does not declare");

        // The tool's own citations are the ones an operator follows, so each carries a subject pin in
        // ImplementedRows. A new one is an entry there in the same change — the route HRN codes take
        // into Hrn.All, and for the same reason: an id says nothing about what it points at.
        //
        // Scope: `Tool` alone, and deliberately. Open rows implemented elsewhere get no equality
        // here; the four this front owns in `tests/Rendlio.Harness.Pipeline` get the subject half
        // through PipelineImplemented, whose remarks say why the scan is not simply widened.
        string[] cited =
        [
            .. citations
                .Where(citation => citation.Origin.StartsWith(Tool + "/", StringComparison.Ordinal))
                .Select(citation => citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        cited.ShouldBe(
            Implemented.Select(row => row.Id).Order(StringComparer.Ordinal),
            ignoreOrder: false,
            customMessage: "the Open rows " + Tool + " cites are not the ones pinned to a subject");
    }

    [Theory]
    [MemberData(nameof(ImplementedRows))]
    public void The_row_a_citation_resolves_to_states_the_decision_the_code_implements(
        string id,
        string subject,
        string citingFile) => TheRowStatesTheDecision(Tool, id, subject, citingFile);

    [Theory]
    [MemberData(nameof(PipelineImplementedRows))]
    public void The_row_a_pipeline_citation_resolves_to_states_the_decision_that_code_implements(
        string id,
        string subject,
        string citingFile) => TheRowStatesTheDecision(Pipeline, id, subject, citingFile);

    [Theory]
    [MemberData(nameof(RunnerImplementedRows))]
    public void The_row_a_runner_citation_resolves_to_states_the_decision_that_code_implements(
        string id,
        string subject,
        string citingFile) => TheRowStatesTheDecision(Runner, id, subject, citingFile);

    /// <summary>The subject pin, for one project's citation of one row.</summary>
    /// <param name="project">The repo-relative project directory the citing file is under.</param>
    /// <param name="id">The <c>OPEN-n</c> cited.</param>
    /// <param name="subject">A phrase out of the decision that row states.</param>
    /// <param name="citingFile">The file, relative to <paramref name="project"/>.</param>
    private static void TheRowStatesTheDecision(
        string project,
        string id,
        string subject,
        string citingFile)
    {
        List<OpenRow> rows = OpenRows();

        // The subject names exactly one row, so the pairing below is decided by what the row says
        // rather than by the number both sides happen to hold. A collision that took this id would
        // leave the subject on the other row and redden here.
        rows.Count(row => row.Text.Contains(subject, StringComparison.Ordinal)).ShouldBe(
            1,
            $"'{subject}' should name exactly one row of {Fs13}");

        Row(rows, id).Text.Contains(subject, StringComparison.Ordinal).ShouldBeTrue(
            $"{id} is cited by {project}/{citingFile} for a decision about '{subject}', and that is "
                + "not what the row it resolves to says.");

        // And the file still cites it: a renumber that swept the FS and missed the code would satisfy
        // the half above on its own.
        Scan(project + "/" + citingFile).Select(citation => citation.Id)
            .ShouldContain(id, $"{citingFile} no longer cites {id}");
    }

    [Fact]
    public void The_id_the_screen_prints_resolves_to_the_row_about_a_part_that_is_not_well_formed()
    {
        // The one citation that leaves the repo. IntakeTests pins the literal an operator is shown;
        // this pins what that literal resolves to, and it takes the id out of the message the tool
        // actually wrote rather than from a constant sitting beside it.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(
            "PUB-0001",
            HostileFileFactory.BuildWithSheet("<worksheet><sheetData>"));

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);

        string[] rejections =
        [
            .. run.Stdout.Split('\n').Where(line => line.StartsWith("reject ", StringComparison.Ordinal)),
        ];

        rejections.Length.ShouldBe(1, run.Stdout);

        string[] cited =
        [
            .. Citations(rejections[0], "the rejection")
                .Select(citation => citation.Id)
                .Distinct(StringComparer.Ordinal),
        ];

        cited.Length.ShouldBe(1, "the rejection cites exactly one Open row: " + rejections[0]);
        Row(OpenRows(), cited[0]).Text.Contains(MalformedPart, StringComparison.Ordinal).ShouldBeTrue(
            "the row an operator is sent to by: " + rejections[0]);
    }

    /// <summary>One pin list as theory cases.</summary>
    /// <param name="pins">The list.</param>
    /// <returns>One case per pin.</returns>
    private static TheoryData<string, string, string> Rows(
        (string Id, string Subject, string CitingFile)[] pins)
    {
        var data = new TheoryData<string, string, string>();
        foreach ((string id, string subject, string citingFile) in pins)
        {
            data.Add(id, subject, citingFile);
        }

        return data;
    }

    private static OpenRow Row(List<OpenRow> rows, string id) =>
        rows.SingleOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Fs13} has no {id} row.");

    /// <summary>The rows of FS-13's <c>## Open decisions</c> table, in document order.</summary>
    private static List<OpenRow> OpenRows()
    {
        string[] lines = Read(Fs13).Split('\n');

        int start = Array.FindIndex(
            lines,
            line => line.StartsWith("## Open decisions", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, $"{Fs13} has no '## Open decisions' heading.");

        var rows = new List<OpenRow>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            if (!line.StartsWith("| " + Marker, StringComparison.Ordinal))
            {
                continue;
            }

            // "| OPEN-13 | What §1.5 step 2 does …" -> "OPEN-13". Taken off the front rather than by
            // splitting the row on '|': one row escapes a pipe inside its prose (`yes\|no`).
            string body = line[2..];
            int stop = body.IndexOf(' ', StringComparison.Ordinal);
            rows.Add(new OpenRow(stop < 0 ? body : body[..stop], Plain(line)));
        }

        return rows;
    }

    /// <summary>The files whose Open citations an operator or a maintainer follows.</summary>
    /// <remarks>
    /// <c>tests/Rendlio.Harness.Pipeline</c> is not among them: nothing there is printed to an
    /// operator, and it cites rows several fronts own. <c>PipelineImplemented</c> covers the four
    /// this front owns and says what that leaves uncovered.
    /// </remarks>
    private static string[] CensusFiles()
    {
        string[] projects = [Tool, Suite];
        var files = new List<string>();

        foreach (string project in projects)
        {
            files.AddRange(Directory
                .EnumerateFiles(Absolute(project), "*", SearchOption.AllDirectories)
                .Where(IsSource)
                .Select(Relative));
        }

        // The procedure FS-13 §1.5 sends the operator to, and the index §1.2 defines. Both cite Open
        // rows, and neither is under either project.
        files.Add("docs/CORPUS-INTAKE.md");
        files.Add("spec/corpus-confidential-index.yaml");

        return [.. files.Order(StringComparer.Ordinal)];
    }

    private static bool IsSource(string path)
    {
        // Build output carries copies of the committed files and would count every citation twice.
        if (path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return false;
        }

        return Path.GetExtension(path) is ".cs" or ".md";
    }

    private static List<Citation> Scan(string relativePath) => Citations(Read(relativePath), relativePath);

    /// <summary>Every <c>OPEN-n</c> in some text, with the module each names when it names one.</summary>
    private static List<Citation> Citations(string text, string origin)
    {
        string plain = Plain(text);
        var found = new List<Citation>();

        int index = 0;
        while (true)
        {
            int at = plain.IndexOf(Marker, index, StringComparison.Ordinal);
            if (at < 0)
            {
                return found;
            }

            int digits = at + Marker.Length;
            int end = digits;
            while (end < plain.Length && char.IsAsciiDigit(plain[end]))
            {
                end++;
            }

            if (end > digits)
            {
                found.Add(new Citation(origin, plain[at..end], Module(plain, at)));
            }

            index = Math.Max(end, digits);
        }
    }

    /// <summary>The <c>FS-nn</c> in front of a citation, when it carries one.</summary>
    private static string? Module(string text, int at)
    {
        const int Width = 6; // "FS-13 "
        if (at < Width)
        {
            return null;
        }

        string prefix = text.Substring(at - Width, Width);
        return prefix.StartsWith("FS-", StringComparison.Ordinal)
            && char.IsAsciiDigit(prefix[3])
            && char.IsAsciiDigit(prefix[4])
            && prefix[5] == ' '
                ? prefix[..5]
                : null;
    }

    /// <summary>
    /// Text with the wrappers off, so <c>`OPEN-11`</c> and an XML doc comment's <c>OPEN-11</c> are the
    /// same citation as the bare one in a runtime string.
    /// </summary>
    private static string Plain(string text) =>
        text.Replace("<c>", string.Empty, StringComparison.Ordinal)
            .Replace("</c>", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string Relative(string absolutePath) =>
        Path.GetRelativePath(TestCorpus.RepoRoot, absolutePath).Replace(Path.DirectorySeparatorChar, '/');
}
