using System.Text.RegularExpressions;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §5.2's C ABI sketch, held to the ADR that ruled on it.
/// <para>
/// ADR-019 was accepted with <c>OPEN-E</c> closed, and the closure is about this sketch:
/// "§5.2 grows an eighth entry point, <c>rendlio_recalc_v1_evaluate_formatting(wb, req, len,
/// out)</c>, rather than this scope bending <c>evaluate</c> around a unit it does not have" —
/// followed by "FS-11 §5.2's sketch is normative and this ADR does not edit it; adding the
/// signature there was to be the shim child's first FS edit". So one document decides the entry
/// point the formatting scope is reached through and another carries it, with nothing in the
/// build joining the two.
/// </para>
/// <para>
/// That join is load-bearing rather than tidy. The two documents landed in opposite orders on
/// one tree — the FS grew exports for the formatting scope while the ADR that names its entry
/// point was being accepted on <c>main</c> — and every gate stayed green through it, because
/// both sides are Markdown and no assertion reads either. The first person who would notice is
/// whoever builds phase 2, holding two normative documents that describe two C ABIs for one
/// scope and no way to tell which is the requirement.
/// </para>
/// <para>
/// These tests take no view on which shape is right: a single call whose unit is (expression,
/// anchor, cells[]) and a prepare/evaluate split are both defensible, and ADR-019 weighed the
/// single call against reusing <c>evaluate</c> rather than against a split. What they refuse is
/// the <em>combination</em> — they read the symbol each document names and require them to be
/// the same one, so whichever document moves, the other is made to move with it in the same
/// change (FS-00 §15 rule 3).
/// </para>
/// <para>
/// Conditioned, deliberately, on §5 having been extended to serve the formatting scope: while §5
/// speaks only of strict-v1 the signature is the shim child's to add and its absence from the
/// sketch is correct, which is the state <c>main</c> is in. The condition is §5's own reference
/// to §2.7 — §5 cannot route a fault to a section it never names. Same arrangement as
/// <see cref="RecalcWarningsTests"/>: the document is the oracle, read at the gate every
/// contributor runs, because a hand copy of a document that keeps moving is exactly as
/// trustworthy as the last time somebody re-read it.
/// </para>
/// </summary>
public sealed partial class Fs11FormattingAbiContractTests
{
    private const string Fs11 = "docs/FS/FS-11-recalculation.md";
    private const string Adr019 = "docs/adr/019-external-formula-engine-formatting-evaluation.md";

    /// <summary>The FS-11 section carrying the shim, the ABI sketch, packaging and isolation.</summary>
    private const string NativeIntegration = "## 5. Native engine integration";

    /// <summary>FS-11's table of undecided questions, where OPEN-1's row restates the ADR's ruling.</summary>
    private const string OpenDecisions = "## Open decisions";

    /// <summary>The ADR section that closed the entry-point question.</summary>
    private const string OpenE = "## OPEN-E";

    /// <summary>
    /// The title of the §2 sub-section specifying the formatting scope. Read as a title rather
    /// than as a number because the number is what a later change renumbers, and the number is
    /// what the condition below turns on — see <see cref="FormattingScopeCitation"/>.
    /// </summary>
    private const string FormattingScopeTitle = "Formatting evaluation";

    /// <summary>The one prefix every export of the shim's C ABI carries.</summary>
    private const string EntryPointPrefix = "rendlio_recalc_v1_";

    /// <summary>
    /// Read before anything is compared against it. Every assertion below is a set relation over
    /// what these parsers return, and a parser that matched nothing would make all of them pass.
    /// </summary>
    [Fact]
    public void The_documents_these_tests_read_still_carry_what_they_parse()
    {
        string[] sketched = SketchedEntryPoints();

        sketched.Length.ShouldBeGreaterThan(
            7,
            $"{Fs11} §5.2's C ABI sketch parsed as {sketched.Length} exports, which is fewer than "
            + "the sketch has carried since it was written. The fenced block moved or its "
            + "spelling changed; move this parser with it.");
        sketched.ShouldContain(
            "rendlio_recalc_v1_create",
            $"{Fs11} §5.2's sketch no longer opens the engine handle these tests read around.");
        sketched.ShouldContain(
            "rendlio_recalc_v1_evaluate",
            $"{Fs11} §5.2's sketch no longer carries strict-v1's own entry point, which is the "
            + "one ADR-019's OPEN-E weighed its decision against.");

        string decided = DecidedEntryPoint();
        decided.StartsWith(EntryPointPrefix, StringComparison.Ordinal).ShouldBeTrue(
            $"{Adr019}'s {OpenE} section states a decision this file read as `{decided}`, which "
            + $"is not a `{EntryPointPrefix}*` symbol. The decision is what this file reads; a "
            + "reworded one is a deliberate edit and this parser moves with it.");

        // The condition's own parser. §5 cites sibling sections in both states of this document —
        // strict-v1's §3.2/§3.7 are there whether or not §2.7 is — so an empty parse means the
        // spelling moved, not that §5 stopped serving the formatting scope.
        CitedSections(Section(Fs11, NativeIntegration)).ShouldNotBeEmpty(
            $"{Fs11} §5 parsed as citing no `§N.N` section at all. §5 has cited §5.1, §3.2 and "
            + "§3.7 since before this scope existed, so this is the citation parser having gone "
            + $"blind — and a blind one turns {nameof(ServesTheFormattingScope)} off, which "
            + "passes the two assertions below over nothing.");
    }

    /// <summary>
    /// The load-bearing one. Where §5 has been extended to serve the formatting scope, the entry
    /// point it reaches that scope through is the one ADR-019 decided — read out of the ADR
    /// rather than transcribed, so an amended decision moves this gate instead of breaking it.
    /// </summary>
    [Fact]
    public void The_entry_point_ADR_019_decided_is_the_one_section_5_2_sketches()
    {
        string decided = DecidedEntryPoint();
        string[] sketched = SketchedEntryPoints();

        // Empty while §5 is strict-v1's alone: the signature is then the shim child's to add and
        // the sketch is right not to carry it. The assertion still runs, over nothing.
        string[] owed = ServesTheFormattingScope() ? [decided] : [];

        owed.ShouldBeSubsetOf(
            sketched,
            $"{Adr019} closes OPEN-E with \"§5.2 grows an eighth entry point, `{decided}`\" and "
            + $"adds that \"FS-11 §5.2's sketch is normative and this ADR does not edit it; "
            + $"adding the signature there was to be the shim child's first FS edit\". {Fs11} §5 "
            + $"now serves the formatting scope ({FormattingScopeCitation()}) and its sketch names "
            + $"[{string.Join(", ", sketched)}] — not `{decided}`. Two normative documents "
            + "describe two C ABIs for one scope, and whoever builds phase 2 cannot tell which "
            + "is the requirement. Land one outcome in both documents in the same change "
            + "(FS-00 §15 rule 3): either §5.2 carries the decided signature, or the ADR's "
            + "decision is amended to the shape §5.2 sketches and says so.");
    }

    /// <summary>
    /// The same disagreement from inside one document. FS-11's own OPEN-1 row reports the ADR's
    /// ruling — "the entry point the format is carried over is ADR-019's `OPEN-E`, closed there
    /// in favour of an eighth `…` signature" — so the file states the entry point twice, once in
    /// its table and once in its sketch, and the two have to be the same symbol.
    /// </summary>
    /// <remarks>
    /// Read separately from the ADR because the two can be fixed apart: amending the ADR alone
    /// would leave this row describing a ruling that no longer exists, which is the half of
    /// FS-00 §15 rule 3 that a reader arriving at FS-11 would hit first.
    /// </remarks>
    [Fact]
    public void FS_11s_own_open_row_and_its_ABI_sketch_name_one_entry_point()
    {
        string? reported = ReportedEntryPoint();
        string[] sketched = SketchedEntryPoints();

        string[] owed = ServesTheFormattingScope() && reported is not null ? [reported] : [];

        owed.ShouldBeSubsetOf(
            sketched,
            $"{Fs11}'s Open-decisions table reports ADR-019's OPEN-E as closed in favour of "
            + $"`{reported}`, and the same file's §5.2 sketch names "
            + $"[{string.Join(", ", sketched)}] for a §5 that now serves the formatting scope "
            + $"({FormattingScopeCitation()}). One document, two entry points: a reader of the "
            + "table and a reader of the sketch build different shims. Whichever way the "
            + "reconciliation goes, this row and that sketch move together.");
    }

    /// <summary>
    /// The anti-vacuity pin on the two above. Both are conditioned on §5 naming the §2 sub-section
    /// that specifies this scope, and that condition is the whole gate: with it false they assert
    /// a subset relation over an empty set and pass on any tree, however the two documents
    /// disagree. Nothing in FS-11 held §5's citation to the section's actual number, so a
    /// renumbering of §2's sub-sections — the newest of them, added after §2.6 and the first thing
    /// a sibling inserting into §2 would push along — would turn both assertions off silently
    /// while leaving them green.
    /// </summary>
    /// <remarks>
    /// The section is located by its TITLE, so this test and the condition it guards both follow a
    /// renumbering instead of being defeated by one. Owed is empty exactly while FS-11 has no such
    /// sub-section, which is the state <c>main</c> is in: §2 ends at 2.6 there, and §5 correctly
    /// cites nothing of the sort.
    /// </remarks>
    [Fact]
    public void Section_5_cites_the_formatting_scope_by_the_number_that_section_actually_carries()
    {
        string? citation = FormattingScopeCitation();
        string[] cited = CitedSections(Section(Fs11, NativeIntegration));

        string[] owed = citation is null ? [] : [citation];

        owed.ShouldBeSubsetOf(
            cited,
            $"{Fs11} specifies the formatting scope in the sub-section titled "
            + $"\"{FormattingScopeTitle}\", numbered {citation} today, and §5 cites "
            + $"[{string.Join(", ", cited)}] — not {citation}. §5 is what routes this scope's "
            + "faults, refusal statuses and packaging outcomes to that section, so the citation "
            + "is load-bearing prose in its own right. It is also what the two assertions above "
            + "read to decide whether they have anything to check: with it gone they stop "
            + "comparing the entry points these documents name and report green for it. Restore "
            + "the citation, or move this scope's specification and let this test follow it.");
    }

    /// <summary>Every C entry point §5.2's fenced sketch declares, in the order it declares them.</summary>
    /// <remarks>
    /// The fence is located without its line ending. <c>.gitattributes</c> normalises this tree to
    /// LF in the blob and in the checkout, so spelling <c>\n</c> would read correctly today — and
    /// would be a second, silent dependency on that attribute, in a file whose subject is two
    /// documents that were each true alone.
    /// </remarks>
    private static string[] SketchedEntryPoints()
    {
        string section = Section(Fs11, NativeIntegration);

        const string Fence = "```";
        int open = section.IndexOf(Fence + "c", StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Fs11} §5 no longer carries a fenced C block, which is where the ABI sketch lives.");

        int close = section.IndexOf(Fence, open + Fence.Length + 1, StringComparison.Ordinal);
        close.ShouldBeGreaterThan(open, $"{Fs11} §5's fenced C block is not closed.");

        return [.. EntryPoint().Matches(section[open..close]).Select(static m => m.Value)];
    }

    /// <summary>The symbol ADR-019's OPEN-E decision names, whatever it currently is.</summary>
    private static string DecidedEntryPoint()
    {
        string section = Section(Adr019, OpenE);

        int decision = section.IndexOf("Decision:", StringComparison.Ordinal);
        decision.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Adr019}'s {OpenE} section no longer states a `Decision:`. A closed ADR residual "
            + "that stopped saying what it decided is an edit to make deliberately.");

        // The symbol sits on the line after the bolded lead-in, so the whole remainder of the
        // section is searched rather than the decision's own line.
        string[] named = [.. EntryPoint().Matches(section[decision..]).Select(static m => m.Value)];
        named.Length.ShouldBeGreaterThan(
            0,
            $"{Adr019}'s decision names no `{EntryPointPrefix}*` symbol.");

        return named[0];
    }

    /// <summary>
    /// The symbol FS-11's Open-decisions table reports as the ruling's outcome, or
    /// <see langword="null"/> where the table has stopped speaking about it.
    /// </summary>
    private static string? ReportedEntryPoint()
    {
        foreach (string row in Section(Fs11, OpenDecisions).Split('\n'))
        {
            int cited = row.IndexOf("`OPEN-E`", StringComparison.Ordinal);
            if (cited < 0)
            {
                continue;
            }

            Match named = EntryPoint().Match(row[cited..]);
            if (named.Success)
            {
                return named.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// How FS-11 cites the sub-section specifying the formatting scope — <c>§2.7</c> today — or
    /// <see langword="null"/> where the document has no such sub-section, which is
    /// <c>main</c>'s state. Derived from the heading's title so that a renumbering moves it.
    /// </summary>
    private static string? FormattingScopeCitation()
    {
        Match heading = FormattingScopeHeading().Match(Read(Fs11));

        return heading.Success ? $"§{heading.Groups[1].Value}" : null;
    }

    /// <summary>
    /// Whether §5 has been extended past strict-v1. §5 routes faults and packaging outcomes to the
    /// formatting scope's section once it serves it, and can name that section for no other
    /// reason. <see cref="Section_5_cites_the_formatting_scope_by_the_number_that_section_actually_carries"/>
    /// is what stops a renumbering from answering this with a silent <see langword="false"/>.
    /// </summary>
    private static bool ServesTheFormattingScope() =>
        FormattingScopeCitation() is { } citation
        && CitedSections(Section(Fs11, NativeIntegration)).Contains(citation);

    /// <summary>Every <c>§N.N</c> sibling-section citation a stretch of FS-11 makes.</summary>
    private static string[] CitedSections(string section) =>
        [.. SectionCitation().Matches(section).Select(static m => m.Value)];

    /// <summary>One <c>##</c> section, closed by the next heading of the same level.</summary>
    private static string Section(string relativePath, string heading)
    {
        string document = Read(relativePath);

        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{heading}' is gone from {relativePath}.");

        int end = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    [GeneratedRegex(@"rendlio_recalc_v1_[a-z_]+", RegexOptions.CultureInvariant)]
    private static partial Regex EntryPoint();

    /// <summary>
    /// The formatting scope's own heading, captured for its number. Anchored to the line and to
    /// the <c>###</c> level so a mention of the title in prose cannot be read as the heading.
    /// <c>\s*$</c> rather than <c>$</c> for the same reason the fence above is located without its
    /// line ending: it costs nothing and does not assume the EOL attribute.
    /// </summary>
    [GeneratedRegex(
        @"^###\s+(\d+\.\d+)\s+" + FormattingScopeTitle + @"\s*$",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex FormattingScopeHeading();

    [GeneratedRegex(@"§\d+\.\d+", RegexOptions.CultureInvariant)]
    private static partial Regex SectionCitation();
}
