using System.Globalization;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>The lock's reader and its canonical writer, held against each other.</summary>
public sealed class FontLockTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string OtherSha = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static FontLock Sample() => new(
        1,
        FontProfile.OflOnly,
        FontProfileState.Locked,
        ["Carlito"],
        [new FontLockEntry("Carlito", "Carlito-Regular.ttf", Sha, 628032, [])]);

    [Fact]
    public void A_written_lock_reads_back_identically()
    {
        FontLock original = Sample() with
        {
            Fonts =
            [
                new FontLockEntry("Carlito", "Carlito-Regular.ttf", Sha, 628032, []),
                new FontLockEntry("Noto Sans CJK JP", "NotoSansCJK-Regular.ttc", OtherSha, 19484784,
                    ["Noto Sans CJK JP", "Noto Sans CJK KR"]),
            ],
        };

        FontLockReader.Result read = FontLockReader.Read(
            FontLockWriter.Render(original),
            "test",
            FontProfile.OflOnly);

        read.Findings.ShouldBeEmpty();
        read.Lock.ShouldNotBeNull();

        // Compared by re-rendering rather than with record equality: a positional record's
        // generated Equals compares its IReadOnlyList members by REFERENCE, so two locks holding
        // equal rows are unequal and the assertion would pass or fail for a reason that has
        // nothing to do with the round trip. The canonical form is the contract anyway.
        FontLockWriter.Render(read.Lock!).ShouldBe(FontLockWriter.Render(original));
        read.Lock!.Fonts.Select(static font => font.File)
            .ShouldBe(["Carlito-Regular.ttf", "NotoSansCJK-Regular.ttc"]);
        read.Lock.Fonts[1].CollectionFamilies.ShouldBe(["Noto Sans CJK JP", "Noto Sans CJK KR"]);
    }

    [Fact]
    public void The_canonical_form_is_lf_terminated_and_two_space_indented()
    {
        string text = FontLockWriter.Render(Sample());

        text.ShouldNotContain("\r");
        text.EndsWith("}\n", StringComparison.Ordinal).ShouldBeTrue(text[^5..]);
        text.ShouldContain("\n  \"profile\": \"ofl-only\",\n");
        text.ShouldContain("\n    {\n      \"family\": \"Carlito\",\n");
    }

    /// <summary>
    /// Rows and required families come out ordinal, whatever order they went in — otherwise
    /// re-recording an unchanged machine produces a diff and a real move hides inside it.
    /// </summary>
    [Fact]
    public void Rows_are_written_in_ordinal_file_order_whatever_order_they_arrive_in()
    {
        var unsorted = new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Zulu", "Alpha"],
            [
                new FontLockEntry("B", "b.ttf", Sha, 1, []),
                new FontLockEntry("A", "a.ttf", OtherSha, 2, []),
            ]);

        string text = FontLockWriter.Render(unsorted);

        text.IndexOf("a.ttf", StringComparison.Ordinal)
            .ShouldBeLessThan(text.IndexOf("b.ttf", StringComparison.Ordinal));
        text.ShouldContain("\"requiredFamilies\": [\"Alpha\", \"Zulu\"]");
    }

    [Fact]
    public void An_empty_lock_writes_an_empty_array_and_reads_back()
    {
        var empty = new FontLock(1, FontProfile.MsFonts, FontProfileState.Unregistered, ["Arial"], []);

        string text = FontLockWriter.Render(empty);

        text.ShouldContain("\"fonts\": []\n");
        FontLock? read = FontLockReader.Read(text, "test", FontProfile.MsFonts).Lock;
        read.ShouldNotBeNull();
        FontLockWriter.Render(read!).ShouldBe(text);
        read!.State.ShouldBe(FontProfileState.Unregistered);
        read.Fonts.ShouldBeEmpty();
    }

    /// <summary>
    /// A family name arrives from an OpenType <c>name</c> table and may hold anything. The writer
    /// escapes what JSON requires and nothing else, so the committed bytes do not depend on which
    /// serializer produced them.
    /// </summary>
    [Fact]
    public void A_family_name_needing_escapes_round_trips()
    {
        const string Awkward = "Quote\" Back\\slash\tTab & <angle> ünïcode";
        FontLock awkward = Sample() with
        {
            RequiredFamilies = [Awkward],
            Fonts = [new FontLockEntry(Awkward, "x.ttf", Sha, 1, [])],
        };

        FontLockReader.Result read = FontLockReader.Read(
            FontLockWriter.Render(awkward),
            "test",
            FontProfile.OflOnly);

        read.Findings.ShouldBeEmpty();
        read.Lock!.Fonts[0].Family.ShouldBe(Awkward);
    }

    [Theory]
    [InlineData("{ \"schemaVersion\": 2, \"profile\": \"ofl-only\", \"state\": \"locked\", \"requiredFamilies\": [], \"fonts\": [] }", "FNT002")]
    [InlineData("{ \"schemaVersion\": 1, \"profile\": \"ofl-only\", \"state\": \"maybe\", \"requiredFamilies\": [], \"fonts\": [] }", "FNT002")]
    [InlineData("{ \"schemaVersion\": 1, \"profile\": \"ofl-only\", \"state\": \"locked\", \"requiredFamilies\": [], \"fonts\": [], \"extra\": 1 }", "FNT002")]
    [InlineData("{ \"schemaVersion\": 1, \"profile\": \"suite\", \"state\": \"locked\", \"requiredFamilies\": [], \"fonts\": [] }", "FNT008")]
    [InlineData("not json at all", "FNT001")]
    [InlineData("[]", "FNT001")]
    public void A_malformed_lock_is_refused_with_its_code(string json, string code)
    {
        FontLockReader.Result read = FontLockReader.Read(json, "test", FontProfile.OflOnly);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Code == code, string.Join("; ", read.Findings.Select(f => f.Text)));
    }

    [Fact]
    public void A_lock_read_from_the_wrong_profile_directory_is_refused()
    {
        FontLockReader.Result read = FontLockReader.Read(
            FontLockWriter.Render(Sample()),
            "test",
            FontProfile.MsFonts);

        read.Findings.ShouldContain(finding => finding.Text.Contains("but sits in the directory of", StringComparison.Ordinal));
    }

    /// <summary>
    /// A row's <c>file</c> names a file INSIDE the profile directory. A row carrying a path would
    /// make the verifier hash something outside the closed set and call the profile verified — the
    /// one shape in this file where a bad value produces a green run rather than a red one.
    /// </summary>
    [Theory]
    [InlineData("../outside.ttf")]
    [InlineData("nested/inside.ttf")]
    [InlineData("nested\\inside.ttf")]
    [InlineData("..")]
    public void A_row_naming_a_path_rather_than_a_file_is_refused(string file)
    {
        string json = Row(file, Sha, "1");

        FontLockReader.Result read = FontLockReader.Read(json, "test", FontProfile.OflOnly);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Text.Contains("is not a plain file name", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]
    public void A_row_without_a_lower_case_hex_sha256_is_refused(string sha)
    {
        FontLockReader.Result read = FontLockReader.Read(Row("a.ttf", sha, "1"), "test", FontProfile.OflOnly);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Text.Contains("sha256", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("\"1\"")]
    [InlineData("1.5")]
    public void A_row_without_a_non_negative_integer_size_is_refused(string size)
    {
        FontLockReader.Result read = FontLockReader.Read(Row("a.ttf", Sha, size), "test", FontProfile.OflOnly);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Text.Contains("sizeBytes", StringComparison.Ordinal));
    }

    [Fact]
    public void A_file_locked_twice_is_refused()
    {
        string json = "{ \"schemaVersion\": 1, \"profile\": \"ofl-only\", \"state\": \"locked\","
            + " \"requiredFamilies\": [], \"fonts\": ["
            + " { \"family\": \"A\", \"file\": \"a.ttf\", \"sha256\": \"" + Sha + "\", \"sizeBytes\": 1 },"
            + " { \"family\": \"A\", \"file\": \"a.ttf\", \"sha256\": \"" + OtherSha + "\", \"sizeBytes\": 2 } ] }";

        FontLockReader.Result read = FontLockReader.Read(json, "test", FontProfile.OflOnly);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Text.Contains("is locked twice", StringComparison.Ordinal));
    }

    [Fact]
    public void Provides_matches_the_way_the_engine_matches_a_family()
    {
        FontLock lock1 = Sample() with
        {
            Fonts = [new FontLockEntry("Noto Sans CJK JP", "c.ttc", Sha, 1, ["Noto Sans CJK JP", "Noto Sans CJK KR"])],
        };

        lock1.Provides("Noto Sans CJK JP").ShouldBeTrue();
        lock1.Provides("  noto sans cjk kr  ").ShouldBeTrue("FS-06 §1 trims and folds case");
        lock1.Provides("Noto Sans").ShouldBeFalse("family matching is exact, not prefix");
        lock1.Provides("Arial").ShouldBeFalse();
    }

    [Fact]
    public void Missing_required_families_is_the_gap_the_honest_flagging_work_asks_for()
    {
        FontLock lock1 = Sample() with { RequiredFamilies = ["Carlito", "Aptos", "Segoe UI"] };

        lock1.MissingRequiredFamilies().ShouldBe(["Aptos", "Segoe UI"]);
    }

    /// <summary>
    /// The canonical form must be a property of the lock and not of the machine. A German culture
    /// groups thousands with a dot, and a Turkish one lower-cases <c>I</c> to a dotless
    /// <c>ı</c> — either would write a lock that nothing else can read.
    /// </summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_canonical_form_does_not_move_with_the_current_culture(string culture)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            FontLock big = Sample() with
            {
                RequiredFamilies = ["Istanbul", "ISTANBUL"],
                Fonts = [new FontLockEntry("Carlito", "Carlito-Regular.ttf", Sha, 1_234_567, [])],
            };

            FontLockWriter.Render(big).ShouldContain("\"sizeBytes\": 1234567");
            FontLockWriter.Render(big).ShouldContain("[\"ISTANBUL\", \"Istanbul\"]");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static string Row(string file, string sha, string size) =>
        "{ \"schemaVersion\": 1, \"profile\": \"ofl-only\", \"state\": \"locked\", \"requiredFamilies\": [],"
        + " \"fonts\": [ { \"family\": \"A\", \"file\": \"" + file.Replace("\\", "\\\\", StringComparison.Ordinal)
        + "\", \"sha256\": \"" + sha + "\", \"sizeBytes\": " + size + " } ] }";
}
