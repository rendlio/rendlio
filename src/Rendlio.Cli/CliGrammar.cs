using System.Globalization;
using Rendlio.Engine;
using Rendlio.Licensing;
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

    /// <summary>
    /// FS-10 §2's <c>--format</c> — the row that decides what kind of thing <see cref="OutputOption"/>
    /// names (a document, or FS-10 <b>OPEN-21</b>'s directory of pages).
    /// </summary>
    /// <remarks>
    /// Named here rather than left a literal for the reason <see cref="RecalculateOption"/> is: two
    /// files spell it — <see cref="ConvertOptionsReader"/>, which reads the row, and
    /// <see cref="OutputDestination"/>, whose refusal for a <c>png</c> run has to name the flag that
    /// made the destination a directory — and a row renamed on one side only would leave the other
    /// quoting a flag the parser no longer knows.
    /// </remarks>
    public const string FormatOption = "--format";

    /// <summary>FS-10 §2's <c>--report</c>, which §3 also gives <c>diagnose</c>.</summary>
    public const string ReportOption = "--report";

    /// <summary>FS-10 §2's <c>--emit-ir</c>: the canonical IR of FS-08 §8, as a diagnostic.</summary>
    public const string EmitIrOption = "--emit-ir";

    /// <summary>
    /// FS-10 §2's <c>--deterministic</c> — ENG-33's fixed dates, content-derived document ID and
    /// stable subset tags (FS-07 §8).
    /// </summary>
    /// <remarks>
    /// Named for the reason <see cref="QuietOption"/> gives, which applies to this row with one
    /// extra consequence: an unread <c>--deterministic</c> does not merely lose a flag, it leaves
    /// the FS-10 §7.1 echo saying <c>false</c> for a run that asked for <c>true</c> — and that
    /// boolean is one of the sixteen keys FS-07 §8.2 hashes into a document ID.
    /// </remarks>
    public const string DeterministicOption = "--deterministic";

    /// <summary>
    /// FS-10 §2's <c>--quiet</c>. Named here rather than left a literal because the row is read in
    /// one place (<see cref="CliVerbosity"/>) and advertised in another (the table below), and a
    /// row renamed on one side only would leave the reader looking for a flag the parser no longer
    /// knows — which reads as "the flag was not passed" rather than as a failure.
    /// </summary>
    public const string QuietOption = "--quiet";

    /// <summary>FS-10 §2's <c>--verbose</c>. Same reason as <see cref="QuietOption"/>.</summary>
    public const string VerboseOption = "--verbose";

    /// <summary>FS-10 §2's <c>--log-json</c>: stderr as NDJSON events.</summary>
    public const string LogJsonOption = "--log-json";

    /// <summary>FS-10 §2's <c>--sheets</c>: the sheet filter by name.</summary>
    public const string SheetsOption = "--sheets";

    /// <summary>
    /// FS-10 §2's <c>--active-sheet</c>: print only the sheet <c>@activeTab</c> names — the default
    /// of Excel's Save-as-PDF dialog, and deliberately not this command's own.
    /// </summary>
    public const string ActiveSheetOption = "--active-sheet";

    /// <summary>FS-10 §2's <c>--range</c>, repeatable: a per-sheet print-area override for one run.</summary>
    public const string RangeOption = "--range";

    /// <summary>FS-10 §2's <c>--split-sheets</c>: one document per selected sheet.</summary>
    public const string SplitSheetsOption = "--split-sheets";

    /// <summary>FS-10 §2's <c>--culture</c>, which §3 also gives <c>diagnose</c>.</summary>
    public const string CultureOption = "--culture";

    /// <summary>
    /// FS-10 §2's <c>--regional-profile</c>: the machine FS-02 §16.4 composes the machine-composed
    /// built-in <c>numFmtId</c>s from. <c>convert</c>'s alone — §3's list for <c>diagnose</c> is
    /// two rows and this is not one of them.
    /// </summary>
    public const string RegionalProfileOption = "--regional-profile";

    /// <summary>FS-10 §2's <c>--fonts-dir</c>, which §3 also gives <c>fonts list</c>.</summary>
    public const string FontsDirOption = "--fonts-dir";

    /// <summary>
    /// FS-10 §2's <c>--use-system-fonts</c> — the only route to the <c>system</c> source §3's font
    /// table names (FS-06 §1 step 2). See FS-10 <b>OPEN-7</b>.
    /// </summary>
    public const string UseSystemFontsOption = "--use-system-fonts";

    /// <summary>
    /// FS-10 §2's <c>--recalculate</c> — the one row whose <em>value</em> decides whether this
    /// build can serve the invocation at all (FS-11 §3.8, FS-12 §16.3).
    /// </summary>
    /// <remarks>
    /// Named here rather than left as a literal in the two files that refuse it, so the refusal and
    /// the option table cannot come to spell it differently. <c>SandboxPolicy</c>'s deny-list keeps
    /// its own spelling deliberately — <c>Rendlio.Ooxml</c> cannot see this type, and FS-12 §16 is
    /// engine-level so its table may not depend on a CLI one — and the two are held against each
    /// other by test instead.
    /// </remarks>
    public const string RecalculateOption = "--recalculate";

    /// <summary>FS-10 §3's <c>--json</c> variant of <c>version</c>. §3 owns it; §2 does not.</summary>
    public const string JsonOption = "--json";

    /// <summary>The one subcommand of <c>fonts</c> FS-10 §3 defines.</summary>
    public const string ListSubcommand = "list";

    /// <summary>FS-10 §3's <c>license info</c> — informational, exit 0 always.</summary>
    public const string InfoSubcommand = "info";

    /// <summary>FS-10 §3's <c>license validate &lt;file&gt;</c> — exit 0 valid / 3 invalid.</summary>
    public const string ValidateSubcommand = "validate";

    /// <summary>
    /// The five commands, in FS-10 §1's order, each with its positional arguments as data and the
    /// invocations FS-10 documents for it — §2's five <c>convert</c> examples verbatim, and the
    /// lines §3 spells for the others. The FS-10 §8 spec is rendered from these rows.
    /// </summary>
    public static IReadOnlyList<CliCommand> CommandTable { get; } =
    [
        new()
        {
            Name = Convert,
            Arguments = "<input> -o <output> [options]",
            Help = "render a workbook to PDF, PDF/A-2b or PNG",
            PositionalArguments =
            [
                new()
                {
                    Name = "input",
                    ValueHint = "path",
                    Required = true,
                    Help = $"a .xlsx or .xlsm workbook; '{StreamToken}' reads stdin",
                },
            ],
            Examples =
            [
                new()
                {
                    Command = "rendlio sheets convert report.xlsx -o report.pdf",
                    Help = "the defaults: PDF, every sheet with print content, the stderr summary only",
                },
                new()
                {
                    Command = "rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json",
                    Help = "PDF/A-2b with a machine-readable compatibility report; the shape for automation",
                },
                new()
                {
                    Command = "cat in.xlsx | rendlio sheets convert - -o - > out.pdf",
                    Help = "streams both ways; only document bytes reach stdout, so the pipe is safe",
                },
                new()
                {
                    Command = "rendlio sheets convert big.xlsx -o pages/ --format png --dpi 200 --png-pattern \"p{page}.png\"",
                    Help = "one PNG per page at 200 dpi, named by the pattern",
                },
                new()
                {
                    Command = "rendlio sheets convert book.xlsx -o out/ --split-sheets",
                    Help = "one document per selected sheet, written into the directory -o names",
                },
                new()
                {
                    Command = "rendlio sheets convert book.xlsx -o active.pdf --active-sheet",
                    Help = "only the sheet the workbook's activeTab names, as Excel's Save-as-PDF dialog defaults to",
                },
                new()
                {
                    Command = "rendlio sheets convert book.xlsx -o report.pdf --range \"Summary!A1:H40\" --range \"Data!A1:D200\"",
                    Help = "print areas for this run only, overriding what the sheets declare",
                },
                new()
                {
                    Command = "docker run ghcr.io/rendlio/sheets sheets convert report.xlsx -o report.pdf",
                    Help = "the same grammar in the container: the ENTRYPOINT is the bare binary, so the product segment is typed",
                },
            ],
        },
        new()
        {
            Name = Diagnose,
            Arguments = "<input> [options]",
            Help = "report what a workbook contains; writes no document",
            PositionalArguments =
            [
                new()
                {
                    Name = "input",
                    ValueHint = "path",
                    Required = true,
                    Help = "a .xlsx or .xlsm workbook to inspect",
                },
            ],
        },
        new()
        {
            Name = License,
            Arguments = "info | validate <file>",
            Help = "show the licence in force, or check one",
            PositionalArguments =
            [
                new()
                {
                    Name = "subcommand",
                    ValueHint = $"{InfoSubcommand}|{ValidateSubcommand}",
                    Required = true,
                    Help = $"'{InfoSubcommand}' shows the licence in force, exit 0 always; "
                        + $"'{ValidateSubcommand}' checks a file, exit 0 valid or 3 invalid",
                },
                new()
                {
                    Name = "file",
                    ValueHint = "path",
                    Required = false,
                    Help = $"the licence file '{ValidateSubcommand}' checks; '{InfoSubcommand}' takes none",
                },
            ],
            Examples =
            [
                new()
                {
                    Command = "rendlio sheets license info",
                    Help = "the licence in force: source, entity, tier, maintenance date and verdict",
                },
            ],
        },
        new()
        {
            Name = Fonts,
            Arguments = "list [options]",
            Help = "show the resolved font table",
            PositionalArguments =
            [
                new()
                {
                    Name = "subcommand",
                    ValueHint = ListSubcommand,
                    Required = true,
                    Help = $"'{ListSubcommand}' is the one subcommand",
                },
            ],
            Examples =
            [
                new()
                {
                    Command = "rendlio sheets fonts list",
                    Help = "the resolved font table; run it and paste the output into a support request",
                },
            ],
        },
        new()
        {
            Name = Version,
            Arguments = string.Empty,
            Help = "print this build's version banner",
            Examples =
            [
                new()
                {
                    Command = "rendlio sheets version",
                    Help = "the banner line, then irVersion and reportSchemaVersion",
                },
                new()
                {
                    Command = "rendlio --version",
                    Help = "the same banner line; the one invocation valid without the product segment",
                },
            ],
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
            Required = true,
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
            Name = SheetsOption,
            Value = OptionValue.Text,
            Help = "sheet filter by name, exact and case-sensitive; default is every sheet with print content",
        },
        new()
        {
            Name = ActiveSheetOption,
            Value = OptionValue.None,
            Default = "off",
            Help = "print only the workbook's active sheet; cannot be combined with --sheets",
        },
        new()
        {
            Name = RangeOption,
            Value = OptionValue.Text,
            Repeatable = true,
            Help = "override a sheet's print area for this run, e.g. \"Summary!A1:H40\"; repeatable",
        },
        new()
        {
            Name = SplitSheetsOption,
            Value = OptionValue.None,
            Default = "off",
            Help = "write one document per selected sheet; -o names the directory they go into",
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
            Name = "--title",
            Value = OptionValue.Text,

            // No declared default, and §2's cell is why: the default is the input file name's stem
            // (FS-07 §9), which is not a value a usage line can print — "(default the input's
            // name)" is prose, and CliOption.Default is what a run actually applies.
            Help = "PDF Title metadata; defaults to the input file name without its extension",
        },
        new()
        {
            Name = "--culture",
            Value = OptionValue.Text,
            Default = ConvertOptions.DefaultCulture,
            EnvironmentVariable = CliEnvironment.CultureVariable,
            Help = "BCP-47 tag for format tokens carrying no explicit locale",
        },
        new()
        {
            Name = RegionalProfileOption,
            Value = OptionValue.Text,

            // No declared default, and the absence is the contract rather than an omission: with no
            // profile FS-02 §16's pinned codes stand, which is not a value a usage line can print.
            // A default of "en-US" here would be false — the pinned table is not the en-US preset,
            // and id 22 is where the two differ.
            Help = "regional settings the built-in date and currency formats are composed from: "
                + "a shipped name, windows-default:<culture>, or a path to a profile file",
        },
        new()
        {
            Name = "--fonts-dir",
            Value = OptionValue.Path,
            Repeatable = true,
            EnvironmentVariable = CliEnvironment.FontsDirVariable,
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
            Name = RecalculateOption,
            Value = OptionValue.Choice,
            Choices = ["off", SandboxPolicy.StrictV1],
            Default = "off",
            EnvironmentVariable = CliEnvironment.RecalculateVariable,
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
            Name = DeterministicOption,
            Value = OptionValue.None,
            Help = "fixed dates and a document ID derived from the input and the options",
        },
        new()
        {
            Name = ResourceLimits.TimeoutFlag,
            Value = OptionValue.Number,
            Default = ResourceLimits.Defaults.Timeout.TotalSeconds.ToString(Invariant),
            EnvironmentVariable = ResourceLimitRegistry.For(LimitKind.Timeout).EnvironmentVariable,
            Help = "wall-clock budget in seconds",
        },
        new()
        {
            // No declared default, on purpose: FS-10 §2's cell prints 1024 MB and FS-12 §5, the
            // single source of truth for every limit, gives the row `unset (no cap)`, which is what
            // the engine applies (ResourceLimits.Defaults.MaxMemoryBytes is null). FS-10 OPEN-3
            // carries the dispute; until it is settled the spec says what a run does, not what the
            // outlier cell prints.
            Name = ResourceLimits.MaxMemoryFlag,
            Value = OptionValue.Number,
            EnvironmentVariable = ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable,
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
            Name = EmitIrOption,
            Value = OptionValue.Path,
            Help = "write the canonical layout IR here; diagnostic",
        },
        new()
        {
            // The spelling is LicenseProbe's, which is FS-15 §4 item 1's own name for this flag —
            // one string for the row, the §10 `Source:` line that prints it and the FS-10 §5 gate
            // that reads it.
            Name = LicenseProbe.CommandLineOption,
            Value = OptionValue.Text,
            EnvironmentVariable = LicenseProbe.EnvironmentVariable,
            Help = $"licence file path, or '{LicenseGate.CommunityToken}'",
        },
        new()
        {
            Name = QuietOption,
            Value = OptionValue.None,
            Help = "suppress everything on stderr except errors",
        },
        new()
        {
            Name = VerboseOption,
            Value = OptionValue.None,
            Help = "more detail on stderr",
        },
        new()
        {
            Name = LogJsonOption,
            Value = OptionValue.None,
            Help = "emit stderr as NDJSON events",
        },
    ];

    /// <summary>
    /// FS-10 §3's option list for <c>diagnose</c>: <c>diagnose &lt;input&gt; [--report
    /// &lt;path|-&gt;] [--culture …]</c>, and nothing else.
    /// </summary>
    /// <remarks>
    /// The two rows are §2's own objects, not copies of them: §3 names the same two flags, and a
    /// second <see cref="CliOption"/> with the same name would be a second place to describe them
    /// and a second thing for the FS-10 §8 spec to render.
    /// </remarks>
    public static IReadOnlyList<CliOption> DiagnoseOptionTable => Section3.Diagnose;

    /// <summary>
    /// What <c>diagnose</c> <b>parses</b>: <see cref="DiagnoseOptionTable"/> plus §2's
    /// <c>-o, --output</c>, which §3 does not give it.
    /// </summary>
    /// <remarks>
    /// The extra row is not an option this command accepts — it is refused, with FS-10 §3's own
    /// reason (<see cref="DiagnoseCommand.OutputRefusal"/>). Parsing it anyway is what makes
    /// <c>-o out.pdf</c> read as "you asked a diagnose to write a document" instead of "unknown
    /// option '-o'" and then "unexpected argument 'out.pdf'". The usage block a refusal prints
    /// still comes from <see cref="OptionTableFor"/>, so the row is never advertised.
    /// </remarks>
    public static IReadOnlyList<CliOption> DiagnoseParseTable => Section3.DiagnoseParse;

    /// <summary>
    /// FS-10 §3's option list for <c>fonts list</c>.
    /// </summary>
    /// <remarks>
    /// §3 writes <c>fonts list [--fonts-dir …]</c> and then asks the table to name a
    /// <c>bundled/user/<b>system</b></c> source. FS-06 §1 step 2 admits the platform's fonts only
    /// behind <c>--use-system-fonts</c>, so without that flag §3's third source is unreachable and
    /// its own sentence unsatisfiable — which is why the row is here. The reading, and the
    /// alternative (enumerate the platform set unconditionally, since listing fonts renders
    /// nothing and cannot cost determinism), is FS-10 <b>OPEN-7</b>.
    /// </remarks>
    public static IReadOnlyList<CliOption> FontsListOptionTable => Section3.FontsList;

    /// <summary>FS-10 §3's option list for <c>version</c>: the <c>--json</c> variant.</summary>
    public static IReadOnlyList<CliOption> VersionOptionTable => Section3.Version;

    /// <summary>
    /// FS-10 §3's option list for <c>license</c>: empty, on both subcommands.
    /// </summary>
    /// <remarks>
    /// §3 writes the two verbs as <c>license info</c> and <c>license validate &lt;file&gt;</c> and
    /// gives neither a flag — the licence in force is FS-15 §4's discovery order and not something
    /// an option of this command selects, and <c>validate</c>'s file is a positional argument. The
    /// empty table is what makes <c>license info --quiet</c> "unknown option" rather than a flag
    /// silently ignored; it is a row of the grammar, not the absence of one, which is why it is
    /// declared rather than left to <see cref="OptionTableFor"/>'s fallback.
    /// </remarks>
    public static IReadOnlyList<CliOption> LicenseOptionTable { get; } = [];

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

    /// <summary>
    /// The option table one FS-10 §1 command accepts, or an empty list for a command this build
    /// gives none.
    /// </summary>
    /// <param name="command">The verb, compared ordinally.</param>
    /// <returns>The command's rows.</returns>
    public static IReadOnlyList<CliOption> OptionTableFor(string? command) => command switch
    {
        Convert => ConvertOptionTable,
        Diagnose => DiagnoseOptionTable,
        License => LicenseOptionTable,
        Fonts => FontsListOptionTable,
        Version => VersionOptionTable,
        _ => [],
    };

    /// <summary>Whether a token is one of the five FS-10 §1 commands.</summary>
    /// <param name="token">A token from argv, compared ordinally.</param>
    /// <returns>Whether it names a command.</returns>
    public static bool IsCommand(string? token) =>
        token is not null
        && CommandTable.Any(command => string.Equals(command.Name, token, StringComparison.Ordinal));

    /// <summary>
    /// The FS-10 §2 row with this name, which §3 reuses for one of its own commands.
    /// </summary>
    /// <remarks>
    /// Throws rather than returning null: the four names below are §2's, held against §2 by
    /// <c>CliGrammarContractTests</c>, so a miss here means a row was renamed on one side only —
    /// and it is a type initialiser, so it fails on the first use of the grammar rather than
    /// silently handing a command an empty option table.
    /// </remarks>
    private static CliOption Section2Row(string name) =>
        ConvertOptionTable.FirstOrDefault(option => string.Equals(option.Name, name, StringComparison.Ordinal))
        ?? throw new InvalidOperationException(
            $"FS-10 §2's option table carries no '{name}', which §3 reuses for one of its commands.");

    // Every numeric default above is rendered from the value the engine actually applies rather
    // than typed as a literal, so a usage error cannot advertise a default the run does not use.
    // Invariant because CA1305 is an error in this repo and because a usage line has to read the
    // same on every host.
    private static CultureInfo Invariant => CultureInfo.InvariantCulture;

    /// <summary>
    /// FS-10 §3's three option tables, built once on first use.
    /// </summary>
    /// <remarks>
    /// A nested type rather than three sibling initialisers on <see cref="CliGrammar"/>, for the
    /// reason <c>RendlioBuild.Stamp</c> gives: two of them read
    /// <see cref="CliGrammar.ConvertOptionTable"/>, and static initialisers run in declaration
    /// order — so as siblings they would silently depend on staying below it in this file. A
    /// nested type is initialised on first <em>use</em>, by which time the outer type's
    /// initialiser has finished, whatever order it was written in.
    /// </remarks>
    private static class Section3
    {
        internal static readonly IReadOnlyList<CliOption> Diagnose =
        [
            Section2Row(ReportOption),
            Section2Row(CultureOption),
        ];

        internal static readonly IReadOnlyList<CliOption> DiagnoseParse =
        [
            .. Diagnose,
            Section2Row(OutputOption),
        ];

        internal static readonly IReadOnlyList<CliOption> FontsList =
        [
            Section2Row(FontsDirOption),
            Section2Row(UseSystemFontsOption),
        ];

        internal static readonly IReadOnlyList<CliOption> Version =
        [
            new CliOption
            {
                Name = JsonOption,
                Value = OptionValue.None,
                Help = "print the same facts as one JSON object",
            },
        ];
    }
}
