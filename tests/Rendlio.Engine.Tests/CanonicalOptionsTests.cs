using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
    /// Options with every row moved off its default, so a key wired to the wrong property shows up
    /// as two keys that move together rather than as a value that happens to be right.
    /// </summary>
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
                + "fifteen rows, so this is reading the wrong section.");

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
    public void Every_option_row_reaches_its_own_key_and_no_other()
    {
        JsonObject defaults = CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults);
        JsonObject moved = CanonicalOptions.From(Distinct, Capped);

        // `recalculate` is the one row Distinct cannot move: RecalcMode has a single declared value
        // at M1 (FS-11 §3.8), so `off` is both the default and the only value there is.
        string[] unmovable = [CanonicalOptions.RecalculateKey];

        foreach (string key in CanonicalOptions.Keys.Except(unmovable, StringComparer.Ordinal))
        {
            Text(moved, key).ShouldNotBe(
                Text(defaults, key),
                $"'{key}' did not change when its option did, so nothing is reading that option.");
        }

        Text(moved, CanonicalOptions.RecalculateKey)
            .ShouldBe(Text(defaults, CanonicalOptions.RecalculateKey));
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
    /// A limits registry with both FS-12 §5 rows the form echoes moved off their defaults, so
    /// <see cref="Every_option_row_reaches_its_own_key_and_no_other"/> can see each of them move.
    /// </summary>
    private static ResourceLimits Capped { get; } = ResourceLimits.Defaults with
    {
        Timeout = TimeSpan.FromSeconds(60),
        MaxMemoryBytes = 512L * 1024L * 1024L,
    };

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
