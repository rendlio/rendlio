using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-12 §Fixtures row <c>SEC-memory-cap</c> — "conversion with <c>--max-memory</c> set low",
/// W8110, exit 4. Its abort is a property of the governor and the §10 protocol rather than of any
/// bytes, so <c>Rendlio.Engine.Tests.MemoryCapTests</c> asserts the contract. What is left here is
/// the fixture's <em>shape</em> and its declaration: the table assigns this row the generated
/// kind, and a <c>gen.json</c> whose numbers drifted from the tables it claims to describe would
/// document an abort that nothing reproduces.
/// </summary>
/// <remarks>
/// A literal rather than a <see cref="HostileFileFactory"/> constant, for the reason
/// <see cref="SecAbortFixtureTests"/> gives for <c>SEC/timeout-1m-rows</c>: this fixture is
/// deliberately not on any of the generator's lists, because there is no generator for it yet —
/// <c>HostileFileFactory.Build</c> returns a whole file as a <c>byte[]</c> and nothing consumes a
/// produced workbook until FS-10's convert path exists. Membership would also put it on
/// <c>HostileFileFactory.All</c>, where
/// <c>SecFixtureTests.Every_fixture_the_generator_knows_is_held_to_the_abort_contract</c> requires
/// a W-code the guarded <em>walk</em> raises; this fixture's container is sound and its refusal
/// comes from the option, so it has no such row to give.
/// </remarks>
public sealed class MemoryCapFixtureTests
{
    private const string MemoryCap = "SEC/memory-cap";

    /// <summary>The sibling built by the same <c>dense-rows</c> shape, at a size git can hold.</summary>
    private const string DenseSibling = "SEC/cancel";

    [Fact]
    public void The_fixture_is_a_generated_one_and_declares_its_parameters()
    {
        // FS-12's Fixtures table marks SEC-memory-cap "(generated)", and
        // docs/FEATURE-REGISTRY-TOOLING.md §6.5 makes gen.json the file that says so — it fills
        // REG004's input slot in place of a workbook that is not committed.
        string directory = RepoPaths.Fixture(MemoryCap);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "input.xlsx")).ShouldBeFalse();

        JsonObject declaration = ReadGenJson();
        declaration["fixture"]!.GetValue<string>().ShouldBe(MemoryCap);
        declaration["generator"]!.GetValue<string>().ShouldBe("Rendlio.Harness.HostileFileFactory");

        // The same shape SEC/timeout-1m-rows names, so one generator case serves both rows.
        declaration["shape"]!.GetValue<string>().ShouldBe("dense-rows");
        JsonNode parameters = declaration["parameters"]!;
        parameters["rows"]!.GetValue<int>().ShouldBe(10_000);
        parameters["columns"]!.GetValue<int>().ShouldBe(10);
        parameters["columns"]!.GetValue<int>().ShouldBeLessThanOrEqualTo(HostileFileFactory.MaxDenseColumns);
        parameters["cellType"]!.GetValue<string>().ShouldBe("inlineStr");
    }

    [Fact]
    public void The_declared_cap_is_the_same_number_in_both_spellings()
    {
        // FS-12's row says "--max-memory set low" and §5's row is RENDLIO_MAX_MEMORY, and the two
        // do not count in the same unit: the flag is megabytes (FS-10 §2), the variable is bytes.
        // Declaring both is what lets a reviewer read the fixture without doing the arithmetic —
        // and it is only safe while the arithmetic is asserted.
        JsonNode options = ReadGenJson()["options"]!;
        long megabytes = options["maxMemoryMegabytes"]!.GetValue<long>();
        long bytes = options["maxMemoryBytes"]!.GetValue<long>();

        (megabytes * ResourceLimits.BytesPerMegabyte).ShouldBe(bytes);

        // And the number the product actually resolves, through the route an operator uses.
        ResourceLimits.Defaults
            .WithMaxMemoryFlag(megabytes.ToString(CultureInfo.InvariantCulture))
            .MaxMemoryBytes
            .ShouldBe(bytes);
        ResourceLimits.FromEnvironment(name => name == "RENDLIO_MAX_MEMORY"
                ? bytes.ToString(CultureInfo.InvariantCulture)
                : null)
            .MaxMemoryBytes
            .ShouldBe(bytes);
    }

    [Fact]
    public void The_declared_cap_is_below_the_working_set_of_the_process_reading_it()
    {
        // The fixture's central claim, and the reason its cap is one megabyte rather than a
        // realistic number: FS-12 §7 item 1 samples Environment.WorkingSet, so a cap under the
        // working set of *this* process is under the working set of any process that could host
        // the engine. If that ever stopped being true the fixture would describe an abort that
        // does not happen, and the engine tests that trip on the same number would go quiet.
        //
        // Reading ambient memory is a test's privilege: FS-12 §13's RENDLIO001/002 scope the ban
        // to src/Rendlio.*, and the point here is precisely to compare against the machine.
        ReadGenJson()["options"]!["maxMemoryBytes"]!.GetValue<long>()
            .ShouldBeLessThan(Environment.WorkingSet);
    }

    [Fact]
    public void The_fixture_declares_the_abort_contract_FS_12_gives_it()
    {
        // W8110 is the SecurityWarnings constant and exit 4 is what the resource-limit verdict
        // resolves to (FS-00 §8) — neither restated as a literal, so the declaration cannot drift
        // away from the tables it describes.
        JsonNode expected = ReadGenJson()["expect"]!;

        expected["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.MemoryCapExceeded);
        expected["status"]!.GetValue<string>().ShouldBe("resource-limit");
        expected["exitCode"]!.GetValue<int>().ShouldBe(ReportStatus.ResourceLimit.ToExitCode());

        // The same code the registry raises for this row, so the fixture and the enforcement
        // point cannot name two different warnings.
        ResourceLimitRegistry.For(LimitKind.Memory).WarningCode.ShouldBe(SecurityWarnings.MemoryCapExceeded);
    }

    [Fact]
    public void The_grid_reaches_the_row_checkpoint_cadence()
    {
        // "Measured during the parse" is the difference between this fixture and a one-cell
        // workbook that trips at the stage boundary before any work: FS-12 §6 item 2 checkpoints
        // every 1,000 rows, and the grid has to be past that for the row to mean what it says.
        // SEC/cancel makes the mirror-image assertion — it stays *under* the cadence, so nothing
        // but the host's token can stop it.
        ReadGenJson()["parameters"]!["rows"]!.GetValue<int>()
            .ShouldBeGreaterThan(ResourceGovernor.RowCheckpointInterval);
    }

    [Fact]
    public void The_fixture_could_not_have_been_committed()
    {
        // Why the generated kind is the right call for this row rather than a preference, priced
        // against the sibling the same shape produces at a committable size. SecFixtureTests draws
        // the line at 200 KB; this grid is past it before compression is even considered.
        JsonNode parameters = ReadGenJson()["parameters"]!;
        long cells = (long)parameters["rows"]!.GetValue<int>() * parameters["columns"]!.GetValue<int>();

        // The entry's uncompressed length, not the character count of its text: the part is ASCII
        // today so the two agree, but an identifier that says "bytes" should be measuring them
        // (review round 1). This is also the number the fixture README quotes — 52.8 B/cell.
        long bytesPerCell = WorksheetBytesOf(DenseSibling)
            / (HostileFileFactory.CancelRows * HostileFileFactory.CancelColumns);

        (bytesPerCell * cells).ShouldBeGreaterThan(SecFixtureTests.CommittableBytes);
    }

    private static JsonObject ReadGenJson()
    {
        using FileStream stream = File.OpenRead(Path.Combine(RepoPaths.Fixture(MemoryCap), "gen.json"));
        return JsonNode.Parse(stream)!.AsObject();
    }

    /// <summary>The uncompressed size of a committed fixture's worksheet part, in bytes.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The byte count the central directory records for the part.</returns>
    private static long WorksheetBytesOf(string fixture)
    {
        using FileStream file = File.OpenRead(RepoPaths.FixtureInput(fixture));
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        return archive.GetEntry("xl/worksheets/sheet1.xml")!.Length;
    }
}
