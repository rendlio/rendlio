using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §12 as three separate claims: the threshold, the single entry it produces, and the fact
/// that it changes nothing else.
/// </summary>
/// <remarks>
/// <para>
/// The threshold is driven a single byte either side of <see cref="PdfSizeBudget.BudgetBytes"/>
/// rather than at a comfortable distance, because "exceeds" is the whole of the clause and a
/// <c>&gt;=</c> written where <c>&gt;</c> belongs is invisible to any test that stays 1 MB away.
/// The same boundary is driven again over real emitted bytes in <c>SizeBudgetFixtureTests</c>,
/// where the document being measured is one the emitter produced.
/// </para>
/// <para>
/// <b>One buffer, sliced.</b> Every length below is a span over the single
/// <see cref="SizeBudgetBuffer"/> xUnit builds for this class, because
/// <see cref="PdfSizeBudget.Record"/> takes a <see cref="ReadOnlySpan{T}"/> and reads nothing out
/// of it but the length. Written as a <c>new byte[…]</c> apiece, the ten measurements below — nine
/// tests, one of which makes two — would be some 520 MB of zero-filled large-object allocation per
/// framework, and this assembly multi-targets two. As slices they are one 51 MB buffer, dropped when
/// the class finishes.
/// </para>
/// <para>
/// <b>The exit code is asserted against <see cref="ReportStatusLadder"/>, never as a literal.</b>
/// §12's parenthesis says warnings map to exit 1 "only via the normal warning rules", i.e. this
/// clause adds no rung — so what has to hold is that a size-budget run and any other
/// warnings-only run reach the same verdict. Written as <c>Assert.Equal(1, …)</c> it would silently
/// stop meaning that the day the ladder moved.
/// </para>
/// </remarks>
public sealed class PdfSizeBudgetTests : IClassFixture<SizeBudgetBuffer>
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>SHA-256 of the empty byte string — these runs read no workbook.</summary>
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private readonly SizeBudgetBuffer _buffer;

    /// <summary>Takes the class fixture xUnit built for this class.</summary>
    /// <param name="buffer">The one buffer every length below is a span over.</param>
    public PdfSizeBudgetTests(SizeBudgetBuffer buffer)
    {
        _buffer = buffer;
    }

    /// <summary>A document of <paramref name="length"/> bytes, as a slice of the shared buffer.</summary>
    /// <param name="length">The length to measure — at most <see cref="SizeBudgetBuffer.Length"/>.</param>
    /// <returns>The span.</returns>
    private ReadOnlySpan<byte> Bytes(int length) => _buffer.Bytes.AsSpan(0, length);

    [Fact]
    public void The_budget_is_the_50_MB_FS_07_12_writes_out_in_bytes()
    {
        // Both spellings, and the arithmetic that makes them one number: §12 states the threshold as
        // "50 MB (52,428,800 bytes)" and a constant that agreed with only one of them would be a
        // budget nobody could check against the sentence.
        Assert.Equal(52_428_800, PdfSizeBudget.BudgetBytes);
        Assert.Equal(50 * PdfSizeBudget.BytesPerMegabyte, PdfSizeBudget.BudgetBytes);

        string section = Section("## 12. Size budget");
        Assert.Contains("52,428,800 bytes", section, StringComparison.Ordinal);
        Assert.Contains("50 MB", section, StringComparison.Ordinal);
    }

    [Fact]
    public void FS_07_12_still_says_once_and_still_says_the_file_is_written()
    {
        // The three properties this file tests, read out of the clause they come from. A §12 edited
        // to refuse an oversized document instead of warning about one would leave every assertion
        // below passing against a rule the FS no longer states.
        string section = Section("## 12. Size budget");

        Assert.Contains("W7001", section, StringComparison.Ordinal);
        Assert.Contains("once", section, StringComparison.Ordinal);
        Assert.Contains("still written", section, StringComparison.Ordinal);
        Assert.Contains("never a refusal to emit", section, StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_of_exactly_the_budget_says_nothing()
    {
        // "Exceeds" — so the budget itself is inside it. This is the half of the comparison a
        // `>=` would break, and it breaks nothing else in the suite.
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes));

        Assert.Empty(report.Warnings);
        Assert.Empty(report.Features);
    }

    [Fact]
    public void One_byte_over_the_budget_raises_W7001_once()
    {
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes + 1));

        ReportWarning warning = Assert.Single(report.Warnings);

        Assert.Equal(PdfWarnings.OutputSizeBudgetExceeded, warning.Code);

        // FS-07's table states `warn` for this row and Fs07WarningTableTests holds the FS to that
        // string; ReportEnumNames is what turns the string into this enum value, so comparing the
        // token closes the chain from the FS cell to the severity the call site recorded.
        Assert.Equal("warn", warning.Severity.ToToken());

        // Workbook-wide: W7001's template names neither a sheet nor a cell, and the finding is the
        // whole document's.
        Assert.Null(warning.Location);
    }

    [Fact]
    public void The_message_is_the_tables_sentence_filled_with_the_documents_own_size()
    {
        // FS-09 §6 puts the wording in the table and not at the call site, so the assertion is that
        // the recorded message IS the table's rendering — not a sentence transcribed here, which
        // would agree with itself whatever either said.
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes + 1));

        Assert.Equal(
            PdfWarnings.Messages.Format(PdfWarnings.OutputSizeBudgetExceeded, ["50.1"]),
            Assert.Single(report.Warnings).Message);

        // And the operand really is the size, not a constant that happens to fit: a second document
        // renders a second figure. The buffer's whole length, one megabyte past the budget.
        Assert.Equal(
            PdfWarnings.Messages.Format(PdfWarnings.OutputSizeBudgetExceeded, ["51.0"]),
            Assert.Single(Record(Bytes(SizeBudgetBuffer.Length)).Warnings).Message);
    }

    [Fact]
    public void The_occurrence_is_one_rendered_entry_against_the_registered_feature()
    {
        // Diagnose mode, because FS-09 §3's convert filter drops `rendered` entries and this one is
        // rendered: the page a viewer opens is the page the display list asked for, which is what
        // §12 means by "never a refusal to emit".
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes + 1));

        FeatureEntry entry = Assert.Single(report.Features);

        Assert.Equal(Features.F_PDF_SizeBudget, entry.Id);
        Assert.Equal(FeatureStatus.Rendered, entry.Status);
        Assert.Equal(1, entry.Count);
        Assert.False(entry.LocationsTruncated);
        Assert.Null(entry.Detail);

        ReportLocation location = Assert.Single(entry.Locations);
        Assert.Null(location.Sheet);
        Assert.Null(location.Ref);
        Assert.Equal(PdfSizeBudget.OutputObjectId, location.ObjectId);
    }

    [Fact]
    public void The_feature_id_is_the_one_the_registry_holds_for_FS_07_12()
    {
        // RENDLIO003 makes a string literal at the call site a build error, so the constant is the
        // only way in; this is the other half — that the constant still names the registry row FS-07
        // owns, rather than a neighbouring PDF feature whose name reads similarly.
        Assert.Equal("F-PDF-size-budget", Features.F_PDF_SizeBudget);
        Assert.True(Features.IsRegistered(Features.F_PDF_SizeBudget));

        string registry = SpecFixtures.ReadRepositoryText("spec/features.yaml");
        Assert.Contains(
            registry.Split('\n').Where(line => line.Contains(Features.F_PDF_SizeBudget, StringComparison.Ordinal)),
            line => line.Contains("fs: FS-07", StringComparison.Ordinal));
    }

    [Fact]
    public void Recording_neither_throws_nor_touches_the_bytes_it_measured()
    {
        // "The file is still written … the budget is a report entry, never a refusal to emit." The
        // caller writes what it was handed, so an oversized document must come back out of this call
        // byte for byte — a rule that would be broken by a helpful truncation as easily as by a
        // throw.
        Span<byte> pdf = _buffer.Bytes.AsSpan(0, PdfSizeBudget.BudgetBytes + 1);
        var builder = new ReportBuilder(PdfWarnings.Messages);

        pdf[0] = 0x25;
        pdf[^1] = 0x0A;
        try
        {
            PdfSizeBudget.Record(pdf, builder);

            Assert.Equal(PdfSizeBudget.BudgetBytes + 1, pdf.Length);
            Assert.Equal(0x25, pdf[0]);
            Assert.Equal(0x0A, pdf[^1]);
        }
        finally
        {
            // The only test in the class that writes into the shared buffer, so it puts the two
            // bytes back. Nothing else reads its content — Record measures the length and no more —
            // but a buffer left dirty would make that a property of the other tests rather than of
            // the buffer, and it is the cheaper half of the pair to keep true.
            pdf[0] = 0;
            pdf[^1] = 0;
        }

        // And the call really did fire on those bytes, so the three assertions above are about the
        // reporting path rather than about an early return.
        Assert.Single(Seal(builder).Warnings);
    }

    [Fact]
    public void An_oversized_run_reaches_the_verdict_the_shared_ladder_gives_any_warning()
    {
        // §12 "adds nothing on top": the run is a warnings-only run and the ladder decides what that
        // is. Compared with the ladder's own answer rather than with the number it currently returns,
        // so a ladder change moves both sides together instead of leaving this quietly wrong.
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes + 1));

        ReportStatus expected = ReportStatusLadder.Resolve(
            TerminalCondition.None,
            hasUnsupported: false,
            hasApproximated: false,
            hasBlockingWarnings: true);

        Assert.Equal(expected, report.Result.Status);
        Assert.Equal(expected.ToExitCode(), report.Result.ExitCode);
    }

    [Fact]
    public void A_document_inside_the_budget_reaches_the_clean_verdict()
    {
        // The control arm: without it the assertion above could pass for a report that was going to
        // say `warnings` whatever the size was.
        CompatibilityReport report = Record(Bytes(PdfSizeBudget.BudgetBytes));

        ReportStatus expected = ReportStatusLadder.Resolve(
            TerminalCondition.None,
            hasUnsupported: false,
            hasApproximated: false,
            hasBlockingWarnings: false);

        Assert.Equal(expected, report.Result.Status);
        Assert.Equal(expected.ToExitCode(), report.Result.ExitCode);
    }

    [Fact]
    public void In_convert_mode_the_warning_and_the_verdict_survive_and_the_occurrence_is_filtered()
    {
        // Every other test in this class seals in diagnose mode, because that is the mode that shows
        // the `rendered` occurrence. The user's report is the other one: `rendlio sheets convert`
        // writes a convert-mode report, and FS-09 §3 records `rendered` entries in diagnose mode only
        // — convert lists deviations, and §12 says outright that the budget is not one. So in the
        // mode the user gets, the whole of what §12 produces is the warning with the size, the
        // status and the exit code. The entry is filtered, and the verdict must not move with it:
        // ReportBuilder resolves the ladder from what was recorded, not from what it displays.
        var builder = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(Bytes(PdfSizeBudget.BudgetBytes + 1), builder);
        CompatibilityReport report = Seal(builder, ReportMode.Convert);

        Assert.Equal(ReportMode.Convert, report.Mode);

        ReportWarning warning = Assert.Single(report.Warnings);
        Assert.Equal(PdfWarnings.OutputSizeBudgetExceeded, warning.Code);
        Assert.Equal(
            PdfWarnings.Messages.Format(PdfWarnings.OutputSizeBudgetExceeded, ["50.1"]),
            warning.Message);

        // Empty, not "one rendered entry": an occurrence that survived the convert filter would be
        // one recorded under a deviation status, which is the opposite of what §12 says the budget is.
        Assert.Empty(report.Features);

        ReportStatus expected = ReportStatusLadder.Resolve(
            TerminalCondition.None,
            hasUnsupported: false,
            hasApproximated: false,
            hasBlockingWarnings: true);

        Assert.Equal(expected, report.Result.Status);
        Assert.Equal(expected.ToExitCode(), report.Result.ExitCode);
    }

    [Fact]
    public void A_missing_report_is_refused_rather_than_silently_skipped()
    {
        byte[] pdf = [];

        Assert.Equal(
            "report",
            Assert.Throws<ArgumentNullException>(() => PdfSizeBudget.Record(pdf, null!)).ParamName);
    }

    [Fact]
    public void A_table_that_cannot_spell_W7001_is_a_host_defect_and_says_so()
    {
        // ReportBuilder.Warn formats through the caller's composed table, so a run that forgot to
        // compose PdfWarnings.Messages in fails here rather than emitting a warning with no words.
        // The whole buffer, because a lambda cannot close over a span — and its length is past the
        // budget, which is what carries the call as far as the table.
        byte[] pdf = _buffer.Bytes;

        Assert.Throws<ArgumentException>(
            () => PdfSizeBudget.Record(pdf, new ReportBuilder(WarningMessageTable.Empty)));
    }

    [Theory]

    // The budget itself, and the two bytes around it. One byte over renders as 50.1 rather than
    // 50.0, which is the whole reason the direction is up: at one decimal place, rounding to
    // nearest would print "50.0 MB (budget 50 MB)" for a document that had exceeded it.
    [InlineData(52_428_799, "50.0")]
    [InlineData(52_428_800, "50.0")]
    [InlineData(52_428_801, "50.1")]

    // Exact tenths stay exact: a ceiling that had been written as "add a tenth, then truncate"
    // would push each of these to the next one.
    [InlineData(53_477_376, "51.0")]
    [InlineData(52_533_657, "50.1")]
    [InlineData(52_533_658, "50.2")]

    // The far end of what a byte[] can hold, and zero — both reachable through Megabytes even
    // though Record returns before either could be rendered.
    [InlineData(0, "0.0")]
    [InlineData(1, "0.1")]
    [InlineData(2_147_483_647, "2048.0")]
    public void The_size_is_written_to_one_decimal_place_rounded_up(int byteLength, string expected) =>
        Assert.Equal(expected, PdfSizeBudget.Megabytes(byteLength));

    [Fact]
    public void A_sweep_of_lengths_never_understates_the_document_nor_overstates_it_by_a_tenth()
    {
        // The property the table above only samples, and the reason the direction was chosen: a
        // warning that exists to be believed must not be able to print a figure below the one it
        // measured. The bound on the other side is what makes "up" affordable. Both hold for every
        // length — a ceiling to a tenth is by construction in [x, x + 0.1) — and what is swept here
        // is Lengths(), which is where an implementation that had drifted from that would show.
        foreach (int byteLength in Lengths())
        {
            decimal rendered = decimal.Parse(
                PdfSizeBudget.Megabytes(byteLength),
                CultureInfo.InvariantCulture);
            decimal actual = (decimal)byteLength / PdfSizeBudget.BytesPerMegabyte;

            Assert.True(rendered >= actual, $"{byteLength} rendered as {rendered}, below {actual}");
            Assert.True(rendered - actual < 0.1m, $"{byteLength} rendered as {rendered}, {actual} + 0.1 or more");
        }
    }

    [Fact]
    public void A_sweep_of_breach_lengths_all_read_above_the_budget_the_template_prints()
    {
        // W7001 reads "Output PDF is {sizeMB} MB (budget 50 MB)", so the operand has to be strictly
        // greater than 50 wherever the warning can fire — otherwise the sentence denies itself,
        // which is the failure FS-07 OPEN-12 records the direction to avoid.
        //
        // This is a sweep of the lengths in Lengths(), not of every breach: there are two billion of
        // those. The general claim is an argument rather than a measurement — Megabytes is a ceiling
        // of a quotient that only rises with the length, so its smallest value over the breaches is
        // the one at BudgetBytes + 1, and the theory above pins that at 50.1. What the sweep adds is
        // the arithmetic being run rather than reasoned about, at ~2,000 lengths either side of the
        // tenth boundaries where a ceiling written wrongly would show it.
        foreach (int byteLength in Lengths().Where(length => length > PdfSizeBudget.BudgetBytes))
        {
            decimal rendered = decimal.Parse(
                PdfSizeBudget.Megabytes(byteLength),
                CultureInfo.InvariantCulture);

            Assert.True(rendered > 50m, $"{byteLength} bytes is over budget and reads as {rendered} MB");
        }
    }

    [Fact]
    public void The_size_reads_the_same_under_a_hostile_number_culture() =>

        // FS-07 §8 wants identical bytes across cultures and FS-09 wants a warning that reads the
        // same everywhere. A comma-decimal host would render "50,1", which is not a parse error in
        // any consumer — just a different sentence in the report a user sends to support.
        HostileCulture.Run(() =>
        {
            Assert.Equal("50.1", PdfSizeBudget.Megabytes(PdfSizeBudget.BudgetBytes + 1));
            Assert.Equal("2048.0", PdfSizeBudget.Megabytes(int.MaxValue));
        });

    [Fact]
    public void FS_07_records_the_written_form_of_the_size_as_an_open_decision()
    {
        // The decimal places and the rounding direction are decisions FS-07 does not make, so the
        // repo's rule is that they are recorded rather than left as two live readings. This is what
        // stops the row being dropped once the code looks settled.
        string section = Section("## Open decisions");

        string row = Assert.Single(
            section.Split('\n'),
            line => line.StartsWith("| OPEN-12 |", StringComparison.Ordinal));

        Assert.Contains("sizeMB", row, StringComparison.Ordinal);
        Assert.Contains("Provisional", row, StringComparison.Ordinal);
        Assert.Contains("PdfSizeBudget.Megabytes", row, StringComparison.Ordinal);
    }

    /// <summary>
    /// The 2,057 byte lengths the two sweeps above run over: the boundary, a spread past it, and the
    /// ends. A sample of the two billion a breach can have, chosen where a wrong ceiling would show.
    /// </summary>
    /// <returns>The lengths.</returns>
    private static IEnumerable<int> Lengths()
    {
        for (int offset = -2; offset <= 2; offset++)
        {
            yield return PdfSizeBudget.BudgetBytes + offset;
        }

        // Every 4096th byte across the first 8 MB past the budget: dense enough to land inside,
        // exactly on, and just past a tenth boundary many times over.
        for (int extra = 0; extra < 8 * PdfSizeBudget.BytesPerMegabyte; extra += 4096)
        {
            yield return PdfSizeBudget.BudgetBytes + extra;
        }

        yield return 0;
        yield return 1;
        yield return PdfSizeBudget.BytesPerMegabyte;
        yield return int.MaxValue;
    }

    /// <summary>Records one document's size and seals the report.</summary>
    /// <param name="pdf">The bytes to measure.</param>
    /// <returns>The report.</returns>
    private static CompatibilityReport Record(ReadOnlySpan<byte> pdf)
    {
        var builder = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(pdf, builder);

        return Seal(builder);
    }

    /// <summary>
    /// Seals a report — in diagnose mode unless told otherwise. Diagnose because FS-09 §3's convert
    /// filter drops <c>rendered</c> entries and the size-budget occurrence is one, so a convert-mode
    /// report shows the warning and hides the entry beside it; the one test that seals in convert
    /// mode is there to state exactly that.
    /// </summary>
    /// <param name="builder">The accumulator.</param>
    /// <param name="mode">The mode to seal in.</param>
    /// <returns>The report.</returns>
    private static CompatibilityReport Seal(ReportBuilder builder, ReportMode mode = ReportMode.Diagnose) =>
        builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(EmptySha256, 0, "input.xlsx"),
            new JsonObject(),
            mode,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero));

    /// <summary>One section of FS-07, from its heading to the next one.</summary>
    /// <param name="heading">The exact heading line.</param>
    /// <returns>The section text.</returns>
    private static string Section(string heading)
    {
        string document = SpecFixtures.ReadRepositoryText(Fs07).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{Fs07} no longer has the heading '{heading}'");

        int next = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? document[start..] : document[start..next];
    }
}

/// <summary>
/// The one zero-filled buffer <see cref="PdfSizeBudgetTests"/> measures, at every length it needs.
/// </summary>
/// <remarks>
/// A class fixture for <see cref="EmittedSizeBudgetDocument"/>'s reason: xUnit builds one per test
/// class and drops it when the class finishes, so the 51 MB leaves the heap there rather than at the
/// end of the assembly's run — which a <c>static readonly</c> field would not do. Nine tests
/// measure a length at or past a 50 MB budget, ten measurements between them, and every one is a
/// slice of this: the boundary and the byte above it, and the buffer's full length as a second,
/// distinct size.
/// </remarks>
public sealed class SizeBudgetBuffer
{
    /// <summary>
    /// The longest document the class measures: one megabyte past the budget, which is what leaves
    /// room for a second breach size distinct from the boundary's.
    /// </summary>
    public const int Length = PdfSizeBudget.BudgetBytes + PdfSizeBudget.BytesPerMegabyte;

    /// <summary>The bytes. Zero-filled and stay that way — nothing reads their content.</summary>
    public byte[] Bytes { get; } = new byte[Length];
}
