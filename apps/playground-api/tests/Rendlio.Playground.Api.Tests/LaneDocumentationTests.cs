using System.Text.Json;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The lane's own documentation, held against the running code.
/// </summary>
/// <remarks>
/// The README is the developer-facing half of FS-16 §3, and its <c>curl</c> blocks are what somebody
/// copies. Nothing else in this suite compares the two, so a renamed field or a changed code would
/// otherwise leave the README documenting a response nobody receives.
/// </remarks>
public sealed class LaneDocumentationTests
{
    [Fact]
    public void Every_setting_the_service_reads_is_documented_in_the_readme()
    {
        // A PLAY_* key that exists in code and nowhere in the README is a setting an operator
        // cannot know to set — and the kill switch in particular is an incident-response lever.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        foreach (string key in new[]
        {
            PlaygroundSettings.EnabledKey,
            PlaygroundSettings.CorsOriginsKey,
            PlaygroundSettings.SamplesBaseUrlKey,
        })
        {
            readme.ShouldContain(key, Case.Sensitive);
        }
    }

    [Fact]
    public void The_readme_documents_no_setting_the_service_does_not_read()
    {
        // The other direction: a documented PLAY_* key nobody reads is an operator setting a value
        // that does nothing.
        string[] documented = [.. LaneFiles.ReadText(LaneFiles.ReadmeRelativePath)
            .Split([' ', '\n', '`', '(', ')', ',', '=', '"', ':', '*'], StringSplitOptions.RemoveEmptyEntries)
            // "PLAY_*" — the namespace itself, written as prose — tokenises to the bare prefix.
            .Where(word => word.StartsWith("PLAY_", StringComparison.Ordinal) && word.Length > "PLAY_".Length)
            .Distinct(StringComparer.Ordinal)];

        string[] read =
        [
            PlaygroundSettings.EnabledKey,
            PlaygroundSettings.CorsOriginsKey,
            PlaygroundSettings.SamplesBaseUrlKey,
        ];

        documented.Order(StringComparer.Ordinal).ShouldBe([.. read.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void The_readmes_kill_switch_body_is_the_body_the_service_returns()
    {
        JsonElement documented = ReadmeJsonBlockContaining("\"killSwitch\"").RootElement;

        documented.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();
        documented.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(Errors.ApiErrors.TemporarilyDisabled);
        documented.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["error", "killSwitch"]);
    }

    [Fact]
    public void The_readmes_gallery_body_has_the_six_fields_the_service_serves()
    {
        JsonElement documented = ReadmeJsonBlockContaining("\"samples\"").RootElement;

        JsonElement sample = documented.GetProperty("samples").EnumerateArray().First();
        sample.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["id", "title", "description", "thumbnailUrl", "resultUrl", "reportUrl"]);
    }

    [Fact]
    public void The_readme_names_the_one_hosted_api_base()
    {
        // Suite rule: api.rendlio.com is the ONE hosted-API base, and bare URLs belong to the
        // flagship. A README that documented a per-product host would be documenting a second base.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain("https://api.rendlio.com", Case.Sensitive);
        readme.ShouldNotContain("api-playground.", Case.Insensitive);
        readme.ShouldNotContain("playground.rendlio.com", Case.Insensitive);
    }

    /// <summary>
    /// The first fenced <c>json</c> block in the README whose body contains
    /// <paramref name="marker"/>, parsed.
    /// </summary>
    private static JsonDocument ReadmeJsonBlockContaining(string marker)
    {
        string[] lines = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath).Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("```json", StringComparison.Ordinal))
            {
                continue;
            }

            int end = Array.FindIndex(lines, i + 1, line => line.StartsWith("```", StringComparison.Ordinal));
            Assert.True(end > i, "an unterminated ```json block in " + LaneFiles.ReadmeRelativePath);

            string body = string.Join('\n', lines[(i + 1)..end]);
            if (body.Contains(marker, StringComparison.Ordinal))
            {
                return JsonDocument.Parse(body);
            }

            i = end;
        }

        Assert.Fail($"no ```json block in {LaneFiles.ReadmeRelativePath} contains {marker}");
        return JsonDocument.Parse("{}");
    }
}
