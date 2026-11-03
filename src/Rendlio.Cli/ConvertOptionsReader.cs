using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Engine;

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
/// implemented by three fronts, one concern each. This one owns format and selection —
/// <c>--format</c>, <c>--pages</c>, <c>--sheets</c>, <c>--dpi</c>, <c>--png-pattern</c> and
/// <c>--title</c> — and reads exactly those. Every other row is left at
/// <see cref="ConvertOptions"/>' default, which is what the FS-10 §7.1 echo then reports: not a
/// lie, but not yet that run's own value either, and the front that lands each row wires it here.
/// </para>
/// <para>
/// <b>An option passed twice is validated twice.</b> FS-10 OPEN-5 has not settled what a repeated
/// row means, so <see cref="TryReadRow"/> checks <em>every</em> occurrence and keeps the last
/// admissible one. That is deliberately not a ruling: it is the branch every candidate ruling
/// agrees on for the case that matters, since <c>--dpi 700 --dpi 300</c> carries a value FS-07
/// §10.1 refuses whichever occurrence a later ruling picks. Which of two <em>admissible</em>
/// occurrences is used is <see cref="ParsedCommandLine.ValueOf"/>'s last-occurrence convenience,
/// and OPEN-5 notes that whichever way it settles it is visible in the §7.1 echo.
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
    // CliGrammarContractTests holds against FS-10 §2 itself — and ConvertOptionsReaderTests checks
    // these six against that table, because a row renamed on one side would leave this one reading
    // a flag the parser no longer knows: ValueOf of an absent option is null, and null is "at its
    // default", so the option would silently stop being read.
    private const string FormatOption = "--format";
    private const string PagesOption = "--pages";
    private const string SheetsOption = "--sheets";
    private const string DpiOption = "--dpi";
    private const string PngPatternOption = "--png-pattern";
    private const string TitleOption = "--title";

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
    /// <param name="options">The run's effective options, when every value was admissible.</param>
    /// <param name="error">The first refusal, when one was not.</param>
    /// <returns>Whether every value the command line carried is one FS-10 §2 admits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="commandLine"/> is null.</exception>
    /// <remarks>
    /// The <em>first</em> refusal and not all of them: FS-10 §4's exit-3 row asks for "exactly what
    /// and the remedy", and a user who mistyped two flags fixes them one run at a time either way.
    /// Rows are read in §2's own order, so which one is reported is the table's order rather than
    /// an accident of this method.
    /// </remarks>
    public static bool TryRead(
        ParsedCommandLine commandLine,
        [NotNullWhen(true)] out ConvertOptions? options,
        [NotNullWhen(false)] out UsageError? error)
    {
        ArgumentNullException.ThrowIfNull(commandLine);

        options = null;

        OutputFormat format = OutputFormat.Pdf;
        PageSelection pages = PageSelection.All;
        IReadOnlyList<string>? sheets = null;
        int dpi = ConvertOptions.DefaultDpi;
        string pngPattern = ConvertOptions.DefaultPngPattern;

        if (!TryReadRow(commandLine, FormatOption, ReadFormat, ref format, out error)
            || !TryReadRow(commandLine, PagesOption, ReadPages, ref pages, out error)
            || !TryReadRow(commandLine, SheetsOption, ReadSheets, ref sheets, out error)
            || !TryReadRow(commandLine, DpiOption, ReadDpi, ref dpi, out error)
            || !TryReadRow(commandLine, PngPatternOption, ReadPngPattern, ref pngPattern, out error))
        {
            return false;
        }

        if (StdoutRefusal(commandLine, format) is UsageError stdout)
        {
            error = stdout;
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
        foreach (ParsedOption occurrence in commandLine.Options)
        {
            if (!string.Equals(occurrence.Option.Name, option, StringComparison.Ordinal)
                || occurrence.Value is not string typed)
            {
                continue;
            }

            if (!read(typed, out T parsed, out string? why))
            {
                error = new UsageError(
                    $"'{option} {typed}' is not accepted: {why}",
                    CliGrammar.Convert);
                return false;
            }

            value = parsed;
        }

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
}
