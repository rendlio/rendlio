using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-02's W21xx table as this project adapts it for the report (<see cref="NumberFormatMessages"/>).
/// </summary>
/// <remarks>
/// The <see cref="SecurityWarningsTests"/> pair, for the other direction: FS-12's module publishes
/// no table so its adapter transcribes one, while FS-02's does publish one, so the claim to pin here
/// is that the adapter carries <em>all</em> of it and invents nothing. FS-01 §6.3 emits W2103 and
/// FS-02 owns the row, which makes this type the seam between the two, and a seam that silently
/// carried a subset would surface as an exception inside a style read rather than here.
/// </remarks>
public sealed class NumberFormatMessagesTests
{
    [Fact]
    public void Every_row_FS_02_publishes_reaches_the_report_table()
    {
        // `ParseWarningsTests` pins W2103's row, which is the only one anything emits today — and a
        // projection that dropped or filtered the rest would satisfy that test unchanged. The
        // adapter's own claim is wider ("every row comes from NumberFormatWarnings.Rows"), and the
        // cost of it being false is paid by the next FS-02 emitter, at its first warning.
        NumberFormatWarnings.Rows.ShouldNotBeEmpty();

        foreach (NumberFormatWarning row in NumberFormatWarnings.Rows)
        {
            NumberFormatMessages.Messages.Contains(row.Code).ShouldBeTrue(row.Code);

            // Every published row also has to be one this adapter can grade. FS-02's severity
            // vocabulary is its own; reaching all of them here is what turns a value FS-09 cannot
            // name into a failure with the code in the message, instead of a throw at an emit site.
            Should.NotThrow(() => NumberFormatMessages.Severity(row.Code), row.Code);
        }
    }

    /// <summary>
    /// W2110's either/or reaches the operator as FS-02 writes it for a reader. FS-02 spells the
    /// template <c>[$-{{F800\|F400}}]</c> because <c>{{</c> and <c>}}</c> are
    /// <see cref="string.Format(IFormatProvider, string, object?[])"/>'s own escape (a maintainer decision);
    /// the single-brace spelling it published first was a malformed hole and threw the moment §15
    /// rule 2 raised it.
    /// </summary>
    /// <remarks>
    /// Spelled out as a literal on purpose. Every other assertion on this row is derived from
    /// FS-02's own text — the seam round-trip unescapes the document and compares — so the two
    /// sides move together and an escape that grew a <em>second</em> level would render
    /// <c>[$-{{F800|F400}}]</c> to an operator with the whole suite still green. This is also the
    /// only place anything formats through <see cref="NumberFormatMessages.Messages"/>, the table
    /// FS-09's report is actually built from; the sibling sweeps in
    /// <c>Rendlio.NumberFormats.Tests</c> build their own from the same rows.
    /// </remarks>
    [Fact]
    public void W2110s_either_or_reaches_the_operator_as_FS_02_writes_it_for_a_reader()
    {
        NumberFormatMessages.Messages
            .Format(NumberFormatWarnings.SystemFormatExpanded, [])
            .ShouldBe("System format [$-{F800|F400}] expanded to fixed pattern");
    }

    [Fact]
    public void Both_severities_FS_02_uses_map_to_FS_09s_own_vocabulary()
    {
        // The two arms by literal rather than by re-running the adapter's own switch: an adapter
        // that answered `Warn` for everything would still pass a test written as a mapping, and
        // W2104 is the row that catches it. Both codes are FS-02's constants, so a renumbering in
        // that table moves the test with it.
        NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInApproximated)
            .ShouldBe(WarningSeverity.Warn);
        NumberFormatMessages.Severity(NumberFormatWarnings.UnknownLocaleId)
            .ShouldBe(WarningSeverity.Info);
    }

    [Theory]
    [InlineData("W2199")]
    [InlineData("W9999")]
    [InlineData("")]
    public void A_code_FS_02_does_not_publish_is_refused_rather_than_graded(string code)
    {
        // The documented contract on the one member FS-01 §6.3 calls. Looking a severity up rather
        // than spelling it at the emit site is only safe if the lookup refuses what it does not
        // know: a silent default would put FS-02's wording in the report under a severity FS-02
        // never assigned it. W2199 is inside FS-00 §8's W2100–W2199 range and still unpublished,
        // which is the case a range check alone would wave through.
        ArgumentException refused = Should.Throw<ArgumentException>(
            () => NumberFormatMessages.Severity(code));

        refused.ParamName.ShouldBe("code");
        refused.Message.ShouldContain("NumberFormatWarnings");
    }

    [Fact]
    public void FS_01s_own_codes_are_refused_by_this_table_and_absent_from_it()
    {
        // The mistake the seam actually invites, since both tables are in scope at the emit site:
        // W2001 is FS-01's and lives in `ParseWarnings`. FS-00 §8 partitions the ranges, so this
        // adapter holding it would be the collision `WarningMessageTable.Combine` exists to refuse
        // — asserted here from the FS-02 side, where `ParseWarningsTests` asserts the FS-01 one.
        NumberFormatMessages.Messages.Contains(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        Should.Throw<ArgumentException>(
            () => NumberFormatMessages.Severity(ParseWarnings.UnknownNumberFormatId));
        Should.Throw<ArgumentException>(() => NumberFormatMessages.Severity(null!));
    }
}
