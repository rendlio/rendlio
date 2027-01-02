using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Rendlio.Sheets.Tests;

/// <summary>
/// FS-12 §2, T19: a file cannot choose the keys of a table so that they all stand in one list. .NET's hash of a number of
/// 64 bits is its two halves exclusive-or, that of a whole number the number, and that of a record a fixed sum over its
/// members. A tuple is mixed with the seed of the process, which one whole number in it cannot get round and two can.
/// </summary>
/// <remarks>
/// Read from the library itself, which holds the whole engine: every place that makes a table or asks for a grouping, its
/// key taken apart down to the numbers.
/// </remarks>
public sealed class TableKeyTests
{
    /// <summary>
    /// Whole numbers the engine gives out itself, one after the other: of faces, pictures, pages, sheets, fields and looks,
    /// and of places in a text or in a list.
    /// </summary>
    private static readonly string[] CountedByUs =
    [
        "CellCheckBoxes.Resolve", "CellContentLayout.Layout", "CellContentLayout.Stacked", "CellContentLayout.Turned", "CellFonts._metrics",
        "CellFonts._outlines", "CfDuplicateKeys._patterns", "CfPivotGroups.Bounds", "CfPivotGroups.ItemsOf", "ExcelTextWidths._drawn",
        "IrLinks.WithPages", "NativeRecalcEngine.WriteDefinedNames", "NumericFields.GroupBoundaries", "PdfBytes.XrefOffsets",
        "PdfSharpEmitter._fonts", "PdfSharpEmitter._images", "PdfSharpEmitter._pageTileNumbers", "Pieces.Stretch", "PngImageDraw._decoded",
        "ShapeTextLayout.ByLook", "SlicerReader.Captions", "SubsetUse.Subroutines", "TextDecorator._metrics", "TextFaces._read", "TextFaces._synthetic",
        "TextShaper.KernStretches", "TextShaper._metrics", "TextShaper._shapingFonts", "WorkbookConversion.Convert", "WorkbookConversion.Payloads",
        "WorkbookReader.ReadWithParts",
    ];

    /// <summary>
    /// Rows, columns, the places of a chart's categories and the dots of a picture. None is above 1,048,576, so that about a
    /// thousand at the most can come to one place of a table.
    /// </summary>
    private static readonly string[] OfTheGrid =
    [
        "CategoryLabels.Drawn", "CategoryLabels.Of", "CellStyleLadder._columnStyles", "CfIntervalIndex.Build", "ChartPlanBuilder.PaintAreaLabels",
        "ChartPlanBuilder.PaintBarLabels", "ChartPlanBuilder.PaintLabels", "ChartPlanBuilder.ReadRing", "ConditionalFormatLayer.Page",
        "DrawingLayer.GrownHeights", "EdgesUnderText._edges", "GridlinePage._seamColumns", "GridlinePage._seamRows", "HeadingLayer._letters",
        "LeaningCells..ctor", "LeaningCells.Slanted", "LeaningCells._asked", "LeaningCells._columnBeside", "LeaningCells._rowBeside",
        "MergedCellsReader._bands", "PageContent._measured", "PivotTitles.On", "Recalculation.WithMore", "RepeatedPictures._held", "RowAutoHeight._baselines",
        "RowAutoHeight._heights", "SheetCells..ctor", "SheetPaginator.Paginate", "Stacks.Of", "StyledPivot._columns", "StyledPivot._looks",
        "StyledTable._columns", "StyledTable._looks",
    ];

    /// <summary>Tables of our own that no number of a file is put into, and such as stay short whatever the file says.</summary>
    private static readonly string[] OursOrShort =
    [
        "BuiltInFormatCodes..cctor", "BuiltInFormatCodes.BuildReservedAliases", "BuiltInFormatCodes.MachineComposedIds", "BuiltInFormatCodes.Pinned",
        "BuiltInFormatCodes.ReservedAliases", "CategoryLabels..cctor", "CellCheckBoxes.None", "CultureData.ByLocaleId", "ExcelFonts.Load",
        "LocaleNames.Load", "PaperSizes..cctor", "PaperSizes.Table", "RegionalComposer.Compose", "ShapingFeatures..cctor", "CellContentLayout.Uneven",
        "FitTitles..ctor", "HeaderFooterComposer._recordOf", "JpegWriter.WriteQuantization", "ShapeTextRules.Bullets",
        "SignAdvances.Read", "StyledTable._placeIds", "TextEnvelope..ctor", "TiffDecoder.CountPages",
    ];

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!).ToDictionary(static code => code.Value);

    /// <summary>How well a hash hides what it is made of.</summary>
    private enum Hash
    {
        /// <summary>Nobody can choose keys by it.</summary>
        Mixed,

        /// <summary>A whole number of 32 bits, which is its own hash.</summary>
        Whole,

        /// <summary>Somebody can choose keys that all have one.</summary>
        Chosen,
    }

    [Fact]
    public void No_table_is_kept_by_numbers_a_file_can_choose()
    {
        (Type Key, string Place)[] tables = [.. Tables(typeof(SheetsConverter).Assembly)];

        // Among them are some that were measured, so the search finds what it looks for.
        tables.ShouldContain(static table => table.Place == "CfValueKeys._numbers" && table.Key.Name == "NumberKey");
        tables.ShouldContain(static table => table.Place == "ChartPlanBuilder.ReadLook" && table.Key.Name == "NumberKey");
        tables.ShouldContain(static table => table.Key.Name == "FrameLook");

        // What a number of our own stands beside in a key is looked at all the same.
        HashSet<string> counted = [.. CountedByUs, .. OfTheGrid];
        tables.Where(table => HashOf(table.Key) != Hash.Mixed
                && !OursOrShort.Contains(table.Place)
                && !(counted.Contains(table.Place) && Members(table.Key).All(static member => HashOf(member) != Hash.Chosen)))
            .Select(static table => $"{table.Place}, by {table.Key}")
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "A number that the file states is a NumberKey in the key of a table, and a record that holds such numbers has a GetHashCode over "
                + "KeyHash. A number that the engine counts out itself, a row or a column may stay: name the place in one of the three lists here.");
    }

    [Fact]
    public void A_key_is_taken_apart_down_to_its_numbers()
    {
        Type[] whole = [typeof(int), typeof(uint?)];
        Type[] chosen =
        [
            typeof(double), typeof(long), typeof(decimal), typeof((int, int)), typeof((string, double)), typeof((int, (bool, long))),
            typeof(Sum), typeof(SumOfSums), typeof((Sum, bool)), typeof(OneOfTwo),
        ];
        Type[] mixed =
        [
            typeof(string), typeof(DayOfWeek), typeof(object), typeof((string, int?)), typeof((int, (bool, int))), typeof(Named), typeof(Stirred),
        ];

        whole.Where(static key => HashOf(key) != Hash.Whole).ShouldBeEmpty();
        chosen.Where(static key => HashOf(key) != Hash.Chosen).ShouldBeEmpty();
        mixed.Where(static key => HashOf(key) != Hash.Mixed).ShouldBeEmpty();
    }

    /// <summary>
    /// A hash of our own that leaves out a number of its record, or rounds it, is worse than the one the compiler makes: a
    /// file writes down as many records as it likes that differ in that number alone.
    /// </summary>
    [Fact]
    public void A_hash_of_our_own_takes_every_number_of_its_record_as_it_stands()
    {
        Type[] owners =
        [
            .. typeof(SheetsConverter).Assembly.GetTypes().Where(static type =>
                type.GetMethod(nameof(GetHashCode), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, Type.EmptyTypes) is { } hash
                && Calls(hash).Any(static call => call.Called.DeclaringType?.Name == "KeyHash")),
        ];

        owners.Select(static type => type.Name).ShouldContain("FrameLook");
        owners.Length.ShouldBeGreaterThan(15);
        owners.SelectMany(static type => Numbers(type).Where(path => Passes(type, path)).Select(path => $"{type.Name}.{string.Join('.', path.Select(Named))}"))
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty("Two records that differ in such a number alone have one hash.");

        static string Named(FieldInfo field) => Written(field.Name) ?? field.Name;
    }

    /// <summary>The numbers a record is made of, each by the fields that lead to it.</summary>
    private static IEnumerable<FieldInfo[]> Numbers(Type type)
    {
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            Type of = Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType;
            if (Apart(of).Length > 0)
            {
                yield return [field];
            }
            else if (IsRecord(of))
            {
                foreach (FieldInfo[] rest in Numbers(of))
                {
                    yield return [field, .. rest];
                }
            }
        }
    }

    /// <summary>Whether two records that differ in one number alone have one hash.</summary>
    private static bool Passes(Type type, FieldInfo[] path) =>
        Apart(Nullable.GetUnderlyingType(path[^1].FieldType) ?? path[^1].FieldType)
            .Any(pair => With(Empty(type), path, pair.One).GetHashCode() == With(Empty(type), path, pair.Other).GetHashCode());

    /// <summary>Numbers that differ in their lowest place alone, and such as differ in a high one.</summary>
    private static (object One, object Other)[] Apart(Type number) =>
        number == typeof(int) ? [(7, 6), (7, 7 | (1 << 30))]
        : number == typeof(uint) ? [(7u, 6u), (7u, 7u | (1u << 31))]
        : number == typeof(long) ? [(7L, 6L), (1L << 62, (1L << 62) | 1L), (7L, 7L | (1L << 62))]
        : number == typeof(ulong) ? [(7ul, 6ul), (1ul << 63, (1ul << 63) | 1ul), (7ul, 7ul | (1ul << 63))]
        : number == typeof(double) ? [(7.0, 6.0), (7.0, Math.BitIncrement(7.0)), (7.0, -7.0)]
        : [];

    /// <summary>Whether it is a record of the engine. A colour is none here: a frame is looked up without those the file names.</summary>
    private static bool IsRecord(Type type) =>
        type.Assembly == typeof(SheetsConverter).Assembly && !type.IsEnum && !type.IsAbstract && type.Name != "ShapeColor";

    /// <summary>A record in which every number is 0 and every text and list empty.</summary>
    private static object Empty(Type type)
    {
        object made = RuntimeHelpers.GetUninitializedObject(type);
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            Type of = field.FieldType;
            object? empty = of == typeof(string) ? string.Empty
                : of.IsInterface && of.IsGenericType ? Array.CreateInstance(of.GenericTypeArguments[0], 0)
                : IsRecord(of) ? Empty(of)
                : null;
            if (empty is not null)
            {
                field.SetValue(made, empty);
            }
        }

        return made;
    }

    private static object With(object record, ReadOnlySpan<FieldInfo> path, object number)
    {
        object inside = path.Length == 1 ? number
            : With(path[0].GetValue(record) ?? Empty(Nullable.GetUnderlyingType(path[0].FieldType) ?? path[0].FieldType), path[1..], number);
        path[0].SetValue(record, inside);
        return record;
    }

    private static Hash HashOf(Type key)
    {
        Type type = Nullable.GetUnderlyingType(key) ?? key;
        if (type.IsEnum || type == typeof(bool) || type == typeof(byte) || type == typeof(char) || type == typeof(ushort) || type == typeof(string))
        {
            return Hash.Mixed;
        }

        if (type == typeof(int) || type == typeof(uint))
        {
            return Hash.Whole;
        }

        if (IsTuple(type))
        {
            return Stir(Members(type).Select(HashOf));
        }

        // By reference; what stands behind an abstract one is what is kept.
        if (type.IsInterface || type.GetMethod(nameof(GetHashCode), Type.EmptyTypes) is not { } hash || hash.DeclaringType == typeof(object))
        {
            return Hash.Mixed;
        }

        Type[] kinds = type.IsAbstract ? [.. type.Assembly.GetTypes().Where(one => one.IsSubclassOf(type))] : [];
        if (kinds.Length > 0)
        {
            return kinds.Max(HashOf);
        }

        IEnumerable<Hash> members = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(static field => HashOf(field.FieldType));
        if (hash.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            return members.All(static member => member == Hash.Mixed) ? Hash.Mixed : Hash.Chosen;
        }

        Type?[] asked = [.. Calls(hash).Select(static call => call.Called.DeclaringType)];
        return asked.Any(static one => one?.Name == "KeyHash") ? Hash.Mixed
            : asked.Contains(typeof(HashCode)) ? Stir(members)
            : Hash.Chosen;
    }

    private static bool IsTuple(Type type) => type.IsGenericType && type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal);

    private static Type[] Members(Type key) => IsTuple(key) ? key.GenericTypeArguments : [key];

    private static Hash Stir(IEnumerable<Hash> members) => members.Sum(static member => (int)member) > 1 ? Hash.Chosen : Hash.Mixed;

    /// <summary>The tables the code makes and the groupings it asks for, each with its key and its field, or else its method.</summary>
    private static IEnumerable<(Type Key, string Place)> Tables(Assembly library)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (Type type in library.GetTypes())
        {
            foreach (MethodBase method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                MethodBase? before = null;
                foreach ((MethodBase called, FieldInfo? into) in Calls(method))
                {
                    // By reference is not by what stands in it.
                    if (KeyOf(called) is { } key && before?.DeclaringType != typeof(ReferenceEqualityComparer))
                    {
                        yield return (key, Place(type, into is { DeclaringType: { } owner } && !owner.Name.StartsWith('<') ? into.Name : method.Name));
                    }

                    before = called;
                }
            }
        }
    }

    private static Type? KeyOf(MethodBase called)
    {
        Type? type = called.DeclaringType;
        if (called.IsConstructor)
        {
            return type is { IsGenericType: true, Namespace: "System.Collections.Generic" or "System.Collections.Concurrent" }
                && (type.Name.Contains("Dictionary`", StringComparison.Ordinal) || type.Name.Contains("Set`", StringComparison.Ordinal))
                && !type.Name.StartsWith("Sorted", StringComparison.Ordinal)
                ? type.GenericTypeArguments[0]
                : null;
        }

        if (!called.IsGenericMethod || (type != typeof(Enumerable) && type?.Namespace != "System.Collections.Frozen"))
        {
            return null;
        }

        Type[] types = called.GetGenericArguments();
        return called.Name switch
        {
            "Distinct" or "ToHashSet" or "Union" or "Intersect" or "Except" or "ToFrozenSet" => types[0],
            "ToFrozenDictionary" when types.Length == 2 => types[0],
            "ToDictionary" when called.GetParameters()[0].ParameterType.GenericTypeArguments[0] != types[0] => types[0],
            "ToDictionary" or "ToFrozenDictionary" or "ToLookup" or "GroupBy" or "DistinctBy" or "UnionBy" or "IntersectBy" or "ExceptBy" or "CountBy" => types[1],
            "Join" or "GroupJoin" => types[2],
            _ => null,
        };
    }

    /// <summary>The calls of a method in their order, each with the field that what it gives back goes into at once.</summary>
    private static IEnumerable<(MethodBase Called, FieldInfo? Into)> Calls(MethodBase method)
    {
        byte[] code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        Type[]? ofType = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        Type[]? ofMethod = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (int at = 0; at < code.Length;)
        {
            OpCode one = Codes[code[at] == 0xFE ? (short)((code[at++] << 8) | code[at]) : code[at]];
            at++;
            int next = at + one.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(code, at)),
                _ => 4,
            };

            if (one.OperandType == OperandType.InlineMethod && one != OpCodes.Ldftn && one != OpCodes.Ldvirtftn)
            {
                bool stored = next < code.Length && (code[next] == OpCodes.Stfld.Value || code[next] == OpCodes.Stsfld.Value);
                yield return (
                    method.Module.ResolveMethod(BitConverter.ToInt32(code, at), ofType, ofMethod)!,
                    stored ? method.Module.ResolveField(BitConverter.ToInt32(code, next + 1), ofType, ofMethod) : null);
            }

            at = next;
        }
    }

    /// <summary>A place as the source names it: what the compiler makes of a lambda or an iterator is the method it stands in.</summary>
    private static string Place(Type type, string member)
    {
        string name = Written(member) ?? member;
        for (; type.Name.StartsWith('<'); type = type.DeclaringType!)
        {
            name = Written(type.Name) ?? name;
        }

        return $"{type.Name}.{name}";
    }

    private static string? Written(string name) => name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is > 1 and int end ? name[1..end] : null;

    private abstract record OneOfTwo;

    private sealed record First(string Name) : OneOfTwo;

    private sealed record Second(int Number) : OneOfTwo;

    private readonly record struct Sum(int Number);

    private readonly record struct SumOfSums(string Name, Sum? Number);

    private readonly record struct Named(string Name, bool Shown);

    private readonly record struct Stirred(string Name, int Number)
    {
        public override int GetHashCode() => HashCode.Combine(Name, Number);
    }
}
