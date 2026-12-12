using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// The lockstep <c>docs/rfc/0002-a2-product-name-vs-pinned-strings.md</c> left behind. URS Addendum
/// A2 renamed a string this repo pins normatively — compat-report <c>engine.name</c> — and the pin
/// was older than the addendum, so the two disagreed. RFC-0002 stated the conflict and asked for a
/// ruling; it was ruled <b>A0</b> on 2026-10-18 and applied at every site in one change. This class
/// pins the ruled value.
/// <para>
/// It is kept because the ruling moved these sites but did not make them agree by construction,
/// and this is the only thing in the repo joining the schema's <c>const</c> to FS-00 §2's naming row
/// and FS-09 §2's worked example. <c>Fs00PackagingIdentityTests</c>, over in
/// <c>Rendlio.Cli.Tests</c>, pins that same FS-00 row against <c>Directory.Build.props</c> and the
/// stamped assembly — a different oracle, and not this one.
/// </para>
/// <para>
/// Same arrangement as <see cref="Fs09FamilyScopeTests"/> and <see cref="RepoEncodingHygieneTests"/>
/// — a repo-oracle suite living here because <see cref="RepoPaths"/> already resolves the root and
/// because <c>dotnet test</c> is the one gate every contributor already runs. Two of the ruling's
/// sites are deliberately not pinned here, both in <c>apps/</c>: the stub's report literal and the
/// CLI-conformance suite's own copy of it (RFC-0002 §2.7 items 5 and 6). This suite scans no lane
/// tree, nor does <see cref="RepoEncodingHygieneTests"/>, and §2.7 says in terms that no engine-side
/// gate covers item 6 — its verdict comes from the Linux-only <c>apps-ci</c> lane. RFC-0002 §4's
/// stub banner is not pinned for the same reason plus a stronger one: §4 ruled that it stays.
/// </para>
/// </summary>
public sealed partial class Rfc0002ProductNamePinTests
{
    private const string Rfc = "docs/rfc/0002-a2-product-name-vs-pinned-strings.md";
    private const string Fs00 = "docs/FS/FS-00-architecture.md";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";

    /// <summary>
    /// The value the schema's <c>const</c> admits and the engine emits, as ruled (RFC-0002 §2.5's
    /// option A0). A literal rather than a read-through, so that a revert of the ruling reds here
    /// instead of quietly re-agreeing with itself at every derived site.
    /// </summary>
    private const string PinnedEngineName = "Rendlio Sheets";

    /// <summary>What a reader of any failure below needs to be told, once.</summary>
    private const string Ruling =
        "RFC-0002 asked whether Addendum A2's product display name reaches this string. It was "
        + "ruled A0 on 2026-10-18 and applied at every site in one change, so a site that "
        + "disagrees with the others is a half-applied revert rather than a rename — and the schema "
        + "`const` is a validator constraint on a published document, so moving one side alone is a "
        + "ruling on a family contract (FS-00 §14) made by commit. The ruling, the fact it turned "
        + "on, and the applied state site by site are in " + Rfc + " §6.";

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The site that made this a versioned-API question rather than a rename: <c>const</c> is a
    /// validator constraint on a document published at a <c>$id</c> URL, so rewriting it in place
    /// changed what <c>compat-report/v1</c> means without changing its version. A0 was ruled on the
    /// measured basis that no consumer holds such a document (RFC-0002 §6.1); this pin is what the
    /// ruled value is worth if that basis is ever revisited — a second in-place rewrite should have
    /// to argue with a test, not just with a reviewer.
    /// </summary>
    [Fact]
    public void The_schema_pins_the_engine_name_the_ruling_settled()
    {
        SchemaEngineNameConst().ShouldBe(PinnedEngineName, Ruling);
    }

    /// <summary>
    /// The engine side of the same pin. Read from the compiled constant rather than from the source
    /// text: <see cref="EngineInfo.Name"/> is what
    /// <see cref="CompatibilityReportSerializer"/> writes into every report, so this is the value
    /// consumers actually receive.
    /// </summary>
    [Fact]
    public void The_constant_the_serializer_emits_is_the_value_the_schema_pins()
    {
        EngineInfo.Name.ShouldBe(
            SchemaEngineNameConst(),
            "The engine emits an `engine.name` the committed schema rejects, so every report it "
            + "writes now fails validation against its own contract. " + Ruling);
    }

    /// <summary>
    /// The constant's doc comment cites two authorities — "Fixed by FS-00 §2 and by the schema's
    /// <c>const</c>" — and the two tests above pin only the second. FS-00 §2's row was A0's item 3
    /// and the one edit RFC-0002 §2.7 handed to the rename sweep rather than to the ruling, so it
    /// moved by a different hand; unpinned, it was also the one that could move alone, leaving the
    /// constant citing an authority that said something else with nothing red to say so. The ruling
    /// moved it and <em>split</em> it, the umbrella and the product now being separate rows
    /// (RFC-0002 §6.2), so the lockstep runs to <c>| Product (this engine) |</c>. Asserted against
    /// the schema's <c>const</c> rather than a fourth literal, so a change that moves both together
    /// is left to the tests above and this one fires only on the two authorities disagreeing.
    /// </summary>
    [Fact]
    public void FS_00s_naming_table_names_the_product_the_schema_pins()
    {
        Match row = NamingTableProductRow().Match(Read(Fs00));

        row.Success.ShouldBeTrue(
            $"{Fs00} §2's naming table has no `| Product (this engine) |` row, so one of the two "
            + "authorities `EngineInfo.Name` cites for its value — \"Fixed by FS-00 §2 and by the "
            + "schema's `const`\" — can no longer be read. That row is where the ruling put the "
            + "product display name when it split the old `| Product / brand |` row in two "
            + "(RFC-0002 §6.2); the umbrella row beside it is not this pin's business.");

        row.Groups["name"].Value.ShouldBe(
            SchemaEngineNameConst(),
            $"{Fs00} §2 and `schemas/compat-report.v1.schema.json` now name the product "
            + "differently, and `EngineInfo.Name` cites both as fixing it. " + Ruling);
    }

    /// <summary>
    /// FS-09 §2's worked example prints the value a third time, in prose. It is the copy most likely
    /// to be swept by a rename that leaves the schema alone, and the one nothing else reads. Read as
    /// <em>every</em> occurrence rather than the first: FS-09 has one example today, but a second one
    /// is what `diagnose` mode gets when it is written up, and a first-match read would let that
    /// second copy carry the pre-ruling value with nothing red — planted and measured, all eight
    /// facts green.
    /// </summary>
    [Fact]
    public void FS_09s_worked_example_prints_the_value_the_schema_pins()
    {
        string[] names =
        [
            .. ExampleEngineName().Matches(Read(Fs09)).Select(engine => engine.Groups["name"].Value),
        ];

        names.ShouldNotBeEmpty(
            $"{Fs09} §2's example no longer prints an `engine` object with a `name`, so the FS and "
            + "the schema can drift with nothing joining them.");

        string[] strays =
        [
            .. names.Where(name =>
                !string.Equals(name, SchemaEngineNameConst(), StringComparison.Ordinal)),
        ];

        strays.ShouldBeEmpty(
            $"{Fs09} prints {names.Length} `engine.name` value(s) and {strays.Length} of them do not "
            + "match the schema's `const`: "
            + string.Join(", ", strays.Select(stray => $"\"{stray}\"")) + ". " + Ruling);
    }

    /// <summary>Reads the schema's <c>engine.name</c> <c>const</c>.</summary>
    /// <returns>The pinned value.</returns>
    private static string SchemaEngineNameConst() =>
        Schema.RootElement
            .GetProperty("properties")
            .GetProperty("engine")
            .GetProperty("properties")
            .GetProperty("name")
            .GetProperty("const")
            .GetString()!;

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// FS-09's example lines, whose <c>engine.name</c> this reads:
    /// <c>"engine": { "name": "…", …</c>. Every occurrence is matched, not the first — see the
    /// caller. The value is elided rather than quoted: nothing asserts this comment, the caller
    /// compares each capture with the schema's <c>const</c>, and a value written out here goes
    /// stale at the next ruling with nothing red to say so — as this one had, still reading
    /// <c>"Rendlio"</c> after A0 was applied at all six sites.
    /// </summary>
    [GeneratedRegex("\"engine\":\\s*\\{\\s*\"name\":\\s*\"(?<name>[^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex ExampleEngineName();

    /// <summary>FS-00 §2's product row: <c>| Product (this engine) | **Rendlio Sheets** |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*Product \(this engine\)\s*\|\s*\*\*(?<name>[^*|]*)\*\*\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NamingTableProductRow();
}
