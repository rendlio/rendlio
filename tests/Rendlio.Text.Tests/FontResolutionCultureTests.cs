using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §1's resolution never reads the ambient culture.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §3 R4 makes the output a function of the input bytes and the options alone, and every
/// comparison FS-06 §1 states is a comparison of text a workbook or a filesystem supplied: the
/// family fold, the scan order, and the family names the warning templates carry. A framework
/// comparer that read <see cref="CultureInfo.CurrentCulture"/> would give one answer on the
/// machine that wrote a workbook and another on the machine that converts it — the
/// <c>docs/DEVELOPMENT.md</c> §6 row 3 shape, and here it would change which face is drawn
/// rather than only how a number is spelled.
/// </para>
/// <para>
/// <c>tr-TR</c> is the culture that decides it. Turkish has two i's, so a culture-aware fold maps
/// <c>I</c> to <c>ı</c> and not to <c>i</c> — under it the requested and installed spellings of one
/// family stop being one family, and two families that ordinal folding keeps apart become one.
/// <c>de-DE</c> catches the sort, where <c>ä</c> collates beside <c>a</c> rather than after every
/// ASCII letter.
/// </para>
/// </remarks>
public sealed class FontResolutionCultureTests
{
    /// <summary>A family whose spelling turns on the Turkish dotted/dotless i.</summary>
    private const string DottedFamily = "Rendlio Istanbul";

    /// <summary>The same family requested in lower case — one family under ordinal folding.</summary>
    private const string DottedRequest = "rendlio istanbul";

    /// <summary>A family spelled with the dotless ı (U+0131).</summary>
    private const string DotlessFamily = "Rendlio Sınav";

    /// <summary>The ASCII-I spelling of it — a different family under ordinal folding.</summary>
    private const string DotlessRequest = "Rendlio SInav";

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_family_fold_is_the_same_under_every_culture(string culture)
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(Face("dotted.ttf", DottedFamily))
            .With(Face("dotless.ttf", DotlessFamily));

        WithCulture(culture, () =>
        {
            var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

            // FS-06 §1 folds case, so the lower-case request is the installed family. A tr-TR fold
            // lowercases the installed 'I' to 'ı' and the two stop matching, which would send a
            // workbook that resolves on one machine to the step-6 fallback on another.
            run.Resolver.Resolve(new FontKey(DottedRequest, false, false), TestLocations.Cell)
                .Source.ShouldBe(FontSource.UserDir);

            // And the other way: the dotless ı is not the ASCII I, so this family is not installed
            // and the chain answers past step 3. Under a tr-TR fold the uppercase of 'ı' is 'I' and
            // the request would resolve to a face the workbook never named — which is what
            // FontSource.UserDir here would mean and what this asserts is not happening. Step 5b is
            // where it lands (the name table has no row for it, so the sans default takes it), not
            // step 6; the claim under test is that the directory did NOT answer, and that is true
            // of either.
            run.Resolver.Resolve(new FontKey(DotlessRequest, false, false), TestLocations.Cell)
                .Source.ShouldBe(FontSource.FamilyClass);
        });
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_scan_order_is_the_same_under_every_culture(string culture)
    {
        // "az" and "äa" is the pair where ordinal-case-insensitive and every linguistic collation
        // disagree: ordinal puts every ASCII letter before U+00E4, de-DE collates 'ä' beside 'a'
        // and puts "äa" first. Both faces declare one family and one style, so the winner is the
        // sort's answer and nothing else.
        //
        // Through the step-2 seam rather than a directory, so the names are the strings this test
        // wrote and not whatever a filesystem made of them — the sort itself is the one both
        // scanned steps share (FS-06 §1 step 1's rule, applied to each).
        byte[] first = TextFixtures.Font(new FixtureFace("unused", SortedFamily, false, false, 0));
        byte[] second = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, SortedFamily),
                TextFixtures.WindowsName(2, "Regular")));

        first.ShouldNotBe(second, "the two faces must be distinguishable by digest");

        WithCulture(culture, () =>
        {
            FakeSystemFontSource source = new FakeSystemFontSource()
                .WithBytes("äa.ttf", second)
                .WithBytes("az.ttf", first);
            var run = new ResolverRun(TestOptions.Default with
            {
                UseSystemFonts = true,
                SystemFonts = source,
            });

            run.Resolve(SortedFamily).SourceSha256.ShouldBe(Sha256(first));
        });
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_whole_report_is_the_same_under_every_culture(string culture)
    {
        // The strongest form the assertion has: one mixed run of requests — a directory hit, a
        // style downgrade, a restricted face, an unreadable file and a fallback — serialized
        // through the canonical writer. That covers the family fold, the scan order, every
        // warning template's rendering and the digests, all at once, and any of them reaching for
        // the ambient culture shows up as a diff rather than as a missing assertion.
        string invariant = WithCulture(CultureInfo.InvariantCulture.Name, Describe);

        WithCulture(culture, () => Describe().ShouldBe(invariant));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Section_3s_table_maps_the_same_families_under_every_culture(string culture)
    {
        // FS-06 §3's comparison rule is a case-insensitive fold, and nine of its twelve spellings
        // carry an i — Calibri, Cambria, Arial, Helvetica, Arial Black, Times New Roman, Segoe UI,
        // Segoe UI Semibold and, in its substitute, Liberation. Turkish is where a
        // culture-aware fold stops agreeing with an ordinal one: it pairs 'I' with the dotless 'ı'
        // rather than with 'i', so "CALIBRI" and "Calibri" are one family on an en-US box and two on
        // a tr-TR one. §3's row would then answer on the machine that authored a workbook and
        // decline on the machine that converts it, which FS-00 §3 R4 rules out.
        //
        // The expected substitute and reason come from the row record rather than from a second
        // Map() call, so nothing here is compared against another fold's answer; and the spellings
        // are cased invariantly, because what is under test is the comparer the table folds with and
        // not one the test brought with it.
        var cases = MetricSubstitutionTable.Rows
            .SelectMany(row => row.RequestedFamilies
                .SelectMany(static family =>
                    new[] { family, family.ToUpperInvariant(), family.ToLowerInvariant() })
                .Select(spelling => (Spelling: spelling, row.UsedFamily, row.Reason)))
            .ToList();

        cases.Count.ShouldBe(36, "twelve spellings in three casings");

        WithCulture(culture, () =>
        {
            foreach ((string spelling, string used, FontSubstitutionReason reason) in cases)
            {
                MetricSubstitution mapped = MetricSubstitutionTable.Instance.Map(spelling)
                    .ShouldNotBeNull($"{spelling} under {culture}");

                mapped.UsedFamily.ShouldBe(used, spelling);
                mapped.Reason.ShouldBe(reason, spelling);
            }
        });
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_turkish_i_spelling_is_not_a_section_3_family_under_any_culture(string culture)
    {
        // The other direction, and the one with teeth. §3's rule is "exact string (no prefix
        // matching)", and U+0130 is not the ASCII I — but a tr-TR culture-aware fold pairs them, so
        // under one this spelling would BECOME §3's Calibri row: a workbook naming a family the FS
        // never mapped would silently render in Carlito, which is a mapping added in code rather
        // than in the FS and is exactly what FS-06's hard rule forbids.
        WithCulture(culture, () =>
            MetricSubstitutionTable.Instance.Map(TurkishCalibri).ShouldBeNull(TurkishCalibri));
    }

    [Fact]
    public void The_turkish_fold_is_what_section_3s_ordinal_one_rules_out()
    {
        // The premise the two cases above rest on, stated so neither can quietly stop being sharp:
        // under tr-TR a linguistic fold disagrees with an ordinal one in BOTH directions, and §3
        // folds ordinally. If the framework ever stopped disagreeing here those tests would be
        // asserting nothing, and this is the one that reddens instead.
        //
        // The linguistic side goes through CompareInfo rather than
        // StringComparison.CurrentCultureIgnoreCase because CA1309 bans the latter tree-wide — and
        // that ban is the very rule this test demonstrates, so suppressing it here would be arguing
        // with the analyzer about its own point.
        WithCulture("tr-TR", () =>
        {
            // Forward: the ASCII uppercase of a §3 family is that family ordinally and is not under
            // tr-TR, so a linguistic table would decline a row the FS publishes.
            Ordinal("CALIBRI", TextFixtures.CalibriFamily).ShouldBeTrue();
            Linguistic("CALIBRI", TextFixtures.CalibriFamily).ShouldBeFalse();

            // Reverse: U+0130 is never the ASCII I ordinally and is under tr-TR, so a linguistic
            // table would accept a family the FS does not list.
            Ordinal(TurkishCalibri, TextFixtures.CalibriFamily).ShouldBeFalse();
            Linguistic(TurkishCalibri, TextFixtures.CalibriFamily).ShouldBeTrue();
        });
    }

    /// <summary>
    /// FS-06 §3's "Calibri" with a soft hyphen (U+00AD) inside it: one string under every linguistic
    /// fold, because the character carries no collation weight, and never one under an ordinal fold.
    /// </summary>
    /// <remarks>
    /// Built from its code point rather than written as a character or an escape, because this
    /// constant's whole content is which code point sits in the middle of it and a concatenation
    /// cannot be re-encoded, normalised or unescaped by anything between here and the compiler.
    /// </remarks>
    private static readonly string SoftHyphenCalibri = "Cali" + (char)0x00AD + "bri";

    [Fact]
    public void Section_3s_fold_is_ordinal_and_not_a_linguistic_one_pinned_to_a_culture()
    {
        // The assertion the culture-scoped cases above cannot make, and the reason this one exists.
        // MetricSubstitutionTable's lookup is a static FrozenDictionary, so whichever comparer built
        // it captured its culture once, at type load — before any test could set one. A linguistic
        // comparer smuggled in there answers every culture-scoped case above exactly as an ordinal
        // one does, so the suite would stay green while the table's answer quietly depended on the
        // culture the PROCESS started in: on a tr-TR box "CALIBRI" would stop being Calibri, and
        // FS-00 §3 R4 makes the output a function of the input and the options alone.
        //
        // An ignorable character is what separates the two without reference to any culture. §3 says
        // "exact string (no prefix matching)", so the table must decline this spelling.
        MetricSubstitutionTable.Instance.Map(SoftHyphenCalibri).ShouldBeNull(SoftHyphenCalibri);

        // The premise, pinned under the invariant culture so it holds whatever the runner's is: an
        // ordinal fold separates these two and every linguistic fold joins them.
        WithCulture(CultureInfo.InvariantCulture.Name, () =>
        {
            Ordinal(SoftHyphenCalibri, TextFixtures.CalibriFamily).ShouldBeFalse();
            Linguistic(SoftHyphenCalibri, TextFixtures.CalibriFamily).ShouldBeTrue();
        });
    }

    /// <summary>Whether two spellings are one family under the fold FS-06 §3 states.</summary>
    /// <param name="left">One spelling.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether they match.</returns>
    private static bool Ordinal(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether two spellings are one family under the ambient culture's linguistic fold — the
    /// comparison FS-06 §3 must not use, and the one CA1309 keeps out of the tree.
    /// </summary>
    /// <param name="left">One spelling.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether they match.</returns>
    private static bool Linguistic(string left, string right) =>
        CultureInfo.CurrentCulture.CompareInfo.Compare(left, right, CompareOptions.IgnoreCase) == 0;

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_whole_section_3_report_is_the_same_under_every_culture(string culture)
    {
        // The strongest form for §3: every spelling it publishes, two more casings of one of them,
        // and three families it declines, through one conversion and out via the canonical writer.
        // That covers the table's fold, the once-per-(family, reason) dedup's own comparison, all
        // three of W5001/W5002/W5003's templates, and the ordering of both fonts.substitutions[] and
        // fonts.missing[] — the last of which the declining families make non-trivial, since "Zapf"
        // sorts before "Ärial" ordinally and after it under every linguistic collation.
        string invariant = WithCulture(CultureInfo.InvariantCulture.Name, DescribeSection3);

        WithCulture(culture, () => DescribeSection3().ShouldBe(invariant));
    }

    /// <summary>
    /// FS-06 §3's "Calibri" spelled with the Turkish dotted capital I (U+0130): not a §3 family
    /// under an ordinal fold, and one under a <c>tr-TR</c> culture-aware fold.
    /// </summary>
    /// <remarks>
    /// Written as an escape rather than as the character, because this constant's whole point is
    /// which code point it carries and an escape survives every tool between here and the compiler.
    /// </remarks>
    private const string TurkishCalibri = "CAL\u0130BR\u0130";

    /// <summary>
    /// The requests <see cref="DescribeSection3"/> makes: every §3 spelling, two further casings of
    /// one of them, and three families §3 declines — one of which carries a non-ASCII letter, so
    /// <c>fonts.missing[]</c> has a pair whose ordinal and linguistic orders differ.
    /// </summary>
    private static readonly string[] Section3Requests =
    [
        .. MetricSubstitutionTable.Rows.SelectMany(static row => row.RequestedFamilies),
        "CALIBRI",
        "calibri",
        TurkishCalibri,
        "Zapf",
        "Ärial",
    ];

    /// <summary>One conversion over <see cref="Section3Requests"/>, as canonical report JSON.</summary>
    /// <returns>The report, serialized.</returns>
    private static string DescribeSection3()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (string requested in Section3Requests)
        {
            run.Resolver.Resolve(new FontKey(requested, false, false), TestLocations.Cell);
        }

        return CompatibilityReportSerializer.ToJson(run.Report);
    }

    /// <summary>The family the sort cases ship twice.</summary>
    private const string SortedFamily = "Rendlio Sorted";

    /// <summary>The family the mixed run downgrades a style within.</summary>
    private const string StyledFamily = "Rendlio Styled";

    /// <summary>A family no source in this repo carries.</summary>
    private const string UnknownFamily = "Rendlio Nowhere Sans";

    /// <summary>One resolver run over a directory built for this suite, flattened to text.</summary>
    private static string Describe()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(TextFixtures.SansRegular)
            .With(TextFixtures.RestrictedRegular)
            .With(Face("dotted.ttf", DottedFamily))
            .With(new FixtureFace("Styled-Italic.ttf", StyledFamily, false, true, TextFixtures.FsTypeInstallable))
            .With("broken.ttf", "this is not a font"u8.ToArray());

        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        FontKey[] requests =
        [
            new(TextFixtures.SansFamily, false, false),
            new(DottedRequest, false, false),
            new(DotlessRequest, false, false),
            new(StyledFamily, true, false),
            new(TextFixtures.RestrictedFamily, false, false),
            new(UnknownFamily, false, true),
        ];

        var text = new System.Text.StringBuilder();
        foreach (FontKey key in requests)
        {
            ResolvedFont resolved = run.Resolver.Resolve(key, TestLocations.Cell);
            text.Append(CultureInfo.InvariantCulture, $"{key.Family}|{key.Bold}|{key.Italic} -> ")
                .Append(CultureInfo.InvariantCulture, $"{resolved.IrFontId}|{resolved.UsedFamily}|")
                .Append(CultureInfo.InvariantCulture, $"{resolved.UsedBold}|{resolved.UsedItalic}|")
                .Append(CultureInfo.InvariantCulture, $"{resolved.Source}|{resolved.SubstitutionReason}|")
                .AppendLine(resolved.SourceSha256);
        }

        // The report last, through the canonical serializer — the only thing that reads all of the
        // warnings, substitutions, missing families and feature entries in one go.
        text.AppendLine(CompatibilityReportSerializer.ToJson(run.Report));
        return text.ToString();
    }

    /// <summary>
    /// One regular face of a family, under an ASCII file name.
    /// </summary>
    /// <remarks>
    /// The family names here carry the two Turkish i's; the file names deliberately do not. What is
    /// under test is the comparer FS-06 §1 folds families with, and a non-ASCII path would put the
    /// host filesystem's own normalisation between the test and that comparer.
    /// </remarks>
    /// <param name="fileName">The file name to write it under.</param>
    /// <param name="family">The family it declares.</param>
    /// <returns>The face.</returns>
    private static FixtureFace Face(string fileName, string family) =>
        new(fileName, family, false, false, TextFixtures.FsTypeInstallable);

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// Runs <paramref name="body"/> under one culture and puts the ambient one back.
    /// </summary>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// leaked assignment would follow whichever test xunit ran next on this thread — restored in a
    /// <c>finally</c> for that reason and not for the assertion's.
    /// </remarks>
    private static void WithCulture(string culture, Action body) =>
        WithCulture(culture, () =>
        {
            body();
            return 0;
        });

    private static T WithCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
