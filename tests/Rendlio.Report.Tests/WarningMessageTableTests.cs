using System.Globalization;

namespace Rendlio.Report.Tests;

/// <summary>FS-09 §6 — warning wording comes from a table, not from call sites.</summary>
public sealed class WarningMessageTableTests
{
    [Fact]
    public void A_template_is_formatted_with_its_arguments() =>
        ReportFactory.Messages.Format("W5001", ["Aptos Narrow", "Carlito"]).ShouldBe(
            "Default font 'Aptos Narrow' is not available; substituted 'Carlito'. "
            + "Column widths and line breaks may shift.");

    [Fact]
    public void A_template_without_placeholders_needs_no_arguments() =>
        ReportFactory.Messages.Format("W1011", []).ShouldBe("External links are not followed.");

    [Fact]
    public void Formatting_uses_the_invariant_culture()
    {
        var table = WarningMessageTable.Create(
            [new WarningMessageDefinition("W3002", "Scaled by {0}.")]);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            table.Format("W3002", [1.5]).ShouldBe("Scaled by 1.5.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void An_unknown_code_names_the_remedy() =>
        Should.Throw<ArgumentException>(() => ReportFactory.Messages.Format("W9998", []))
            .Message.ShouldContain("owning FS module's code table");

    [Fact]
    public void A_malformed_code_is_rejected_when_the_table_is_built() =>
        Should.Throw<ArgumentException>(() => WarningMessageTable.Create(
            [new WarningMessageDefinition("W123", "too short")]));

    [Fact]
    public void The_same_code_twice_in_one_table_is_rejected() =>
        Should.Throw<ArgumentException>(() => WarningMessageTable.Create(
        [
            new WarningMessageDefinition("W3002", "first"),
            new WarningMessageDefinition("W3002", "second"),
        ]));

    [Fact]
    public void Modules_compose_and_a_collision_between_them_is_rejected()
    {
        var parse = WarningMessageTable.Create([new WarningMessageDefinition("W1001", "parse")]);
        var layout = WarningMessageTable.Create([new WarningMessageDefinition("W3001", "layout")]);

        WarningMessageTable combined = parse.Combine(layout);

        combined.Contains("W1001").ShouldBeTrue();
        combined.Contains("W3001").ShouldBeTrue();
        Should.Throw<ArgumentException>(() => combined.Combine(parse));
    }

    [Fact]
    public void The_empty_table_knows_nothing()
    {
        WarningMessageTable.Empty.Contains("W1001").ShouldBeFalse();
        Should.Throw<ArgumentException>(() => WarningMessageTable.Empty.Format("W1001", []));
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        Should.Throw<ArgumentNullException>(() => WarningMessageTable.Create(null!));
        Should.Throw<ArgumentNullException>(() => WarningMessageTable.Empty.Combine(null!));
        Should.Throw<ArgumentNullException>(() => WarningMessageTable.Empty.Format("W1001", null!));
    }
}
