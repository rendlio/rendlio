using System.Globalization;
using System.Reflection;

namespace Rendlio.Report.Tests;

/// <summary>
/// The release-date stamp (<c>Directory.Build.props</c>), and the accessor three projects read it
/// through.
/// <para>
/// The date is what the version banner prints and what every compat report records, so a reader
/// takes it as the day the build was released. A stamp that drifted, or fell back to the development
/// date, would tell every reader something false. So the assertions below are not that the value is
/// plausible but that it is <em>present</em>, parseable, and the same value the repo-wide
/// <c>AssemblyMetadata</c> stamp carries.
/// </para>
/// </summary>
public sealed class ReleaseDateStampTests
{
    [Fact]
    public void This_assembly_carries_the_strongly_typed_stamp()
    {
        RendlioReleaseDateAttribute? stamp = typeof(RendlioBuild).Assembly
            .GetCustomAttribute<RendlioReleaseDateAttribute>();

        stamp.ShouldNotBeNull(
            "The release-date stamp puts the release date into the assembly, and Rendlio.Report.csproj "
            + "applies it from $(RendlioReleaseDate). Without it RendlioBuild.ReleaseDate throws and "
            + "no report can be written.");
        stamp.Date.ShouldBe(RendlioBuild.ReleaseDate);
    }

    [Fact]
    public void The_stamp_is_an_iso_date()
    {
        DateOnly.TryParseExact(
                RendlioBuild.ReleaseDate,
                RendlioBuild.ReleaseDateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _)
            .ShouldBeTrue(
                $"'{RendlioBuild.ReleaseDate}' is not '{RendlioBuild.ReleaseDateFormat}'. FS-09 §2 "
                + "writes it into every report and the version banner prints it.");
    }

    [Fact]
    public void The_strongly_typed_stamp_and_the_repo_wide_metadata_stamp_agree()
    {
        // Two stamps by necessity, not by accident: the typed attribute is declared in this assembly
        // so only this assembly can carry it, while the release-date stamp's "every release assembly" is
        // served by the AssemblyMetadata item in Directory.Build.props. One value, or the diagnostic
        // stamp on the other fourteen assemblies means nothing.
        string? metadata = typeof(RendlioBuild).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(attribute => string.Equals(
                attribute.Key,
                RendlioBuild.ReleaseDateMetadataKey,
                StringComparison.Ordinal))
            .Select(static attribute => attribute.Value)
            .SingleOrDefault();

        metadata.ShouldBe(RendlioBuild.ReleaseDate);
    }

    [Fact]
    public void A_development_build_is_stamped_with_the_epoch()
    {
        // The development fallback. The literal is asserted rather than the current build's value, because
        // this suite also runs on CI, where SOURCE_DATE_EPOCH may legitimately give another date —
        // what must not drift is the fallback the props file writes when it is unset.
        RendlioBuild.DevelopmentReleaseDate.ShouldBe("1970-01-01");

        DateOnly.ParseExact(
                RendlioBuild.DevelopmentReleaseDate,
                RendlioBuild.ReleaseDateFormat,
                CultureInfo.InvariantCulture)
            .ShouldBe(DateOnly.FromDateTime(DateTime.UnixEpoch));
    }

    [Fact]
    public void An_assembly_with_no_stamp_is_refused_rather_than_defaulted()
    {
        // The dangerous default, asserted as absent. Falling back to 1970-01-01 here would make a
        // release build that had lost its stamp report the development date, silently and for as
        // long as nobody looked.
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(
            () => RendlioBuild.ReadReleaseDate(typeof(object).Assembly));

        thrown.Message.ShouldContain("RendlioReleaseDate");
        thrown.Message.ShouldContain(RendlioBuild.DevelopmentReleaseDate);
    }

    [Fact]
    public void Reading_the_stamp_off_a_null_assembly_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => RendlioBuild.ReadReleaseDate(null!));
    }

    [Fact]
    public void A_well_formed_stamp_is_read_back_exactly_as_the_build_wrote_it()
    {
        // Also the control for the test below: it shows this fixture's stamp really is what
        // ReadReleaseDate reads, so a refusal there is the malformed-value branch and not the
        // absent-stamp one wearing its message.
        RendlioBuild.ReadReleaseDate(new StampedAssembly("2026-08-19")).ShouldBe("2026-08-19");
    }

    [Fact]
    public void A_stamp_that_is_not_an_iso_date_is_refused_rather_than_reinterpreted()
    {
        // ReadReleaseDate's second guard, and the one no assembly in this repo can reach:
        // Directory.Build.props derives the value, so a malformed stamp means the derivation itself
        // was edited. It matters because both readers of the date treat it as machine-written —
        // the version banner prints it, and FS-09 §2 writes it
        // into every report against a schema that validates the format. A lenient parse here would
        // accept a value that fails downstream, in a place with no build to fail.
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(
            () => RendlioBuild.ReadReleaseDate(new StampedAssembly("19 August 2026")));

        thrown.Message.ShouldContain("19 August 2026", Case.Sensitive, "the message has to name what it read.");
        thrown.Message.ShouldContain(RendlioBuild.ReleaseDateFormat);
    }

    [Theory]
    [InlineData("2026-8-19")]
    [InlineData("2026/08/19")]
    [InlineData("20260819")]
    [InlineData("2026-08-19T00:00:00Z")]
    [InlineData("")]
    public void No_near_miss_spelling_of_the_date_is_accepted(string stamp)
    {
        // Exact, invariant, no styles — a single-digit month, a slash, a compact form and a
        // timestamp are the four ways a hand-edited props file gets this nearly right, and each
        // would reach the report as a value FS-09 §2's schema rejects.
        Should.Throw<InvalidOperationException>(() => RendlioBuild.ReadReleaseDate(new StampedAssembly(stamp)));
    }

    [Fact]
    public void The_engine_identity_is_composed_from_the_stamp()
    {
        // One accessor, so a report and the FS-10 §3 version banner cannot disagree about which
        // build produced them.
        RendlioBuild.Engine.ReleaseDate.ShouldBe(RendlioBuild.ReleaseDate);
        RendlioBuild.Engine.Version.ShouldBe(RendlioBuild.Version);
        EngineInfo.Name.ShouldBe("Rendlio Sheets");
    }

    [Fact]
    public void The_version_is_semver_without_build_metadata()
    {
        // The commit travels on Commit, not inside Version: FS-09 §2's `engine.version` is a semver
        // string and the schema validates it as one.
        RendlioBuild.Version.ShouldNotBeNullOrWhiteSpace();
        RendlioBuild.Version.ShouldNotContain("+");
    }

    [Fact]
    public void The_commit_is_the_informational_versions_build_metadata()
    {
        string informational = typeof(RendlioBuild).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?? string.Empty;

        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        string expected = plus < 0 || plus == informational.Length - 1
            ? RendlioBuild.UnknownCommit
            : informational[(plus + 1)..];

        RendlioBuild.Commit.ShouldBe(expected);
        RendlioBuild.UnknownCommit.ShouldBe("unknown");
    }

    /// <summary>An assembly carrying one release-date stamp, whatever a build would have written.</summary>
    /// <remarks>
    /// <see cref="RendlioBuild.ReadReleaseDate"/> takes an <see cref="Assembly"/> and asks it for
    /// one attribute, so an assembly that answers is the whole fixture. The alternatives are worse:
    /// emitting a real assembly would compile one per case for a value that is read by reflection
    /// either way, and stamping <em>this</em> assembly with a malformed date would leave a
    /// deliberately broken build stamp on the output of every other test in the project.
    /// </remarks>
    /// <param name="date">The value the stamp carries.</param>
    private sealed class StampedAssembly(string date) : Assembly
    {
        private static readonly Attribute[] None = [];

        private readonly Attribute[] _stamp = [new RendlioReleaseDateAttribute(date)];

        public override AssemblyName GetName() => new("Rendlio.Report.Tests.Stamped");

        public override object[] GetCustomAttributes(Type attributeType, bool inherit) =>
            attributeType == typeof(RendlioReleaseDateAttribute) ? _stamp : None;
    }
}
