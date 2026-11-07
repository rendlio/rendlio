using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli;

/// <summary>
/// <c>rendlio sheets fonts list [--fonts-dir …]</c> — FS-10 §3's resolved font table: family →
/// source, path, and the FS-06 §3 metric-substitute mapping.
/// </summary>
/// <remarks>
/// <para>
/// §3 states what this command is <em>for</em> in the same sentence it defines it: "supports
/// support" — run it and paste the output. So the table is written for a person reading it in a
/// support thread, and it lists everything the six-step order could reach rather than only the
/// faces a particular workbook happened to ask for. It resolves nothing: FS-06 §1's steps 4–6
/// answer a request, and there is no request here.
/// </para>
/// <para>
/// The three headings mirror the steps, so a missing font is diagnosed by reading down: step 1 says
/// which directories were scanned, step 2 whether the platform's fonts were admitted at all, step 3
/// is always there. That is also why a face the fsType gate excludes is printed and marked rather
/// than dropped — the one answer this command must never give is silence about a file the user can
/// see on disk.
/// </para>
/// </remarks>
public static class FontsCommand
{
    /// <summary>The word FS-10 §3 prints for FS-06 §1 step 1.</summary>
    public const string UserSource = "user";

    /// <summary>The word FS-10 §3 prints for FS-06 §1 step 2.</summary>
    public const string SystemSource = "system";

    /// <summary>The word FS-10 §3 prints for FS-06 §1 step 3.</summary>
    public const string BundledSource = "bundled";

    /// <summary>What a row says of a face FS-06 §1's fsType gate keeps out of resolution.</summary>
    public const string RestrictedNote = "(fsType: not used)";

    /// <summary>Column width for the family name.</summary>
    private const int FamilyColumn = 26;

    /// <summary>Column width for the style word.</summary>
    private const int StyleColumn = 13;

    /// <summary>Column width for the source word.</summary>
    private const int SourceColumn = 9;

    /// <summary>
    /// Runs <c>fonts list</c>.
    /// </summary>
    /// <param name="diagnostics">Where the table goes — stderr, per FS-10 §1 and OPEN-6.</param>
    /// <param name="rest">The tokens after <c>fonts</c>.</param>
    /// <param name="host">
    /// What the run reads from outside its arguments: the FS-12 §16 policy, and the environment
    /// FS-06 §1 step 1's <c>RENDLIO_FONTS_DIR</c> arrives through. The variable reaches this
    /// command and not only <c>convert</c> because FS-10 §3 states what the command is for — "run
    /// it and paste the output" — and a table that listed the directories a <em>conversion</em>
    /// would not scan, or omitted the ones it would, is a support answer that sends the reader the
    /// wrong way.
    /// </param>
    /// <returns>0, or the FS-10 §4 usage code when the command line or the sandbox refuses it.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static int Run(TextWriter diagnostics, IReadOnlyList<string> rest, CliHost host)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(rest);
        ArgumentNullException.ThrowIfNull(host);

        SandboxPolicy sandbox = host.Sandbox;

        if (rest.Count == 0 || !string.Equals(rest[0], CliGrammar.ListSubcommand, StringComparison.Ordinal))
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                rest.Count == 0
                    ? $"'{CliGrammar.Fonts}' needs a subcommand: "
                        + $"'{CliGrammar.Fonts} {CliGrammar.ListSubcommand}'"
                    : $"'{CliGrammar.Fonts}' has one subcommand, "
                        + $"'{CliGrammar.ListSubcommand}'; '{rest[0]}' is not it"));
        }

        if (!CommandLineParser.TryParse(
                CliGrammar.Fonts,
                CliGrammar.FontsListOptionTable,
                [.. rest.Skip(1)],
                out ParsedCommandLine? commandLine,
                out UsageError? error))
        {
            return CliDiagnostics.Refuse(diagnostics, error);
        }

        if (commandLine.Arguments.Count > 0)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"unexpected argument '{commandLine.Arguments[0]}'; "
                + $"'{CliGrammar.Fonts} {CliGrammar.ListSubcommand}' takes options only",
                CliGrammar.Fonts));
        }

        // FS-12 §16, before anything is scanned. Both flags are deny-list rows, and §16 refuses
        // each option on its own, so a command line carrying both is told about both. The surfacing
        // is SandboxRefusal's, shared with `convert`: §16's "one per refused option" is one rule
        // and belongs in one place.
        if (SandboxRefusal.For(sandbox, commandLine, host) is { Count: > 0 } denials)
        {
            return SandboxRefusal.Refuse(diagnostics, denials);
        }

        // FS-10 §7's environment layer, through the same resolver `convert` and `diagnose` use
        // rather than by reading the one row this command spends. The rule is
        // ConvertOptionsReader's own — "a variable the host set wrong is wrong for every
        // invocation" — and reading RENDLIO_FONTS_DIR here while leaving RENDLIO_CULTURE
        // unvalidated would be this binary's one counter-example to it, in the command FS-10 §3
        // points support at: `RENDLIO_CULTURE=xx-XX rendlio sheets fonts list` would print a table
        // and exit 0 where both other commands exit 3, and the operator's next run would be the
        // conversion that refuses.
        if (!ConvertOptionsReader.TryReadEnvironment(
                host,
                out EnvironmentOptions? environment,
                out UsageError? misconfigured))
        {
            return CliDiagnostics.Refuse(diagnostics, misconfigured);
        }

        string[] flagged =
        [
            .. commandLine.Options
                .Where(static option => string.Equals(
                    option.Option.Name,
                    CliGrammar.FontsDirOption,
                    StringComparison.Ordinal))
                .Select(static option => option.Value)
                .OfType<string>(),
        ];

        // FS-10 §7's precedence for this row, spelled by FS-06 §1 step 1 itself: "--fonts-dir
        // (CLI) or RENDLIO_FONTS_DIR (env; CLI flag wins)". Resolved the same way `convert`
        // resolves it (ConvertOptionsReader.TryReadDirectories) — the flag's list replaces the
        // variable's rather than extending it — because this table's whole job is to say what a
        // conversion would scan.
        IReadOnlyList<string> directories = flagged.Length > 0 ? flagged : environment.FontsDirs;

        var options = new FontResolverOptions
        {
            FontDirectories = directories,
            UseSystemFonts = commandLine.Has(CliGrammar.UseSystemFontsOption),
            Sandbox = sandbox,
        };

        // A resolver rather than a second scanner, so the table is FS-06 §1's own sources in
        // FS-06 §1's own order. The accumulator is here because the scan reports W5007 for a file
        // it cannot read and FontResolver has nowhere else to put it; the warnings are printed
        // below, which is exactly what a support paste needs to carry.
        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(options, report);
        IReadOnlyList<FontFaceListing> faces = resolver.Inventory();

        WriteSources(diagnostics, options, faces);
        WriteFaces(diagnostics, faces);
        WriteSubstitutions(diagnostics);
        WriteWarnings(diagnostics, report);

        return ReportStatus.Success.ToExitCode();
    }

    /// <summary>The word FS-10 §3 prints for an FS-06 §1 source.</summary>
    /// <param name="source">The source a face came from.</param>
    /// <returns>One of <c>user</c>, <c>system</c>, <c>bundled</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is one of the three <see cref="FontSource"/> members that name a resolution
    /// outcome rather than a source, which an inventory never produces.
    /// </exception>
    public static string Describe(FontSource source) => source switch
    {
        FontSource.UserDir => UserSource,
        FontSource.System => SystemSource,
        FontSource.Bundled => BundledSource,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    private static void WriteSources(
        TextWriter diagnostics,
        FontResolverOptions options,
        IReadOnlyList<FontFaceListing> faces)
    {
        diagnostics.WriteLine("font sources (FS-06 section 1, first hit wins):");

        if (!options.Sandbox.AllowsUserFontDirectories)
        {
            diagnostics.WriteLine("  1 user directories   skipped: sandbox mode (RENDLIO_SANDBOX=1)");
        }
        else if (options.FontDirectories.Count == 0)
        {
            diagnostics.WriteLine(
                $"  1 user directories   none ({CliGrammar.FontsDirOption} <path>, repeatable)");
        }
        else
        {
            foreach (string directory in options.FontDirectories)
            {
                diagnostics.WriteLine($"  1 user directory     {directory}");
            }
        }

        if (!options.Sandbox.AllowsSystemFonts)
        {
            diagnostics.WriteLine("  2 system fonts       skipped: sandbox mode (RENDLIO_SANDBOX=1)");
        }
        else if (options.UseSystemFonts)
        {
            diagnostics.WriteLine($"  2 system fonts       on ({CliGrammar.UseSystemFontsOption})");
        }
        else
        {
            diagnostics.WriteLine(
                $"  2 system fonts       off; pass {CliGrammar.UseSystemFontsOption} to add them");
        }

        diagnostics.WriteLine(
            "  3 bundled            "
            + string.Join(", ", BundledFonts.Faces.Select(static face => face.Family).Distinct(StringComparer.Ordinal))
            + " (SIL OFL 1.1)");
        diagnostics.WriteLine(
            "  4 metric substitutes see below; 5 script fallback and 6 last resort answer a "
            + "request, so neither lists faces");
        diagnostics.WriteLine();
        diagnostics.WriteLine(
            faces.Count.ToString(CultureInfo.InvariantCulture) + " face(s) resolvable:");
    }

    private static void WriteFaces(TextWriter diagnostics, IReadOnlyList<FontFaceListing> faces)
    {
        foreach (FontFaceListing face in faces)
        {
            diagnostics.WriteLine(
                "  "
                + Pad(face.Family, FamilyColumn)
                + Pad(TextWarnings.DescribeStyle(face.Bold, face.Italic), StyleColumn)
                + Pad(Describe(face.Source), SourceColumn)
                + face.Location
                + (face.EmbeddingRestricted ? "  " + RestrictedNote : string.Empty));
        }
    }

    private static void WriteSubstitutions(TextWriter diagnostics)
    {
        diagnostics.WriteLine();
        diagnostics.WriteLine("metric substitutions (FS-06 section 3):");

        foreach (MetricSubstitutionRow row in MetricSubstitutionTable.Published)
        {
            diagnostics.WriteLine(
                "  "
                + Pad(string.Join(", ", row.RequestedFamilies), FamilyColumn)
                + Pad("-> " + row.UsedFamily, StyleColumn + SourceColumn)
                + row.Reason.ToToken());
        }
    }

    private static void WriteWarnings(TextWriter diagnostics, ReportBuilder report)
    {
        // Sealed only to read the warnings back in FS-09 §6's order — ReportBuilder publishes them
        // no other way, and a fonts listing has no run to describe, which is why the envelope below
        // is the empty one rather than a description of anything.
        IReadOnlyList<ReportWarning> warnings = report.Build(EmptyEnvelope).Warnings;
        if (warnings.Count == 0)
        {
            return;
        }

        diagnostics.WriteLine();
        foreach (ReportWarning warning in warnings)
        {
            diagnostics.WriteLine($"  ! {warning.Code}: {warning.Message}");
        }
    }

    /// <summary>
    /// The envelope <see cref="WriteWarnings"/> seals with: no input, no options, no timings.
    /// </summary>
    /// <remarks>
    /// <c>fonts list</c> reads no workbook, so there is nothing for an envelope to describe and
    /// nothing here is ever written to a file — the sealed report exists for the length of one
    /// property read. The mode is diagnose so that nothing is filtered on the way out (FS-09 §3).
    /// </remarks>
    private static ReportEnvelope EmptyEnvelope => new(
        RendlioBuild.Engine,
        new InputInfo(new string('0', 64), 0, null),
        new JsonObject(),
        ReportMode.Diagnose,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero);

    /// <summary>
    /// One column: the value and at least one space, so a row wraps rather than running two cells
    /// together. Same rule, and the same reason, as <see cref="Usage"/>'s.
    /// </summary>
    private static string Pad(string value, int width) =>
        value + new string(' ', Math.Max(1, width - value.Length));
}
