using System.Reflection;
using System.Runtime.InteropServices;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// Keeps Excel from calculating while one workbook is printed with its stored values (FS-13 §2.2 rule 4),
/// and puts both settings back.
/// </summary>
/// <param name="get">Reads a property of the application.</param>
/// <param name="set">Sets one.</param>
/// <remarks>
/// <para>Two settings and not one. With calculation held, Excel strikes every value through that it would
/// have calculated again, on paper too. Nobody who opens the workbook sees those lines, so the PDF would
/// hold something that is not in the file.</para>
/// <para>The application is reached through two delegates because the rig that owns it runs only where an
/// Excel is, and what is set, in which order, and what is put back can be asserted anywhere.</para>
/// </remarks>
internal sealed class HeldCalculation(Func<string, object?> get, Action<string, object> set)
{
    /// <summary>The application property that decides when a workbook is calculated.</summary>
    internal const string Calculation = "Calculation";

    /// <summary>The application property that strikes values through that were not calculated again.</summary>
    internal const string StaleValues = "FormatStaleValues";

    private object? _staleValues;

    /// <summary>Holds calculation. A workbook must be open.</summary>
    /// <returns>Null, or what a person has to know about the page this Excel is going to print.</returns>
    internal string? Hold()
    {
        set(Calculation, PinnedExportSettings.CalculationManual);
        try
        {
            _staleValues = get(StaleValues);
            set(StaleValues, false);
            return null;
        }
        catch (Exception ex) when (IsMissing(ex))
        {
            // An Excel from before the setting has nothing to strike through with. One that has it and
            // will not change it prints the lines, so the run says it instead of staying silent.
            return "this Excel does not let " + StaleValues + " be switched off, so values it held back may"
                + " be printed struck through";
        }
    }

    /// <summary>Puts both settings back as they were.</summary>
    internal void Release()
    {
        if (_staleValues is { } before)
        {
            Restore(StaleValues, before);
            _staleValues = null;
        }

        Restore(Calculation, PinnedExportSettings.CalculationAutomatic);
    }

    private void Restore(string property, object value)
    {
        try
        {
            set(property, value);
        }
        catch (Exception ex) when (IsMissing(ex))
        {
            // Only an instance that is already gone refuses this, and the attempt's own outcome says so.
        }
    }

    private static bool IsMissing(Exception ex) =>
        ex is COMException or TargetInvocationException or MissingMemberException;
}
