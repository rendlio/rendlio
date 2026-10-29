using System.Security.Cryptography;
using System.Text;
using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The canonical form of the two machine-state hashes an <c>oracle.json</c> carries — FS-13 §2.5's
/// font list and §2.1's resolved palette.
/// </summary>
/// <remarks>
/// <para>FS-13 asks for both hashes and states neither form, and an unstated canonical form is not a
/// cross-check at all: the rig writes one digest, <c>docs/ops/oracle-rig.md</c> §1 records another
/// taken some other way, and they disagree forever for a reason nobody can see.</para>
/// <para>The two are held differently on purpose. The font list is <c>tools/font-profiles</c>' form
/// and these tests assert the DELEGATION — that this project computes what that one does — because
/// the form itself is that project's suite's to pin. The palette hash has no other implementation,
/// so its canonical bytes are stated here and computed independently of the code under test.</para>
/// </remarks>
public sealed class OracleHashesTests
{
    [Fact]
    public void The_font_list_hash_is_tools_font_profiles_form_and_not_a_second_one()
    {
        // The whole point of the delegation. tools/font-profiles owns FS-13 §2.5 and its own
        // FontListHash says why: "One helper, so the rig runner and the profile machinery cannot
        // compute it two ways." Computed here through the helper's own entry point rather than
        // through OracleHashes, so this asserts that the two AGREE rather than that one calls the
        // other — a delegation asserted by inspection is not asserted.
        using var fonts = new TempDirectory();
        WriteFont(fonts.Path, "a.ttf", "not a real font, and OpenTypeNames says so");
        WriteFont(fonts.Path, "b.otf", "nor is this one");

        OracleHashes.FontList(fonts.Path)
            .ShouldBe(FontListHash.OfDirectory(FontDirectory.List(fonts.Path)));
    }

    [Fact]
    public void The_font_list_hash_is_over_files_so_a_second_face_of_one_family_moves_it()
    {
        // The reading the earlier revision got wrong. It hashed FAMILY names, which agreed with
        // tools/font-profiles on no machine holding more than one file per family — that is every
        // machine — while both were documented as "the FS-13 §2.5 font-list hash". Installing one
        // more face IS a change to the machine's font set, and the digest has to move.
        using var one = new TempDirectory();
        using var two = new TempDirectory();
        WriteFont(one.Path, "Calibri.ttf", "regular");
        WriteFont(two.Path, "Calibri.ttf", "regular");
        WriteFont(two.Path, "Calibrib.ttf", "bold");

        OracleHashes.FontList(two.Path).ShouldNotBe(OracleHashes.FontList(one.Path));
    }

    [Fact]
    public void The_font_list_hash_is_a_function_of_the_bytes_not_of_the_listing_order()
    {
        // Two directories with the same files hash alike whatever order the filesystem lists them
        // in; one file's bytes changing moves the digest, because the per-file sha256 is in the
        // canonical line.
        using var left = new TempDirectory();
        using var right = new TempDirectory();
        WriteFont(left.Path, "b.ttf", "beta");
        WriteFont(left.Path, "a.ttf", "alpha");
        WriteFont(right.Path, "a.ttf", "alpha");
        WriteFont(right.Path, "b.ttf", "beta");

        OracleHashes.FontList(right.Path).ShouldBe(OracleHashes.FontList(left.Path));

        using var changed = new TempDirectory();
        WriteFont(changed.Path, "a.ttf", "alpha");
        WriteFont(changed.Path, "b.ttf", "BETA");

        OracleHashes.FontList(changed.Path).ShouldNotBe(OracleHashes.FontList(left.Path));
    }

    [Fact]
    public void A_directory_that_is_not_there_hashes_as_an_empty_set()
    {
        // FontDirectory.List returns empty for a missing directory and FontListHash hashes the
        // empty string, which is tools/font-profiles' decision rather than this project's. Pinned
        // here because the rig's failure mode — a font directory that cannot be read — must not
        // silently produce a plausible digest, and this records that today it does: it is
        // WindowsMachineState's caller, not this helper, that has to notice.
        string missing = Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N"));

        OracleHashes.FontList(missing).ShouldBe(FontListHash.OfDirectory([]));
    }

    [Fact]
    public void A_null_directory_throws()
    {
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

    /// <summary>
    /// Writes a file with a font extension. The bytes are not a font and do not need to be: FS-13
    /// §2.5's hash is over <c>family TAB file TAB sha256</c>, and <c>tools/font-profiles</c>
    /// contributes the empty family for a file whose names it cannot read — "a font the machine has
    /// is part of the machine's font list whether or not this reader can name it". Real font bytes
    /// would test <c>OpenTypeNames</c>, which is that project's suite's job.
    /// </summary>
    /// <param name="directory">Where to write it.</param>
    /// <param name="name">The leaf name, which must carry a font extension to be listed.</param>
    /// <param name="content">The bytes, as text.</param>
    private static void WriteFont(string directory, string name, string content) =>
        File.WriteAllBytes(Path.Combine(directory, name), Encoding.UTF8.GetBytes(content));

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
