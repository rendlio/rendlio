using System.Globalization;

namespace Rendlio.Ooxml;

/// <summary>
/// The two spellings of a DrawingML percentage: thousandths of a percent as a whole number
/// (<c>60000</c>, the common form of the format) and a number with a percent sign (<c>60%</c>, what
/// Excel writes into a strict workbook; FS-01 §2.3).
/// </summary>
/// <remarks>
/// <para>
/// Either spelling is read in either form of the format, as Excel reads them. Its rules for the
/// second: a sign and decimals are taken, a blank before the percent sign is not.
/// </para>
/// <para>
/// The numbers of a chart's own elements are no percentages of this kind. Excel writes a plain
/// <c>150</c> for <c>c:gapWidth</c> into a strict workbook too, and refuses to open one that says
/// <c>150%</c> there.
/// </para>
/// </remarks>
public static class DrawingMlPercentage
{
    /// <summary>The largest percentage whose thousandths a whole number of 32 bits holds.</summary>
    private const decimal Largest = int.MaxValue / 1000;

    /// <summary>Reads a percentage in thousandths of a percent.</summary>
    /// <param name="value">The attribute's value, or <see langword="null"/> when it is absent.</param>
    /// <returns>The percentage, or <see langword="null"/> when the value is absent or none.</returns>
    public static int? Read(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int thousandths))
        {
            return thousandths;
        }

        return value.EndsWith('%')
            && decimal.TryParse(
                value.AsSpan(0, value.Length - 1),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out decimal percent)
            && Math.Abs(percent) <= Largest
                ? (int)Math.Round(percent * 1000, MidpointRounding.AwayFromZero)
                : null;
    }
}
