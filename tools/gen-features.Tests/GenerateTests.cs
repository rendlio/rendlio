using System.Globalization;
using Rendlio.Tools.GenFeatures;

namespace GenFeatures.Tests;

/// <summary>AT-01, AT-03, AT-04, AT-05, AT-06, AT-09 — the generator's output contract.</summary>
public sealed class GenerateTests
{
    private static string Golden => TestRepo.ReadTestData("Features.golden.cs");

    [Fact]
    public void AT01_golden_generation_is_byte_exact()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldBe("gen-features: wrote src/Rendlio.Report/Features.g.cs (3 ids)\n");
        Normalize(repo.Read(TestRepo.GeneratedRelativePath)).ShouldBe(Normalize(Golden));
    }

    [Fact]
    public void AT01_golden_generation_writes_utf8_without_bom_and_lf_only()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        repo.Run().ExitCode.ShouldBe(0);

        byte[] bytes = File.ReadAllBytes(repo.Absolute(TestRepo.GeneratedRelativePath));
        bytes.Take(3).ShouldNotBe(new byte[] { 0xEF, 0xBB, 0xBF });
        bytes.ShouldNotContain((byte)'\r');
        bytes[^1].ShouldBe((byte)'\n');
    }

    [Fact]
    public void AT03_generation_is_culture_invariant()
    {
        string invariant = GenerateWithCulture(CultureInfo.InvariantCulture);
        string turkish = GenerateWithCulture(new CultureInfo("tr-TR"));

        // Under tr-TR a culture-sensitive ToUpper turns 'i' into 'İ'; identical bytes prove
        // the mangler never takes that path.
        turkish.ShouldBe(invariant);
        turkish.ShouldContain("F_LAY_Fit");
    }

    [Fact]
    public void AT04_second_run_is_byte_identical_and_leaves_the_file_alone()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        repo.Run().ExitCode.ShouldBe(0);
        string first = repo.Read(TestRepo.GeneratedRelativePath);
        DateTime writtenAt = File.GetLastWriteTimeUtc(repo.Absolute(TestRepo.GeneratedRelativePath));

        ToolRun second = repo.Run();

        second.ExitCode.ShouldBe(0);
        second.Stdout.ShouldBe("gen-features: src/Rendlio.Report/Features.g.cs up to date (3 ids)\n");
        repo.Read(TestRepo.GeneratedRelativePath).ShouldBe(first);
        File.GetLastWriteTimeUtc(repo.Absolute(TestRepo.GeneratedRelativePath)).ShouldBe(writtenAt);
    }

    [Fact]
    public void AT05_entry_order_in_the_yaml_does_not_affect_the_output()
    {
        using var ordered = TestRepo.WithTestData("sample.features.yaml");
        using var shuffled = TestRepo.WithTestData("shuffled.features.yaml");

        ordered.Run().ExitCode.ShouldBe(0);
        shuffled.Run().ExitCode.ShouldBe(0);

        shuffled.Read(TestRepo.GeneratedRelativePath).ShouldBe(ordered.Read(TestRepo.GeneratedRelativePath));
    }

    [Theory]
    [InlineData("F-LAY-fit", "F_LAY_Fit")]
    [InlineData("F-STY-xf-resolution", "F_STY_XfResolution")]
    [InlineData("F-NUM-bool-error", "F_NUM_BoolError")]
    [InlineData("F-PDF-17", "F_PDF_17")]
    [InlineData("F-PDF-a2b", "F_PDF_A2b")]
    [InlineData("F-SEC-xml-guard", "F_SEC_XmlGuard")]
    public void AT06_mangling_table(string featureId, string expected) =>
        FeatureIdentifier.Mangle(featureId).ShouldBe(expected);

    [Fact]
    public void AT09_titles_are_xml_escaped_in_doc_comments()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: 'alpha & "beta" <gamma>', milestone: M1, fs: FS-03 }
            """);

        repo.Run().ExitCode.ShouldBe(0);

        repo.Read(TestRepo.GeneratedRelativePath)
            .ShouldContain("""/// <summary>alpha &amp; "beta" &lt;gamma&gt; (FS-03, milestone M1).</summary>""");
    }

    [Fact]
    public void AT09_non_ascii_titles_pass_through_unescaped()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: "fit – to → page", milestone: M1, fs: FS-03 }
            """);

        repo.Run().ExitCode.ShouldBe(0);

        repo.Read(TestRepo.GeneratedRelativePath).ShouldContain("fit – to → page");
    }

    [Fact]
    public void An_empty_registry_emits_no_constants_and_still_compiles_shape()
    {
        // Never expected in practice; the contract is only that it must not crash (§4.3).
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, scope: service }
            """);

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldBe("gen-features: wrote src/Rendlio.Report/Features.g.cs (0 ids)\n");
        string generated = repo.Read(TestRepo.GeneratedRelativePath);
        generated.ShouldContain("Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal)");
        generated.ShouldContain("Array.Empty<KeyValuePair<string, string>>().ToFrozenDictionary(StringComparer.Ordinal)");
        generated.ShouldNotContain("public const string");
    }

    private static string GenerateWithCulture(CultureInfo culture)
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            using var repo = TestRepo.WithTestData("sample.features.yaml");
            repo.Run().ExitCode.ShouldBe(0);
            return repo.Read(TestRepo.GeneratedRelativePath);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
