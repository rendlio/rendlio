using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The build half of the release-date stamp (<c>Directory.Build.props</c>): that
/// <c>$(RendlioReleaseDate)</c> really is
/// derived from <c>SOURCE_DATE_EPOCH</c>, that it really falls back to the epoch when the variable is
/// unset, and that both stamps are still applied.
/// <para>
/// <c>ReleaseDateStampTests</c> asserts the value a compiled assembly carries, which is the half that
/// matters at run time — but it can only see the value <em>this</em> build produced. It would pass
/// unchanged on a repo whose derivation had been replaced by the literal <c>1970-01-01</c>, and that
/// is precisely the regression that matters: the version banner and every compat report carry this
/// date, so a release build stuck at the epoch would tell every reader it was built in 1970. The only
/// way to see the derivation is to evaluate it with the variable set, which is what these tests do.
/// </para>
/// </summary>
public sealed class ReleaseDateStampPlumbingTests
{
    /// <summary>The property <c>Directory.Build.props</c> derives and both stamps read.</summary>
    private const string Property = "RendlioReleaseDate";

    /// <summary>
    /// The project that applies the strongly-typed attribute — the one project that can, because the
    /// attribute type is declared in it and FS-00 §4 makes it a leaf with no project references.
    /// </summary>
    private const string StampedProject = "src/Rendlio.Report/Rendlio.Report.csproj";

    /// <summary>
    /// The attribute the release-date stamp names, fully qualified as an <c>AssemblyAttribute</c> item has
    /// to name it.
    /// </summary>
    private const string AttributeType = "Rendlio.Report.RendlioReleaseDateAttribute";

    /// <summary>
    /// <c>SOURCE_DATE_EPOCH</c> and the date it has to give. Written out rather than computed, so the test is
    /// not a second copy of the derivation.
    /// </summary>
    private static readonly (string Epoch, string Date)[] DerivedDates =
    [
        // Midnight, and one second before the next midnight: the day is cut off, not rounded.
        ("1787097600", "2026-08-19"),
        ("1787183999", "2026-08-19"),

        // Midday on the epoch itself: a set value takes the derived branch, and lands on the same date as the
        // fallback.
        ("43200", "1970-01-01"),

        // A leap day.
        ("951782400", "2000-02-29"),

        // Empty is the same as absent, on Windows at least, and must not reach FromUnixTimeSeconds.
        ("", Rendlio.Report.RendlioBuild.DevelopmentReleaseDate),
    ];

    [Fact]
    public void The_release_date_is_derived_from_SOURCE_DATE_EPOCH()
    {
        // One MSBuild for all of them. The probe imports the file that holds the derivation, and is evaluated
        // once for each value.
        string folder = Directory.CreateTempSubdirectory("rendlio-release-date").FullName;
        try
        {
            string props = Path.Combine(CliTestPaths.Root, "Directory.Build.props");
            string probe = Path.Combine(folder, "probe.proj");
            File.WriteAllText(probe, $"""
                <Project>
                  <Import Project="{props}" />
                  <Target Name="Say">
                    <Message Importance="high" Text="[$(SOURCE_DATE_EPOCH)]=[$({Property})]" />
                  </Target>
                </Project>
                """);
            string calls = string.Concat(DerivedDates.Select(row =>
                $"""<MSBuild Projects="probe.proj" Targets="Say" Properties="SOURCE_DATE_EPOCH={row.Epoch}" />"""));
            string all = Path.Combine(folder, "all.proj");
            File.WriteAllText(all, $"""<Project><Target Name="All">{calls}<MSBuild Projects="probe.proj" Targets="Say" /></Target></Project>""");

            string output = NestedMsbuild.Run(NestedMsbuild.Command(all, "-t:All", "-nologo", "-v:minimal"));

            foreach ((string epoch, string date) in DerivedDates)
            {
                output.ShouldContain($"[{epoch}]=[{date}]");
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_repo_wide_metadata_stamp_is_still_applied_to_every_assembly()
    {
        var props = XDocument.Load(Path.Combine(CliTestPaths.Root, "Directory.Build.props"));

        XElement[] stamps =
        [
            .. props.Descendants()
                .Where(static element =>
                    string.Equals(element.Name.LocalName, "AssemblyMetadata", StringComparison.Ordinal)
                    && string.Equals(
                        element.Attribute("Include")?.Value,
                        Property,
                        StringComparison.Ordinal)),
        ];

        stamps.Length.ShouldBe(
            1,
            "Directory.Build.props carries the release-date stamp's \"every release assembly\" half as one "
            + $"AssemblyMetadata item named {Property}. It is what the fourteen assemblies that "
            + "cannot reference Rendlio.Report are stamped with.");

        stamps[0].Attribute("Value")?.Value.ShouldBe(
            $"$({Property})",
            "the metadata stamp has to read the derived property, not a literal.");
    }

    [Fact]
    public void The_strongly_typed_attribute_is_applied_from_the_same_property()
    {
        var project = XDocument.Load(Path.Combine(
            CliTestPaths.Root,
            StampedProject.Replace('/', Path.DirectorySeparatorChar)));

        XElement[] attributes =
        [
            .. project.Descendants()
                .Where(static element =>
                    string.Equals(element.Name.LocalName, "AssemblyAttribute", StringComparison.Ordinal)
                    && string.Equals(
                        element.Attribute("Include")?.Value,
                        AttributeType,
                        StringComparison.Ordinal)),
        ];

        attributes.Length.ShouldBe(
            1,
            $"{StampedProject} applies the strongly-typed release-date stamp. Without it "
            + "RendlioBuild.ReleaseDate throws and no report can be written.");

        attributes[0].Elements()
            .First(static element => string.Equals(element.Name.LocalName, "_Parameter1", StringComparison.Ordinal))
            .Value
            .ShouldBe(
                $"$({Property})",
                "both stamps read one property, or the diagnostic stamp and the licence-gating one "
                + "can disagree about which build this is.");
    }
}
