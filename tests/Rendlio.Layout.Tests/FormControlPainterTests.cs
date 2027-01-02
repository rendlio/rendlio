using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using static Rendlio.Layout.Tests.ShapeTextMarkup;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.4, control by control: what a linked cell, a range of entries and a size make of one. What Excel 16.0.20625
/// prints of the same is where the numbers come from; <see cref="FormControlFixtureTests"/> holds a workbook of them
/// against Excel's own document.
/// </summary>
public sealed class FormControlPainterTests
{
    private static readonly ReportLocation Where = new("Form", "B2", "One");

    /// <summary>The cells of the sheet the controls are on: column A holds what a control is linked to, column C the entries.</summary>
    private static readonly CellValue?[] Links =
    [
        null,
        new CellValue.Number(0.0),
        new CellValue.Number(0.99),
        new CellValue.Number(2.9),
        new CellValue.Number(-1.0),
        new CellValue.Number(1e21),
        new CellValue.Boolean(true),
        new CellValue.Boolean(false),
        new CellValue.Error(CellError.NA),
        new CellValue.Error(CellError.Div0),
        Text("3"),
        Text("yes"),
    ];

    /// <summary>A check box follows its cell; what is neither a number nor TRUE, FALSE or #N/A leaves it as the file has it.</summary>
    [Theory]
    [InlineData(1, "off")]
    [InlineData(2, "off")]
    [InlineData(3, "off")]
    [InlineData(4, "on")]
    [InlineData(5, "on")]
    [InlineData(6, "on")]
    [InlineData(7, "on")]
    [InlineData(8, "off")]
    [InlineData(9, "mixed")]
    [InlineData(10, "own")]
    [InlineData(11, "on")]
    [InlineData(12, "own")]
    public void A_check_box_shows_what_its_cell_holds(int row, string expected)
    {
        foreach (FormControlState own in Enum.GetValues<FormControlState>())
        {
            string shown = Mark(Drawn(new FormControl(FormControlKind.CheckBox) { State = own, LinkedCell = $"$A${row}" }));

            shown.ShouldBe(expected == "own" ? own.ToString().ToLowerInvariant() : expected, own.ToString());
        }
    }

    /// <summary>Without a cell, or with one on a sheet that is gone, a check box keeps its state; an option button always does.</summary>
    [Fact]
    public void A_control_without_a_cell_of_its_own_keeps_its_state()
    {
        Mark(Drawn(new FormControl(FormControlKind.CheckBox) { State = FormControlState.On })).ShouldBe("on");
        Mark(Drawn(new FormControl(FormControlKind.CheckBox) { State = FormControlState.On, LinkedCell = "Gone!$A$1" })).ShouldBe("on");
        Mark(Drawn(new FormControl(FormControlKind.CheckBox) { State = FormControlState.On, LinkedCell = "Lists!$A$1" })).ShouldBe("off");
        Mark(Drawn(new FormControl(FormControlKind.OptionButton) { State = FormControlState.On, LinkedCell = "$A$1" })).ShouldBe("on");
        Mark(Drawn(new FormControl(FormControlKind.OptionButton) { LinkedCell = "$A$7" })).ShouldBe("off");
    }

    /// <summary>A drop-down shows the entry whose number its cell holds, without the fraction; the last for one past the end.</summary>
    [Theory]
    [InlineData(null, "Larch")]
    [InlineData(1, "")]
    [InlineData(3, "")]
    [InlineData(4, "Larch")]
    [InlineData(5, "")]
    [InlineData(6, "Box")]
    [InlineData(7, "Oak")]
    [InlineData(9, "")]
    [InlineData(10, "Larch")]
    [InlineData(11, "Steel")]
    public void A_drop_down_shows_the_entry_its_cell_names(int? row, string expected)
    {
        var control = new FormControl(FormControlKind.DropDown) { Chosen = 2, Entries = "$C$1:$C$6", LinkedCell = row is null ? null : $"$A${row}" };

        Words(Drawn(control)).ShouldBe(expected);
    }

    /// <summary>Entries come out of the first column, out of hidden rows too, from any sheet and through a name, each on one line.</summary>
    [Theory]
    [InlineData("C1:D6", "Oak|Larch|Steel||two lines|Box", "rendered")]
    [InlineData("Lists!$C$1:$C$2", "Elm|Yew", "rendered")]
    [InlineData("Trees", "Elm|Yew", "rendered")]
    [InlineData("trees", "Elm|Yew", "rendered")]
    [InlineData("Lists!$C$2:$C$4", "Yew||", "rendered")]
    [InlineData("Lists!#REF!", "", "rendered")]
    [InlineData("Broken", "", "rendered")]
    [InlineData("Gone!$C$1:$C$2", "", "rendered")]
    [InlineData(null, "", "rendered")]
    [InlineData("Moving", "", "unsupported")]
    [InlineData("NoSuchName", "", "unsupported")]
    public void A_list_takes_its_entries_from_the_cells_it_names(string? reference, string expected, string status)
    {
        (IReadOnlyList<IrOp> ops, FormControlPlan plan, FeatureEntry entry) = Laid(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = reference });

        string.Join('|', plan.Entries.Select(static one => string.Concat(one.Ops.OfType<IrTextOp>().Select(static op => op.Unicode)))).ShouldBe(expected);
        entry.Status.ToString().ToLowerInvariant().ShouldBe(status);
        ops.ShouldNotBeEmpty("its frame is there in any case");
    }

    /// <summary>
    /// Entries that stand in the file show as they are, each on one line. A reference goes before them, also one that
    /// names no cells (Excel 16.0, 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(null, "Fir|| A = 1 |twolines", "rendered")]
    [InlineData("Trees", "Elm|Yew", "rendered")]
    [InlineData("Lists!#REF!", "", "rendered")]
    [InlineData("Moving", "", "unsupported")]
    public void A_list_shows_the_entries_that_stand_in_the_file(string? reference, string expected, string status)
    {
        (_, FormControlPlan plan, FeatureEntry entry) = Laid(
            new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = reference, OwnEntries = ["Fir", "", " A = 1 ", "two\r\nlines"] });

        string.Join('|', plan.Entries.Select(static one => Words(one.Ops))).ShouldBe(expected);
        plan.Entries.ShouldAllBe(static one => one.Ops.OfType<IrTextOp>().Select(static op => op.YBaselinePt).Distinct().Count() < 2, "an entry is one line");
        entry.Status.ToString().ToLowerInvariant().ShouldBe(status);
    }

    /// <summary>They are chosen, counted and scrolled like entries of cells.</summary>
    [Fact]
    public void An_entry_of_the_file_is_chosen_by_its_number()
    {
        string[] own = [.. Enumerable.Range(1, 40).Select(static at => "own " + at.ToString(CultureInfo.InvariantCulture))];

        Words(Drawn(new FormControl(FormControlKind.DropDown) { OwnEntries = own, Chosen = 7 })).ShouldBe("own 7");
        Words(Drawn(new FormControl(FormControlKind.DropDown) { OwnEntries = own, Chosen = 7, LinkedCell = "$A$11" })).ShouldBe("own 3");
        Words(Drawn(new FormControl(FormControlKind.DropDown) { OwnEntries = own, Chosen = 7, LinkedCell = "$A$6" })).ShouldBe("own 40", "a number past the end");
        Words(Drawn(new FormControl(FormControlKind.DropDown) { OwnEntries = own })).ShouldBeEmpty();
        FormControlPlan list = Laid(new FormControl(FormControlKind.ListBox) { Rows = 6, OwnEntries = own, Value = 12, AllChosen = [14] }).Plan;
        (list.First, list.Count, list.Entries.Count, Words(list.Entries[1].Ops), list.Entries[1].IsChosen).ShouldBe((12, 40, 6, "own 14", true));
    }

    /// <summary>
    /// A text as long as a string may be, that a file puts into thousands of controls, is worked out once: as one string,
    /// as copies of it, and as the text of a name.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_reference_is_worked_out_once(bool copies)
    {
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutEngineRun.Messages));
        FormControlSheet sheet = Sheet(stage);
        string reference = string.Join(',', Enumerable.Repeat("Lists!$C$1:$C$2", 2_000));
        FormControl[] controls =
        [
            .. Enumerable.Range(0, 50).Select(_ =>
            {
                string own = copies ? new string(reference) : reference;
                return new FormControl(FormControlKind.DropDown) { Entries = own, LinkedCell = own };
            }),
        ];
        _ = Ask(controls[0]);

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (FormControl control in controls)
        {
            Ask(control).ShouldBe(2);
        }

        // Working one out takes hundreds of thousands of bytes.
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);

        int Ask(FormControl control)
        {
            _ = sheet.Cells.Linked(sheet.Sheet, control.LinkedCell);
            return sheet.Cells.Entries(sheet.Sheet, control, out bool _).ShouldNotBeNull().Count;
        }
    }

    /// <summary>A reference without a sheet means the one it is written on, and what is kept of it on one is not another's.</summary>
    [Fact]
    public void A_reference_means_the_cells_of_its_own_sheet()
    {
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutEngineRun.Messages));
        FormControlSheet sheet = Sheet(stage);
        FormControl control = new(FormControlKind.ListBox) { Entries = "$C$1:$C$2" };
        Sheet other = sheet.Cells.Entries(sheet.Sheet, new FormControl(FormControlKind.ListBox) { Entries = "Trees" }, out _).ShouldNotBeNull().Sheet;

        Text(sheet.Sheet).ShouldBe("Oak");
        Text(other).ShouldBe("Elm");

        string Text(Sheet from) => sheet.Cells.Text(sheet.Cells.Entries(from, control, out _).ShouldNotBeNull(), 1);
    }

    /// <summary>A list that allows several shows them all and does not ask its cell; any other has one at most.</summary>
    [Fact]
    public void A_list_frames_the_entries_that_are_chosen()
    {
        Chosen(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "$C$1:$C$6", Chosen = 2 }).ShouldBe([2]);
        Chosen(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "$C$1:$C$6", Chosen = 2, LinkedCell = "$A$11" }).ShouldBe([3]);
        Chosen(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "$C$1:$C$6" }).ShouldBeEmpty();
        Chosen(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "$C$1:$C$6", Chosen = 1, LinkedCell = "$A$11", AllChosen = [2, 5, 99] }).ShouldBe([2, 5]);

        static int[] Chosen(FormControl control) =>
            [.. Laid(control).Plan.Entries.Select(static (entry, at) => entry.IsChosen ? at + 1 : 0).Where(static at => at > 0)];
    }

    /// <summary>A list begins with the entry the file says, but leaves no row empty at its end.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 4)]
    [InlineData(94, 94)]
    [InlineData(95, 94)]
    [InlineData(int.MaxValue, 94)]
    [InlineData(-3, 0)]
    public void A_list_is_scrolled_as_far_as_it_goes(int value, int first)
    {
        FormControlPlan plan = Laid(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "Lists!$E$1:$E$100", Value = value }).Plan;

        plan.First.ShouldBe(first);
        plan.Entries.Count.ShouldBe(6);
        Words(plan.Entries[0].Ops).ShouldBe((first + 1).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A list has the rows that the file states and not those its height has room for: they fill it, and the chosen one
    /// is framed, also the last (Excel 16.0, 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(5)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(90)]
    public void A_list_has_as_many_rows_as_the_file_states(int rows)
    {
        const double height = 130.3;
        (IReadOnlyList<IrOp> ops, FormControlPlan plan, _) = Laid(
            new FormControl(FormControlKind.ListBox) { Rows = rows, Entries = "Lists!$E$1:$E$100", Chosen = rows }, height: height);
        double[] baselines = [.. ops.OfType<IrTextOp>().Select(static op => op.YBaselinePt).Distinct()];
        double[] lines = [.. ops.Where(static op => Colour(op) == 0x000000FFu && Edges(op)[0] == 0.0 && Edges(op)[2] > 100.0).Select(static op => Edges(op)[1])];

        (plan.Entries.Count, plan.Entries[^1].IsChosen, baselines.Length).ShouldBe((rows, true, rows));
        double pitch = (height - 0.5) / rows;
        for (int at = 1; at < rows; at++)
        {
            (baselines[at] - baselines[at - 1]).ShouldBe(pitch, 1e-6);
        }

        // The last row begins one row above the end of the list, and its frame ends there.
        lines.ShouldContain(at => Math.Abs(at - (0.2 + ((rows - 1) * pitch))) < 1e-6);
        lines.Max().ShouldBe(0.2 + ((rows - 1) * pitch) + Math.Max(0.0, pitch - 0.96), 0.3);
    }

    /// <summary>
    /// A list of no rows is a bold line, open on the side of its bar. It has no entry, and its thumb has the smallest size
    /// there is, where the first entry would be (Excel 16.0, 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(0, 15.0)]
    [InlineData(3, 40.0)]
    [InlineData(int.MaxValue, 115.4)]
    public void A_list_of_no_rows_is_a_bold_line(int value, double thumb)
    {
        (IReadOnlyList<IrOp> ops, FormControlPlan plan, FeatureEntry entry) = Laid(
            new FormControl(FormControlKind.ListBox) { OwnEntries = [.. Enumerable.Repeat("Oak", 12)], Chosen = 2, Value = value }, height: 130.3);
        double[][] bold = [.. ops.Where(static op => Colour(op) == 0x000000FFu).Select(Edges)
            .Where(static edges => Math.Min(edges[2] - edges[0], edges[3] - edges[1]) is > 0.9 and < 1.0)];

        plan.Entries.ShouldBeEmpty();
        ops.OfType<IrTextOp>().ShouldBeEmpty();
        string.Join(" | ", bold.Select(static edges => string.Join(' ', edges.Select(static edge => edge.ToString("0.##", CultureInfo.InvariantCulture)))))
            .ShouldBe("0 0 185.1 0.96 | 0 129.34 185.1 130.3 | 0 0 0.96 130.3");
        double[] shade = Edges(ops.Single(static op => Colour(op) == 0xA0A0A0FFu));
        shade[1].ShouldBe(thumb + 0.84, 0.3);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A list no higher than its own line, 0.5 pt, has no room for a row: it is drawn without one.</summary>
    [Theory]
    [InlineData(0.01, 0)]
    [InlineData(0.49, 0)]
    [InlineData(0.5, 0)]
    [InlineData(0.51, 6)]
    public void A_list_no_higher_than_its_line_has_no_row(double height, int rows)
    {
        IReadOnlyList<IrOp> ops = Drawn(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "Lists!$E$1:$E$9", Chosen = 1 }, height: height);

        ops.OfType<IrTextOp>().Count().ShouldBe(rows);
        ops.Where(static op => Colour(op) is not null).ShouldNotBeEmpty("its outline");
    }

    /// <summary>Of a list of more rows than there are dots every row is a line, and the thumb of a long list keeps its smallest size.</summary>
    [Theory]
    [InlineData(short.MaxValue, 12)]
    [InlineData(6, 1000)]
    [InlineData(6, 10_000)]
    public void A_long_list_and_a_list_of_many_rows_stay_in_their_box(int rows, int entries)
    {
        IReadOnlyList<IrOp> ops = Drawn(
            new FormControl(FormControlKind.ListBox) { Rows = rows, OwnEntries = [.. Enumerable.Repeat("Oak", entries)], Chosen = entries, Value = entries });
        double[][] shade = [.. ops.Where(static op => Colour(op) == 0xA0A0A0FFu).Select(Edges)];

        ops.Where(static op => Colour(op) is not null).Select(Edges).ShouldAllBe(static edges => edges[1] >= 0.0 && edges[3] <= 72.0 + 1e-9);
        shade.Length.ShouldBe(rows < entries ? 1 : 0);
        if (rows < entries)
        {
            double top = 14.9 + (42.2 * (entries - rows) / entries);
            (shade[0][3] - top).ShouldBe(1.8, 0.01);
        }
    }

    /// <summary>A gap in the upper line as wide as the words, and none without words. It goes by the square of the scale.</summary>
    [Fact]
    public void The_line_of_a_group_box_has_a_gap_for_its_words()
    {
        var titled = new FormControl(FormControlKind.GroupBox) { Text = Body(Paragraph(null, Run("Payment"))) };
        double words = Drawn(titled).OfType<IrTextOp>().Sum(static op => op.Glyphs.Sum(static glyph => glyph.AdvPt));

        Upper(Drawn(titled), 1.0).ShouldBe([(0.0, 6.0), (Round(14.0 + words), 200.0)]);
        Upper(Drawn(titled, scale: 0.5), 0.5).ShouldBe([(0.0, 3.0), (Round(3.0 + ((words + 8.0) * 0.5)), 200.0)]);
        Upper(Drawn(new FormControl(FormControlKind.GroupBox)), 1.0).ShouldBe([(0.0, 200.0)]);

        static (double, double)[] Upper(IReadOnlyList<IrOp> ops, double scale) =>
        [
            .. ops.OfType<IrFillRectOp>()
                .Where(line => line.Rect.Y == 0.0 && Math.Abs(line.Rect.H - (0.96 * scale)) < 1e-9)
                .Select(line => (Round(line.Rect.X / scale), Round((line.Rect.X + line.Rect.W) / scale))),
        ];

        static double Round(double value) => Math.Round(value, 6);
    }

    /// <summary>
    /// Words that are turned are outlines in the place of a text (FS-19 §7.5). Excel's Orientation turns those of a button; a
    /// file may turn those of every kind, and none loses them.
    /// </summary>
    [Theory]
    [InlineData(FormControlKind.Button)]
    [InlineData(FormControlKind.CheckBox)]
    [InlineData(FormControlKind.OptionButton)]
    [InlineData(FormControlKind.Label)]
    [InlineData(FormControlKind.GroupBox)]
    public void Words_that_are_turned_are_there_as_outlines(FormControlKind kind)
    {
        double[] upward = Letters(Turned(kind, 8), 1.0);
        (upward[3] - upward[1]).ShouldBeGreaterThan(upward[2] - upward[0]);
        upward.ShouldAllBe(static edge => edge > 0.0);
        upward[2].ShouldBeLessThan(200.0);
        upward[3].ShouldBeLessThan(72.0);

        // The title of a group box goes by the square of the scale, turned as well; the words of the others by the scale.
        (double right, double down) = kind == FormControlKind.GroupBox ? (7.2 * 0.5, -5.16 * 0.5) : (0.0, 0.0);
        double[] half = Letters(Turned(kind, 8), 0.5);
        half[0].ShouldBe((upward[0] - right) * 0.5, 1e-9);
        half[1].ShouldBe((upward[1] - down) * 0.5, 1e-9);

        static double[] Letters(FormControl control, double scale)
        {
            IReadOnlyList<IrOp> ops = Drawn(control, scale: scale);
            Words(ops).ShouldBeEmpty();
            return Edges(ops.OfType<IrFillPathOp>().Where(static path => Begun(path).Length == 8).ShouldHaveSingleItem());
        }
    }

    /// <summary>A long line of turned words costs what the page shows of it, and where it shows none there is no clip with nothing in it.</summary>
    [Theory]
    [InlineData(FormControlKind.Button)]
    [InlineData(FormControlKind.GroupBox)]
    public void A_page_has_the_turned_letters_of_a_control_that_it_shows(FormControlKind kind)
    {
        const int letters = 2_000;
        FormControl control = Turned(kind, letters);
        (double X, double Y)[] whole = Given(new IrRect(-1e4, -1e4, 2e4, 2e4));
        (double X, double Y)[] shown = Given(new IrRect(0.0, 0.0, 600.0, 40.0));

        whole.Length.ShouldBe(letters);
        whole.Where(static begun => begun.Y is > 0.0 and < 40.0).Except(shown).ShouldBeEmpty();
        shown.Length.ShouldBeInRange(10, 20, "a letter takes up 2.5 points and more of the line");
        Drawn(control, clip: new IrRect(190.0, 0.0, 10.0, 10.0)).Where(static op => op is IrSaveOp or IrClipRectOp).ShouldBeEmpty();

        (double X, double Y)[] Given(IrRect clip) =>
            [.. Drawn(control, clip: clip).OfType<IrFillPathOp>().Select(Begun).MaxBy(static path => path.Length)!];
    }

    /// <summary>The thumb stands where the value does, never outside; without anything to scroll there is none.</summary>
    [Theory]
    [InlineData(0, 100, 0, 0.0)]
    [InlineData(0, 100, 25, 0.25)]
    [InlineData(0, 100, 900, 1.0)]
    [InlineData(10, 20, 5, 0.0)]
    [InlineData(int.MinValue, int.MaxValue, int.MaxValue, 1.0)]
    [InlineData(5, 5, 5, null)]
    [InlineData(9, 2, 5, null)]
    public void The_thumb_of_a_scroll_bar_stands_at_its_value(int minimum, int maximum, int value, double? expected)
    {
        var control = new FormControl(FormControlKind.ScrollBar) { Minimum = minimum, Maximum = maximum, Value = value };

        Laid(control).Plan.Position.ShouldBe(expected);
        Laid(control with { LinkedCell = "$A$6" }).Plan.Position.ShouldBe(expected is null ? null : 1.0);
        Laid(control with { LinkedCell = "$A$12" }).Plan.Position.ShouldBe(expected);
    }

    /// <summary>
    /// Every kind at 100 %, 200 by 72 points: the colour and the edges of each area, worked out from the lengths that were
    /// read off Excel's prints.
    /// </summary>
    [Theory]
    [InlineData(
        FormControlKind.CheckBox,
        "000000 2.16 33.3 7.56 38.7|ffffff 2.64 33.78 7.08 38.22|000000 3.72 34.86 6.24 37.38")]
    [InlineData(
        FormControlKind.OptionButton,
        "000000 2.16 33.3 7.56 38.7|ffffff 2.64 33.78 7.08 38.22|000000 3.24 34.38 6.48 37.62")]
    [InlineData(
        FormControlKind.GroupBox,
        "000000 0 0 200 0.96|000000 0 0 0.96 72|000000 199.04 0 200 72|000000 0 71.04 200 72")]
    [InlineData(
        FormControlKind.Button,
        "ffffff 0.06 0.06 199.94 71.94|000000 0.06 0.06 199.94 71.94")]
    [InlineData(
        FormControlKind.DropDown,
        "000000 0 0 200 72|ffffff 0.12 0.12 199.88 71.88|f0f0f0 128.2 0 200 72|a0a0a0 199.76 0 200 72|a0a0a0 128.2 71.88 200 72|000000 146.15 27.115 182.05 46.025")]
    [InlineData(
        FormControlKind.ScrollBar,
        "ffffff 0 0 200 72|cccccc 72 0 128 72|666666 72 0 128 0.12|ffffff 83.2 0 94.28 72|aaaaaa 94.28 0 95.24 72|000000 95.24 0 95.36 72")]
    [InlineData(
        FormControlKind.Spinner,
        "f0f0f0 0 0 200 72|a0a0a0 199.88 0 200 72|a0a0a0 0 35.76 200 36|a0a0a0 0 71.88 200 72|000000 91 13.52 109 23.48|000000 91 49.52 109 59.48")]
    [InlineData(
        FormControlKind.ListBox,
        "000000 0 0 200 72|ffffff 0.12 0.12 199.88 71.88|"
        + "000000 0 12.1167 185 13.0767|000000 0 23.0733 185 24.0333|000000 0 12.1167 0.96 24.0333|000000 184.04 12.1167 185 24.0333|"
        + "ffffff 1.8 12.1167 6.1125 22.6167|000000 185 0 185.1 0.96|000000 185 71.04 185.1 72|"
        + "f0f0f0 185.1 0 200 14.9|f0f0f0 185.1 57.1 200 72|f0f0f0 185.1 14.9 200 38.8782|"
        + "a0a0a0 185.1 37.7982 200 38.7582|000000 185.1 38.7582 200 38.8782|c8c8c8 185.1 38.8782 200 57.1")]
    public void Every_kind_has_the_areas_that_Excel_gives_it(FormControlKind kind, string expected)
    {
        var control = new FormControl(kind)
        {
            State = FormControlState.On,
            Chosen = 2,
            Entries = kind == FormControlKind.ListBox ? "Lists!$E$1:$E$11" : null,
            Rows = 6,
            Horizontal = true,
            Value = 1,
            Maximum = 4,
        };
        if (kind == FormControlKind.ListBox)
        {
            control = control with { Value = 0 };
        }

        string drawn = string.Join('|', Drawn(control).Where(static op => Colour(op) is not null).Select(static op => string.Join(
            ' ',
            [
                (Colour(op)!.Value >> 8).ToString("x6", CultureInfo.InvariantCulture),
                .. Edges(op).Select(static edge => Math.Round(edge, 4).ToString(CultureInfo.InvariantCulture)),
            ])));

        drawn.ShouldBe(expected);
    }

    /// <summary>The bar of a list is narrower by the square of the scale, and has a thumb only when there are more entries than rows.</summary>
    [Fact]
    public void The_bar_of_a_list_goes_by_the_square_of_the_scale()
    {
        Bar("Lists!$E$1:$E$11", 1.0).ShouldBe((14.9, true));
        Bar("Lists!$E$1:$E$11", 0.5).ShouldBe((3.725, true));
        Bar("Lists!$E$1:$E$6", 1.0).ShouldBe((14.9, false));
        Bar(null, 1.0).ShouldBe((14.9, false));

        static (double Width, bool HasThumb) Bar(string? entries, double scale)
        {
            IReadOnlyList<IrOp> ops = Drawn(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = entries }, scale: scale);
            double[] end = Edges(ops.First(static op => Colour(op) == 0xF0F0F0FFu));
            return (Math.Round(end[2] - end[0], 6), ops.Any(static op => Colour(op) == 0xA0A0A0FFu));
        }
    }

    /// <summary>
    /// The track of a list is grey above its thumb and below it, as Excel prints one of twelve entries whose first three or
    /// five are above the list: where the grey begins and ends, and where the thumb ends, in points from the top.
    /// </summary>
    [Theory]
    [InlineData(0, 15.0, 15.0, 45.3)]
    [InlineData(3, 15.0, 27.6, 57.9)]
    [InlineData(5, 15.0, 35.9, 66.4)]
    public void The_track_of_a_list_is_grey_on_both_sides_of_its_thumb(int above, double from, double to, double end)
    {
        IReadOnlyList<IrOp> ops = Drawn(
            new FormControl(FormControlKind.ListBox) { Rows = 7, OwnEntries = [.. Enumerable.Repeat("Oak", 12)], Value = above }, height: 80.46);
        double[][] grey = [.. ops.Where(static op => Colour(op) == 0xC8C8C8FFu).Select(Edges)];
        double[] shade = Edges(ops.Single(static op => Colour(op) == 0xA0A0A0FFu));

        shade[3].ShouldBe(end, 0.3);
        grey.Length.ShouldBe(above is 0 or 5 ? 1 : 2);
        if (above > 0)
        {
            grey[0][1].ShouldBe(from, 0.3);
            grey[0][3].ShouldBe(to, 0.3);
        }

        if (above < 5)
        {
            grey[^1][1].ShouldBe(end, 0.3);
            grey[^1][3].ShouldBe(80.46 - 14.9, 1e-9);
        }
    }

    /// <summary>
    /// On a sheet in black and white a scroll bar with a thumb is light grey where it is white on any other, and one that
    /// has nothing to scroll is as ever (Excel 16.0.20625, 1 January 2027).
    /// </summary>
    [Theory]
    [InlineData(4, true, "F0F0F0 C8C8C8 666666 F0F0F0 A7A7A7 000000")]
    [InlineData(4, false, "FFFFFF CCCCCC 666666 FFFFFF AAAAAA 000000")]
    [InlineData(0, true, "F0F0F0 FFFFFF 666666")]
    public void A_scroll_bar_has_other_greys_in_black_and_white(int maximum, bool blackAndWhite, string expected)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = ShapeTextStage.Create(report);
        DrawingFrame frame = Frame(new FormControl(FormControlKind.ScrollBar) { Maximum = maximum, Value = 1 }) with { InBlackAndWhite = blackAndWhite };

        IReadOnlyList<IrOp> ops = FormControlPainter.Plan(frame, new IrRect(0.0, 0.0, 20.0, 200.0), Where, Sheet(stage), stage.Layout, report).ShouldNotBeNull()
            .Paint(new FrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 600.0, 800.0));

        string.Join(' ', ops.Select(static op => (Colour(op)!.Value >> 8).ToString("X6", CultureInfo.InvariantCulture))).ShouldBe(expected);
    }

    /// <summary>
    /// A line that would be thinner than 0.14 points on the paper is as wide as that, whatever the scale, and one without a
    /// width too; it stands where its own width puts it (Excel 16.0, 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(0.0, 1.0, 0.14)]
    [InlineData(8.504e-5, 1.0, 0.14)]
    [InlineData(0.1, 1.0, 0.14)]
    [InlineData(0.15, 1.0, 0.15)]
    [InlineData(0.2, 0.6, 0.14)]
    [InlineData(0.25, 0.6, 0.15)]
    [InlineData(0.05, 2.0, 0.14)]
    [InlineData(0.1, 2.0, 0.2)]
    [InlineData(4.0, 1.0, 4.0)]
    public void A_line_has_the_least_width_that_Excel_prints(double stated, double scale, double drawn)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = ShapeTextStage.Create(report);
        DrawingFrame frame = Frame(new FormControl(FormControlKind.CheckBox)) with { Box = new LegacyBox(null, Rgba.Black, stated) };
        IrStrokePathOp line = FormControlPainter.Plan(frame, new IrRect(10.0, 10.0, 100.0, 20.0), Where, Sheet(stage), stage.Layout, report).ShouldNotBeNull()
            .Paint(new FrameTransform(0.0, 0.0, scale), new IrRect(0.0, 0.0, 600.0, 800.0)).OfType<IrStrokePathOp>().First();

        line.WidthPt.ShouldBe(drawn, 1e-9);
        Edges(line)[0].ShouldBe((10.0 - (stated / 2.0)) * scale, 1e-9);
    }

    /// <summary>The white behind a chosen entry is as high in low rows as in high ones, and ends where the bar begins.</summary>
    [Fact]
    public void The_white_behind_a_chosen_entry_lies_over_its_frame()
    {
        // Seven rows in 76 points, 10.79 each; the entry is "two lines".
        IReadOnlyList<IrOp> ops = Drawn(new FormControl(FormControlKind.ListBox) { Rows = 7, Entries = "$C$1:$C$6", Chosen = 5 }, 30.0, 76.0);
        double[] line = Edges(ops.Last(static op => Colour(op) == 0x000000FFu && Edges(op)[3] - Edges(op)[1] > 10.0));
        double[] white = Edges(ops.Last(static op => Colour(op) == 0xFFFFFFFFu && Edges(op)[0] > 1.0 && Edges(op)[0] < 2.0));

        line[2].ShouldBe(15.0, 1e-9);
        white[2].ShouldBe(15.0, 1e-9);
        (white[3] - white[1]).ShouldBe(10.5, 1e-9);
        (line[3] - white[3]).ShouldBe((75.5 / 7.0) - 10.5, 1e-9);
    }

    /// <summary>
    /// Words that need more lines than there is room for: a label shows the line that begins in it as far as it goes, and a
    /// check box leaves that line out.
    /// </summary>
    [Fact]
    public void Only_a_label_cuts_its_last_line()
    {
        TextBody words = Body(Paragraph(null, Run(string.Join(' ', Enumerable.Repeat("words", 40)))));
        IReadOnlyList<IrOp> label = Drawn(new FormControl(FormControlKind.Label) { Text = words }, 60.0, 30.0);
        double lines = Feet(label)[^1] - Feet(label)[^2];

        Feet(label)[^1].ShouldBeInRange(30.0 - (0.5 * lines), 30.0 + lines);
        Feet(Drawn(new FormControl(FormControlKind.CheckBox) { Text = words }, 60.0, 30.0))[^1].ShouldBeLessThan(30.0);
        label.OfType<IrClipRectOp>().ShouldHaveSingleItem().Rect.ShouldBe(new IrRect(0.0, 0.0, 60.0, 30.0));

        static double[] Feet(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrTextOp>().Select(static op => op.YBaselinePt).Distinct().Order()];
    }

    /// <summary>What is not drawn has its entry in the report.</summary>
    [Fact]
    public void The_report_says_what_became_of_a_control()
    {
        FormControl check = new(FormControlKind.CheckBox) { Text = Body(Paragraph(null, Run("Week 1"))) };
        (string Name, DrawingFrame Frame, FeatureStatus Status, bool IsDrawn)[] rows =
        [
            ("drawn", Frame(check), FeatureStatus.Rendered, true),
            ("not set to print", Frame(check) with { PrintsWithSheet = false }, FeatureStatus.Skipped, false),
            ("a kind that is only named", Frame(check) with { Control = null }, FeatureStatus.Unsupported, false),
            ("a dashed line", Frame(check) with { Constructs = new PictureConstructs(["v:stroke/@dashstyle"]) }, FeatureStatus.Approximated, true),
            ("entries of a formula", Frame(new FormControl(FormControlKind.DropDown) { Entries = "Moving" }), FeatureStatus.Unsupported, true),
        ];

        foreach ((string name, DrawingFrame frame, FeatureStatus status, bool isDrawn) in rows)
        {
            var report = new ReportBuilder(LayoutEngineRun.Messages);
            using var stage = ShapeTextStage.Create(report);
            FormControlSheet sheet = Sheet(stage);
            (FormControlPainter.Plan(frame, new IrRect(0.0, 0.0, 200.0, 72.0), Where, sheet, stage.Layout, report) is not null).ShouldBe(isDrawn, name);
            Entry(report).Status.ShouldBe(status, name);
        }
    }

    /// <summary>Of all lists and drop-downs of a document so many entries are drawn and no more, and the report says so.</summary>
    [Fact]
    public void The_entries_of_one_document_have_an_end()
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = ShapeTextStage.Create(report);
        FormControlSheet sheet = Sheet(stage);
        DrawingFrame list = Frame(new FormControl(FormControlKind.ListBox) { Rows = 6, Entries = "Lists!$E$1:$E$100" });
        DrawingFrame drop = Frame(new FormControl(FormControlKind.DropDown) { Entries = "Lists!$E$1:$E$100", Chosen = 1 });
        sheet.Cells.Take(FormControlCells.MostRows - 7).ShouldBe(FormControlCells.MostRows - 7);

        int[] shown = [.. new[] { list, drop, drop, list }.Select(frame =>
            FormControlPainter.Plan(frame, new IrRect(0.0, 0.0, 200.0, 72.0), Where, sheet, stage.Layout, report).ShouldBeOfType<FormControlPlan>().Entries.Count)];

        shown.ShouldBe([6, 1, 0, 0]);
        FeatureEntry[] entries = [.. LayoutReport.Seal(report).Features.Where(static entry => entry.Id == Features.F_LAY_FormControl)];
        entries.ShouldContain(static entry => entry.Status == FeatureStatus.Unsupported && entry.Count == 2 && entry.Detail!.Contains("20,000", StringComparison.Ordinal));
    }

    /// <summary>A control as small as a dot or as large as a sheet, on a page of 10 or of 400 %: every number is finite, and nothing is without an area.</summary>
    [Theory]
    [InlineData(0.01, 0.01)]
    [InlineData(0.5, 400.0)]
    [InlineData(400.0, 0.5)]
    [InlineData(30.0, 20.0)]
    [InlineData(2e6, 1e8)]
    public void A_control_of_any_size_is_drawn(double width, double height)
    {
        foreach (FormControlKind kind in Enum.GetValues<FormControlKind>())
        {
            foreach ((double scale, int rows) in ((double, int)[])[(0.1, 6), (1.0, 6), (4.0, 6), (1.0, 0), (1.0, short.MaxValue)])
            {
                var control = new FormControl(kind)
                {
                    Rows = rows,
                    State = FormControlState.On,
                    Entries = "Lists!$E$1:$E$9",
                    Chosen = 1,
                    Maximum = 10,
                    Value = 5,
                    Text = Body(Paragraph(null, Run("Send"))),
                };

                foreach (IrOp op in Drawn(control, width, height, scale).Where(static op => Colour(op) is not null))
                {
                    double[] edges = Edges(op);
                    edges.ShouldAllBe(static edge => double.IsFinite(edge), $"{kind} {scale} {rows}");
                    (edges[2] > edges[0] && edges[3] > edges[1]).ShouldBeTrue($"{kind} {scale} {rows}: {op}");
                }
            }
        }
    }

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));

    private static DrawingFrame Frame(FormControl control) => new(
        DrawingFrameKind.FormControl,
        GraphicFrameContent.None,
        new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, new EmuVector(0L, 0L), new EmuVector(0L, 0L)),
        Name: "One",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true)
    {
        Control = control,
    };

    private static FormControlSheet Sheet(ShapeTextStage stage)
    {
        string?[] trees = ["Oak", "Larch", "Steel", null, "two\r\n lines", "Box"];
        Row[] rows =
        [
            .. Enumerable.Range(1, Links.Length).Select(row => TestSheets.PlainRow(
                row,
                [
                    .. Links[row - 1] is { } link ? [new Cell(new CellRef(row, 1), link, XfIndex: null, Formula: null)] : Array.Empty<Cell>(),
                    .. row <= trees.Length && trees[row - 1] is { } tree ? [new Cell(new CellRef(row, 3), Text(tree), null, null)] : Array.Empty<Cell>(),
                    new Cell(new CellRef(row, 4), Text("second column"), null, null),
                ]) with { Hidden = row == 2 }),
        ];
        Sheet form = TestSheets.Of(rows, name: "Form");
        Sheet lists = TestSheets.Of(
            [
                .. Enumerable.Range(1, 100).Select(static row => TestSheets.PlainRow(
                    row,
                    [
                        .. row <= 2 ? [new Cell(new CellRef(row, 3), Text(row == 1 ? "Elm" : "Yew"), null, null)] : Array.Empty<Cell>(),
                        new Cell(new CellRef(row, 5), new CellValue.Number(row), null, null),
                    ])),
            ],
            name: "Lists",
            index: 1);
        var workbook = new WorkbookModel(
            DateSystem.Date1900,
            [form, lists],
            [
                new DefinedName("Trees", null, "Lists!$C$1:$C$2", [new NameArea("Lists", NameAreaKind.Rectangle, new CellRange(new CellRef(1, 3), new CellRef(2, 3)))]),
                new DefinedName("Moving", null, "OFFSET(Lists!$C$1,0,0,2,1)", []),
                new DefinedName("Broken", null, "Lists!#REF!", []),
            ],
            DocProps: null,
            WorkbookDetections.None);
        var display = new CellDisplayFormatter(StyleTable.Synthetic, CultureSpec.EnUs, DateSystem.Date1900, new ReportBuilder(LayoutEngineRun.Messages));
        return new FormControlSheet(form, new FormControlCells(workbook, StyleTable.Synthetic, display));
    }

    private static (IReadOnlyList<IrOp> Ops, FormControlPlan Plan, FeatureEntry Entry) Laid(
        FormControl control, double width = 200.0, double height = 72.0, double scale = 1.0, IrRect? clip = null)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = ShapeTextStage.Create(report);
        FormControlPlan plan = FormControlPainter.Plan(
            Frame(control), new IrRect(0.0, 0.0, width, height), Where, Sheet(stage), stage.Layout, report).ShouldBeOfType<FormControlPlan>();
        return (plan.Paint(new FrameTransform(0.0, 0.0, scale), clip ?? new IrRect(0.0, 0.0, 600.0, 800.0)), plan, Entry(report));
    }

    private static IReadOnlyList<IrOp> Drawn(
        FormControl control, double width = 200.0, double height = 72.0, double scale = 1.0, IrRect? clip = null) =>
        Laid(control, width, height, scale, clip).Ops;

    /// <summary>A control whose words run upward in one line: the letter l, which is one contour in the bundled face.</summary>
    private static FormControl Turned(FormControlKind kind, int letters) => new(kind)
    {
        Text = Body(
            BodyProperties.Default with { Vertical = TextVertical.Vertical270, Wrap = TextWrap.None },
            Paragraph(null, Run(new string('l', letters)))),
    };

    /// <summary>Where the contours of a path begin.</summary>
    private static (double X, double Y)[] Begun(IrFillPathOp path) =>
        [.. path.Path.Where(static seg => seg.Cmd == 'M').Select(static seg => (seg.Args[0], seg.Args[1]))];

    private static FeatureEntry Entry(ReportBuilder report) =>
        LayoutReport.Seal(report).Features.Where(static entry => entry.Id == Features.F_LAY_FormControl).ShouldHaveSingleItem();

    private static string Words(IEnumerable<IrOp> ops) => string.Concat(ops.OfType<IrTextOp>().Select(static op => op.Unicode));

    /// <summary>The colours of a mark from the outside in: its line, its middle, and what is chosen.</summary>
    private static string Mark(IReadOnlyList<IrOp> ops) => ops.Select(Colour).ToArray() switch
    {
        [0x000000FFu, 0xFFFFFFFFu] => "off",
        [0x000000FFu, 0xFFFFFFFFu, 0x000000FFu] => "on",
        [0x000000FFu, 0x808080FFu] => "mixed",
        var other => string.Join(' ', other),
    };

    private static uint? Colour(IrOp op) => op switch
    {
        IrFillRectOp fill => fill.Rgba,
        IrFillPathOp path => path.Rgba,
        IrStrokePathOp line => line.Rgba,
        _ => null,
    };

    private static double[] Edges(IrOp op)
    {
        if (op is IrFillRectOp { Rect: var rect })
        {
            return [rect.X, rect.Y, rect.X + rect.W, rect.Y + rect.H];
        }

        IReadOnlyList<IrPathSeg> path = op is IrFillPathOp fill ? fill.Path : ((IrStrokePathOp)op).Path;
        double[] x = [.. path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0))];
        double[] y = [.. path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 1))];
        return [x.Min(), y.Min(), x.Max(), y.Max()];
    }
}
