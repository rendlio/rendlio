using System.Reflection;
using System.Runtime.CompilerServices;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §4.1's record set as a published contract rather than as an implementation detail. Every
/// assertion here is about a promise the FS or the type's own doc comment makes and that a later
/// front could break without any other test noticing: the vocabulary of a closed hierarchy, the
/// spelling and order of an enum, the shared blank, the addressable range, and the two properties
/// §4.1 states about the shapes themselves — immutable, and collections exposed as
/// <see cref="IReadOnlyList{T}"/>.
/// </summary>
public sealed class ModelRecordTests
{
    /// <summary>
    /// The five kinds FS-01 §4.1 admits, spelled as the FS spells them. Nested types are named
    /// <c>CellValue+Number</c> by the runtime, so the outer name is stripped for the comparison.
    /// </summary>
    private static readonly string[] CellValueKinds =
        ["Number", "Text", "Boolean", "Error", "Blank"];

    [Fact]
    public void Blank_is_one_shared_instance()
    {
        // §4.1 spells it "shared singleton", and CellValue.Blank's own remarks give the reason: a
        // styled-but-empty row is blank in every cell, so a sparse million-cell sheet reaches
        // millions of blanks. A property returning a fresh record each call would satisfy every
        // equality assertion in the suite and none of the intent.
        CellValue.Blank.Instance.ShouldBeSameAs(CellValue.Blank.Instance);
    }

    [Fact]
    public void The_cell_value_hierarchy_is_closed_to_the_five_kinds_of_section_4_1()
    {
        // "The hierarchy is closed — the constructor is inaccessible outside this type — so the
        // five nested records are the whole vocabulary and no later module can widen it without
        // editing §4.3 first." Both halves of that claim, because either one alone leaks: a sixth
        // kind inside this assembly needs no accessible constructor, and an accessible one lets
        // a consumer's own assembly add a seventh.
        typeof(CellValue).Assembly.GetTypes()
            .Where(static type => type.IsSubclassOf(typeof(CellValue)))
            .Select(static type => type.Name)
            .ShouldBe(CellValueKinds, ignoreOrder: true);

        typeof(CellValue).GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_error_literals_are_section_4_3s_fifteen_in_order()
    {
        // Fourteen from §4.3's `@t="e"` mapping, plus Unknown for "anything else → Unknown,
        // rendered as the literal text, W1018". Order is pinned, not just membership: the values
        // are what a later serializer or IR writer would carry, and a reordering is the kind of
        // change that stays silent until a golden file moves.
        Enum.GetNames<CellError>().ShouldBe([
            "Null",
            "Div0",
            "Value",
            "Ref",
            "Name",
            "Num",
            "NA",
            "GettingData",
            "Spill",
            "Calc",
            "Field",
            "Connect",
            "Blocked",
            "Python",
            "Unknown",
        ]);
    }

    [Fact]
    public void The_unknown_error_kind_carries_the_literal_the_file_wrote()
    {
        // §4.3's `e` row and FS-02 §13's Unknown row are one composition, and this is the datum
        // that makes it one: "anything else → Unknown carrying that text on
        // CellValue.Error.Literal, which FS-02 §13 renders". OPEN-30 (e) asked where the text
        // lives and §4.1 now answers it here, so the member is asserted rather than assumed.
        var unknown = new CellValue.Error(CellError.Unknown, "#WHAT!");

        unknown.Literal.ShouldBe("#WHAT!");
        unknown.ShouldBe(new CellValue.Error(CellError.Unknown, "#WHAT!"));

        // Structural over the literal too, not only over the kind — two unrecognised literals are
        // two values. A record that compared the enum alone would let a golden file or a report
        // location bind the wrong one and stay green.
        unknown.ShouldNotBe(new CellValue.Error(CellError.Unknown, "#HUH!"));

        // The other fourteen carry none: their text is what §13 renders for the kind.
        new CellValue.Error(CellError.Div0).Literal.ShouldBeNull();
    }

    [Fact]
    public void The_error_records_shape_is_section_4_1s_own_sketch()
    {
        // §4.1 declares `Error(CellError Value, string? Literal = null)`, and every clause of that
        // is public API: the order (positional record — a consumer compiles against the position),
        // the nullability (`Literal` is absent for fourteen of the fifteen kinds, so a member that
        // lost its `?` would force callers to invent one), and the default (which is what keeps
        // `new CellValue.Error(CellError.Div0)` compiling for the fourteen). Same reason
        // PrintSettingsFsTableTests pins §4.10's sketch against the shipped records.
        ParameterInfo[] parameters = typeof(CellValue.Error)
            .GetConstructors()
            .ShouldHaveSingleItem()
            .GetParameters();
        var nullability = new NullabilityInfoContext();

        parameters.Select(static parameter => parameter.Name)
            .ShouldBe(["Value", "Literal"]);
        parameters.Select(static parameter => parameter.ParameterType)
            .ShouldBe([typeof(CellError), typeof(string)]);
        nullability.Create(parameters[0]).WriteState.ShouldBe(NullabilityState.NotNull);
        nullability.Create(parameters[1]).WriteState.ShouldBe(NullabilityState.Nullable);
        parameters[1].HasDefaultValue.ShouldBeTrue();
        parameters[1].DefaultValue.ShouldBeNull();
    }

    [Fact]
    public void The_literal_is_refused_in_both_directions_of_section_4_3s_invariant()
    {
        // "Non-null iff Value is CellError.Unknown", checked on construction. Both directions,
        // because either one alone leaves a nonsense state reachable: an Unknown with no text
        // hands FS-02 §13 nothing to print for the one kind whose text is data — the exact defect
        // this member was added for — and a text on one of the fourteen is a second, unreadable
        // source of truth for characters §13 already spells, which would also make two otherwise
        // equal #DIV/0! cells compare unequal.
        Should.Throw<ArgumentException>(static () => new CellValue.Error(CellError.Unknown))
            .ParamName.ShouldBe("Literal");
        Should.Throw<ArgumentException>(static () => new CellValue.Error(CellError.Div0, "#WHAT!"))
            .ParamName.ShouldBe("Literal");

        // The empty literal is a literal: `<v></v>` on a t="e" cell states characters, and §4.3
        // renders what the file carries. Refusing it here would turn a documented fallback into an
        // exit-5 crash on a one-cell workbook.
        new CellValue.Error(CellError.Unknown, string.Empty).Literal.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("DateSystem", "Date1900,Date1904,Strict1900,Strict1904")]
    [InlineData("SheetKind", "Worksheet,Chartsheet,DialogSheet,MacroSheet")]
    [InlineData("SheetVisibility", "Visible,Hidden,VeryHidden")]
    [InlineData("FormulaKind", "Normal,Shared,Array,DataTable")]
    [InlineData("NameAreaKind", "Rectangle,RowRange,ColumnRange")]
    public void The_model_enums_are_spelled_and_ordered_as_the_FS_declares_them(
        string enumName,
        string members)
    {
        // §4.1 declares the first four verbatim and §4.6's NameAreaKind is stated in the same
        // place. The first member of each is load-bearing as the default: an absent
        // `@date1904`/`@state` is the zero value, so a reordering silently changes what a missing
        // attribute means.
        Type declared = typeof(WorkbookModel).Assembly.GetType($"Rendlio.Model.{enumName}")
            .ShouldNotBeNull();

        Enum.GetNames(declared).ShouldBe(members.Split(','));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(CellRef.MaxRow, CellRef.MaxColumn, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(CellRef.MaxRow + 1, CellRef.MaxColumn, false)]
    [InlineData(CellRef.MaxRow, CellRef.MaxColumn + 1, false)]
    [InlineData(-1, -1, false)]
    public void The_addressable_range_is_section_4_2s(int row, int column, bool addressable)
    {
        new CellRef(row, column).IsAddressable.ShouldBe(addressable);
    }

    [Fact]
    public void The_range_bounds_are_the_ones_section_4_2_states()
    {
        CellRef.MaxRow.ShouldBe(1_048_576);
        CellRef.MaxColumn.ShouldBe(16_384);
    }

    [Fact]
    public void The_nothing_stated_values_state_nothing()
    {
        // Four public statics a consumer compares against to mean "this input said nothing".
        // Asserted field by field because a plausible-looking default — a 15 pt row height, a
        // zero-length name list that is not the same object — is exactly the silent approximation
        // FS-00 §10 forbids, and none of them has a reader that would notice.
        SheetFormat.Unspecified.ShouldBe(
            new SheetFormat(null, CustomHeight: false, null, null, ZeroHeight: false));
        SheetDetections.None.ShouldBe(new SheetDetections(false, 0, false, false, false, false));
        WorkbookDetections.None.ShouldBe(
            new WorkbookDetections(false, false, false, false, false, false, false, false));

        PrintNames.None.Area.ShouldBeEmpty();
        PrintNames.None.TitleRows.ShouldBeNull();
        PrintNames.None.TitleColumns.ShouldBeNull();
        PrintNames.None.AreaUnresolved.ShouldBeFalse();
        PrintNames.None.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void No_public_property_of_the_model_can_be_written_after_construction()
    {
        // "Records are immutable" (§4.1). A record's positional members are `{ get; init; }`, so
        // the check is not "has no setter" but "has no setter that survives construction": an
        // ordinary `set` added to any of these would let a layout pass mutate the model the report
        // was built from, and nothing else in the suite would fail.
        Mutable().ShouldBeEmpty();

        static IEnumerable<string> Mutable() =>
            from type in typeof(WorkbookModel).Assembly.GetTypes()
            where type.IsPublic
            from property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            where property.SetMethod is { IsPublic: true } setter && !IsInitOnly(setter)
            select $"{type.Name}.{property.Name}";
    }

    [Fact]
    public void Every_collection_the_model_publishes_is_an_IReadOnlyList()
    {
        // §4.1 writes every collection member as IReadOnlyList<T>, and the reason is the same one
        // as above: handing a consumer an array or a List<T> hands it a mutable model. Generic
        // arity is not enough on its own, so the element-bearing types are matched by definition.
        Type[] mutableShapes = [typeof(List<>), typeof(IList<>), typeof(ICollection<>)];

        var offenders =
            (from type in typeof(WorkbookModel).Assembly.GetTypes()
             where type.IsPublic
             from property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
             let propertyType = property.PropertyType
             where propertyType.IsArray
                 || (propertyType.IsGenericType
                     && mutableShapes.Contains(propertyType.GetGenericTypeDefinition()))
             select $"{type.Name}.{property.Name}: {propertyType.Name}").ToList();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void A_pictures_construct_names_compare_by_value_and_so_does_its_frame()
    {
        // PictureConstructs' own remarks: a record rather than a bare list "so that DrawingFrame's
        // value equality keeps holding: two reads of one picture are equal frames". A positional
        // record compares an IReadOnlyList<T> member by reference, so without its own Equals two
        // reads of the same markup would be unequal frames. Each call below builds a fresh list.
        static PictureConstructs Names(params string[] names) => new([.. names]);

        Names("a:lum", "a:ln").ShouldBe(Names("a:lum", "a:ln"));
        Names("a:lum", "a:ln").GetHashCode().ShouldBe(Names("a:lum", "a:ln").GetHashCode());

        // A different last name, a shorter list and another order are each a different picture:
        // the names are in document order, and W3023 lists them in that order.
        Names("a:lum", "a:ln").ShouldNotBe(Names("a:lum", "a:sp3d"));
        Names("a:lum", "a:ln").ShouldNotBe(Names("a:lum"));
        Names("a:lum", "a:ln").ShouldNotBe(Names("a:ln", "a:lum"));

        Picture(Names("a:lum", "a:ln")).ShouldBe(Picture(Names("a:lum", "a:ln")));
        Picture(Names("a:lum", "a:ln")).GetHashCode().ShouldBe(Picture(Names("a:lum", "a:ln")).GetHashCode());
        Picture(Names("a:lum", "a:ln")).ShouldNotBe(Picture(Names("a:lum")));
        Picture(Names("a:lum")).ShouldNotBe(Picture(constructs: null));

        // What it is cut to and framed with counts as well.
        PictureConstructs Framed(long width) => Names() with { Look = new PictureLook(Line: ShapeLine.Empty with { Width = width }) };
        Framed(9_525).ShouldBe(Framed(9_525));
        Framed(9_525).GetHashCode().ShouldBe(Framed(9_525).GetHashCode());
        Framed(9_525).ShouldNotBe(Framed(12_700));
        Framed(9_525).ShouldNotBe(Names());

        static DrawingFrame Picture(PictureConstructs? constructs) => new(
            DrawingFrameKind.Picture,
            GraphicFrameContent.None,
            new DrawingAnchor(
                DrawingAnchorKind.OneCell,
                new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
                To: null,
                Position: null,
                new EmuVector(1_428_750, 508_000)),
            "Picture 1",
            Hidden: false,
            ChartPartName: null,
            ImagePartName: "xl/media/image1.png",
            PictureSource.Embedded,
            Content: null,
            PrintsWithSheet: true,
            new PictureTransform(1_800_000, FlipHorizontal: true, FlipVertical: false),
            new PictureCrop(25_000, 0, 0, 0),
            constructs);
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
}
