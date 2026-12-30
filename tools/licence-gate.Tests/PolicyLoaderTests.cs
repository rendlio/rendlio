using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// DEP001/DEP002 — the policy file is the gate's only configuration, so a file the tool
/// half-understands must fail loudly rather than default quietly.
/// </summary>
public sealed class PolicyLoaderTests
{
    [Fact]
    public void A_minimal_valid_policy_loads()
    {
        PolicyLoader.Result result = PolicyLoader.Parse(Minimal());

        result.Findings.ShouldBeEmpty();
        DependencyPolicy policy = result.Policy.ShouldNotBeNull();
        policy.AllowedLicences.ShouldBe(["MIT"]);
        policy.Packages.Count.ShouldBe(1);
        policy.Packages[0].Restriction.ShouldBe(Restriction.None);
    }

    [Fact]
    public void Invalid_json_is_unreadable_not_merely_invalid()
    {
        PolicyLoader.Result result = PolicyLoader.Parse("{ not json");

        result.Policy.ShouldBeNull();
        result.Unreadable.ShouldBeTrue();
        result.Findings[0].Code.ShouldBe("DEP002");
    }

    [Fact]
    public void An_unsupported_version_is_rejected()
    {
        Codes(Minimal(version: "2")).ShouldBe(["DEP002"]);
        Codes(Minimal(version: "\"one\"")).ShouldBe(["DEP002"]);
    }

    [Fact]
    public void An_unknown_root_field_is_rejected()
    {
        string json = Minimal().Replace("\"version\": 1", "\"version\": 1, \"allowLicenses\": []", StringComparison.Ordinal);

        Findings(json).ShouldContain(finding => finding.Text.Contains("unknown field 'allowLicenses'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("licence")]
    [InlineData("evidence")]
    [InlineData("restriction")]
    public void A_package_entry_missing_a_mandatory_field_is_rejected(string field)
    {
        string json = Minimal().Replace($"\"{field}\":", "\"why\":", StringComparison.Ordinal);

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains($"missing or empty required field '{field}'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_unknown_restriction_token_is_rejected()
    {
        string json = Minimal(restriction: "src-only");

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("restriction 'src-only' is not one of none, not-in-src, projects-only", StringComparison.Ordinal));
    }

    [Fact]
    public void Projects_only_without_a_project_list_is_rejected()
    {
        string json = Minimal(restriction: "projects-only");

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("requires a non-empty 'projects' list", StringComparison.Ordinal));
    }

    [Fact]
    public void A_project_list_without_projects_only_is_rejected()
    {
        string json = Minimal(extraPackageFields: ", \"projects\": [\"tests/Rendlio.Harness\"]");

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("'projects' is only meaningful with restriction projects-only", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_package_ids_are_rejected_case_insensitively()
    {
        string json = Minimal(extraPackages: Package("contoso.one"));

        Findings(json).ShouldContain(finding => finding.Text.Contains("twice", StringComparison.Ordinal));
    }

    [Fact]
    public void Out_of_order_package_ids_are_rejected()
    {
        string json = Minimal(extraPackages: Package("Alpha.Package"));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("is out of order (must precede 'Contoso.One')", StringComparison.Ordinal));
    }

    [Fact]
    public void A_ci_only_tool_without_patterns_is_rejected()
    {
        string json = Minimal(tools: """
            { "id": "veraPDF", "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5" }
            """);

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("ciOnlyTools 'veraPDF': missing or empty required field 'patterns'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_unreadable_policy_file_reports_DEP001()
    {
        using var repo = TestRepo.Create();
        Directory.CreateDirectory(repo.Absolute(Message.PolicyRelativePath));

        PolicyLoader.Result result = PolicyLoader.Load(repo.Root);

        result.Policy.ShouldBeNull();
        result.Unreadable.ShouldBeTrue();
        result.Findings[0].Code.ShouldBe("DEP001");
    }

    private static string[] Codes(string json) => [.. PolicyLoader.Parse(json).Findings.Select(finding => finding.Code)];

    private static IReadOnlyList<Finding> Findings(string json)
    {
        PolicyLoader.Result result = PolicyLoader.Parse(json);
        result.Policy.ShouldBeNull();
        return result.Findings;
    }

    private static string Package(string id) => $$"""
        ,
            {
              "id": "{{id}}",
              "licence": "MIT",
              "evidence": "test fixture evidence",
              "restriction": "none"
            }
        """;

    private static string Minimal(
        string version = "1",
        string restriction = "none",
        string extraPackageFields = "",
        string extraPackages = "",
        string? tools = null,
        string vendored = "") => $$"""
        {
          "version": {{version}},
          "allowedLicences": ["MIT"],
          "bannedLicencePatterns": ["GPL-*"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [{{tools ?? """
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
            """}}],
          "vendoredAssets": [{{vendored}}],
          "nativeComponents": [],
          "packagedNatives": [],
          "packages": [
            {
              "id": "Contoso.One",
              "licence": "MIT",
              "evidence": "test fixture evidence",
              "restriction": "{{restriction}}"{{extraPackageFields}}
            }{{extraPackages}}
          ]
        }
        """;
}
