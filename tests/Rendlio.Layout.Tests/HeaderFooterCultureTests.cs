using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-03 §11: a header is a function of the model and the options, and the host's
/// ambient culture is neither of them. Every §11.2 code that spells a number, a date or a time is
/// driven once under the ordinary culture and once under one whose decimal separator, group
/// separator, negative sign, date pattern and time separator are each something else, and the two
/// runs are compared as canonical IR bytes (FS-08 §6) — which is every glyph advance and every
/// coordinate as well as every character of text.
/// </summary>
/// <remarks>
/// <para>
/// <b>The hostile culture is synthesised, not named.</b> This repo builds under
/// <c>InvariantGlobalization</c> (<c>Directory.Build.props</c>), so <c>new CultureInfo("de-DE")</c>
/// collapses to the invariant culture and a theory over named cultures would assert nothing. A clone
/// of the invariant culture with its separators rewritten is hostile on any box and under any ICU
/// build, which is also what makes this row mean the same thing on the Linux runner —
/// <c>docs/DEVELOPMENT.md</c> §6 row 3 is that the ICU data differs between the two.
/// </para>
/// <para>
/// <b>What could break here, concretely.</b> <c>&amp;P-5</c> on logical page 1 is <c>-4</c>, and a
/// negative sign is the one piece of §11's output a culture can rewrite without changing its length:
/// <c>HeaderFooterFields.Number</c> passing <see cref="CultureInfo.CurrentCulture"/> instead of
/// <see cref="CultureInfo.InvariantCulture"/> prints <c>!4</c> under the culture below. <c>&amp;D</c>
/// and <c>&amp;T</c> are the other half — §11.2 formats them "per FS-02 short-date for the render
/// culture", which is <see cref="RenderOptions.Culture"/>, and the ambient one has no say.
/// </para>
/// </remarks>
public sealed class HeaderFooterCultureTests
{
    /// <summary>
    /// Every §11.2 code that renders a number, a date or a time, plus rule 4's size so the tokenizer's
    /// own digit parsing is in the pass too: a negative page offset, the physical total, the date, the
    /// time, the file name and the sheet name.
    /// </summary>
    private const string Header = "&L&12Page &P-5 of &N&C&D &T&R&F | &A";

    [Fact]
    public void The_whole_of_section_11_serialises_the_same_bytes_under_a_hostile_ambient_culture()
    {
        // FS-00 §3 R4's double-run diff, taken across a culture change rather than across time: the
        // canonical IR carries the text, the sizes and every coordinate, so one comparison covers the
        // field expansions, the tokenizer's size digits and the JSON's own number spelling.
        byte[] ordinary = IrJson.WriteUtf8(Layout().Ir);
        byte[] hostile = InHostileCulture(static () => IrJson.WriteUtf8(Layout().Ir));

        hostile.ShouldBe(ordinary);
    }

    [Fact]
    public void A_negative_page_number_keeps_its_ASCII_sign_and_the_date_stays_the_render_cultures()
    {
        // Named separately from the byte comparison because the byte comparison alone cannot say
        // *which* spelling both runs agreed on — two runs that both printed "!4" would pass it.
        string[] ordinary = Texts(Layout());
        string[] hostile = InHostileCulture(static () => Texts(Layout()));

        ordinary.ShouldBe(["Page -4 of 1", "1/1/2000 00:00:00", "input.xlsx | Sheet1"]);
        hostile.ShouldBe(ordinary);
    }

    [Fact]
    public void The_hostile_culture_is_hostile_to_the_three_things_section_11_prints()
    {
        // Non-vacuity: if a future runtime or a future InvariantGlobalization setting stopped this
        // culture from biting, the two rows above would pass while asserting nothing. Each line below
        // is a spelling the two rows would have caught, taken through the BCL rather than the engine.
        (string Negative, string Fraction, string Date, string Time) hostile = InHostileCulture(static () => (
            (-4).ToString(CultureInfo.CurrentCulture),
            0.063.ToString(CultureInfo.CurrentCulture),
            new DateTime(2000, 1, 2, 3, 4, 5, DateTimeKind.Unspecified).ToString("d", CultureInfo.CurrentCulture),
            new DateTime(2000, 1, 2, 3, 4, 5, DateTimeKind.Unspecified).ToString("T", CultureInfo.CurrentCulture)));

        hostile.Negative.ShouldBe("!4");
        hostile.Fraction.ShouldBe("0,063");
        hostile.Date.ShouldBe("2000#02#01");
        hostile.Time.ShouldBe("05@04@03");
    }

    /// <summary>A Letter-portrait worksheet whose odd header is <see cref="Header"/>, laid out on its own.</summary>
    private static LayoutResult Layout()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]) with
        {
            Print = PageSetupRun.Print() with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = Header },
            },
        };

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        var inputs = new LayoutInputs(
            Styles([Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));

        return new LayoutEngine(inputs).Layout(
            new WorkbookModel(DateSystem.Date1900, [sheet], [], null, WorkbookDetections.None),
            LayoutEngineRun.Options,
            report);
    }

    /// <summary>The layer-8 text of the one page, in paint order.</summary>
    private static string[] Texts(LayoutResult result) =>
    [
        .. result.Ir.Pages.ShouldHaveSingleItem().Ops
            .Skip(PageAssembly.FrameOpCount)
            .OfType<IrTextOp>()
            .Select(static op => op.Unicode),
    ];

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that spells numbers, dates and times differently,
    /// then restores the original. <see cref="CultureInfo.CurrentCulture"/> is ambient to this
    /// execution context alone, so a concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under it.</param>
    /// <returns>The body's result.</returns>
    private static T InHostileCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            culture.DateTimeFormat.DateSeparator = "#";
            culture.DateTimeFormat.TimeSeparator = "@";
            culture.DateTimeFormat.ShortDatePattern = "yyyy'#'dd'#'MM";
            culture.DateTimeFormat.LongTimePattern = "ss'@'mm'@'HH";
            CultureInfo.CurrentCulture = culture;

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
