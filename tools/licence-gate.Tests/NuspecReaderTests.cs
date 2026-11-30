using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The nuspec reader, driven over real files on disk, plus the expression-matching rule it feeds.
/// Every other suite hand-builds <see cref="NuspecLicence"/> records, so the XML half — the part
/// that decides whether DEP011 can cross-check a package at all — was reached only by
/// <c>RealRepositoryTests.The_nuspec_cross_check_is_not_vacuous</c>, which asserts a count and not
/// a single parse outcome.
/// <para>
/// That gap is load-bearing. The policy records four corefx packages (System.Buffers,
/// System.Memory, System.Numerics.Vectors, System.Threading.Tasks.Extensions) whose nuspecs carry
/// only the legacy <c>licenseUrl</c>, and they are admitted on a written attestation precisely
/// BECAUSE the reader reports "an unverifiable declaration" rather than "no declaration". A
/// regression in either direction is silent: one way spuriously reds CI on those four, the other
/// quietly retires DEP012 for every real package while the synthetic tests stay green.
/// </para>
/// </summary>
public sealed class NuspecReaderTests
{
    private const string NuspecNamespace = "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd";

    /// <summary>The byte-order mark every Microsoft nuspec on disk opens with.</summary>
    private static readonly string Utf8Bom = new((char)0xFEFF, 1);

    [Fact]
    public void A_legacy_licence_url_is_a_declaration_but_not_a_machine_comparable_one()
    {
        // The corefx shape, and the one the four attestation entries depend on.
        NuspecLicence? licence = Read(
            "<licenseUrl>https://github.com/dotnet/corefx/blob/master/LICENSE.TXT</licenseUrl>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBeNull();
        licence.DeclaresNothing.ShouldBeFalse();
    }

    [Fact]
    public void A_licence_url_only_package_passes_on_its_attestation_with_no_cross_check()
    {
        // No DEP011 (nothing comparable to compare) and no DEP012 (it did declare something).
        // Break either half and the four corefx entries stop being admissible.
        Evaluate(new NuspecLicence(null, DeclaresNothing: false)).ShouldBeEmpty();
    }

    [Fact]
    public void A_package_declaring_no_licence_at_all_is_rejected_however_it_was_attested()
    {
        Codes(Evaluate(new NuspecLicence(null, DeclaresNothing: true))).ShouldBe(["DEP012"]);
    }

    [Fact]
    public void An_expression_is_still_read_when_a_licence_url_follows_it_as_an_adjacent_sibling()
    {
        // The shape of every modern Microsoft nuspec, System.Collections.Immutable 9.0.0 included,
        // so it is worth pinning as the common case. It does NOT discriminate the stray-Read() bug
        // the reader's comment describes: with content in the first element, both `expression` and
        // `sawAnyLicenceInfo` are already set, so skipping the sibling changes nothing observable.
        // The two empty-first-element tests below are what actually catch that.
        NuspecLicence? licence = Read(
            "    <license type=\"expression\">MIT</license>\n" +
            "    <licenseUrl>https://licenses.nuget.org/MIT</licenseUrl>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBe("MIT");
        licence.DeclaresNothing.ShouldBeFalse();
    }

    [Fact]
    public void A_licence_url_after_an_empty_licence_element_is_still_seen()
    {
        // ReadElementContentAsString already leaves the reader on the NEXT node, so a stray Read()
        // in the <license> branch swallows the sibling. This is the minimal witness: only when the
        // FIRST declaration is empty does the skip become visible, as a package that DOES declare
        // a URL being reported as declaring nothing — a false DEP012 that fails the gate.
        NuspecLicence? licence = Read(
            "    <license type=\"expression\"></license>\n" +
            "    <licenseUrl>https://licenses.nuget.org/MIT</licenseUrl>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBeNull();
        licence.DeclaresNothing.ShouldBeFalse();
    }

    [Fact]
    public void An_expression_after_an_empty_licence_url_is_still_read()
    {
        // The same discipline in the <licenseUrl> branch, and the direction that matters more: a
        // swallowed <license> loses the expression entirely, which retires the DEP011 cross-check
        // for that package while the gate still reports success.
        NuspecLicence? licence = Read(
            "    <licenseUrl></licenseUrl>\n" +
            "    <license type=\"expression\">MIT</license>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBe("MIT");
        licence.DeclaresNothing.ShouldBeFalse();
    }

    [Fact]
    public void An_expression_is_read_when_it_follows_the_licence_url_instead()
    {
        NuspecLicence? licence = Read(
            "    <licenseUrl>https://licenses.nuget.org/Apache-2.0</licenseUrl>\n" +
            "    <license type=\"expression\">Apache-2.0</license>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBe("Apache-2.0");
    }

    [Fact]
    public void A_nuspec_with_no_licence_information_at_all_declares_nothing()
    {
        NuspecLicence? licence = Read("<description>A package that never says.</description>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBeNull();
        licence.DeclaresNothing.ShouldBeTrue();
    }

    [Fact]
    public void A_packaged_licence_file_is_a_declaration_but_not_an_expression()
    {
        // <license type="file"> is the third real shape: admissible on attestation, like a URL.
        NuspecLicence? licence = Read("<license type=\"file\">LICENSE.txt</license>");

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBeNull();
        licence.DeclaresNothing.ShouldBeFalse();
    }

    [Theory]
    [InlineData("<license type=\"expression\"></license>")]
    [InlineData("<license type=\"expression\">   </license>")]
    [InlineData("<licenseUrl></licenseUrl>")]
    [InlineData("<license type=\"file\"></license>")]
    public void An_empty_licence_declaration_declares_nothing(string metadata)
    {
        // An element with no content is not a licence claim, so it must land in DEP012 rather than
        // being reported as an unverifiable-but-present declaration a reviewer could attest over.
        NuspecLicence? licence = Read(metadata);

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBeNull();
        licence.DeclaresNothing.ShouldBeTrue();
    }

    [Fact]
    public void A_nuspec_carrying_a_utf8_bom_still_parses()
    {
        // Every Microsoft nuspec on disk opens with a BOM, while this repo's own format gate BANS
        // BOMs in tracked files — so a fixture written by hand differs from production input in
        // exactly this byte, and a reader that grew a hand-rolled prologue check would pass the
        // suite and fail against the cache.
        NuspecLicence? licence = ReadDocument(
            Utf8Bom + Document("    <license type=\"expression\">MIT</license>"));

        licence.ShouldNotBeNull();
        licence.Expression.ShouldBe("MIT");
    }

    [Fact]
    public void A_package_absent_from_the_cache_is_left_out_so_require_nuspec_can_report_it()
    {
        using var cache = TestRepo.Create();

        NuspecLicenceReader.Read(cache.Root, [Use("Contoso.Missing", "1.0.0")]).ShouldBeEmpty();
    }

    [Fact]
    public void A_package_with_no_resolved_version_is_never_looked_up()
    {
        // A lock file may omit `resolved`. There is no cache path to probe, and building one from
        // an empty version would address the package-id directory itself.
        using var cache = TestRepo.Create();

        NuspecLicenceReader.Read(cache.Root, [Use("Contoso.Thing", string.Empty)]).ShouldBeEmpty();
    }

    [Fact]
    public void A_malformed_nuspec_is_left_out_rather_than_failing_the_gate()
    {
        // Left out, not fatal: --require-nuspec then reports DEP013 for it, which is the honest
        // signal. A throw here would take the whole gate down over one bad cache entry.
        ReadDocument("<package><metadata><license type=\"expression\">MIT</license>").ShouldBeNull();
    }

    [Fact]
    public void A_nuspec_with_a_document_type_declaration_is_refused_rather_than_expanded()
    {
        // DtdProcessing.Prohibit plus a null XmlResolver. The gate parses files it did not author,
        // so entity expansion must never happen; refusing the document is the safe answer because
        // --require-nuspec turns that into DEP013 instead of trusting an expanded value.
        ReadDocument(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<!DOCTYPE package [<!ENTITY licence \"MIT\">]>\n" +
            "<package>\n" +
            "  <metadata>\n" +
            "    <license type=\"expression\">&licence;</license>\n" +
            "  </metadata>\n" +
            "</package>").ShouldBeNull();
    }

    [Fact]
    public void The_cache_key_lowercases_the_casing_the_lock_file_used()
    {
        // Lock files record `System.Buffers`; the cache directory is `system.buffers`. Asserting the
        // KEY rather than merely that the file was found keeps this honest on Windows, whose
        // case-insensitive filesystem would hide a regression here until CI ran on Linux.
        using var cache = TestRepo.Create();
        cache.Write(
            "system.buffers/4.5.1/system.buffers.nuspec",
            Document("    <licenseUrl>https://github.com/dotnet/corefx/blob/master/LICENSE.TXT</licenseUrl>"));

        Dictionary<string, NuspecLicence> found =
            NuspecLicenceReader.Read(cache.Root, [Use("System.Buffers", "4.5.1")]);

        found.Keys.ShouldBe(["system.buffers/4.5.1"]);
        found["system.buffers/4.5.1"].DeclaresNothing.ShouldBeFalse();
    }

    [Theory]
    [InlineData("MIT AND OFL-1.1", "MIT")]
    [InlineData("MIT AND OFL-1.1", "OFL-1.1")]
    [InlineData("(MIT AND Apache-2.0)", "MIT")]
    public void A_conjunctive_expression_is_not_satisfied_by_recording_one_half(string declared, string recorded)
    {
        // "A AND B" means both obligations apply, so recording one understates them. Only the
        // disjunctive form is a choice the reviewer gets to make.
        new NuspecLicence(declared, DeclaresNothing: false).Permits(recorded).ShouldBeFalse();
    }

    [Theory]
    [InlineData("MIT", "MIT")]
    [InlineData("MIT OR Apache-2.0", "MIT")]
    [InlineData("MIT OR Apache-2.0", "Apache-2.0")]
    [InlineData("(MIT OR Apache-2.0)", "Apache-2.0")]
    public void A_disjunctive_expression_is_satisfied_by_recording_any_one_disjunct(string declared, string recorded)
    {
        new NuspecLicence(declared, DeclaresNothing: false).Permits(recorded).ShouldBeTrue();
    }

    [Theory]
    [InlineData("MIT", "mit")]
    [InlineData("MIT OR Apache-2.0", "apache-2.0")]
    public void Expression_matching_is_case_sensitive_because_spdx_identifiers_are(string declared, string recorded)
    {
        // SPDX identifiers are case-sensitive. `DependencyPolicy.Find` being case-INsensitive on
        // package ids is a separate rule, and conflating the two would let a lowercase attestation
        // stand in for a licence the allow list never admitted.
        new NuspecLicence(declared, DeclaresNothing: false).Permits(recorded).ShouldBeFalse();
    }

    [Fact]
    public void An_absent_expression_permits_whatever_the_reviewer_attested()
    {
        new NuspecLicence(null, DeclaresNothing: false).Permits("MIT").ShouldBeTrue();
    }

    [Fact]
    public void DEP011_fires_when_a_conjunctive_licence_is_recorded_as_only_one_of_its_halves()
    {
        Codes(Evaluate(new NuspecLicence("MIT AND OFL-1.1", DeclaresNothing: false))).ShouldBe(["DEP011"]);
    }

    /// <summary>Reads a nuspec whose metadata carries <paramref name="metadata"/> and nothing else.</summary>
    private static NuspecLicence? Read(string metadata) => ReadDocument(Document(metadata));

    /// <summary>A complete nuspec document wrapping <paramref name="metadata"/>.</summary>
    private static string Document(string metadata) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
        + $"<package xmlns=\"{NuspecNamespace}\">\n"
        + "  <metadata>\n"
        + "    <id>Contoso.Thing</id>\n"
        + "    <version>1.0.0</version>\n"
        + metadata + "\n"
        + "  </metadata>\n"
        + "</package>\n";

    /// <summary>Writes <paramref name="document"/> into a throwaway cache and reads it back.</summary>
    private static NuspecLicence? ReadDocument(string document)
    {
        using var cache = TestRepo.Create();
        cache.Write("contoso.thing/1.0.0/contoso.thing.nuspec", document);

        return NuspecLicenceReader.Read(cache.Root, [Use("Contoso.Thing", "1.0.0")])
            .GetValueOrDefault(NuspecLicence.KeyFor("Contoso.Thing", "1.0.0"));
    }

    /// <summary>Evaluates a one-package graph recorded as MIT against <paramref name="observed"/>.</summary>
    private static IReadOnlyList<Finding> Evaluate(NuspecLicence observed)
    {
        PackageUse use = Use("Contoso.Thing", "1.0.0");

        return PolicyEvaluator.Evaluate(
            new DependencyPolicy(
                ["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "MIT", "OFL-1.1"],
                ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary", "SSPL-*"],
                ["*GPL*", "HyperFormula*", "iText*"],
                [new CiOnlyTool("veraPDF", ["*verapdf*"], "GPL-3.0-or-later", "FS-00 §5: CI-only", null)],
                [],
                [],
                [new PolicyPackage("Contoso.Thing", "MIT", "test fixture evidence", Restriction.None, [], null)]),
            new DependencyGraph([use], []),
            new Dictionary<string, NuspecLicence>(StringComparer.Ordinal) { [use.CacheKey] = observed },
            requireNuspec: true,
            VendoredInventory.Empty,
            NativeInventory.Empty);
    }

    private static string[] Codes(IEnumerable<Finding> findings) => [.. findings.Select(finding => finding.Code)];

    private static PackageUse Use(string id, string version) =>
        new("src/Rendlio.Ooxml", "src/Rendlio.Ooxml/packages.lock.json", "net10.0", id, version);
}
