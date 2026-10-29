namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §2.2's pinned COM settings — "these exact values, never varied" — asserted position by
/// position.
/// </summary>
/// <remarks>
/// <para>This class exists because of ADR-013's first recorded cost: IDispatch late binding has no
/// named arguments, so every value the FS pins is passed by ordinal and a miscounted slot is a
/// silent wrong argument rather than a red build. <c>IgnorePrintAreas</c> arriving where
/// <c>IncludeDocProperties</c> belongs would produce a whole corpus of baselines that print the wrong
/// ranges, with nothing anywhere reporting a fault — and the first thing anyone would compare them
/// against is a Rendlio Sheets render, which would then look wrong.</para>
/// <para>Read against the FS's own snippet, which is a code block rather than a table, so the values
/// are restated here as literals. That is a second copy and it is deliberate: what it buys is that a
/// change to the runner's arguments has to be argued against the FS's wording rather than merged as
/// a diff nobody reads twice.</para>
/// </remarks>
public sealed class PinnedExportSettingsTests
{
    [Fact]
    public void The_application_properties_are_the_FS_three_with_automation_security_first()
    {
        // AutomationSecurity FIRST is a requirement rather than a style: it has to be in force
        // before a path is handed to Excel, or a macro-bearing .xlsm could be opened under the
        // default policy. FS-13 §2.2 rule 2 makes macros-never-run the reason the oracle reflects
        // cached values at all, which is what matches Rendlio Sheets' own model (FS-11).
        (string Property, object Value)[] properties = PinnedExportSettings.ApplicationProperties;

        properties[0].ShouldBe(("AutomationSecurity", (object)3));
        properties[1].ShouldBe(("DisplayAlerts", (object)false));
        properties[2].ShouldBe(("AskToUpdateLinks", (object)false));

        PinnedExportSettings.AutomationSecurityForceDisable.ShouldBe(
            3,
            "msoAutomationSecurityForceDisable is 3; ADR-013 records that no interop assembly means "
                + "this enum is a hand-declared integer.");
    }

    [Fact]
    public void The_unattended_hygiene_properties_come_after_the_FS_three_and_never_before()
    {
        // Visible / EnableEvents / ScreenUpdating are not in FS-13 and are not corrections to it:
        // an export that popped a window or ran a workbook's Open handlers would not be an
        // unattended oracle. tools/fixture-verdicts already sets all three. They sit after the
        // pinned three so that the FS's own ordering is intact whatever is appended.
        PinnedExportSettings.ApplicationProperties
            .Skip(3)
            .Select(property => property.Property)
            .ShouldBe(["Visible", "EnableEvents", "ScreenUpdating"]);

        PinnedExportSettings.ApplicationProperties
            .Skip(3)
            .ShouldAllBe(property => property.Value.Equals(false));
    }

    [Fact]
    public void Workbooks_open_passes_the_FS_four_at_their_own_ordinals()
    {
        object?[] arguments = PinnedExportSettings.OpenArguments(@"C:\corpus\workbook.xlsx");

        arguments.Length.ShouldBe(
            PinnedExportSettings.OpenParameters.Length,
            "Workbooks.Open takes 15 parameters and late binding is positional, so a short array "
                + "shifts every argument after the gap.");

        At(arguments, "Filename").ShouldBe(@"C:\corpus\workbook.xlsx");
        At(arguments, "UpdateLinks").ShouldBe(0);
        At(arguments, "ReadOnly").ShouldBe(true);
        At(arguments, "IgnoreReadOnlyRecommended").ShouldBe(true);
        At(arguments, "CorruptLoad").ShouldBe(PinnedExportSettings.CorruptLoadNormal);
        PinnedExportSettings.CorruptLoadNormal.ShouldBe(0, "xlNormalLoad is 0.");
    }

    [Fact]
    public void Every_open_slot_the_FS_leaves_unstated_is_missing_rather_than_defaulted()
    {
        // Type.Missing is what makes an omitted COM argument omitted. A null in one of these slots
        // is a value — Excel would read it as an explicit "no password", "no origin", "no
        // converter" — and the FS says nothing about any of them.
        object?[] arguments = PinnedExportSettings.OpenArguments("x.xlsx");

        foreach (string parameter in (string[])
            ["Format", "Password", "WriteResPassword", "Origin", "Delimiter", "Editable", "Converter", "Local"])
        {
            At(arguments, parameter).ShouldBe(Type.Missing, parameter);
        }

        // The two this project adds beyond the FS, both false and both named in the settings' own
        // remarks: a read-only open must not fall back to the notify queue on an unattended rig,
        // and a corpus file has no business in the operator's recent-documents list.
        At(arguments, "Notify").ShouldBe(false);
        At(arguments, "AddToMru").ShouldBe(false);
    }

    [Fact]
    public void Export_as_fixed_format_passes_the_FS_five_at_their_own_ordinals()
    {
        object?[] arguments = PinnedExportSettings.ExportArguments(@"C:\oracle\PUB-0001.pdf");

        arguments.Length.ShouldBe(PinnedExportSettings.ExportParameters.Length);

        Export(arguments, "Type").ShouldBe(PinnedExportSettings.FixedFormatTypePdf);
        Export(arguments, "Filename").ShouldBe(@"C:\oracle\PUB-0001.pdf");
        Export(arguments, "Quality").ShouldBe(PinnedExportSettings.FixedFormatQualityStandard);
        Export(arguments, "IncludeDocProperties").ShouldBe(false);
        Export(arguments, "IgnorePrintAreas").ShouldBe(false);
        Export(arguments, "OpenAfterPublish").ShouldBe(false);

        PinnedExportSettings.FixedFormatTypePdf.ShouldBe(0, "xlTypePDF is 0.");
        PinnedExportSettings.FixedFormatQualityStandard.ShouldBe(0, "xlQualityStandard is 0.");
    }

    [Fact]
    public void From_and_to_are_omitted_in_place_so_the_arguments_after_them_do_not_shift()
    {
        // "From/To omitted => all pages, whole workbook". Omitted means Type.Missing in slots 6 and
        // 7 — not absent from the array. Dropping them would land OpenAfterPublish's `false` in
        // From, which Excel reads as a page number, and every baseline would be one page long.
        object?[] arguments = PinnedExportSettings.ExportArguments("out.pdf");

        Export(arguments, "From").ShouldBe(Type.Missing);
        Export(arguments, "To").ShouldBe(Type.Missing);
        Export(arguments, "FixedFormatExtClassPtr").ShouldBe(Type.Missing);
    }

    [Fact]
    public void The_parameter_lists_are_the_com_signatures_and_carry_no_duplicates()
    {
        // Self-check for every assertion above: they look a value up by parameter NAME, so a list
        // with a repeated or missing name would find the wrong slot and still pass.
        PinnedExportSettings.OpenParameters.Length.ShouldBe(15);
        PinnedExportSettings.OpenParameters.Distinct(StringComparer.Ordinal).Count().ShouldBe(15);
        PinnedExportSettings.OpenParameters[0].ShouldBe("Filename");
        PinnedExportSettings.OpenParameters[^1].ShouldBe("CorruptLoad");

        PinnedExportSettings.ExportParameters.Length.ShouldBe(9);
        PinnedExportSettings.ExportParameters.Distinct(StringComparer.Ordinal).Count().ShouldBe(9);
        PinnedExportSettings.ExportParameters[0].ShouldBe("Type");
    }

    [Fact]
    public void Both_argument_builders_refuse_a_null_path()
    {
        Should.Throw<ArgumentNullException>(() => PinnedExportSettings.OpenArguments(null!));
        Should.Throw<ArgumentNullException>(() => PinnedExportSettings.ExportArguments(null!));
    }

    private static object? At(object?[] arguments, string parameter) =>
        arguments[Array.IndexOf(PinnedExportSettings.OpenParameters, parameter)];

    private static object? Export(object?[] arguments, string parameter) =>
        arguments[Array.IndexOf(PinnedExportSettings.ExportParameters, parameter)];
}
