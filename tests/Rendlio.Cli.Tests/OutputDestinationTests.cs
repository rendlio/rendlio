using Rendlio.Engine;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2's <c>-o</c>, refused before the input is opened — <see cref="OutputDestination"/>.
/// </summary>
/// <remarks>
/// <para>
/// A suite of its own because the member is a public one on a shipped assembly and nothing
/// exercised it: every branch below was reachable only through a whole <c>convert</c> invocation,
/// and no row of this project drove one at a destination that could not work. The four refusals it
/// makes are the four FS-10 §4's exit-3 row has to name — an absent parent directory, a path that
/// is itself a directory, a name already carrying FS-12 §10.1's temp suffix, and a
/// <c>--format png</c> run whose <c>-o</c> is not a directory that exists (FS-10 <b>OPEN-21</b>).
/// </para>
/// <para>
/// <b>Every path here is built with <see cref="Path.Combine(string, string)"/> under a temp
/// directory of this suite's own.</b> The three APIs under test — <see cref="Path.GetDirectoryName(string)"/>,
/// <see cref="Directory.Exists"/> and <see cref="File.Exists"/> — are all row 2 of
/// <c>docs/DEVELOPMENT.md</c> §6's platform checklist, so a literal <c>\</c> or a rooted POSIX
/// path in an assertion would be asserting the separator rather than the rule.
/// </para>
/// </remarks>
public sealed class OutputDestinationTests : IDisposable
{
    /// <summary>A directory that really exists, for the admitted rows.</summary>
    private readonly string _directory =
        Directory.CreateTempSubdirectory("rendlio-output-destination-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    [InlineData(OutputFormat.Png)]
    public void The_stream_token_is_admitted_whatever_the_format(OutputFormat format)
    {
        // FS-10 §2's `-` is a stream and not a path, so none of the path questions below applies to
        // it — and `png` is admitted HERE deliberately: the collision between `-o -` and "one file
        // per page" is FS-10 OPEN-9's, answered from argv alone by ConvertOptionsReader before this
        // is reached (PNG/cli-pages row 9). A second refusal here would be a second answer to it,
        // and the row that owns it would stop being the row that decides.
        OutputDestination.Refuse(CliGrammar.StreamToken, format).ShouldBeNull();
    }

    [Fact]
    public void Standard_output_is_the_stream_token_exactly_and_nothing_near_it()
    {
        OutputDestination.IsStandardOutput(CliGrammar.StreamToken).ShouldBeTrue();

        // Ordinal and whole-token: a value that merely starts with or contains `-` is a path. The
        // consequence of getting this wrong is FS-10 §1's, not a message's — a run misread as
        // `-o -` puts a PDF on the process's standard output.
        OutputDestination.IsStandardOutput(null).ShouldBeFalse();
        OutputDestination.IsStandardOutput(string.Empty).ShouldBeFalse();
        OutputDestination.IsStandardOutput(" -").ShouldBeFalse();
        OutputDestination.IsStandardOutput("--").ShouldBeFalse();
        OutputDestination.IsStandardOutput("-o").ShouldBeFalse();
        OutputDestination.IsStandardOutput("out.pdf").ShouldBeFalse();
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.Png)]
    public void An_empty_destination_is_refused_and_offers_the_stream_token(OutputFormat format)
    {
        // `-o ""` parses — the option table takes a value and the empty string is one — so the
        // grammar's own "requires an output" never fires and this is the only thing between it and
        // a run. Both formats, because the empty string is neither a file nor a directory and the
        // branch is ahead of the split.
        UsageError refusal = OutputDestination.Refuse(string.Empty, format).ShouldNotBeNull();

        refusal.Message.ShouldContain(CliGrammar.OutputOption, Case.Sensitive);
        refusal.Message.ShouldContain(
            CliGrammar.StreamToken,
            Case.Sensitive,
            "FS-10 §4's exit-3 row asks for the remedy beside the diagnosis, and the two things "
            + "`-o` takes are a path and the stream token.");
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void A_document_under_a_directory_that_exists_is_admitted(OutputFormat format)
    {
        OutputDestination.Refuse(Path.Combine(_directory, "out.pdf"), format).ShouldBeNull();
    }

    [Fact]
    public void A_document_named_without_any_directory_at_all_is_admitted()
    {
        // Path.GetDirectoryName("out.pdf") is the empty string rather than null — the current
        // directory said by omission — and the pre-flight has to admit it: `-o out.pdf` is the
        // shape every FS-10 §2 example is written in. A check that asked Directory.Exists("") of it
        // would refuse the documented invocation, which is what the `directory.Length > 0` guard
        // in RefuseFile exists for and what nothing measured.
        OutputDestination.Refuse("out.pdf", OutputFormat.Pdf).ShouldBeNull();
    }

    [Fact]
    public void A_document_whose_parent_directory_is_not_there_is_refused_and_names_it()
    {
        string absent = Path.Combine(_directory, "nowhere");
        string destination = Path.Combine(absent, "out.pdf");

        UsageError refusal = OutputDestination.Refuse(destination, OutputFormat.Pdf)
            .ShouldNotBeNull(
                "FS-12 §10 promotes the document at the very end, so a destination that was never "
                + "going to work is discovered after a whole conversion unless it is checked here.");

        refusal.Message.ShouldContain(
            absent,
            Case.Sensitive,
            "FS-10 §4's exit-3 row asks for exactly what is wrong, and what is wrong is the "
            + "directory rather than the file name the user chose for the document.");
        refusal.Message.ShouldContain(destination, Case.Sensitive);
    }

    [Fact]
    public void A_document_path_that_is_itself_a_directory_is_refused()
    {
        UsageError refusal = OutputDestination.Refuse(_directory, OutputFormat.Pdf).ShouldNotBeNull();

        refusal.Message.ShouldContain(_directory, Case.Sensitive);
        refusal.Message.ShouldContain(
            CliGrammar.ShortOutputOption,
            Case.Sensitive,
            "the remedy is that `-o` names the document itself for this format — the same flag "
            + "means a directory only under `--format png` (FS-10 OPEN-21), so the message has to "
            + "say which of the two it is talking about.");
    }

    [Fact]
    public void A_document_named_with_FS12_section_10_1s_temp_suffix_is_refused()
    {
        // The one refusal here that is not about a directory, and the only one whose absence would
        // destroy a file rather than fail a run: FS-12 §10.1 writes to `<path>.rendlio-partial` and
        // deletes a leftover of that name before it starts, so a destination already carrying the
        // suffix would name its own temp file — the write would delete what it was about to
        // produce, and anything already at that name with it.
        string destination = Path.Combine(_directory, "out.pdf" + PartialOutputScope.PartialSuffix);

        UsageError refusal = OutputDestination.Refuse(destination, OutputFormat.Pdf).ShouldNotBeNull();

        refusal.Message.ShouldContain(PartialOutputScope.PartialSuffix, Case.Sensitive);
        refusal.Message.ShouldContain(destination, Case.Sensitive);
    }

    [Fact]
    public void A_directory_carrying_the_temp_suffix_is_refused_as_a_directory()
    {
        // Both refusals are true of it and the order decides which one the user reads. The
        // directory check is first, and it is the better answer: a path that is a directory cannot
        // be a document whatever it is called, and telling the user about a suffix would send them
        // to rename something the run could not have written to under any name.
        string destination = Path.Combine(_directory, "pages" + PartialOutputScope.PartialSuffix);
        Directory.CreateDirectory(destination);

        UsageError refusal = OutputDestination.Refuse(destination, OutputFormat.Pdf).ShouldNotBeNull();

        refusal.Message.ShouldContain(CliGrammar.ShortOutputOption, Case.Sensitive);

        // By the suffix refusal's own words rather than by the suffix, which is in the path this
        // message quotes and would match either way.
        refusal.Message.ShouldNotContain(
            "the suffix a run writes",
            Case.Sensitive,
            "the directory check is first, and it is the better answer of the two.");
    }

    [Fact]
    public void A_png_run_writes_into_a_directory_that_already_exists()
    {
        // FS-10 OPEN-21's shipped fallback, both halves. The directory is not created here — FS-10
        // §2 says nothing about creating anything, and a run that made a tree the user did not ask
        // for would leave it behind on a failure that promoted no page.
        OutputDestination.Refuse(_directory, OutputFormat.Png).ShouldBeNull();

        string absent = Path.Combine(_directory, "thumbs");
        UsageError refusal = OutputDestination.Refuse(absent, OutputFormat.Png).ShouldNotBeNull();

        refusal.Message.ShouldContain(absent, Case.Sensitive);
        refusal.Message.ShouldContain(
            "create it",
            Case.Sensitive,
            "FS-10 §4's exit-3 row asks for the remedy, and for this one the remedy is the "
            + "directory the run will not make.");
    }

    [Fact]
    public void A_png_run_whose_output_is_a_file_is_refused_and_names_the_flag_that_made_it_a_directory()
    {
        string file = Path.Combine(_directory, "thumbs");
        File.WriteAllBytes(file, [0]);

        UsageError refusal = OutputDestination.Refuse(file, OutputFormat.Png).ShouldNotBeNull();

        refusal.Message.ShouldContain(file, Case.Sensitive);
        refusal.Message.ShouldContain(
            CliGrammar.FormatOption + " " + OutputFormat.Png.ToToken(),
            Case.Sensitive,
            "a user who passed a document path is reading a refusal about a directory, so the "
            + "message has to name the option that changed what `-o` means. The grammar's own row "
            + "and the enum's own token compose it, so a renamed flag cannot leave it quoting one "
            + "the parser no longer knows.");
    }

    [Fact]
    public void Every_refusal_sends_the_reader_to_converts_own_option_table()
    {
        // FS-10 §4's exit-3 row is a usage error, and a usage error's remedy in this binary is the
        // command's option block. A refusal carrying no `OptionsFor` prints the diagnosis and then
        // no table at all, which is the failure this catches for all five at once.
        string absent = Path.Combine(_directory, "nowhere");

        UsageError?[] refusals =
        [
            OutputDestination.Refuse(string.Empty, OutputFormat.Pdf),
            OutputDestination.Refuse(Path.Combine(absent, "out.pdf"), OutputFormat.Pdf),
            OutputDestination.Refuse(_directory, OutputFormat.Pdf),
            OutputDestination.Refuse(
                Path.Combine(_directory, "out.pdf" + PartialOutputScope.PartialSuffix),
                OutputFormat.Pdf),
            OutputDestination.Refuse(absent, OutputFormat.Png),
        ];

        refusals.ShouldAllBe(static refusal => refusal != null);
        refusals.Select(static refusal => refusal!.OptionsFor)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([CliGrammar.Convert]);
    }

    [Fact]
    public void The_pre_flight_states_its_argument_contract()
    {
        // `Refuse` is a public member of a public static class and its <exception> doc is the only
        // contract a caller outside this binary sees. `IsStandardOutput` takes a nullable and
        // documents no throw, which is the other half of the same claim.
        Should.Throw<ArgumentNullException>(
            () => OutputDestination.Refuse(null!, OutputFormat.Pdf));

        Should.NotThrow(() => OutputDestination.IsStandardOutput(null));
    }
}
