using System.Globalization;
using Rendlio.Engine;
using Rendlio.Ooxml;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §1 grammar, as data: the binary name, the reserved product segment, the five commands,
/// and the FS-10 §2 option table for <c>convert</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>rendlio sheets &lt;command&gt;</c>. The <c>sheets</c> segment is <b>reserved now and required
/// in the documented grammar</b> and this binary serves one product, so there is deliberately no
/// dispatcher behind it: <see cref="ProductSegment"/> is a literal the parser matches and nothing
/// keys off it. FS-10 §1 says so outright, and URS Addendum A2 defers multi-product plumbing until
/// a sibling engine ships. <c>rendlio --version</c> stays valid top-level.
/// </para>
/// <para>
/// The table is the single model of the surface: the parser's arity, a usage error's help, and the
/// FS-10 §8 <c>cli-spec.json</c> the docs site renders from all come from these rows.
/// <c>CliGrammarContractTests</c> holds it against FS-10 §2 itself — a row added to the FS with no
/// row here, or the reverse, fails.
/// </para>
/// </remarks>
public static class CliGrammar
{
    /// <summary>The executable's name. Not what a user types after it (FS-10 §8).</summary>
    public const string Binary = "rendlio";

    /// <summary>
    /// The product segment of <c>rendlio sheets &lt;verb&gt;</c> — the machine product id of URS
    /// Addendum A2, reserved and required.
    /// </summary>
    public const string ProductSegment = "sheets";

    /// <summary>The top-level flag FS-10 §1 keeps valid without the product segment.</summary>
    public const string VersionFlag = "--version";

    /// <summary>FS-10 §2's <c>convert</c>.</summary>
    public const string Convert = "convert";

    /// <summary>FS-10 §3's <c>diagnose</c>.</summary>
    public const string Diagnose = "diagnose";

    /// <summary>FS-10 §3's <c>license</c>.</summary>
    public const string License = "license";

    /// <summary>FS-10 §3's <c>fonts</c>.</summary>
    public const string Fonts = "fonts";

    /// <summary>FS-10 §3's <c>version</c>.</summary>
    public const string Version = "version";

    /// <summary>
    /// The token FS-10 §2 gives both sides of a conversion for a stream: stdin as the input, stdout
    /// as the output.
    /// </summary>
    public const string StreamToken = "-";

    /// <summary>FS-10 §2's <c>--output</c>. The one option the grammar itself requires.</summary>
    public const string OutputOption = "--output";

    /// <summary>FS-10 §2's <c>-o</c>, the one short alias the option table carries.</summary>
    public const string ShortOutputOption = "-o";

    /// <summary>The five commands, in FS-10 §1's order.</summary>
    public static IReadOnlyList<CliCommand> CommandTable { get; } =
    [
        new()
        {
            Name = Convert,
            Arguments = "<input> -o <output> [options]",
            Help = "render a workbook to PDF, PDF/A-2b or PNG",
        },
        new()
        {
            Name = Diagnose,
            Arguments = "<input> [options]",
            Help = "report what a workbook contains; writes no document",
        },
        new()
        {
            Name = License,
            Arguments = "info | validate <file>",
            Help = "show the licence in force, or check one",
        },
        new()
        {
            Name = Fonts,
            Arguments = "list [options]",
            Help = "show the resolved font table",
        },
        new()
        {
            Name = Version,
            Arguments = string.Empty,
            Help = "print this build's version banner",
        },
    ];

    /// <summary>
    /// The FS-10 §2 option table for <c>convert</c>, in the order §2 lists it — <c>-o</c> first,
    /// which §2 states in prose above the table, then the table's own rows top to bottom.
    /// </summary>
    public static IReadOnlyList<CliOption> ConvertOptionTable { get; } =
    [
        new()
        {
            Name = OutputOption,
            ShortName = ShortOutputOption,
            Value = OptionValue.Path,
            Help = "where to write; '-' for stdout (single-document formats only)",
        },
        new()
        {
            Name = "--format",
            Value = OptionValue.Choice,
            Choices = [.. Enum.GetValues<OutputFormat>().Select(static format => format.ToToken())],
            Default = OutputFormat.Pdf.ToToken(),
            Help = "output format; the output path's extension never infers it",
        },
        new()
        {
            Name = "--pages",
            Value = OptionValue.Text,
            Default = ConvertOptions.AllPages,
            Help = "page selection after pagination, e.g. 1-5,8",
        },
        new()
        {
            Name = "--sheets",
            Value = OptionValue.Text,
            Help = "sheet filter by name, exact and case-sensitive; default is every sheet with print content",
        },
        new()
        {
            Name = "--dpi",
            Value = OptionValue.Number,
            Default = ConvertOptions.DefaultDpi.ToString(Invariant),
            Help = "raster resolution 96-600, PNG only",
        },
        new()
        {
            Name = "--png-pattern",
            Value = OptionValue.Text,
            Default = ConvertOptions.DefaultPngPattern,
            Help = "PNG file names; tokens {stem}, {page}, {pages}",
        },
        new()
        {
            Name = "--culture",
            Value = OptionValue.Text,
            Default = ConvertOptions.DefaultCulture,
            Help = "BCP-47 tag for format tokens carrying no explicit locale",
        },
        new()
        {
            Name = "--fonts-dir",
            Value = OptionValue.Path,
            Repeatable = true,
            Help = "prepend a user font directory; repeatable",
        },
        new()
        {
            Name = "--use-system-fonts",
            Value = OptionValue.None,
            Default = "off",
            Help = "add OS fonts to resolution, at the cost of determinism",
        },
        new()
        {
            Name = "--recalculate",
            Value = OptionValue.Choice,
            Choices = ["off", SandboxPolicy.StrictV1],
            Default = "off",
            Help = "recalculation mode",
        },
        new()
        {
            Name = "--reference-date",
            Value = OptionValue.Date,
            Help = "anchor for timePeriod conditional formats; default is today UTC",
        },
        new()
        {
            Name = "--deterministic",
            Value = OptionValue.None,
            Help = "fixed dates and a document ID derived from the input and the options",
        },
        new()
        {
            Name = ResourceLimits.TimeoutFlag,
            Value = OptionValue.Number,
            Default = ResourceLimits.Defaults.Timeout.TotalSeconds.ToString(Invariant),
            Help = "wall-clock budget in seconds",
        },
        new()
        {
            Name = ResourceLimits.MaxMemoryFlag,
            Value = OptionValue.Number,
            Help = "memory soft cap in MB; no cap by default",
        },
        new()
        {
            Name = "--report",
            Value = OptionValue.Path,
            Help = "write the compatibility report here; '-' for stderr",
        },
        new()
        {
            Name = "--emit-ir",
            Value = OptionValue.Path,
            Help = "write the canonical layout IR here; diagnostic",
        },
        new()
        {
            Name = "--license",
            Value = OptionValue.Text,
            Help = "licence file path, or 'community'",
        },
        new()
        {
            Name = "--quiet",
            Value = OptionValue.None,
            Help = "suppress everything on stderr except errors",
        },
        new()
        {
            Name = "--verbose",
            Value = OptionValue.None,
            Help = "more detail on stderr",
        },
        new()
        {
            Name = "--log-json",
            Value = OptionValue.None,
            Help = "emit stderr as NDJSON events",
        },
    ];

    /// <summary>
    /// The option a command-line token names, or <see langword="null"/> when no row does.
    /// </summary>
    /// <param name="token">A token from argv.</param>
    /// <returns>The matching row, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    public static CliOption? FindConvertOption(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return ConvertOptionTable.FirstOrDefault(option => option.Matches(token));
    }

    /// <summary>Whether a token is one of the five FS-10 §1 commands.</summary>
    /// <param name="token">A token from argv, compared ordinally.</param>
    /// <returns>Whether it names a command.</returns>
    public static bool IsCommand(string? token) =>
        token is not null
        && CommandTable.Any(command => string.Equals(command.Name, token, StringComparison.Ordinal));

    // Every numeric default above is rendered from the value the engine actually applies rather
    // than typed as a literal, so a usage error cannot advertise a default the run does not use.
    // Invariant because CA1305 is an error in this repo and because a usage line has to read the
    // same on every host.
    private static CultureInfo Invariant => CultureInfo.InvariantCulture;
}
