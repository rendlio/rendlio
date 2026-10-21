using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// The tripwire <c>docs/rfc/0002-a2-product-name-vs-pinned-strings.md</c> asks for. URS Addendum A2
/// renames two strings this repo pins normatively — compat-report <c>engine.name</c> and FS-15 §9's
/// evaluation watermark text — and the pins are older than the addendum, so the two disagree today.
/// RFC-0002 states the conflict and asks for a ruling; FS-09 OPEN-5 and FS-15 §17 OPEN-7 register
/// it. Nothing in this suite takes a side.
/// <para>
/// What it does is stop the question from being answered by accident, in either direction. Apply
/// the rename to any pinned site without the ruling and this reds, naming the RFC rather than
/// leaving the next reader to work out why a one-word edit broke a schema test. Apply the ruling
/// <em>with</em> the ruling and it reds too — deliberately: RFC-0002 §5 lists retiring this class
/// among the day-of edits, and a test that has to be touched anyway is a cheaper reminder than a
/// document nobody re-reads.
/// </para>
/// <para>
/// Same arrangement as <see cref="Fs09FamilyScopeTests"/> and <see cref="RepoEncodingHygieneTests"/>
/// — a repo-oracle suite living here because <see cref="RepoPaths"/> already resolves the root and
/// because <c>dotnet test</c> is the one gate every contributor already runs. RFC-0002 §4's third
/// site, the stub's placeholder banner in <c>apps/stub-cli</c>, is deliberately not pinned here: it
/// is the apps lane's file, this suite scans no lane tree (nor does
/// <see cref="RepoEncodingHygieneTests"/>), and §4 recommends leaving that banner alone anyway.
/// </para>
/// </summary>
public sealed partial class Rfc0002ProductNamePinTests
{
    private const string Rfc = "docs/rfc/0002-a2-product-name-vs-pinned-strings.md";
    private const string Fs00 = "docs/FS/FS-00-architecture.md";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>
    /// The value the schema's <c>const</c> admits and the engine emits. Not a preference — the
    /// committed state RFC-0002 quotes, which is what makes the quotations checkable.
    /// </summary>
    private const string PinnedEngineName = "Rendlio";

    /// <summary>FS-15 §9 item 1's watermark string, em dash U+2014 — one occurrence in the repo.</summary>
    private const string PinnedWatermarkText = "Rendlio Evaluation — rendlio.com";

    /// <summary>What a reader of any failure below needs to be told, once.</summary>
    private const string Ruling =
        "Addendum A2 renames this string and the repo pins it, so moving one side is a ruling on a "
        + "family contract (FS-00 §14) made by commit. If the ruling has landed, apply RFC-0002 §5 "
        + "whole — every site in one change, both Open rows struck, this class deleted or "
        + "re-pointed. If it has not, revert the edit that reached this line: " + Rfc;

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The site that makes this a versioned-API question rather than a rename: <c>const</c> is a
    /// validator constraint on a document published at a <c>$id</c> URL, so rewriting it in place
    /// changes what <c>compat-report/v1</c> means without changing its version.
    /// </summary>
    [Fact]
    public void The_schema_still_pins_the_engine_name_RFC_0002_quotes()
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
    /// <c>const</c>" — and the two tests above pin only the second. RFC-0002 §2.7 item 3 lists
    /// FS-00 §2's <c>| Product / brand |</c> row among A0's six edits and hands it to the rename
    /// sweep rather than to the ruling, so it is the one A0 site that moves by a different hand —
    /// and, unpinned, the one that can move alone: the constant would then cite an authority saying
    /// something else, with nothing red to say so. Asserted against the schema's <c>const</c>
    /// rather than a fourth literal, so a change that moves both together is left to the two tests
    /// above to catch and this one fires only on the two authorities disagreeing.
    /// </summary>
    [Fact]
    public void FS_00s_naming_table_names_the_product_the_schema_pins()
    {
        Match row = NamingTableProductRow().Match(Read(Fs00));

        row.Success.ShouldBeTrue(
            $"{Fs00} §2's naming table has no `| Product / brand |` row, so one of the two "
            + "authorities `EngineInfo.Name` cites for its value — \"Fixed by FS-00 §2 and by the "
            + "schema's `const`\" — can no longer be read. RFC-0002 §2.7 item 3 expects that row "
            + "to be where the rename sweep moves the product name.");

        row.Groups["name"].Value.ShouldBe(
            SchemaEngineNameConst(),
            $"{Fs00} §2 and `schemas/compat-report.v1.schema.json` now name the product "
            + "differently, and `EngineInfo.Name` cites both as fixing it. " + Ruling);
    }

    /// <summary>
    /// FS-09 §2's worked example prints the value a third time, in prose. It is the copy most likely
    /// to be swept by a rename that leaves the schema alone, and the one nothing else reads.
    /// </summary>
    [Fact]
    public void FS_09s_worked_example_prints_the_value_the_schema_pins()
    {
        Match engine = ExampleEngineName().Match(Read(Fs09));

        engine.Success.ShouldBeTrue(
            $"{Fs09} §2's example no longer prints an `engine` object with a `name`, so the FS and "
            + "the schema can drift with nothing joining them.");
        engine.Groups["name"].Value.ShouldBe(SchemaEngineNameConst(), Ruling);
    }

    /// <summary>
    /// The second instance, on a rendered string. Nothing implements FS-15 §9 yet, which is exactly
    /// why RFC-0002 §3.3 puts a deadline on the ruling: §17 OPEN-5 freezes a golden whose every
    /// coordinate is a function of this text, and after that a change costs a regold.
    /// </summary>
    [Fact]
    public void FS_15_still_pins_the_watermark_text_RFC_0002_quotes()
    {
        const string Pin = "Text: exactly `" + PinnedWatermarkText + "`";
        const string Register = "| OPEN-7 |";

        string[] carriers =
        [
            .. Read(Fs15)
                .Split('\n')
                .Where(line => line.Contains(PinnedWatermarkText, StringComparison.Ordinal)),
        ];

        carriers.Count(line => line.Contains(Pin, StringComparison.Ordinal)).ShouldBe(1, Ruling);

        string[] strays =
        [
            .. carriers.Where(line =>
                !line.Contains(Pin, StringComparison.Ordinal)
                && !line.StartsWith(Register, StringComparison.Ordinal)),
        ];

        strays.ShouldBeEmpty(
            $"{Fs15} states the watermark text somewhere other than §9's pin and OPEN-7's "
            + "quotation of it. RFC-0002 §3.4's day-of edit is one line because there is one line; "
            + "a third copy is a third thing to forget.");
    }

    /// <summary>
    /// Both registers point here, and here is a file. An Open row whose citation dangles is worse
    /// than no row: it reads as though the question were tracked.
    /// </summary>
    [Fact]
    public void Both_open_rows_cite_the_RFC_and_the_RFC_is_there()
    {
        File.Exists(Path.Combine(RepoPaths.Root, Rfc.Replace('/', Path.DirectorySeparatorChar)))
            .ShouldBeTrue(
                $"FS-09 OPEN-5 and FS-15 §17 OPEN-7 both cite '{Rfc}' and there is no such file. "
                + "Either the RFC moved and both rows need the new path, or it was retired and the "
                + "rows are stale — a resolved row says so in FS-15 §17's OPEN-1 style.");

        OpenRow(Fs09, "OPEN-5").ShouldContain(Rfc, Case.Sensitive);
        OpenRow(Fs15, "OPEN-7").ShouldContain(Rfc, Case.Sensitive);
    }

    /// <summary>
    /// The RFC's own quotations, pinned to the thing quoted. Its argument is priced against exact
    /// committed values, so a document that quotes them wrongly is worse than silence — it would be
    /// ruled on as written.
    /// </summary>
    [Fact]
    public void The_RFC_still_quotes_both_values_it_asks_about()
    {
        // The §2.1 and §3.1 slices, not the whole file: §2.7 writes out the day-of edit and so
        // carries the *proposed* value too. Read whole, this could not tell "the RFC quotes what is
        // committed" from "the RFC mentions the rename somewhere", which is every word of it.
        RfcSection("### 2.1 ", "### 2.2 ").ShouldContain(
            $"\"const\": \"{SchemaEngineNameConst()}\"",
            Case.Sensitive,
            "RFC-0002 §2.1 no longer quotes the schema's `const` as the schema writes it, so the "
            + "document a ruling would be made from misstates what is committed.");

        RfcSection("### 3.1 ", "### 3.2 ").ShouldContain(
            PinnedWatermarkText,
            Case.Sensitive,
            "RFC-0002 §3.1 no longer quotes FS-15 §9's watermark text, which is the whole of what "
            + "its §3 asks about.");
    }

    /// <summary>One subsection of the RFC, sliced so a later section cannot supply a match.</summary>
    /// <param name="heading">The subsection's heading, including its trailing space.</param>
    /// <param name="next">The heading that ends it.</param>
    /// <returns>The subsection text.</returns>
    private static string RfcSection(string heading, string next)
    {
        string rfc = Read(Rfc);

        int start = rfc.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"RFC-0002 has no '{heading}' subsection.");

        int end = rfc.IndexOf(next, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"RFC-0002's '{heading}' no longer ends at '{next}'.");

        return rfc[start..end];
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

    /// <summary>The one Open-decisions row of <paramref name="document"/> naming <paramref name="row"/>.</summary>
    /// <param name="document">Repo-relative path of the FS module.</param>
    /// <param name="row">The row's <c>OPEN-n</c> label.</param>
    /// <returns>The row's line.</returns>
    private static string OpenRow(string document, string row)
    {
        string needle = $"| {row} |";
        string[] lines =
        [
            .. Read(document)
                .Split('\n')
                .Where(line => line.StartsWith(needle, StringComparison.Ordinal)),
        ];

        lines.Length.ShouldBe(
            1,
            $"{document} has {lines.Length} rows labelled '{row}', not one. RFC-0002 §5 retires "
            + "that row by striking it in place, not by deleting or duplicating it.");
        return lines[0];
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>FS-09 §2's example line: <c>"engine": { "name": "Rendlio", …</c>.</summary>
    [GeneratedRegex("\"engine\":\\s*\\{\\s*\"name\":\\s*\"(?<name>[^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex ExampleEngineName();

    /// <summary>FS-00 §2's naming row: <c>| Product / brand | **Rendlio** |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*Product / brand\s*\|\s*\*\*(?<name>[^*|]*)\*\*\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NamingTableProductRow();
}
