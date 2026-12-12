using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// The lockstep <c>docs/rfc/0002-a2-product-name-vs-pinned-strings.md</c> left behind. URS Addendum
/// A2 renamed two strings this repo pins normatively — compat-report <c>engine.name</c> and FS-15
/// was older than the addendum, so the two disagreed. RFC-0002 stated the conflict and asked for a
/// disagreed. RFC-0002 stated the conflict and asked for a ruling; it was ruled **A0** and **B2** on
/// 2026-10-18 and applied at every site in one change. This class pins the ruled values.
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
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>
    /// The value the schema's <c>const</c> admits and the engine emits, as ruled (RFC-0002 §2.5's
    /// option A0). A literal rather than a read-through, so that a revert of the ruling reds here
    /// instead of quietly re-agreeing with itself at every derived site.
    /// </summary>
    private const string PinnedEngineName = "Rendlio Sheets";

    /// <summary>FS-15 §9 item 1's watermark string as ruled (option B2), em dash U+2014.</summary>
    private const string PinnedWatermarkText = "Rendlio Sheets Evaluation — rendlio.com";

    /// <summary>
    /// What §2.1 quoted the schema as saying when RFC-0002 was filed. The document argues from this
    /// value, so it has to survive verbatim in that subsection — see the class summary on tenses.
    /// </summary>
    private const string AtFilingEngineName = "Rendlio";

    /// <summary>What §3.1 quoted FS-15 §9 as pinning when RFC-0002 was filed.</summary>
    private const string AtFilingWatermarkText = "Rendlio Evaluation — rendlio.com";

    /// <summary>
    /// The marker a struck Open row carries, in the style FS-15 §17's OPEN-1 and OPEN-2 already use.
    /// </summary>
    private const string Resolved = "**Resolved 2026-10-18";

    /// <summary>What a reader of any failure below needs to be told, once.</summary>
    private const string Ruling =
        "RFC-0002 asked whether Addendum A2's product display name reaches this string. It was "
        + "ruled A0 and B2 on 2026-10-18 and applied at every site in one change, so a site that "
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

    /// <summary>
    /// The second instance, on a rendered string, ruled B2. RFC-0002 §3.3 put a deadline on the
    /// ruling because §17 OPEN-5 freezes a golden whose every coordinate is a function of this
    /// text — §9 step 4 scales by its shaped advance width — and after that a change costs a regold
    /// rather than a line. The deadline was met, and OPEN-5 has since been resolved (RE-810):
    /// <c>LIC/watermark-evaluation</c> and <c>LIC/watermark-tiny-page</c> are authored against this
    /// pin and their <c>expected.ir.json</c> is frozen, so from here a change to it is exactly the
    /// regold §3.3 was written to avoid.
    /// </summary>
    [Fact(Skip = "FS-15 and the evaluation watermark were removed with the licence mode; this pin has nothing left to hold.")]
    public void FS_15_pins_the_watermark_text_the_ruling_settled()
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
            + "quotation of it. RFC-0002 §3.4's edit was one line because there was one line; a "
            + "third copy is a third thing to forget when §17 OPEN-5's golden is authored.");
    }

    /// <summary>
    /// Both registers point here, here is a file, and both rows say the question is closed. An Open
    /// row whose citation dangles is worse than no row — it reads as though the question were
    /// tracked — and a row still phrased as open after a ruling is worse again: it reads as though
    /// the question were live, which is the one thing a reader must not conclude.
    /// </summary>
    [Fact(Skip = "FS-15 and the evaluation watermark were removed with the licence mode; this pin has nothing left to hold.")]
    public void Both_open_rows_cite_the_RFC_and_record_the_ruling()
    {
        File.Exists(Path.Combine(RepoPaths.Root, Rfc.Replace('/', Path.DirectorySeparatorChar)))
            .ShouldBeTrue(
                $"FS-09 OPEN-5 and FS-15 §17 OPEN-7 both cite '{Rfc}' and there is no such file. "
                + "Either the RFC moved and both rows need the new path, or it was retired — and it "
                + "must not be: FS-00 §14 requires a written RFC for an envelope-core change, and "
                + "`engine.name` has had one applied (§6.4).");

        foreach ((string document, string row) in new[] { (Fs09, "OPEN-5"), (Fs15, "OPEN-7") })
        {
            string line = OpenRow(document, row);

            line.ShouldContain(Rfc, Case.Sensitive);
            line.ShouldContain(
                Resolved,
                Case.Sensitive,
                $"{document}'s {row} does not record the ruling. It was answered on 2026-10-18 and "
                + "the row is struck and marked resolved in FS-15 §17's OPEN-1 style; a row left "
                + "phrased as a live question sends the next reader to re-file it. " + Ruling);
        }
    }

    /// <summary>
    /// The first of the RFC's two tenses: §2.1 and §3.1 hold the values as they stood on filing day,
    /// which is what §§2.2–2.6 price the whole argument against. Re-pointing them at the outcome
    /// would leave a document that argues the schema forbids a value while quoting it as already
    /// admitting it — the decision record would no longer state what was decided, or why it could
    /// be. This is the pin most likely to be tripped by someone being helpful.
    /// </summary>
    [Fact(Skip = "FS-15 and the evaluation watermark were removed with the licence mode; this pin has nothing left to hold.")]
    public void The_RFC_keeps_the_pre_ruling_values_its_argument_is_priced_against()
    {
        // The §2.1 and §3.1 slices, not the whole file: §2.7 writes out the day-of edit and §6.2 the
        // applied state, so both carry the ruled value legitimately. Read whole, this could not tell
        // "the RFC quotes the pre-ruling pair" from "the RFC mentions Rendlio somewhere".
        RfcSection("### 2.1 ", "### 2.2 ").ShouldContain(
            $"\"const\": \"{AtFilingEngineName}\"",
            Case.Sensitive,
            "RFC-0002 §2.1 no longer quotes the schema's `const` as it stood when the conflict was "
            + "filed, so §2.2's argument — that the schema forbids A2's renamed value — reads "
            + "against a quotation that agrees with it. Restore the pre-ruling quotation; §6.2 is "
            + "where the current value belongs.");

        // Pinned in its quotation form, not as a bare mention: §3.1 states the string twice — the
        // block-quoted pin, and the sentence inventorying where it occurs. A bare `ShouldContain`
        // is satisfied by the inventory sentence, so re-pointing the quotation itself stayed green.
        RfcSection("### 3.1 ", "### 3.2 ").ShouldContain(
            $"Text: exactly `{AtFilingWatermarkText}`",
            Case.Sensitive,
            "RFC-0002 §3.1 no longer quotes FS-15 §9's pre-ruling pin as §9 wrote it, which is the "
            + "whole of what its §3 asked about. The quotation is the pin, not a mention of it — "
            + "prose elsewhere in §3.1 naming the same string does not stand in for it.");
    }

    /// <summary>
    /// The second tense, and the half that decays: §6.2 is the applied-state record, so it has to
    /// track the tree rather than the argument. Pinned to the live schema <c>const</c> rather than to
    /// a literal, so the table cannot drift from the thing it reports on — a resolution section
    /// naming a value the tree no longer carries is how a settled question gets re-filed.
    /// </summary>
    [Fact(Skip = "FS-15 and the evaluation watermark were removed with the licence mode; this pin has nothing left to hold.")]
    public void The_RFCs_resolution_states_the_values_the_tree_now_carries()
    {
        string resolution = RfcSection("### 6.2 ", "### 6.3 ");

        resolution.ShouldContain(
            $"\"const\": \"{SchemaEngineNameConst()}\"",
            Case.Sensitive,
            "RFC-0002 §6.2 no longer reports the schema's `const` as the schema writes it, so the "
            + "applied-state record and the applied state disagree. " + Ruling);

        resolution.ShouldContain(
            PinnedWatermarkText,
            Case.Sensitive,
            "RFC-0002 §6.2 no longer reports FS-15 §9's ruled watermark text. " + Ruling);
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
