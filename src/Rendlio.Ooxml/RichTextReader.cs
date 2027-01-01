using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>si</c> (shared strings) or <c>is</c> (inline) element into a
/// <see cref="RichText"/> — the single reader FS-01 §5 describes for both, because the two are
/// the same content model under different names (<c>CT_Rst</c>).
/// </summary>
/// <remarks>
/// <para>An instance belongs to one workbook read and is handed to both callers:
/// <see cref="SharedStringReader"/> for the string table, and the worksheet's value reader for a
/// cell carrying <c>t="inlineStr"</c> (§4.3). It has to be one object rather than a static method
/// because <b>W2009 is reported once per workbook</b>, and "once" is a fact about the run, not
/// about a string.</para>
/// <para>The walk is <b>depth-relative</b>, like <see cref="ThemeReader"/>'s and for a sharper
/// reason: a <c>si</c> may carry <c>rPh</c> phonetic runs, and an <c>rPh</c> holds a <c>t</c> of
/// its own. A reader matching <c>t</c> by name at any depth would splice furigana into the middle
/// of the cell's text. Depth-relative matching leaves <c>rPh</c> and <c>phoneticPr</c> untouched
/// and unread — the W1025 they owe belongs to the reader that also knows whether the sheet
/// <em>displays</em> them, which is the worksheet reader's <c>phoneticPr</c>.</para>
/// <para>Thread safety: reads may run concurrently — §3 permits parallel sheet parsing — so the
/// once-per-workbook flag is interlocked and everything else is a local. <see cref="ReportBuilder"/>
/// is itself lock-protected. Determinism is unaffected: W2009 carries no location and no argument,
/// so which read wins the race cannot change what the report says (FS-00 §3 R4).</para>
/// </remarks>
public sealed class RichTextReader
{
    /// <summary>
    /// The deviation wording for the <c>F-PARSE-rich-text</c> occurrences §5 makes
    /// <c>approximated</c>. One sentence for every cause, because
    /// <see cref="ReportBuilder.Add"/> keeps the first non-null detail for an aggregate and a
    /// per-occurrence wording would make which one survives depend on read order.
    /// </summary>
    internal const string LegacyRunPropertiesIgnored =
        "A run of formatted text states outline, shadow, condense or extend, which is read and not drawn, so the "
        + "run prints without the effect. The W2009 beside this entry records it once for the workbook.";

    private const string InlineStringElement = "is";
    private const string TextElement = "t";
    private const string RunElement = "r";
    private const string RunPropertiesElement = "rPr";
    private const string FontNameElement = "rFont";
    private const string SizeElement = "sz";
    private const string BoldElement = "b";
    private const string ItalicElement = "i";
    private const string UnderlineElement = "u";
    private const string StrikeElement = "strike";
    private const string VertAlignElement = "vertAlign";
    private const string ColorElement = "color";
    private const string FamilyElement = "family";
    private const string CharsetElement = "charset";
    private const string SchemeElement = "scheme";
    private const string OutlineElement = "outline";
    private const string ShadowElement = "shadow";
    private const string CondenseElement = "condense";
    private const string ExtendElement = "extend";

    private const string ValueAttribute = "val";

    /// <summary>The indexed colour Excel gives the text of a note: the one of Windows' own notes, no entry of the palette.</summary>
    private const string NoteTextIndex = "81";

    /// <summary>What is read: the text of a cell, or of a note, which may print without its runs' properties.</summary>
    private enum Use
    {
        Cell,
        Note,
        PlainNote,
    }

    private readonly ReportBuilder _report;
    private readonly ResolvedTheme? _theme;
    private readonly IndexedPalette _palette;

    /// <summary>The workbook's first font, as the properties of a run that is written in it.</summary>
    private readonly RunProperties _firstFont;

    private int _legacyReported;

    /// <summary>Creates the reader for one workbook.</summary>
    /// <param name="report">The run accumulator; W2009, W2010 and the colour codes land here.</param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when the caller has none. Supplies
    /// both the <c>@theme</c> colour slots (§6.7.2) and the <c>scheme</c> typefaces (§6.4).
    /// </param>
    /// <param name="palette">
    /// The workbook's legacy palette (<see cref="IndexedPalette.Default"/> when unoverridden).
    /// </param>
    /// <param name="firstFont">
    /// The first record of the workbook's <c>fonts</c>, or <see langword="null"/> when there is none.
    /// §5: a run with properties of its own takes the typeface and the size it does not state from
    /// this font, and a run without any that follows such a run takes all of it. A typeface or a
    /// size that the record does not state either is the cell's.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> or <paramref name="palette"/> is null.</exception>
    public RichTextReader(
        ReportBuilder report,
        ResolvedTheme? theme,
        IndexedPalette palette,
        FontRecord? firstFont = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(palette);

        _report = report;
        _theme = theme;
        _palette = palette;

        FontRecord first = firstFont ?? FontRecord.Default;
        _firstFont = new RunProperties(
            first.Name,
            first.SizePt,
            first.Bold,
            first.Italic,
            first.Underline,
            first.Strike,
            first.VertAlign,
            first.Color ?? Rgba.Black,
            first.Scheme)
        {
            ColorKind = first.Color is null ? FontColorKind.Automatic : first.ColorKind,
        };
    }

    /// <summary>Whether a string read so far carries phonetic guide text (<c>rPh</c>, FS-01 §4.9).</summary>
    internal bool HasPhoneticGuides { get; private set; }

    /// <summary>
    /// Reads the element the reader is positioned on, leaving the reader on that element's end tag
    /// so the caller's own <see cref="XmlReader.Read"/> continues with the next sibling.
    /// </summary>
    /// <param name="reader">A reader positioned on a <c>si</c> or an <c>is</c> element.</param>
    /// <param name="locate">
    /// Where the string is, for the report entries this read may raise. A <b>factory</b>, and
    /// deliberately: it is called only when there is something to report, so a two-million-entry
    /// shared-string table (FS-12 §5) does not build two million locations nothing ever reads.
    /// </param>
    /// <returns>
    /// The string's runs, in document order. Never empty — a <c>si</c> holding neither a <c>t</c>
    /// nor an <c>r</c> yields <see cref="RichText.Empty"/>, so no consumer needs a "no runs" case.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <remarks>
    /// §5 admits two shapes — "a single <c>t</c> child (one run, no properties) or a sequence of
    /// <c>r</c> runs" — and the schema admits only one of them per string. A file mixing them is
    /// read in document order rather than refused: both forms are readable text, and dropping half
    /// of a cell's characters to punish its producer would be the silent approximation FS-00 §10
    /// forbids. A second <c>t</c> directly under the string is the one case that cannot be honoured
    /// that way (it is the *same* run twice, not another one), so the first wins.
    /// </remarks>
    public RichText Read(XmlReader reader, Func<ReportLocation> locate) => ReadRuns(reader, locate, Use.Cell);

    /// <summary>Reads the <c>text</c> of a note (§4.16), the same content model under a third name.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="plain">
    /// Whether the note prints in one font whatever its runs state (FS-03 §16.1): then their properties are not read,
    /// and nothing is said of what they ask for.
    /// </param>
    /// <param name="locate">Where the note is.</param>
    /// <returns>The runs.</returns>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    internal RichText ReadNote(XmlReader reader, bool plain, Func<ReportLocation> locate) =>
        ReadRuns(reader, locate, plain ? Use.PlainNote : Use.Note);

    private RichText ReadRuns(XmlReader reader, Func<ReportLocation> locate, Use use)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(locate);

        // The one place the two element names part company. An inline string is a feature in its
        // own right — it is the cell rather than the string table that carries the text — and this
        // reader is what knows one was read, so the occurrence is recorded here rather than
        // remembered by the value reader that will call in. The shared-string side has no
        // counterpart because its occurrence is the *part*, which SharedStringReader records once.
        // Namespace-guarded like every other element match in this class: `is` is a short name a
        // foreign namespace can also use, and an occurrence recorded for one would be a count the
        // compat report publishes about markup Rendlio did not read as an inline string.
        if (IsSpreadsheetMl(reader)
            && string.Equals(reader.LocalName, InlineStringElement, StringComparison.Ordinal))
        {
            _report.Add(Features.F_PARSE_InlineStrings, FeatureStatus.Rendered, locate());
        }

        if (reader.IsEmptyElement)
        {
            return RichText.Empty;
        }

        int depth = reader.Depth;
        List<RichRun>? runs = null;
        var cap = TextCap.Of(reader);
        long length = 0;

        // Whether a run of this string has stated properties of its own so far.
        bool properties = false;
        bool legacy = false;
        bool textTaken = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsSpreadsheetMl(reader) || reader.Depth != depth + 1)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case TextElement when !textTaken:
                    textTaken = true;
                    Append(new RichRun(ReadText(reader), null));
                    break;

                case RunElement:
                    (RichRun run, bool runLegacy) = ReadRun(reader, locate, use);
                    legacy |= runLegacy;

                    // §5: a run that states nothing is written in the cell's font only until the
                    // first one that does, and in the workbook's first font from there on.
                    if (run.Props is not null)
                    {
                        properties = true;
                    }
                    else if (properties)
                    {
                        run = run with { Props = _firstFont };
                    }

                    Append(run);
                    break;

                // §5: how the text is read aloud, which no page shows unless the sheet asks for it.
                case "rPh":
                    HasPhoneticGuides = true;
                    break;

                default:
                    break;
            }
        }

        if (runs is null)
        {
            return RichText.Empty;
        }

        // §5: the F-PARSE-rich-text occurrence is the string that carries run properties, and it is
        // `approximated` exactly when one of them is a legacy property Rendlio ignores. A string
        // whose runs override nothing is not a rich-text occurrence at all — it is plain text that
        // happened to be written as runs, and counting it would inflate a number the compat report
        // publishes.
        if (properties || legacy)
        {
            _report.Add(
                Features.F_PARSE_RichText,
                legacy ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                locate(),
                legacy ? LegacyRunPropertiesIgnored : null);
        }

        return new RichText(runs);

        // FS-12 §4 item 3 bounds the string and not its pieces: thirty-three runs of a thousand characters
        // are one string over the cap, and Excel refuses the file. A string has no more runs than it may
        // have characters either, or a million empty ones would be a way around it.
        void Append(RichRun run)
        {
            runs ??= [];
            length += run.Text.Length;
            cap.Check(Math.Max(length, runs.Count + 1L));
            runs.Add(run);
        }
    }

    /// <summary>
    /// Reads one <c>r</c> run, leaving the reader on its end tag.
    /// </summary>
    /// <returns>The run, and whether it carried a legacy property that is switched on.</returns>
    private (RichRun Run, bool Legacy) ReadRun(XmlReader reader, Func<ReportLocation> locate, Use use)
    {
        // <r/> declares a run with no text. Kept rather than dropped: the run count is what a
        // later formatting pass indexes, and an empty run is what the markup states.
        if (reader.IsEmptyElement)
        {
            return (new RichRun(string.Empty, null), false);
        }

        int depth = reader.Depth;
        string text = string.Empty;
        RunProperties? properties = null;
        bool legacy = false;
        bool textTaken = false;
        bool propertiesTaken = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsSpreadsheetMl(reader) || reader.Depth != depth + 1)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case RunPropertiesElement when !propertiesTaken && use != Use.PlainNote:
                    propertiesTaken = true;
                    (properties, legacy) = ReadProperties(reader, locate, use);
                    break;

                case TextElement when !textTaken:
                    textTaken = true;
                    text = ReadText(reader);
                    break;

                default:
                    break;
            }
        }

        return (new RichRun(text, properties), legacy);
    }

    /// <summary>
    /// Reads one <c>rPr</c>, leaving the reader on its end tag (§5, §6.4).
    /// </summary>
    /// <returns>
    /// The run's own properties, or <see langword="null"/> when the element said nothing; and
    /// whether a legacy property is switched on.
    /// </returns>
    /// <remarks>
    /// <para>§5: <b>a run that states one property has stated them all.</b> Nothing it leaves out
    /// comes from the cell's font: the toggles, the underline and the <c>vertAlign</c> are off, the
    /// colour is automatic, and the typeface and the size are those of the workbook's first font. So
    /// a run that only says <c>sz</c> is not bold in a bold cell. <see cref="StatesFont"/> says
    /// which children count.</para>
    /// <para>Each member takes its <b>first</b> stated value. The schema declares each of these
    /// children at most once, so a repeat is malformed markup and needs a rule rather than an
    /// accident; a member a malformed sibling could not set stays open to a later one, which reads
    /// more of the file rather than less.</para>
    /// </remarks>
    private (RunProperties? Properties, bool Legacy) ReadProperties(XmlReader reader, Func<ReportLocation> locate, Use use)
    {
        if (reader.IsEmptyElement)
        {
            return (null, false);
        }

        int depth = reader.Depth;
        string? fontName = null;
        double? sizePt = null;
        bool? bold = null;
        bool? italic = null;
        UnderlineKind? underline = null;
        bool? strike = null;
        VertAlignKind? vertAlign = null;
        Rgba? color = null;
        FontColorKind colorKind = FontColorKind.Automatic;
        FontScheme? scheme = null;
        bool stated = false;
        bool legacy = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsSpreadsheetMl(reader) || reader.Depth != depth + 1)
            {
                continue;
            }

            stated |= StatesFont(reader.LocalName);
            switch (reader.LocalName)
            {
                // A run's font name is `rFont`, not the font record's `name` (ECMA-376 Part 1
                // §18.4.7, CT_RPrElt) — and its value is `@val`, where the DrawingML face a theme
                // declares is `a:latin/@typeface`. `val=""` is how markup spells "no face here",
                // which is why the length test is here and not a null check.
                case FontNameElement:
                    fontName ??= reader.GetAttribute(ValueAttribute) is { Length: > 0 } face ? face : null;
                    break;

                case SizeElement:
                    sizePt ??= ReadSize(reader, locate);
                    break;

                case BoldElement:
                    bold ??= ReadToggle(reader, "rPr/b/@val", locate);
                    break;

                case ItalicElement:
                    italic ??= ReadToggle(reader, "rPr/i/@val", locate);
                    break;

                case UnderlineElement:
                    underline ??= ReadUnderline(reader, locate);
                    break;

                case StrikeElement:
                    strike ??= ReadToggle(reader, "rPr/strike/@val", locate);
                    break;

                case VertAlignElement:
                    vertAlign ??= ReadVertAlign(reader, locate);
                    break;

                // The runs of a note name the text colour of Windows' own yellow notes, which is black (measured).
                case ColorElement when use == Use.Note && ColorReader.Attributes(reader) is { Indexed: NoteTextIndex, Rgb: null, Theme: null }:
                    color ??= Rgba.Black;
                    break;

                // §5 sends a run's colour through §6.7's ladder like every other colour in the
                // format, so the resolution and its warnings are ColorReader's and not repeated
                // here. The location is needed eagerly because a themed or indexed colour is a
                // feature occurrence even when it resolves faithfully.
                case ColorElement when color is null:
                    ColorAttributes written = ColorReader.Attributes(reader);
                    colorKind = ColorReader.KindOf(written);
                    color = ColorReader.Read(
                        written,
                        ColorContext.TextOrBorder,
                        _theme,
                        _palette,
                        _report,
                        "rPr/color",
                        locate());
                    break;

                case SchemeElement:
                    scheme ??= ReadScheme(reader, locate);
                    break;

                // §5: parsed, ignored for rendering, reported once per workbook. A property the
                // file explicitly switches OFF is not one Rendlio is ignoring — there is nothing
                // to ignore — so it neither reports nor demotes the occurrence, the same reading
                // ColorReader applies to a malformed @auto that changed no colour (FS-01 OPEN-24).
                case OutlineElement:
                    legacy |= ReadToggle(reader, "rPr/outline/@val", locate);
                    break;

                case ShadowElement:
                    legacy |= ReadToggle(reader, "rPr/shadow/@val", locate);
                    break;

                case CondenseElement:
                    legacy |= ReadToggle(reader, "rPr/condense/@val", locate);
                    break;

                case ExtendElement:
                    legacy |= ReadToggle(reader, "rPr/extend/@val", locate);
                    break;

                default:
                    break;
            }
        }

        if (legacy)
        {
            ReportLegacyOnce();
        }

        if (!stated)
        {
            return (null, legacy);
        }

        // §6.4: "a `scheme` value replaces the typeface with the theme `fontScheme` major/minor
        // latin typeface at model build". When the theme names no face for the slot, there is
        // nothing to replace it with and the run's own rFont stands, as in Excel.
        if (scheme is FontScheme selected)
        {
            fontName = (selected == FontScheme.Major ? _theme?.MajorLatinTypeface : _theme?.MinorLatinTypeface)
                ?? fontName;
        }

        var properties = new RunProperties(
            fontName ?? _firstFont.FontName,
            sizePt ?? _firstFont.SizePt,
            bold ?? false,
            italic ?? false,
            underline ?? UnderlineKind.None,
            strike ?? false,
            vertAlign ?? VertAlignKind.Baseline,
            color ?? Rgba.Black,
            fontName is null ? scheme ?? _firstFont.Scheme : scheme)
        {
            ColorKind = colorKind,
        };

        return (properties, legacy);
    }

    /// <summary>
    /// Whether an <c>rPr</c> child gives the run a font of its own (§5). Its presence counts and not
    /// its value: <c>&lt;b val="0"/&gt;</c> does, and so does a <c>family</c> no member here holds.
    /// </summary>
    /// <remarks>
    /// <c>scheme</c> and <c>extend</c> are left out on purpose: a run that states nothing else is
    /// written in the cell's font.
    /// </remarks>
    private static bool StatesFont(string element) =>
        element is FontNameElement
            or SizeElement
            or BoldElement
            or ItalicElement
            or UnderlineElement
            or StrikeElement
            or VertAlignElement
            or ColorElement
            or FamilyElement
            or CharsetElement
            or OutlineElement
            or ShadowElement
            or CondenseElement;

    /// <summary>
    /// The text of a <c>t</c> element with §5's two rules applied: the blanks around it are kept only
    /// under <c>xml:space="preserve"</c>, and <c>_xHHHH_</c> escapes are decoded.
    /// </summary>
    /// <remarks>
    /// In this order, so a blank written as <c>_x0020_</c> stays.
    /// </remarks>
    private static string ReadText(XmlReader reader) => XmlText.ReadDecoded(reader);

    /// <summary>
    /// Reads a <c>CT_BooleanProperty</c> toggle — <c>b</c>, <c>i</c>, <c>strike</c> and the four
    /// legacy properties.
    /// </summary>
    /// <remarks>
    /// <c>@val</c> defaults to <see langword="true"/> (ECMA-376 Part 1, <c>CT_BooleanProperty</c>),
    /// which is why a bare <c>&lt;b/&gt;</c> is bold: the element's presence is the assertion and
    /// <c>@val</c> is how a file switches it off. A value outside <c>xsd:boolean</c>'s
    /// case-sensitive lexical space takes W2010 and that same default — FS-01 OPEN-19's reading,
    /// which is why this cannot delegate to <see cref="XmlAttributes.ReadBoolean"/>: that helper's
    /// fallback is <see langword="false"/>, correct for the attributes whose schema default is
    /// false and wrong for these.
    /// </remarks>
    private bool ReadToggle(XmlReader reader, string attribute, Func<ReportLocation> locate) =>
        reader.GetAttribute(ValueAttribute) switch
        {
            null or "1" or "true" => true,
            "0" or "false" => false,
            string value => UnknownEnumValue(value, attribute, locate, fallback: true),
        };

    /// <summary>Reads <c>u/@val</c> (§5, §6.4).</summary>
    private UnderlineKind ReadUnderline(XmlReader reader, Func<ReportLocation> locate) =>
        reader.GetAttribute(ValueAttribute) switch
        {
            // §5: "Absent u element vs present-empty: present without @val = single".
            null or "single" => UnderlineKind.Single,
            "none" => UnderlineKind.None,
            "double" => UnderlineKind.Double,
            "singleAccounting" => UnderlineKind.SingleAccounting,
            "doubleAccounting" => UnderlineKind.DoubleAccounting,

            // §5, verbatim: "Unknown u/@val → Single + W2010".
            string value => UnknownEnumValue(value, "rPr/u/@val", locate, UnderlineKind.Single),
        };

    /// <summary>Reads <c>vertAlign/@val</c> (§5, §6.4).</summary>
    private VertAlignKind? ReadVertAlign(XmlReader reader, Func<ReportLocation> locate) =>
        reader.GetAttribute(ValueAttribute) switch
        {
            "baseline" => VertAlignKind.Baseline,
            "superscript" => VertAlignKind.Superscript,
            "subscript" => VertAlignKind.Subscript,

            // The attribute is required by the schema and has no default, so an element carrying
            // none names no alignment. Nothing is approximated by that, so it is not reported
            // (FS-01 OPEN-24).
            null => null,

            // §6.8's rule for an unknown enum value — "attribute dropped + W2010" — applied to a
            // run's own enum. Dropped rather than set to baseline, so that a later element that
            // does name one still counts (FS-01 OPEN-24).
            string value => UnknownEnumValue<VertAlignKind?>(value, "rPr/vertAlign/@val", locate, null),
        };

    /// <summary>Reads <c>scheme/@val</c> (§6.4).</summary>
    private FontScheme? ReadScheme(XmlReader reader, Func<ReportLocation> locate) =>
        reader.GetAttribute(ValueAttribute) switch
        {
            "major" => FontScheme.Major,
            "minor" => FontScheme.Minor,

            // ST_FontScheme's third value, and an absent @val: the run selects no theme face,
            // which the model already spells as a null Scheme. Faithful, so silent.
            null or "none" => null,

            string value => UnknownEnumValue<FontScheme?>(value, "rPr/scheme/@val", locate, null),
        };

    /// <summary>Reads <c>sz/@val</c> in points (§5, §6.4).</summary>
    /// <remarks>
    /// <c>xsd:double</c>, read in the invariant culture (§7 forbids locale reads). A value that is
    /// not a positive finite number is not a font size: it is dropped with W2010 and the run has
    /// the size of one that states none, rather than one the file cannot have meant (FS-01 OPEN-24).
    /// A size no font of Excel's can have is drawn at the one Excel draws it at
    /// (<see cref="FontSize.TryReadRun"/>).
    /// </remarks>
    private double? ReadSize(XmlReader reader, Func<ReportLocation> locate)
    {
        if (reader.GetAttribute(ValueAttribute) is not string value)
        {
            return null;
        }

        return FontSize.TryReadRun(value, out double points)
            ? points
            : UnknownEnumValue<double?>(value, "rPr/sz/@val", locate, null);
    }

    /// <summary>
    /// W2009, once for the workbook (§5). Interlocked because §3 permits parallel sheet parsing and
    /// "once" is a fact about the run.
    /// </summary>
    private void ReportLegacyOnce()
    {
        if (Interlocked.Exchange(ref _legacyReported, 1) == 0)
        {
            _report.Warn(ParseWarnings.LegacyRunPropertiesIgnored, WarningSeverity.Info, [], location: null);
        }
    }

    /// <summary>
    /// W2010 and the fallback FS-01 assigns the attribute — the module's answer to "a value
    /// outside its declared set" (OPEN-19).
    /// </summary>
    private T UnknownEnumValue<T>(string value, string attribute, Func<ReportLocation> locate, T fallback)
    {
        _report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], locate());
        return fallback;
    }

    private static bool IsSpreadsheetMl(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
}
