using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Engine;
using Rendlio.Layout;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Render.Png;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §7 environment layer for the three rows that have one: the values a command line's
/// flags are then applied over.
/// </summary>
/// <remarks>
/// The rows FS-10 §7 names that are <em>not</em> here are the ones another module already resolves,
/// and each is absent for a stated reason rather than by omission: the FS-12 §5 limit rows —
/// <c>RENDLIO_TIMEOUT</c>, <c>RENDLIO_MAX_MEMORY</c> and every <c>RENDLIO_MAX_*</c> — belong to the
/// registry that enforces them (<see cref="ResourceLimits"/>); <c>RENDLIO_SANDBOX</c> is read once
/// at process start by <see cref="SandboxPolicy"/> and arrives on <see cref="CliHost.Sandbox"/>, so
/// re-reading it here is precisely what FS-12 §16's "once" forbids; and <c>NO_COLOR</c> is presentation,
/// which FS-10 §7.1 class 3 keeps out of the options altogether — it is read by
/// <see cref="CliVerbosity"/>, whose whole subject is how a run narrates itself.
/// </remarks>
/// <param name="Culture">
/// <c>RENDLIO_CULTURE</c> over FS-10 §2's <c>en-US</c>, already checked against FS-02 §15.4.
/// </param>
/// <param name="Recalculate">
/// <c>RENDLIO_RECALCULATE</c> over FS-11 §3.1's <c>auto</c>, already checked against its three
/// tokens.
/// </param>
/// <param name="FontsDirs">
/// <c>RENDLIO_FONTS_DIR</c> split into FS-06 §1 step 1's directories, in the order the host wrote
/// them; empty when the variable is not set.
/// </param>
internal sealed record EnvironmentOptions(
    string Culture,
    RecalcMode Recalculate,
    IReadOnlyList<string> FontsDirs);

/// <summary>
/// Turns a parsed <c>convert</c> command line into the run's effective FS-10 §2 options, refusing
/// every value the option table does not admit.
/// </summary>
/// <remarks>
/// <para>
/// <b>The half of §2 the parser deliberately does not do.</b>
/// <see cref="CommandLineParser"/> answers arity and option identity — that <c>--dpi</c> exists and
/// takes one value — and stops there, because a parser that also validated would have to know every
/// row's meaning. This is the other half: what each value may be, and what FS-10 §4 says when it is
/// not. Nothing here clamps, substitutes or rounds. FS-07 §10.1 says an out-of-range <c>--dpi</c>
/// is exit 3 "no silent clamping", and the same rule is applied to every row, because a run that
/// quietly used a value the user did not type is the deviation FS-00 §3 R2 exists to prevent — and
/// at this point there is no report to record one in.
/// </para>
/// <para>
/// <b>Which rows this reads, and why the rest stay at their defaults.</b> The FS-10 §2 table is
/// implemented by three fronts, one concern each, and all three have landed here: format and
/// selection — <c>--format</c>, <c>--pages</c>, <c>--sheets</c>, <c>--default-paper</c>,
/// <c>--dpi</c>, <c>--png-pattern</c> and <c>--title</c>; font, culture and recalculation — <c>--culture</c>,
/// <c>--fonts-dir</c>, <c>--use-system-fonts</c>, <c>--recalculate</c> and
/// <c>--reference-date</c>; and determinism, limits and diagnostic output —
/// <c>--deterministic</c> here, with <c>--timeout</c> and <c>--max-memory</c> resolved by
/// <see cref="ConvertCommand"/> against the FS-12 §5 registry that owns them and <c>--report</c>,
/// <c>--emit-ir</c>, <c>--quiet</c>, <c>--verbose</c> and <c>--log-json</c> carried outside
/// <see cref="ConvertOptions"/> because FS-10 §7.1 classes 2 and 3 exclude them from the echo.
/// Rows are read in §2's own table order, which is the order those groups are written in above.
/// </para>
/// <para>
/// <b>Two of the values are the host's, not argv's.</b> <c>--reference-date</c>'s default is FS-10
/// §2's "today UTC" and <c>RENDLIO_SANDBOX</c> is FS-12 §16's mode, and both are ambient state
/// FS-00 §3 R4 keeps out of the engine — so they arrive on <see cref="CliHost"/> as values and are
/// carried into the options here rather than read. That is also what makes the §7.1 echo's
/// <c>referenceDate</c> a date rather than a null for a run that never named one: §7.1 calls a null
/// in a completed conversion's report a defect, because that run certainly used a reference date.
/// </para>
/// <para>
/// <b>Three of the rows have a middle layer.</b> FS-10 §7's precedence is "flag &gt; env &gt;
/// default", which is three passes and not two: <see cref="TryReadEnvironment"/> resolves
/// <c>RENDLIO_CULTURE</c>, <c>RENDLIO_FONTS_DIR</c> and <c>RENDLIO_RECALCULATE</c> over the FS-10
/// §2 defaults, and the argv pass then overrides whatever it produced. The other two variables §7
/// gives a §2 row — <c>RENDLIO_TIMEOUT</c> and <c>RENDLIO_MAX_MEMORY</c> — are resolved by
/// <see cref="ConvertCommand"/> against the FS-12 §5 registry that owns them, with the same three
/// layers in the same order and one implementation of them.
/// </para>
/// <para>
/// <b>The environment pass runs first, and a variable set wrong is refused even when a flag would
/// have overridden it.</b> Both halves of that are the shipped FS-12 §5 behaviour rather than a
/// choice made here: <see cref="ResourceLimits.FromEnvironment(Func{string, string?})"/> throws on
/// an unreadable <c>RENDLIO_TIMEOUT</c> before <c>WithTimeoutFlag</c> is applied over it. The
/// reason generalises — §7 is the run's <em>environment</em> and §2 its <em>invocation</em>, so a
/// variable the host set wrong is wrong for every invocation, and silently ignoring it on the runs
/// that happen to pass the flag would leave it biting only on the runs that do not. It is also
/// <see cref="TryReadRow"/>'s own rule for a repeated option, applied one layer up.
/// </para>
/// <para>
/// <b>An option passed twice is validated twice.</b> FS-10 OPEN-5 has not settled what a repeated
/// row means, so <see cref="TryReadRow"/> checks <em>every</em> occurrence and keeps the last
/// admissible one. That is deliberately not a ruling: it is the branch every candidate ruling
/// agrees on for the case that matters, since <c>--dpi 700 --dpi 300</c> carries a value FS-07
/// §10.1 refuses whichever occurrence a later ruling picks. Which of two <em>admissible</em>
/// occurrences is used is <see cref="ParsedCommandLine.ValueOf"/>'s last-occurrence convenience,
/// and OPEN-5 notes that whichever way it settles it is visible in the §7.1 echo.
/// <c>--fonts-dir</c> is the one row §2 marks repeatable, so it is the one row that keeps them all
/// (<see cref="TryReadDirectories"/>).
/// </para>
/// <para>
/// <b>What it cannot decide, and does not pretend to.</b> Three of FS-10 §2's rules are functions of
/// something only the run knows — a <c>--sheets</c> name is unknown only relative to a workbook, a
/// <c>--png-pattern</c> without <c>{page}</c> is only wrong for a document with more than one page,
/// and a <c>--pages</c> selection can only overrun a document that has been paginated. All three are
/// answered inside the run, by <c>Rendlio.Engine</c>'s <c>WorkbookConversion</c>, and reach the user
/// as FS-10 §4's exit 3 through <c>ConversionRefusedException</c>: <c>UnknownSheetException</c>,
/// <c>PngNamePatternRefusedException</c> and <c>PageSelectionOutOfRangeException</c>. Answering the
/// first here as well would mean opening the container a second time, and answering it after the run
/// would answer too late — <c>--sheets Data,Nope</c> paginates.
/// <see cref="ForPageCount"/> is this front's own spelling of the second, written against a page
/// count and unit-tested against one; the rule that ships is the engine's, which refuses before the
/// first page is rasterised.
/// </para>
/// </remarks>
public static class ConvertOptionsReader
{
    /// <summary>FS-07 §10.1's lower bound for <c>--dpi</c>, which FS-10 §2's row prints too.</summary>
    public const int MinimumDpi = 96;

    /// <summary>FS-07 §10.1's upper bound for <c>--dpi</c>.</summary>
    public const int MaximumDpi = 600;

    /// <summary>The <c>--png-pattern</c> token FS-07 §10.4 makes a multi-page document require.</summary>
    public const string PageToken = "{page}";

    /// <summary>What to do about a variable set to a value its row does not admit.</summary>
    internal const string VariableRemedy =
        "Set the variable to a value it accepts, or remove it to use the default.";

    // The §2 spellings, once. Every one is also a row of CliGrammar.ConvertOptionTable — which
    // CliGrammarContractTests holds against FS-10 §2 itself — and both fronts' tests check their
    // own rows against that table, because a row renamed on one side would leave this one reading
    // a flag the parser no longer knows: ValueOf of an absent option is null, and null is "at its
    // default", so the option would silently stop being read. Four of the font/culture/recalc
    // spellings already have a constant on CliGrammar — three because FS-10 §3 reuses them, one
    // because two files refuse it — and those are aliases, not second spellings. `--format` joined
    // them when OutputDestination gained a refusal that has to name it.
    private const string FormatOption = CliGrammar.FormatOption;
    private const string PagesOption = "--pages";
    private const string SheetsOption = CliGrammar.SheetsOption;
    private const string ActiveSheetOption = CliGrammar.ActiveSheetOption;
    private const string RangeOption = CliGrammar.RangeOption;
    private const string SplitSheetsOption = CliGrammar.SplitSheetsOption;
    private const string DefaultPaperOption = CliGrammar.DefaultPaperOption;
    private const string DpiOption = "--dpi";
    private const string PngPatternOption = "--png-pattern";
    private const string TitleOption = "--title";
    private const string CultureOption = CliGrammar.CultureOption;
    private const string RegionalProfileOption = CliGrammar.RegionalProfileOption;
    private const string FontsDirOption = CliGrammar.FontsDirOption;
    private const string UseSystemFontsOption = CliGrammar.UseSystemFontsOption;
    private const string RecalculateOption = CliGrammar.RecalculateOption;
    private const string ReferenceDateOption = CliGrammar.ReferenceDateOption;
    private const string DeterministicOption = CliGrammar.DeterministicOption;

    /// <summary>Reads one occurrence of an option's value.</summary>
    /// <typeparam name="T">What the row means once read.</typeparam>
    /// <param name="value">The value as typed.</param>
    /// <param name="parsed">The value's meaning, when FS-10 §2 admits it.</param>
    /// <param name="why">Why it does not, and how to write one it does, otherwise.</param>
    /// <returns>Whether the value is one §2 admits.</returns>
    private delegate bool ValueReader<T>(
        string value,
        out T parsed,
        [NotNullWhen(false)] out string? why);

    /// <summary>
    /// Reads the FS-10 §2 rows this front owns off a parsed command line.
    /// </summary>
    /// <param name="commandLine">A command line that already matched the grammar.</param>
    /// <param name="host">
    /// What the run reads from outside its arguments — today's UTC date, which FS-10 §2 makes
    /// <c>--reference-date</c>'s default, and the FS-12 §16 policy §7.1 echoes as <c>sandbox</c>.
    /// </param>
    /// <param name="options">The run's effective options, when every value was admissible.</param>
    /// <param name="error">The first refusal, when one was not.</param>
    /// <returns>Whether every value the command line carried is one FS-10 §2 admits.</returns>
    /// <exception cref="ArgumentNullException">Either of the first two arguments is null.</exception>
    /// <remarks>
    /// The <em>first</em> refusal and not all of them: FS-10 §4's exit-3 row asks for "exactly what
    /// and the remedy", and a user who mistyped two flags fixes them one run at a time either way.
    /// Rows are read in §2's own order, so which one is reported is the table's order rather than
    /// an accident of this method.
    /// </remarks>
    public static bool TryRead(
        ParsedCommandLine commandLine,
        CliHost host,
        [NotNullWhen(true)] out ConvertOptions? options,
        [NotNullWhen(false)] out UsageError? error)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(host);

        options = null;

        // FS-10 §7's middle layer, over §2's defaults and under the flags below.
        if (!TryReadEnvironment(host, out EnvironmentOptions? environment, out error))
        {
            return false;
        }

        OutputFormat format = OutputFormat.Pdf;
        PageSelection pages = PageSelection.All;
        IReadOnlyList<string>? sheets = null;
        IReadOnlyList<string> ranges = [];
        DefaultPaper defaultPaper = DefaultPaper.Letter;
        int dpi = ConvertOptions.DefaultDpi;
        string pngPattern = ConvertOptions.DefaultPngPattern;
        string culture = environment.Culture;
        RegionalProfile? regionalProfile = null;
        IReadOnlyList<string> fontsDirs = environment.FontsDirs;
        RecalcMode recalculate = environment.Recalculate;
        DateOnly referenceDate = host.Today;

        if (!TryReadRow(commandLine, FormatOption, ReadFormat, ref format, out error)
            || !TryReadRow(commandLine, PagesOption, ReadPages, ref pages, out error)
            || !TryReadRow(commandLine, SheetsOption, ReadSheets, ref sheets, out error)
            || !TryReadRanges(commandLine, ref ranges, out error)
            || !TryReadRow(commandLine, DefaultPaperOption, ReadDefaultPaper, ref defaultPaper, out error)
            || !TryReadRow(commandLine, DpiOption, ReadDpi, ref dpi, out error)
            || !TryReadRow(commandLine, PngPatternOption, ReadPngPattern, ref pngPattern, out error)
            || !TryReadRow(commandLine, CultureOption, ReadCulture, ref culture, out error)
            || !TryReadRow(
                commandLine,
                RegionalProfileOption,
                RegionalProfiles.TryResolve,
                ref regionalProfile,
                out error)
            || !TryReadDirectories(commandLine, ref fontsDirs, out error)
            || !TryReadRow(commandLine, RecalculateOption, ReadRecalculate, ref recalculate, out error)
            || !TryReadReferenceDate(CliGrammar.Convert, commandLine, ref referenceDate, out error))
        {
            return false;
        }

        // FS-10 §2: "a profile implies its culture unless one was stated". Applied here, after both
        // rows are read, because it is a relation between two of them and neither row can see the
        // other.
        //
        // BELOW the environment, not just below the flag, and the distinction is §7's ladder rather
        // than a nicety: `RENDLIO_CULTURE` is "the environment form of --culture" (CliEnvironment),
        // so a profile that overrode it would put a derived value above a stated one and invert
        // flag > env > default. The test is therefore "nothing else stated a culture" — no flag,
        // and an environment still sitting on §2's default. An operator who exported the default
        // explicitly is indistinguishable from one who exported nothing, and harmlessly so: both
        // asked for the same tag.
        //
        // The implied tag goes through ReadCulture rather than straight onto the options: a profile
        // naming a tag FS-02 §15.4's snapshot has no row for is refused with the message --culture
        // would have earned, which is the alternative to rendering month names from a culture
        // nobody asked for. The refusal names the PROFILE's option, because that is the one the
        // command line carried.
        bool cultureStated = commandLine.Has(CultureOption)
            || !string.Equals(environment.Culture, ConvertOptions.DefaultCulture, StringComparison.Ordinal);

        if (regionalProfile is not null && !cultureStated)
        {
            if (!ReadCulture(regionalProfile.Culture, out culture, out string? cultureWhy))
            {
                error = Inadmissible(
                    CliGrammar.Convert,
                    RegionalProfileOption,
                    commandLine.ValueOf(RegionalProfileOption) ?? regionalProfile.Name,
                    $"it implies culture '{regionalProfile.Culture}', and {cultureWhy}");
                return false;
            }
        }

        if (StdoutRefusal(commandLine, format) is UsageError stdout)
        {
            error = stdout;
            return false;
        }

        if (SelectionRefusal(commandLine) is UsageError selection)
        {
            error = selection;
            return false;
        }

        if (SplitRefusal(commandLine, pages) is UsageError split)
        {
            error = split;
            return false;
        }

        if (FramedReportRefusal(commandLine, host) is UsageError framed)
        {
            error = framed;
            return false;
        }

        options = new ConvertOptions
        {
            Format = format,
            Pages = pages.Canonical,
            Sheets = sheets,

            // Flags, like --use-system-fonts and --deterministic: present or absent, nothing to
            // validate here. What each then means against a workbook is the engine's — an
            // @activeTab that names no sheet is ActiveSheetOutOfRangeException — and the pairs §2
            // refuses are the two guards above.
            ActiveSheet = commandLine.Has(ActiveSheetOption),
            Ranges = ranges,
            SplitSheets = commandLine.Has(SplitSheetsOption),
            DefaultPaper = defaultPaper,
            Dpi = dpi,
            PngPattern = pngPattern,

            // §2 states no rule a title can break — any text is a title — so there is nothing to
            // validate and the value is carried as typed. Absent stays null: FS-07 §9's stem
            // fallback is the emitter's, and FS-10 §7.1's row for this option says why it may not
            // be resolved here.
            Title = commandLine.ValueOf(TitleOption),
            Culture = culture,

            // Resolved to a VALUE here and never re-read downstream: FS-00 §3 R4 forbids the engine
            // the machine, and the preset catalogue, the `windows-default:` derivation and the file
            // read are all this host's (RegionalProfiles). Absent stays null, which leaves FS-02
            // §16's pinned codes standing and reproduces a pre-option run byte for byte.
            RegionalProfile = regionalProfile,
            FontsDirs = fontsDirs,

            // A flag: present or absent, never a value, so there is nothing to validate and
            // OPEN-5's repeat question cannot arise. FS-06 §1 step 2's default is off, which is
            // what an absent flag leaves it at.
            UseSystemFonts = commandLine.Has(UseSystemFontsOption),
            Recalculate = recalculate,
            ReferenceDate = referenceDate,

            // A flag, like --use-system-fonts: present or absent, nothing to validate, and OPEN-5's
            // repeat question cannot arise. What it then means is FS-07 §8's — fixed DocInfo dates,
            // a document ID derived from the input bytes and the FS-10 §7.1 byte form, content-
            // derived subset tags — and every one of those is the emitter's to apply. What this row
            // owes is that the run's own options say so, because that boolean is itself one of the
            // keys §7.1 hashes: a --deterministic run whose echo read `false` would derive
            // its document ID from a description of a different run.
            Deterministic = commandLine.Has(DeterministicOption),
            Sandbox = host.Sandbox.IsEnabled,
        };

        error = null;
        return true;
    }

    /// <summary>
    /// Resolves FS-10 §7's environment layer over the FS-10 §2 defaults.
    /// </summary>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <param name="resolved">The three rows' values after the environment, when every one is admissible.</param>
    /// <param name="refusal">The first variable whose value its row does not admit, otherwise.</param>
    /// <returns>Whether every variable that is set carries a value its FS-10 §2 row admits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// <b>The same readers the flags go through</b>, which is the whole reason this lives beside
    /// them: FS-10 §7's precedence makes a variable and a flag two routes to <em>one</em> effective
    /// value, and a variable validated by a second implementation would be two answers to whether a
    /// value is accepted. <c>RENDLIO_CULTURE=de-CH</c> is admissible exactly when
    /// <c>--culture de-CH</c> is.
    /// </para>
    /// <para>
    /// <b>Read in FS-10 §7's own order</b>, so which variable is named when a host has set two of
    /// them wrong is the section's order rather than an accident of this method — the rule
    /// <see cref="TryRead"/> follows for §2's table.
    /// </para>
    /// <para>
    /// <b>Refused without the usage block</b>, as FS-10 §4 says: nothing the user typed is misspelled,
    /// so the list of commands would bury the one line that matters. It is the shape an unreadable
    /// FS-12 §5 override is refused with, and the wording is <see cref="LimitOverrideException.Unparseable(string, string)"/>'s so that "a variable is set
    /// wrong" reads the same however it was reached.
    /// </para>
    /// </remarks>
    internal static bool TryReadEnvironment(
        CliHost host,
        [NotNullWhen(true)] out EnvironmentOptions? resolved,
        [NotNullWhen(false)] out UsageError? refusal)
    {
        ArgumentNullException.ThrowIfNull(host);

        resolved = null;

        string culture = ConvertOptions.DefaultCulture;

        // A sandboxed run calculates no cell (FS-12 §16.3): one that asks for it is refused, and for one
        // that does not the default is the mode that is left.
        RecalcMode recalculate = host.Sandbox.IsEnabled ? RecalcMode.Off : RecalcMode.Auto;

        // A path-list has nothing this front can refuse — FS-06 §1 step 1 admits a directory that
        // is not there, and CliEnvironment.PathList drops the one entry that names nothing — so it
        // is read rather than validated, where the two rows below go through their flags' readers.
        IReadOnlyList<string> fontsDirs =
            CliEnvironment.PathList(CliEnvironment.Value(host, CliEnvironment.FontsDirVariable));

        if (!TryReadVariable(host, CliEnvironment.CultureVariable, ReadCulture, ref culture, out refusal)
            || !TryReadVariable(host, CliEnvironment.RecalculateVariable, ReadRecalculate, ref recalculate, out refusal))
        {
            return false;
        }

        resolved = new EnvironmentOptions(culture, recalculate, fontsDirs);
        refusal = null;
        return true;
    }

    /// <summary>
    /// The FS-10 §2 rules that are functions of the page count, checked once a document has been
    /// paginated.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="pageCount">Pages the document has after pagination and page selection.</param>
    /// <returns>The refusal, or <see langword="null"/> when the options fit the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is negative.</exception>
    /// <remarks>
    /// Today exactly one rule: FS-07 §10.4's "a pattern lacking <c>{page}</c> with a multi-page
    /// document → invalid input, exit 3". It is separate from <see cref="TryRead"/> because it
    /// cannot be answered from argv, and it is written now rather than left for the layout front to
    /// remember because the alternative to refusing is a PNG run that writes every page over the
    /// same file name and then reports success.
    /// </remarks>
    public static UsageError? ForPageCount(ConvertOptions options, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(pageCount);

        if (options.Format != OutputFormat.Png
            || pageCount <= 1
            || options.PngPattern.Contains(PageToken, StringComparison.Ordinal))
        {
            return null;
        }

        return new UsageError(
            $"'{PngPatternOption} {options.PngPattern}' names one file and this document has "
            + $"{pageCount.ToString(CultureInfo.InvariantCulture)} pages, so every page would be "
            + $"written over the last. Put '{PageToken}' in the pattern",
            CliGrammar.Convert);
    }

    /// <summary>
    /// FS-10 §2's <c>--culture</c> row, which §3 gives <c>diagnose</c> as well.
    /// </summary>
    /// <param name="command">The command being refused, so the usage block lists its own table.</param>
    /// <param name="commandLine">A command line that already matched the grammar.</param>
    /// <returns>The refusal, or <see langword="null"/> when every occurrence is admissible.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Separate from <see cref="TryRead"/> because <c>diagnose</c> has no <see cref="ConvertOptions"/>
    /// of this front's to build — FS-10 §3 gives it two rows and this is one of them — and because
    /// one row validated two ways would be two answers to "is this tag accepted". Both callers reach
    /// the same <see cref="ReadCulture"/> and compose the same message.
    /// </remarks>
    public static UsageError? ForCulture(string command, ParsedCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(commandLine);

        foreach (string typed in Values(commandLine, CultureOption))
        {
            if (!ReadCulture(typed, out _, out string? why))
            {
                return Inadmissible(command, CultureOption, typed, why);
            }
        }

        return null;
    }

    /// <summary>
    /// FS-10 §2's <c>--reference-date</c> row, which §3 gives <c>diagnose</c> as well.
    /// </summary>
    /// <param name="command">The command being refused, so the usage block lists its own table.</param>
    /// <param name="commandLine">A command line that already matched the grammar.</param>
    /// <param name="date">The host's date on the way in, the one the command line states on the way out.</param>
    /// <param name="error">The refusal, when an occurrence is not a date.</param>
    /// <returns>Whether every occurrence is admissible.</returns>
    internal static bool TryReadReferenceDate(
        string command,
        ParsedCommandLine commandLine,
        ref DateOnly date,
        [NotNullWhen(false)] out UsageError? error) =>
        TryReadRow(commandLine, ReferenceDateOption, ReadReferenceDate, ref date, out error, command);

    /// <summary>
    /// Reads every occurrence of one option, refusing on the first value FS-10 §2 does not admit
    /// and keeping the last one it does.
    /// </summary>
    /// <remarks>
    /// Checking every occurrence rather than only the one that wins is what keeps this file out of
    /// FS-10 OPEN-5: <c>--dpi 700 --dpi 300</c> carries a value §2 refuses, and it has to be
    /// refused under every candidate ruling for what a repeated row means. An option absent from
    /// the command line leaves <paramref name="value"/> at the FS-10 §2 default its caller seeded
    /// it with.
    /// </remarks>
    private static bool TryReadRow<T>(
        ParsedCommandLine commandLine,
        string option,
        ValueReader<T> read,
        ref T value,
        [NotNullWhen(false)] out UsageError? error,
        string command = CliGrammar.Convert)
    {
        foreach (string typed in Values(commandLine, option))
        {
            if (!read(typed, out T parsed, out string? why))
            {
                error = Inadmissible(command, option, typed, why);
                return false;
            }

            value = parsed;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Reads one FS-10 §7 variable through its flag's own reader, leaving the value at its FS-10 §2
    /// default when the variable is unset or empty.
    /// </summary>
    /// <remarks>
    /// The <see cref="TryReadRow{T}"/> of the environment layer, and deliberately its shape: one
    /// value rather than every occurrence, because a process has one environment block and a name
    /// in it has one value, so FS-10 OPEN-5's question about a repeated row cannot arise.
    /// </remarks>
    private static bool TryReadVariable<T>(
        CliHost host,
        string variable,
        ValueReader<T> read,
        ref T value,
        [NotNullWhen(false)] out UsageError? refusal)
    {
        if (CliEnvironment.Value(host, variable) is not string typed)
        {
            refusal = null;
            return true;
        }

        if (!read(typed, out T parsed, out string? why))
        {
            refusal = new UsageError(
                $"{variable} is set to '{typed}', which is not accepted: {why}",
                Remedy: VariableRemedy);
            return false;
        }

        value = parsed;
        refusal = null;
        return true;
    }

    /// <summary>
    /// FS-10 §2's one repeatable row: every <c>--fonts-dir</c>, in the order it was typed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Order is the whole content of this row — FS-06 §1 step 1 scans the directories in the order
    /// it is given them and the first hit wins — so unlike every other row here the occurrences are
    /// kept rather than collapsed, and FS-10 OPEN-5 does not reach it: §2 marks this row repeatable
    /// outright.
    /// </para>
    /// <para>
    /// <b>A command line that names a directory replaces the variable's list rather than extending
    /// it.</b> FS-06 §1 step 1 spells the precedence for this row itself — "<c>--fonts-dir</c> (CLI)
    /// or <c>RENDLIO_FONTS_DIR</c> (env; CLI flag wins)" — and "wins" is what FS-10 §7's
    /// "flag &gt; env &gt; default" means for every other row: the flag's value <em>is</em> the
    /// effective value. Appending would make this the one row where a host could not override the
    /// environment at all, only add to it, and the order that decides which font wins would then
    /// depend on a variable the command line cannot see.
    /// </para>
    /// <para>
    /// <b>A directory that is not there is accepted, and that is FS-06's ruling rather than a gap.</b>
    /// <c>FontResolverOptions.FontDirectories</c> states it: a directory that does not exist
    /// contributes nothing to step 1, and the substitutions that follow are reported under FS-06
    /// §3's own W5xxx codes — so nothing is silently approximated (FS-00 §3 R2) and there is no
    /// unstated rule here to infer one from. The empty string is the one value refused, because it
    /// names no directory at all and §7.1 would echo it as one this run scanned.
    /// </para>
    /// <para>
    /// No path is expanded, normalised or rooted either. <c>~</c> is the shell's to expand and
    /// arrives already expanded when a shell was involved; expanding it here would be a rule no FS
    /// states, and it is exactly the kind of path handling that reads differently on this project's
    /// two gated platforms (<c>docs/DEVELOPMENT.md</c> §6 row 2).
    /// </para>
    /// </remarks>
    private static bool TryReadDirectories(
        ParsedCommandLine commandLine,
        ref IReadOnlyList<string> directories,
        [NotNullWhen(false)] out UsageError? error)
    {
        List<string> found = [];

        foreach (string typed in Values(commandLine, FontsDirOption))
        {
            if (typed.Length == 0)
            {
                error = new UsageError(
                    $"option '{FontsDirOption}' needs a directory path, not an empty value",
                    CliGrammar.Convert);
                return false;
            }

            found.Add(typed);
        }

        if (found.Count > 0)
        {
            directories = found;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// FS-10 §2's <c>--range</c>, every occurrence, in the order they were typed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Checked against FS-01 §4.6's grammar here and <em>again</em> inside the run, and that is not
    /// two rules: both go through <c>DefinedNameGrammar.TryParse</c>, so what the command line
    /// admits and what the pipeline admits cannot come apart. This front's copy exists to refuse
    /// before the container is opened — the same division <see cref="ForPageCount"/>'s remarks
    /// describe for <c>--png-pattern</c> — and it deliberately answers only the half argv can: a
    /// qualifier that names no sheet needs a workbook, and is <c>PrintRangeRefusedException</c>'s.
    /// </para>
    /// <para>
    /// The occurrences are carried as typed. FS-10 §7.1 echoes this row as given because FS-03 §4.1
    /// reads their order, so normalising them here would erase the thing the echo exists to
    /// preserve.
    /// </para>
    /// </remarks>
    private static bool TryReadRanges(
        ParsedCommandLine commandLine,
        ref IReadOnlyList<string> ranges,
        [NotNullWhen(false)] out UsageError? error)
    {
        List<string> found = [];

        foreach (string typed in Values(commandLine, RangeOption))
        {
            if (!DefinedNameGrammar.TryParse(typed, out _))
            {
                error = new UsageError(
                    $"'{RangeOption} {typed}' is not a sheet-qualified reference. Write it as "
                    + "<sheet>!<range>, for example \"Summary!A1:H40\" — the sheet qualifier is "
                    + "required, single-quote it when the name has a space, and a $ is optional",
                    CliGrammar.Convert);
                return false;
            }

            found.Add(typed);
        }

        if (found.Count > 0)
        {
            ranges = found;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// FS-10 §2's <b>OPEN-24</b>: <c>--sheets</c> and <c>--active-sheet</c> are two selections and a
    /// run may state one.
    /// </summary>
    /// <remarks>
    /// Refused rather than given a precedence, because §2 states none and the three readings a user
    /// could expect — intersection, union, explicit-names-win — print different documents. Admitting
    /// one later widens the surface; shipping the wrong one and correcting it would break FS-10 §9's
    /// promise.
    /// </remarks>
    private static UsageError? SelectionRefusal(ParsedCommandLine commandLine) =>
        commandLine.Has(ActiveSheetOption) && commandLine.Has(SheetsOption)
            ? new UsageError(
                $"'{SheetsOption}' and '{ActiveSheetOption}' each say which sheets to print, and a "
                + "run states one of them. Drop whichever you did not mean",
                CliGrammar.Convert)
            : null;

    /// <summary>
    /// FS-10 §2's two <c>--split-sheets</c> refusals that are decidable from argv alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>-o -</c> names one stream and a split run writes several documents; <c>--pages</c> selects
    /// within "the" document and a split run has no "the" document (<b>OPEN-25</b>); and
    /// <c>--emit-ir</c> names one file where a split run has N display lists. The fourth §2 names —
    /// a piped input, which has no <c>{stem}</c> — is refused by the pipeline rather than here,
    /// because whether the input has a file name is a fact about <c>&lt;input&gt;</c> that
    /// <c>ConvertCommand</c> resolves after this reader has run.
    /// </para>
    /// <para>
    /// The <c>-o</c> half is checked against the <c>-</c> token only. Whether a path that is not
    /// <c>-</c> is a directory that exists is <c>OutputDestination</c>'s, which already answers it
    /// for <c>--format png</c> under FS-10 <b>OPEN-21</b> and answers it for this flag by the same
    /// route.
    /// </para>
    /// </remarks>
    private static UsageError? SplitRefusal(ParsedCommandLine commandLine, PageSelection pages)
    {
        if (!commandLine.Has(SplitSheetsOption))
        {
            return null;
        }

        if (string.Equals(
            commandLine.ValueOf(CliGrammar.OutputOption),
            CliGrammar.StreamToken,
            StringComparison.Ordinal))
        {
            return new UsageError(
                $"'{CliGrammar.ShortOutputOption} {CliGrammar.StreamToken}' writes one document to "
                + $"standard output, and '{SplitSheetsOption}' writes one per selected sheet. Give "
                + "a directory to write them into",
                CliGrammar.Convert);
        }

        if (commandLine.ValueOf(CliGrammar.EmitIrOption) is not null)
        {
            return new UsageError(
                $"'{SplitSheetsOption}' writes one document per selected sheet and "
                + $"'{CliGrammar.EmitIrOption}' names one file, so there is no single display list "
                + "for it to describe. Drop whichever you did not mean",
                CliGrammar.Convert);
        }

        return pages.IsAll
            ? null
            : new UsageError(
                $"'{SplitSheetsOption}' writes several documents and '{PagesOption} "
                + $"{pages.Canonical}' selects pages within one. Drop whichever you did not mean",
                CliGrammar.Convert);
    }

    private static bool ReadFormat(
        string value,
        out OutputFormat format,
        [NotNullWhen(false)] out string? why)
    {
        foreach (OutputFormat candidate in Enum.GetValues<OutputFormat>())
        {
            if (string.Equals(value, candidate.ToToken(), StringComparison.Ordinal))
            {
                format = candidate;
                why = null;
                return true;
            }
        }

        // Ordinal, so `PDF` is refused rather than accepted: §2 spells the three tokens in lower
        // case and says nothing about any other spelling, and a case-folding rule invented here is
        // one FS-10 §9 then has to keep for ever.
        format = OutputFormat.Pdf;
        why = "the formats are "
            + string.Join(", ", Enum.GetValues<OutputFormat>().Select(static f => $"'{f.ToToken()}'"));
        return false;
    }

    private static bool ReadPages(
        string value,
        out PageSelection pages,
        [NotNullWhen(false)] out string? why)
    {
        if (PageSelection.TryParse(value, out PageSelection? parsed, out why))
        {
            pages = parsed;
            return true;
        }

        pages = PageSelection.All;
        return false;
    }

    private static bool ReadSheets(
        string value,
        out IReadOnlyList<string>? sheets,
        [NotNullWhen(false)] out string? why)
    {
        // Split and nothing else. §2 makes the match "exact, case-sensitive", so trimming a name
        // would make ' Data' select `Data` — the one thing an exact match promises it will not do.
        string[] names = value.Split(',');

        if (Array.Exists(names, static name => name.Length == 0))
        {
            // The syntax half of §2's "unknown name → exit 3": no workbook has a sheet with an
            // empty name, so this can only be a mistyped list — and saying so needs no workbook,
            // where UnknownSheetException's half of the same refusal does.
            sheets = null;
            why = "it has an empty name in it; write the names separated by single commas";
            return false;
        }

        sheets = names;
        why = null;
        return true;
    }

    private static bool ReadDefaultPaper(
        string value,
        out DefaultPaper paper,
        [NotNullWhen(false)] out string? why)
    {
        foreach (DefaultPaper candidate in Enum.GetValues<DefaultPaper>())
        {
            // Ordinal, for ReadFormat's reason: `A4` is refused, and the refusal spells `a4`.
            if (string.Equals(value, candidate.ToToken(), StringComparison.Ordinal))
            {
                paper = candidate;
                why = null;
                return true;
            }
        }

        paper = DefaultPaper.Letter;
        why = "the papers are "
            + string.Join(", ", Enum.GetValues<DefaultPaper>().Select(static p => $"'{p.ToToken()}'"));
        return false;
    }

    private static bool ReadDpi(string value, out int dpi, [NotNullWhen(false)] out string? why)
    {
        // NumberStyles.None and the invariant culture: no sign, no group separator, no surrounding
        // whitespace, and the same answer on every host (FS-00 §3 R4) — the dpi reaches the byte
        // string FS-07 §8.2 hashes, so it may not vary with CurrentCulture.
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out dpi))
        {
            dpi = ConvertOptions.DefaultDpi;
            why = "it is not a whole number";
            return false;
        }

        if (dpi < MinimumDpi || dpi > MaximumDpi)
        {
            // FS-07 §10.1: "out-of-range → invalid input, exit 3 (no silent clamping)". The remedy
            // says "clamped" outright, because clamping is what a user who typed 1200 will assume
            // happened, and a refusal read as a clamp is a refusal nobody acts on.
            dpi = ConvertOptions.DefaultDpi;
            why = $"the range is {MinimumDpi.ToString(CultureInfo.InvariantCulture)} to "
                + $"{MaximumDpi.ToString(CultureInfo.InvariantCulture)}, and a value outside it is "
                + "refused rather than clamped";
            return false;
        }

        why = null;
        return true;
    }

    private static bool ReadPngPattern(
        string value,
        out string pattern,
        [NotNullWhen(false)] out string? why)
    {
        if (value.Length == 0)
        {
            pattern = ConvertOptions.DefaultPngPattern;
            why = "a file name cannot be empty";
            return false;
        }

        // FS-07 OPEN-9: a brace opens one of the three tokens or the value is refused. The rule is the
        // engine's and is asked here so that a mistyped token is refused before the workbook is read,
        // and under every --format, as a --dpi out of range is.
        if (PngNamePattern.Check(value) is { } mistyped)
        {
            pattern = ConvertOptions.DefaultPngPattern;
            why = mistyped.Message;
            return false;
        }

        pattern = value;
        why = null;
        return true;
    }

    /// <summary>
    /// FS-10 §2's <c>--culture</c>: a BCP-47 tag the FS-02 §15.4 snapshot carries.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The accepted set is that snapshot and not whatever the host's ICU build happens to know.
    /// FS-02 §1 forbids the engine to read OS/ICU culture data at run time, so a tag outside §15.4
    /// has no <c>CultureSpec</c> for any part of this product to render with, and which tags an ICU
    /// build recognises differs between the two platforms this repo gates on
    /// (<c>docs/DEVELOPMENT.md</c> §6 row 3) — a validation that asked it would accept a command
    /// line here and refuse it in CI.
    /// </para>
    /// <para>
    /// <b>Refusing rather than falling back is FS-02 OPEN-26's documented fallback</b>, not a rule
    /// invented here. §15 rule 3 sends an unknown <em>section</em> LCID to the engine culture, and
    /// that remedy has nothing to say when the engine culture is itself the tag with no row; the
    /// alternatives are a silent fall back to <c>en-US</c>, which FS-00 §3 R2 forbids, and a new
    /// warning code, which FS-02's table does not have and this front may not mint.
    /// </para>
    /// </remarks>
    private static bool ReadCulture(string value, out string culture, [NotNullWhen(false)] out string? why)
    {
        culture = ConvertOptions.DefaultCulture;

        if (value.Length == 0)
        {
            // Named on its own, because the general message below would print the whole accepted
            // set for a value that is obviously a quoting accident. §7.1 would echo it as the
            // culture the run used, which is the reason it cannot simply be ignored.
            why = "a BCP-47 tag cannot be empty";
            return false;
        }

        if (!EngineCultures.IsSupported(value))
        {
            why = "the engine cultures are " + string.Join(", ", EngineCultures.SupportedTags)
                + ", matched exactly and case-sensitively (FS-02 §15.4)";
            return false;
        }

        culture = value;
        why = null;
        return true;
    }

    /// <summary>
    /// FS-11 §3.1's <c>--recalculate</c>: <c>auto</c>, <c>off</c> or <c>strict-v1</c>, and any other value
    /// is a usage error, exit 3.
    /// </summary>
    /// <remarks>
    /// The tokens come from <see cref="RecalcMode"/> rather than being typed here, which is
    /// what keeps the option's spelling and the FS-09 report schema's the same string while the two
    /// stay separately owned: <c>SandboxPolicy.StrictV1</c> deliberately does not derive from this
    /// enum, so that a schema revision cannot move which option value a sandbox refuses, and this
    /// front's tests hold the three spellings against each other rather than against one of them.
    /// Ordinal, so <c>OFF</c> is refused: §3.1 spells three tokens and no case-folding rule.
    /// </remarks>
    private static bool ReadRecalculate(
        string value,
        out RecalcMode mode,
        [NotNullWhen(false)] out string? why)
    {
        foreach (RecalcMode candidate in Enum.GetValues<RecalcMode>())
        {
            if (string.Equals(value, candidate.ToToken(), StringComparison.Ordinal))
            {
                mode = candidate;
                why = null;
                return true;
            }
        }

        mode = RecalcMode.Off;
        why = "the modes are "
            + string.Join(
                ", ",
                Enum.GetValues<RecalcMode>().Select(static candidate => $"'{candidate.ToToken()}'"));
        return false;
    }

    /// <summary>
    /// FS-10 §2's <c>--reference-date</c>: an ISO date, in the <c>yyyy-MM-dd</c> form §7.1 echoes.
    /// </summary>
    /// <remarks>
    /// Exact, invariant, no styles, and the same format constant the echo formats with — a value
    /// the CLI parsed one way and the report printed another would be two answers to "which day was
    /// this run anchored to", and that date is what FS-04's <c>timePeriod</c> rules are evaluated
    /// against.
    /// </remarks>
    private static bool ReadReferenceDate(
        string value,
        out DateOnly date,
        [NotNullWhen(false)] out string? why)
    {
        if (DateOnly.TryParseExact(
                value,
                RendlioBuild.ReleaseDateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date))
        {
            why = null;
            return true;
        }

        date = default;
        why = "an ISO date is written yyyy-mm-dd, four digits then two then two";
        return false;
    }

    /// <summary>
    /// FS-10 §2's <c>-o -</c> against <c>--format png</c> — the combination §2 describes twice and
    /// not compatibly (FS-10 OPEN-9).
    /// </summary>
    /// <remarks>
    /// §2's <c>-o</c> bullet admits <c>-</c> for "single-document formats only" and its
    /// <c>--format</c> row makes <c>png</c> "one file per page", so the two together refuse this.
    /// Its <c>--png-pattern</c> row reads the other way. OPEN-9 records the collision and why this
    /// is the branch that ships: refusing writes nothing, and a second PNG on a stream already
    /// carrying the first cannot be taken back.
    /// </remarks>
    private static UsageError? StdoutRefusal(ParsedCommandLine commandLine, OutputFormat format)
    {
        if (format != OutputFormat.Png
            || !string.Equals(
                commandLine.ValueOf(CliGrammar.OutputOption),
                CliGrammar.StreamToken,
                StringComparison.Ordinal))
        {
            return null;
        }

        return new UsageError(
            $"'{CliGrammar.ShortOutputOption} {CliGrammar.StreamToken}' writes one document to "
            + $"standard output, and '{FormatOption} {OutputFormat.Png.ToToken()}' writes one file "
            + "per page. Give a path to write the pages into",
            CliGrammar.Convert);
    }

    /// <summary>
    /// FS-10 §2's <c>--report -</c> against <c>--log-json</c> — two rows that both claim stderr and
    /// do not say what happens when one run asks for both (FS-10 OPEN-11).
    /// </summary>
    /// <remarks>
    /// <para>
    /// §2's <c>--report</c> row sends the FS-09 JSON to stderr on <c>-</c>, and its
    /// <c>--log-json</c> row makes the whole of stderr "NDJSON events". A report is a multi-line
    /// JSON object (FS-09 §2's form is indented), so putting one on a stream a consumer is reading
    /// a record per line from breaks every line of it — and §2 says nothing about framing the
    /// report as one record, about exempting it, or about refusing the pair.
    /// </para>
    /// <para>
    /// <b>Refused, and OPEN-11 records why that is the branch that ships.</b> It is FS-10 OPEN-9's
    /// reasoning applied to the same shape of collision: refusing writes nothing, and a report
    /// interleaved into an event stream a worker is parsing cannot be taken back. Admitting the
    /// pair later — framed as one NDJSON record, or emitted unframed after the last event — widens
    /// the surface rather than breaking a promise, which is the direction FS-10 §9 allows. The
    /// combination that FS-10 §2 actually calls for is untouched: the playground worker sets
    /// <c>--report</c> to a <em>path</em>, and a path with <c>--log-json</c> is not this case.
    /// </para>
    /// <para>
    /// <b>Every occurrence is checked, where <see cref="ConvertCommand"/> resolves the destination
    /// with <see cref="ParsedCommandLine.ValueOf"/>'s last one. The two readings differ
    /// deliberately.</b> A refusal has to hold under every candidate FS-10 OPEN-5 ruling for what a
    /// repeated row means, and under a first-wins ruling <c>--report - --report r.json</c> puts the
    /// report on stderr — so reading only the last occurrence would let the collision through on an
    /// argument order. Resolving a destination is the opposite problem: it has to pick exactly one,
    /// and until OPEN-5 settles, <c>ValueOf</c>'s last-occurrence convenience is what picks it.
    /// This is <see cref="SandboxRefusal"/>'s asymmetry for the same reason and
    /// <see cref="TryReadRow"/>'s, which validates every occurrence and keeps the last admissible
    /// one. The cost is that <c>--report - --report r.json --log-json</c> is refused although its
    /// effective destination is a path; the message quotes <c>--report -</c>, so which occurrence is
    /// meant is on the line, and dropping it is the remedy. Over-refusing is the reversible
    /// direction — FS-10 §9 admits widening a surface and not narrowing one.
    /// </para>
    /// </remarks>
    private static UsageError? FramedReportRefusal(ParsedCommandLine commandLine, CliHost host)
    {
        if (!CliVerbosity.From(commandLine, host).LogJson
            || !Values(commandLine, CliGrammar.ReportOption).Any(static destination =>
                string.Equals(destination, CliGrammar.StreamToken, StringComparison.Ordinal)))
        {
            return null;
        }

        return new UsageError(
            $"'{CliGrammar.ReportOption} {CliGrammar.StreamToken}' writes the report to standard "
            + $"error and '{CliGrammar.LogJsonOption}' makes standard error one JSON event per "
            + "line, so the report would break the stream it was written into. Write the report to "
            + $"a path, or drop '{CliGrammar.LogJsonOption}'",
            CliGrammar.Convert);
    }

    /// <summary>
    /// The value of every occurrence of one option, in the order it was typed.
    /// </summary>
    /// <remarks>
    /// <see cref="ParsedOption.Value"/> is null only for a row whose <see cref="CliOption.Value"/>
    /// is <see cref="OptionValue.None"/>, and none of the rows read through this is one — the
    /// parser refuses a value-taking option with no value before a
    /// <see cref="ParsedCommandLine"/> exists. Filtering rather than asserting is what keeps the
    /// callers free of a null-forgiving operator, and it is the idiom
    /// <see cref="FontsCommand"/> already reads the same row with.
    /// </remarks>
    private static IEnumerable<string> Values(ParsedCommandLine commandLine, string option) =>
        commandLine.Options
            .Where(occurrence => string.Equals(occurrence.Option.Name, option, StringComparison.Ordinal))
            .Select(static occurrence => occurrence.Value)
            .OfType<string>();

    /// <summary>The refusal one inadmissible value earns — FS-10 §4's "exactly what and the remedy".</summary>
    private static UsageError Inadmissible(string command, string option, string typed, string why) =>
        new($"'{option} {typed}' is not accepted: {why}", command);
}
