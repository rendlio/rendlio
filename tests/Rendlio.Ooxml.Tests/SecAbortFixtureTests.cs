using System.IO.Compression;
using System.Text.Json.Nodes;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two FS-12 §Fixtures rows this work item owns — <c>SEC/timeout-1m-rows</c> (§8) and
/// <c>SEC/cancel</c> (§9). Their aborts are properties of the governor and the §10 protocol, not
/// of any bytes, so <c>Rendlio.Engine.Tests.ConversionWatchdogTests</c> and
/// <c>Rendlio.Engine.Tests.HostCancellationTests</c> assert the contract. What is left here is
/// the fixtures' <em>shape</em>: FS-12's table assigns
/// one of them the generated kind and the other a committed workbook, and a fixture of the wrong
/// kind either turns the registry gate red or quietly commits a workbook nobody wanted in git.
/// </summary>
public sealed class SecAbortFixtureTests
{
    /// <summary>
    /// A literal rather than a <see cref="HostileFileFactory"/> constant, because this fixture is
    /// deliberately <em>not</em> on <see cref="HostileFileFactory.GeneratedFixtures"/> — and that
    /// absence is a decision, not an omission.
    /// </summary>
    /// <remarks>
    /// <para>Membership of that list means two things on this tree, and <c>SEC/timeout-1m-rows</c>
    /// has neither. First, <c>HostileInputs.Locate</c> produces a listed fixture's input at test
    /// run from the factory; there is no generator for a dense million-row sheet, because
    /// <see cref="HostileFileFactory.Build(string)"/> returns a whole file as a <c>byte[]</c> and
    /// that shape lands with the child that consumes it (the fixture's README says so). Second,
    /// <c>GeneratedFixtures</c> feeds <c>HostileFileFactory.All</c>, and
    /// <c>SecFixtureTests.Every_fixture_the_generator_knows_is_held_to_the_abort_contract</c>
    /// requires every entry there to carry an <c>Expectations</c> row — a W-code the guarded
    /// <em>walk</em> raises. This fixture's abort is the FS-12 §8 deadline, which happens mid
    /// conversion and which the walk never reaches, so it has no such row to give.</para>
    /// <para>The consequence is that <c>SecFixtureTests</c>'s
    /// <c>Every_generated_fixture_holds_gen_json_where_a_workbook_would_be</c> does not cover this
    /// directory, and the assertions below are what hold its shape instead. They are not redundant
    /// with that theory; deleting them as duplicates would leave the one generated-kind fixture in
    /// the tree that nothing checks.</para>
    /// </remarks>
    private const string Timeout = "SEC/timeout-1m-rows";

    [Fact]
    public void The_cancel_fixture_is_a_committed_workbook_and_not_a_generated_one()
    {
        // FS-12's Fixtures table does not mark SEC-cancel "(generated)": there is nothing hostile
        // to generate, so the bytes a reviewer read are the bytes the test runs.
        string directory = RepoPaths.Fixture(HostileFileFactory.Cancel);

        File.Exists(Path.Combine(directory, "input.xlsx")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "gen.json")).ShouldBeFalse();
        new FileInfo(Path.Combine(directory, "input.xlsx")).Length.ShouldBeLessThan(SecFixtureTests.CommittableBytes);
    }

    [Fact]
    public void The_cancel_fixture_carries_grid_for_a_layout_to_be_cancelled_in_the_middle_of()
    {
        // "Cancellation triggered mid-layout" needs a middle. A one-cell sheet would make the
        // fixture pass for the wrong reason: there would be no layout to interrupt, so a run that
        // ignored the token entirely would still finish before anyone noticed.
        string sheet = WorksheetOf(HostileFileFactory.Cancel);

        Occurrences(sheet, "<row ").ShouldBe(HostileFileFactory.CancelRows);
        Occurrences(sheet, "<c ").ShouldBe(HostileFileFactory.CancelRows * HostileFileFactory.CancelColumns);

        // And few enough rows that layout never reaches a checkpoint of its own (FS-12 §6 item 2),
        // so the token is the only thing that can stop this fixture.
        HostileFileFactory.CancelRows.ShouldBeLessThan(ResourceGovernor.RowCheckpointInterval);
    }

    [Fact]
    public void The_timeout_fixture_is_a_generated_one_and_declares_its_parameters()
    {
        // FS-12's Fixtures table marks SEC-timeout-1m-rows "(generated)", and
        // docs/FEATURE-REGISTRY-TOOLING.md §6.5 makes gen.json the file that says so — it fills
        // REG004's input slot in place of a workbook that could not be committed.
        string directory = RepoPaths.Fixture(Timeout);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "input.xlsx")).ShouldBeFalse();

        JsonObject declaration = ReadGenJson(Timeout);
        declaration["fixture"]!.GetValue<string>().ShouldBe(Timeout);
        declaration["generator"]!.GetValue<string>().ShouldBe("Rendlio.Harness.HostileFileFactory");

        // The row's own words: "Dense 1M-row sheet with --timeout 2".
        JsonNode parameters = declaration["parameters"]!;
        parameters["rows"]!.GetValue<int>().ShouldBe(1_000_000);
        parameters["columns"]!.GetValue<int>().ShouldBeGreaterThan(1);
        declaration["options"]!["timeoutSeconds"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public void The_timeout_fixture_declares_the_abort_contract_FS_12_gives_it()
    {
        // The declaration is only worth committing if it cannot drift away from the tables it
        // claims to describe: W8109 is the SecurityWarnings constant, and exit 4 is what the
        // resource-limit verdict resolves to (FS-00 §8).
        JsonObject declaration = ReadGenJson(Timeout);
        JsonNode expected = declaration["expect"]!;

        expected["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.TimeoutExceeded);
        expected["status"]!.GetValue<string>().ShouldBe("resource-limit");
        expected["exitCode"]!.GetValue<int>().ShouldBe(4);
    }

    [Fact]
    public void The_timeout_fixture_could_not_have_been_committed()
    {
        // Why the generated kind was the right call for this row, rather than a preference. The
        // sheet FS-12 asks for is a full rectangle of a million rows; priced per cell against the
        // sibling fixture the same generator shape produced, its uncompressed worksheet part is
        // three orders of magnitude past what a fixture directory may hold.
        JsonObject declaration = ReadGenJson(Timeout);
        long rows = declaration["parameters"]!["rows"]!.GetValue<int>();
        long columns = declaration["parameters"]!["columns"]!.GetValue<int>();

        long bytesPerCell = WorksheetOf(HostileFileFactory.Cancel).Length
            / (HostileFileFactory.CancelRows * HostileFileFactory.CancelColumns);

        (bytesPerCell * rows * columns).ShouldBeGreaterThan(100L * 1024 * 1024);
    }

    private static JsonObject ReadGenJson(string fixture)
    {
        using FileStream stream = File.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), "gen.json"));
        return JsonNode.Parse(stream)!.AsObject();
    }

    private static string WorksheetOf(string fixture)
    {
        using FileStream file = File.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using var reader = new StreamReader(entry);
        return reader.ReadToEnd();
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        int at = text.IndexOf(value, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
