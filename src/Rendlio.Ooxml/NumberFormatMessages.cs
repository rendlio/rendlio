using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-02's warning table, adapted for the report. <c>Rendlio.NumberFormats</c> is a leaf library
/// (FS-00 §4) and publishes its rows as plain triples; FS-02 §1 consequence 2 puts the
/// <see cref="WarningMessageTable"/> construction in "the referencing project", and this is it.
/// </summary>
/// <remarks>
/// <para><b>Derived, never transcribed.</b> Every row comes from
/// <see cref="NumberFormatWarnings.Rows"/> — wording and severity alike — so FS-02 stays the single
/// owner of both columns. That is the whole point of the adapter: <c>SecurityWarnings</c> can
/// transcribe FS-12's table because FS-12's module publishes none of its own, while FS-02's does,
/// and a second copy of W2103's row here would make <see cref="WarningMessageTable.Combine"/> throw
/// the moment the engine composed the two ("registered exactly once", <c>NumberFormatWarnings</c>).
/// This is also why FS-01's own table does not carry W2103: FS-00 §8 gives W2100–W2199 to FS-02,
/// and <c>ParseWarnings</c> is checked row-for-row against FS-01's "Warning codes" section.</para>
/// <para><b>Every row is a valid composite format string.</b> W2110's either/or reaches this table
/// brace-escaped — FS-02 publishes <c>System format [$-{{F800|F400}}] expanded to fixed pattern</c>,
/// which <see cref="WarningMessageTable.Format"/> renders as <c>[$-{F800|F400}]</c> with no argument
/// to supply. The single-brace spelling FS-02 published first was a malformed hole and threw when
/// §15 rule 2 raised it; the repair is in FS-02's own table (a maintainer decision), which is what keeps this
/// adapter free of it — repairing published wording here would have been an adapter inventing an FS
/// edit.</para>
/// </remarks>
public static class NumberFormatMessages
{
    /// <summary>
    /// The FS-02 warning-code table (W2100–W2199), built from the rows that module publishes.
    /// Compose it with the other modules' tables through <see cref="WarningMessageTable.Combine"/>
    /// before handing the result to <see cref="ReportBuilder"/>.
    /// </summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
        NumberFormatWarnings.Rows.Select(static row => new WarningMessageDefinition(row.Code, row.Template)));

    /// <summary>
    /// The severity FS-02's table assigns a code, as <see cref="ReportBuilder.Warn"/> wants it.
    /// </summary>
    /// <param name="code">A W21xx code.</param>
    /// <returns>The severity from FS-02's own row.</returns>
    /// <exception cref="ArgumentException">
    /// The code is not one FS-02 publishes. Looking a severity up rather than spelling it at the
    /// emit site is deliberate for this range: FS-02 owns the column, and a literal here would be a
    /// second, unversioned copy of it.
    /// </exception>
    public static WarningSeverity Severity(string code)
    {
        foreach (NumberFormatWarning row in NumberFormatWarnings.Rows)
        {
            if (string.Equals(row.Code, code, StringComparison.Ordinal))
            {
                return row.Severity switch
                {
                    DiagnosticSeverity.Info => WarningSeverity.Info,
                    DiagnosticSeverity.Warn => WarningSeverity.Warn,
                    _ => throw new ArgumentException(
                        $"FS-02 gives '{code}' severity '{row.Severity}', which FS-09's vocabulary "
                            + "does not name. Map it in FS-02's DiagnosticSeverity first.",
                        nameof(code)),
                };
            }
        }

        throw new ArgumentException(
            $"Warning code '{code}' is not in FS-02's table. FS-00 §8 gives W2100–W2199 to FS-02; "
                + "add the row to NumberFormatWarnings, beside FS-02's own table.",
            nameof(code));
    }
}
