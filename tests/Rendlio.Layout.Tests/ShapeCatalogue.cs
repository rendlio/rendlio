namespace Rendlio.Layout.Tests;

/// <summary>
/// What each of FS-19's five fixtures contains — the frames, stated once, that
/// <see cref="ShapeFixtures"/> writes the markup of and <see cref="ShapeFixtureTests"/> asserts a
/// parse of.
/// </summary>
/// <remarks>
/// <para>
/// <b>Placement is arithmetic, not art.</b> Every frame sits in a stated band of the grid, so a
/// reader can name the cells any frame covers without opening the package: the columns are
/// <see cref="ShapeFixtures.ColumnWidthPt"/> and the rows <see cref="ShapeFixtures.RowHeightPt"/>,
/// both from the file. <see cref="Band"/> is the one place that arithmetic lives.
/// </para>
/// <para>
/// <b>Every outline here is drawn, and none of the text is.</b> RE-1162 phase 4a fills FS-03 §12's
/// layer 7 with FS-19 §2–§6 — the geometry, the fill, the line and the effects of every frame
/// declared below — so each fixture's <c>expected.ir.json</c> now shows the frames as ink as well as
/// the printed <em>extent</em> they earn through FS-03 §4.2(e), and RE-1162 phase 4b's §4 gradient
/// bands where a frame states one. What it does not show is §7's text bodies (phase 5's), so the
/// goldens move again before RE-1162 phase 6 takes the last regeneration.
/// </para>
/// </remarks>
internal static class ShapeCatalogue
{
    /// <summary>The sheet name of <see cref="ShapeFixtures.ShapesBasic"/>.</summary>
    internal const string BasicSheetName = "Shapes";

    /// <summary>The sheet name of <see cref="ShapeFixtures.TextboxRich"/>.</summary>
    internal const string TextSheetName = "Text";

    /// <summary>The sheet name of <see cref="ShapeFixtures.Connectors"/>.</summary>
    internal const string ConnectorSheetName = "Wires";

    /// <summary>The sheet name of <see cref="ShapeFixtures.GroupShapes"/>.</summary>
    internal const string GroupSheetName = "Groups";

    /// <summary>The sheet name of <see cref="ShapeFixtures.ShapeRotation"/>.</summary>
    internal const string RotationSheetName = "Rotation";

    /// <summary>
    /// The eleven <c>ST_PresetLineDashVal</c> presets FS-19 §5 gives a provisional dash array
    /// (<b>OPEN-10</b>), in the order that section's table lists them.
    /// </summary>
    internal static IReadOnlyList<string> PresetDashes { get; } =
    [
        "solid", "dot", "dash", "lgDash", "dashDot", "lgDashDot",
        "lgDashDotDot", "sysDash", "sysDot", "sysDashDot", "sysDashDotDot",
    ];

    /// <summary>
    /// The six <c>ST_LineEndType</c> values FS-19 §5 gives a provisional arrowhead size
    /// (<b>OPEN-11</b>).
    /// </summary>
    internal static IReadOnlyList<string> LineEndTypes { get; } =
        ["none", "triangle", "stealth", "diamond", "oval", "arrow"];

    /// <summary>The three <c>ST_LineEndWidth</c> / <c>ST_LineEndLength</c> tokens.</summary>
    internal static IReadOnlyList<string> LineEndSizes { get; } = ["sm", "med", "lg"];

    /// <summary>
    /// FS-19 §2, §4 and §10 on one sheet: the tier-1 presets a template actually uses, one preset
    /// outside the table, all five fill kinds, a shape whose only fill is a style-matrix reference,
    /// and the two frame-level flags that keep a frame off the page.
    /// </summary>
    internal static ShapeSheet BasicSheet { get; } = new(
        BasicSheetName,
        BasicFrames(),
        [
            ("A1", "Shapes"),
            ("J8", "Alpha"),
            ("K8", "over"),
            ("L8", "text"),
        ]);

    /// <summary>FS-19 §7's text-body rules, one construct per frame.</summary>
    internal static ShapeSheet TextSheet { get; } = new(
        TextSheetName,
        TextFrames(),
        [("A1", "Text bodies")]);

    /// <summary>FS-19 §5 and §8 — every dash preset, every line end, and the connector element.</summary>
    internal static ShapeSheet ConnectorSheet { get; } = new(
        ConnectorSheetName,
        ConnectorFrames(),
        [("A1", "Lines and connectors")]);

    /// <summary>FS-19 §9 — child space, nesting, group transforms and <c>a:grpFill</c>.</summary>
    internal static ShapeSheet GroupSheet { get; } = new(
        GroupSheetName,
        GroupFrames(),
        [("A1", "Groups")]);

    /// <summary>
    /// FS-19 §3 and §7.5's rotation arms, on a sheet whose thirteen stated columns make FS-03 §6.3 cut
    /// it into two column strips — so the frame that spans them is cut by a page break, which is the
    /// case §10.1's per-sheet info code is about.
    /// </summary>
    internal static ShapeSheet RotationSheet { get; } = new(
        RotationSheetName,
        RotationFrames(),
        [("A1", "Rotation")],
        ShapeFixtures.RotationColumns);

    /// <summary>
    /// A two-cell anchor placed by band arithmetic: frame <paramref name="index"/> of a layout
    /// <paramref name="perBand"/> wide, each cell <paramref name="columns"/> × <paramref name="rows"/>,
    /// with the first band starting at row <paramref name="firstRow"/>.
    /// </summary>
    /// <param name="index">The frame's position in document order, 0-based.</param>
    /// <param name="perBand">How many frames share a band.</param>
    /// <param name="columns">The frame's width in columns.</param>
    /// <param name="rows">The frame's height in rows.</param>
    /// <param name="firstRow">The 1-based row the first band starts on.</param>
    /// <param name="rowStride">How many rows a band advances.</param>
    /// <returns>The anchor.</returns>
    private static ShapeAnchor Band(
        int index,
        int perBand,
        int columns,
        int rows,
        int firstRow = 2,
        int rowStride = 0)
    {
        int stride = rowStride == 0 ? rows + 1 : rowStride;
        int column = 1 + (columns * (index % perBand));
        int row = firstRow + (stride * (index / perBand));
        return ShapeAnchor.TwoCell(column, row, column + columns, row + rows);
    }

    private static IReadOnlyList<ShapeFrame> BasicFrames()
    {
        const int PerBand = 5;
        const int Columns = 3;
        const int Rows = 4;

        ShapeAnchor At(int index) => Band(index, PerBand, Columns, Rows, firstRow: 2, rowStride: 5);

        // The one-cell and absolute anchors cover the same ground their band position would have,
        // stated the other two ways: §14's three bullets each reach a frame here, so a reader that
        // resolved only the two-cell case cannot pass.
        var oneCell = ShapeAnchor.OneCell(
            1,
            7,
            Columns * ShapeFixtures.ColumnWidthEmu,
            Rows * ShapeFixtures.RowHeightEmu);

        var absolute = ShapeAnchor.Absolute(
            9 * ShapeFixtures.ColumnWidthEmu,
            6 * ShapeFixtures.RowHeightEmu,
            Columns * ShapeFixtures.ColumnWidthEmu,
            Rows * ShapeFixtures.RowHeightEmu);

        return
        [
            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Rect Solid",
                At(0),
                Preset: "rect",
                Fill: ShapeFill.Solid("4472C4"),
                Line: new ShapeLine(WidthEmu: 12700, Rgb: "1F3864"),
                Text: ShapeText.Of("Rect")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "RoundRect Adjusted",
                At(1),
                Preset: "roundRect",
                Adjusts: [("adj", 30000)],
                Fill: ShapeFill.Solid("ED7D31"),
                Line: new ShapeLine(WidthEmu: 9525, Rgb: "843C0C")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Ellipse Dashed",
                At(2),
                Preset: "ellipse",
                Fill: ShapeFill.None,
                Line: new ShapeLine(WidthEmu: 19050, Rgb: "000000", PresetDash: "dash")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Triangle",
                At(3),
                Preset: "triangle",
                Fill: ShapeFill.Solid("70AD47"),
                Line: new ShapeLine(NoFill: true)),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "RightArrow Adjusted",
                At(4),
                Preset: "rightArrow",
                Adjusts: [("adj1", 40000), ("adj2", 60000)],
                Fill: ShapeFill.Solid("FFC000")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Star5",
                oneCell,
                Preset: "star5",
                Fill: ShapeFill.Solid("FF0000")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Gradient Rect",
                At(6),
                Preset: "rect",

                // 5 400 000 sixtieth-thousandths is 90°, so the two stops run top to bottom — the
                // axis FS-19 §4's banding is stated perpendicular to.
                Fill: ShapeFill.Gradient("FFFFFF", "4472C4", angleUnits: 5400000)),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Pattern Rect",
                At(7),
                Preset: "rect",

                // pct50 is one of the `pctN` presets FS-19 §4 treats as exact (N/100); every other
                // ST_PresetPatternVal is the provisional 0.5 of OPEN-8.
                Fill: ShapeFill.Pattern("pct50", "000000", "FFFFFF")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Alpha Rect",
                absolute,
                Preset: "rect",
                Fill: ShapeFill.SolidAlpha("4472C4", 50000)),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Styled Only",
                At(9),
                Preset: "rect",

                // No fill element and no a:ln at all: every visual property of this frame comes from
                // the theme's a:fmtScheme through the four references below. fillRef 3 is
                // fillStyleLst[2], lnRef 2 is lnStyleLst[1], effectRef 0 is no effect, and the
                // fontRef is what the text body's face resolves through (FS-19 §4, §7.3).
                Fill: ShapeFill.Absent,
                Style: new ShapeStyleRef(LineIndex: 2, FillIndex: 3, EffectIndex: 0, FontScheme: "minor"),
                Text: ShapeText.Of("Styled")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Cube Tier Two",
                At(10),

                // Outside FS-19 §2.2's tier-1 table on purpose: this is the one frame in the tree that
                // gives `F-LAY-shape-geometry-other` an occurrence, and its text body is what that
                // row's "the frame's text still draws" is a claim about.
                Preset: "cube",
                Fill: ShapeFill.Solid("A5A5A5"),
                Text: ShapeText.Of("Tier 2")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Hidden Rect",
                At(11),
                Preset: "rect",
                Fill: ShapeFill.Solid("000000"),
                Hidden: true),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Unprinted Rect",
                At(12).NotPrinted(),
                Preset: "rect",
                Fill: ShapeFill.Solid("7030A0")),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Alternate Rect",
                At(13),
                Preset: "rect",
                Fill: ShapeFill.Solid("00B0F0"),
                AlternateContent: true),

            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Shadowed Rect",
                At(14),
                Preset: "rect",
                Fill: ShapeFill.Solid("FFFFFF"),
                Line: new ShapeLine(WidthEmu: 9525, Rgb: "808080"),
                OuterShadow: true),
        ];
    }

    private static IReadOnlyList<ShapeFrame> TextFrames()
    {
        const int PerBand = 3;
        const int Columns = 4;
        const int Rows = 5;
        const string Long =
            "A paragraph long enough that a square wrap has to divide it into several lines "
            + "inside the inset body rectangle, and long enough that no wrap at all overruns.";

        ShapeAnchor At(int index) => Band(index, PerBand, Columns, Rows, firstRow: 2, rowStride: 6);

        ShapeFrame Box(int index, string name, ShapeText text) => new(
            ShapeFrameElement.Shape,
            name,
            At(index),
            Preset: "rect",
            Fill: ShapeFill.None,
            Line: new ShapeLine(WidthEmu: 9525, Rgb: "A6A6A6"),
            Text: text,
            TextBox: true);

        return
        [
            Box(0, "Single Run", ShapeText.Of("Alpha")),

            Box(
                1,
                "Mixed Runs",
                new ShapeText(
                [
                    new ShapeParagraph(
                    [
                        new ShapeRun("Bold", Bold: true),
                        new ShapeRun("Italic", Italic: true),
                        new ShapeRun("Under", Underline: "sng"),
                    ]),
                    new ShapeParagraph(
                        [
                            new ShapeRun("Struck", Strike: "sngStrike"),
                            new ShapeRun("Sup", Baseline: 30000),
                            new ShapeRun("Nine", SizeHundredths: 900),
                        ],
                        LineSpacingPercent: 150000,
                        SpaceBeforePoints: 600,
                        SpaceAfterPoints: 300),
                    new ShapeParagraph(
                    [
                        new ShapeRun("Large", SizeHundredths: 2400, Rgb: "C00000"),
                        new ShapeRun("Blue", Rgb: "0070C0"),
                    ]),
                ])),

            Box(
                2,
                "Aligned",
                new ShapeText(
                [
                    new ShapeParagraph([new ShapeRun("Left")], Alignment: "l"),
                    new ShapeParagraph([new ShapeRun("Centre")], Alignment: "ctr"),
                    new ShapeParagraph([new ShapeRun("Right")], Alignment: "r"),
                ])),

            Box(3, "Anchor Top", ShapeText.Of("Top") with { Anchor = "t" }),
            Box(4, "Anchor Centre", ShapeText.Of("Centre") with { Anchor = "ctr" }),
            Box(5, "Anchor Bottom", ShapeText.Of("Bottom") with { Anchor = "b" }),

            Box(
                6,
                "Anchor Centred Both",
                ShapeText.Of("Both") with { Anchor = "ctr", AnchorCentre = true }),

            Box(7, "Wrap Square", ShapeText.Of(Long) with { Wrap = "square" }),

            Box(
                8,
                "Wrap None",
                new ShapeText(
                    [
                        new ShapeParagraph(
                        [
                            new ShapeRun("First line, which is long enough to overrun its box"),
                            new ShapeRun(string.Empty, Break: true),
                            new ShapeRun("Second line"),
                        ]),
                    ],
                    Wrap: "none")),

            Box(
                9,
                "Custom Insets",

                // Every one of ECMA's four defaults (91440 / 45720 / 91440 / 45720 EMU) is stated
                // away, so a reader that ignored the attributes and a reader that ignored the
                // defaults would give different answers here.
                ShapeText.Of("Inset") with
                {
                    LeftInsetEmu = 0,
                    TopInsetEmu = 182880,
                    RightInsetEmu = 274320,
                    BottomInsetEmu = 0,
                }),

            Box(
                10,
                "Norm Autofit",
                ShapeText.Of(Long) with { Autofit = ShapeAutofit.Normal, FontScale = 70000 }),

            Box(11, "Vertical 270", ShapeText.Of("Turned") with { Vertical = "vert270" }),

            Box(
                12,
                "Bullets",
                new ShapeText(
                [
                    new ShapeParagraph(
                        [new ShapeRun("Charred")],
                        MarginLeft: 285750,
                        Indent: -285750,
                        BulletChar: "•"),
                    new ShapeParagraph(
                        [new ShapeRun("Numbered")],
                        MarginLeft: 285750,
                        Indent: -285750,
                        BulletAutoNumber: "arabicPeriod"),
                ])),

            Box(
                13,
                "Field Link",
                new ShapeText(
                [
                    new ShapeParagraph([new ShapeRun("Cached", FieldType: "TxLink")]),
                ])),

            Box(
                14,
                "Overflowing",
                new ShapeText(
                    [
                        new ShapeParagraph([new ShapeRun("One")]),
                        new ShapeParagraph([new ShapeRun("Two")]),
                        new ShapeParagraph([new ShapeRun("Three")]),
                        new ShapeParagraph([new ShapeRun("Four")]),
                        new ShapeParagraph([new ShapeRun("Five")]),
                        new ShapeParagraph([new ShapeRun("Six")]),
                        new ShapeParagraph([new ShapeRun("Seven")]),
                    ],
                    Autofit: ShapeAutofit.None)),

            Box(
                15,
                "Clipped Body",
                new ShapeText(
                    [
                        new ShapeParagraph([new ShapeRun("One")]),
                        new ShapeParagraph([new ShapeRun("Two")]),
                        new ShapeParagraph([new ShapeRun("Three")]),
                        new ShapeParagraph([new ShapeRun("Four")]),
                        new ShapeParagraph([new ShapeRun("Five")]),
                        new ShapeParagraph([new ShapeRun("Six")]),
                        new ShapeParagraph([new ShapeRun("Seven")]),
                    ],
                    VerticalOverflow: "clip",
                    Autofit: ShapeAutofit.None)),

            Box(
                16,
                "Theme Fonts",
                new ShapeText(
                [
                    new ShapeParagraph([new ShapeRun("Minor", Typeface: "+mn-lt")]),
                    new ShapeParagraph([new ShapeRun("Major", Typeface: "+mj-lt")]),
                ])),

            Box(17, "Empty Body", ShapeText.Empty),
        ];
    }

    private static List<ShapeFrame> ConnectorFrames()
    {
        const int PerBand = 6;
        const int Columns = 2;
        const int Rows = 2;

        List<ShapeFrame> frames = [];

        ShapeAnchor At() => Band(frames.Count, PerBand, Columns, Rows, firstRow: 2, rowStride: 3);

        ShapeFrame Line(string name, ShapeLine line) => new(
            ShapeFrameElement.Shape,
            name,
            At(),
            Preset: "line",
            Fill: ShapeFill.None,
            Line: line);

        // The eleven ST_PresetLineDashVal values, one frame each — FS-19 §5 gives every one of them
        // a provisional array in multiples of the width, and OPEN-10 is the row that says so.
        foreach (string dash in PresetDashes)
        {
            frames.Add(Line("Dash " + dash, new ShapeLine(WidthEmu: 19050, Rgb: "000000", PresetDash: dash)));
        }

        // a:custDash is exact: `@d` and `@sp` are thousandths of a percent of the line width, so
        // nothing about this one is provisional.
        frames.Add(Line(
            "Dash custom",
            new ShapeLine(WidthEmu: 19050, Rgb: "000000", CustomDash: [(400000, 300000), (100000, 300000)])));

        foreach (string cap in (string[])["flat", "rnd", "sq"])
        {
            frames.Add(Line("Cap " + cap, new ShapeLine(WidthEmu: 28575, Cap: cap, Rgb: "000000")));
        }

        foreach (long width in (long[])[6350, 12700, 28575])
        {
            frames.Add(Line(
                "Width " + width.ToString(System.Globalization.CultureInfo.InvariantCulture),
                new ShapeLine(WidthEmu: width, Rgb: "000000")));
        }

        // The a:ln that states no @w at all — FS-19 §5's provisional 9525 EMU arm (OPEN-12).
        frames.Add(Line("Width absent", new ShapeLine(Rgb: "000000")));

        // ST_LineEndType × ST_LineEndWidth/Length, on the connector element rather than on a line
        // shape: an arrowhead is a connector's idiom and FS-19 §8 is the section that states it.
        foreach (string type in LineEndTypes)
        {
            foreach (string size in LineEndSizes)
            {
                frames.Add(new ShapeFrame(
                    ShapeFrameElement.Connector,
                    $"End {type} {size}",
                    At(),
                    Preset: "straightConnector1",
                    Line: new ShapeLine(
                        WidthEmu: 19050,
                        Rgb: "000000",
                        Head: new ShapeLineEnd(type, size, size),
                        Tail: new ShapeLineEnd(type, size, size))));
            }
        }

        frames.Add(new ShapeFrame(
            ShapeFrameElement.Connector,
            "Bent Connector",
            At(),
            Preset: "bentConnector3",
            Adjusts: [("adj1", 25000)],
            Line: new ShapeLine(WidthEmu: 19050, Rgb: "000000")));

        frames.Add(new ShapeFrame(
            ShapeFrameElement.Connector,
            "Curved Connector",
            At(),
            Preset: "curvedConnector3",
            Line: new ShapeLine(WidthEmu: 19050, Rgb: "000000")));

        // a:stCxn / a:endCxn name the first two frames of this part by their cNvPr/@id. FS-19 §8
        // records the attachment and does not place the connector by it — the anchor does that —
        // so this frame is what makes that a claim rather than an absence.
        frames.Add(new ShapeFrame(
            ShapeFrameElement.Connector,
            "Attached Connector",
            At(),
            Preset: "straightConnector1",
            Line: new ShapeLine(WidthEmu: 19050, Rgb: "000000"),
            StartConnection: (1, 0),
            EndConnection: (2, 2)));

        frames.Add(new ShapeFrame(
            ShapeFrameElement.Connector,
            "Compound Double",
            At(),
            Preset: "straightConnector1",
            Line: new ShapeLine(WidthEmu: 38100, Compound: "dbl", Rgb: "000000")));

        frames.Add(Line(
            "Inset Alignment",
            new ShapeLine(WidthEmu: 28575, Alignment: "in", Rgb: "000000")));

        return frames;
    }

    private static IReadOnlyList<ShapeFrame> GroupFrames()
    {
        // The child space of the first group is half its own box on each axis, so every member's
        // a:off and a:ext is doubled by FS-19 §9.1's mapping. A group whose chOff/chExt matched its
        // off/ext could not tell a reader that applied the mapping from one that ignored it.
        ShapeEmu boxOrigin = new(0, 0);
        ShapeEmu boxSize = new(3 * ShapeFixtures.ColumnWidthEmu, 4 * ShapeFixtures.RowHeightEmu);
        ShapeEmu childOrigin = new(0, 0);
        ShapeEmu childSize = new(boxSize.XEmu / 2, boxSize.YEmu / 2);

        ShapeTransform group = new(boxOrigin, boxSize, ChildOffset: childOrigin, ChildExtent: childSize);

        ShapeFrame Member(string name, long x, long y, long cx, long cy, string preset, ShapeFill fill) => new(
            ShapeFrameElement.Shape,
            name,
            ShapeAnchor.TwoCell(1, 1, 1, 1),
            Preset: preset,
            Fill: fill,
            Transform: new ShapeTransform(new ShapeEmu(x, y), new ShapeEmu(cx, cy)));

        long half = childSize.XEmu / 2;
        long band = childSize.YEmu / 2;

        return
        [
            new ShapeFrame(
                ShapeFrameElement.Group,
                "Scaled Group",
                ShapeAnchor.TwoCell(1, 2, 4, 6),
                Fill: ShapeFill.Absent,
                Transform: group,
                Members:
                [
                    Member("Scaled Rect", 0, 0, half, band, "rect", ShapeFill.Solid("4472C4")),
                    Member("Scaled Ellipse", half, 0, half, band, "ellipse", ShapeFill.Solid("ED7D31")),
                    new ShapeFrame(
                        ShapeFrameElement.Shape,
                        "Scaled Text",
                        ShapeAnchor.TwoCell(1, 1, 1, 1),
                        Preset: "rect",
                        Fill: ShapeFill.None,
                        Text: ShapeText.Of("In group"),
                        Transform: new ShapeTransform(new ShapeEmu(0, band), new ShapeEmu(childSize.XEmu, band)),
                        TextBox: true),
                ]),

            new ShapeFrame(
                ShapeFrameElement.Group,
                "Nested Outer",
                ShapeAnchor.TwoCell(5, 2, 8, 6),
                Fill: ShapeFill.Absent,
                Transform: new ShapeTransform(boxOrigin, boxSize, ChildOffset: childOrigin, ChildExtent: boxSize),
                Members:
                [
                    Member("Outer Rect", 0, 0, half, band, "rect", ShapeFill.Solid("70AD47")),
                    new ShapeFrame(
                        ShapeFrameElement.Group,
                        "Nested Inner",
                        ShapeAnchor.TwoCell(1, 1, 1, 1),
                        Fill: ShapeFill.Absent,
                        Transform: new ShapeTransform(
                            new ShapeEmu(half, 0),
                            new ShapeEmu(boxSize.XEmu - half, boxSize.YEmu),
                            ChildOffset: childOrigin,
                            ChildExtent: new ShapeEmu(boxSize.XEmu - half, boxSize.YEmu)),
                        Members:
                        [
                            Member("Inner Rect", 0, 0, half, band, "rect", ShapeFill.Solid("FFC000")),
                            Member("Inner Ellipse", 0, band, half, band, "ellipse", ShapeFill.Solid("C00000")),
                        ]),
                ]),

            new ShapeFrame(
                ShapeFrameElement.Group,
                "Rotated Group",
                ShapeAnchor.TwoCell(9, 2, 12, 6),
                Fill: ShapeFill.Absent,

                // 1 800 000 sixtieth-thousandths is 30° clockwise about the group box's centre
                // (FS-19 §9.1 and §3). Its members carry no rotation of their own, so what turns them is the
                // group's transform and nothing else.
                Transform: new ShapeTransform(
                    boxOrigin,
                    boxSize,
                    Rotation: 1800000,
                    ChildOffset: childOrigin,
                    ChildExtent: boxSize),
                Members:
                [
                    Member("Rotated Rect", 0, 0, half, band, "rect", ShapeFill.Solid("4472C4")),
                    Member("Rotated Ellipse", half, band, half, band, "ellipse", ShapeFill.Solid("ED7D31")),
                ]),

            new ShapeFrame(
                ShapeFrameElement.Group,
                "Flipped Group",
                ShapeAnchor.TwoCell(1, 8, 4, 12),
                Fill: ShapeFill.Absent,
                Transform: new ShapeTransform(
                    boxOrigin,
                    boxSize,
                    FlipH: true,
                    ChildOffset: childOrigin,
                    ChildExtent: boxSize),
                Members:
                [
                    Member("Flipped Rect", 0, 0, half, band, "rect", ShapeFill.Solid("70AD47")),
                    Member("Flipped Arrow", half, band, half, band, "rightArrow", ShapeFill.Solid("FFC000")),
                ]),

            new ShapeFrame(
                ShapeFrameElement.Group,
                "Filled Group",
                ShapeAnchor.TwoCell(5, 8, 8, 12),

                // The group states a fill, one member inherits it with a:grpFill, one member is
                // hidden, and one is a connector with arrowheads — FS-19 §9's three member cases in
                // one frame.
                Fill: ShapeFill.Solid("D9D9D9"),
                Transform: new ShapeTransform(boxOrigin, boxSize, ChildOffset: childOrigin, ChildExtent: boxSize),
                Members:
                [
                    Member("Inherited Fill", 0, 0, half, band, "rect", ShapeFill.FromGroup),
                    new ShapeFrame(
                        ShapeFrameElement.Shape,
                        "Hidden Member",
                        ShapeAnchor.TwoCell(1, 1, 1, 1),
                        Preset: "rect",
                        Fill: ShapeFill.Solid("000000"),
                        Transform: new ShapeTransform(new ShapeEmu(half, 0), new ShapeEmu(half, band)),
                        Hidden: true),
                    new ShapeFrame(
                        ShapeFrameElement.Connector,
                        "Member Connector",
                        ShapeAnchor.TwoCell(1, 1, 1, 1),
                        Preset: "straightConnector1",
                        Line: new ShapeLine(
                            WidthEmu: 19050,
                            Rgb: "000000",
                            Head: new ShapeLineEnd("oval", "med", "med"),
                            Tail: new ShapeLineEnd("triangle", "lg", "lg")),
                        Transform: new ShapeTransform(new ShapeEmu(0, band), new ShapeEmu(boxSize.XEmu, band))),
                ]),
        ];
    }

    private static IReadOnlyList<ShapeFrame> RotationFrames()
    {
        const int PerBand = 4;
        const int Columns = 3;
        const int Rows = 4;

        ShapeAnchor At(int index) => Band(index, PerBand, Columns, Rows, firstRow: 2, rowStride: 5);

        ShapeEmu box = new(3 * ShapeFixtures.ColumnWidthEmu, 4 * ShapeFixtures.RowHeightEmu);
        ShapeEmu origin = new(0, 0);

        ShapeFrame Turned(int index, string name, string preset, ShapeTransform transform, ShapeFill fill) => new(
            ShapeFrameElement.Shape,
            name,
            At(index),
            Preset: preset,
            Fill: fill,
            Transform: transform);

        ShapeFrame TurnedBox(int index, string name, ShapeTransform? transform, ShapeText text) => new(
            ShapeFrameElement.Shape,
            name,
            At(index),
            Preset: "rect",
            Fill: ShapeFill.None,
            Line: new ShapeLine(WidthEmu: 9525, Rgb: "A6A6A6"),
            Text: text,
            Transform: transform,
            TextBox: true);

        return
        [
            // 2 700 000 is 45° clockwise.
            Turned(0, "Rect 45", "rect", new ShapeTransform(origin, box, Rotation: 2700000), ShapeFill.Solid("4472C4")),

            Turned(1, "Ellipse FlipV", "ellipse", new ShapeTransform(origin, box, FlipV: true), ShapeFill.Solid("ED7D31")),

            Turned(2, "Arrow FlipH", "rightArrow", new ShapeTransform(origin, box, FlipH: true), ShapeFill.Solid("70AD47")),

            // Both a flip and a non-zero rotation, which is the one case FS-19 §3's documented
            // order (flip, then rotate) is observable in — and the only frame in the tree that
            // earns `approximated` for OPEN-2.
            Turned(
                3,
                "Arrow FlipH Rot90",
                "rightArrow",
                new ShapeTransform(origin, box, Rotation: 5400000, FlipH: true),
                ShapeFill.Solid("FFC000")),

            TurnedBox(4, "Text Rot90", new ShapeTransform(origin, box, Rotation: 5400000), ShapeText.Of("Ninety")),

            TurnedBox(5, "Text Rot270", new ShapeTransform(origin, box, Rotation: 16200000), ShapeText.Of("Two seventy")),

            // The rotation is the BODY's rather than the shape's, which FS-19 §7.5 adds to the
            // shape's rather than replacing it with.
            TurnedBox(6, "Body Rot90", null, ShapeText.Of("Body") with { Rotation = 5400000 }),

            // @upright cancels the shape's rotation for the body alone.
            TurnedBox(
                7,
                "Upright Rotated",
                new ShapeTransform(origin, box, Rotation: 5400000),
                ShapeText.Of("Upright") with { Upright = true }),

            // Thirteen stated columns are 731.25 pt, wider than a US Letter portrait body, so this
            // frame is cut by the column-strip break FS-03 §6.3 puts between the two pages.
            new ShapeFrame(
                ShapeFrameElement.Shape,
                "Across The Break",
                ShapeAnchor.TwoCell(1, 13, ShapeFixtures.RotationColumns + 1, 17),
                Preset: "rect",
                Fill: ShapeFill.Solid("D9D9D9"),
                Line: new ShapeLine(WidthEmu: 9525, Rgb: "808080"),
                Text: ShapeText.Of("Across the break"),
                Transform: new ShapeTransform(
                    origin,
                    new ShapeEmu(ShapeFixtures.RotationColumns * ShapeFixtures.ColumnWidthEmu, 4 * ShapeFixtures.RowHeightEmu),
                    Rotation: 1200000)),
        ];
    }
}
