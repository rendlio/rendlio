using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// Same binary in, same gallery out — and the one member that cannot keep that promise, named.
/// </summary>
/// <remarks>
/// <para>The acceptance criterion is byte-identical output across runs for a fixed binary, and the
/// reason it matters is not tidiness: the gallery is uploaded to a public-read container with
/// long-lived cache headers, so a release that rewrote every asset for no reason would invalidate
/// every cached copy and re-transfer the lot. It is also the only way to tell "the engine changed"
/// from "the pipeline is noisy".</para>
/// <para>Two <em>separate</em> output directories, so "identical" cannot be an overwrite that never
/// happened.</para>
/// </remarks>
public sealed class DeterminismTests
{
    [Fact]
    public void A_second_run_writes_the_same_documents_pdfs_and_thumbnails()
    {
        using var scratch = ScratchDirectory.For("determinism");

        string first = Generate(scratch.Child("first"));
        string second = Generate(scratch.Child("second"));

        string[] relative = [.. Relative(first)];
        relative.ShouldBe([.. Relative(second)], "the two runs wrote different sets of files");

        // Self-check, and a LOWER bound rather than a count: an empty tree compares equal to an
        // empty tree, so the row needs a floor — but the number of thumbnails is a fact about the
        // binary and the workbook, not about determinism. Since RE-1037 C3's `--pages` is clamped
        // to the page count the C1 report gives (`Invocations.ThumbnailPages`), so a single-page
        // sample rendered by an engine that honours its page setup is asked for one page and
        // yields one thumbnail — three only where the document has three. Pinning three here would
        // red this row on the real leg for a reason that says nothing about determinism. Three
        // files per sample are certain: out.pdf, report.json and at least one thumbnail, plus the
        // two documents.
        relative.Length.ShouldBeGreaterThanOrEqualTo(
            (SampleSet.All.Count * 3) + 2,
            "a run writes out.pdf, report.json and at least one thumbnail per sample plus two "
            + "documents: " + string.Join(", ", relative));

        List<string> differing = [];
        foreach (string path in relative)
        {
            if (Sha256(Path.Combine(first, path)) != Sha256(Path.Combine(second, path)))
            {
                differing.Add(path.Replace(Path.DirectorySeparatorChar, '/'));
            }
        }

        // Nothing outside the reports may differ. FS-09 makes `timings` a wall-clock measurement
        // and the schema makes it required, so a byte-identical report is not a promise the CLI
        // contract can keep — and rewriting one to a constant is not available either, because the
        // report is served verbatim.
        //
        // A SUBSET, not the set: two runs often produce the same `totalMs` for a sample and that
        // report then matches byte-for-byte. Requiring all three to differ would be asserting the
        // binary's timing jitter, which is not a contract and is measurably flaky — observed on
        // this stub with one of three reports differing. What IS asserted is the direction that
        // matters: a file outside the exception fails the row.
        string[] excepted = [.. SampleSet.All.Select(sample => sample.Id + "/report.json")];
        string[] unexpected = [.. differing.Except(excepted, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        unexpected.ShouldBeEmpty(
            "two runs over one binary disagreed somewhere other than a report. --deterministic is "
            + "on both convert invocations (FS-00 §3 R4), so a difference is a clock, a random "
            + "source or an unordered collection reaching the output.");
    }

    [Fact]
    public void The_reports_differ_in_nothing_but_their_timings()
    {
        // The other half of the row above, and the one that makes its exception honest: `timings`
        // is excepted because it is wall-clock, so everything ELSE in the report must still be
        // identical. A version stamp, a re-ordered warnings array or a re-measured page count would
        // otherwise sit inside the exception unnoticed.
        using var scratch = ScratchDirectory.For("determinism-reports");

        string first = Generate(scratch.Child("first"));
        string second = Generate(scratch.Child("second"));

        foreach (SampleSet.Sample sample in SampleSet.All)
        {
            string name = sample.Id + "/report.json";
            JsonNode a = WithoutTimings(Path.Combine(first, sample.Id, "report.json"));
            JsonNode b = WithoutTimings(Path.Combine(second, sample.Id, "report.json"));

            b.ToJsonString().ShouldBe(a.ToJsonString(), name + " differs outside timings");
        }
    }

    [Fact]
    public void The_timings_are_the_only_thing_this_suite_lets_vary()
    {
        // A guard on the guard. If the schema ever grew a second wall-clock member, the exception
        // above would silently widen to cover it — so the shape of the exception is pinned to the
        // schema itself: `timings` is the only member of a report whose value is a measurement of
        // the run rather than of the input.
        using var schema = JsonDocument.Parse(File.ReadAllBytes(LaneFiles.ReportSchema));

        JsonElement timings = schema.RootElement.GetProperty("properties").GetProperty("timings");

        timings.GetProperty("required").EnumerateArray().Select(name => name.GetString()).ShouldBe(
            ["parseMs", "layoutMs", "renderMs", "totalMs"],
            "the report's timings object changed shape; re-read whether the determinism exception "
            + "in this file still covers exactly what cannot be deterministic.");
    }

    private static string Generate(string output)
    {
        SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                CliKinds.Parse(LaneFiles.CliKind),
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                output,
                new Uri(GeneratedGallery.AssetBase)),
            TextWriter.Null);

        return output;
    }

    private static IEnumerable<string> Relative(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal);

    private static string Sha256(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private static JsonNode WithoutTimings(string path)
    {
        JsonNode node = JsonNode.Parse(File.ReadAllBytes(path)).ShouldNotBeNull();
        node.AsObject().Remove("timings");
        return node;
    }
}
