using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>STY/numfmt-builtin-ids</c> is the one fixture of this front that landed with part of its FS
/// assertion set staged. This file audits the staging: what its README says is blocking, whether
/// that is still what blocks it, and what has to flip for the rest to be written.
/// </summary>
/// <remarks>
/// <para>FS-01's fixture table gives the fixture six clauses — "ids 23–26 → <c>General</c> + W2103;
/// 27–36 → <c>m/d/yyyy</c> East-Asian fallback + W2103; 37–40 render with the literal-space forms;
/// 47 = <c>mmss.0</c>; custom override wins; no W2001" — and the last two are FS-01 §6.3's own,
/// which <see cref="XfResolutionFixtureTests"/> asserts today. The other four are FS-02 §16's
/// rendered output.</para>
/// <para><b>The README's stated cause has expired, and the replacement is not the same thing.</b>
/// It records the blocker as "<c>Rendlio.NumberFormats</c>' <c>Compile(...)</c> … and that project
/// is <b>empty</b>". It no longer is: the engine, its compiler and <c>Format</c> all exist. What is
/// still missing is two other things, and neither is FS-02's <c>Compile</c>:</para>
/// <list type="number">
/// <item><description>FS-02 §16's <b>built-in id → format-code table</b> (<c>F-NUM-builtin</c>). No
/// code string for any built-in id exists anywhere in <c>src/</c>, so there is nothing for
/// <c>Compile</c> to be handed for ids 23–47. FS-02's own <c>NUM/builtins</c> fixture has not
/// landed either.</description></item>
/// <item><description>FS-01 §6.3's <b>id → code resolution and its W2103 emitter</b>, which FS-02 §1
/// assigns explicitly to <c>Rendlio.Ooxml</c> — "it fires at <b>id → code</b> resolution, which is
/// upstream of <c>Compile</c> … Nothing in <c>Rendlio.NumberFormats</c> emits it". That seam is this
/// front's and has not landed: <see cref="StyleTable"/> resolves the id <em>set</em> (which is what
/// decides W2001) and the workbook's own <c>numFmts</c>, and has no member that answers "what code
/// does id 27 render with".</description></item>
/// </list>
/// <para>So the tests below are a tripwire, not a claim that the gap is acceptable. They pin
/// today's honest state and fail the moment either half lands — at which point the fixture's
/// rendered clauses become writable and should be written. The failure messages say so.</para>
/// </remarks>
public sealed class Fs01StagedFixtureTests
{
    [Fact]
    public void The_number_format_engine_now_has_the_Compile_and_Format_the_README_waited_on()
    {
        // The half of the README that has expired. Source-scanned rather than called: this project
        // does not reference Rendlio.NumberFormats, and FS-00 §4's module order is the reason —
        // the parse does not depend on the format engine.
        string seam = File.ReadAllText(Path.Combine(
            RepoPaths.Root,
            "src",
            "Rendlio.NumberFormats",
            "INumberFormatEngine.cs"));

        seam.ShouldContain("public CompiledFormat Compile(");
        seam.ShouldContain("public FormatResult Format(");
    }

    [Fact]
    public void The_front_still_cannot_resolve_a_built_in_id_to_a_format_code()
    {
        // Blocker 2, as a property of the public surface rather than of a call site: the front
        // answers "is this id known" and "what did the workbook itself say", and nothing more. When
        // a member appears that answers the third question, this fails — and completing
        // STY/numfmt-builtin-ids' four rendered clauses is what to do about it.
        IReadOnlyList<string> resolvers =
        [
            .. typeof(StyleTable)
                .GetMethods()
                .Select(static method => method.Name)
                .Where(static name => name.Contains("NumberFormat", StringComparison.Ordinal))
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        resolvers.ShouldBe(
            // get_NumberFormats is the workbook's own numFmts table; the other two are §6.3's set
            // test and its custom-entry lookup. None of them knows a built-in id's code.
            ["IsKnownNumberFormatId", "TryGetNumberFormatCode", "get_NumberFormats"],
            "a new number-format resolver on StyleTable means FS-01 §6.3's id → code seam has "
            + "landed: complete STY/numfmt-builtin-ids' rendered clauses against FS-02 §16");
    }

    [Fact]
    public void The_front_emits_no_W2103_so_the_reserved_id_clauses_are_not_writable_yet()
    {
        // Blocker 2 from the other side, and the clause the fixture's own README calls out: ids
        // 23–36 are supposed to earn a W2103 each. The front's message table does not carry the
        // code at all, so the assertion could not even be written without inventing it — which is
        // exactly what the no-guessing rule forbids.
        ParseWarnings.Messages.Contains("W2103").ShouldBeFalse(
            "W2103 has reached the front's table: FS-01 §6.3's emitter has landed, so "
            + "STY/numfmt-builtin-ids' 23–26 and 27–36 clauses are now writable");

        WorksheetRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.NumFmtBuiltInIds))
            .Warnings
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_two_clauses_that_are_FS_01_s_own_do_run_today()
    {
        // Which is what keeps the staging honest rather than an excuse: "custom override wins" and
        // "no W2001" are §6.3's, they are asserted here as well as in XfResolutionFixtureTests, and
        // the fixture is not sitting in the tree asserting nothing.
        StyleRunResult run = StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.NumFmtBuiltInIds));

        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBeGreaterThan(0);
        run.ExitCode.ShouldBe(0);

        run.Table.TryGetNumberFormatCode(StyleFixtures.OverriddenBuiltInId, out string? code).ShouldBeTrue();
        code.ShouldBe(StyleFixtures.OverriddenFormatCode);
    }

    [Fact]
    public void The_fixture_README_records_the_current_cause_rather_than_the_expired_one()
    {
        // The README is the artifact a later front reads to know what to finish. It said the
        // blocker was an empty Rendlio.NumberFormats; that is no longer true, and a stale reason is
        // worse than none — somebody checks the stated cause, finds it resolved, and concludes the
        // work is done.
        string readme = File.ReadAllText(Path.Combine(
            RepoPaths.Fixture(StyleFixtures.NumFmtBuiltInIds),
            "README.md"));

        readme.ShouldContain("F-NUM-builtin");
        readme.ShouldContain("W2103");
        readme.ShouldNotContain(
            "that project is **empty**",
            Case.Sensitive,
            "the README still names the expired cause");
    }
}
