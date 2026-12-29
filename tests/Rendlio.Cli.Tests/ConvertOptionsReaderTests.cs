using Rendlio.Engine;
using Rendlio.Layout;
using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The FS-10 §2 rows this front owns, read off a command line: <c>--format</c>, <c>--pages</c>,
/// <c>--sheets</c>, <c>--default-paper</c>, <c>--dpi</c>, <c>--png-pattern</c> and <c>--title</c>.
/// <para>
/// Two things are asserted throughout and are the point of the file. That a value §2 does not admit
/// is <b>refused</b> rather than corrected — FS-07 §10.1 says an out-of-range <c>--dpi</c> is exit 3
/// "no silent clamping", and a clamp is exactly what the code would do if nobody looked. And that
/// an admitted value <b>reaches the FS-10 §7.1 echo</b>: an option that parsed and then went
/// nowhere is invisible to a build, to the exit code, and to every test that only checks the
/// refusals.
/// </para>
/// </summary>
public sealed class ConvertOptionsReaderTests
{
    [Fact]
    public void Every_option_this_reader_names_is_a_row_of_the_FS10_section_2_table()
    {
        // The reader spells most of these flags as literals. A row renamed in CliGrammar (which is itself held
        // against FS-10 §2 by CliGrammarContractTests) would leave those literals naming a flag the
        // parser no longer knows — and the reader would silently read nothing, because ValueOf of an
        // absent option is null and null means "at its default".
        string[] read =
            ["--format", "--pages", "--sheets", "--default-paper", "--dpi", "--png-pattern", "--title"];

        foreach (string option in read)
        {
            CliGrammar.FindConvertOption(option).ShouldNotBeNull(
                $"'{option}' is read by ConvertOptionsReader and is not in the option table.");
        }
    }

    [Fact]
    public void A_command_line_with_no_options_is_every_row_at_its_default()
    {
        ConvertOptions options = Read("in.xlsx", "-o", "out.pdf");

        options.Format.ShouldBe(OutputFormat.Pdf);
        options.Pages.ShouldBe(ConvertOptions.AllPages);
        options.Sheets.ShouldBeNull();
        options.DefaultPaper.ShouldBe(DefaultPaper.Letter);
        options.Dpi.ShouldBe(ConvertOptions.DefaultDpi);
        options.PngPattern.ShouldBe(ConvertOptions.DefaultPngPattern);
        options.Title.ShouldBeNull();
    }

    [Theory]
    [InlineData("pdf", OutputFormat.Pdf)]
    [InlineData("pdfa", OutputFormat.PdfA)]
    [InlineData("png", OutputFormat.Png)]
    public void Every_format_FS10_section_2_spells_is_accepted(string token, OutputFormat format)
    {
        Read("in.xlsx", "-o", "out.bin", "--format", token).Format.ShouldBe(format);
    }

    [Theory]
    [InlineData("PDF")]
    [InlineData("Pdf")]
    [InlineData("pdf/a")]
    [InlineData("jpeg")]
    [InlineData("")]
    public void A_format_FS10_section_2_does_not_spell_is_refused_and_the_three_are_named(string token)
    {
        // Ordinal, so 'PDF' is refused: §2 spells the three tokens in lower case and defines no
        // other spelling, and a case-folding rule invented here is one FS-10 §9 then has to keep.
        UsageError error = Refuse("in.xlsx", "-o", "out.bin", "--format", token);

        error.Message.ShouldContain("'pdf'");
        error.Message.ShouldContain("'pdfa'");
        error.Message.ShouldContain("'png'");
    }

    [Theory]
    [InlineData("letter", DefaultPaper.Letter)]
    [InlineData("legal", DefaultPaper.Legal)]
    [InlineData("a3", DefaultPaper.A3)]
    [InlineData("a4", DefaultPaper.A4)]
    [InlineData("a5", DefaultPaper.A5)]
    public void Every_default_paper_is_read_and_reaches_the_echo(string token, DefaultPaper paper)
    {
        ConvertOptions options = Read("in.xlsx", "-o", "out.pdf", "--default-paper", token);

        options.DefaultPaper.ShouldBe(paper);
        Echo(options).ShouldContain($"\"defaultPaper\":\"{token}\"", Case.Sensitive);
    }

    [Theory]
    [InlineData("A4")]
    [InlineData("b4")]
    [InlineData("9")]
    [InlineData("")]
    public void A_default_paper_that_is_none_is_refused_and_the_papers_are_named(string token) =>
        Refuse("in.xlsx", "-o", "out.pdf", "--default-paper", token)
            .Message.ShouldBe(
                $"'--default-paper {token}' is not accepted: the papers are 'letter', 'legal', 'a3', 'a4', 'a5'");

    [Theory]
    [InlineData("4,1-2,2", "1-2,4")]
    [InlineData("all", "all")]
    [InlineData("2-3,7", "2-3,7")]
    public void An_accepted_selection_reaches_the_echo_in_its_canonical_form(string typed, string echoed)
    {
        // The FS-10 §7.1 `pages` row, end to end: what the run reports is not what was typed but
        // what the selection means. PageSelectionTests owns the canonicalization; this owns the
        // wire between it and ConvertOptions.
        Read("in.xlsx", "-o", "out.pdf", "--pages", typed).Pages.ShouldBe(echoed);
        Echo(Read("in.xlsx", "-o", "out.pdf", "--pages", typed))
            .ShouldContain($"\"pages\":\"{echoed}\"", Case.Sensitive);
    }

    [Fact]
    public void A_selection_that_is_not_one_is_refused_and_the_message_names_the_flag()
    {
        UsageError error = Refuse("in.xlsx", "-o", "out.pdf", "--pages", "1,5-3");

        error.Message.ShouldContain("--pages", Case.Sensitive);
        error.Message.ShouldContain(
            "'5-3'",
            Case.Sensitive,
            "the token that is wrong is the remedy's whole point: a selection can be long, and "
            + "naming the value without naming the token leaves the user to find it.");
        error.Message.ShouldContain("a range runs upwards");
        error.OptionsFor.ShouldBe(
            CliGrammar.Convert,
            "the remedy for a mistyped selection is the option table's own line for the row.");
    }

    [Fact]
    public void A_sheet_filter_is_carried_as_the_names_were_given()
    {
        // §7.1's `sheets` row: "the names as given, as an array of strings". Given, and so not
        // trimmed and not case-folded: §2 makes the match exact and case-sensitive, and trimming
        // would make ' Data' select 'Data', which is the one thing an exact match promises not to.
        ConvertOptions options = Read("in.xlsx", "-o", "out.pdf", "--sheets", "Summary, Data");

        options.Sheets.ShouldBe(["Summary", " Data"]);
        Echo(options).ShouldContain("\"sheets\":[\"Summary\",\" Data\"]", Case.Sensitive);
    }

    [Theory]
    [InlineData("A,,B")]
    [InlineData(",")]
    [InlineData("")]
    [InlineData("A,")]
    public void A_sheet_filter_with_an_empty_name_in_it_is_refused(string value)
    {
        // The syntax half of §2's "unknown name → exit 3": no workbook has a sheet with an empty
        // name, so this can only be a mistyped list — and saying so needs no workbook, where the
        // unknown-name refusal does.
        Refuse("in.xlsx", "-o", "out.pdf", "--sheets", value)
            .Message.ShouldContain("empty name");
    }

    [Theory]
    [InlineData("96")]
    [InlineData("150")]
    [InlineData("600")]
    [InlineData("300")]
    public void Every_dpi_inside_FS07_section_10_1s_range_is_accepted(string value)
    {
        Read("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", value)
            .Dpi.ShouldBe(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("601")]
    [InlineData("95")]
    [InlineData("0")]
    [InlineData("1200")]
    public void A_dpi_outside_the_range_is_refused_and_the_message_says_it_is_not_clamped(string value)
    {
        // FS-07 §10.1: "out-of-range → invalid input, exit 3 (no silent clamping)". The word is in
        // the message because clamping is what a user who typed 1200 expects to have happened, and
        // a refusal they read as a clamp is a refusal they will not act on.
        UsageError error = Refuse("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", value);

        error.Message.ShouldContain(value, Case.Sensitive);
        error.Message.ShouldContain("96");
        error.Message.ShouldContain("600");
        error.Message.ShouldContain("clamped");
    }

    [Fact]
    public void The_dpi_range_this_reader_applies_is_the_one_FS10_section_2_prints()
    {
        // Two numbers, in two documents, and neither is allowed to move alone: §2's row prints the
        // range and FS-07 §10.1 restates it. Read out of the FS rather than copied, the way
        // CliGrammarContractTests reads the rest of the table.
        string row = CliTestPaths.Fs10Lines()
            .First(static line => line.StartsWith("| `--dpi`", StringComparison.Ordinal));

        row.ShouldContain(ConvertOptionsReader.MinimumDpi.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
        row.ShouldContain(ConvertOptionsReader.MaximumDpi.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("150.0")]
    [InlineData("-150")]
    [InlineData("")]
    public void A_dpi_that_is_not_a_whole_number_is_refused(string value)
    {
        Refuse("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", value)
            .Message.ShouldContain("whole number");
    }

    [Theory]
    [InlineData(" 150")]
    [InlineData("150 ")]
    [InlineData("+150")]
    [InlineData("1 50")]
    public void A_dpi_is_ASCII_digits_and_nothing_a_number_style_would_allow_around_them(string value)
    {
        // ReadDpi parses with NumberStyles.None and the invariant culture, and its comment states
        // the contract as three things: no sign, no group separator, no surrounding whitespace. The
        // rows above pin one of the three — '-150' is refused, and a plainer int.TryParse(value, out
        // dpi) would parse it to -150 and refuse it for the range instead, which reds them on the
        // message. Neither the sign's other half nor the whitespace half was held by anything:
        // widening the styles to AllowLeadingWhite | AllowTrailingWhite leaves this whole class
        // green while ' 150' silently becomes 150.
        //
        // Silently is the word that makes it a rule rather than a preference. The dpi reaches the
        // byte string FS-07 §8.2 hashes, so a value normalised here rather than refused is a run
        // whose echo says 150 for a command line that did not say 150 — and FS-07 §10.1's "no
        // silent clamping" is the same instruction one row up. PageSelectionTests pins exactly this
        // for --pages ('+1', '1 ,2', '1-5, 8'); this is the row that was missing for --dpi.
        Refuse("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", value)
            .Message.ShouldContain("whole number");
    }

    [Fact]
    public void The_refusal_that_needs_more_than_argv_states_its_argument_contracts()
    {
        // ForPageCount documents what it throws — an ArgumentNullException and an
        // ArgumentOutOfRangeException — and nothing exercised either. It is a public member of a
        // public static class, so the <exception> docs are the only contract a caller sees.
        //
        // Its sibling ForWorkbook was deleted with RE-992: FS-10 §2's "unknown name → exit 3" needs
        // the workbook, and the only two moments a host could ask are a second container open and
        // after the run — one wasteful, the other too late, since `--sheets Data,Nope` paginates.
        // The rule is Rendlio.Engine's UnknownSheetException now, raised as soon as PARSE has read a
        // sheet list, and its own argument contracts are asserted in Rendlio.Engine.Tests.
        var options = new ConvertOptions { Format = OutputFormat.Png, PngPattern = "page.png" };

        Should.Throw<ArgumentNullException>(
            () => ConvertOptionsReader.ForPageCount(null!, 1));
        Should.Throw<ArgumentOutOfRangeException>(
            () => ConvertOptionsReader.ForPageCount(options, -1));

        // Zero is not negative and is not multi-page: a document with no pages breaks no rule
        // ForPageCount enforces, and refusing it here would be inventing FS-10 OPEN-10's answer.
        ConvertOptionsReader.ForPageCount(options, 0).ShouldBeNull();
    }

    [Fact]
    public void A_png_pattern_reaches_the_echo_verbatim()
    {
        ConvertOptions options = Read(
            "in.xlsx", "-o", "pages", "--format", "png", "--png-pattern", "p{page}.png");

        options.PngPattern.ShouldBe("p{page}.png");
        Echo(options).ShouldContain("\"pngPattern\":\"p{page}.png\"", Case.Sensitive);
    }

    [Fact]
    public void An_empty_png_pattern_is_refused()
    {
        Refuse("in.xlsx", "-o", "pages", "--format", "png", "--png-pattern", "")
            .Message.ShouldContain("cannot be empty");
    }

    [Fact]
    public void A_title_reaches_the_echo_as_the_text_the_flag_carried()
    {
        ConvertOptions options = Read("in.xlsx", "-o", "out.pdf", "--title", "Q3 review");

        options.Title.ShouldBe("Q3 review");
        Echo(options).ShouldContain("\"title\":\"Q3 review\"", Case.Sensitive);
    }

    [Fact]
    public void A_title_that_was_not_given_stays_null_rather_than_becoming_the_inputs_stem()
    {
        // FS-10 §7.1's row for this option, and the reason it has one: FS-07 §9's default is the
        // input file name's stem, and the input is excluded from the form by class 1 so that a
        // piped run and a file-based run of the same bytes canonicalize identically. Resolving the
        // stem here would put a path fragment into an FS-07 §8.2 document ID — 'invoice.xlsx' and
        // a byte-identical copy called 'invoice-final.xlsx' would produce two IDs. FS-10 OPEN-8.
        Read("invoice.xlsx", "-o", "out.pdf").Title.ShouldBeNull();
        Echo(Read("invoice.xlsx", "-o", "out.pdf")).ShouldContain("\"title\":null", Case.Sensitive);

        Echo(Read("invoice.xlsx", "-o", "out.pdf"))
            .ShouldBe(Echo(Read("invoice-final.xlsx", "-o", "out.pdf")));
    }

    [Theory]
    [InlineData("-o")]
    [InlineData("--output")]
    public void Png_to_standard_output_is_refused_by_both_halves_of_the_reason(string output)
    {
        // FS-10 OPEN-9. §2's `-o` bullet admits '-' for "single-document formats only" and its
        // `--format` row makes png "one file per page"; the two together refuse this, and the
        // message says both so the user can see which half to change.
        UsageError error = Refuse("in.xlsx", output, "-", "--format", "png");

        error.Message.ShouldContain("standard output");
        error.Message.ShouldContain("one file per page");
    }

    [Theory]
    [InlineData("pdf")]
    [InlineData("pdfa")]
    public void A_single_document_format_may_still_be_written_to_standard_output(string format)
    {
        // The other side of the same rule, and the one that keeps the refusal from being a blanket
        // one: `cat in.xlsx | rendlio sheets convert - -o - > out.pdf` is an example §2 documents
        // verbatim.
        Read("-", "-o", "-", "--format", format).Format.ToToken().ShouldBe(format);
    }

    [Fact]
    public void Png_to_a_path_is_not_refused()
    {
        Read("in.xlsx", "-o", "pages", "--format", "png").Format.ShouldBe(OutputFormat.Png);
    }

    [Fact]
    public void The_first_refusal_is_the_one_reported_and_it_is_FS10_section_2s_row_order()
    {
        // Two bad values, one message. §2's order decides which, so that the answer is the table's
        // and not an accident of how the reader happens to be written.
        Refuse("in.xlsx", "-o", "out.bin", "--dpi", "601", "--format", "jpeg")
            .Message.ShouldContain("--format");
    }

    [Fact]
    public void A_repeated_row_is_read_as_its_last_occurrence_and_that_is_visible_in_the_echo()
    {
        // FS-10 OPEN-5 leaves the repeat rule open and the parser keeps every occurrence, so this
        // is not a ruling: it is a record of what ValueOf does today, and OPEN-5's own note says
        // whichever way it goes "it is visible in the §7.1 echo". If OPEN-5 settles the other way,
        // this test is the one that has to move.
        Read("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", "200", "--dpi", "300")
            .Dpi.ShouldBe(300);
    }

    [Fact]
    public void A_repeated_row_whose_last_occurrence_is_valid_is_still_refused_for_the_bad_one()
    {
        // The half of OPEN-5 that must not depend on the ruling: `--dpi 700 --dpi 300` is refused
        // whichever occurrence a later ruling picks, because 700 is not a dpi under any of them.
        // Nothing here decides last-wins; it decides that an inadmissible value is never silently
        // dropped by being written twice.
        Refuse("in.xlsx", "-o", "out.png", "--format", "png", "--dpi", "700", "--dpi", "300")
            .Message.ShouldContain("700", Case.Sensitive);
    }

    [Fact]
    public void A_null_command_line_is_refused()
    {
        Should.Throw<ArgumentNullException>(
            () => ConvertOptionsReader.TryRead(null!, CliRun.Host, out _, out _));
    }

    /// <summary>Reads a command line that FS-10 §2 admits.</summary>
    private static ConvertOptions Read(params string[] argv)
    {
        ConvertOptionsReader.TryRead(
            Parse(argv),
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return options!;
    }

    /// <summary>Reads a command line that FS-10 §2 does not, and returns why.</summary>
    private static UsageError Refuse(params string[] argv)
    {
        ConvertOptionsReader.TryRead(
            Parse(argv),
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeFalse(
                $"'{string.Join(' ', argv)}' should not be admitted by FS-10 §2.");

        options.ShouldBeNull();
        return error!;
    }

    private static ParsedCommandLine Parse(string[] argv)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            argv,
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }

    /// <summary>The run's FS-10 §7.1 canonical options, as a report or a document ID would carry them.</summary>
    private static string Echo(ConvertOptions options) =>
        CanonicalOptions.ToJson(options, ResourceLimits.Defaults);
}
