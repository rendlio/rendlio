using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The FS-01 warning table: every code the module owns, with the wording FS-01 publishes for
/// it. FS-01 owns W1001–W1099 (parse/content), W2001–W2099 (styles) and the W41xx sub-range of
/// the shared drawings/images range (FS-00 §8).
/// </summary>
/// <remarks>
/// <para>Registered exactly once, and complete. <see cref="WarningMessageTable.Create"/> throws
/// on a duplicate code and <see cref="WarningMessageTable.Combine"/> throws rather than picking
/// a winner, so a second FS-01 table carrying any of these rows would be a hard failure at
/// composition. Later parsers therefore <em>emit</em> these codes; they do not re-register
/// them.</para>
/// <para>Templates are the FS text verbatim. The only mechanical change is the placeholder
/// spelling: FS-01 writes named holes (<c>{part}</c>, <c>{detail}</c>) and
/// <see cref="WarningMessageTable.Format"/> is <see cref="string.Format(IFormatProvider, string, object?[])"/>,
/// so they become positional in FS order.</para>
/// <para><b>No template here takes the text of a cell's <c>v</c> or <c>is</c> element</b> (FS-01
/// §Warning codes). FS-09 §5 forbids a diagnose report from carrying cell contents, and one code
/// path builds the report in both modes, so <see cref="SharedStringIndexOutOfRange"/>,
/// <see cref="UnknownErrorLiteral"/>, <see cref="UnparseableNumericValue"/> and
/// <see cref="IsoDateOutOfRange"/> are written with no value hole at all — the loss is the
/// sentence and FS-09 §6's location is the cell. Attribute values are a producer's tokens rather
/// than a user's data and stay quotable, which is why <see cref="UnknownEnumValue"/> keeps its
/// hole; the one call site that would put cell text in it passes
/// <see cref="WithheldValue"/> instead.</para>
/// </remarks>
public static class ParseWarnings
{
    /// <summary>Input carries no PK signature, so it is not a ZIP/OPC container (FS-01 §1.1 rule 3).</summary>
    public const string NotAZipArchive = "W1001";

    /// <summary>Input is an OLE compound file: encrypted OOXML, legacy <c>.xls</c>, or neither (FS-01 §1.1 rule 2).</summary>
    public const string OleCompoundFile = "W1002";

    /// <summary>A required part is absent or cannot be read (FS-01 §1.1, §2.1).</summary>
    public const string RequiredPartMissing = "W1003";

    /// <summary>A required part is not well-formed XML, or declares an encoding FS-01 §1.4 does not honour.</summary>
    public const string MalformedRequiredPart = "W1004";

    /// <summary>An optional part is not well-formed XML; it is skipped and the conversion continues (§1.4).</summary>
    public const string MalformedOptionalPart = "W1005";

    /// <summary>
    /// The main part declares the <c>.xlsb</c> binary content type (FS-01 §1.1). Its own code
    /// rather than a <see cref="RequiredPartMissing"/> variant: that template reads "required part
    /// missing or unreadable" and this part is neither — it is present, identified, and declined.
    /// </summary>
    public const string BinaryWorkbookRefused = "W1006";

    /// <summary>
    /// The workbook is in the strict ECMA-376 format. Not raised any more: since RE-1954 such a workbook
    /// is read like any other (§2.3). The code stays allocated.
    /// </summary>
    public const string StrictNamespace = "W1008";

    /// <summary>A relationship type FS-01 §2 does not recognise; its target is not read (§2.1).</summary>
    public const string UnknownPart = "W1009";

    /// <summary>A VBA project is present. Macros are never executed (§2.2).</summary>
    public const string VbaProjectPresent = "W1010";

    /// <summary>External links are present; they are not refreshed and cached values render (§2.2).</summary>
    public const string ExternalLinksPresent = "W1011";

    /// <summary>A connections, pivot-cache or customXml part is present and ignored (§2.2).</summary>
    public const string IgnoredPart = "W1012";

    /// <summary>Comment, threaded-comment or VML note parts are present and not printed (§2.2).</summary>
    public const string CommentsPresent = "W1013";

    /// <summary>Data-validation rules were skipped (§2.2).</summary>
    public const string DataValidationSkipped = "W1015";

    /// <summary>A cell reference lies outside the sheet's addressable range (§4.2).</summary>
    public const string CellOutsideSheetLimits = "W1016";

    /// <summary>A shared-string index does not address the string table (§4.3).</summary>
    public const string SharedStringIndexOutOfRange = "W1017";

    /// <summary>A cell carries an error literal outside the 14 known ones (§4.3).</summary>
    public const string UnknownErrorLiteral = "W1018";

    /// <summary>A numeric cell value does not parse as a number (§4.3).</summary>
    public const string UnparseableNumericValue = "W1019";

    /// <summary>A merged range overlaps one already accepted and was dropped (§4.7).</summary>
    public const string OverlappingMergedRange = "W1020";

    /// <summary>An embedded object, OLE object or ActiveX control is not rendered (§2.2).</summary>
    public const string EmbeddedObjectNotRendered = "W1021";

    /// <summary>An ISO 8601 cell date falls outside the workbook's date system (§4.4).</summary>
    public const string IsoDateOutOfRange = "W1022";

    /// <summary>A defined name is not a literal reference union, so print use ignores it (§4.6).</summary>
    public const string DefinedNameNotReferenceUnion = "W1023";

    /// <summary>A sheet is selected that this milestone does not render (§4.9).</summary>
    public const string SheetNotRendered = "W1024";

    /// <summary>Phonetic (furigana) guide text is present (§5).</summary>
    public const string PhoneticGuidePresent = "W1025";

    /// <summary>
    /// The cells of a table print without the look of its style, because the table cannot be read (§4.11).
    /// </summary>
    public const string TableFormattingNotApplied = "W1026";

    /// <summary>Workbook or sheet protection is present; it has no rendering effect (§2.2).</summary>
    public const string ProtectionPresent = "W1027";

    /// <summary>An <c>mc:AlternateContent</c> element had no understood Choice and no Fallback (§2.3).</summary>
    public const string AlternateContentSkipped = "W1029";

    /// <summary>
    /// Rows or cells arrived out of document order and were normalised (§3). Excel refuses such
    /// files outright, so this is recorded once per affected sheet and never for a merely omitted
    /// <c>@r</c>.
    /// </summary>
    public const string OutOfOrderRowsOrCells = "W1030";

    /// <summary>A cell references a <c>numFmtId</c> that resolves to nothing (§6.3).</summary>
    public const string UnknownNumberFormatId = "W2001";

    /// <summary>A colour element is malformed and the default was substituted (§6.7).</summary>
    public const string InvalidColour = "W2002";

    /// <summary>
    /// A pattern fill was drawn as one colour. Not raised any more: since RE-1952 it is drawn dot by dot
    /// (§6.5). The code stays allocated.
    /// </summary>
    public const string PatternFillApproximated = "W2003";

    /// <summary>
    /// A sheet's pages hold more cells with a gradient fill than can each have as many bands as an eye needs
    /// (§6.5).
    /// </summary>
    public const string GradientFillApproximated = "W2004";

    /// <summary>An indexed colour lies outside the legacy palette (§6.7.1).</summary>
    public const string IndexedColourOutOfPalette = "W2005";

    /// <summary>A <c>dxf</c> index does not address the differential-format table (§6.2).</summary>
    public const string DxfIndexOutOfRange = "W2006";

    /// <summary>
    /// An <c>xfId</c> does not address <c>cellStyleXfs</c> (§6.2). Reporting only: <c>@xfId</c> is
    /// a back-pointer to the named style, so an out-of-range value leaves the resolved format
    /// untouched.
    /// </summary>
    public const string XfIdOutOfRange = "W2007";

    /// <summary>Legacy run properties were ignored (§5).</summary>
    public const string LegacyRunPropertiesIgnored = "W2009";

    /// <summary>An enumeration attribute carries a value outside its declared set (§6).</summary>
    public const string UnknownEnumValue = "W2010";

    /// <summary>
    /// A cell format names a font, a fill or a border the style part does not hold (§6.2). The default is
    /// drawn in its place.
    /// </summary>
    public const string StyleRecordMissing = "W2011";

    /// <summary>
    /// A BMP, GIF or TIFF image was decoded and re-encoded as PNG for the IR (§2.1). Info: the
    /// picture is on the page. Raised by the images module (<c>Rendlio.Images.MediaNormalisation</c>)
    /// once per part it transcodes, since RE-1253.
    /// </summary>
    public const string ImageTranscoded = "W4101";

    /// <summary>An EMF/WMF vector metafile is not rendered (§2.1).</summary>
    public const string MetafileNotRendered = "W4102";

    /// <summary>
    /// An anchored picture's part was not normalised into a payload the IR admits, so it is not
    /// rendered (§2.1): a declared format §2.1 names no arm for (raised by
    /// <see cref="MediaParts.Report"/>), a JPEG, PNG or raster part whose header does not read, or a
    /// raster its decoder refused (both raised by the images module). W4101's sentence claims a
    /// transcode, so it cannot stand in for one that did not happen.
    /// </summary>
    public const string MediaNotRendered = "W4103";

    /// <summary>
    /// An SVG picture that nothing drew (§2.1.1): one whose SVG carries a construct the IR cannot
    /// express and which has no PNG fallback blip to put in its place, one whose anchor states no
    /// rectangle — and §2.1's detection arm, for an SVG part no anchored picture reaches.
    /// </summary>
    /// <remarks>
    /// <para>Distinct from <see cref="MediaNotRendered"/> rather than a case of it: W4103's
    /// sentence is about a <em>codec</em> the model does not normalise, and FS-01 §2.1.1 measured
    /// that SVG is not a codec question at all — Excel's own exporter keeps it as path
    /// operators.</para>
    /// <para><b>Raised by two stages since RE-1254, about two subjects.</b> Layer 7's picture arm
    /// raises it per <em>picture</em>, and its <c>{0}</c> is the picture's <c>xdr:cNvPr/@name</c>;
    /// the images module raises it per <em>part</em> for an SVG part that no picture embeds — a
    /// shape's picture fill — and its <c>{0}</c> is then the part name. A part a picture does embed is
    /// never named here, because the picture's own sentence already covers it.</para>
    /// </remarks>
    public const string SvgNotRendered = "W4104";

    /// <summary>
    /// An SVG picture was drawn, and one construct in it was not carried as written (§2.1.1).
    /// Info, like <c>W2003</c> and <c>W2004</c>: the picture is on the page and a documented
    /// deviation applies to part of it.
    /// </summary>
    /// <remarks>
    /// One entry per picture and <em>distinct construct</em> — never one per occurrence, which is
    /// why the template's holes are the construct and the rule rather than a path into the
    /// drawing. Raised by layer 7's picture arm since RE-1254; the whole-picture fallback raises
    /// exactly one, naming the construct that sent the picture to its PNG blip.
    /// </remarks>
    public const string SvgConstructNotCarried = "W4105";

    /// <summary>
    /// An anchored picture's <c>a:blip/@r:embed</c> addresses an image part the package does not
    /// hold (§2.1). Nothing can be drawn for it at any milestone, because there are no bytes.
    /// </summary>
    /// <remarks>
    /// <para>Distinct from <see cref="MediaNotRendered"/> and from
    /// <see cref="MetafileNotRendered"/>, which are both about a part the package <em>does</em>
    /// hold and whose codec this release does not draw: those are milestone gaps that a later
    /// release closes, and this one is a defect in the file that no release can. The subject is
    /// different too — W4102 and W4103 name a media part, and this names the <em>picture</em>,
    /// because a package with no such part has no part name to give.</para>
    /// <para><b>The template has no holes, and the location carries the identity</b> — the shape
    /// <see cref="DetectOnlyParts"/>' templates already have, reached here for a different reason.
    /// W4102 and W4103 name a media part because their subject is a part and one sentence per part
    /// is what makes them distinct; this code's subject is a <em>frame</em>, and FS-09 §2 can name
    /// a frame in full — sheet, the anchor's top-left cell in A1, and <c>xdr:cNvPr/@name</c> — so
    /// a hole would repeat one third of the location and be empty for a picture that states no
    /// name. Neither of the two things a hole might otherwise carry is available where the code is
    /// raised: the missing part has no name, and the <c>r:id</c> that failed to resolve is not on
    /// the model, which carries resolved part names and deliberately not relationship ids (see
    /// <c>Rendlio.Model.DrawingFrame.ChartPartName</c>). FS-01 <b>OPEN-43</b> records that, and
    /// what quoting the id would cost.</para>
    /// </remarks>
    public const string PictureBytesMissing = "W4106";

    /// <summary>FS-01 §1.1 detail for a container holding an <c>EncryptedPackage</c> stream.</summary>
    public const string EncryptedDetail =
        "password-protected workbook; Rendlio Sheets cannot open encrypted files — remove the password in Excel and retry";

    /// <summary>FS-01 §1.1 detail for a container holding a <c>Workbook</c> or <c>Book</c> stream.</summary>
    public const string LegacyWorkbookDetail = "legacy binary .xls workbook; save as .xlsx and retry";

    /// <summary>
    /// Detail used when neither stream name is found. FS-01 §1.1 names two refinements and
    /// requires W1002 for every CFB input, so an unrecognised CFB still reports W1002; this
    /// wording is the honest third branch of the same rule, not a third rule.
    /// </summary>
    public const string UnknownCompoundFileDetail =
        "not a recognised Excel compound file; Rendlio Sheets reads .xlsx and .xlsm only";

    /// <summary>
    /// <see cref="PhoneticGuidePresent"/> detail when the guide text is displayed in the
    /// workbook. FS-01 spells W1025's template with an optional clause,
    /// "Phonetic guide text present{, displayed but not rendered}.", and the "when" column
    /// splits it: info when the text is merely present, warn plus <c>unsupported</c> when it is
    /// displayed. One code carries one template, so the clause is the template's argument —
    /// this constant for the displayed branch and <see cref="string.Empty"/> for the other.
    /// </summary>
    public const string PhoneticDisplayedDetail = ", displayed but not rendered";

    /// <summary>
    /// What <see cref="UnknownEnumValue"/>'s value hole carries when the value outside its
    /// declared set is a <em>cell's</em> text rather than an attribute's (FS-01 OPEN-30 (a): a
    /// <c>t="b"</c> cell whose <c>v</c> is outside <c>{0,1}</c>).
    /// </summary>
    /// <remarks>
    /// The code still fires — a value outside the declared set is a deviation FS-00 §3 R2 wants
    /// recorded at the decision point — but its first hole would be the cell's own content, which
    /// FS-09 §5 forbids. The template is not changed to suit that one site: its other call sites
    /// quote style, colour and fill <em>attributes</em>, which are markup. So the marker goes in
    /// the hole and the <c>{attr}</c> hole plus FS-09 §6's location carry the diagnosis. Chosen to
    /// be unmistakable rather than plausible: no <c>ST_</c> enumeration spells a token in
    /// parentheses, so this can never be read back as a value the file carried.
    /// </remarks>
    public const string WithheldValue = "(withheld)";

    /// <summary>The FS-01 warning-code table, verbatim (FS-01 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(NotAZipArchive, "Input is not a ZIP archive (missing PK signature)."),
        new(OleCompoundFile, "Input is an OLE compound file: {0}."),
        new(RequiredPartMissing, "Required part missing or unreadable: {0}."),
        new(MalformedRequiredPart, "Malformed XML in required part {0}: {1}."),
        new(MalformedOptionalPart, "Optional part {0} cannot be read; part skipped."),
        new(BinaryWorkbookRefused, "Binary .xlsb workbook: {0}; not supported — save as .xlsx and retry."),
        new(StrictNamespace, "Strict Open XML workbook; not supported — save as Excel Workbook (.xlsx) and retry."),
        new(UnknownPart, "Unknown part ignored: {0}."),
        new(VbaProjectPresent, "VBA project present; macros are never executed."),
        new(ExternalLinksPresent, "External links present; not refreshed; cached values rendered."),
        new(IgnoredPart, "{0} present; ignored."),
        new(CommentsPresent, "Comments/notes present; not printed."),
        new(DataValidationSkipped, "{0} data-validation rules skipped."),
        new(CellOutsideSheetLimits, "Cell reference {0} outside sheet limits; cell skipped."),
        new(SharedStringIndexOutOfRange, "Shared-string index out of range; blank used."),
        new(UnknownErrorLiteral, "Unknown error literal rendered as text."),
        new(UnparseableNumericValue, "Unparseable numeric value rendered as text."),
        new(OverlappingMergedRange, "Overlapping merged range {0} dropped."),
        new(EmbeddedObjectNotRendered, "Embedded object '{0}' not rendered."),
        new(IsoDateOutOfRange, "ISO date outside date-system range; rendered as text."),
        new(
            DefinedNameNotReferenceUnion,
            "Defined name '{0}' is not a literal reference union; ignored for print."),
        new(SheetNotRendered, "Sheet '{0}' ({1}) not rendered."),
        new(PhoneticGuidePresent, "Phonetic guide text present{0}."),
        new(TableFormattingNotApplied, "Table formatting on '{0}' not applied."),
        new(ProtectionPresent, "Workbook/sheet protection present; no rendering effect."),
        new(AlternateContentSkipped, "AlternateContent element skipped (no understood Choice, no Fallback)."),
        new(OutOfOrderRowsOrCells, "Out-of-order rows/cells in sheet '{0}'; order normalised."),
        new(UnknownNumberFormatId, "Unknown numFmtId {0}; General used."),
        new(InvalidColour, "Invalid colour on {0}; default substituted."),
        new(PatternFillApproximated, "Pattern fill '{0}' approximated as coverage blend."),
        new(GradientFillApproximated, "Too many gradient fills on a page of sheet '{0}'; some are drawn in visible steps."),
        new(IndexedColourOutOfPalette, "Indexed colour {0} out of palette; default used."),
        new(DxfIndexOutOfRange, "dxf index {0} out of range; differential format ignored."),
        new(
            XfIdOutOfRange,
            "xfId {0} out of range; named-style membership unresolved (no effect on formatting)."),
        new(
            LegacyRunPropertiesIgnored,
            "Legacy run properties (outline/shadow/condense/extend) ignored."),
        new(UnknownEnumValue, "Unknown enum value '{0}' on {1}; default used."),
        new(StyleRecordMissing, "A cell format states {0} {1}, which names no record; the default was used."),
        new(ImageTranscoded, "Image '{0}' transcoded ({1} → png)."),
        new(MetafileNotRendered, "Vector metafile '{0}' ({1}) not rendered."),
        new(MediaNotRendered, "Image '{0}' ({1}) not rendered."),
        new(SvgNotRendered, "SVG picture '{0}' not rendered."),
        new(SvgConstructNotCarried, "SVG picture '{0}': construct '{1}' not carried as written; {2}."),
        new(
            PictureBytesMissing,
            "An anchored picture references an image part the package does not hold; not rendered."),
    ]);
}
