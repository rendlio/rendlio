using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Recalc;

/// <summary>The formulas of one workbook in the shim (FS-11 §5.2).</summary>
internal sealed class NativeFormulaCalculation : IFormulaCalculation
{
    private readonly NativeRecalcEngine _engine;
    private readonly ShimFormulasHandle _handle;

    /// <summary>The texts the shim asked for last, for the next call.</summary>
    private byte[] _texts = [];

    private NativeFormulaCalculation(NativeRecalcEngine engine, ShimFormulasHandle handle, FormulaFacts facts)
    {
        _engine = engine;
        _handle = handle;
        Facts = facts;
    }

    public FormulaFacts Facts { get; }

    /// <summary>Hands the workbook over, without the saved result of any formula.</summary>
    internal static NativeFormulaCalculation Load(
        NativeRecalcEngine engine,
        ShimEngineHandle native,
        WorkbookModel model,
        IReadOnlyList<FormulaCell> formulas,
        Action checkpoint)
    {
        WireWriter request = Request(model, formulas);
        ReadOnlySpan<byte> blob = request.Written;
        int status = ShimAbi.LoadFormulas(native, blob, (nuint)blob.Length, out nint loaded);
        if (status != ShimAbi.Ok)
        {
            throw engine.Fault(status, "rendlio_recalc_v1_load_formulas");
        }

        ShimFormulasHandle handle = new();
        handle.Adopt(loaded);
        try
        {
            while (true)
            {
                checkpoint();
                status = ShimAbi.ReadFormulas(handle, out RBuf buffer);
                byte[] facts = ShimAbi.Drain(ref buffer);
                if (status != ShimAbi.Ok)
                {
                    throw engine.Fault(status, "rendlio_recalc_v1_read_formulas");
                }

                if (facts.Length > 0)
                {
                    return new NativeFormulaCalculation(engine, handle, ReadFacts(facts));
                }
            }
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public IReadOnlyList<CalculatedCell> Calculate(int formulas, TextFunction text)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(formulas);
        ArgumentNullException.ThrowIfNull(text);
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);

        List<CalculatedCell> cells = [];
        do
        {
            _texts = CalculateTo(cells, formulas, _texts, text);
        }
        while (_texts.Length > 0 && cells.Count < formulas);

        return cells;
    }

    /// <summary>One call: its results go to <paramref name="cells"/>, and the texts it asks for come back.</summary>
    private byte[] CalculateTo(List<CalculatedCell> cells, int formulas, byte[] texts, TextFunction text)
    {
        int status = ShimAbi.Calculate(_handle, (uint)formulas, texts, (nuint)texts.Length, out RBuf buffer);
        byte[] payload = ShimAbi.Drain(ref buffer);
        if (status != ShimAbi.Ok)
        {
            throw status == ShimAbi.ErrRefused
                ? new RecalcEngineException(status, _engine.ReadLastError())
                : _engine.Fault(status, "rendlio_recalc_v1_calculate");
        }

        WireReader reader = new(payload, "calculated cells");
        reader.ExpectMagic(ShimWire.MagicResults);
        byte[] written = Write(ref reader, text);
        var places = new SheetCell[reader.Bounded()];
        for (int i = 0; i < places.Length; i++)
        {
            places[i] = Place(ref reader);
        }

        List<EngineValue> values = new(places.Length);
        NativeRecalcEngine.ReadValues(reader.Rest(), places.Length, values);
        for (int i = 0; i < places.Length; i++)
        {
            cells.Add(new CalculatedCell(places[i], values[i]));
        }

        return written;
    }

    /// <summary>The answers to the texts that were asked for, or nothing when there are none.</summary>
    private static byte[] Write(ref WireReader reader, TextFunction text)
    {
        int count = reader.Bounded();
        if (count == 0)
        {
            return [];
        }

        WireWriter writer = new(ShimWire.MagicTexts);
        writer.UInt32((uint)count);
        for (int i = 0; i < count; i++)
        {
            EngineValue value = reader.UInt8() == ShimWire.TextOfNumber
                ? EngineValue.OfNumber(reader.Double())
                : EngineValue.OfText(reader.Utf8String());
            switch (text(value, reader.Utf8String()))
            {
                case { Kind: EngineValueKind.Text, Text: { } written }:
                    writer.UInt8(ShimWire.TextWritten);
                    writer.Utf8(written);
                    break;

                case { Kind: EngineValueKind.Error, Error: CellError.Value }:
                    writer.UInt8(ShimWire.TextIsError);
                    break;

                default:
                    writer.UInt8(ShimWire.TextUnknown);
                    break;
            }
        }

        return writer.Written.ToArray();
    }

    public void Dispose() => _handle.Dispose();

    private static WireWriter Request(WorkbookModel model, IReadOnlyList<FormulaCell> formulas)
    {
        // The cells beside the first one of an array formula hold saved results as well, and no formula.
        var filled = new HashSet<CellRef>[model.Sheets.Count];
        foreach (FormulaCell formula in formulas)
        {
            if (formula.Fills is { } range)
            {
                HashSet<CellRef> cells = filled[formula.At.SheetIndex] ??= [];
                for (int row = range.From.Row1; row <= range.To.Row1; row++)
                {
                    for (int column = range.From.Col1; column <= range.To.Col1; column++)
                    {
                        cells.Add(new CellRef(row, column));
                    }
                }
            }
        }

        WireWriter writer = NativeRecalcEngine.Snapshot(
            model,
            ShimWire.MagicFormulas,
            (sheet, cell) => cell.Formula is null && filled[sheet]?.Contains(cell.Ref) != true);
        WriteTables(writer, model);
        foreach (Sheet sheet in model.Sheets)
        {
            // What a subtotal passes over.
            uint[] hidden = [.. sheet.Rows.Where(static row => row.Hidden).Select(static row => (uint)row.Index1)];
            writer.UInt8(sheet.IsFiltered ? (byte)1 : (byte)0);
            writer.UInt32((uint)hidden.Length);
            foreach (uint row in hidden)
            {
                writer.UInt32(row);
            }
        }

        writer.UInt32((uint)formulas.Count);
        foreach (FormulaCell formula in formulas)
        {
            writer.UInt32((uint)formula.At.SheetIndex);
            writer.UInt32((uint)formula.At.Cell.Row1);
            writer.UInt32((uint)formula.At.Cell.Col1);
            if (formula.SharedWith is { } first)
            {
                writer.UInt8(ShimWire.FormulaShared);
                writer.UInt32((uint)first);
                continue;
            }

            if (formula.Fills is { } fills)
            {
                writer.UInt8(formula.IsDynamic ? ShimWire.FormulaDynamic : ShimWire.FormulaArray);
                writer.UInt32((uint)(fills.To.Row1 - fills.From.Row1 + 1));
                writer.UInt32((uint)(fills.To.Col1 - fills.From.Col1 + 1));
            }
            else
            {
                writer.UInt8(ShimWire.FormulaOrdinary);
            }

            writer.Utf8(formula.Text ?? string.Empty);
        }

        return writer;
    }

    private static void WriteTables(WireWriter writer, WorkbookModel model)
    {
        writer.UInt32((uint)model.Sheets.Sum(static sheet => sheet.Tables.Count));
        for (int sheet = 0; sheet < model.Sheets.Count; sheet++)
        {
            foreach (SheetTable table in model.Sheets[sheet].Tables)
            {
                writer.Utf8(table.Name);
                writer.UInt32((uint)sheet);
                writer.UInt32((uint)table.Range.From.Row1);
                writer.UInt32((uint)table.Range.From.Col1);
                writer.UInt32((uint)table.Range.To.Row1);
                writer.UInt32((uint)table.Range.To.Col1);
                writer.UInt8(table.HeaderRow ? (byte)1 : (byte)0);
                writer.UInt8(table.TotalRow ? (byte)1 : (byte)0);
                writer.UInt32((uint)table.Columns.Count);
                foreach (string column in table.Columns)
                {
                    writer.Utf8(column);
                }
            }
        }
    }

    private static FormulaFacts ReadFacts(byte[] payload)
    {
        WireReader reader = new(payload, "the formulas of the workbook");
        reader.ExpectMagic(ShimWire.MagicFacts);
        int cells = checked((int)reader.UInt32());
        var calls = new FormulaCall[reader.Bounded()];
        for (int i = 0; i < calls.Length; i++)
        {
            FunctionCall call = NativeRecalcEngine.Call(reader.Utf8String());
            calls[i] = new FormulaCall(call, (int)reader.UInt32(), Place(ref reader));
        }

        var refusals = new FormulaRefusal[reader.Bounded()];
        for (int i = 0; i < refusals.Length; i++)
        {
            uint kind = reader.UInt32();
            if (kind > (uint)FormulaRefusalKind.UncertifiedForm)
            {
                throw new RecalcEngineException(
                    "the shim refused a formula for reason "
                    + kind.ToString(CultureInfo.InvariantCulture)
                    + ", which FS-11 §5.2's format does not define");
            }

            refusals[i] = new FormulaRefusal(
                (FormulaRefusalKind)kind,
                reader.Utf8String(),
                reader.Utf8String(),
                (int)reader.UInt32(),
                Place(ref reader));
        }

        reader.ExpectEnd();
        return new FormulaFacts(cells, calls, refusals);
    }

    private static SheetCell Place(ref WireReader reader)
    {
        int sheet = (int)reader.UInt32();
        int row = (int)reader.UInt32();
        return new SheetCell(sheet, new CellRef(row, (int)reader.UInt32()));
    }
}
