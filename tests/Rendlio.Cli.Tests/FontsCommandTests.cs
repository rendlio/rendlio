using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>rendlio sheets fonts list</c> — FS-10 §3's resolved font table, and the FS-12 §16 refusals
/// that stand between it and a sandboxed run.
/// </summary>
public sealed class FontsCommandTests
{
    private static readonly int Ok = ReportStatus.Success.ToExitCode();
    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();

    [Fact]
    public void The_table_names_every_bundled_face_with_its_family_style_source_and_path()
    {
        var run = CliRun.Of("sheets", "fonts", "list");

        run.ExitCode.ShouldBe(Ok);

        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            run.Diagnostics.ShouldContain(
                face.ResourceName,
                Case.Sensitive,
                "FS-10 §3 asks the table for a path, and a bundled face's is its resource name "
                + "(FS-10 OPEN-7).");
        }

        run.Diagnostics.ShouldContain("Carlito");
        run.Diagnostics.ShouldContain("Caladea");
        run.Diagnostics.ShouldContain(FontsCommand.BundledSource);
    }

    [Fact]
    public void The_table_carries_FS06_section_3s_metric_substitution_mapping()
    {
        // §3's third column. Read off MetricSubstitutionTable rather than retyped, so a row added
        // to FS-06 §3 appears here the day it is implemented.
        var run = CliRun.Of("sheets", "fonts", "list");

        foreach (MetricSubstitutionRow row in MetricSubstitutionTable.Published)
        {
            foreach (string requested in row.RequestedFamilies)
            {
                run.Diagnostics.ShouldContain(requested, Case.Sensitive);
            }

            run.Diagnostics.ShouldContain(row.UsedFamily, Case.Sensitive);
            run.Diagnostics.ShouldContain(row.Reason.ToToken(), Case.Sensitive);
        }
    }

    [Fact]
    public void The_table_says_which_of_FS06_section_1s_steps_ran()
    {
        // §3's stated purpose is support — "run it and paste the output" — so a missing font is
        // diagnosed by reading down the steps, and the sources have to say whether they were
        // consulted at all.
        var run = CliRun.Of("sheets", "fonts", "list");

        run.Diagnostics.ShouldContain(CliGrammar.FontsDirOption);
        run.Diagnostics.ShouldContain(CliGrammar.UseSystemFontsOption);
    }

    [Fact]
    public void A_user_directory_is_scanned_and_its_faces_are_listed_before_the_bundled_ones()
    {
        // FS-06 §1's order, first hit wins: step 1 before step 3.
        string directory = Path.Combine(
            Path.GetTempPath(),
            "rendlio-fonts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            string face = Path.Combine(directory, "Bundled-Copy.ttf");
            File.WriteAllBytes(face, BundledFonts.Faces[0].ReadBytes());

            var run = CliRun.Of("sheets", "fonts", "list", CliGrammar.FontsDirOption, directory);

            run.ExitCode.ShouldBe(Ok);
            run.Diagnostics.ShouldContain(face, Case.Sensitive, "step 1 prints the full path.");
            run.Diagnostics.ShouldContain(FontsCommand.UserSource);

            run.Diagnostics.IndexOf(FontsCommand.UserSource, StringComparison.Ordinal)
                .ShouldBeLessThan(
                    run.Diagnostics.IndexOf(
                        BundledFonts.Faces[0].ResourceName,
                        StringComparison.Ordinal),
                    "FS-06 §1 resolves step 1 before step 3, and the table is that order.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void A_file_the_scan_cannot_read_is_reported_rather_than_dropped_in_silence()
    {
        // FS-06 §1 step 1: W5007 and a skip. A support paste has to carry it, or the user's font
        // is simply absent from the table with no reason given.
        string directory = Path.Combine(
            Path.GetTempPath(),
            "rendlio-fonts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            File.WriteAllText(Path.Combine(directory, "not-a-font.ttf"), "PK nope");

            var run = CliRun.Of("sheets", "fonts", "list", CliGrammar.FontsDirOption, directory);

            run.ExitCode.ShouldBe(Ok, "an unreadable file in a fonts directory is not a usage error.");
            run.Diagnostics.ShouldContain(TextWarnings.FontFileUnreadable);
            run.Diagnostics.ShouldContain("not-a-font.ttf");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("--fonts-dir", "/somewhere")]
    [InlineData("--use-system-fonts", null)]
    public void The_sandbox_refuses_both_font_source_flags_with_W8112(string flag, string? value)
    {
        // FS-12 §16.1–2: the flags that ask for a non-bundled font source are refused up front,
        // exit 3, whatever the flag would have found.
        string[] args = value is null
            ? ["sheets", "fonts", "list", flag]
            : ["sheets", "fonts", "list", flag, value];

        var run = CliRun.With(SandboxPolicy.On, args);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(SecurityWarnings.SandboxOptionDisabled);
        run.Diagnostics.ShouldContain(flag);
    }

    [Fact]
    public void The_sandbox_refuses_both_flags_at_once_rather_than_whichever_was_read_first()
    {
        // FS-12 §16 refuses each option on its own, so a command line carrying two is told about
        // two — SandboxPolicy.Validate's own contract.
        var run = CliRun.With(
            SandboxPolicy.On,
            "sheets",
            "fonts",
            "list",
            CliGrammar.FontsDirOption,
            "/somewhere",
            CliGrammar.UseSystemFontsOption);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.FontsDirOption);
        run.Diagnostics.ShouldContain(CliGrammar.UseSystemFontsOption);
    }

    [Fact]
    public void A_sandboxed_listing_with_no_flags_shows_the_bundled_set_and_says_the_rest_was_skipped()
    {
        // FS-12 §16, §12.4: steps 1–2 are skipped from the capability rather than from the options,
        // so a sandboxed run lists the bundled eight and nothing else.
        var run = CliRun.With(SandboxPolicy.On, "sheets", "fonts", "list");

        run.ExitCode.ShouldBe(Ok);
        run.Diagnostics.ShouldContain("RENDLIO_SANDBOX=1");
        run.Diagnostics.ShouldContain(BundledFonts.Faces[0].ResourceName, Case.Sensitive);
    }

    [Fact]
    public void The_subcommand_is_required_and_is_the_only_one_FS10_section_3_gives()
    {
        CliRun.Of("sheets", "fonts").ExitCode.ShouldBe(InvalidUsage);
        CliRun.Of("sheets", "fonts").Diagnostics.ShouldContain(
            $"'{CliGrammar.Fonts} {CliGrammar.ListSubcommand}'");

        var wrong = CliRun.Of("sheets", "fonts", "show");
        wrong.ExitCode.ShouldBe(InvalidUsage);
        wrong.Diagnostics.ShouldContain("'show' is not it");

        CliTestPaths.Fs10Section(3).ShouldContain(
            $"`{CliGrammar.Binary} {CliGrammar.ProductSegment} {CliGrammar.Fonts} "
            + $"{CliGrammar.ListSubcommand} [{CliGrammar.FontsDirOption} ",
            Case.Sensitive);
    }

    [Fact]
    public void A_positional_argument_is_refused()
    {
        var run = CliRun.Of("sheets", "fonts", "list", "Calibri");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("unexpected argument 'Calibri'");
    }

    [Fact]
    public void The_three_source_words_are_the_ones_FS10_section_3_prints()
    {
        CliTestPaths.Fs10Section(3).ShouldContain(
            $"({FontsCommand.BundledSource}/{FontsCommand.UserSource}/{FontsCommand.SystemSource})",
            Case.Sensitive);

        FontsCommand.Describe(FontSource.UserDir).ShouldBe(FontsCommand.UserSource);
        FontsCommand.Describe(FontSource.System).ShouldBe(FontsCommand.SystemSource);
        FontsCommand.Describe(FontSource.Bundled).ShouldBe(FontsCommand.BundledSource);

        // The other three FontSource values name a resolution outcome, not a source, so an
        // inventory never produces one and this method refuses to invent a word for it.
        Should.Throw<ArgumentOutOfRangeException>(
            () => FontsCommand.Describe(FontSource.LastResort));
    }
}
