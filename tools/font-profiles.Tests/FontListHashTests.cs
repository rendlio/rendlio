using System.Globalization;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The FS-13 §2.5 font-list hash — the value the rig records in every <c>oracle.json</c> as
/// <c>fontListHash</c> (§2.2 item 3).
/// </summary>
public sealed class FontListHashTests
{
    private const string ShaA = "1111111111111111111111111111111111111111111111111111111111111111";

    private const string ShaB = "2222222222222222222222222222222222222222222222222222222222222222";

    [Fact]
    public void The_canonical_form_is_tab_separated_lf_terminated_and_ordinal()
    {
        string canonical = FontListHash.Canonical(
        [
            new FontListEntry("Zulu", "z.ttf", ShaB),
            new FontListEntry("Alpha", "a.ttf", ShaA),
        ]);

        canonical.ShouldBe($"Alpha\ta.ttf\t{ShaA}\nZulu\tz.ttf\t{ShaB}\n");
    }

    [Fact]
    public void The_hash_does_not_depend_on_the_order_the_fonts_arrive_in()
    {
        FontListEntry a = new("Alpha", "a.ttf", ShaA);
        FontListEntry b = new("Zulu", "z.ttf", ShaB);

        FontListHash.Compute([a, b]).ShouldBe(FontListHash.Compute([b, a]));
    }

    [Theory]
    [InlineData("Other", "a.ttf", ShaA)]
    [InlineData("Alpha", "other.ttf", ShaA)]
    [InlineData("Alpha", "a.ttf", ShaB)]
    public void Every_column_moves_the_hash(string family, string file, string sha)
    {
        string baseline = FontListHash.Compute([new FontListEntry("Alpha", "a.ttf", ShaA)]);

        FontListHash.Compute([new FontListEntry(family, file, sha)]).ShouldNotBe(baseline);
    }

    [Fact]
    public void An_empty_font_list_hashes_the_empty_string_rather_than_throwing()
    {
        FontListHash.Canonical([]).ShouldBeEmpty();

        // SHA-256 of zero bytes. Written out so that a change to the canonical form of an empty
        // list — a stray newline, say — is a failure here rather than a silently different value
        // in an oracle.json nobody re-derives.
        FontListHash.Compute([]).ShouldBe(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
    }

    /// <summary>
    /// The two routes to the value — from a committed lock and from a directory on disk — have to
    /// agree, because a run records the first while an operator checks the second.
    /// </summary>
    [Fact]
    public void The_lock_and_the_directory_hash_to_the_same_value()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        FontFile carlito = tree.Place(
            FontProfile.OflOnly,
            "Carlito-Regular.ttf",
            SfntBuilder.Font(SfntBuilder.Windows(16, "Carlito")));
        FontFile caladea = tree.Place(
            FontProfile.OflOnly,
            "Caladea-Regular.ttf",
            SfntBuilder.Font(SfntBuilder.Windows(16, "Caladea")));

        var fontLock = new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Caladea", "Carlito"],
            [
                new FontLockEntry("Carlito", carlito.FileName, carlito.Sha256, carlito.SizeBytes, []),
                new FontLockEntry("Caladea", caladea.FileName, caladea.Sha256, caladea.SizeBytes, []),
            ]);

        FontListHash.OfLock(fontLock)
            .ShouldBe(FontListHash.OfDirectory(FontDirectory.List(tree.Materialised(FontProfile.OflOnly))));
    }

    /// <summary>
    /// A rig's font directory holds faces this reader cannot name. Dropping them would make two
    /// machines with different unreadable fonts hash alike, which is the one thing the value must
    /// never do.
    /// </summary>
    [Fact]
    public void A_font_whose_family_cannot_be_read_still_contributes_a_line()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        tree.Place(FontProfile.MsFonts, "readable.ttf", SfntBuilder.Font(SfntBuilder.Windows(16, "Readable")));
        tree.Place(FontProfile.MsFonts, "broken.ttf", [1, 2, 3, 4]);

        string directory = tree.Materialised(FontProfile.MsFonts);
        string canonical = FontListHash.Canonical(FontDirectory.List(directory).Select(static file =>
            new FontListEntry(file.Families.Count > 0 ? file.Families[0] : string.Empty, file.FileName, file.Sha256)));

        canonical.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(2);
        canonical.ShouldContain("\tbroken.ttf\t");
    }

    /// <summary>
    /// A German or Turkish culture must not move the value: an <c>oracle.json</c> written on a rig
    /// and read on a runner has to carry the same hash for the same font set.
    /// </summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_hash_does_not_move_with_the_current_culture(string culture)
    {
        FontListEntry[] entries =
        [
            new FontListEntry("Istanbul", "i.ttf", ShaA),
            new FontListEntry("ISTANBUL", "I.ttf", ShaB),
        ];
        string invariant = FontListHash.Compute(entries);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            FontListHash.Compute(entries).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
