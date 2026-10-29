namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §2.2 rule 3's cross-check: "<c>excelBuild</c> is read from <c>excel.Build</c> cross-checked
/// against registry <c>ProductReleaseIds</c>/<c>VersionToReport</c>."
/// </summary>
/// <remarks>
/// The rule is one clause and the reading it needs is not obvious, so the reasoning is asserted
/// rather than left in a comment: the COM pair is coarser than the registry value, so agreement is a
/// component-wise prefix and the registry value is what a sidecar records. What this catches is a
/// machine with two Office installs, or a Click-to-Run key left behind by an uninstall — either of
/// which would otherwise attribute a whole corpus of baselines to a build that did not print them.
/// </remarks>
public sealed class ExcelBuildIdentityTests
{
    [Fact]
    public void The_registry_build_is_recorded_when_the_com_reading_is_a_prefix_of_it()
    {
        var identity = new ExcelBuildIdentity("16.0", "19029", "O365ProPlusRetail", "16.0.19029.20144");

        identity.TryResolve(out string? build, out string? reason).ShouldBeTrue(reason);
        build.ShouldBe(
            "16.0.19029.20144",
            "the four-component registry value is what FS-13 §2.3 keys a baseline tree on; the COM "
                + "pair is three components and could not name one.");
    }

    [Fact]
    public void Two_readings_of_the_same_full_build_agree()
    {
        // Equality is a prefix, so a rig whose Application.Build reports all four components is not
        // a special case.
        var identity = new ExcelBuildIdentity(
            "16.0",
            "20228.20190",
            "O365ProPlusRetail",
            "16.0.20228.20190");

        identity.TryResolve(out string? build, out string? reason).ShouldBeTrue(reason);
        build.ShouldBe("16.0.20228.20190");
    }

    [Fact]
    public void A_textual_prefix_that_is_not_a_component_prefix_is_a_disagreement()
    {
        // As text, "16.0.2" is a prefix of "16.0.20228.20190" — and they are builds from different
        // servicing branches. Compared component-wise, they disagree, which is the whole reason
        // this is not a StartsWith.
        var identity = new ExcelBuildIdentity("16.0", "2", "O365ProPlusRetail", "16.0.20228.20190");

        identity.TryResolve(out string? build, out string? reason).ShouldBeFalse();
        build.ShouldBeNull();
        Text(reason).ShouldContain("different installs");
    }

    [Fact]
    public void A_registry_build_from_another_install_is_a_disagreement()
    {
        var identity = new ExcelBuildIdentity("16.0", "19029", "O365ProPlusRetail", "16.0.20228.20190");

        identity.TryResolve(out _, out string? reason).ShouldBeFalse();
        Text(reason).ShouldContain("16.0.19029");
        Text(reason).ShouldContain("16.0.20228.20190");
        Text(reason).ShouldContain("O365ProPlusRetail");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_registry_build_leaves_the_com_reading_uncorroborated(string? versionToReport)
    {
        // Rule 3 asks for a cross-check, and a cross-check against nothing is not a weaker check —
        // it is no check. Recording the COM reading alone would look identical in every sidecar.
        var identity = new ExcelBuildIdentity("16.0", "19029", "O365ProPlusRetail", versionToReport);

        identity.TryResolve(out string? build, out string? reason).ShouldBeFalse();
        build.ShouldBeNull();
        Text(reason).ShouldContain("VersionToReport");
    }

    [Fact]
    public void A_configuration_key_with_no_product_is_not_an_installed_office()
    {
        var identity = new ExcelBuildIdentity("16.0", "19029", null, "16.0.19029.20144");

        identity.TryResolve(out _, out string? reason).ShouldBeFalse();
        Text(reason).ShouldContain("ProductReleaseIds");
    }

    [Theory]
    [InlineData("16.0", "")]
    [InlineData("", "19029")]
    [InlineData("sixteen", "19029")]
    [InlineData("16.0", "beta")]
    public void A_com_reading_that_is_not_a_build_number_is_refused(string version, string build)
    {
        var identity = new ExcelBuildIdentity(version, build, "O365ProPlusRetail", "16.0.19029.20144");

        identity.TryResolve(out _, out string? reason).ShouldBeFalse();
        Text(reason).ShouldContain("do not join into a build number");
    }

    [Fact]
    public void A_registry_value_that_is_not_a_build_number_is_refused()
    {
        var identity = new ExcelBuildIdentity("16.0", "19029", "O365ProPlusRetail", "16.0.19029.20144-MEC");

        identity.TryResolve(out _, out string? reason).ShouldBeFalse();
        Text(reason).ShouldContain("not a build number");
    }

    [Fact]
    public void The_com_reading_is_the_two_properties_joined_as_fixture_verdicts_records_them()
    {
        // tools/fixture-verdicts joins Application.Version and Application.Build and documents the
        // result as "e.g. 16.0.20326". Stated here because the prefix relation only makes sense
        // against that shape.
        new ExcelBuildIdentity("16.0", "20326", null, null).ComBuild.ShouldBe("16.0.20326");
    }

    /// <summary>The reason, non-null, so an assertion over it is not a nullable dereference.</summary>
    /// <param name="reason">The <c>out</c> reason.</param>
    /// <returns>The reason, or a marker that fails every assertion legibly.</returns>
    private static string Text(string? reason) => reason ?? "<no reason was given>";

    [Fact]
    public void The_click_to_run_key_is_the_one_the_two_values_live_under()
    {
        ExcelBuildIdentity.ConfigurationKey.ShouldBe(
            @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration");
    }
}
