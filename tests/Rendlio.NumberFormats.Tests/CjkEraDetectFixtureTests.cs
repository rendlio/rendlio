using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// <c>spec/fixtures/NUM/cjk-era-detect</c>'s fixture-wide properties, the ones a per-case golden
/// cannot state: that the whole fixture is coverage of FS-02 §4's own rows rather than of a list this
/// file invented, that the report it produces names all three ids and exits 2, that the W2102 wording
/// is the FS's, that nothing renders a character the code and culture cannot account for, that two
/// runs over it are identical, and that era tokens mixed with every other token family §4 defines
/// never crash the compiler.
/// </summary>
/// <remarks>
/// <para>The per-case assertions — segments, class, colour, the W2102 multiset, and the feature
/// entries the compat report will carry — are all in <c>expected-strings.json</c> and run through
/// <see cref="ExpectedStringsFixtureTests"/>. This file deliberately asserts nothing a case could
/// have stated.</para>
/// <para><b>The sweep asserts no crash and a stable result, not a golden string.</b> What Excel does
/// with an era token beside a fraction separator is unmeasured — the load-verdict probe in
/// <c>docs/internal/oracle-probes/FS-02-era-fixture-load.md</c> settles openability and nothing
/// about rendering — so pinning an output for those combinations would be the guess FS-02's OPEN
/// rows exist to avoid. What is asserted is what the FS does promise: the compiler terminates, its
/// diagnostics are codes FS-02 publishes, and the same code twice is the same program.</para>
/// </remarks>
public sealed class CjkEraDetectFixtureTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    /// <summary>
    /// One fragment per token family §4's table defines, each an otherwise ordinary section, for the
    /// sweep to put an era token beside.
    /// </summary>
    /// <remarks>
    /// One per family rather than one per row: the sweep is about whether a dropped token leaves the
    /// rest of the section compilable, and two digit placeholders exercise that identically. The
    /// families §4 lists that are <em>themselves</em> the era rows are excluded, since they are the
    /// other axis.
    /// </remarks>
    private static readonly string[] Families =
    [
        "0",                    // digit placeholder, forced zero
        "#",                    // digit placeholder, no pad
        "?",                    // digit placeholder, pad segment
        "0.0",                  // decimal point
        "#,##0",                // grouping comma
        "0,",                   // trailing-comma scaling
        "0%",                   // percent
        "0E+0",                 // scientific marker
        "# ?/?",                // fraction separator
        "# ?/16",               // fixed denominator
        "*x0",                  // fill
        "_(0",                  // skip
        "\\x0",                 // escape
        "\"lit\"0",             // quoted literal
        "@",                    // text placeholder
        "General",              // General at a position
        "$0",                   // an unquoted literal
        "[Red]0",               // colour modifier
        "[Color3]0",            // indexed colour modifier
        "[>1]0;0",              // condition modifier
        "[$-409]0",             // locale modifier
        "yyyy-mm-dd",           // date fields
        "h:mm",                 // time fields
        "h:mm AM/PM",           // 12-hour switch
        "hh:mm a/p",            // the short designator
        "[h]:mm",               // elapsed
        "ss.00",                // fractional seconds
        "0;-0;\"z\";@",         // four sections
    ];

    /// <summary>The values the sweep renders each swept code over.</summary>
    /// <remarks>
    /// A date-range serial, the grammar probe value, a negative and a zero: enough for the section
    /// selector (§6) and both §10.1 rules to be reached, which is where a dropped token could
    /// plausibly have left a program that renders and then throws.
    /// </remarks>
    private static readonly double[] Values = [44927, 1234.5, -5, 0];

    /// <summary>The era row of §4's table, as the FS prints its two backticked spelling groups.</summary>
    private static readonly Regex EraRow = new(
        @"^\|\s*`(?<runs>[a-z ]+)`,\s*`\[DBNum(?<first>[0-9])\.\.(?<last>[0-9])\]`\s*\|",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    /// <summary>
    /// A row of FS-02's Warning-codes table: <c>| code | severity | template | when |</c>. FS-02
    /// prints the template unquoted, so the cell boundaries are all there is — the same reading
    /// <c>Fs02SeamContractTests</c> takes of the same table.
    /// </summary>
    /// <remarks>
    /// The template cell is read up to the first <c>|</c>, which is the whole of it for every row
    /// but W2110's — whose published wording contains a literal <c>{F800|F400}</c>. That row is not
    /// this fixture's and is never selected here; the one caller asks for W2102 by name.
    /// </remarks>
    private static readonly Regex WarningRow = new(
        @"^\|\s*(?<code>W2[0-9]{3})\s*\|\s*(?<severity>[a-z]+)\s*\|(?<template>[^|]*)\|",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    /// <summary>The <c>B1</c>/<c>B2</c> row of §4's table.</summary>
    private static readonly Regex CalendarRow = new(
        @"^\|\s*`(?<runs>B1 B2)`\s*\|",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    /// <summary>Every era and calendar spelling §4's two rows name, read out of the FS.</summary>
    public static TheoryData<string> Spellings
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string spelling in Modifiers())
            {
                data.Add(spelling);
            }

            return data;
        }
    }

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <summary>
    /// The fixture covers every spelling §4's two rows name — read out of the FS text, so a row
    /// gaining a spelling reds this rather than silently going unasserted. The unrecognised-modifier
    /// row is not machine-read: §4 defines it by exclusion and names no spellings, so its two cases
    /// are asserted by the fixture README and by <c>expected-strings.json</c> alone.
    /// </summary>
    [Theory]
    [MemberData(nameof(Spellings))]
    public void Every_spelling_FS02s_era_and_calendar_rows_name_is_carried_by_a_cell(string spelling)
    {
        IReadOnlyList<NumFixtureCell> cells = NumFixtures.Cells(NumFixtures.CjkEraDetect);

        cells.ShouldContain(
            cell => Carries(cell.Code, spelling),
            customMessage: $"No cell of {NumFixtures.CjkEraDetect} carries the §4 spelling "
                + $"'{spelling}'. §4's era and calendar rows are this fixture's subject, so a "
                + "spelling they name and it does not is coverage nothing asserts.");
    }

    /// <summary>
    /// The coverage theory above is only as good as <see cref="Carries"/>, and the way it goes wrong
    /// is silently: a helper that counted the <c>e</c> of <c>[Red]</c> would report the fixture as
    /// covering a spelling no cell exercises, and the theory would stay green while the guarantee
    /// evaporated. So the helper's own contract is pinned here — a letter run counts only where §4
    /// tokenizes, and never inside <c>[…]</c>, <c>"…"</c> or behind a <c>\</c>.
    /// </summary>
    [Fact]
    public void A_letter_run_inside_a_bracket_or_a_quote_is_not_a_token()
    {
        // The three regions §4 does not tokenize in.
        Carries("[Red]0", "e").ShouldBeFalse("the `e` of a colour name is not an era token");
        Carries("\"end\"0", "e").ShouldBeFalse("a quoted literal is not tokenized");
        Carries("\\e0", "e").ShouldBeFalse("§4's escape makes the next character a literal");

        // And the cell that made the false positive reachable: it carries `ggg` and a real `e`, so
        // the fix must not have cost it either token.
        Carries("[Red]ggge\"年\"m\"月\"d\"日\"", "ggg").ShouldBeTrue();
        Carries("[Red]ggge\"年\"m\"月\"d\"日\"", "e").ShouldBeTrue();

        // §4's longest-match rule, in both directions, across a skipped region.
        Carries("ggg", "g").ShouldBeFalse("`ggg` is one run of three, not a run of one");
        Carries("gggg\"年\"", "ggg").ShouldBeFalse("`gggg` is one run of four");
        Carries("[DBNum1]gg0", "gg").ShouldBeTrue();
        Carries("[DBNum1]0", "[DBNum1]").ShouldBeTrue("a bracketed spelling IS a substring match");
    }

    /// <summary>
    /// All three ids FS-02's Fixtures row names for this fixture reach an <c>unsupported</c>
    /// occurrence with a count of at least one when the fixture's cells are accumulated the way a
    /// conversion accumulates them — one <see cref="ReportBuilder"/> for the whole workbook. That is
    /// the shape a corpus gate scores: per-cell entries aggregate into one
    /// <c>(id, status, count)</c> row per id.
    /// </summary>
    [Fact]
    public void The_whole_fixture_reports_all_three_modifier_ids_unsupported_and_exits_two()
    {
        var builder = new ReportBuilder(Fs02ReportAdapter.Messages);
        foreach (NumFixtureCell cell in NumFixtures.Cells(NumFixtures.CjkEraDetect))
        {
            var engine = new NumberFormatEngine();
            CompiledFormat compiled = engine.Compile(cell.Code, CultureSpec.EnUs, date1904: false, Palette);
            FormatResult result = engine.Format(CellValue.ForNumber(cell.Number), compiled);
            Fs02ReportAdapter.Report(
                builder,
                [.. compiled.Diagnostics, .. result.Diagnostics],
                Fs02ReportAdapter.Location(cell.Code));
        }

        CompatibilityReport report = builder.Build(Fs02ReportAdapter.Envelope());

        string[] evidenced = [Features.F_NUM_CjkEra, Features.F_NUM_LangModifier, Features.F_NUM_ThaiCalendar];
        report.Features.Select(static entry => entry.Id).ShouldBe(
            evidenced,
            customMessage: "The fixture's three ids, and only those: an occurrence under a fourth "
                + "would be a NUM feature this workbook was never meant to grade.");

        foreach (string id in evidenced)
        {
            FeatureEntry entry = report.Features
                .Where(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem(id);
            entry.Status.ShouldBe(FeatureStatus.Unsupported, id);
            entry.Count.ShouldBeGreaterThanOrEqualTo(1, id);
        }

        // FS-09 §4's ladder over the whole workbook, and FS-00 §8's mapping of that verdict. This is
        // the sentence the fixture exists to make true: content this milestone cannot render is
        // reported, and a run carrying it does not claim success.
        report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        report.Result.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// Every W2102 the fixture raises is worded by FS-02's own Warning-codes table, with the dropped
    /// token in the hole — read out of the FS, so the wording the operator sees is pinned to the
    /// document rather than to the constant the module happens to hold.
    /// </summary>
    /// <remarks>
    /// The token is checked to be a substring of the code that produced it. Without that, a
    /// tokenizer that dropped the right number of tokens and named the wrong ones would pass: the
    /// message is the only place the report says <em>which</em> modifier was unsupported, and it is
    /// what an operator greps for.
    /// </remarks>
    [Fact]
    public void Every_W2102_the_fixture_raises_is_worded_by_FS02s_own_table()
    {
        Match row = WarningRow.Matches(RepoPaths.Text(Fs02))
            .Single(static match => string.Equals(
                match.Groups["code"].Value,
                NumberFormatWarnings.UnsupportedModifier,
                StringComparison.Ordinal));

        // FS-02 prints named holes; the shape of the sentence around them is what is asserted.
        string[] literal = [.. row.Groups["template"].Value.Trim().Split(["{token}"], StringSplitOptions.None)];
        literal.Length.ShouldBe(2, row.Value);
        var worded = new Regex(
            "^" + Regex.Escape(literal[0]) + "(?<token>.*)" + Regex.Escape(literal[1]) + "$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5));

        int checkedWarnings = 0;
        foreach (NumFixtureCell cell in NumFixtures.Cells(NumFixtures.CjkEraDetect))
        {
            var engine = new NumberFormatEngine();
            CompiledFormat compiled = engine.Compile(cell.Code, CultureSpec.EnUs, date1904: false, Palette);
            FormatResult result = engine.Format(CellValue.ForNumber(cell.Number), compiled);
            CompatibilityReport report = Fs02ReportAdapter.BuildReport(
                cell.Code,
                [.. compiled.Diagnostics, .. result.Diagnostics]);

            foreach (ReportWarning warning in report.Warnings)
            {
                if (!string.Equals(
                    warning.Code,
                    NumberFormatWarnings.UnsupportedModifier,
                    StringComparison.Ordinal))
                {
                    // The only other code this fixture raises is §5 step 6's rejection, at the two
                    // §4-boundary cells. Anything else is a path the fixture did not intend.
                    warning.Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode, cell.Code);
                    warning.Message.ShouldContain(cell.Code, customMessage: cell.Code);
                    continue;
                }

                warning.Severity.ShouldBe(WarningSeverity.Warn, cell.Code);
                Match matched = worded.Match(warning.Message);
                matched.Success.ShouldBeTrue(
                    customMessage: $"'{cell.Code}' raised \"{warning.Message}\", which is not "
                        + $"FS-02's W2102 wording \"{row.Groups["template"].Value.Trim()}\".");

                string token = matched.Groups["token"].Value;
                token.ShouldNotBeEmpty(cell.Code);
                cell.Code.ShouldContain(
                    token,
                    customMessage: $"'{cell.Code}' reported modifier '{token}', which is not a "
                        + "token of that code — the message is the only place the report names "
                        + "which modifier was unsupported.");
                checkedWarnings++;
            }
        }

        // Every cell but the two rejected ones raises at least one, and four raise more than one.
        checkedWarnings.ShouldBeGreaterThan(NumFixtures.Cells(NumFixtures.CjkEraDetect).Count);
    }

    /// <summary>
    /// No case renders an era name, a shaped numeral or a Buddhist year — asserted without naming
    /// one, because naming one would be a claim about calendar data this milestone does not ship.
    /// Every character of every rendered segment either appears in the case's own format code or is
    /// an ASCII digit or one of the engine culture's numeric separators, so any glyph the engine
    /// invented from era or numeral data fails here.
    /// </summary>
    [Fact]
    public void No_case_renders_a_character_the_code_and_the_culture_cannot_account_for()
    {
        CultureSpec culture = CultureSpec.EnUs;
        int examined = 0;
        foreach (NumFixtureCell cell in NumFixtures.Cells(NumFixtures.CjkEraDetect))
        {
            var engine = new NumberFormatEngine();
            FormatResult result = engine.Format(
                CellValue.ForNumber(cell.Number),
                engine.Compile(cell.Code, culture, date1904: false, Palette));

            foreach (OutSegment segment in result.Segments)
            {
                if (segment is not OutText text)
                {
                    continue;
                }

                foreach (char character in text.Text)
                {
                    examined++;
                    bool accounted = char.IsAsciiDigit(character)
                        || cell.Code.Contains(character, StringComparison.Ordinal)
                        || culture.DecimalSep.Contains(character, StringComparison.Ordinal)
                        || culture.GroupSep.Contains(character, StringComparison.Ordinal);
                    accounted.ShouldBeTrue(
                        customMessage: $"'{cell.Code}' rendered '{text.Text}', which contains "
                            + $"U+{((int)character).ToString("X4", CultureInfo.InvariantCulture)} — "
                            + "a character neither the code nor the culture's separators account "
                            + "for. FS-02's Scope puts era names and [DBNumN] numeral shaping in M5 "
                            + "and B1/B2 outside the product, so rendering one is a scope violation "
                            + "rather than a bonus.");
                }
            }
        }

        // Non-vacuity: a fixture whose cases all rendered nothing — or a rendering path that
        // silently stopped emitting text segments — would satisfy every assertion above.
        examined.ShouldBeGreaterThan(NumFixtures.Cells(NumFixtures.CjkEraDetect).Count);
    }

    /// <summary>
    /// Two runs over the whole fixture — fresh engines, so the §5 memo is cold both times — produce
    /// identical segments, identical diagnostics and an identical report. FS-00 §3 R4.
    /// </summary>
    [Fact]
    public void Two_runs_over_the_whole_fixture_produce_identical_output()
    {
        string[] first = RenderAll();
        string[] second = RenderAll();

        second.ShouldBe(first);

        // Not merely stable — non-empty and per-cell distinct enough to be worth comparing: a
        // RenderAll that returned twenty copies of one string would satisfy the line above.
        first.Length.ShouldBe(NumFixtures.Cells(NumFixtures.CjkEraDetect).Count);
        first.Distinct(StringComparer.Ordinal).Count().ShouldBeGreaterThan(1);
    }

    /// <summary>
    /// The sweep: every era and calendar spelling §4 names, against one fragment per other token
    /// family §4 defines, in both orders, over four values. No throw, every diagnostic a code FS-02
    /// publishes, and the same code compiled twice is the same program.
    /// </summary>
    /// <param name="spelling">The era or calendar spelling under test.</param>
    [Theory]
    [MemberData(nameof(Spellings))]
    public void An_era_token_beside_every_other_token_family_neither_crashes_nor_drifts(string spelling)
    {
        string[] published = [.. NumberFormatWarnings.Rows.Select(static row => row.Code)];
        int swept = 0;
        int formatted = 0;

        foreach (string family in Families)
        {
            string[] orders = [spelling + family, family + spelling];
            foreach (string code in orders)
            {
                var engine = new NumberFormatEngine();
                CompiledFormat compiled = Should.NotThrow(
                    () => engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette),
                    code);

                foreach (FormatDiagnostic diagnostic in compiled.Diagnostics)
                {
                    published.ShouldContain(diagnostic.Code, code);
                }

                foreach (double value in Values)
                {
                    string label = code + " @ " + value.ToString("R", CultureInfo.InvariantCulture);
                    FormatResult? rendered = Render(engine, compiled, value, label);
                    if (rendered is not FormatResult result)
                    {
                        continue;
                    }

                    foreach (FormatDiagnostic diagnostic in result.Diagnostics)
                    {
                        published.ShouldContain(diagnostic.Code, code);
                    }

                    // Determinism at the swept combination, not only at the committed cells: a
                    // second compile of the same key has to be the same program, and formatting it
                    // again the same segments.
                    CompiledFormat again = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
                    CompiledFormats.Describe(again).ShouldBe(CompiledFormats.Describe(compiled), code);
                    ExpectedStrings.Describe(Render(engine, again, value, label)?.Segments ?? [])
                        .ShouldBe(ExpectedStrings.Describe(result.Segments), code);
                    formatted++;
                }

                swept++;
            }
        }

        // The sweep is only evidence if it swept: an empty Families would make every assertion
        // above vacuous and the theory would still be green. And a sweep that reached only staged
        // renderers would have compiled everything and rendered nothing.
        swept.ShouldBe(Families.Length * 2);
        formatted.ShouldBeGreaterThan(Families.Length);
    }

    /// <summary>
    /// Formats one swept combination, or returns null when the program selects a renderer the FS-02
    /// front has not landed. The engine stages four of them and throws a
    /// <see cref="NotImplementedException"/> naming the owning FS section rather than producing an
    /// empty cell, so a staged path is a known gap and not this sweep's subject — but only if it
    /// really is one of those four, which is what the two assertions here establish. Anything else
    /// propagates, which is the crash the sweep is looking for.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="compiled">The compiled program.</param>
    /// <param name="value">The value.</param>
    /// <param name="label">The code and value, for a readable failure.</param>
    /// <returns>The result, or null for a staged renderer.</returns>
    private static FormatResult? Render(
        NumberFormatEngine engine,
        CompiledFormat compiled,
        double value,
        string label)
    {
        try
        {
            return engine.Format(CellValue.ForNumber(value), compiled);
        }
        catch (NotImplementedException staged)
        {
            staged.Message.ShouldEndWith(" lands it.", customMessage: label);
            staged.Message.ShouldContain("is not implemented yet: FS-02 §", customMessage: label);

            // A staged throw has to be attributable to the program: either every section is a text
            // section (§12 rule 4's routing) or the code carries a section kind whose renderer is
            // one of the four the engine stages. A NotImplementedException from a Number, Date,
            // General or LiteralOnly program would be a defect wearing a staged message.
            SectionKind[] kinds = [.. compiled.Sections.Select(static section => section.Kind)];
            bool attributable = kinds.All(static kind => kind == SectionKind.Text)
                || kinds.Any(static kind => kind is SectionKind.Scientific
                    or SectionKind.Fraction
                    or SectionKind.Elapsed
                    or SectionKind.Text);
            attributable.ShouldBeTrue(
                customMessage: $"{label} threw the staged NotImplementedException, but its "
                    + $"sections are [{string.Join(", ", kinds)}] — all of them kinds the engine "
                    + "renders. A staged message on an implemented path is a defect.");
            return null;
        }
    }

    /// <summary>Every era and calendar spelling FS-02 §4's two rows name.</summary>
    /// <returns>The spellings, in FS order.</returns>
    private static List<string> Modifiers()
    {
        string fs02 = RepoPaths.Text(Fs02);

        Match era = EraRow.Matches(fs02).ShouldHaveSingleItem(
            "§4's era row is the one row whose first cell is a run of lower-case era letters "
            + "followed by a `[DBNumN..M]` group.");
        Match calendar = CalendarRow.Matches(fs02).ShouldHaveSingleItem("§4's `B1 B2` row.");

        int first = int.Parse(era.Groups["first"].Value, CultureInfo.InvariantCulture);
        int last = int.Parse(era.Groups["last"].Value, CultureInfo.InvariantCulture);
        (last > first).ShouldBeTrue(era.Value);

        List<string> spellings =
        [
            .. era.Groups["runs"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            .. Enumerable.Range(first, last - first + 1)
                .Select(static n => "[DBNum" + n.ToString(CultureInfo.InvariantCulture) + "]"),
            .. calendar.Groups["runs"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries),
        ];

        spellings.Count.ShouldBe(spellings.Distinct(StringComparer.Ordinal).Count());
        return spellings;
    }

    /// <summary>
    /// Whether a format code carries a spelling <em>as a token</em>. For the bracketed and
    /// two-character spellings a substring is the token; for the letter runs it is not — <c>g</c> is
    /// in <c>ggg</c> and <c>e</c> is in <c>ee</c>, so a run has to be bounded by a different
    /// character on both sides to be that run and not a longer one (§4's longest-match rule).
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="spelling">The spelling.</param>
    /// <returns>True when the code carries it.</returns>
    /// <remarks>
    /// A letter run inside <c>[…]</c> or <c>"…"</c> does not count, because §4 does not tokenize
    /// there: the <c>e</c> of <c>[Red]</c> and the <c>d</c> of a quoted <c>"日"</c>-style literal are
    /// not era or date tokens. Without the skip, <c>[Red]ggge"年"m"月"d"日"</c> would satisfy the
    /// spelling <c>e</c> on the strength of a colour name, and the guarantee this helper exists for —
    /// that a spelling §4 gains is carried by a cell that really exercises it — would be weaker than
    /// it reads.
    /// </remarks>
    private static bool Carries(string code, string spelling)
    {
        if (!char.IsAsciiLetterLower(spelling[0]))
        {
            return code.Contains(spelling, StringComparison.Ordinal);
        }

        char run = spelling[0];
        for (int index = 0; index < code.Length; index++)
        {
            switch (code[index])
            {
                case '[':
                    index = Skip(code, index, ']');
                    continue;

                case '"':
                    index = Skip(code, index, '"');
                    continue;

                case '\\':
                    // §4's escape: the next character is a literal whatever it is.
                    index++;
                    continue;

                default:
                    break;
            }

            if (code[index] != run || (index > 0 && code[index - 1] == run))
            {
                continue;
            }

            int end = index;
            while (end < code.Length && code[end] == run)
            {
                end++;
            }

            if (end - index == spelling.Length)
            {
                return true;
            }

            index = end - 1;
        }

        return false;
    }

    /// <summary>
    /// The index of a region's closing delimiter, or the last index when the code does not close it —
    /// an unterminated region is §4's own W2101, and for this helper's purposes it tokenizes nothing
    /// either way.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="open">The index of the opening delimiter.</param>
    /// <param name="close">The closing delimiter.</param>
    /// <returns>The index to continue the scan from.</returns>
    private static int Skip(string code, int open, char close)
    {
        int end = code.IndexOf(close, open + 1);
        return end < 0 ? code.Length - 1 : end;
    }

    /// <summary>One line per cell: the segments, the class, the colour and the diagnostics.</summary>
    /// <returns>The renderings, in cell order.</returns>
    private static string[] RenderAll()
    {
        List<string> lines = [];
        foreach (NumFixtureCell cell in NumFixtures.Cells(NumFixtures.CjkEraDetect))
        {
            var engine = new NumberFormatEngine();
            CompiledFormat compiled = engine.Compile(cell.Code, CultureSpec.EnUs, date1904: false, Palette);
            FormatResult result = engine.Format(CellValue.ForNumber(cell.Number), compiled);
            string diagnostics = string.Join(
                " ",
                compiled.Diagnostics.Concat(result.Diagnostics)
                    .Select(static entry => entry.Kind + "/" + entry.Code + "/"
                        + string.Join(",", entry.MessageArgs)));
            lines.Add(
                ExpectedStrings.Describe(result.Segments)
                + " | " + result.Class
                + " | " + (result.ColorOverride?.ToString("X8", CultureInfo.InvariantCulture) ?? "-")
                + " | " + result.NumericHashEligible.ToString(CultureInfo.InvariantCulture)
                + " | " + diagnostics);
        }

        return [.. lines];
    }
}
