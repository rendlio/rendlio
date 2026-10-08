using System.Text.RegularExpressions;
using Rendlio.Tools.GenCultures;

namespace GenCultures.Tests;

/// <summary>
/// The tool's input is a transcription of FS-02 §15.4, so the FS is the oracle: these read the
/// coverage sentence back out of the document and compare it to <see cref="CultureTargets.All"/>.
/// Without this, a §15.4 edit and the generator could disagree forever with nothing red.
/// </summary>
public sealed class CultureTargetsTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    private static readonly Regex CoverageSentence = new(
        @"Snapshot coverage \(M1\):(?<list>.*?)Others fall to rule 3\.",
        RegexOptions.Singleline,
        TimeSpan.FromSeconds(5));

    private static readonly Regex CoveragePair = new(
        @"(?<lcid>[0-9A-F]{4}) (?<tag>[a-z]{2}-[A-Z]{2})",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    [Fact]
    public void The_target_list_is_FS02_15_4s_list_pair_for_pair_and_in_its_order()
    {
        Match sentence = CoverageSentence.Match(File.ReadAllText(Path.Combine(RepoRoot.Path, Fs02)));
        sentence.Success.ShouldBeTrue($"'{Fs02}' §15.4 no longer prints a 'Snapshot coverage (M1):' sentence");

        CultureTarget[] expected =
        [
            .. CoveragePair.Matches(sentence.Groups["list"].Value)
                .Select(match => new CultureTarget(
                    Convert.ToInt32(match.Groups["lcid"].Value, 16),
                    match.Groups["tag"].Value)),
        ];

        expected.Length.ShouldBe(26);
        CultureTargets.All.ShouldBe(expected);
    }

    [Fact]
    public void The_engine_default_is_the_first_target_and_is_covered()
    {
        // §15 rule 4 makes en-US both the engine default and a snapshot row. The generator emits
        // `EngineDefault => EnUs`, which only compiles while that tag is in the list.
        CultureTargets.All[0].Bcp47.ShouldBe(CultureTargets.EngineDefaultTag);
        CultureTargets.All[0].LocaleId.ShouldBe(0x0409);
    }

    [Fact]
    public void No_two_targets_share_an_LCID_a_tag_or_a_generated_identifier()
    {
        CultureTargets.All.Select(static target => target.LocaleId).Distinct().Count().ShouldBe(26);
        CultureTargets.All.Select(static target => target.Bcp47)
            .Distinct(StringComparer.Ordinal).Count().ShouldBe(26);
        CultureTargets.All.Select(static target => CultureDataFileGenerator.Identifier(target.Bcp47))
            .Distinct(StringComparer.Ordinal).Count().ShouldBe(26);
    }
}

/// <summary>
/// Locates the repo root by walking up from the test assembly to <c>rendlio.sln</c>. Not from a
/// compile-time source path: CI's deterministic-source-path rewriting would break that.
/// </summary>
internal static class RepoRoot
{
    internal static string Path { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
