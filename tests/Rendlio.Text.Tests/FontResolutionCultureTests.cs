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
            // and step 6 answers. Under a tr-TR fold the uppercase of 'ı' is 'I' and the request
            // would resolve to a face the workbook never named.
            run.Resolver.Resolve(new FontKey(DotlessRequest, false, false), TestLocations.Cell)
                .Source.ShouldBe(FontSource.LastResort);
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
