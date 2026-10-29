using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The canonical form of the two machine-state hashes an <c>oracle.json</c> carries — FS-13 §2.5's
/// font list and §2.1's resolved palette.
/// </summary>
/// <remarks>
/// FS-13 asks for both hashes and states neither form, and an unstated canonical form is not a
/// cross-check at all: the rig writes one digest, <c>docs/ops/oracle-rig.md</c> §1 records another
/// taken some other way, and they disagree forever for a reason nobody can see. These tests are what
/// make the form a contract rather than an implementation detail — the font-profiles work (§2.5) has
/// to hash a font list the same way, and this is the definition it adopts.
/// </remarks>
public sealed class OracleHashesTests
{
    [Fact]
    public void A_font_list_hashes_its_set_and_not_its_enumeration_order()
    {
        // Windows enumerates installed fonts in an order that is not specified and that a font
        // install perturbs. A hash that moved with the order would report a re-baseline event on
        // every run.
        string ordered = OracleHashes.FontList(["Aptos", "Calibri", "Cambria"]);
        string shuffled = OracleHashes.FontList(["Cambria", "Aptos", "Calibri"]);

        shuffled.ShouldBe(ordered);
    }

    [Fact]
    public void A_font_list_is_the_named_families_sorted_ordinally_one_per_line()
    {
        // The form, stated as bytes: trimmed, de-duplicated, ordinal-sorted, LF-separated, UTF-8,
        // trailing newline. Computed here independently of the implementation so the assertion is
        // about the DEFINITION rather than about the code agreeing with itself.
        string expected = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes("Aptos\nCalibri\nCambria\n")));

        OracleHashes.FontList(["Cambria", "Calibri", "Aptos"]).ShouldBe(expected);
    }

    [Fact]
    public void A_font_list_trims_and_de_duplicates_before_hashing()
    {
        OracleHashes.FontList(["  Aptos  ", "Aptos", "", "   ", "Calibri"])
            .ShouldBe(OracleHashes.FontList(["Aptos", "Calibri"]));
    }

    [Fact]
    public void Sorting_is_ordinal_so_the_two_operating_systems_agree()
    {
        // Culture-aware ordering differs between this box's ICU and the runner's
        // (docs/DEVELOPMENT.md §6 checklist row 3). "Segoe UI" vs "SegoeUI" is the classic pair:
        // a culture-aware sort ignores the space, ordinal does not.
        string expected = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes("Segoe UI\nSegoeUI\n")));

        OracleHashes.FontList(["SegoeUI", "Segoe UI"]).ShouldBe(expected);
    }

    [Fact]
    public void A_font_list_with_nothing_in_it_is_refused_rather_than_hashed()
    {
        // The SHA-256 of the empty string is a perfectly good-looking hash. A rig that failed to
        // enumerate its fonts would record it, and cross-check clean against the next machine that
        // also failed.
        Should.Throw<ArgumentException>(() => OracleHashes.FontList([]));
        Should.Throw<ArgumentException>(() => OracleHashes.FontList(["", "   "]));
        Should.Throw<ArgumentNullException>(() => OracleHashes.FontList(null!));
    }

    [Fact]
    public void The_palette_pins_are_FS_01_section_6_7_2s_fourteen_names_in_ordinal_order()
    {
        OracleHashes.PalettePins.Length.ShouldBe(14);
        OracleHashes.PalettePins.ShouldBe(
            [.. OracleHashes.PalettePins.Order(StringComparer.Ordinal)],
            ignoreOrder: false,
            customMessage: "ordinal order rather than the FS table's three-column reading order, "
                + "which would make the canonical text depend on a markdown layout");
        OracleHashes.PalettePins.Distinct(StringComparer.Ordinal).Count().ShouldBe(14);
    }

    [Fact]
    public void The_palette_hash_is_name_equals_value_lines_in_that_order()
    {
        string expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            "3dDkShadow=696969\nappWorkspace=ABABAB\nbtnFace=F0F0F0\nbtnShadow=A0A0A0\n"
                + "captionText=000000\ngrayText=6D6D6D\nhighlight=0078D4\nhotLight=0066CC\n"
                + "infoBk=FFFFE1\ninfoText=000000\nmenuHighlight=0078D4\nmenuText=000000\n"
                + "window=FFFFFF\nwindowText=000000\n")));

        OracleHashes.ResolvedPalette(LightTheme()).ShouldBe(expected);
    }

    [Fact]
    public void A_light_theme_rig_hashes_to_the_same_digest_whatever_case_it_reports()
    {
        // A reader that reports f0f0f0 and one that reports F0F0F0 are reading the same machine.
        var lower = LightTheme()
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToLowerInvariant(), StringComparer.Ordinal);

        OracleHashes.ResolvedPalette(lower).ShouldBe(OracleHashes.ResolvedPalette(LightTheme()));
    }

    [Fact]
    public void A_theme_that_moved_one_value_hashes_differently()
    {
        // The whole point (FS-13 §2.1): "a theme drift is a cross-check failure rather than a
        // re-baseline nobody noticed".
        Dictionary<string, string> dark = LightTheme();
        dark["window"] = "202020";

        OracleHashes.ResolvedPalette(dark).ShouldNotBe(OracleHashes.ResolvedPalette(LightTheme()));
    }

    [Fact]
    public void A_partial_palette_is_refused_rather_than_hashed_smaller()
    {
        // All fourteen or none. A hash over "whichever names this reader managed to resolve" moves
        // when the reader changes rather than when the machine does — and the names left out would
        // be exactly the ones drifting unobserved.
        Dictionary<string, string> partial = LightTheme();
        partial.Remove("hotLight");

        ArgumentException thrown = Should.Throw<ArgumentException>(
            () => OracleHashes.ResolvedPalette(partial));
        thrown.Message.ShouldContain("hotLight");
    }

    [Fact]
    public void A_palette_carrying_a_name_the_FS_does_not_pin_is_refused()
    {
        Dictionary<string, string> extra = LightTheme();
        extra["desktop"] = "000000";

        Should.Throw<ArgumentException>(() => OracleHashes.ResolvedPalette(extra))
            .Message.ShouldContain("desktop");
    }

    [Theory]
    [InlineData("FFF")]
    [InlineData("#FFFFFF")]
    [InlineData("255 255 255")]
    [InlineData("")]
    public void A_palette_value_that_is_not_six_hex_digits_is_refused(string value)
    {
        Dictionary<string, string> broken = LightTheme();
        broken["window"] = value;

        Should.Throw<ArgumentException>(() => OracleHashes.ResolvedPalette(broken));
    }

    [Fact]
    public void A_null_palette_throws()
    {
        Should.Throw<ArgumentNullException>(() => OracleHashes.ResolvedPalette(null!));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [InlineData("0123456789abcdef", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_hash_field_is_sixty_four_lower_case_hex_characters(string? candidate, bool expected)
    {
        OracleHashes.IsHash(candidate).ShouldBe(expected);
        OracleHashes.HashLength.ShouldBe(64);
    }

    /// <summary>FS-01 §6.7.2's 14 pinned constants — the Windows 11 light-theme palette.</summary>
    private static Dictionary<string, string> LightTheme() => new(StringComparer.Ordinal)
    {
        ["window"] = "FFFFFF",
        ["windowText"] = "000000",
        ["btnFace"] = "F0F0F0",
        ["btnShadow"] = "A0A0A0",
        ["highlight"] = "0078D4",
        ["grayText"] = "6D6D6D",
        ["infoBk"] = "FFFFE1",
        ["infoText"] = "000000",
        ["menuText"] = "000000",
        ["3dDkShadow"] = "696969",
        ["hotLight"] = "0066CC",
        ["captionText"] = "000000",
        ["menuHighlight"] = "0078D4",
        ["appWorkspace"] = "ABABAB",
    };
}
