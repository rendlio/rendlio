using System.Diagnostics;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// What <see cref="WorkbookConversion"/> refuses, and what it demands of the host — the parts of
/// the convert pipeline's contract that are not about the document it produces.
/// </summary>
/// <remarks>
/// Each refusal below leaves no file behind, and each says so with the directory listed rather than
/// with the outcome's <c>Outputs</c> alone: FS-12 §10.3's promise is that nothing survives, and a
/// <c>.rendlio-partial</c> temp file that did would be invisible to a test reading the commit's
/// own answer.
/// </remarks>
public sealed class WorkbookConversionTests
{
    /// <summary>
    /// FS-09 §2's own diagnose fixture, and — as its README says — three empty worksheets and a
    /// chartsheet: the workbook FS-03 §4.2 gives zero pages, which is FS-10 OPEN-19's case.
    /// </summary>
    private const string EmptyWorkbook = "PARSE/workbook-sheets";

    /// <summary>
    /// Four visible worksheets that paginate to one page each — the smallest committed workbook a
    /// <c>--pages</c> selection can narrow <em>across</em> sheets rather than within one, which is
    /// what FS-10 OPEN-10's recorded cost is about. FS-10's own <c>CLI/pages</c> fixture, so it is
    /// already the tree's workbook for this flag.
    /// </summary>
    private const string MultiSheetWorkbook = "PNG/cli-pages";

    /// <summary>
    /// A value <see cref="OutputFormat"/> does not declare, which is the only thing left that can
    /// reach the format guard.
    /// </summary>
    /// <remarks>
    /// Negative rather than "one past the last member", so that it stays outside the enum on the
    /// day FS-10 §2 publishes a fourth <c>--format</c> value and the census below starts covering
    /// it. A cast is all it takes to build one: <c>ConvertOptions.Format</c> is an <c>init</c>
    /// property with no <c>IsDefined</c> check, which is the shape FS-14 §7 rule 3 asks of every
    /// row on that record and is why the guard has to exist at all.
    /// </remarks>
    private const OutputFormat Undeclared = (OutputFormat)(-1);

    [Fact]
    public void A_format_that_reaches_no_front_is_refused_by_name_before_the_container_is_opened()
    {
        // What replaced the per-format refusal theory that stood here. Its rows named the FS-10 §2
        // values this pipeline did not carry, and once `pdfa` (RE-991) and `png` (RE-990) both
        // landed there was no declared OutputFormat left to name — so the surviving case is the one
        // WorkbookConversion.Profile's discard arm exists for, and it is reached with a value the
        // enum does not declare.
        //
        // Through the pipeline delegate rather than ConversionEngine.Convert, because the two
        // refuse at different depths and the assertion below is about the deeper one. The engine's
        // own arm is the Fact underneath this.
        UnsupportedOutputFormatException refusal = RefusedBeforeParse(
            ConversionRun.Request(ConversionRun.InputPath, ConversionRun.Options(format: Undeclared)))
            .ShouldBeOfType<UnsupportedOutputFormatException>();

        refusal.Format.ShouldBe(Undeclared);

        // The whole of what this Fact had to settle: the guard can NAME a value FS-10 §2 publishes
        // no token for. It used to be unable to — the message was built through ToToken, whose
        // discard arm throws, so the refusal's own constructor raised ArgumentOutOfRangeException
        // and the one case the guard exists for was the one case it could not report.
        refusal.Message.ShouldContain("-1");
        refusal.Remedy.ShouldContain(OutputFormat.Pdf.ToToken());
    }

    [Fact]
    public void A_host_that_goes_through_the_engine_never_reaches_that_guard()
    {
        // The other depth, and the reason the refusal above is a guard rather than a user-facing
        // message. FS-10 §7.1's echo is built before any pipeline runs and puts the --format token
        // into canonicalizedOptionsJson — half of FS-07 §8.2's document id — so a value with no
        // token stops the run there, by the contract ConversionEngine.Convert already documents.
        // A caller therefore has to assemble the pipeline itself to reach the guard at all, which
        // is exactly the standing FS-14's library path gives it.
        using var output = new OutputDirectory();
        ConvertOptions options = ConversionRun.Options(format: Undeclared);

        // The parameter name as well as the type, so this is pinned to the format rather than to
        // whichever argument check happened to fire first.
        Should.Throw<ArgumentOutOfRangeException>(() => ConversionEngine.Convert(
                ConversionRun.Request(ConversionRun.InputPath, options),
                WorkbookConversion.ForFile(
                    ConversionRun.InputPath,
                    ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                    ConversionRun.Unlicensed,
                    RecalcEngineSources.None),
                static _ => { }))
            .ParamName.ShouldBe("format");

        output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Every_declared_format_has_the_FS_10_2_token_both_readings_of_the_map_agree_on()
    {
        // The map itself, which the two Facts above reach only through a refusal's message.
        // OutputFormatNames.TryToToken is public surface this change added, and it exists so that
        // ONE switch answers both callers — so the property worth pinning is that the two readings
        // never disagree, not that either of them has a particular row.
        //
        // A census rather than three rows: CliGrammar builds `--format`'s Choices by calling
        // ToToken over Enum.GetValues, so a fourth OutputFormat with no map row does not fail a
        // test today — it throws out of the CLI's grammar construction, before any command runs.
        // This is what turns that into a named failure at the map.
        foreach (OutputFormat format in Enum.GetValues<OutputFormat>())
        {
            format.TryToToken(out string? token).ShouldBeTrue(
                $"FS-10 §2 publishes a --format token for every declared value, and {format} has none.");
            token.ShouldBe(format.ToToken());
        }
    }

    [Fact]
    public void The_map_answers_a_value_it_has_no_row_for_twice_over_and_differently()
    {
        // The split the refusal is built on, asserted where it is decided rather than where it is
        // consumed. ToToken's throw is deliberately kept — FS-10 §7.1's echo puts the token into
        // canonicalizedOptionsJson, half of FS-07 §8.2's document id, so a value §2 never published
        // must stop the run rather than reach a report under an invented name.
        Should.Throw<ArgumentOutOfRangeException>(() => Undeclared.ToToken())
            .ParamName.ShouldBe("format");

        // And the non-throwing reading, including the half [NotNullWhen(true)] promises a caller
        // that dereferences on `false`: the out parameter is null, never an empty string that would
        // read as a token FS-10 §2 published.
        Undeclared.TryToToken(out string? token).ShouldBeFalse();
        token.ShouldBeNull();
    }

    [Fact]
    public void The_refusal_covers_exactly_the_format_values_this_build_does_not_emit()
    {
        // A census rather than a list, and it is now the whole claim: every declared value reaches a
        // front, so the day FS-10 §2 publishes a fourth this arm reddens rather than letting a
        // format nothing carries pass for one that does.
        OutputFormat[] refused =
        [
            .. Enum.GetValues<OutputFormat>()
                .Where(static format => Refuses(format)),
        ];

        refused.ShouldBeEmpty(
            "every OutputFormat is carried: pdf and pdfa through FS-07 §7's two profiles, png "
            + "through FS-07 §10's rasteriser");
    }

    [Fact]
    public void A_pages_selection_past_the_document_is_refused_naming_the_page_and_the_count()
    {
        // FS-10 OPEN-10's documented fallback. The fixture paginates to one page, so page 9 is a
        // page it has not got — the row's own example, at the row's own scale.
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(pages: "9"));

        PageSelectionOutOfRangeException refusal =
            run.Outcome.Failure.ShouldBeOfType<PageSelectionOutOfRangeException>();
        refusal.MissingPage.ShouldBe(9);
        refusal.PageCount.ShouldBe(1);
        refusal.Selection.ShouldBe("9");
        refusal.Message.ShouldContain("9");
        refusal.Message.ShouldContain("1 page");

        run.Output.FileNames().ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    [Fact]
    public void A_straddling_selection_reports_the_first_page_the_document_has_not_got()
    {
        // `--pages 1-1000` is the shape OPEN-10 names as the cost of refusing: a script's way of
        // saying "everything". It is still refused — `all` is what says everything — and the number
        // it names is the one a user has to change something about, not the one they typed first.
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(pages: "1-1000"));

        run.Outcome.Failure.ShouldBeOfType<PageSelectionOutOfRangeException>().MissingPage.ShouldBe(2);
    }

    [Fact]
    public void A_selection_naming_every_page_lays_out_the_same_document_under_a_different_id()
    {
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(pages: "1"), emitIr: true);
        using ConversionRunResult all = ConversionRun.Run(emitIr: true);

        // The selection is applied to the pages and to nothing else, so a one-page document
        // selected as `1` and as `all` is one display list — asserted as the canonical bytes, which
        // is what FS-08 §6 makes comparable.
        Ir(first).ShouldBe(Ir(all));

        // And the two FILES differ, which is not a defect and is worth pinning: FS-10 §7.1 echoes
        // the selection as the run's effective option, FS-07 §8.2 hashes that echo with the input,
        // so two spellings of one selection reach one document under two document ids. It is the
        // same cost FS-10 OPEN-18 records for `--sheets`, and the reason `all` is a value of the
        // row rather than an absence of one.
        new PdfFile(first.Pdf).DocumentIds.ShouldNotBe(new PdfFile(all.Pdf).DocumentIds);
    }

    [Fact]
    public void A_workbook_that_paginates_to_nothing_is_refused_rather_than_written_empty()
    {
        // FS-10 OPEN-19's documented fallback. The report is still emitted — FS-12 §10.4 is
        // unconditional — and it carries the W3021 FS-03 §4.2 raised for each sheet that printed
        // nothing, which is how a reader sees why.
        using ConversionRunResult run = Empty();

        run.Outcome.Failure.ShouldBeOfType<NoPrintableContentException>();
        run.Output.FileNames().ShouldBeEmpty();
        run.Report.PageCount.ShouldBe(0);
        run.Report.Warnings.Select(static warning => warning.Code)
            .ShouldContain(LayoutWarnings.SheetHasNoPrintableContent);
    }

    [Fact]
    public void The_zero_page_case_is_answered_before_the_selection_is()
    {
        // Both refusals are reachable for a workbook with no pages, and the one that names the
        // cause wins: telling a user that page 3 is missing from a document that has no pages at
        // all describes the symptom.
        using ConversionRunResult run = Empty(ConversionRun.Options(pages: "3"));

        run.Outcome.Failure.ShouldBeOfType<NoPrintableContentException>();
    }

    [Fact]
    public void A_sheets_selection_with_one_real_name_and_one_unknown_is_refused_rather_than_narrowed()
    {
        // FS-10 §2's "Sheet filter by name (exact, case-sensitive); unknown name → exit 3", in the
        // one shape where the rule decides the outcome rather than the wording. The selection
        // carries a name the workbook really has, so it paginates: with RequireKnownSheets deleted
        // this run is measured as a SUCCESS that quietly rendered `ExplicitDimensions` alone, while
        // an all-unknown selection would still have been refused — by
        // NoPrintableContentException, which is a sentence about print areas rather than about the
        // name that was mistyped. That is the pair this row exists to keep apart, and it is why the
        // rule cannot be left to the host to ask about after the run.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(sheets: ["ExplicitDimensions", "Nope"]),
            path: Path.Combine(RepoPaths.Fixture(MultiSheetWorkbook), "input.xlsx"));

        UnknownSheetException refusal = run.Outcome.Failure.ShouldBeOfType<UnknownSheetException>();
        refusal.Name.ShouldBe("Nope");
        refusal.Message.ShouldContain("Nope");
        refusal.Remedy.ShouldNotBeNullOrWhiteSpace(
            "FS-10 §4's exit-3 row asks for the remedy beside the diagnosis, and none of these "
            + "refusals has a W-code to carry one for it (FS-00 §15 rule 2).");

        run.Output.FileNames().ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    [Fact]
    public void The_unknown_name_reported_is_the_first_in_the_users_own_order()
    {
        // RequireKnownSheets' own remarks: "Walked in the order the user typed, so which one is
        // reported is their list's order rather than the workbook's." Two unknown names, and the
        // one named is the one they wrote first — a walk over the workbook's sheets instead, or a
        // last-one-wins fold, would report the other and read as arbitrary to whoever mistyped it.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(sheets: ["Zebra", "Aardvark"]),
            path: Path.Combine(RepoPaths.Fixture(MultiSheetWorkbook), "input.xlsx"));

        run.Outcome.Failure.ShouldBeOfType<UnknownSheetException>().Name.ShouldBe("Zebra");
    }

    [Fact]
    public void An_unknown_name_is_told_about_the_one_sheet_that_differs_from_it_only_in_case()
    {
        // The three shapes of the message, against the sheet list directly rather than through a
        // run: one workbook cannot be all three at once. FS-10 §2 makes the match exact and
        // case-sensitive and FS-10 OPEN-1 keeps globbing out until M3, so this is the refusal a
        // user is likeliest to read as a bug — which is why the diagnosis is in the message.
        new UnknownSheetException("data", ["Data", "Other"]).Message
            .ShouldContain("'Data'", Case.Sensitive);

        // No near miss: the rule alone, with no name invented to go with it.
        new UnknownSheetException("Nope", ["Data", "Other"]).Message
            .ShouldNotContain("It has one called", Case.Sensitive);

        // And two near misses are not one, so there is no single name to offer. The alternative —
        // naming the first — would answer a user who typed `data` with half the truth.
        new UnknownSheetException("data", ["Data", "DATA"]).Message
            .ShouldNotContain("It has one called", Case.Sensitive);

        // The rule itself is on all three, because it is what a user has to change something about.
        foreach (string[] sheets in new[] { new[] { "Data", "Other" }, ["Data", "DATA"] })
        {
            new UnknownSheetException("data", sheets).Message.ShouldContain("case-sensitive");
        }
    }

    [Fact]
    public void The_unknown_sheet_refusal_states_its_argument_contracts()
    {
        // A public type on a shipped assembly whose constructor documents two ArgumentNullExceptions
        // and had neither asserted — while `Rendlio.Cli.Tests.ConvertOptionsReaderTests` says in so
        // many words that they are asserted here. This is that assertion.
        Should.Throw<ArgumentNullException>(() => new UnknownSheetException(null!, ["Data"]));
        Should.Throw<ArgumentNullException>(() => new UnknownSheetException("Data", null!));

        // An empty sheet list is not a null one: a workbook that declares no sheets at all cannot
        // satisfy any name, and refusing to describe that would be inventing a rule §2 does not
        // state.
        new UnknownSheetException("Data", []).Name.ShouldBe("Data");
    }

    [Fact]
    public void A_non_deterministic_run_the_host_gave_no_instant_is_refused()
    {
        // FS-07 §8.6 makes real UTC timestamps the difference between the two modes, and FS-00 §9
        // forbids this project to read a clock — so a host that supplied neither gets a diagnostic
        // naming the member, never a document silently stamped with the year 2000.
        using var output = new OutputDirectory();

        ConversionOutcome outcome = Run(
            output,
            ConversionRun.Request(ConversionRun.InputPath, ConversionRun.Options(deterministic: false))
                with
            { Now = null });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConversionRequest.Now));
        output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_non_deterministic_run_the_host_gave_no_entropy_is_refused()
    {
        using var output = new OutputDirectory();

        ConversionOutcome outcome = Run(
            output,
            ConversionRun.Request(ConversionRun.InputPath, ConversionRun.Options(deterministic: false))
                with
            { Entropy = null });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConversionRequest.Entropy));
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void The_missing_entropy_refusal_arrives_before_the_container_is_opened(OutputFormat format)
    {
        // WHERE that refusal sits, which the Fact above cannot see: it asserts a type and a member
        // name, and both hold whether the check runs before PARSE or at the PdfDocMeta three stages
        // later. The block that resolves the host's two values says the fact is knowable before a
        // byte is read and that discovering it after LAYOUT would throw a document away to say so —
        // this is what holds the code to that sentence. Both delegates refuse to be called, so a
        // check that had drifted back down the pipeline surfaces as UnreachableException here.
        //
        // BOTH PDF-family formats, because the condition this pins reads the format and the block's
        // own sentence is about "a PDF-family run" rather than about `pdf`. It was written when this
        // pipeline carried two formats and the second one was `png`, so `== OutputFormat.Png` and
        // `!= OutputFormat.Pdf` were the same predicate; RE-991 landing `pdfa` separated them, and
        // the second spelling would let a pdfa run that the host gave no entropy reach LAYOUT and
        // die at DocumentId — throwing away the document this block exists to protect. Measured:
        // with `!= OutputFormat.Pdf` in place the pdf row still passes and this one reds, naming
        // PARSE.
        RefusedBeforeParse(
            ConversionRun.Request(
                ConversionRun.InputPath,
                ConversionRun.Options(deterministic: false, format: format))
                with
            { Entropy = null })
            .ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConversionRequest.Entropy));
    }

    [Fact]
    public void A_raster_run_is_never_asked_for_entropy_it_has_nowhere_to_carry()
    {
        // The other half of the same condition, and the one a test of the PDF arm cannot reach.
        // FS-07 §10.3 writes no id and no timestamp chunk into a PNG, so §8.6's sixteen bytes have
        // no destination on this arm — asking for them would refuse a run that needs nothing the
        // host failed to supply. Driven to completion rather than to a refusal, because "not
        // refused" is the whole claim.
        using var output = new OutputDirectory();

        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(
                ConversionRun.InputPath,
                ConversionRun.Options(deterministic: false, format: OutputFormat.Png))
                with
            { Entropy = null },
            WorkbookConversion.ForFile(
                ConversionRun.InputPath,
                ConversionDestination.ToDirectory(output.FullPath),
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeNull("a raster run needs no document id, so it needs no entropy.");
        output.FileNames().ShouldNotBeEmpty();
    }

    [Fact]
    public void A_non_deterministic_pdfa_run_carries_the_hosts_entropy_into_the_document_id()
    {
        // The third arm of the same condition, driven to a FILE rather than to a refusal. The two
        // rows above say when the sixteen bytes are demanded; this says the demand is not
        // ceremonial — the format that RE-991 added to this pipeline actually spends them, and it
        // spends the host's rather than any this project produced, which is what makes FS-00 §9's
        // ban on a random source implementable at all.
        //
        // It is the suite's only non-deterministic `pdfa` run. WorkbookToPdfFixtureTests makes this
        // claim over `pdf` and the Fact above makes the opposite one over `png`; between the three
        // formats FS-10 §2 publishes, `pdfa` was the one whose non-deterministic mode nothing
        // opened the produced document for — and it is precisely the one this pipeline grew last.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(deterministic: false, format: OutputFormat.PdfA));

        run.Outcome.Failure.ShouldBeNull();

        // FS-07 §8.6's "a random document id", which under §8.2 is content-derived only in
        // deterministic mode: a non-deterministic run of either profile writes what it was handed.
        string hex = Convert.ToHexString(ConversionRun.Entropy.ToArray());
        new PdfFile(run.Pdf).DocumentIds.ShouldBe([hex, hex]);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(17)]
    public void Entropy_that_is_not_sixteen_bytes_is_refused_rather_than_cut_to_fit(int length)
    {
        // FS-07 §8 item 2 fixes the id at sixteen bytes. Padding or truncating here would make a
        // run's document id a function of how much entropy the host happened to send.
        using var output = new OutputDirectory();

        ConversionOutcome outcome = Run(
            output,
            ConversionRun.Request(ConversionRun.InputPath, ConversionRun.Options(deterministic: false))
                with
            { Entropy = new byte[length] });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConversionRequest.Entropy));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_completed_run_whose_options_the_host_left_unresolved_is_refused(bool referenceDate)
    {
        // FS-10 §7.1 calls a null in either row a defect in the report of a completed conversion.
        // Raised rather than reported: a report that described its own options wrongly is worth
        // less than no report.
        ConvertOptions options = referenceDate
            ? ConversionRun.Options() with { ReferenceDate = null }
            : ConversionRun.Options() with { LicenseMode = null };

        using ConversionRunResult run = ConversionRun.Run(options);

        run.Outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(referenceDate
                ? nameof(ConvertOptions.ReferenceDate)
                : nameof(ConvertOptions.LicenseMode));
    }

    [Fact]
    public void An_emitted_ir_is_promoted_with_the_document_or_not_at_all()
    {
        // FS-12 §10's all-or-nothing, over both artefacts: the run below writes its document and
        // then refuses, so neither the PDF nor the IR reaches its final path. Through --pages
        // rather than through a broken destination, because a refusal that happens BEFORE the
        // writes would prove nothing about the commit.
        using ConversionRunResult refused = ConversionRun.Run(
            ConversionRun.Options(pages: "4"),
            emitIr: true);

        refused.Output.FileNames().ShouldBeEmpty();

        using ConversionRunResult written = ConversionRun.Run(emitIr: true);
        written.Output.FileNames().ShouldBe([ConversionRun.IrName, ConversionRun.DocumentName]);
        written.Outcome.Outputs.Count.ShouldBe(2);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        var destination = ConversionDestination.ToFile("out.pdf");

        Should.Throw<ArgumentException>(() =>
            WorkbookConversion.ForFile(string.Empty, destination, ConversionRun.Unlicensed));
        Should.Throw<ArgumentNullException>(() =>
            WorkbookConversion.ForFile("in.xlsx", null!, ConversionRun.Unlicensed));
        Should.Throw<ArgumentNullException>(() =>
            WorkbookConversion.ForFile("in.xlsx", destination, null!));
        Should.Throw<ArgumentNullException>(() =>
            WorkbookConversion.For(null!, static () => Stream.Null, destination, ConversionRun.Unlicensed));
        Should.Throw<ArgumentNullException>(() =>
            WorkbookConversion.For(_ => null!, null!, destination, ConversionRun.Unlicensed));

        Should.Throw<ArgumentException>(static () => ConversionDestination.ToFile(" "));
        Should.Throw<ArgumentNullException>(static () => ConversionDestination.ToStream(null!));
        Should.Throw<ArgumentException>(static () => ConversionDestination.ToDirectory(" "));
        Should.Throw<ArgumentNullException>(static () => ConversionDestination.ToDirectory(null!));
    }

    [Fact]
    public void Each_destination_factory_states_exactly_one_of_the_three_kinds()
    {
        // The record's own reason for having three factories rather than three settable members:
        // "exactly one of them is a destination, and three nullable members would let a caller state
        // several or none". Each arm of the pipeline picks its kind by asking for its member, so a
        // factory that left two of them set would send a document somewhere it also sent pages.
        using var stream = new MemoryStream();

        var file = ConversionDestination.ToFile("out.pdf");
        file.Path.ShouldBe("out.pdf");
        file.Stream.ShouldBeNull();
        file.Directory.ShouldBeNull();

        var pages = ConversionDestination.ToDirectory("pages");
        pages.Directory.ShouldBe("pages");
        pages.Path.ShouldBeNull();
        pages.Stream.ShouldBeNull();

        var piped = ConversionDestination.ToStream(stream);
        piped.Stream.ShouldBeSameAs(stream);
        piped.Path.ShouldBeNull();
        piped.Directory.ShouldBeNull();

        // The diagnostic rides on all three and is independent of the kind (FS-10 §7.1 class 2).
        ConversionDestination.ToDirectory("pages", "out.ir.json").IrPath.ShouldBe("out.ir.json");
        pages.IrPath.ShouldBeNull();
    }

    [Fact]
    public void A_stream_destination_receives_the_document_only_from_the_commit()
    {
        // FS-12 §10.5's -o - case: the document is buffered whole and emitted from CommitAll, so a
        // refused run hands the caller's stream nothing at all.
        using var written = new MemoryStream();
        using var refused = new MemoryStream();

        ToStream(written, ConversionRun.Options()).Failure.ShouldBeNull();
        ToStream(refused, ConversionRun.Options(pages: "9")).Failure
            .ShouldBeOfType<PageSelectionOutOfRangeException>();

        written.Length.ShouldBeGreaterThan(0);
        refused.Length.ShouldBe(0);

        // The same bytes a file destination gets — the destination decides where, never what.
        using ConversionRunResult file = ConversionRun.Run();
        written.ToArray().ShouldBe(file.Pdf);
    }

    [Fact]
    public void The_selection_resolves_against_a_real_page_count_and_not_against_the_tokens()
    {
        // PageSelection's parse half is pinned by Rendlio.Cli.Tests.PageSelectionTests, beside the
        // argument reader that is its other consumer; this is the half the pipeline calls, and the
        // page count is the input a parse cannot have.
        PageSelection.All.TryResolve(3, out IReadOnlyList<int> all, out int noneMissing).ShouldBeTrue();
        all.ShouldBe([1, 2, 3]);
        noneMissing.ShouldBe(0);

        PageSelection.All.TryResolve(0, out IReadOnlyList<int> empty, out _).ShouldBeTrue();
        empty.ShouldBeEmpty();

        PageSelection.TryParse("4,1-2", out PageSelection? selection, out _).ShouldBeTrue();
        selection!.TryResolve(4, out IReadOnlyList<int> selected, out _).ShouldBeTrue();
        selected.ShouldBe([1, 2, 4], "ascending and de-duplicated, whatever order it was typed in.");

        selection.TryResolve(3, out IReadOnlyList<int> none, out int missing).ShouldBeFalse();
        none.ShouldBeEmpty();
        missing.ShouldBe(4);

        Should.Throw<ArgumentOutOfRangeException>(static () => PageSelection.All.TryResolve(-1, out _, out _));
    }

    [Fact]
    public void A_selection_reports_the_smallest_page_the_document_has_not_got()
    {
        // Ranges are ascending and non-overlapping, so the first that reaches past the end holds it
        // — either its own start, or the first page after the document when it straddles.
        PageSelection.TryParse("1-2,7-9", out PageSelection? straddling, out _).ShouldBeTrue();
        straddling!.TryResolve(5, out _, out int beyond).ShouldBeFalse();
        beyond.ShouldBe(7);

        PageSelection.TryParse("1-9", out PageSelection? spanning, out _).ShouldBeTrue();
        spanning!.TryResolve(5, out _, out int after).ShouldBeFalse();
        after.ShouldBe(6);
    }

    [Fact]
    public void A_narrowed_run_reports_printed_for_a_sheet_whose_every_page_the_selection_dropped()
    {
        // The cost FS-10 OPEN-10's "Implemented meanwhile" cell records, pinned rather than left as
        // prose: `sheets[].printed` is read off the FULL LayoutResult — the sheet did produce a page
        // — while `pages.count` beside it counts what was written. So the two fields of one report
        // describe different documents, and nothing in FS-09 §2 or OPEN-10 says which a consumer
        // should believe.
        //
        // This is not a defect being blessed. It is the behaviour the row states, and it is here so
        // that a later change making `printed` selection-aware reddens deliberately, with OPEN-10's
        // cell named, instead of silently making the row's recorded cost untrue.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(pages: "1"),
            path: Path.Combine(RepoPaths.Fixture(MultiSheetWorkbook), "input.xlsx"));

        run.Outcome.Failure.ShouldBeNull();
        run.Report.PageCount.ShouldBe(1, "the selection names one of the workbook's four pages.");

        // All four, including the three whose one page each the selection dropped.
        run.Report.Sheets.Count.ShouldBe(4);
        run.Report.Sheets.Count(static sheet => sheet.Printed).ShouldBe(
            4,
            "printed is the page map's answer, and the page map is LAYOUT's — taken before the "
            + "selection narrowed the document (FS-10 OPEN-10).");
    }

    [Fact]
    public void Every_sheet_carries_the_page_count_layout_measured_for_it()
    {
        // FS-09 §2's `sheets[].pages`, added 2026-11-27 (RE-1145). The addends are what FS-13 §3
        // step 3 compares against Excel per sheet, and only pagination knows them — so a run that
        // reported `printed` and dropped the count would leave the comparison with nothing on the
        // candidate side.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(),
            path: Path.Combine(RepoPaths.Fixture(MultiSheetWorkbook), "input.xlsx"));

        run.Outcome.Failure.ShouldBeNull();

        // Every sheet LAYOUT considered has a number, and it is a number rather than null: this run
        // paginated, so every sheet has a measurement.
        run.Report.Sheets.ShouldAllBe(sheet => sheet.Pages != null);

        // The invariant FS-03 §13 states and FS-09 §2's amendment repeats: 0 exactly when the sheet
        // did not print.
        run.Report.Sheets.ShouldAllBe(sheet => sheet.Printed == (sheet.Pages > 0));

        // And the document total is the sum over the sheets, which is the claim a reader of the two
        // fields would make and nothing else in the suite checks.
        run.Report.Sheets.Sum(static sheet => sheet.Pages ?? 0).ShouldBe(run.Report.PageCount);
    }

    [Fact]
    public void Printed_follows_the_page_maps_sheet_index_and_not_their_position()
    {
        // The trap Printed's own remarks name: FS-03 §13 makes PageMaps the SELECTION's order and
        // SheetEntry.Index the WORKBOOK's, and the two coincide only while nothing is excluded —
        // which is every other run in this suite, because none of them passes --sheets. Excluding
        // the two leading sheets is what pulls them apart: the one surviving map is at position 0
        // and describes sheet 2, so a positional read would report the workbook's FIRST sheet as
        // printed and the one that actually printed as not.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(sheets: ["ExplicitDimensions"]),
            path: Path.Combine(RepoPaths.Fixture(MultiSheetWorkbook), "input.xlsx"));

        run.Outcome.Failure.ShouldBeNull();
        run.Report.PageCount.ShouldBe(1, "one of the workbook's four sheets was selected.");

        // FS-09 §2's own example lists an unselected sheet as printed:false rather than omitting
        // it, so all four are still here and in workbook order.
        run.Report.Sheets.Select(static sheet => sheet.Name).ShouldBe(
            ["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"]);

        run.Report.Sheets.Where(static sheet => sheet.Printed)
            .Select(static sheet => sheet.Name)
            .ShouldBe(
                ["ExplicitDimensions"],
                "only the selected sheet produced a page, and `printed` must name that sheet "
                + "rather than whichever one sits at the surviving page map's position.");
    }

    /// <summary>
    /// Drives the pipeline over an input that refuses to be read, so "refused before PARSE" is a
    /// measurement rather than a claim.
    /// </summary>
    /// <param name="request">
    /// The whole request, so that a caller withholding one of the host's values says so by nulling
    /// the member — the idiom the neighbouring refusal tests already use. It is not composed from
    /// an options argument here for the reason that cost this helper a round: a nullable parameter
    /// defaulted to the suite's own value cannot tell "the host supplied none" from "the caller
    /// said nothing", and the test asserting the first silently got the second.
    /// </param>
    /// <returns>Whatever the pipeline refused with.</returns>
    /// <remarks>
    /// <para>
    /// <b>Both delegates throw <see cref="UnreachableException"/> rather than doing nothing.</b> A
    /// stub that returned an empty package would let a check which had drifted past PARSE still
    /// reach its old throw, and the test would pass while asserting the opposite of its name; a
    /// delegate that refuses to be called turns that drift into a failure that says which stage was
    /// entered. It has already earned that: it is what caught the parameter defect above.
    /// </para>
    /// <para>
    /// <see cref="WorkbookConversion.For(Func{ResourceGovernor, GuardedPackage}, Func{Stream},
    /// ConversionDestination, Rendlio.Licensing.LicenseOutcome)"/> rather than
    /// <see cref="ConversionEngine.Convert"/>: the engine wraps the pipeline in FS-12 §10's
    /// protocol, which classifies a refusal onto <see cref="ConversionOutcome.Failure"/> and would
    /// answer the same way wherever inside the body it was raised. What is being measured here is a
    /// position inside that body.
    /// </para>
    /// </remarks>
    private static Exception RefusedBeforeParse(ConversionRequest request)
    {
        using var output = new OutputDirectory();
        using ResourceGovernor governor = OutputFixtures.Governor();
        using PartialOutputScope scope = new(governor);

        ConversionPipeline pipeline = WorkbookConversion.For(
            static _ => throw new UnreachableException("the run reached PARSE and opened the container."),
            static () => throw new UnreachableException("the run read the input's bytes."),
            ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
            ConversionRun.Unlicensed);

        var context = new ConversionContext(
            request,
            OutputFixtures.Envelope(),
            new ReportBuilder(EngineWarnings.Messages),
            governor);

        Exception refusal = Record.Exception(() => pipeline(context, scope))
            ?? throw new InvalidOperationException("the pipeline did not refuse at all.");

        // FS-12 §10.3, from the two sides that can see it: nothing was handed to the scope, and
        // nothing — not even a `.rendlio-partial` — reached the directory.
        scope.FinalPaths.ShouldBeEmpty();
        output.FileNames().ShouldBeEmpty();

        return refusal;
    }

    /// <summary>Whether this pipeline refuses one <c>--format</c> value by name.</summary>
    /// <param name="format">The value to try.</param>
    /// <returns>Whether the run ended in <see cref="UnsupportedOutputFormatException"/>.</returns>
    /// <remarks>
    /// Every value gets a real run, over the fixture's own workbook and to the destination kind that
    /// value calls for (FS-10 OPEN-21), so "not refused" means the pipeline actually wrote something
    /// rather than merely getting past one <c>if</c>.
    /// </remarks>
    private static bool Refuses(OutputFormat format)
    {
        using var output = new OutputDirectory();
        ConvertOptions options = ConversionRun.Options(format: format);

        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(ConversionRun.InputPath, options),
            WorkbookConversion.ForFile(
                ConversionRun.InputPath,
                format == OutputFormat.Png
                    ? ConversionDestination.ToDirectory(output.FullPath)
                    : ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
            static _ => { });

        return outcome.Failure is UnsupportedOutputFormatException;
    }

    private static byte[] Ir(ConversionRunResult run) =>
        File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName));

    private static ConversionRunResult Empty(ConvertOptions? options = null) =>
        ConversionRun.Run(options, path: Path.Combine(RepoPaths.Fixture(EmptyWorkbook), "input.xlsx"));

    private static ConversionOutcome Run(OutputDirectory output, ConversionRequest request) =>
        ConversionEngine.Convert(
            request,
            WorkbookConversion.ForFile(
                ConversionRun.InputPath,
                ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
            static _ => { });

    private static ConversionOutcome ToStream(Stream destination, ConvertOptions options) =>
        ConversionEngine.Convert(
            ConversionRun.Request(ConversionRun.InputPath, options),
            WorkbookConversion.ForFile(
                ConversionRun.InputPath,
                ConversionDestination.ToStream(destination),
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
            static _ => { });
}
