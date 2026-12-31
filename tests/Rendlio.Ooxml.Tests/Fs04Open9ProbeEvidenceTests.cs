using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-04 §1's classic <c>dataBar</c> default column (open decision 9).
/// <para>
/// Those five values are normative FS text whose entire justification is one document —
/// the unpublished oracle-probe record FS-04-open-9 — recording what licensed Excel did with one
/// committed workbook. Unlike the FS-01 probe, the driver survives
/// (<c>tools/oracle-probe/fs04-open-9.ps1</c>), so the observations CAN be re-derived; but they can
/// only be re-derived against the bytes they were taken from. This class protects that pairing, on
/// the same model as <see cref="Fs01ProbeEvidenceTests"/>.
/// </para>
/// <para>Three kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>the fixture regenerated or edited, so the recorded SHA-256 describes other bytes;</item>
/// <item>FS-04 §1's table edited without the reader, or the reader without the table, so the
/// normative default and the shipped default diverge silently;</item>
/// <item>the probe record's own summary table edited away from §1's, so the two documents disagree
/// about what was measured.</item>
/// </list>
/// </summary>
public sealed class Fs04Open9ProbeEvidenceTests
{
    /// <summary>
    /// The <b>third</b> column of the same table — "x14 default, for contrast" — as the FS cell and
    /// as the predicate a <see cref="DataBarSpec"/> satisfies when it carries that value.
    /// <c>@border</c> is absent on purpose: §1 states no x14 default for it at all, so it has no
    /// value to compare and is asserted as that instead.
    /// </summary>
    /// <remarks>
    /// <b>No reader produces this column, and that is the point.</b> It used to be
    /// <c>ReadExtensionDataBar</c>'s output for an <c>x14:dataBar</c> stating nothing, and pinning
    /// it there was what made the column a live default rather than a contrast — after which §1's
    /// "an attribute the x14 element omits overrides nothing" could not be honoured, because an
    /// omitted attribute had already been given a value. The five are nullable now
    /// (<see cref="The_x14_reader_materialises_none_of_the_contrast_column"/>), so this column is
    /// carried here as CLR values, each pinned to its FS cell, and compared against the classic
    /// column below.
    /// </remarks>
    private static readonly (string Attribute, string Cell, Func<DataBarSpec, bool> ClassicAgrees)[] X14Defaults =
        [
            ("@gradient", "1", static bar => bar.Gradient),
            ("@axisPosition", "automatic",
                static bar => bar.AxisPosition == DataBarAxisPosition.Automatic),
            ("@negativeBarColorSameAsPositive", "0", static bar => !bar.NegativeSameAsPositive),
            ("@direction", "context", static bar => bar.Direction == DataBarDirection.Context),
        ];

    [Fact]
    public void The_x14_reader_materialises_none_of_the_contrast_column()
    {
        // What changed with FS-04 §1's twin merge, and the reason it had to. §1's override turns on
        // which attributes the x14 element STATES — "an attribute the x14 element omits overrides
        // nothing" — so the reader that wrote this column's values onto an element that stated
        // none of them made an absent attribute indistinguishable from an explicit one. For the two
        // rows below that DIVERGE from the classic column, the difference is visible on the page:
        // an axis line and sRGB(255,0,0) negatives where §5.9 otherwise draws plain leading-edge
        // bars in the positive colour.
        CfDataBarExtension x14 = X14BarStatingNothing();

        x14.Gradient.ShouldBeNull();
        x14.Border.ShouldBeNull();
        x14.Direction.ShouldBeNull();
        x14.AxisPosition.ShouldBeNull();
        x14.NegativeBarColorSameAsPositive.ShouldBeNull();

        // The sixth flag is deliberately NOT nullable, and its own default is the one §1's merge
        // applies where no twin states it — so an explicit 1 and an absent attribute resolve alike
        // and statedness carries no information for it. Asserted, so the asymmetry is a decision
        // and not an oversight.
        x14.NegativeBarBorderColorSameAsPositive.ShouldBeTrue();
    }

    [Fact]
    public void Exactly_two_classic_defaults_diverge_from_the_x14_ones()
    {
        // §1's lead-in states the count in prose — "not the x14 defaults, two of which Excel does
        // not apply here" — and that number is the whole reason this WI changed code rather than
        // only documentation. Computed from the classic reader against the FS's own third column
        // (pinned cell by cell above), so the prose, the two columns and the parse cannot drift
        // apart: this is the count pinned the way the read-out-path count and the colour count
        // already are.
        DataBarSpec classic = Bar();

        (string Attribute, bool Diverges)[] compared =
        [
            .. X14Defaults.Select(entry => (entry.Attribute, !entry.ClassicAgrees(classic))),
        ];

        // Named, not counted: which two diverge is the fact §1's merge acts on. Both are nullable
        // on CfDataBarExtension now, for exactly the reason MinLength and MaxLength always were —
        // an omitted x14 attribute must not override what the classic element resolved to.
        compared.Where(static entry => entry.Diverges).Select(static entry => entry.Attribute)
            .ShouldBe(["@axisPosition", "@negativeBarColorSameAsPositive"]);

        // `@border` is the fifth row and is not in the comparison at all: §1 gives it no x14 value,
        // so there is nothing for the classic column to diverge from.
        compared.Length.ShouldBe(4);
    }

    [Fact]
    public void The_four_x14_colours_are_left_null_by_the_reader()
    {
        // Same double entry for the members the table deliberately does not carry a value for.
        // FOUR, not three: RE-151 added `NegativeBorderColor` to the no-classic-source class after
        // this probe ran. Round 5 review caught the count going stale in two prose sites while this
        // loop — the thing that could have failed on it — still enumerated three, so §1's table
        // could have dropped the fourth name with nothing noticing.
        DataBarSpec bar = Bar();
        bar.BorderColor.ShouldBeNull();
        bar.NegativeFill.ShouldBeNull();
        bar.NegativeBorderColor.ShouldBeNull();
        bar.AxisColor.ShouldBeNull();
    }

    /// <summary>
    /// An <c>x14:dataBar</c> that states no attribute at all — the element §1's x14 default column
    /// describes. Built here rather than shared with
    /// <c>ConditionalFormattingReaderTests</c>: that class owns the x14 read's own contract, this
    /// one owns the FS-to-reader pairing, and the markup is one line.
    /// </summary>
    private static CfDataBarExtension X14BarStatingNothing()
    {
        // `$$` so the twin id's own braces are content: raw strings do not escape a brace by
        // doubling it, they change how many consecutive braces open a hole.
        WorksheetRunResult run = WorksheetRun.Build(TestPackage.WithWorksheetBody(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<sheetData/><extLst><ext uri="{{ConditionalFormattingReader.X14ConditionalFormattingUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}" xmlns:xm="{{OoxmlNamespaces.ExcelMonikers}}"><x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst>""")));

        return run.Only.Sheet.ConditionalFormattingExtensions.ShouldHaveSingleItem()
            .DataBar.ShouldNotBeNull();
    }

    private static DataBarSpec Bar() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults))
            .Only.Sheet.ConditionalFormatting[0].Rules[0].DataBar.ShouldNotBeNull();
}
