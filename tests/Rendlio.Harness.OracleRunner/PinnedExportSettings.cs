namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// FS-13 §2.2's pinned COM settings, as data.
/// </summary>
/// <remarks>
/// <para><strong>Why the settings are a table and not literals at the call site.</strong> ADR-013
/// records the cost of late binding in three lines, and the first is the one that matters here:
/// IDispatch has no named arguments, so <c>Workbooks.Open</c>'s fifteen parameters are passed by
/// ordinal with <c>Type.Missing</c> in the gaps, and a miscounted position is a silent wrong argument
/// rather than a compile error. FS-13 §2.2 calls these values "these exact values, never varied" —
/// they are specification. Holding them as data means a test asserts the ordinals and the values
/// without a licensed Excel anywhere near it, which is the one thing review alone cannot do.</para>
/// <para><strong>The enum constants are hand-declared integers</strong>, per ADR-013: no interop
/// assembly means no <c>MsoAutomationSecurity</c> or <c>XlFixedFormatType</c> to name them, so each
/// carries the spelled-out Office name beside it.</para>
/// </remarks>
internal static class PinnedExportSettings
{
    /// <summary><c>msoAutomationSecurityForceDisable</c> — macros NEVER run (FS-13 §2.2).</summary>
    internal const int AutomationSecurityForceDisable = 3;

    /// <summary><c>xlNormalLoad</c> — no repair pass and no salvage attempt.</summary>
    internal const int CorruptLoadNormal = 0;

    /// <summary><c>xlTypePDF</c> — the export format.</summary>
    internal const int FixedFormatTypePdf = 0;

    /// <summary><c>xlQualityStandard</c>.</summary>
    internal const int FixedFormatQualityStandard = 0;

    /// <summary><c>xlCalculationAutomatic</c>: Excel's own default, and every ordinary export's.</summary>
    internal const int CalculationAutomatic = -4105;

    /// <summary><c>xlCalculationManual</c>: a workbook that reads the clock keeps its stored values.</summary>
    internal const int CalculationManual = -4135;

    /// <summary><c>xlPaperLetter</c>: the paper of a sheet that names none.</summary>
    internal const int PaperLetter = 1;

    /// <summary>FS-13 §2.2 rule 1's per-file timeout.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(300);

    /// <summary>
    /// The <c>Application</c> properties set before any file is named, in the order they are set.
    /// </summary>
    /// <remarks>
    /// <c>AutomationSecurity</c> is first and that ordering is a requirement, not a style: it has to
    /// be in force before a path is handed to Excel, or a macro-bearing workbook could be opened
    /// under the default policy. The three after the FS's own three are hygiene the FS does not name
    /// and <c>tools/fixture-verdicts</c> already applies — an export that popped a window or ran a
    /// workbook's open-event handlers would not be an unattended oracle.
    /// </remarks>
    internal static readonly (string Property, object Value)[] ApplicationProperties =
    [
        ("AutomationSecurity", AutomationSecurityForceDisable),
        ("DisplayAlerts", false),
        ("AskToUpdateLinks", false),
        ("Visible", false),
        ("EnableEvents", false),
        ("ScreenUpdating", false),
    ];

    /// <summary>
    /// <c>Workbooks.Open</c>'s parameters in ordinal order, so a reader can count them against the
    /// argument array without an interop assembly to look them up in.
    /// </summary>
    internal static readonly string[] OpenParameters =
    [
        "Filename",
        "UpdateLinks",
        "ReadOnly",
        "Format",
        "Password",
        "WriteResPassword",
        "IgnoreReadOnlyRecommended",
        "Origin",
        "Delimiter",
        "Editable",
        "Notify",
        "Converter",
        "AddToMru",
        "Local",
        "CorruptLoad",
    ];

    /// <summary>
    /// <c>Workbook.ExportAsFixedFormat</c>'s parameters in ordinal order.
    /// </summary>
    /// <remarks>
    /// <c>From</c> and <c>To</c> are positions 4 and 5 and FS-13 §2.2 omits both — "From/To omitted
    /// =&gt; all pages, whole workbook". Omitted means <c>Type.Missing</c> in those two slots, not
    /// absent from the array: the arguments after them would otherwise shift up two places and
    /// <c>OpenAfterPublish</c> would arrive as <c>IncludeDocProperties</c>.
    /// </remarks>
    internal static readonly string[] ExportParameters =
    [
        "Type",
        "Filename",
        "Quality",
        "IncludeDocProperties",
        "IgnorePrintAreas",
        "From",
        "To",
        "OpenAfterPublish",
        "FixedFormatExtClassPtr",
    ];

    /// <summary>
    /// The argument array for <c>Workbooks.Open</c>, positional, with FS-13 §2.2's four named values
    /// and <see cref="Type.Missing"/> everywhere the FS says nothing.
    /// </summary>
    /// <param name="workbookPath">Absolute path of the workbook.</param>
    /// <returns>Fifteen arguments, matching <see cref="OpenParameters"/> position for position.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbookPath"/> is null.</exception>
    /// <remarks>
    /// <c>UpdateLinks: 0</c>, <c>ReadOnly: true</c>, <c>IgnoreReadOnlyRecommended: true</c>,
    /// <c>CorruptLoad: xlNormalLoad</c> are the FS's. <c>Notify: false</c> and <c>AddToMru: false</c>
    /// are not in the FS and are not corrections to it: a read-only open that fell back to the file
    /// notification queue would block an unattended run on a dialog, and a corpus file has no
    /// business in the operator's recent-documents list. Both are what
    /// <c>tools/fixture-verdicts</c> already passes.
    /// </remarks>
    internal static object?[] OpenArguments(string workbookPath)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);

        return
        [
            workbookPath,           // Filename
            0,                      // UpdateLinks
            true,                   // ReadOnly
            Type.Missing,           // Format
            Type.Missing,           // Password
            Type.Missing,           // WriteResPassword
            true,                   // IgnoreReadOnlyRecommended
            Type.Missing,           // Origin
            Type.Missing,           // Delimiter
            Type.Missing,           // Editable
            false,                  // Notify
            Type.Missing,           // Converter
            false,                  // AddToMru
            Type.Missing,           // Local
            CorruptLoadNormal,      // CorruptLoad
        ];
    }

    /// <summary>
    /// The argument array for <c>Workbook.ExportAsFixedFormat</c>, positional, exactly as FS-13 §2.2
    /// pins it.
    /// </summary>
    /// <param name="pdfPath">Absolute path the PDF is written to.</param>
    /// <returns>Nine arguments, matching <see cref="ExportParameters"/> position for position.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdfPath"/> is null.</exception>
    internal static object?[] ExportArguments(string pdfPath)
    {
        ArgumentNullException.ThrowIfNull(pdfPath);

        return
        [
            FixedFormatTypePdf,             // Type
            pdfPath,                        // Filename
            FixedFormatQualityStandard,     // Quality
            false,                          // IncludeDocProperties
            false,                          // IgnorePrintAreas
            Type.Missing,                   // From — omitted => from the first page
            Type.Missing,                   // To   — omitted => to the last
            false,                          // OpenAfterPublish
            Type.Missing,                   // FixedFormatExtClassPtr
        ];
    }
}
