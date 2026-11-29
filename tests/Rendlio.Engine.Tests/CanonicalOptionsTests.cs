using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-10 §7.1, the canonical options form. Two consumers depend on it byte for byte — the
/// <c>options</c> block of an FS-09 §2 report, and the string FS-07 §8.2 hashes with the input bytes
/// to derive a <c>--deterministic</c> document ID — so the tests below assert the form against the
/// document that defines it rather than against itself.
/// <para>
/// The key set is the part worth pinning hardest. §7.1 fixes membership per option row, so a later
/// child wiring a flag must not be able to add or drop a key: an added key changes every document ID
/// for an unchanged command line, and a dropped one makes the report describe a run that did not
/// happen.
/// </para>
/// </summary>
public sealed class CanonicalOptionsTests
{
    private const string Fs10 = "FS-10-cli.md";

    /// <summary>The <c>### 7.1</c> heading, which the FS's own numbering makes load-bearing.</summary>
    private const string FormHeading = "### 7.1";

    /// <summary>A backticked token — the key cell of a §7.1 table row.</summary>
    private static readonly Regex Backticked = new(@"`([^`]+)`", RegexOptions.None);

    /// <summary>
    /// Options with every row moved off its default at once — a run that exercises every value shape
    /// the form can carry, for the tests that need one form rather than a comparison between two.
    /// </summary>
    /// <remarks>
    /// Deliberately <em>not</em> the shape that proves each key is wired to its own property: three
    /// rows here (<c>deterministic</c>, <c>useSystemFonts</c>, <c>sandbox</c>) share a default and
    /// share a moved value, so any permutation of the three leaves this form byte-identical. That is
    /// <see cref="Every_option_row_reaches_its_own_key_and_no_other"/>'s job, and it moves one row at
    /// a time for exactly this reason.
    /// </remarks>
    private static ConvertOptions Distinct { get; } = new()
    {
        Format = OutputFormat.PdfA,
        Pages = "2-3,7",
        Sheets = ["Summary", "Data"],
        Dpi = 200,
        PngPattern = "p{page}.png",
        Culture = "de-DE",
        FontsDirs = ["/fonts/one", "/fonts/two"],
        UseSystemFonts = true,
        Recalculate = RecalcMode.Off,
        ReferenceDate = new DateOnly(2026, 8, 19),
        Deterministic = true,
        LicenseMode = "licensed:professional",
        Sandbox = true,
        Title = "Quarterly review",
    };

    [Fact]
    public void The_declared_keys_are_exactly_the_ones_FS10_section_7_1_tabulates()
    {
        string[] documented = [.. Fs10FormKeys()];

        // Self-check: an empty read would make the comparison below vacuous, and §7.1 is prose in a
        // file this test does not own.
        Assert.True(
            documented.Length > 10,
            $"Read {documented.Length} key cells out of {Fs10} {FormHeading}'s table. The form has "
                + "sixteen rows, so this is reading the wrong section.");

        Assert.Equal(documented.Order(StringComparer.Ordinal), CanonicalOptions.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_declared_keys_are_ordinal_ascending()
    {
        // §7.1 rule 1. Declared in the order it is emitted so the declaration reads as the contract,
        // which is only true while the declaration really is sorted.
        CanonicalOptions.Keys.ShouldBe(
            [.. CanonicalOptions.Keys.Order(StringComparer.Ordinal)],
            "CanonicalOptions.Keys is written in emission order, and §7.1 rule 1 makes that order "
            + "ordinal-ascending.");
    }

    [Fact]
    public void The_form_emits_every_declared_key_and_nothing_else()
    {
        JsonObject form = CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults);

        form.Select(static property => property.Key)
            .Order(StringComparer.Ordinal)
            .ShouldBe(CanonicalOptions.Keys);
    }

    [Fact]
    public void The_serialized_form_writes_the_keys_in_ordinal_order()
    {
        string json = CanonicalOptions.ToJson(new ConvertOptions(), ResourceLimits.Defaults);

        int previous = -1;
        foreach (string key in CanonicalOptions.Keys)
        {
            int at = json.IndexOf($"\"{key}\":", StringComparison.Ordinal);
            at.ShouldBeGreaterThan(previous, $"'{key}' is out of ordinal order in {json}");
            previous = at;
        }
    }

    [Fact]
    public void The_byte_form_carries_no_whitespace_no_newline_and_no_bom()
    {
        // §7.1 rule 6. Whitespace inside a string value is content; there are none in the default
        // form, so any whitespace byte here is insignificant whitespace the rule forbids.
        byte[] bytes = CanonicalOptions.ToUtf8(new ConvertOptions(), ResourceLimits.Defaults);

        bytes.ShouldNotBeEmpty();
        bytes[0].ShouldBe((byte)'{', "a BOM or leading whitespace would change every document ID.");
        bytes[^1].ShouldBe((byte)'}', "a trailing newline would too.");
        bytes.ShouldNotContain((byte)' ');
        bytes.ShouldNotContain((byte)'\n');
        bytes.ShouldNotContain((byte)'\r');
        bytes.ShouldNotContain((byte)'\t');
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_form_is_byte_identical_under_any_current_culture(string culture)
    {
        // §7.1 rule 5, and FS-00 §3 R4 behind it. de-DE would write a thousands separator into a
        // byte count, ar-SA can select Arabic-Indic digits, and tr-TR lower-cases 'I' to a dotless
        // one — each of which would give the same run a different document ID per machine.
        string invariant = CanonicalOptions.ToJson(Distinct, Capped);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            CanonicalOptions.ToJson(Distinct, Capped).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void No_stream_endpoint_diagnostic_destination_or_presentation_setting_has_a_key()
    {
        // §7.1's three exclusion classes, asserted as an absence because that is what they are. The
        // presentation row is the one with teeth: `--quiet` in the form would move the FS-07 §8.2
        // document ID of a deterministic run, so the same conversion would produce two PDFs.
        string[] excluded =
        [
            "input", "inputPath", "output", "outputPath", "o",
            "report", "reportPath", "emitIr", "emitIrPath", "license", "licensePath",
            "quiet", "verbose", "logJson", "noColor",
        ];

        foreach (string key in excluded)
        {
            CanonicalOptions.Keys.ShouldNotContain(
                key,
                $"'{key}' is excluded from the form by FS-10 §7.1.");
        }
    }

    [Fact]
    public void The_form_states_the_exception_that_lets_the_title_row_carry_a_request()
    {
        // RE-762, closing what FS-10 OPEN-8 left. §7.1's preamble says every row enters "with its
        // effective value (defaults included)" and `title` deliberately does not: §2 gives that
        // row the input file name's stem as its default, and class 1 keeps the input out of the
        // form, so what enters is the request. The code has behaved that way since the row
        // landed; what was missing was the sentence — and a rule that only the code states is one
        // the next reader takes off the preamble instead and "corrects", at the cost of putting a
        // path fragment into every FS-07 §8.2 document ID.
        //
        // Both halves are asserted because either alone is satisfiable by the defect: the
        // preamble without the qualification is the contradiction OPEN-8 raised, and the
        // qualification without a `null` here is a document describing something else.
        string form = Fs10Form();

        form.ShouldContain("effective value (precedence flag > env > default, defaults included)", Case.Sensitive);
        form.ShouldContain("carries the **request**", Case.Sensitive);

        // The citation only — deliberately, and not by omission. Whether that row is open or
        // struck is FS-10's state and is pinned once, in the assembly that reads the FS tables:
        // Fs07CrossFrontTests.The_collision_that_rule_exposed_on_FS10_is_resolved_in_the_row_it_changes
        // matches `| ~~OPEN-8~~` and `**RESOLVED**` directly. What this row owes is that §7.1
        // still sends a reader to the row for the reasoning, which the struck row keeps verbatim.
        form.ShouldContain("OPEN-8", Case.Sensitive);

        Text(CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults), CanonicalOptions.TitleKey)
            .ShouldBe("null");
    }

    [Fact]
    public void Every_option_row_reaches_its_own_key_and_no_other()
    {
        // One row moved per iteration, and the assertion is that EXACTLY one key differs from the
        // default form and that it is that row's own key. Moving every row at once and checking only
        // that each key changed would not deliver the "and no other" half of this name: three rows
        // are booleans sharing a default and a moved value, so a `deterministic` <-> `sandbox`
        // cross-wiring in CanonicalOptions.From would leave every key changed, every assertion green
        // — and would key the FS-07 §8.2 document ID of a --deterministic run off the sandbox flag
        // while the FS-09 §2 report was wrong about both. That is the one failure §7.1 exists to
        // prevent, so it is the one this test has to be able to see.
        JsonObject defaults = CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults);
        List<string> covered = [];

        foreach ((string key, ConvertOptions options, ResourceLimits limits) in MovedRows())
        {
            covered.Add(key);

            JsonObject moved = CanonicalOptions.From(options, limits);
            string[] differing =
            [
                .. CanonicalOptions.Keys.Where(candidate => !string.Equals(
                    Text(moved, candidate),
                    Text(defaults, candidate),
                    StringComparison.Ordinal)),
            ];

            differing.ShouldBe(
                [key],
                $"moving only the '{key}' row off its default should move only '{key}'. It moved "
                + $"[{string.Join(", ", differing)}] — an empty list means nothing reads that "
                + "option, and any other key means the row is wired to the wrong one.");
        }

        // `recalculate` is the one row that cannot be moved: RecalcMode has a single declared value
        // at M1 (FS-11 §3.8), so `off` is both the default and the only value there is. Every other
        // key must have had a turn, or a row silently drops out of this test when it is added.
        covered.Order(StringComparer.Ordinal).ShouldBe(
            CanonicalOptions.Keys
                .Except([CanonicalOptions.RecalculateKey], StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
            "MovedRows() must move every key of the form except `recalculate`.");
    }

    [Fact]
    public void The_form_is_FS10_section_7_1s_own_worked_example()
    {
        // §7.1 ends in one line of JSON for one named command. Asserting it verbatim holds the key
        // order, the integer formatting, the written nulls and the three exclusion classes against
        // the FS text in a single comparison — and the FS is read here rather than copied, so the
        // document stays the oracle the way CliGrammarContractTests keeps it for the grammar.
        //
        // Complements Every_option_row_reaches_its_own_key_and_no_other rather than replacing it:
        // this example leaves `useSystemFonts` and `sandbox` both at false, so it cannot see a swap
        // between those two.
        var options = new ConvertOptions
        {
            Format = OutputFormat.PdfA,
            Deterministic = true,
            ReferenceDate = new DateOnly(2026, 8, 19),
            LicenseMode = "evaluation",
        };
        ResourceLimits limits = ResourceLimits.Defaults with { MaxMemoryBytes = 512L * 1024L * 1024L };

        CanonicalOptions.ToJson(options, limits).ShouldBe(Fs10WorkedExample());
    }

    [Fact]
    public void The_default_form_is_the_FS10_section_2_defaults()
    {
        JsonObject form = CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults);

        Text(form, CanonicalOptions.FormatKey).ShouldBe("\"pdf\"");
        Text(form, CanonicalOptions.PagesKey).ShouldBe("\"all\"");
        Text(form, CanonicalOptions.DpiKey).ShouldBe("150");
        Text(form, CanonicalOptions.CultureKey).ShouldBe("\"en-US\"");
        Text(form, CanonicalOptions.PngPatternKey).ShouldBe("\"{stem}-{page}.png\"");
        Text(form, CanonicalOptions.RecalculateKey).ShouldBe("\"off\"");
        Text(form, CanonicalOptions.UseSystemFontsKey).ShouldBe("false");
        Text(form, CanonicalOptions.DeterministicKey).ShouldBe("false");
        Text(form, CanonicalOptions.SandboxKey).ShouldBe("false");
        Text(form, CanonicalOptions.FontsDirsKey).ShouldBe("[]");

        // §7.1 rule 4: not in force is a written null, never an omitted key.
        Text(form, CanonicalOptions.SheetsKey).ShouldBe("null");
        Text(form, CanonicalOptions.ReferenceDateKey).ShouldBe("null");
        Text(form, CanonicalOptions.LicenseModeKey).ShouldBe("null");

        // `title` is null for a reason worth spelling out beside the other three: FS-10 §2 gives
        // the row a default, and it is the input file name's stem — a value §7.1 class 1 keeps out
        // of this form. A stem here would be the excluded input path arriving by another door, and
        // it would move the FS-07 §8.2 document ID of a run that only renamed its input.
        Text(form, CanonicalOptions.TitleKey).ShouldBe("null");
        Text(form, CanonicalOptions.RegionalProfileKey).ShouldBe("null");

        Text(form, CanonicalOptions.TimeoutSecondsKey).ShouldBe("300");
    }

    [Fact]
    public void The_memory_cap_is_bytes_and_null_when_no_cap_is_in_force()
    {
        // The reason §7.1 counts bytes rather than the flag's megabytes: the exit-4 ladder row sets
        // RENDLIO_MAX_MEMORY to a single byte, and a megabyte-valued key would echo that as 0 —
        // indistinguishable from the uncapped run whose report says `null`.
        Text(CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults), CanonicalOptions.MaxMemoryBytesKey)
            .ShouldBe("null");

        ResourceLimits oneByte = ResourceLimits.Defaults with { MaxMemoryBytes = 1 };
        Text(CanonicalOptions.From(new ConvertOptions(), oneByte), CanonicalOptions.MaxMemoryBytesKey)
            .ShouldBe("1");

        Text(CanonicalOptions.From(new ConvertOptions(), Capped), CanonicalOptions.MaxMemoryBytesKey)
            .ShouldBe("536870912");
    }

    [Fact]
    public void The_reference_date_is_an_iso_date_and_not_a_timestamp()
    {
        Text(CanonicalOptions.From(Distinct, Capped), CanonicalOptions.ReferenceDateKey)
            .ShouldBe("\"2026-08-19\"");
    }

    [Fact]
    public void Escaping_is_the_escaping_the_report_form_applies()
    {
        // §7.1 rule 2, pinned rather than restated: the report's `options` block and the hashed byte
        // string have to escape identically or "the same object" is false for any value carrying one
        // of these characters — and a sheet name is exactly such a value. Pinned by test because a
        // framework change to the default encoder's escape set would otherwise move every
        // deterministic document ID with nothing failing.
        const string Awkward = "a<b>c&d'e+fé—g";
        var options = new ConvertOptions { Culture = Awkward };

        string canonical = CanonicalOptions.ToJson(options, ResourceLimits.Defaults);
        string report = CompatibilityReportSerializer.ToJson(
            OutputFixtures.Builder().Build(
                OutputFixtures.Envelope() with
                {
                    Options = CanonicalOptions.From(options, ResourceLimits.Defaults),
                }));

        string escaped = canonical[
            (canonical.IndexOf("\"culture\":\"", StringComparison.Ordinal) + "\"culture\":\"".Length)..];
        escaped = escaped[..escaped.IndexOf('"', StringComparison.Ordinal)];

        escaped.ShouldNotBe(Awkward, "the encoder must be escaping something in that string.");
        report.ShouldContain(
            escaped,
            Case.Sensitive,
            "the report form escaped the same value differently, so the two serializations of one "
            + "canonical object are not the same bytes modulo whitespace.");
    }

    [Fact]
    public void Two_calls_with_the_same_options_produce_the_same_bytes()
    {
        CanonicalOptions.ToUtf8(Distinct, Capped)
            .ShouldBe(CanonicalOptions.ToUtf8(Distinct, Capped));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => CanonicalOptions.From(null!, ResourceLimits.Defaults));
        Should.Throw<ArgumentNullException>(() => CanonicalOptions.From(new ConvertOptions(), null!));
        Should.Throw<ArgumentNullException>(() => CanonicalOptions.ToJson((JsonObject)null!));
        Should.Throw<ArgumentNullException>(() => CanonicalOptions.ToUtf8((JsonObject)null!));
    }

    [Fact]
    public void An_undeclared_format_has_no_token_to_echo()
    {
        // FS-00 §10: a value the FS does not define is refused rather than echoed as something
        // plausible. A cast is the only way to construct one, which is the point.
        Should.Throw<ArgumentOutOfRangeException>(() => CanonicalOptions.From(
            new ConvertOptions { Format = (OutputFormat)97 },
            ResourceLimits.Defaults));
    }

    /// <summary>
    /// A limits registry with both FS-12 §5 rows the form echoes moved off their defaults — the
    /// companion to <see cref="Distinct"/>, so a form built from the two has no key at its default.
    /// </summary>
    private static ResourceLimits Capped { get; } = ResourceLimits.Defaults with
    {
        Timeout = TimeSpan.FromSeconds(60),
        MaxMemoryBytes = 512L * 1024L * 1024L,
    };

    /// <summary>
    /// One machine, for the <c>regionalProfile</c> row — FS-02 §16.4's input, carried as a value.
    /// </summary>
    private static RegionalProfile SwissMachine { get; } = new(
        Name: "de-CH",
        Culture: "de-CH",
        Lcid: 2055,
        ShortDate: "dd.MM.yyyy",
        LongDate: "dddd, d. MMMM yyyy",
        ShortTime: "HH:mm",
        LongTime: "HH:mm:ss",
        DateSeparator: ".",
        TimeSeparator: ":",
        ListSeparator: ";",
        DecimalSeparator: ".",
        GroupSeparator: "\u2019",
        CurrencySymbol: "CHF",
        CurrencyPositivePattern: 2,
        CurrencyNegativePattern: 2,
        Am: "AM",
        Pm: "PM",
        FirstDayOfWeek: 1);

    /// <summary>
    /// Every movable row of the form, as the single change that moves it: the key the row must
    /// reach, and a run that is the defaults with that one row moved and nothing else.
    /// </summary>
    /// <remarks>
    /// The values are <see cref="Distinct"/>'s and <see cref="Capped"/>'s, one at a time. A row
    /// added to §7.1 is a row added here, or
    /// <see cref="Every_option_row_reaches_its_own_key_and_no_other"/>'s coverage check reddens.
    /// </remarks>
    private static IEnumerable<(string Key, ConvertOptions Options, ResourceLimits Limits)> MovedRows()
    {
        ResourceLimits defaults = ResourceLimits.Defaults;

        yield return (CanonicalOptions.ActiveSheetKey, new ConvertOptions { ActiveSheet = true }, defaults);
        yield return (CanonicalOptions.CultureKey, new ConvertOptions { Culture = "de-DE" }, defaults);
        yield return (CanonicalOptions.DeterministicKey, new ConvertOptions { Deterministic = true }, defaults);
        yield return (CanonicalOptions.DpiKey, new ConvertOptions { Dpi = 200 }, defaults);
        yield return (
            CanonicalOptions.FontsDirsKey,
            new ConvertOptions { FontsDirs = ["/fonts/one", "/fonts/two"] },
            defaults);
        yield return (CanonicalOptions.FormatKey, new ConvertOptions { Format = OutputFormat.PdfA }, defaults);
        yield return (
            CanonicalOptions.LicenseModeKey,
            new ConvertOptions { LicenseMode = "licensed:professional" },
            defaults);
        yield return (CanonicalOptions.PagesKey, new ConvertOptions { Pages = "2-3,7" }, defaults);
        yield return (CanonicalOptions.PngPatternKey, new ConvertOptions { PngPattern = "p{page}.png" }, defaults);
        yield return (
            CanonicalOptions.ReferenceDateKey,
            new ConvertOptions { ReferenceDate = new DateOnly(2026, 8, 19) },
            defaults);
        yield return (
            CanonicalOptions.RangesKey,
            new ConvertOptions { Ranges = ["Summary!A1:H40", "Data!A1:D200"] },
            defaults);
        yield return (
            CanonicalOptions.RegionalProfileKey,
            new ConvertOptions { RegionalProfile = SwissMachine },
            defaults);
        yield return (CanonicalOptions.SandboxKey, new ConvertOptions { Sandbox = true }, defaults);
        yield return (CanonicalOptions.SheetsKey, new ConvertOptions { Sheets = ["Summary", "Data"] }, defaults);
        yield return (CanonicalOptions.SplitSheetsKey, new ConvertOptions { SplitSheets = true }, defaults);
        yield return (CanonicalOptions.TitleKey, new ConvertOptions { Title = "Quarterly review" }, defaults);
        yield return (CanonicalOptions.UseSystemFontsKey, new ConvertOptions { UseSystemFonts = true }, defaults);

        // The two FS-12 §5 rows: moved on the registry the governor enforces, not on the options.
        yield return (
            CanonicalOptions.MaxMemoryBytesKey,
            new ConvertOptions(),
            defaults with { MaxMemoryBytes = Capped.MaxMemoryBytes });
        yield return (
            CanonicalOptions.TimeoutSecondsKey,
            new ConvertOptions(),
            defaults with { Timeout = Capped.Timeout });
    }

    /// <summary>
    /// The one-line JSON object FS-10 §7.1 ends on: the first fenced <c>json</c> block after the
    /// <c>### 7.1</c> heading.
    /// </summary>
    private static string Fs10WorkedExample()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoPaths.Root, "docs", "FS", Fs10),
            Encoding.UTF8);

        int start = Array.FindIndex(lines, line => line.StartsWith(FormHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{FormHeading}' heading in {Fs10}.");

        for (int index = start + 1; index < lines.Length; index++)
        {
            if (lines[index].StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            if (!lines[index].StartsWith("```json", StringComparison.Ordinal))
            {
                continue;
            }

            // §7.1 rule 6 makes the example one line with no insignificant whitespace, so a fence
            // holding anything else is not the worked example this test means to read.
            Assert.True(
                index + 2 < lines.Length && lines[index + 2].StartsWith("```", StringComparison.Ordinal),
                $"{Fs10} {FormHeading}'s json fence is not one line — rule 6 says the form has no "
                    + "newlines, so either the example or this reader is wrong.");

            return lines[index + 1];
        }

        Assert.Fail($"No fenced json block under '{FormHeading}' in {Fs10}.");
        return string.Empty;
    }

    /// <summary>
    /// The body of FS-10 <c>### 7.1</c>, from its heading to the next section of any depth — the
    /// prose the table sits in, which is where the form's own rules are stated.
    /// </summary>
    private static string Fs10Form()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoPaths.Root, "docs", "FS", Fs10),
            Encoding.UTF8);

        int start = Array.FindIndex(lines, line => line.StartsWith(FormHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{FormHeading}' heading in {Fs10}.");

        int end = Array.FindIndex(
            lines,
            start + 1,
            line => line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal));

        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>One property of a form, as the JSON text of its value.</summary>
    private static string Text(JsonObject form, string key) =>
        form[key] is JsonNode value ? value.ToJsonString() : "null";

    /// <summary>The <c>key</c> column of every row of FS-10 §7.1's table.</summary>
    private static IEnumerable<string> Fs10FormKeys()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoPaths.Root, "docs", "FS", Fs10),
            Encoding.UTF8);

        int start = Array.FindIndex(lines, line => line.StartsWith(FormHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{FormHeading}' heading in {Fs10}.");

        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            if (line.StartsWith("## ", StringComparison.Ordinal)
                || line.StartsWith("### ", StringComparison.Ordinal))
            {
                break;
            }

            if (!line.StartsWith('|'))
            {
                continue;
            }

            // A row is `| <surface> | <key> | <value> |`; the leading pipe makes the key cell the
            // third field. The value column is the only one carrying escaped pipes, so splitting is
            // safe for the cells this reads.
            string[] cells = line.Split('|');
            if (cells.Length < 4)
            {
                continue;
            }

            Match key = Backticked.Match(cells[2]);
            if (key.Success)
            {
                yield return key.Groups[1].Value;
            }
        }
    }
}
