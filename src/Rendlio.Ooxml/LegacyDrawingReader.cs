using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the shapes of a sheet's legacy drawing (<c>xl/drawings/vmlDrawingN.vml</c>) by which Excel
/// prints embedded objects, ActiveX controls and pictures of the old kind (FS-01 §4.13).
/// </summary>
/// <remarks>
/// <para>
/// <b>Measured, not read off a standard</b> (Excel 16.0.20625, 30 December 2026). A shape prints when its
/// client data are of the kind <c>Pict</c> and it names a <c>v:shapetype</c> that the part holds. Its fill
/// and its line are its own, then those of the type, and a type whose <c>v:path</c> forbids them never has
/// one. The style's <c>rotation</c>, <c>flip</c> and margins change nothing.
/// </para>
/// <para>
/// <b>A form control prints without a type,</b> and has a fill and a line unless it states <c>f</c> for them,
/// whatever its type says (31 December 2026, FS-01 §4.15).
/// </para>
/// <para>
/// <b>The box of a note</b> stands in the same part (<c>ObjectType="Note"</c>) and is read only for a sheet
/// that prints its notes (FS-01 §4.16).
/// </para>
/// </remarks>
internal static class LegacyDrawingReader
{
    private const double DefaultLinePt = 0.75;
    private const double PixelEmu = 9525.0;

    /// <summary>What a stated length may be at most, in points: a sheet is not wider than this.</summary>
    private const double LongestPt = 1_000_000.0;

    /// <summary>The fill a note had by itself until Excel 2019. Beside it Excel prints every line and shadow black (measured).</summary>
    private const string OldNoteFill = "#ffffe1";

    /// <summary>The type of a text box, which every note has that nobody gave another form.</summary>
    private const string NoteType = "_x0000_t202";

    /// <summary>How far right and down the shadow of a note stands that states no place, in points.</summary>
    private const double ShadowOffsetPt = 2.0;

    /// <summary>What a note keeps free at the sides of its text where it states margins of its own, but not this one.</summary>
    private const double SideMarginPt = 7.2;

    /// <summary>The same above the text and below it.</summary>
    private const double UprightMarginPt = 3.6;

    /// <summary>How many lines and gaps the pattern of a note's outline may have.</summary>
    private const int LongestDash = 16;

    /// <summary>The colour of a note's shadow that states none.</summary>
    private static readonly Rgba ShadowGrey = new(0x8080_80FFu);

    private static readonly LegacyDrawing Empty = new([], [], new Dictionary<CellRef, NoteBox>());

    /// <summary>Reads the legacy drawing of a sheet.</summary>
    /// <param name="package">The container.</param>
    /// <param name="governor">The run's governor; the pictures count against FS-12 §11 item 1.</param>
    /// <param name="report">The run accumulator: W1005 for a part that is not well-formed.</param>
    /// <param name="sheetName">The sheet, which the message of the picture limit names.</param>
    /// <param name="drawing">The sheet's <c>legacyDrawing</c> relationship, or <see langword="null"/>.</param>
    /// <param name="notes">Whether the boxes of the notes are wanted.</param>
    /// <returns>
    /// The shapes; none for a sheet without the part. <see langword="null"/> when the part cannot be read.
    /// </returns>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    internal static LegacyDrawing? Read(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        string sheetName,
        GraphPart? drawing,
        bool notes = false) =>
        drawing?.Part is not { } part
            ? Empty
            : PartReader.ReadRepaired(
                package,
                governor,
                report,
                part,
                PartRequirement.Optional,
                reader => Parse(reader, governor, sheetName, notes),
                applyMarkupCompatibility: false,
                CloseBreaks);

    /// <summary>
    /// The part with every <c>&lt;br&gt;</c> written as an empty element. Excel writes the lines of a
    /// button's text as HTML does, and such a part is no well-formed XML although nothing is wrong with it.
    /// </summary>
    /// <param name="part">The bytes of the part, at their start.</param>
    /// <returns>The same stream, or a corrected copy.</returns>
    internal static MemoryStream CloseBreaks(MemoryStream part)
    {
        ReadOnlySpan<byte> rest = part.GetBuffer().AsSpan((int)part.Position, (int)(part.Length - part.Position));
        MemoryStream? closed = null;
        while (rest.IndexOf("<br>"u8) is var found and >= 0)
        {
            closed ??= new MemoryStream(rest.Length + 64);
            closed.Write(rest[..found]);
            closed.Write("<br/>"u8);
            rest = rest[(found + 4)..];
        }

        if (closed is null)
        {
            return part;
        }

        closed.Write(rest);
        closed.Position = 0;
        part.Dispose();
        return closed;
    }

    private static LegacyDrawing Parse(XmlReader reader, ResourceGovernor governor, string sheetName, bool notes)
    {
        var types = new Dictionary<string, ShapeType>(StringComparer.Ordinal);
        var pictures = new List<(LegacyShape Shape, int Order)>();
        var forms = new List<(LegacyForm Form, int Order)>();
        var boxes = new Dictionary<CellRef, NoteBox>();
        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        // The type of a shape may stand behind it, so every picture is composed when the part is read.
        var drafts = new List<Draft>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                Walk(reader, grouped: false);
                break;
            }
        }

        foreach (Draft draft in drafts)
        {
            pictures.Add((draft.Compose(types.GetValueOrDefault(draft.Type ?? string.Empty)), draft.Order));
        }

        void AddBox(Draft draft, string? form)
        {
            if (draft.NoteCell is { } cell)
            {
                // Of two boxes for one cell the first counts.
                boxes.TryAdd(cell, draft.ComposeNote(form));
            }
        }

        // OrderBy is stable: of two with one z-index the later stands above.
        return new LegacyDrawing(
            [.. pictures.OrderBy(static one => one.Order).Select(static one => one.Shape)],
            [.. forms.OrderBy(static one => one.Order).Select(static one => one.Form)],
            boxes);

        void Walk(XmlReader inside, bool grouped) => XmlSubtree.Children(inside, () =>
        {
            if (!IsVml(inside))
            {
                return false;
            }

            checkpoints.Advance();
            switch (inside.LocalName)
            {
                case "shapetype":
                    if (inside.GetAttribute("id") is { Length: > 0 } type)
                    {
                        types.TryAdd(type, ShapeType.Read(inside));
                    }

                    return true;

                case "group":
                    Walk(inside, grouped: true);
                    return true;

                // Another form that a note was given by hand. No object and no control has one of these.
                case "rect" or "roundrect" or "oval" or "line" or "polyline" or "arc" or "curve":
                    if (notes)
                    {
                        var form = Draft.Read(inside, grouped);
                        AddBox(form, inside.LocalName);
                    }

                    return true;

                case "shape":
                    var draft = Draft.Read(inside, grouped);
                    if (notes)
                    {
                        AddBox(draft, draft.Type is null or NoteType ? null : "v:shape/@type");
                    }

                    if (!draft.IsPicture)
                    {
                        if (draft.IsForm)
                        {
                            forms.Add((draft.Form(), draft.Order));
                        }
                    }
                    else if (drafts.Count >= governor.Limits.MaxImagesPerSheet)
                    {
                        throw new ResourceLimitException(
                            LimitKind.ImagesPerSheet, sheetName, governor.Limits.MaxImagesPerSheet);
                    }
                    else
                    {
                        drafts.Add(draft);
                    }

                    return true;

                default:
                    return false;
            }
        });
    }

    private static bool IsVml(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.Vml, StringComparison.Ordinal);

    private static bool IsVmlExcel(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.VmlExcel, StringComparison.Ordinal);

    /// <summary>VML's booleans: <c>t</c>, <c>true</c>, <c>f</c>, <c>false</c>; anything else states nothing.</summary>
    private static bool? Flag(string? text) => text?.Trim().ToUpperInvariant() switch
    {
        "T" or "TRUE" => true,
        "F" or "FALSE" => false,
        _ => null,
    };

    /// <summary>A length with its unit, in points; without one it is in EMU. Below nought it is none.</summary>
    private static double? Points(string? text) => SignedPoints(text) is { } points && points >= 0.0 ? points : null;

    /// <summary>The same, on either side of nought.</summary>
    private static double? SignedPoints(string? text)
    {
        if (text?.Trim() is not { Length: > 0 } value)
        {
            return null;
        }

        int end = value.Length;
        while (end > 0 && char.IsAsciiLetter(value[end - 1]))
        {
            end--;
        }

        double? unit = value[end..].ToUpperInvariant() switch
        {
            "" or "EMU" => 1.0 / 12700.0,
            "PT" => 1.0,
            "PX" => 0.75,
            "PC" => 12.0,
            "IN" => 72.0,
            "CM" => 72.0 / 2.54,
            "MM" => 72.0 / 25.4,
            _ => null,
        };

        return unit is { } factor && Number(value.AsSpan(0, end)) is { } number && number * factor is >= -LongestPt and <= LongestPt
            ? number * factor
            : null;
    }

    /// <summary>A number, with an exponent or without: Excel writes a line that was given no weight as <c>3e-5mm</c>.</summary>
    private static double? Number(ReadOnlySpan<char> text) =>
        double.TryParse(
            text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,
            out double number)
        && double.IsFinite(number)
            ? number
            : null;

    /// <summary>A part of one: <c>16384f</c> in 65536ths, <c>25%</c> or <c>.25</c>.</summary>
    private static double? Fraction(string? text)
    {
        if (text?.Trim() is not { Length: > 0 } value)
        {
            return null;
        }

        return value[^1] switch
        {
            'f' or 'F' => Number(value.AsSpan(0, value.Length - 1)) / 65536.0,
            '%' => Number(value.AsSpan(0, value.Length - 1)) / 100.0,
            _ => Number(value),
        };
    }

    /// <summary>A colour through which that much of what lies below is seen.</summary>
    /// <param name="colour">The colour.</param>
    /// <param name="opacity">How much of it is there, or <see langword="null"/> for all.</param>
    private static Rgba Through(Rgba colour, double? opacity) => opacity is { } share
        ? new Rgba((colour.Value & 0xFFFF_FF00u) | (uint)Math.Round(255.0 * Math.Clamp(share, 0.0, 1.0)))
        : colour;

    /// <summary>A colour: <c>#rrggbb</c>, <c>#rgb</c> or a name, each with an index in brackets or without.</summary>
    private static Rgba? Colour(string text)
    {
        int bracket = text.IndexOf('[', StringComparison.Ordinal);
        string name = (bracket < 0 ? text : text[..bracket]).Trim();
        if (name.StartsWith('#'))
        {
            string digits = name[1..];
            if (digits.Length == 3)
            {
                digits = string.Concat(digits.SelectMany(static digit => new[] { digit, digit }));
            }

            return Rgba.TryParseRgb(digits, out Rgba stated) ? stated : null;
        }

        return name.ToUpperInvariant() switch
        {
            "BLACK" or "BUTTONTEXT" => Rgba.FromRgb(0x00_0000u),
            "SILVER" => Rgba.FromRgb(0xC0_C0C0u),
            "GRAY" => Rgba.FromRgb(0x80_8080u),
            "WHITE" or "BUTTONHIGHLIGHT" => Rgba.FromRgb(0xFF_FFFFu),
            "MAROON" => Rgba.FromRgb(0x80_0000u),
            "RED" => Rgba.FromRgb(0xFF_0000u),
            "PURPLE" => Rgba.FromRgb(0x80_0080u),
            "FUCHSIA" => Rgba.FromRgb(0xFF_00FFu),
            "GREEN" => Rgba.FromRgb(0x00_8000u),
            "LIME" => Rgba.FromRgb(0x00_FF00u),
            "OLIVE" => Rgba.FromRgb(0x80_8000u),
            "YELLOW" => Rgba.FromRgb(0xFF_FF00u),
            "NAVY" => Rgba.FromRgb(0x00_0080u),
            "BLUE" => Rgba.FromRgb(0x00_00FFu),
            "TEAL" => Rgba.FromRgb(0x00_8080u),
            "AQUA" => Rgba.FromRgb(0x00_FFFFu),
            "BUTTONFACE" or "THREEDFACE" or "MENU" => System("btnFace"),
            "BUTTONSHADOW" or "THREEDSHADOW" => System("btnShadow"),
            "INFOBACKGROUND" => System("infoBk"),

            // What Excel writes for the line and the shadow of a note; it prints both black (measured).
            "NONE" when text.Contains("[81]", StringComparison.Ordinal) => Rgba.Black,
            _ => System(name),
        };

        static Rgba? System(string name) => ThemeColors.TryGetSystemColor(name, out Rgba color) ? color : null;
    }

    /// <summary>What a <c>v:shapetype</c> gives its shapes.</summary>
    private sealed record ShapeType(bool? Filled, bool? Stroked, bool? Fillable, bool? Strokable)
    {
        internal static ShapeType Read(XmlReader reader)
        {
            bool? filled = Flag(reader.GetAttribute("filled"));
            bool? stroked = Flag(reader.GetAttribute("stroked"));
            bool? fillable = null;
            bool? strokable = null;
            XmlSubtree.Children(reader, () =>
            {
                if (IsVml(reader) && string.Equals(reader.LocalName, "path", StringComparison.Ordinal))
                {
                    fillable = Flag(reader.GetAttribute("fillok"));
                    strokable = Flag(reader.GetAttribute("strokeok"));
                }

                return false;
            });

            return new ShapeType(filled, stroked, fillable, strokable);
        }
    }

    /// <summary>One <c>v:shape</c> as it stands, before its type is known.</summary>
    private sealed class Draft
    {
        private readonly List<string> _constructs = [];
        private bool _grouped;
        private bool? _filled;
        private bool? _stroked;
        private bool? _fillable;
        private bool? _strokable;
        private string? _fillColour;
        private string? _lineColour;
        private string? _weight;
        private double? _fillOpacity;
        private double? _lineOpacity;
        private bool _patterned;
        private string? _image;
        private PictureCrop? _crop;
        private DrawingAnchor? _anchor;
        private bool _hidden;
        private bool _print = true;
        private FormControlKind? _kind;
        private FormControlState _state;
        private string? _link;
        private string? _entries;
        private List<string>? _ownEntries;
        private int _chosen;
        private IReadOnlyList<int>? _allChosen;
        private bool _several;
        private int _value;
        private int _rows;
        private int _minimum;
        private int _maximum;
        private bool _horizontal;
        private string? _across;
        private string? _down;
        private IReadOnlyList<TextParagraph> _text = [];
        private int? _row;
        private int? _column;
        private string? _dash;
        private bool _casts;
        private bool _isTurned;
        private bool _hasOwnMargins;
        private string? _margins;
        private bool _isObscured;
        private string? _shadowColour;
        private string? _shadowOffset;
        private double? _shadowOpacity;

        internal string Id { get; private set; } = string.Empty;

        internal string? Type { get; private set; }

        internal bool IsPicture { get; private set; }

        internal bool IsForm { get; private set; }

        internal bool IsNote { get; private set; }

        /// <summary>The cell of a note, which its client data count from nought.</summary>
        internal CellRef? NoteCell =>
            IsNote && _row is >= 0 and < CellRef.MaxRow && _column is >= 0 and < CellRef.MaxColumn
                ? new CellRef(_row.Value + 1, _column.Value + 1)
                : null;

        internal bool Printed => !_hidden && _print;

        internal int Order { get; private set; }

        internal static Draft Read(XmlReader reader, bool grouped)
        {
            var draft = new Draft
            {
                Id = reader.GetAttribute("spid", OoxmlNamespaces.VmlOffice) ?? reader.GetAttribute("id") ?? string.Empty,
                Type = reader.GetAttribute("type")?.TrimStart('#'),
                _grouped = grouped,
                _filled = Flag(reader.GetAttribute("filled")),
                _stroked = Flag(reader.GetAttribute("stroked")),
                _fillColour = reader.GetAttribute("fillcolor"),
                _lineColour = reader.GetAttribute("strokecolor"),
                _weight = reader.GetAttribute("strokeweight"),
                _hasOwnMargins = !string.Equals(
                    reader.GetAttribute("insetmode", OoxmlNamespaces.VmlOffice), "auto", StringComparison.OrdinalIgnoreCase),
            };

            draft.ReadStyle(reader.GetAttribute("style") ?? string.Empty);
            XmlSubtree.Children(reader, () => draft.ReadChild(reader));
            return draft;
        }

        internal LegacyShape Compose(ShapeType? type)
        {
            Rgba? fill = null;
            Rgba? line = null;
            if (type is not null)
            {
                if ((_filled ?? type.Filled ?? true) && (_fillable ?? type.Fillable ?? true))
                {
                    fill = Fill();
                }

                if ((_stroked ?? type.Stroked ?? true) && (_strokable ?? type.Strokable ?? true))
                {
                    line = _patterned ? null : Line();
                }
            }

            return new LegacyShape(
                Id,
                _anchor,
                _image,
                _crop,
                fill is null && line is null ? null : new LegacyBox(fill, line, Points(_weight) ?? DefaultLinePt),
                Drawn: type is not null,
                _hidden,
                _print,
                _grouped,
                _constructs);
        }

        /// <summary>The shape as the box of a note (FS-01 §4.16).</summary>
        /// <param name="form">The name of the form it has instead of a rectangle, or <see langword="null"/>.</param>
        /// <returns>The box.</returns>
        internal NoteBox ComposeNote(string? form)
        {
            // Drawn for a note, although not for a picture.
            _constructs.Remove("v:shadow");
            _constructs.Remove("v:stroke/@dashstyle");
            if (form is not null)
            {
                Undrawn(form);
            }

            if (_isTurned)
            {
                Undrawn("v:textbox/@style layout-flow");
            }

            // In capital or in small letters, as ClosedXML writes them, but not with a blank beside them (measured).
            HorizontalAlignment across = _across?.ToUpperInvariant() switch
            {
                "CENTER" => HorizontalAlignment.Center,
                "RIGHT" => HorizontalAlignment.Right,
                "JUSTIFY" => HorizontalAlignment.Justify,
                "DISTRIBUTED" => HorizontalAlignment.Distributed,
                _ => HorizontalAlignment.Left,
            };
            VerticalAlignment down = _down?.ToUpperInvariant() switch
            {
                "CENTER" => VerticalAlignment.Center,
                "BOTTOM" => VerticalAlignment.Bottom,
                "JUSTIFY" => VerticalAlignment.Justify,
                "DISTRIBUTED" => VerticalAlignment.Distributed,
                _ => VerticalAlignment.Top,
            };
            if (across is HorizontalAlignment.Justify or HorizontalAlignment.Distributed)
            {
                Undrawn("x:TextHAlign");
            }

            bool isOld = string.Equals(_fillColour?.Trim(), OldNoteFill, StringComparison.OrdinalIgnoreCase);
            Rgba? fill = (_filled ?? true) ? Fill() : null;
            Rgba stroke = isOld ? Rgba.Black : Stated(_lineColour, Rgba.Black, "strokecolor");
            NoteBoxLine? line = (_stroked ?? true) ? new NoteBoxLine(stroke, Points(_weight) ?? DefaultLinePt, Dash()) : null;
            NoteBoxShadow? shadow = null;
            if (_casts)
            {
                string[] offset = _shadowOffset?.Split(',', 3) ?? [];
                shadow = new NoteBoxShadow(
                    Through(isOld ? Rgba.Black : Stated(_shadowColour, ShadowGrey, "v:shadow/@color"), _shadowOpacity),
                    (offset.Length > 0 ? SignedPoints(offset[0]) : null) ?? ShadowOffsetPt,
                    (offset.Length > 1 ? SignedPoints(offset[1]) : null) ?? ShadowOffsetPt,
                    _isObscured);
            }

            return new NoteBox(
                _anchor, Printed, Order, fill, line, stroke, shadow, across, down, _hasOwnMargins ? Margins() : null, _constructs);
        }

        /// <summary>The margins of the text: left, above, right and below, with commas or blanks between them.</summary>
        private NoteBoxMargins Margins()
        {
            string stated = _margins ?? string.Empty;
            string[] parts = stated.Contains(',', StringComparison.Ordinal)
                ? stated.Split(',', 5)
                : stated.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
            return new NoteBoxMargins(
                Side(0) ?? SideMarginPt, Side(1) ?? UprightMarginPt, Side(2) ?? SideMarginPt, Side(3) ?? UprightMarginPt);

            double? Side(int at) => at < parts.Length ? SignedPoints(parts[at]) : null;
        }

        /// <summary>The pattern of the outline: numbers in turn for a line and a gap, or the name of one.</summary>
        private double[]? Dash()
        {
            if (_dash is not { Length: > 0 } stated || string.Equals(stated, "solid", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(stated, "dash", StringComparison.OrdinalIgnoreCase))
            {
                return [4.0, 3.0];
            }

            string[] parts = stated.Split(' ', LongestDash + 1, StringSplitOptions.RemoveEmptyEntries);
            double[] lengths = [.. parts.Select(static part => Number(part) is { } length and > 0.0 and <= 100.0 ? length : 0.0)];
            if (lengths.Length < 2 || lengths.Length % 2 != 0 || lengths.Contains(0.0))
            {
                Undrawn("v:stroke/@dashstyle");
                return null;
            }

            return lengths;
        }

        internal LegacyForm Form()
        {
            Rgba? fill = _filled ?? true ? Fill() : null;
            Rgba? line = (_stroked ?? true) && !_patterned ? Line() : null;
            return new LegacyForm(
                Id,
                _grouped ? null : _anchor,
                fill is null && line is null ? null : new LegacyBox(fill, line, Points(_weight) ?? DefaultLinePt),
                _hidden,
                _print,
                _kind is not { } kind
                    ? null
                    : new FormControl(kind)
                    {
                        State = _state,
                        LinkedCell = _link,
                        Entries = _entries,
                        OwnEntries = _ownEntries,
                        Chosen = _chosen,
                        AllChosen = _several ? _allChosen ?? [] : null,
                        Value = _value,
                        Rows = kind == FormControlKind.ListBox ? _rows : 0,
                        Minimum = _minimum,
                        Maximum = _maximum,
                        Horizontal = _horizontal,
                        Text = LegacyText.Body(_text, kind, _across?.Trim(), _down?.Trim()),
                    },
                _constructs);
        }

        private Rgba Fill() => Through(Stated(_fillColour, Rgba.White, "fillcolor"), _fillOpacity);

        private Rgba Line() => Through(Stated(_lineColour, Rgba.Black, "strokecolor"), _lineOpacity);

        private Rgba Stated(string? text, Rgba otherwise, string attribute)
        {
            if (text is null)
            {
                return otherwise;
            }

            if (Colour(text) is { } colour)
            {
                return colour;
            }

            Undrawn(attribute);
            return otherwise;
        }

        private void ReadStyle(string style)
        {
            foreach (string declaration in style.Split(';'))
            {
                int colon = declaration.IndexOf(':', StringComparison.Ordinal);
                if (colon < 0)
                {
                    continue;
                }

                string value = declaration[(colon + 1)..].Trim();
                switch (declaration[..colon].Trim())
                {
                    case "visibility":
                        _hidden = string.Equals(value, "hidden", StringComparison.OrdinalIgnoreCase);
                        break;

                    case "z-index":
                        Order = int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int order) ? order : 0;
                        break;

                    default:
                        break;
                }
            }
        }

        private bool ReadChild(XmlReader reader)
        {
            if (IsVmlExcel(reader) && string.Equals(reader.LocalName, "ClientData", StringComparison.Ordinal))
            {
                ReadClientData(reader);
                return true;
            }

            if (!IsVml(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case "fill":
                    _filled = Flag(reader.GetAttribute("on")) ?? _filled;
                    _fillColour = reader.GetAttribute("color") ?? _fillColour;
                    _fillOpacity = Fraction(reader.GetAttribute("opacity"));
                    Undrawn(reader, "v:fill", "type", "solid");
                    break;

                case "stroke":
                    _stroked = Flag(reader.GetAttribute("on")) ?? _stroked;
                    _lineColour = reader.GetAttribute("color") ?? _lineColour;
                    _weight = reader.GetAttribute("weight") ?? _weight;
                    _dash = reader.GetAttribute("dashstyle")?.Trim();
                    _lineOpacity = Fraction(reader.GetAttribute("opacity"));

                    // Of a line that is a picture, as every pattern is, Excel prints nothing.
                    _patterned = reader.GetAttribute("filltype") is { } paint
                        && !string.Equals(paint, "solid", StringComparison.OrdinalIgnoreCase)
                        && reader.GetAttribute("relid", OoxmlNamespaces.VmlOffice) is not null;
                    Undrawn(reader, "v:stroke", "dashstyle", "solid");
                    Undrawn(reader, "v:stroke", "linestyle", "single");
                    break;

                case "path":
                    _fillable = Flag(reader.GetAttribute("fillok"));
                    _strokable = Flag(reader.GetAttribute("strokeok"));
                    break;

                case "imagedata":
                    ReadImage(reader);
                    break;

                case "shadow":
                    if (Flag(reader.GetAttribute("on")) == true)
                    {
                        _casts = true;
                        _shadowColour = reader.GetAttribute("color");
                        _shadowOffset = reader.GetAttribute("offset");
                        _shadowOpacity = Fraction(reader.GetAttribute("opacity"));
                        _isObscured = Flag(reader.GetAttribute("obscured")) == true;
                        Undrawn("v:shadow");
                    }

                    break;

                case "textbox":
                    _margins = reader.GetAttribute("inset");
                    _isTurned = reader.GetAttribute("style")?.Contains("layout-flow", StringComparison.OrdinalIgnoreCase) == true;
                    _text = LegacyText.Read(reader, Colour);
                    return true;

                default:
                    break;
            }

            return false;
        }

        private void ReadImage(XmlReader reader)
        {
            _image = reader.GetAttribute("relid", OoxmlNamespaces.VmlOffice);
            var crop = new PictureCrop(Cut("cropleft"), Cut("croptop"), Cut("cropright"), Cut("cropbottom"));
            _crop = crop == default ? null : crop;
            foreach (string effect in (string[])["gain", "blacklevel", "gamma", "grayscale", "bilevel", "chromakey"])
            {
                Undrawn(reader, "v:imagedata", effect, "f");
            }

            // Thousandths of a percent, as an a:srcRect has them. The conversion saturates.
            int Cut(string side) => (int)Math.Clamp(
                Math.Round(100_000.0 * (Fraction(reader.GetAttribute(side)) ?? 0.0)), int.MinValue, int.MaxValue);
        }

        private void Undrawn(XmlReader reader, string element, string attribute, string nothing)
        {
            if (reader.GetAttribute(attribute) is { Length: > 0 } value
                && !string.Equals(value, nothing, StringComparison.OrdinalIgnoreCase))
            {
                Undrawn($"{element}/@{attribute}");
            }
        }

        /// <summary>Names a detail that is not drawn, once however often the shape states it.</summary>
        private void Undrawn(string construct)
        {
            if (!_constructs.Contains(construct))
            {
                _constructs.Add(construct);
            }
        }

        private void ReadClientData(XmlReader reader)
        {
            switch (reader.GetAttribute("ObjectType"))
            {
                case "Pict":
                    IsPicture = true;
                    break;

                case "Note":
                    IsNote = true;
                    break;

                case "Button" or "Checkbox" or "Dialog" or "Drop" or "Edit" or "GBox" or "Label" or "List"
                    or "Radio" or "Scroll" or "Spin":
                    IsForm = true;
                    _kind = reader.GetAttribute("ObjectType") switch
                    {
                        "Button" => FormControlKind.Button,
                        "Checkbox" => FormControlKind.CheckBox,
                        "Drop" => FormControlKind.DropDown,
                        "GBox" => FormControlKind.GroupBox,
                        "Label" => FormControlKind.Label,
                        "List" => FormControlKind.ListBox,
                        "Radio" => FormControlKind.OptionButton,
                        "Scroll" => FormControlKind.ScrollBar,
                        "Spin" => FormControlKind.Spinner,
                        _ => null,
                    };
                    break;

                default:
                    break;
            }

            XmlSubtree.Children(reader, () =>
            {
                if (!IsVmlExcel(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "Anchor":
                        _anchor = Anchor(XmlText.Read(reader));
                        return true;

                    case "PrintObject":
                        _print = Flag(XmlText.Read(reader)) ?? true;
                        return true;

                    case "Row":
                        _row = Index(XmlText.Read(reader));
                        return true;

                    case "Column":
                        _column = Index(XmlText.Read(reader));
                        return true;

                    case "Checked":
                        _state = Whole(reader) switch
                        {
                            1 => FormControlState.On,
                            2 => FormControlState.Mixed,
                            _ => FormControlState.Off,
                        };
                        return true;

                    case "FmlaLink":
                        _link = Reference(reader);
                        return true;

                    case "FmlaRange":
                        _entries = Reference(reader);
                        return true;

                    case "ListItem":
                        (_ownEntries ??= []).Add(XmlText.Read(reader));
                        return true;

                    case "Sel":
                        _chosen = Whole(reader);
                        return true;

                    case "SelType":
                        _several = XmlText.Read(reader).Trim() is "Multi" or "Extend";
                        return true;

                    case "MultiSel":
                        _allChosen = FormControlReader.Chosen(XmlText.Read(reader));
                        return true;

                    case "Val":
                        _value = Whole(reader);
                        return true;

                    case "Page":
                        // A list has 32,767 rows at most, and none where more are stated.
                        _rows = Whole(reader) is var rows and <= short.MaxValue ? rows : 0;
                        return true;

                    case "Min":
                        _minimum = Whole(reader);
                        return true;

                    case "Max":
                        _maximum = Whole(reader);
                        return true;

                    case "Horiz":
                        _horizontal = Flag(XmlText.Read(reader)) ?? true;
                        return true;

                    case "TextHAlign":
                        _across = XmlText.Read(reader);
                        return true;

                    case "TextVAlign":
                        _down = XmlText.Read(reader);
                        return true;

                    case "Camera":
                        // A picture that shows cells. Excel paints the cells anew, and what the file holds is
                        // the picture of the last time.
                        if (Flag(XmlText.Read(reader)) ?? true)
                        {
                            Undrawn("x:Camera");
                        }

                        return true;

                    default:
                        return false;
                }
            });
        }

        private static int? Index(string text) => int.TryParse(
            text,
            NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture,
            out int number)
                ? number
                : null;

        /// <summary>A number of a list or a scroll bar, none of which is below nought; anything else is nought.</summary>
        private static int Whole(XmlReader reader) => int.TryParse(
            XmlText.Read(reader).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;

        private static string? Reference(XmlReader reader) => XmlText.Read(reader).Trim() is { Length: > 0 } text ? text : null;

        /// <summary>
        /// Eight whole numbers: the column, the pixels into it, the row and the pixels into it, for each of the
        /// two corners. Columns and rows count from nought, and a pixel is a 96th of an inch.
        /// </summary>
        private static DrawingAnchor? Anchor(string text)
        {
            Span<int> numbers = stackalloc int[8];
            string[] parts = text.Split(',', numbers.Length + 1);
            if (parts.Length != numbers.Length)
            {
                return null;
            }

            for (int index = 0; index < numbers.Length; index++)
            {
                if (!int.TryParse(
                    parts[index],
                    NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                    CultureInfo.InvariantCulture,
                    out numbers[index]))
                {
                    return null;
                }
            }

            return new DrawingAnchor(
                DrawingAnchorKind.TwoCell,
                Corner(numbers[0], numbers[1], numbers[2], numbers[3]),
                Corner(numbers[4], numbers[5], numbers[6], numbers[7]),
                Position: null,
                Extent: null);

            // One past the largest number stays the largest, as the drawing part's own indices do.
            static DrawingAnchorCell Corner(int column, int x, int row, int y) => new(
                Math.Min(column, int.MaxValue - 1) + 1,
                (long)(x * PixelEmu),
                Math.Min(row, int.MaxValue - 1) + 1,
                (long)(y * PixelEmu));
        }
    }
}
