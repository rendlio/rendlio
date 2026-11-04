using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Engine;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli;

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
/// selection — <c>--format</c>, <c>--pages</c>, <c>--sheets</c>, <c>--dpi</c>,
/// <c>--png-pattern</c> and <c>--title</c>; font, culture and recalculation — <c>--culture</c>,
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
/// <b>What it cannot decide, and does not pretend to.</b> Two of FS-10 §2's rules are functions of
/// the page count — a <c>--png-pattern</c> without <c>{page}</c> is only wrong for a document with
/// more than one page, and a <c>--pages</c> selection can only overrun a document that has been
/// paginated. This tree has no layout stage, so neither is reachable. <see cref="ForPageCount"/> is
/// the first, written against the page count it needs, for the front that will have one to give it;
/// the second is FS-10 OPEN-10 and is answered nowhere yet.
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

    // The §2 spellings, once. Every one is also a row of CliGrammar.ConvertOptionTable — which
    // CliGrammarContractTests holds against FS-10 §2 itself — and both fronts' tests check their
    // own rows against that table, because a row renamed on one side would leave this one reading
    // a flag the parser no longer knows: ValueOf of an absent option is null, and null is "at its
    // default", so the option would silently stop being read. Four of the font/culture/recalc
    // spellings already have a constant on CliGrammar — three because FS-10 §3 reuses them, one
    // because two files refuse it — and those are aliases, not second spellings.
    private const string FormatOption = "--format";
    private const string PagesOption = "--pages";
    private const string SheetsOption = "--sheets";
    private const string DpiOption = "--dpi";
    private const string PngPatternOption = "--png-pattern";
    private const string TitleOption = "--title";
    private const string CultureOption = CliGrammar.CultureOption;
    private const string FontsDirOption = CliGrammar.FontsDirOption;
    private const string UseSystemFontsOption = CliGrammar.UseSystemFontsOption;
    private const string RecalculateOption = CliGrammar.RecalculateOption;
    private const string ReferenceDateOption = "--reference-date";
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

        OutputFormat format = OutputFormat.Pdf;
        PageSelection pages = PageSelection.All;
        IReadOnlyList<string>? sheets = null;
        int dpi = ConvertOptions.DefaultDpi;
        string pngPattern = ConvertOptions.DefaultPngPattern;
        string culture = ConvertOptions.DefaultCulture;
        RecalcMode recalculate = RecalcMode.Off;
        DateOnly referenceDate = host.Today;

        if (!TryReadRow(commandLine, FormatOption, ReadFormat, ref format, out error)
            || !TryReadRow(commandLine, PagesOption, ReadPages, ref pages, out error)
            || !TryReadRow(commandLine, SheetsOption, ReadSheets, ref sheets, out error)
            || !TryReadRow(commandLine, DpiOption, ReadDpi, ref dpi, out error)
            || !TryReadRow(commandLine, PngPatternOption, ReadPngPattern, ref pngPattern, out error)
            || !TryReadRow(commandLine, CultureOption, ReadCulture, ref culture, out error)
            || !TryReadDirectories(commandLine, out IReadOnlyList<string>? fontsDirs, out error)
            || !TryReadRow(commandLine, RecalculateOption, ReadRecalculate, ref recalculate, out error)
            || !TryReadRow(commandLine, ReferenceDateOption, ReadReferenceDate, ref referenceDate, out error))
        {
            return false;
        }

        if (StdoutRefusal(commandLine, format) is UsageError stdout)
        {
            error = stdout;
            return false;
        }

        if (FramedReportRefusal(commandLine) is UsageError framed)
        {
            error = framed;
            return false;
        }

        options = new ConvertOptions
        {
            Format = format,
            Pages = pages.Canonical,
            Sheets = sheets,
            Dpi = dpi,
            PngPattern = pngPattern,

            // §2 states no rule a title can break — any text is a title — so there is nothing to
            // validate and the value is carried as typed. Absent stays null: FS-07 §9's stem
            // fallback is the emitter's, and FS-10 §7.1's row for this option says why it may not
            // be resolved here.
            Title = commandLine.ValueOf(TitleOption),
            Culture = culture,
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
            // sixteen keys §7.1 hashes: a --deterministic run whose echo read `false` would derive
            // its document ID from a description of a different run.
            Deterministic = commandLine.Has(DeterministicOption),
            Sandbox = host.Sandbox.IsEnabled,
        };

        error = null;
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
    /// FS-10 §2's <c>--sheets</c> against the workbook that was read: "Sheet filter by name (exact,
    /// case-sensitive); unknown name → exit 3".
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="sheetNames">
    /// Every sheet the workbook declares, in <c>workbook.xml</c> order — <c>Sheet.Name</c>
    /// unescaped, which is the name §2 matches against.
    /// </param>
    /// <returns>The refusal, or <see langword="null"/> when every named sheet is in the workbook.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para>
    /// Not part of <see cref="TryRead"/> because it cannot be: a name is unknown only relative to a
    /// workbook, and the workbook is read after the command line. It is a usage error all the same
    /// — what is wrong is a value the user typed, not the file.
    /// </para>
    /// <para>
    /// <b>Ordinal, and the remedy leans on that.</b> §2 makes the match exact and case-sensitive
    /// and FS-10 OPEN-1 keeps globbing out until M3, so a name differing only in case is refused —
    /// which is the one refusal here a user is likely to read as a bug. When exactly one sheet
    /// matches case-insensitively the message names it, so the diagnosis is in the message rather
    /// than in a contract the user has not read. Every sheet counts, not only the ones with print
    /// content: §2's default is "all with print content" and its filter is by name, so a name the
    /// workbook really has is not an unknown name whatever ends up on a page.
    /// </para>
    /// <para>
    /// <b>The refusal carries no <see cref="UsageError.OptionsFor"/>, and <see cref="ForPageCount"/>
    /// deliberately does.</b> That record's own contract sets the field "for a failure inside a
    /// command, where the remedy is a flag the user has not seen", and the two refusals differ on
    /// exactly that: a pattern missing <c>{page}</c> is fixed by reading <c>--png-pattern</c>'s row,
    /// while a sheet name that is not in the workbook is fixed by looking at the workbook — the
    /// option table has nothing to add and twenty rows would bury the one line that matters. The
    /// asymmetry is the ruling, not a call site the post-rebase fixup missed.
    /// </para>
    /// </remarks>
    public static UsageError? ForWorkbook(ConvertOptions options, IReadOnlyList<string> sheetNames)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sheetNames);

        if (options.Sheets is not IReadOnlyList<string> requested)
        {
            return null;
        }

        foreach (string name in requested)
        {
            if (sheetNames.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            string[] byCase =
            [
                .. sheetNames.Where(sheet => string.Equals(sheet, name, StringComparison.OrdinalIgnoreCase)),
            ];

            // The offending NAME, attributed to the flag it came from — not quoted as a whole flag
            // invocation. `--sheets Summary,Nope` is one occurrence carrying two names, and
            // "'--sheets Nope' names no sheet" would show the user a command line they did not
            // type.
            return new UsageError(
                $"'{name}' (from {SheetsOption}) names no sheet in this workbook. "
                + (byCase.Length == 1
                    ? $"It has one called '{byCase[0]}', and sheet names are matched exactly and "
                        + "are case-sensitive"
                    : "Sheet names are matched exactly and are case-sensitive"));
        }

        return null;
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
        [NotNullWhen(false)] out UsageError? error)
    {
        foreach (string typed in Values(commandLine, option))
        {
            if (!read(typed, out T parsed, out string? why))
            {
                error = Inadmissible(CliGrammar.Convert, option, typed, why);
                return false;
            }

            value = parsed;
        }

        error = null;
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
        [NotNullWhen(true)] out IReadOnlyList<string>? directories,
        [NotNullWhen(false)] out UsageError? error)
    {
        List<string> found = [];

        foreach (string typed in Values(commandLine, FontsDirOption))
        {
            if (typed.Length == 0)
            {
                directories = null;
                error = new UsageError(
                    $"option '{FontsDirOption}' needs a directory path, not an empty value",
                    CliGrammar.Convert);
                return false;
            }

            found.Add(typed);
        }

        directories = found;
        error = null;
        return true;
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
            // where ForWorkbook's half of the same refusal does.
            sheets = null;
            why = "it has an empty name in it; write the names separated by single commas";
            return false;
        }

        sheets = names;
        why = null;
        return true;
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
    /// FS-11 §3.8's <c>--recalculate</c>: "accepts exactly <c>off</c> and <c>strict-v1</c>; any
    /// other value is a usage error, exit 3".
    /// </summary>
    /// <remarks>
    /// The two tokens come from <see cref="RecalcMode"/> rather than being typed here, which is
    /// what keeps the option's spelling and the FS-09 report schema's the same string while the two
    /// stay separately owned: <c>SandboxPolicy.StrictV1</c> deliberately does not derive from this
    /// enum, so that a schema revision cannot move which option value a sandbox refuses, and this
    /// front's tests hold the three spellings against each other rather than against one of them.
    /// Ordinal, so <c>OFF</c> is refused: §3.8 spells two tokens and no case-folding rule.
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
    private static UsageError? FramedReportRefusal(ParsedCommandLine commandLine)
    {
        if (!CliVerbosity.From(commandLine).LogJson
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
