using System.Globalization;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Runs a body under a current culture that formats numbers differently from the invariant one,
/// with a self-check that keeps it hostile.
/// </summary>
/// <remarks>
/// <para>
/// A <em>clone</em> of the invariant culture rather than a real one such as <c>de-DE</c>:
/// <c>InvariantGlobalization</c> is <see langword="true"/> repo-wide (Directory.Build.props) and
/// this project does not opt out, so every real culture name collapses to the invariant culture and
/// a test written against one would pass while asserting nothing. A clone needs no ICU data and
/// stays hostile. Same shape as <c>tests/Rendlio.Harness/HostileNumberCulture.cs</c>, written
/// locally because nothing project-references the harness — note that <em>that</em> project has
/// since opted out for FS-13 §3 step 5a's NFC, so it keeps the clone by preference rather than by
/// force. The shape is the same; the reason there is now the weaker of the two.
/// </para>
/// <para>
/// The self-check is the point: without it, "the formatter is culture-independent" and "the culture
/// was never hostile" produce the same green.
/// </para>
/// <para>
/// Its own file rather than a nested class, because three test classes need it —
/// <c>PdfOperandsTests</c> holds the leaf formatters to FS-07 §5 and §3,
/// <c>ClipNestingFixtureTests</c> holds an opaque content stream to FS-07 §8, and
/// <c>AlphaExtGStateFixtureTests</c> holds §5's <c>ca</c>/<c>CA</c> operands and the
/// <c>ExtGState</c> listing beside them. A second copy would be a helper that could stop being
/// hostile in one place only, which is the failure mode the self-check exists to catch.
/// </para>
/// </remarks>
internal static class HostileCulture
{
    /// <summary>Runs <paramref name="body"/> with a comma-decimal current culture.</summary>
    /// <param name="body">The assertions to run.</param>
    internal static void Run(Action body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimal();

            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
            Assert.Equal("!2,5", (-2.5).ToString(CultureInfo.CurrentCulture));

            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>The hostile culture: comma decimals, dot groups, and unusual signs.</summary>
    /// <returns>The culture.</returns>
    private static CultureInfo CommaDecimal()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
