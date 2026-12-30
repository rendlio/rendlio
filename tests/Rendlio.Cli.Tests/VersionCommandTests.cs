using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>rendlio sheets version</c> and its <c>--json</c> variant — FS-10 §3's third bullet.
/// </summary>
public sealed class VersionCommandTests
{
    private static readonly int Ok = ReportStatus.Success.ToExitCode();
    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();

    [Fact]
    public void The_command_prints_the_banner_then_the_two_versions_FS10_section_3_names()
    {
        var run = CliRun.Of("sheets", "version");

        run.ExitCode.ShouldBe(Ok);

        string[] lines = [.. run.Diagnostics.Split('\n', StringSplitOptions.RemoveEmptyEntries)];
        lines.ShouldBe(
        [
            VersionBanner.Line,
            $"{VersionBanner.IrVersionKey}: {IrJson.IrVersionWithLinks}",
            $"{VersionBanner.ReportSchemaVersionKey}: {CompatibilityReport.SchemaVersion}",
        ]);
    }

    [Fact]
    public void FS10_section_3_names_the_two_version_fields_and_the_json_variant()
    {
        string section = CliTestPaths.Fs10Section(3);

        section.ShouldContain($"`{VersionBanner.IrVersionKey}`", Case.Sensitive);
        section.ShouldContain($"`{VersionBanner.ReportSchemaVersionKey}`", Case.Sensitive);
        section.ShouldContain($"`{CliGrammar.JsonOption}` variant", Case.Sensitive);
    }

    [Fact]
    public void The_json_variant_is_one_object_carrying_the_same_six_facts()
    {
        var run = CliRun.Of("sheets", "version", CliGrammar.JsonOption);

        run.ExitCode.ShouldBe(Ok);

        using var document = JsonDocument.Parse(run.Diagnostics);
        JsonElement root = document.RootElement;

        root.GetProperty(VersionBanner.NameKey).GetString().ShouldBe(EngineInfo.Name);
        root.GetProperty(VersionBanner.VersionKey).GetString().ShouldBe(RendlioBuild.Version);
        root.GetProperty(VersionBanner.ReleaseDateKey).GetString().ShouldBe(RendlioBuild.ReleaseDate);
        root.GetProperty(VersionBanner.CommitKey).GetString().ShouldBe(RendlioBuild.Commit);
        root.GetProperty(VersionBanner.IrVersionKey).GetString().ShouldBe(IrJson.IrVersionWithLinks);
        root.GetProperty(VersionBanner.ReportSchemaVersionKey).GetString()
            .ShouldBe(CompatibilityReport.SchemaVersion);
    }

    [Fact]
    public void The_json_objects_keys_are_ordinal_ascending_and_it_is_flat()
    {
        // FS-10 §7.1 rule 1 is this repo's rule for canonical JSON, and §3 does not spell the
        // object — so the key order is derived rather than chosen. Flat, because a nested `engine`
        // block belongs to the FS-09 report envelope and this is not one.
        using var document = JsonDocument.Parse(VersionBanner.Json());

        string[] keys = [.. document.RootElement.EnumerateObject().Select(static field => field.Name)];

        keys.ShouldBe([.. keys.Order(StringComparer.Ordinal)]);
        keys.Length.ShouldBe(6);

        foreach (JsonProperty field in document.RootElement.EnumerateObject())
        {
            field.Value.ValueKind.ShouldBe(JsonValueKind.String, field.Name);
        }
    }

    [Fact]
    public void The_json_variant_carries_the_same_three_components_as_the_banner()
    {
        // §3 says the banner is `<semver> (<release-date>, <commit>)`, so a `--json` object that
        // disagreed with it would make the two shapes describe different builds.
        using var document = JsonDocument.Parse(VersionBanner.Json());
        JsonElement root = document.RootElement;

        VersionBanner.Line.ShouldBe(
            $"{root.GetProperty(VersionBanner.NameKey).GetString()} "
            + $"{root.GetProperty(VersionBanner.VersionKey).GetString()} "
            + $"({root.GetProperty(VersionBanner.ReleaseDateKey).GetString()}, "
            + $"{root.GetProperty(VersionBanner.CommitKey).GetString()})");
    }

    [Fact]
    public void The_json_output_is_ascii_so_it_survives_both_consoles()
    {
        // The encoder escapes every non-ASCII character as \uXXXX, which is what lets the FS-10 §1
        // stream (stderr, FS-10 OPEN-6) carry it unchanged on Windows and on Linux.
        VersionBanner.Json().ShouldAllBe(static character => character <= 0x7F);
    }

    [Fact]
    public void An_argument_is_refused_and_an_unknown_option_is_named()
    {
        var argument = CliRun.Of("sheets", "version", "now");
        argument.ExitCode.ShouldBe(InvalidUsage);
        argument.Diagnostics.ShouldContain("unexpected argument 'now'");

        var option = CliRun.Of("sheets", "version", "--jsonn");
        option.ExitCode.ShouldBe(InvalidUsage);
        option.Diagnostics.ShouldContain("unknown option '--jsonn'");
    }

    [Fact]
    public void The_top_level_flag_still_prints_the_banner_line_alone()
    {
        // FS-10 §1 keeps exactly one thing valid without the product segment, and §3 gives it the
        // banner line — not the command's two extra rows.
        CliRun.Of("--version").Diagnostics.Trim().ShouldBe(VersionBanner.Line);
    }
}
