using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// FS-12 §14.2 seeds the corpora from <c>spec/fixtures/**</c>, and
/// <c>spec/fuzz-seeds/README.md</c> records where each seed came from so it can be re-derived.
/// These tests make those claims checkable rather than aspirational.
/// </summary>
/// <remarks>
/// <para>A seed that has silently drifted from the fixture it names is worse than an undocumented
/// one: the README's own reproduce-it command would then overwrite it, and whoever ran that
/// command has no way to tell whether the difference was deliberate. Byte-comparing every seed
/// against the part it claims to be turns "provenance" into something the build enforces.</para>
/// <para>It links the two trees the other way round as well. When a <c>spec/fixtures/**</c>
/// workbook is regenerated, the seed derived from it stops matching and this suite says so —
/// which is the moment someone decides whether the corpus should follow.</para>
/// </remarks>
public class FuzzSeedProvenanceTests
{
    /// <summary>README: "Every seed here is under 4 KB." AFL spends its mutation budget per byte.</summary>
    /// <remarks>
    /// 2 KB until RE-719 packed every generated fixture stored rather than deflated — a container
    /// seed is a whole OPC package, and storing put <c>traversal-part-names.xlsx</c> at 2,501
    /// bytes. The seeds README §"Choosing seeds" carries the reason; the two numbers are one
    /// claim and move together.
    /// </remarks>
    private const long SeedSizeCeilingBytes = 4096;

    /// <summary>The fixture area whose cases carry the format codes this corpus seeds from.</summary>
    private const string NumFixtureArea = "spec/fixtures/NUM";

    /// <summary>
    /// The one encoded image <c>spec/fixtures/**</c> holds, and it is not a file: FS-08's
    /// zorder-standard golden carries a 69-byte PNG base64-encoded in its image table.
    /// </summary>
    private const string ImageFixture = "spec/fixtures/IR/zorder-standard/expected.ir.json";

    /// <summary>
    /// The per-fixture expectation file every NUM fixture carries — <c>ExpectedStrings.FileName</c>
    /// in <c>tests/Rendlio.NumberFormats.Tests</c>, spelled again here because that is a different
    /// test assembly.
    /// </summary>
    private const string ExpectedStringsFile = "expected-strings.json";

    /// <summary>FS-02 §5's cache-determinism fixture, whose cases carry three literal-only codes.</summary>
    private const string CacheFixture = NumFixtureArea + "/cache-determinism/" + ExpectedStringsFile;

    /// <summary>FS-02 §4's invalid-format fixture, whose cases carry twelve rejected or degraded codes.</summary>
    private const string InvalidFixture = NumFixtureArea + "/invalid-formats/" + ExpectedStringsFile;

    /// <summary>
    /// FS-02 §11's General fixture — the mirror image of the two above, one code over seventeen values
    /// rather than one value over many codes, so it contributes exactly one code to this corpus.
    /// </summary>
    private const string GeneralFixture = NumFixtureArea + "/general-11char/" + ExpectedStringsFile;

    /// <summary>FS-02 §7 steps 2 and 7's fixture, whose cases carry five grouping and scaling codes.</summary>
    private const string GroupingFixture = NumFixtureArea + "/grouping-scaling/" + ExpectedStringsFile;

    /// <summary>FS-02 §7 step 3's fixture, whose cases carry five codes spelling the percent scale.</summary>
    private const string PercentFixture = NumFixtureArea + "/percent/" + ExpectedStringsFile;

    /// <summary>FS-02 §7 steps 5, 6, 8 and 9's fixture, whose cases carry eleven placeholder codes.</summary>
    private const string PlaceholdersFixture = NumFixtureArea + "/placeholders/" + ExpectedStringsFile;

    /// <summary>FS-02 §10.1–§10.4's fixture, whose cases carry twenty-one date and time codes.</summary>
    private const string DateFixture = NumFixtureArea + "/date-tokens/" + ExpectedStringsFile;

    /// <summary>FS-02 §6 step 2 and §3's fixture, whose cases carry nine implicit-mode codes.</summary>
    private const string SectionsFixture = NumFixtureArea + "/sections-basic/" + ExpectedStringsFile;

    /// <summary>FS-02 §6 steps 1 and 3's fixture, whose cases carry eleven conditional codes.</summary>
    private const string ConditionsFixture = NumFixtureArea + "/conditions/" + ExpectedStringsFile;

    /// <summary>FS-02 §14's fixture, whose cases carry six colour-modifier codes.</summary>
    private const string ColorsFixture = NumFixtureArea + "/colors/" + ExpectedStringsFile;

    /// <summary>FS-02 §12's fixture, whose cases carry nine codes built around the <c>@</c> token.</summary>
    private const string TextAtFixture = NumFixtureArea + "/text-at/" + ExpectedStringsFile;

    /// <summary>
    /// FS-02 §13's fixture. Its cases carry five codes, three of them coloured, and
    /// <c>General</c> — which <see cref="GeneralFixture"/> already seeds, so this fixture
    /// contributes four rows below rather than five.
    /// </summary>
    private const string BoolErrorFixture = NumFixtureArea + "/bool-error/" + ExpectedStringsFile;
    /// <summary>FS-02 §15's fixture, whose cases carry thirteen locale-modifier codes.</summary>
    private const string LocaleFixture = NumFixtureArea + "/locale-lcid/" + ExpectedStringsFile;

    /// <summary>FS-02 §10.5's fixture, whose cases carry seven elapsed codes and one date code.</summary>
    private const string ElapsedFixture = NumFixtureArea + "/elapsed/" + ExpectedStringsFile;

    /// <summary>FS-02 §10.6's fixture, whose cases carry four subsecond and rounding codes.</summary>
    private const string SubSecondFixture = NumFixtureArea + "/subseconds/" + ExpectedStringsFile;

    /// <summary>
    /// FS-02 §10.1's 1904 fixture. Every code it carries is already seeded from another fixture —
    /// the date system is a workbook property, not part of the code — so it contributes no row to
    /// the table below and is named here only so the discovery sweep can be checked against it.
    /// </summary>
    private const string Date1904Fixture = NumFixtureArea + "/date1904/" + ExpectedStringsFile;

    /// <summary>FS-02 §10.7's fixture: other calendars, eras and numerals, all of them printed.</summary>
    private const string CalendarsFixture = NumFixtureArea + "/calendars/" + ExpectedStringsFile;

    /// <summary>
    /// FS-02 §4's era/calendar fixture, whose cases carry twenty codes — sixteen of them new to
    /// this corpus, four already seeded from <see cref="InvalidFixture"/>.
    /// </summary>
    private const string EraFixture = NumFixtureArea + "/cjk-era-detect/" + ExpectedStringsFile;
    /// <summary>FS-02 §8's fixture, whose ten cases carry five scientific codes.</summary>
    private const string ScientificFixture = NumFixtureArea + "/scientific/" + ExpectedStringsFile;

    /// <summary>FS-02 §9's fixture, whose twelve cases carry seven fraction codes.</summary>
    private const string FractionsFixture = NumFixtureArea + "/fractions/" + ExpectedStringsFile;

    /// <summary>FS-02 §17's fill/skip fixture, whose cases carry four codes built around <c>*</c> and <c>_</c>.</summary>
    private const string FillSkipFixture = NumFixtureArea + "/fill-skip/" + ExpectedStringsFile;

    /// <summary>
    /// FS-02 §16's fixture, whose 61 cases carry 33 codes — the ones §16 pins, plus the two
    /// fallbacks — sixteen of them new to this corpus. It is the only NUM fixture whose codes are
    /// not chosen: they are whatever ECMA-376 §18.8.30 assigns the ids, which is why it brings in
    /// shapes no rendering fixture had a reason to write.
    /// </summary>
    private const string BuiltinsFixture = NumFixtureArea + "/builtins/" + ExpectedStringsFile;

    /// <summary>One row of the seeds README's provenance table.</summary>
    /// <param name="Seed">Path under <c>spec/fuzz-seeds/</c>.</param>
    /// <param name="Fixture">Repo-relative path of the fixture it came from.</param>
    /// <param name="PartName">The OPC part inside that fixture, or null for the whole container.</param>
    private sealed record SeedOrigin(string Seed, string Fixture, string? PartName);

    /// <summary>One <c>NumberFormatParser</c> seed and the format code it encodes.</summary>
    /// <param name="Seed">File name under <c>spec/fuzz-seeds/NumberFormatParser/</c>.</param>
    /// <param name="Fixture">
    /// The <c>expected-strings.json</c> whose cases quote this code, or null when the code is one of
    /// FS-02 §4's or §15's shapes with no fixture behind it.
    /// </param>
    /// <param name="Code">The format code, spelled here as FS-02 spells it.</param>
    private sealed record FormatCodeOrigin(string Seed, string? Fixture, string Code)
    {
        /// <summary>The seed's path relative to <c>spec/fuzz-seeds/</c>.</summary>
        internal string Path => "NumberFormatParser/" + Seed;
    }

    /// <summary>
    /// The derivable seeds, mirroring the README table. The two seeds that table calls
    /// hand-authored are not here — they have no fixture to be compared against, and are covered
    /// by the structural tests below instead.
    /// </summary>
    private static readonly SeedOrigin[] Derived =
    [
        new("OoxmlPackage/minimal-workbook.xlsx", "spec/fixtures/PARSE/report-locations-truncate/input.xlsx", null),
        new("OoxmlPackage/traversal-part-names.xlsx", "spec/fixtures/SEC/zip-slip/input.xlsx", null),
        new(
            "WorkbookXml/minimal-workbook.xml",
            "spec/fixtures/PARSE/report-locations-truncate/input.xlsx",
            "xl/workbook.xml"),
        new(
            "SheetXml/minimal-sheet1.xml",
            "spec/fixtures/PARSE/report-locations-truncate/input.xlsx",
            "xl/worksheets/sheet1.xml"),
        new("SheetXml/deep-nesting-sheet1.xml", "spec/fixtures/SEC/deep-xml/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("TableXml/tables-table2.xml", "spec/fixtures/PARSE/tables/input.xlsx", "xl/tables/table2.xml"),
        new("PivotTableXml/tables-pivotTable2.xml", "spec/fixtures/PARSE/tables/input.xlsx", "xl/pivotTables/pivotTable2.xml"),
        new("SheetXml/doctype-sheet1.xml", "spec/fixtures/SEC/xxe/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/detect-only-parts-sheet1.xml", "spec/fixtures/PARSE/detect-only-parts/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/print-settings-sheet1.xml", "spec/fixtures/PARSE/print-settings/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/cell-types-all-sheet1.xml", "spec/fixtures/PARSE/cell-types-all/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/priority-stop-sheet1.xml", "spec/fixtures/CF/priority-stop/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("SheetXml/x14-cfvo-twin-sheet2.xml", "spec/fixtures/CF/open-13-x14-cfvo-twin/input.xlsx", "xl/worksheets/sheet2.xml"),
        new("SheetXml/sparkline-winloss-sheet1.xml", "spec/fixtures/CF/sparkline-winloss/input.xlsx", "xl/worksheets/sheet1.xml"),
        new("StylesXml/dxf-records-styles.xml", "spec/fixtures/STY/dxf-records/input.xlsx", "xl/styles.xml"),
        new("StylesXml/gradient-m1-styles.xml", "spec/fixtures/STY/gradient-m1/input.xlsx", "xl/styles.xml"),
        new("StylesXml/fonts-theme-scheme-styles.xml", "spec/fixtures/STY/fonts-theme-scheme/input.xlsx", "xl/styles.xml"),
        new("StylesXml/colors-styles.xml", "spec/fixtures/NUM/colors/input.xlsx", "xl/styles.xml"),
        new("SharedStrings/rich-text-escapes-sharedStrings.xml", "spec/fixtures/PARSE/rich-text-escapes/input.xlsx", "xl/sharedStrings.xml"),
        new("WorkbookXml/technical-data-sheet-workbook.xml", "spec/fixtures/REAL/technical-data-sheet/input.xlsx", "xl/workbook.xml"),
        new("ThemeXml/cf-blocks-parse-theme1.xml", "spec/fixtures/PARSE/cf-blocks-parse/input.xlsx", "xl/theme/theme1.xml"),
        new(
            "ChartXml/minimal-chart2.xml",
            "spec/fixtures/CHT/detect-families/input.xlsx",
            "xl/charts/chart2.xml"),

        // The anchor shell of a drawing part, as a real producer writes it: all three anchor kinds,
        // two pictures carrying an r:embed, an xdr:sp with an empty txBody, and a hidden frame, in
        // 2 598 bytes. Derived rather than hand-authored because FS-12 §14.2 and the README's own
        // rule 1 both prefer an extracted part, and this one clears the 4 KB ceiling with room.
        new(
            "DrawingXml/extent-drawing1.xml",
            "spec/fixtures/LAY/drawing-extent/input.xlsx",
            "xl/drawings/drawing1.xml"),
        new(
            "LegacyDrawingXml/embedded-objects-vmlDrawing2.vml",
            "spec/fixtures/IMG/embedded-objects/input.xlsx",
            "xl/drawings/vmlDrawing2.vml"),

        // The three raster media parts of IMG/raster-transcode. Unlike the PNG the two older image
        // corpora share, these ARE parts of a committed package, so FS-12 §14.2's "extracted
        // parts" rule supplies them the same way it supplies an xl/workbook.xml — and the byte
        // comparison below links the two trees in both directions.
        new(
            "BmpDecode/raster-transcode-image1.bmp",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image1.bmp"),
        new(
            "GifDecode/raster-transcode-image2.gif",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image2.gif"),
        new(
            "TiffDecode/raster-transcode-image3.tif",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image3.tif"),

        // The same three parts again, for the header reader: since RE-1253 ImageHeader recognises a
        // BMP, a GIF and a TIFF for FS-12 §11.2's guard in front of FS-01 §2.1's transcode, and a
        // corpus of PNGs and JPEGs alone would leave AFL to discover three signatures and a TIFF
        // directory walk from nothing.
        new(
            "ImageHeader/raster-transcode-image1.bmp",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image1.bmp"),
        new(
            "ImageHeader/raster-transcode-image2.gif",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image2.gif"),
        new(
            "ImageHeader/raster-transcode-image3.tif",
            "spec/fixtures/IMG/raster-transcode/input.xlsx",
            "xl/media/image3.tif"),
    ];

    /// <summary>The part seeds the README declares hand-authored, and therefore un-derivable.</summary>
    private static readonly string[] HandAuthored =
    [
        "PackageParts/values-and-styles.parts",
        "PackageParts/drawing-and-chart.parts",
        "StylesXml/minimal-styles.xml",
        "SharedStrings/minimal-sharedStrings.xml",
        "CalcChainXml/minimal-calcChain.xml",
        "DrawingXml/shapes-drawing1.xml",
        "DrawingXml/textbox-drawing1.xml",
        "LegacyDrawingXml/box-picture-and-controls.vml",
        "SvgTranslate/icon-paths.svg",
        "SvgTranslate/shapes-transforms.svg",
        "SvgTranslate/use-symbol-clip.svg",
        "SvgTranslate/not-carried.svg",
    ];

    /// <summary>
    /// The image seeds lifted out of <see cref="ImageFixture"/>'s image table — the only encoded
    /// image <c>spec/fixtures/**</c> holds, and therefore the only one FS-12 §14.2's rule can
    /// supply. Both image targets carry it: it is the one seed in either corpus that a real
    /// encoder wrote, which is worth a slot in each.
    /// </summary>
    private static readonly string[] DerivedImages =
    [
        "PngDecode/zorder-1x1-truecolour.png",
        "ImageHeader/zorder-1x1-truecolour.png",
    ];

    /// <summary>
    /// The image seeds the README declares generated from the format specifications, because no
    /// fixture in the tree carries their shape.
    /// </summary>
    /// <remarks>
    /// The same debt as <see cref="HandAuthored"/>, one tree over: a workbook holding a 16-bit
    /// interlaced PNG, a 4-bit palette or a CMYK JPEG would replace one of these with an extracted
    /// file, and none exists — there is no <c>.png</c> and no <c>.jpg</c> anywhere under
    /// <c>spec/fixtures/</c>. Counted, so a tenth cannot arrive quietly. <c>idat-preset-dictionary.png</c>
    /// is no such debt: it is broken on purpose, and no workbook a person made will carry it.
    /// </remarks>
    private static readonly string[] GeneratedImages =
    [
        "PngDecode/indexed-4bit-trns.png",
        "PngDecode/interlaced-grey16-paeth.png",
        "PngDecode/rgba8-average.png",
        "PngDecode/grey1-colourkey.png",
        "PngDecode/idat-preset-dictionary.png",
        "ImageHeader/header-only-rgba16-interlaced.png",
        "ImageHeader/baseline-jfif-ycbcr.jpg",
        "ImageHeader/progressive-exif-orientation.jpg",
        "ImageHeader/cmyk-adobe-app14.jpg",
    ];

    /// <summary>
    /// Where RE-1249 committed the JPEG corpus <c>Rendlio.Ir.JpegDecoder</c> is measured on —
    /// outside <c>spec/fixtures/</c>, because that tree may hold no encoded image as a file.
    /// </summary>
    private const string JpegCases = "spec/jpeg-cases";

    /// <summary>
    /// The <c>JpegDecode</c> seeds, which are copies of <see cref="JpegCases"/> files rather than
    /// extracts from a fixture or shapes generated here.
    /// </summary>
    /// <remarks>
    /// A third provenance kind, and the reason it exists is the entropy decoder: the generated
    /// JPEG seeds beside them carry a frame header and stop at <c>SOS</c>, which is the whole of
    /// what <c>ImageHeader</c> reads and almost none of what a pixel decode does. These five were
    /// written by a real encoder (Pillow 12.2.0 over libjpeg 8.0, at the settings
    /// <c>spec/jpeg-cases/README.md</c> records), so AFL starts from Huffman tables and coded
    /// blocks that mean something. Held to their originals byte for byte below, exactly as the
    /// extracted part seeds are held to their fixtures.
    /// </remarks>
    private static readonly string[] DerivedJpegCases =
    [
        "JpegDecode/baseline-420-colour.jpg",
        "JpegDecode/progressive-420-colour.jpg",
        "JpegDecode/restart-420-colour.jpg",
        "JpegDecode/adobe-cmyk.jpg",
        "JpegDecode/ycck-adobe.jpg",
    ];

    /// <summary>
    /// The raster seeds the README declares generated from the format specifications, because
    /// <c>IMG/raster-transcode</c>'s three parts are the only rasters the fixture tree holds and
    /// they carry one shape each.
    /// </summary>
    /// <remarks>
    /// The same countable debt <see cref="GeneratedImages"/> carries, one set of corpora over: a
    /// fixture workbook holding a run-length BMP, an interlaced GIF or an LZW TIFF would replace
    /// one of these with an extracted part, and none exists. The last two are broken on purpose and
    /// are no such debt.
    /// </remarks>
    private static readonly string[] GeneratedRasters =
    [
        "BmpDecode/palette8-rle8.bmp",
        "BmpDecode/bitfields32-v4-alpha.bmp",
        "GifDecode/interlaced-transparent.gif",
        "GifDecode/two-frames-offset.gif",
        "TiffDecode/lzw-predictor-rgb.tif",
        "TiffDecode/packbits-palette-mm.tif",
        "TiffDecode/next-directory-at-4gib.tif",
        "TiffDecode/deflate-preset-dictionary.tif",
    ];

    /// <summary>
    /// The <c>NumberFormatParser</c> corpus, which is provenanced differently from every other seed
    /// here: its inputs are FS-02 format codes rather than parts, so a seed is derivable when the
    /// code it decodes to is quoted from a <c>spec/fixtures/NUM/**/expected-strings.json</c> case
    /// and hand-authored when it is one of FS-02 §4's or §15's shapes the NUM fixtures do not carry.
    /// </summary>
    /// <remarks>
    /// The provenance that matters for these is the <em>code</em>, not the bytes: the seed is a
    /// UTF-16LE encoding of it, so a byte comparison against the fixture — the check the part seeds
    /// get — would compare an encoding against a JSON string literal. Decoding through
    /// <c>NumberFormatParse.Decode</c> and comparing the code is the same guarantee stated at the
    /// level the two trees actually share, and it exercises the target's own decoder besides.
    /// </remarks>
    private static readonly FormatCodeOrigin[] FormatCodes =
    [
        new("literal-c0.fmt", CacheFixture, "\"c0\""),
        new("literal-c5000.fmt", CacheFixture, "\"c5000\""),
        new("literal-c10000.fmt", CacheFixture, "\"c10000\""),
        new("five-sections.fmt", InvalidFixture, "0;0;0;0;0"),
        new("unterminated-quote.fmt", InvalidFixture, "0\"abc"),
        new("over-255-units.fmt", InvalidFixture, new string('0', 300)),
        new("condition-on-section-3.fmt", InvalidFixture, "[>1]0;0;[<0]0"),
        new("text-at-after-digit.fmt", InvalidFixture, "0@"),
        new("subsecond-overlong.fmt", InvalidFixture, "s.0000"),
        new("two-fill-tokens.fmt", InvalidFixture, "*x0*y"),
        new("cjk-era.fmt", InvalidFixture, "ggge\"年\""),
        new("thai-calendar-date.fmt", InvalidFixture, "B2mm/dd/yyyy"),
        new("lang-modifier.fmt", InvalidFixture, "[ENG]0"),
        new("bracket-not-letters.fmt", InvalidFixture, "[123]0"),
        new("color-out-of-range.fmt", InvalidFixture, "[Color99]0"),
        new("general.fmt", GeneralFixture, "General"),

        // FS-02 §7's rendering fixtures, in each one's own case order. They are the first NUM
        // fixtures whose codes are clean Number sections rather than literal-only or rejected ones,
        // so they are also the first to reach §4's numeric tokens from a fixture rather than from a
        // hand-authored code: the scale comma, the percent scale and the `0`/`#`/`?` pads, which the
        // two multi-section codes below were carrying alone.
        new("scale-thousands.fmt", GroupingFixture, "#,##0,"),
        new("scale-millions-after-fraction.fmt", GroupingFixture, "0.0,,"),
        new("grouping-and-scale-millions.fmt", GroupingFixture, "#,##0,,"),
        new("grouping-only.fmt", GroupingFixture, "#,##0"),
        new("grouping-with-forced-pad.fmt", GroupingFixture, "0,000"),

        new("percent-trailing.fmt", PercentFixture, "0%"),
        new("percent-after-fraction.fmt", PercentFixture, "0.0%"),
        new("percent-twice.fmt", PercentFixture, "0%%"),
        new("percent-quoted.fmt", PercentFixture, "0.0\"%\""),
        new("percent-leading.fmt", PercentFixture, "%0.0"),

        new("one-forced-digit.fmt", PlaceholdersFixture, "0"),
        new("grouping-two-fraction-digits.fmt", PlaceholdersFixture, "#,##0.00"),
        new("eight-forced-digits.fmt", PlaceholdersFixture, "00000000"),
        new("literal-before-digits.fmt", PlaceholdersFixture, "\"x\"0.0"),
        new("optional-digits-only.fmt", PlaceholdersFixture, "#.##"),
        new("forced-digit-and-fraction.fmt", PlaceholdersFixture, "0.0"),
        new("space-pads-both-sides.fmt", PlaceholdersFixture, "??.??"),
        new("literal-between-digits.fmt", PlaceholdersFixture, "0\"|\"0"),
        new("forced-pads-both-sides.fmt", PlaceholdersFixture, "000.00"),
        new("space-pads-left-of-digit.fmt", PlaceholdersFixture, "??0.0"),
        new("no-integer-placeholder.fmt", PlaceholdersFixture, ".00"),

        // FS-02 §10.1–§10.4's fixture, in its case order. The first date codes in this corpus a
        // fixture stands behind — `date-elapsed-fraction.fmt` below carries the only other one, and it
        // is hand-authored. §4's date characters are the ones whose meaning depends on their
        // neighbours: `mm` is a month in `yyyy-mm-dd` and a minute in `h:mm`, and a `/` or a `.` is a
        // literal here where it is an operator in the numeric seeds above — so a byte flip inside one
        // of these is a mutation none of those can make.
        new("date-iso.fmt", DateFixture, "yyyy-mm-dd"),
        new("date-time-12-hour.fmt", DateFixture, "m/d/yy h:mm AM/PM"),
        new("month-initial.fmt", DateFixture, "mmmmm"),
        new("date-us.fmt", DateFixture, "m/d/yyyy"),
        new("time-seconds.fmt", DateFixture, "hh:mm:ss"),
        new("time-hour-minute.fmt", DateFixture, "h:mm"),
        new("minute-second.fmt", DateFixture, "mm:ss"),
        new("date-time-24-hour.fmt", DateFixture, "m/d/yyyy h:mm"),
        new("hour-only.fmt", DateFixture, "h"),
        new("overlong-runs.fmt", DateFixture, "hhh:sss"),
        new("overlong-name-runs.fmt", DateFixture, "ddddd mmmmmm"),
        new("weekday-abbr.fmt", DateFixture, "ddd"),
        new("weekday-full.fmt", DateFixture, "dddd"),
        new("weekday-and-date-abbr.fmt", DateFixture, "ddd d mmm yyyy"),
        new("weekday-and-date-full.fmt", DateFixture, "dddd d mmmm yyyy"),
        new("long-date-us.fmt", DateFixture, "dddd, mmmm d, yyyy"),
        new("time-hour-minute-padded.fmt", DateFixture, "hh:mm"),
        new("time-12-hour.fmt", DateFixture, "h:mm AM/PM"),
        new("designator-upper-short.fmt", DateFixture, "hh:mm A/P"),
        new("designator-lower-short.fmt", DateFixture, "hh:mm a/p"),
        new("designator-lower-long.fmt", DateFixture, "h:mm am/pm"),

        // FS-02 §6 and §14's fixtures, in each one's own case order. These are the first NUM
        // fixtures whose codes are multi-section by design, and two token classes reach a compiled
        // shape here for the first time: every earlier seed carrying a condition was
        // `condition-on-section-3.fmt`, which §4 rejects, and every earlier seed carrying a
        // `[ColorN]` was `color-out-of-range.fmt`, whose operand §14 rejects — so the branch behind
        // a condition and the palette lookup behind an index were reachable from no seed at all.
        new("negative-parens-red.fmt", SectionsFixture, "#,##0.0;[Red](#,##0.0)"),
        new("grouping-one-fraction-digit.fmt", SectionsFixture, "#,##0.0"),
        new("three-sections-zero-literal.fmt", SectionsFixture, "0.0;-0.0;\"zero\""),
        new("empty-sections-hide-value.fmt", SectionsFixture, "0;;"),
        new("negative-section-no-minus.fmt", SectionsFixture, "0.0;0.0"),
        new("negative-section-literal-minus.fmt", SectionsFixture, "0.0;-0.0"),
        new("three-literal-sections.fmt", SectionsFixture, "\"pos\";\"neg\";\"zero\""),
        new("red-number-and-text-section.fmt", SectionsFixture, "[Red]0.0;@"),
        new("text-section-after-zero-section.fmt", SectionsFixture, "0.0;-0.0;\"zero\";@"),

        new("unconditional-second-section.fmt", ConditionsFixture, "[>=100]\"big\";0"),
        new("two-conditions-literal-sections.fmt", ConditionsFixture, "[<5]\"low\";[<10]\"mid\""),
        new("condition-on-first-section-only.fmt", ConditionsFixture, "[<0]0.0;0.0"),
        new("conditions-on-both-sections.fmt", ConditionsFixture, "[>100]\"big\";[<0]0.0"),
        new("unconditional-third-section.fmt", ConditionsFixture, "[>=100]\"big\";[<0]\"neg\";\"other\""),
        new("coloured-conditions-no-match.fmt", ConditionsFixture, "[Red][<5]0;[Blue][<10]0"),
        new("condition-equals-zero.fmt", ConditionsFixture, "[=0]\"zero\";0.0"),
        new("condition-not-equal-zero.fmt", ConditionsFixture, "[<>0]0.0;\"zero\""),
        new("condition-with-scale-comma.fmt", ConditionsFixture, "[>=1000]0.0,;\"small\""),
        new("condition-with-percent-scale.fmt", ConditionsFixture, "[<1]0%;\"big\""),
        new("condition-on-second-section-only.fmt", ConditionsFixture, "0.0;[>100]\"big\""),

        new("blue-with-trailing-literal.fmt", ColorsFixture, "[Blue]0\" units\""),
        new("colorn-off-by-one.fmt", ColorsFixture, "[Color3]0"),
        new("colorn-lowercase.fmt", ColorsFixture, "[color3]0"),
        new("named-colour-mixed-case.fmt", ColorsFixture, "[rED]0"),
        new("colorn-lower-bound.fmt", ColorsFixture, "[Color1]0"),
        new("colorn-upper-bound.fmt", ColorsFixture, "[Color56]0"),

        // FS-02 §12's fixture, in its case order. These are the first codes here whose section is
        // a Text one — `@` had reached this corpus only as the fourth section of
        // `four-section-numeric.fmt`, where nothing selects it — so they are also the first to put
        // §4's `@` token, and §3's rule that a section carrying one is a text section however else
        // it is spelled, in front of AFL as something to mutate.
        new("text-at-in-fourth-section.fmt", TextAtFixture, "0.00;;;\"--\"@\"--\""),
        new("text-at-after-literal.fmt", TextAtFixture, "\"Qty: \"@"),
        new("text-at-twice.fmt", TextAtFixture, "@\"-\"@"),
        new("fourth-section-literal-only.fmt", TextAtFixture, ";;;\"hidden\""),
        new("text-at-inside-colored-literals.fmt", TextAtFixture, "[Red]\"(\"@\")\""),
        new("text-at-then-fill.fmt", TextAtFixture, "@*-"),
        new("skip-width-then-text-at.fmt", TextAtFixture, "_(@"),
        new("text-at-alone.fmt", TextAtFixture, "@"),

        // FS-02 §13's fixture, in its case order, minus the `General` its cases share with
        // `general.fmt` above. `0.00` is quoted from here rather than from §12's fixture, which
        // also carries it: eighteen of this fixture's twenty-two cells are that code, because §13
        // ignores the format code entirely and needs one ordinary numeric code to ignore.
        new("two-fraction-digits.fmt", BoolErrorFixture, "0.00"),
        new("text-at-after-colored-literal.fmt", BoolErrorFixture, "[Red]\"x\"@"),
        new("text-at-with-color.fmt", BoolErrorFixture, "[Blue]@"),
        new("colored-literal-only.fmt", BoolErrorFixture, "[Red]\"n/a\""),
        // FS-02 §15's fixture, in its case order. `currency-locale.fmt` is in this group and not in
        // the hand-authored one below: it predates the fixture, and the fixture's row-43 case now
        // quotes exactly the code it carries, so the seed has a source to be re-derived from.
        new("locale-long-date-de.fmt", LocaleFixture, "[$-407]dddd, d. mmmm yyyy"),
        new("currency-locale.fmt", LocaleFixture, "[$€-407]#,##0.00"),
        new("locale-engine-default.fmt", LocaleFixture, "[$-409]#,##0.00"),
        new("currency-literal-multichar.fmt", LocaleFixture, "[$USD -409]#,##0.00"),
        new("dollar-sign-literal.fmt", LocaleFixture, "$#,##0.00"),
        new("locale-last-snapshot-row.fmt", LocaleFixture, "[$-41F]#,##0.00"),
        new("locale-outside-snapshot.fmt", LocaleFixture, "[$-0463]#,##0.00"),
        new("locale-high-bits.fmt", LocaleFixture, "[$-04010409]#,##0.00"),
        new("locale-high-bits-unknown.fmt", LocaleFixture, "[$-04010463]#,##0.00"),
        new("system-long-date.fmt", LocaleFixture, "[$-F800]"),
        new("system-time.fmt", LocaleFixture, "[$-F400]"),
        new("system-long-date-high-bits.fmt", LocaleFixture, "[$-1F800]"),
        new("system-long-date-with-pattern.fmt", LocaleFixture, "[$-F800]dddd, mmmm dd, yyyy"),
        new("locale-calendar.fmt", LocaleFixture, "[$-1080000]d/m/yyyy"),
        new("locale-unknown-id.fmt", LocaleFixture, "[$-FFFF]#,##0.00"),

        // FS-02 §10.5's fixture, in its case order. `date-elapsed-fraction.fmt` below has carried
        // the corpus's only elapsed section since the start, and it is hand-authored and buried in a
        // three-section code: these are the first bracketed tokens a fixture stands behind, and the
        // first at all in a section of their own. §4's `[…]` bracket is the character whose meaning
        // depends most on its content — a colour, a condition, a locale, an elapsed unit or a
        // dropped modifier — so a byte flip inside one of these walks between five branches of
        // ScanBracket that no other seed reaches from an elapsed starting point.
        new("elapsed-hour-minute.fmt", ElapsedFixture, "[h]:mm"),
        new("elapsed-minute-second.fmt", ElapsedFixture, "[mm]:ss"),
        new("elapsed-hour-minute-second.fmt", ElapsedFixture, "[h]:mm:ss"),
        new("elapsed-hour-literals.fmt", ElapsedFixture, "[h]\"h \"mm\"m\""),
        new("elapsed-hour-padded.fmt", ElapsedFixture, "[hh]:mm"),
        new("elapsed-minute-only.fmt", ElapsedFixture, "[m]"),
        new("elapsed-second-only.fmt", ElapsedFixture, "[s]"),

        // FS-02 §10.6's fixture, the same way. `subsecond-overlong.fmt` above is the corpus's only
        // other subsecond code and it is the clamped one, so these three are what make a *legal*
        // `.0`–`.000` run reachable — including the one spelling where the run follows a bracket
        // rather than an `ss`, which is a different branch of the tokenizer.
        new("subsecond-two-digits.fmt", SubSecondFixture, "hh:mm:ss.00"),
        new("subsecond-one-digit.fmt", SubSecondFixture, "hh:mm:ss.0"),
        new("elapsed-subsecond.fmt", SubSecondFixture, "[ss].00"),
        new("date-time-padded.fmt", SubSecondFixture, "yyyy-mm-dd hh:mm"),

        // FS-02 §4's era/calendar fixture, in its case order. Its four §4-boundary codes are
        // already above, quoted from the grammar fixture that carries them too; these sixteen are
        // the ones only this fixture had at first. What they add is an era, a calendar or a numeral
        // modifier beside a date field or a grouping comma: `cjk-era.fmt` and `thai-calendar-bare.fmt`
        // leave a LiteralOnly section behind and `lang-modifier.fmt` a bare `0`.
        new("era-ggg-e-date.fmt", EraFixture, "ggge\"年\"m\"月\"d\"日\""),
        new("era-gg-e-date.fmt", EraFixture, "gge\"年\"m\"月\"d\"日\""),
        new("era-g-e-date.fmt", EraFixture, "ge\"年\"m\"月\"d\"日\""),
        new("era-ggg-ee-date.fmt", EraFixture, "gggee\"年\"m\"月\"d\"日\""),
        new("era-ee-literal.fmt", EraFixture, "ee\"年\""),
        new("era-overlong-run.fmt", EraFixture, "gggg\"年\""),
        new("era-bare.fmt", EraFixture, "ggg"),
        new("dbnum1-number.fmt", EraFixture, "[DBNum1]0"),
        new("dbnum2-grouping.fmt", EraFixture, "[DBNum2]#,##0.0"),
        new("dbnum3-forced-fraction.fmt", EraFixture, "[DBNum3]0.00"),
        new("dbnum4-date.fmt", EraFixture, "[DBNum4]m/d/yyyy"),
        new("thai-calendar-b1-iso.fmt", EraFixture, "B1yyyy-mm-dd"),
        new("era-and-thai-calendar.fmt", EraFixture, "ggge\"年\"B2m\"月\"d\"日\""),
        new("dbnum-repeated-with-thai.fmt", EraFixture, "[DBNum1]B1[DBNum2]0"),
        new("era-with-colour.fmt", EraFixture, "[Red]ggge\"年\"m\"月\"d\"日\""),
        new("bracket-typo-letters.fmt", EraFixture, "[XYZ]0"),
        new("era-japan-date.fmt", EraFixture, "[$-411]ggge\"年\"m\"月\"d\"日\""),
        new("era-japan-ee.fmt", EraFixture, "[$-411]gee\"年\""),
        new("era-japan-colour.fmt", EraFixture, "[$-411][Red]gg"),
        new("buddhist-year.fmt", EraFixture, "d/m/bbbb"),
        new("cjk-numerals-chinese.fmt", EraFixture, "[DBNum1][$-804]0"),

        // FS-02 §10.7's fixture, in its case order: the calendars, the eras and the numerals that write a
        // number out. Two of its codes are above.
        new("era-first-year-sign.fmt", CalendarsFixture, "[$-ja-JP-x-gannen]ggge\"年\"m\"月\"d\"日\""),
        new("era-letter.fmt", CalendarsFixture, "[$-411]ge.m.d"),
        new("era-first-sign.fmt", CalendarsFixture, "[$-411]gge.mm.dd aaa"),
        new("calendar-japanese.fmt", CalendarsFixture, "[$-30411]yy/mm/dd"),
        new("calendar-b2-month-name.fmt", CalendarsFixture, "B2d mmmm yyyy"),
        new("calendar-muslim.fmt", CalendarsFixture, "[$-60409]d mmmm yyyy"),
        new("calendar-saudi.fmt", CalendarsFixture, "[$-1170401]B2d mmmm yyyy;@"),
        new("buddhist-year-thai-locale.fmt", CalendarsFixture, "[$-41E]d mmmm bbbb"),
        new("calendar-thai-digits.fmt", CalendarsFixture, "[$-D07041E]d mmmm yyyy;@"),
        new("cjk-numerals-date.fmt", CalendarsFixture, "[DBNum1][$-804]yyyy\"年\"m\"月\"d\"日\""),
        new("cjk-numerals-general.fmt", CalendarsFixture, "[DBNum1][$-804]General"),
        new("cjk-numerals-contract.fmt", CalendarsFixture, "[DBNum2]\"In words: \"[$-804]General\"元整\""),
        new("cjk-numerals-fullwidth.fmt", CalendarsFixture, "[DBNum3][$-804]General"),
        new("cjk-numerals-decimals.fmt", CalendarsFixture, "[DBNum2][$-804]0.00"),
        new("cjk-numerals-taiwan.fmt", CalendarsFixture, "[DBNum1][$-404]General"),
        new("cjk-numerals-japan.fmt", CalendarsFixture, "[DBNum1][$-411]General"),
        new("cjk-numerals-japan-formal.fmt", CalendarsFixture, "[DBNum2][$-411]General"),
        new("cjk-numerals-time.fmt", CalendarsFixture, "[DBNum1][$-411]h\"時\"mm\"分\""),
        new("cjk-numerals-korea.fmt", CalendarsFixture, "[DBNum1][$-412]General"),
        new("dbnum4-general-locale.fmt", CalendarsFixture, "[DBNum4][$-804]General"),
        new("numeral-shape-counts.fmt", CalendarsFixture, "[$-1E000804]General"),
        new("locale-first-section.fmt", CalendarsFixture, "[>44000][$-407]d mmmm;d mmmm"),
        new("locale-later-section.fmt", CalendarsFixture, "[>44000]0;[$-411]ggge"),
        new("locale-later-section-calendar.fmt", CalendarsFixture, "[>44000][$-7041E]0;[$-409]d mmm yyyy"),
        // FS-02 §8's and §9's fixtures, in each one's own case order. These are the first NUM
        // fixtures to reach §4's exponent marker and fraction slash from a fixture at all: until
        // they landed, `0.00E+00` and `# ?/16` existed here only inside `date-elapsed-fraction.fmt`,
        // where each shares one code with an Elapsed section, so no seed carried either token alone
        // and a mutation had three sections to spend itself on.
        new("scientific-normalised.fmt", ScientificFixture, "0.00E+00"),
        new("scientific-engineering-snap.fmt", ScientificFixture, "##0.0E+0"),
        new("scientific-single-exponent-digit.fmt", ScientificFixture, "0.0E+0"),
        new("scientific-minus-marker.fmt", ScientificFixture, "0.00E-00"),
        new("scientific-three-exponent-digits.fmt", ScientificFixture, "0.0E+000"),

        new("fraction-one-digit.fmt", FractionsFixture, "# ?/?"),
        new("fraction-two-digits.fmt", FractionsFixture, "# ??/??"),
        new("fraction-fixed-sixteenths.fmt", FractionsFixture, "# ?/16"),
        new("fraction-forced-placeholders.fmt", FractionsFixture, "# 0/0"),
        new("fraction-improper.fmt", FractionsFixture, "?/?"),
        new("fraction-fixed-halves-forced.fmt", FractionsFixture, "# 0/2"),
        new("fraction-fixed-halves.fmt", FractionsFixture, "# ?/2"),

        // FS-02 §17's fill/skip fixture, in its case order. `*` and `_` had both reached this corpus
        // already — as `*x0*y`, which §4 degrades, and inside a text section (`@*-`, `_(@`) — but
        // never in a *numeric* section that renders, which is where §17's arithmetic actually runs.
        // These four put that in front of AFL: the accounting `_(`…`_)` pair either side of a
        // grouped numeric body, a fill between a currency literal and the digits, a second `*` in a
        // section that also carries skips (a different W2108 shape from `two-fill-tokens.fmt`'s bare
        // one), and the only seed here carrying a fill or a skip in a DATE section, whose token walk
        // is a separate code path from §7's.
        new("skip-then-paren-negative.fmt", FillSkipFixture, "0.00_);(0.00)"),
        new("accounting-currency-fill.fmt", FillSkipFixture, "_($* #,##0.00_)"),
        new("two-fills-with-skips.fmt", FillSkipFixture, "_(* #,##0.00*-_)"),
        new("date-with-fill-and-skips.fmt", FillSkipFixture, "_(m/d/yyyy*-_)"),

        // NUM/hash-fill adds no row: §17 rule 1 is a rule about the value KIND, so that fixture
        // varies the value and reuses codes this table already carries (`0.00`, `@`, `m/d/yyyy` and
        // `[<5]"low";[<10]"mid"`). It is still walked by
        // Every_format_code_in_the_NUM_fixtures_has_a_seed, which discovers the fixtures rather than
        // listing them — so the reuse is checked rather than assumed.

        // FS-02 §16's fixture, in its case order — the sixteen codes only it carries. Every other
        // NUM fixture picks its codes to reach a rule; this one is handed them by ECMA-376
        // §18.8.30, and what that turns up is shapes nothing else had a reason to write. Three
        // groups, each a first for this corpus:
        //
        //  - The eight accounting ids, which are the first *two-section* codes here whose second
        //    section is a live branch rather than decoration. `four-section-numeric.fmt` has
        //    carried the only `_)`/`[Red]`/parenthesis shape since the start, hand-authored and
        //    four sections deep; these put §3's 2-section rule, §4's skip token and §14's modifier
        //    in a two-section code where a byte flip has one boundary to move rather than three.
        //    Four of the eight differ from their twin by the `[Red]` alone, and 37/38 by a single
        //    literal space from 39/40 — adjacent seeds a mutation can walk between.
        //  - Five date and time codes whose separator is `-` or whose fields stop one token short
        //    of a seeded twin: `d-mmm`, `mmm-yy` and `d-mmm-yy` are the corpus's first hyphenated
        //    date codes with a *month-name* run beside the hyphen (`date-iso.fmt`'s hyphens sit
        //    between numeric fields), and `h:mm:ss`/`h:mm:ss AM/PM` its first unpadded hour with a
        //    seconds field — §10.3's disambiguation reads the tokens on both sides of every `m`
        //    run, so each of these is a different walk through that step.
        //  - The four ids 41–44, which §16 pinned when RE-777 read them out of the oracle. They are
        //    this corpus's only FOUR-section codes drawn from a fixture, and its only ones combining
        //    a `_(` skip, a `*` fill, a quoted literal and an `@` text section in one code — four of
        //    §4's token kinds whose interaction nothing else here reaches.
        //  - `mm:ss.0`, id 47. Every other subsecond seed spells `hh:mm:ss.0`, so this is the
        //    corpus's first two-field subsecond code, and its unseparated twin below is what id 47
        //    read as until the same probe corrected it.
        //    `percent-two-fraction-digits.fmt` is the plainest of the seventeen and is here for
        //    completeness: §16 assigns it to id 10 and the invariant admits no exceptions.
        new("accounting-currency.fmt", BuiltinsFixture, "$#,##0_);($#,##0)"),
        new("accounting-currency-red.fmt", BuiltinsFixture, "$#,##0_);[Red]($#,##0)"),
        new("accounting-currency-cents.fmt", BuiltinsFixture, "$#,##0.00_);($#,##0.00)"),
        new("accounting-currency-cents-red.fmt", BuiltinsFixture, "$#,##0.00_);[Red]($#,##0.00)"),
        new("percent-two-fraction-digits.fmt", BuiltinsFixture, "0.00%"),
        new("date-day-month-year-abbrev.fmt", BuiltinsFixture, "d-mmm-yy"),
        new("date-day-month-abbrev.fmt", BuiltinsFixture, "d-mmm"),
        new("date-month-year-abbrev.fmt", BuiltinsFixture, "mmm-yy"),
        new("time-12-hour-seconds.fmt", BuiltinsFixture, "h:mm:ss AM/PM"),
        new("time-hour-minute-second.fmt", BuiltinsFixture, "h:mm:ss"),
        new("accounting-plain.fmt", BuiltinsFixture, "#,##0_);(#,##0)"),
        new("accounting-plain-red.fmt", BuiltinsFixture, "#,##0_);[Red](#,##0)"),
        new("accounting-plain-cents.fmt", BuiltinsFixture, "#,##0.00_);(#,##0.00)"),
        new("accounting-plain-cents-red.fmt", BuiltinsFixture, "#,##0.00_);[Red](#,##0.00)"),
        new("accounting-full-plain.fmt", BuiltinsFixture, "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)"),
        new(
            "accounting-full-currency.fmt",
            BuiltinsFixture,
            "_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)"),
        new(
            "accounting-full-plain-cents.fmt",
            BuiltinsFixture,
            "_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)"),
        new(
            "accounting-full-currency-cents.fmt",
            BuiltinsFixture,
            "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)"),
        new("minute-second-subsecond.fmt", BuiltinsFixture, "mm:ss.0"),

        // FS-02 §4 and §15 shapes with no NUM fixture case behind them. Like the four hand-authored
        // part seeds, they assert nothing and are not spec fixtures: no Excel behaviour is claimed
        // for them, and none is inferred from them.
        //
        // `mmss.0` is here rather than deleted, and it is the one seed in this group with a history:
        // §16 pinned it for id 47 until RE-777 read `mm:ss.0` out of the oracle. It stays because
        // what makes it worth fuzzing was never the id — it is the only code in the corpus with no
        // separator at all between two date fields, so `mmss` is four letters the tokenizer has to
        // split unaided, and §10.3's disambiguation reaches minutes with nothing to lean on. Losing
        // that walk as a side effect of a spec correction would be a quiet regression; what it lost
        // is its provenance, which is exactly what moving it here records.
        //
        // 0x0FFF is unassigned, so no locale Excel learns can take the W2104 seed away.
        new("minute-second-subsecond-unseparated.fmt", null, "mmss.0"),
        new("unknown-locale.fmt", null, "[$-0FFF]#,##0.00"),
        new("thai-calendar-bare.fmt", null, "B2"),
        new("four-section-numeric.fmt", null, "#,##0.00_);[Red](#,##0.00);\"-\";@"),
        new("date-elapsed-fraction.fmt", null, "[h]:mm:ss.000;# ?/16;0.00E+00"),
        new("lone-surrogate.fmt", null, "\uD800" + "0"),
        new("colour-without-a-number.fmt", null, "[Color ]0"),
        new("fraction-percents-past-a-double.fmt", null, "0/0" + new string('%', 153)),
    ];

    /// <summary><see cref="Derived"/> as xUnit sees it.</summary>
    public static TheoryData<string, string, string?> DerivedSeeds
    {
        get
        {
            var data = new TheoryData<string, string, string?>();
            foreach (SeedOrigin origin in Derived)
            {
                data.Add(origin.Seed, origin.Fixture, origin.PartName);
            }

            return data;
        }
    }

    /// <summary><see cref="FormatCodes"/> as xUnit sees it.</summary>
    /// <remarks>
    /// The seed path travels and the code does not, deliberately. xUnit serialises theory arguments
    /// so a test case can be re-run by name, and a <see cref="string"/> holding an unpaired
    /// surrogate does not survive that round trip — <c>lone-surrogate.fmt</c>'s U+D800 arrives in
    /// the test body as U+FFFD and the comparison fails against the seed it was written from. The
    /// row is looked up from <see cref="FormatCodes"/> inside the body instead, where it is still
    /// the string this file declares.
    /// </remarks>
    public static TheoryData<string> FormatCodeSeeds
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (FormatCodeOrigin origin in FormatCodes)
            {
                data.Add(origin.Path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(DerivedSeeds))]
    public void A_derived_seed_is_byte_identical_to_the_fixture_part_it_claims(
        string seed,
        string fixture,
        string? partName)
    {
        byte[] committed = File.ReadAllBytes(SeedPath(seed));
        string fixturePath = RepoTree.Absolute(fixture);

        File.Exists(fixturePath).ShouldBeTrue(
            $"Seed '{seed}' names '{fixture}' as its source, and that fixture is not there.");

        byte[] source = partName is null
            ? File.ReadAllBytes(fixturePath)
            : ReadPart(fixturePath, partName, seed);

        committed.ShouldBe(
            source,
            $"'{RepoTree.SeedsDirectory}/{seed}' no longer matches {fixture}"
                + (partName is null ? string.Empty : $" ({partName})")
                + ". Either re-derive the seed with the command in the seeds README, or — if the "
                + "divergence is deliberate — record it in that README's provenance table and move "
                + "the row out of Derived here.");
    }

    [Theory]
    [MemberData(nameof(FormatCodeSeeds))]
    public void A_format_code_seed_decodes_to_the_code_it_claims(string seed)
    {
        FormatCodeOrigin origin = FormatCodes.Single(row => string.Equals(row.Path, seed, StringComparison.Ordinal));

        // Through the target's own decoder, so this doubles as the check that what is committed is
        // UTF-16LE with no BOM: any other encoding, or a byte-order mark, changes the code.
        NumberFormatParse.Decode(File.ReadAllBytes(SeedPath(seed))).ShouldBe(
            origin.Code,
            $"'{RepoTree.SeedsDirectory}/{seed}' no longer decodes to the format code this table "
                + "records. Re-derive it with the command in the seeds README, or record the new "
                + "code here and in that README's provenance table.");

        if (origin.Fixture is not string fixture)
        {
            return;
        }

        FixtureFormatCodes(fixture).ShouldContain(
            origin.Code,
            $"'{seed}' names {fixture} as its source, and no case there carries that format code. "
                + "Either the fixture was regenerated — in which case the corpus decides whether to "
                + "follow — or the seed belongs in the hand-authored half of this table.");
    }

    [Fact]
    public void Every_format_code_in_the_NUM_fixtures_has_a_seed()
    {
        // FS-12 §14.2 seeds from spec/fixtures/**, and for this target the unit that crosses is a
        // format code rather than a part. Stated as an invariant rather than as a one-time sweep:
        // a NUM fixture added later brings codes the corpus has never seen, and this is the moment
        // someone decides whether it should. Which is why the fixtures are discovered and not
        // listed — a list here would have made this the one-time sweep it says it is not, and the
        // seeds README's "fails the build" would have been a promise nothing kept.
        string[] seeded = [.. FormatCodes.Select(origin => origin.Code)];
        IReadOnlyList<string> fixtures = NumFixtureExpectations();

        // Non-vacuity, in the direction that can actually go wrong: a sweep that found nothing —
        // the area moved, the file renamed — would walk zero codes and pass. Every fixture the
        // FormatCodes rows name is the floor the discovery has to clear.
        fixtures.ShouldContain(CacheFixture);
        fixtures.ShouldContain(InvalidFixture);
        fixtures.ShouldContain(GeneralFixture);
        fixtures.ShouldContain(GroupingFixture);
        fixtures.ShouldContain(PercentFixture);
        fixtures.ShouldContain(PlaceholdersFixture);
        fixtures.ShouldContain(DateFixture);
        fixtures.ShouldContain(SectionsFixture);
        fixtures.ShouldContain(ConditionsFixture);
        fixtures.ShouldContain(ColorsFixture);
        fixtures.ShouldContain(TextAtFixture);
        fixtures.ShouldContain(BoolErrorFixture);
        fixtures.ShouldContain(ElapsedFixture);
        fixtures.ShouldContain(SubSecondFixture);
        fixtures.ShouldContain(EraFixture);
        fixtures.ShouldContain(CalendarsFixture);
        fixtures.ShouldContain(ScientificFixture);
        fixtures.ShouldContain(FractionsFixture);
        fixtures.ShouldContain(FillSkipFixture);
        fixtures.ShouldContain(BuiltinsFixture);
        fixtures.ShouldContain(LocaleFixture);

        // The one fixture whose codes are all seeded from elsewhere, so no row of the table names
        // it: without this line the sweep could stop discovering it and nothing would say so.
        fixtures.ShouldContain(Date1904Fixture);

        foreach (string fixture in fixtures)
        {
            IReadOnlyList<string> codes = FixtureFormatCodes(fixture);

            codes.ShouldNotBeEmpty($"No `formatCode` cases parsed out of {fixture}.");
            foreach (string code in codes)
            {
                seeded.ShouldContain(
                    code,
                    $"{fixture} carries a format code with no seed under "
                        + $"{RepoTree.SeedsDirectory}/NumberFormatParser/. Add one, or record here "
                        + "why it is deliberately not seeded — the way this README declines to seed "
                        + "spec/fixtures/SEC/ratio-bomb/.");
            }
        }

        // The other direction is not asserted: the hand-authored half of the table is FS-02 §4 and
        // §15 shapes that deliberately have no fixture, and
        // `A_format_code_seed_decodes_to_the_code_it_claims` already pins which rows claim one.
        FormatCodes.Count(origin => origin.Fixture is null).ShouldBe(
            8,
            "The FS-02 §4 and §15 shapes with no NUM fixture behind them. Keep this number honest: "
                + "it is the corpus's debt to the fixture tree, in the same sense as the nine "
                + "hand-authored part seeds below. It fell from six when NUM/locale-lcid landed and "
                + "gave `currency-locale.fmt` a source, and rose to six again when RE-777 corrected "
                + "id 47 to `mm:ss.0` — `mmss.0` kept its place in the corpus and lost its "
                + "provenance, which is a debt of exactly this kind and not a seed to delete. The "
                + "seventh and the eighth are codes Excel refuses to load: a fraction with 153 percent "
                + "signs, and a colour without its number.");
    }

    [Fact]
    public void Every_seed_on_disk_is_accounted_for_as_derived_or_hand_authored()
    {
        // The reverse direction. A seed nobody recorded is a seed nobody will dare to change, and
        // this is what stops one being added without its provenance.
        string[] declared =
        [
            .. Derived.Select(origin => origin.Seed),
            .. HandAuthored,
            .. DerivedImages,
            .. DerivedJpegCases,
            .. GeneratedImages,
            .. GeneratedRasters,
            .. FormatCodes.Select(origin => origin.Path),
        ];

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                string relative = target.Name + "/" + Path.GetFileName(seed);

                declared.ShouldContain(
                    relative,
                    $"'{relative}' is a committed seed with no provenance. Add it to the table in "
                        + $"{RepoTree.SeedsDirectory}/README.md and to this test.");
            }
        }
    }

    [Fact]
    public void Every_seed_has_a_row_in_the_seeds_README()
    {
        // The README table is what a human reads before touching the corpus; a seed missing from
        // it is invisible to that reader even though this suite already replays it.
        string readme = File.ReadAllText(RepoTree.Absolute(RepoTree.SeedsDirectory + "/README.md"));

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                string name = Path.GetFileName(seed);

                // The cells are inline code: | `SheetXml` | `doctype-sheet1.xml` | … |
                readme.ShouldContain(
                    "`" + name + "`",
                    customMessage: $"'{target.Name}/{name}' has no row in {RepoTree.SeedsDirectory}/README.md.");
            }
        }
    }

    [Fact]
    public void Every_seed_stays_under_the_size_the_README_promises()
    {
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                long length = new FileInfo(seed).Length;

                length.ShouldBeLessThan(
                    SeedSizeCeilingBytes,
                    $"'{target.Name}/{Path.GetFileName(seed)}' is "
                        + length.ToString(CultureInfo.InvariantCulture)
                        + " bytes. AFL's mutation budget is spent per byte, and the seeds README "
                        + "caps a seed at 4 KB — a larger input belongs in the fixture tree.");
            }
        }
    }

    [Fact]
    public void No_two_format_code_seeds_encode_the_same_code()
    {
        // The one shape a duplicate row gets through. Every_format_code_in_the_NUM_fixtures_has_a_seed
        // asks `seeded.ShouldContain(code)`, which holds identically whether one row carries a code
        // or three do — and a second seed for an already-seeded code satisfies the rest of this file
        // too: it decodes to the code it claims, that code is quoted by the fixture it names, it is
        // classified clean in NumberFormatParserTargetTests, and it has a README row. Nothing says
        // no. The table grows by hand every time a NUM fixture lands, and a new fixture's codes are
        // likeliest to repeat exactly the plain ones — `0`, `0.0`, `#,##0.00`.
        //
        // What the duplicate costs: AFL divides its budget across the corpus, so the second seed is
        // a slot that mutates from a starting point the first already covers, and the provenance
        // table stops having one answer to "which seed carries this code?" — the question this file
        // exists to keep answerable.
        string[] duplicated =
        [
            .. FormatCodes
                .GroupBy(origin => origin.Code, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => $"'{group.Key}': " + string.Join(", ", group.Select(origin => origin.Seed)))
                .Order(StringComparer.Ordinal),
        ];

        duplicated.ShouldBeEmpty(
            "Two rows of the FormatCodes table above claim the same format code. Keep the seed whose "
                + "name describes the code best, delete the other and its README row — or, if both "
                + "are wanted, say in the README why the corpus is spending two slots on one code.");
    }

    [Fact]
    public void No_two_seeds_for_one_target_hold_the_same_bytes()
    {
        // The same waste one level down, and over every target rather than just the format codes:
        // two files AFL queues separately and mutates from an identical starting point. Reached
        // differently from the test above — that one compares the table's declared codes, this one
        // compares what is actually on disk, so it also catches a copied file whose row says
        // otherwise.
        //
        // Keyed on the bytes themselves rather than a digest: a seed is capped at 4 KB, so there is
        // nothing to gain by hashing and no collision argument to have.
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            string[] duplicated =
            [
                .. RepoTree
                    .Seeds(target.Name)
                    .GroupBy(seed => Convert.ToHexString(File.ReadAllBytes(seed)), StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
                    .Select(group => string.Join(" == ", group.Select(Path.GetFileName).Order(StringComparer.Ordinal)))
                    .Order(StringComparer.Ordinal),
            ];

            duplicated.ShouldBeEmpty(
                $"These '{target.Name}' seeds are byte-identical, so all but one of each group is a "
                    + "corpus slot that mutates from a starting point another seed already covers. "
                    + "Delete the redundant ones and their README rows, or record in "
                    + $"{RepoTree.SeedsDirectory}/README.md why the duplication is deliberate.");
        }
    }

    [Fact]
    public void The_hand_authored_part_seeds_are_still_the_only_part_seeds_without_a_fixture()
    {
        // The README promises each of these is replaced as soon as a fixture carrying the real
        // part lands. Nothing forces that to happen, but this keeps the debt countable and fails
        // if a tenth hand-authored part seed is added quietly. Nine is the number FS-12 §14.2's
        // "seeded from spec/fixtures/**" rule currently cannot deliver, and the three parts of that
        // number have different reasons.
        //
        // Three are ABSENCE: no committed fixture holds an xl/styles.xml a target wants or an
        // xl/calcChain.xml, and the only xl/sharedStrings.xml in the tree is the ratio bomb the
        // seeds README declines to seed.
        //
        // The two DrawingXml seeds are FITNESS, and explicitly NOT size: xl/drawings/drawingN.xml
        // parts are plentiful and plenty of them are under the ceiling above. What those small
        // parts do not carry is the inside of a shape — they are anchors around an xdr:pic or an
        // xdr:graphicFrame, and of the FS-19 §1 constructs DrawingMlReader walks (geometry,
        // a:xfrm, fills, a:ln, effect blocks, xdr:style, xdr:txBody, group nesting) the ones
        // deciding how a shape is painted are the ones an anchor shell has no reason to hold. The
        // narrowest misses are two of RE-1157's LAY fixtures, shapes-flagged and
        // form-control-flagged: both carry an a:xfrm, a preset geometry and an xdr:txBody, neither
        // carries a fill, an a:ln, an effect block or an xdr:style, and the first is over the
        // ceiling besides. The anchor shell itself IS derivable and is derived:
        // DrawingXml/extent-drawing1.xml is in the table above.
        //
        // This comment used to count the tree — "54 parts, 47 under the ceiling" — and the seeds
        // README used to as well. Both were measured when written and both were false before the
        // branch that wrote them was merged: every fixture that lands moves that census, and no
        // test reads a comment. Nine, below, is the only cardinal here an assertion defends, and
        // that is the form any number about the tree has to take before it is written down again.
        // The fitness premise itself now takes that form too, one test down, in
        // No_fixture_carries_a_shape_interior_small_enough_to_seed.
        //
        // The four SvgTranslate seeds joined the count with FS-01 §2.1.1's translator, as SUPPLY:
        // its own fixtures landed with the pipeline wiring rather than with the translator, so
        // there was no SVG in spec/fixtures/** to extract one from. Since RE-1254 landed them the
        // four are FITNESS, like the DrawingXml pair: a fixture's SVG part is one icon, and each
        // seed gathers one outcome's whole construct set — asserted, not left here, in
        // No_fixture_svg_part_reaches_what_a_hand_authored_svg_seed_gathers.
        //
        // The one of LegacyDrawingXml is SIZE: the legacy drawing that has every attribute, in
        // IMG/embedded-objects, is over the ceiling, and the other one there is a seed.
        //
        // The NumberFormatParser corpus has a debt of the same shape and is counted separately, in
        // Every_format_code_in_the_NUM_fixtures_has_a_seed: its unseeded shapes are format codes
        // FS-02 §4 names, not parts, and no fixture regeneration would supply them.
        HandAuthored.Length.ShouldBe(12);
        foreach (string seed in HandAuthored)
        {
            File.Exists(SeedPath(seed)).ShouldBeTrue();
        }
    }

    [Fact]
    public void No_fixture_carries_a_shape_interior_small_enough_to_seed()
    {
        // The FITNESS premise the row above rests on, asserted rather than left in prose — the
        // same move The_generated_image_seeds_are_still_the_only_image_seeds_without_a_fixture
        // makes for its own premise. The row above records why this one earned it; what matters
        // here is the form. A COUNT of the tree cannot be the assertion, because it moves whenever
        // any workbook lands. The DISCRIMINATOR does not move: a drawing part small enough to seed
        // whose xdr:sp states a geometry, a fill AND a text body. The day a fixture carries one,
        // this fails and names it, which is the moment those two seeds become derived rows.
        //
        // "Nothing qualifies" is only worth asserting if the predicate can say yes, so the corpus
        // supplies its own control: the hand-authored DrawingXml seeds ARE shape interiors, and
        // extent-drawing1.xml — the anchor shell derived from LAY/drawing-extent — is not. That is
        // the exact distinction this test turns on, checked against committed bytes.
        string[] handAuthoredShapes =
        [
            .. HandAuthored.Where(seed => seed.StartsWith("DrawingXml/", StringComparison.Ordinal)),
        ];

        handAuthoredShapes.ShouldNotBeEmpty(
            "The DrawingXml rows left HandAuthored, so this test no longer has a positive control.");

        foreach (string seed in handAuthoredShapes)
        {
            StatesAShapeInterior(File.ReadAllText(SeedPath(seed))).ShouldBeTrue(
                $"'{seed}' is hand-authored precisely because it states a shape's interior. If it "
                    + "no longer reads as one, this test's predicate has stopped working and the "
                    + "emptiness it asserts below means nothing.");
        }

        StatesAShapeInterior(File.ReadAllText(SeedPath("DrawingXml/extent-drawing1.xml"))).ShouldBeFalse(
            "The derived anchor seed is a shell around an xdr:pic, not a painted shape. A predicate "
                + "that calls it a shape interior would call every anchor one.");

        DrawingPartWalk walk = ShapeInteriorPartsUnderTheCeiling();

        walk.UnderTheCeiling.ShouldBeGreaterThan(
            0,
            "The walk found no spec/fixtures/** drawing part under the ceiling at all, so it is "
                + "asserting emptiness over an empty search. Either the fixture tree moved or the "
                + "part-name match stopped matching — fix the walk before trusting the result.");

        walk.Qualifying.ShouldBeEmpty(
            $"spec/fixtures/** now carries a drawing part under the {SeedSizeCeilingBytes}-byte "
                + "ceiling whose xdr:sp states a geometry, a fill and a text body. FS-12 §14.2 "
                + "prefers a derived seed to a hand-authored one: extract that part, move the "
                + "DrawingXml shape row out of HandAuthored into DerivedParts above, and rewrite "
                + $"the fitness paragraph in {RepoTree.SeedsDirectory}/README.md — which no longer "
                + "counts the tree, and should not start again.");
    }

    [Fact]
    public void No_fixture_svg_part_reaches_what_a_hand_authored_svg_seed_gathers()
    {
        // The SvgTranslate rows' premise, asserted the way the DrawingXml one is above. They joined
        // HandAuthored for supply — no committed fixture held an SVG part until FS-01 §2.1.1's own
        // fixtures landed with the pipeline wiring — and they stay for fitness: a fixture's SVG
        // part is one icon, while each seed gathers one outcome's whole construct set. The
        // discriminator is each seed's "Reaches" cell in the seeds README, written as markup: a
        // committed part could replace a seed only by carrying every marker that seed carries.
        //
        // The seeds are the positive control. Each must carry its own markers, or the predicate
        // has stopped recognising the very thing it looks for and the emptiness below means nothing.
        foreach ((string seed, string[] markers) in SvgSeedReach)
        {
            string text = File.ReadAllText(SeedPath(seed));
            string[] missing = [.. markers.Where(marker => !Regex.IsMatch(text, marker, RegexOptions.CultureInvariant))];

            missing.ShouldBeEmpty(
                $"'{seed}' no longer carries these of its own markers, so the walk below could not "
                    + "recognise a part that replaces it. Re-read its Reaches cell in the seeds README "
                    + "and bring the two back into line.");
        }

        SvgPartWalk walk = SvgPartsUnderTheCeiling();

        walk.UnderTheCeiling.ShouldBeGreaterThan(
            0,
            "The walk found no spec/fixtures/** SVG part under the ceiling at all, so it is "
                + "asserting emptiness over an empty search. Either the fixture tree moved or the "
                + "part-name match stopped matching — fix the walk before trusting the result.");

        walk.Replacing.ShouldBeEmpty(
            "spec/fixtures/** now carries an SVG part that reaches everything a hand-authored "
                + "SvgTranslate seed reaches. FS-12 §14.2 prefers a derived seed to a hand-authored "
                + "one: extract that part, move the seed's row out of HandAuthored into Derived "
                + $"above, and rewrite the SvgTranslate paragraph in {RepoTree.SeedsDirectory}/README.md.");
    }

    [Fact]
    public void The_image_seeds_lifted_from_a_fixture_are_byte_identical_to_it()
    {
        // Derived like the part seeds above and checked the same way, against a base64 field of a
        // JSON golden rather than against a file or an OPC part — which is the only form an
        // encoded image takes anywhere in spec/fixtures/**. If FS-08's golden is ever regenerated
        // these stop matching, and that is the moment someone decides whether the corpus follows.
        byte[] source = ImageFixtureBytes();

        foreach (string seed in DerivedImages)
        {
            File.ReadAllBytes(SeedPath(seed)).ShouldBe(
                source,
                $"'{RepoTree.SeedsDirectory}/{seed}' no longer matches the image inside {ImageFixture}. "
                    + "Re-derive it with the command in the seeds README, or — if the divergence is "
                    + "deliberate — record it there and move the row into GeneratedImages here.");
        }
    }

    [Fact]
    public void The_generated_image_seeds_are_still_the_only_image_seeds_without_a_fixture()
    {
        // The same countable debt HandAuthored carries, and for the same reason: nothing forces a
        // fixture carrying these shapes to land, but a tenth generated seed should be a diff a
        // reviewer sees. The premise is checkable, so it is checked rather than left in prose —
        // spec/fixtures/** holds no encoded image as a FILE at all but Excel's own pages, which is why
        // every non-derived seed in these two corpora had to be written from the format specification.
        GeneratedImages.Length.ShouldBe(9);
        foreach (string seed in GeneratedImages)
        {
            File.Exists(SeedPath(seed)).ShouldBeTrue();
        }

        string[] encoded =
        [
            .. Directory
                .EnumerateFiles(RepoTree.Absolute("spec/fixtures"), "*.*", SearchOption.AllDirectories)
                .Where(path => Path.GetExtension(path) is ".png" or ".jpg" or ".jpeg")
                .Where(static path => !IsAPageOfExcels(path))
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

        encoded.ShouldBeEmpty(
            "spec/fixtures/** now carries an encoded image as a file. FS-12 §14.2 prefers that to a "
                + "generated seed — replace whichever row above it covers, and say so in the seeds "
                + "README.");
    }

    [Fact]
    public void The_jpeg_decode_seeds_are_byte_identical_to_the_cases_they_are_copied_from()
    {
        // The same two-sided link the extracted part seeds get, one tree over: if the corpus under
        // spec/jpeg-cases/ is ever regenerated these stop matching, and that is the moment someone
        // decides whether the fuzz corpus follows. Without it the two could drift and the seeds
        // README's reproduce-it line would silently overwrite a seed AFL had been tuned against.
        foreach (string seed in DerivedJpegCases)
        {
            string name = seed[(seed.IndexOf('/', StringComparison.Ordinal) + 1)..];
            string origin = RepoTree.Absolute(JpegCases + "/" + name);

            File.Exists(origin).ShouldBeTrue($"'{JpegCases}/{name}' is not in this checkout.");
            File.ReadAllBytes(SeedPath(seed)).ShouldBe(
                File.ReadAllBytes(origin),
                $"'{RepoTree.SeedsDirectory}/{seed}' no longer matches '{JpegCases}/{name}'. "
                    + "Re-copy it with the command in the seeds README, or — if the divergence is "
                    + "deliberate — record it there and give the seed a provenance of its own.");
        }
    }

    [Fact]
    public void The_jpeg_case_corpus_is_the_only_committed_image_tree_outside_the_fixtures()
    {
        // The premise the row above rests on, checked rather than assumed. The_generated_image_seeds
        // test asserts that spec/fixtures/** holds no encoded image as a file — FS-12 §14.2 would
        // prefer one — and this says where the encoded images this repository DOES commit live, so
        // that a second such tree cannot appear without a reviewer being told which rule it is
        // under. spec/fuzz-seeds/ is itself excluded: it is the corpus, not a source for one.
        string[] trees =
        [
            .. Directory
                .EnumerateFiles(RepoTree.Absolute("spec"), "*.*", SearchOption.AllDirectories)
                .Where(path => Path.GetExtension(path) is ".png" or ".jpg" or ".jpeg")
                .Where(static path => !IsAPageOfExcels(path))
                .Select(path => Path.GetRelativePath(RepoTree.Root(), path).Replace(Path.DirectorySeparatorChar, '/'))
                .Select(path => path[..path.LastIndexOf('/')])
                .Distinct(StringComparer.Ordinal)
                .Where(tree => !tree.StartsWith(RepoTree.SeedsDirectory, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        trees.ShouldBe([JpegCases]);
    }

    [Fact]
    public void The_generated_raster_seeds_are_counted_the_way_the_other_generated_seeds_are()
    {
        // The sibling of the row above, for the three FS-01 §2.1 corpora. IMG/raster-transcode
        // supplies one part per format and each part carries exactly one shape — 24-bit
        // uncompressed, a two-colour LZW frame, an uncompressed greyscale strip — so the
        // compressions, the interlace, the channel masks and the second byte order all had to be
        // written from the format specifications, and two more are broken on purpose. A ninth should
        // be visible in a diff.
        GeneratedRasters.Length.ShouldBe(8);
        foreach (string seed in GeneratedRasters)
        {
            File.Exists(SeedPath(seed)).ShouldBeTrue();
        }
    }

    [Fact]
    public void The_corpora_are_excluded_from_end_of_line_conversion()
    {
        // Without this a seed git decides is text has its line endings rewritten on checkout, so
        // the corpus AFL starts from differs between a Windows and a Linux clone and a committed
        // crash may simply not reproduce. `.gitattributes` says as much; this pins it, because the
        // symptom is invisible on the machine that introduces it.
        string attributes = File.ReadAllText(RepoTree.Absolute(".gitattributes"));

        foreach (string tree in new[] { RepoTree.SeedsDirectory, RepoTree.CorpusDirectory })
        {
            Regex
                .IsMatch(attributes, "^" + Regex.Escape(tree) + @"/\*\*\s+-text\s*$", RegexOptions.Multiline)
                .ShouldBeTrue(
                    $"'{tree}/** -text' is missing from .gitattributes, so these bytes are no "
                        + "longer identical on every checkout.");
        }
    }

    /// <summary>The encoded PNG inside <see cref="ImageFixture"/>'s image table.</summary>
    /// <returns>The bytes the golden carries, base64-decoded.</returns>
    private static byte[] ImageFixtureBytes()
    {
        string fixture = RepoTree.Absolute(ImageFixture);

        File.Exists(fixture).ShouldBeTrue($"'{ImageFixture}' is not in this checkout.");

        using var golden = JsonDocument.Parse(File.ReadAllBytes(fixture));
        JsonElement image = golden.RootElement.GetProperty("images").EnumerateArray().Single();
        return Convert.FromBase64String(image.GetProperty("bytes").GetString()!);
    }

    /// <summary>Resolves a seed path and asserts it is there.</summary>
    /// <param name="seed">Path relative to <c>spec/fuzz-seeds/</c>.</param>
    /// <returns>The absolute path.</returns>
    private static string SeedPath(string seed)
    {
        string path = RepoTree.Absolute(RepoTree.SeedsDirectory + "/" + seed);
        File.Exists(path).ShouldBeTrue($"Seed '{seed}' is missing — this test names it explicitly.");
        return path;
    }

    /// <summary>
    /// Every <c>expected-strings.json</c> under <see cref="NumFixtureArea"/>, repo-relative with
    /// forward slashes and ordinal-sorted.
    /// </summary>
    /// <remarks>
    /// Discovered rather than listed, and by the shape the repo already uses on this exact tree:
    /// <c>RepoPaths.FixturesIn("NUM")</c> is what drives <c>ExpectedStringsFixtureTests</c> in
    /// <c>tests/Rendlio.NumberFormats.Tests</c> over every fixture without naming one, and a corpus
    /// invariant that named them would only ever be true of the fixtures that existed when it was
    /// written.
    /// </remarks>
    /// <returns>The fixture expectation files.</returns>
    private static IReadOnlyList<string> NumFixtureExpectations()
    {
        string directory = RepoTree.Absolute(NumFixtureArea);

        Directory.Exists(directory).ShouldBeTrue($"'{NumFixtureArea}' is not in this checkout.");

        return
        [
            .. Directory
                .EnumerateFiles(directory, ExpectedStringsFile, SearchOption.AllDirectories)
                .Select(path => NumFixtureArea + "/"
                    + Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Every <c>formatCode</c> a NUM fixture's <c>expected-strings.json</c> carries, in file order
    /// with duplicates removed.
    /// </summary>
    /// <param name="fixture">Repo-relative path of the <c>expected-strings.json</c>.</param>
    /// <returns>The codes.</returns>
    private static IReadOnlyList<string> FixtureFormatCodes(string fixture)
    {
        string path = RepoTree.Absolute(fixture);

        File.Exists(path).ShouldBeTrue($"'{fixture}' is not in this checkout.");

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return
        [
            .. document.RootElement
                .GetProperty("cases")
                .EnumerateArray()
                .Select(entry => entry.GetProperty("formatCode").GetString()!)
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>Reads one OPC part out of a fixture container.</summary>
    /// <param name="fixturePath">The <c>.xlsx</c> to read.</param>
    /// <param name="partName">The entry name inside it.</param>
    /// <param name="seed">The seed being checked, for the failure message.</param>
    /// <returns>The part's decompressed bytes.</returns>
    private static byte[] ReadPart(string fixturePath, string partName, string seed)
    {
        using ZipArchive archive = ZipFile.OpenRead(fixturePath);
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"Seed '{seed}' claims to be '{partName}' from this fixture, which holds no such "
                    + $"part. Entries: {string.Join(", ", archive.Entries.Select(e => e.FullName))}.");

        using Stream part = entry.Open();
        using var buffer = new MemoryStream();
        part.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>
    /// The <c>xl/drawings/drawingN.xml</c> parts in <c>spec/fixtures/**</c> that would fit the
    /// corpus on size <em>and</em> carry a shape's interior — the combination the two hand-authored
    /// <c>DrawingXml</c> shape seeds exist because the tree does not supply.
    /// </summary>
    /// <remarks>
    /// Discovered rather than listed, for the reason <see cref="NumFixtureExpectations"/> gives: a
    /// premise about the tree that named the fixtures it had checked would only ever be true of the
    /// fixtures that existed when it was written, which is how the prose version of this claim kept
    /// going stale.
    /// </remarks>
    /// <returns>The parts walked and the ones that qualified.</returns>
    private static DrawingPartWalk ShapeInteriorPartsUnderTheCeiling()
    {
        string fixtures = RepoTree.Absolute("spec/fixtures");

        Directory.Exists(fixtures).ShouldBeTrue("'spec/fixtures' is not in this checkout.");

        List<string> qualifying = [];
        int walked = 0;

        foreach (string workbook in Directory
            .EnumerateFiles(fixtures, "*.*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".xlsx" or ".xlsm"))
        {
            using ZipArchive? archive = OpenContainerOrNull(workbook);
            if (archive is null)
            {
                continue;
            }

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.Length >= SeedSizeCeilingBytes
                    || !Regex.IsMatch(
                        entry.FullName,
                        @"^xl/drawings/drawing\d+\.xml$",
                        RegexOptions.CultureInvariant))
                {
                    continue;
                }

                walked++;

                using var reader = new StreamReader(entry.Open());
                if (!StatesAShapeInterior(reader.ReadToEnd()))
                {
                    continue;
                }

                string relative = Path.GetRelativePath(RepoTree.Root(), workbook)
                    .Replace(Path.DirectorySeparatorChar, '/');
                qualifying.Add($"{relative} ({entry.FullName}, {entry.Length} b)");
            }
        }

        return new DrawingPartWalk(walked, [.. qualifying.Order(StringComparer.Ordinal)]);
    }

    /// <summary>Opens a fixture container, or gives up if it is not a zip.</summary>
    /// <param name="workbook">The <c>.xlsx</c>/<c>.xlsm</c> to open.</param>
    /// <returns>The archive, or <see langword="null"/> when the file is not a zip at all.</returns>
    /// <remarks>
    /// SEC and PARSE commit workbooks that are deliberately malformed containers. One no reader can
    /// open holds no part to extract, so it is skipped rather than failing a test about drawing
    /// markup — the caller is surveying the tree, not judging these files.
    /// </remarks>
    private static ZipArchive? OpenContainerOrNull(string workbook)
    {
        try
        {
            return ZipFile.OpenRead(workbook);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>What <see cref="ShapeInteriorPartsUnderTheCeiling"/> saw.</summary>
    /// <param name="UnderTheCeiling">
    /// How many <c>xl/drawings/drawingN.xml</c> parts fit the seed-size ceiling — the walk's reach,
    /// kept so an empty result can be told apart from an empty search. Not a figure to quote: it
    /// moves whenever a workbook lands, which is the whole reason this test exists.
    /// </param>
    /// <param name="Qualifying">
    /// <c>&lt;repo-relative workbook&gt; (&lt;part&gt;, &lt;bytes&gt; b)</c> per part that also
    /// states a shape interior, ordinal-sorted; empty while the premise holds.
    /// </param>
    private sealed record DrawingPartWalk(int UnderTheCeiling, string[] Qualifying);

    /// <summary>
    /// Whether a picture under <c>spec/fixtures/</c> is Excel's own page of the workbook beside it, <c>excel-1.png</c>
    /// and on. A tool wrote it for a test to compare with, all of them truecolour and in one form, tens of kilobytes
    /// large: no workbook brings one, and as a seed it would reach nothing that a small one does not.
    /// </summary>
    private static bool IsAPageOfExcels(string path) =>
        Regex.IsMatch(Path.GetFileName(path), @"^excel-\d+\.png$", RegexOptions.CultureInvariant)
        && File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "input.xlsx"));

    /// <summary>
    /// Whether any <c>xdr:sp</c> in a drawing part states a geometry, a fill and a text body — the
    /// fitness test <c>spec/fuzz-seeds/README.md</c> closes its <c>DrawingXml</c> paragraph on.
    /// </summary>
    /// <param name="drawingXml">The part's text.</param>
    /// <returns><see langword="true"/> if one shape carries all three.</returns>
    /// <remarks>
    /// Scoped to the inside of each <c>xdr:sp</c> on purpose: a part whose <c>xdr:pic</c> states a
    /// fill while a separate bare shape states a geometry satisfies nothing, and a part-wide test
    /// for the three elements would call that a hit. Prefixes are the ones every committed drawing
    /// part uses; a part that bound these namespaces to other prefixes would read as a miss, which
    /// errs towards keeping the hand-authored seed rather than dropping it. A shape of a name that is no
    /// preset states no geometry: <c>LAY/unknown-preset</c> has one, and its outline and its fill are read no
    /// further, which is what both seeds are there for.
    /// </remarks>
    private static bool StatesAShapeInterior(string drawingXml) =>
        Regex
            .Matches(drawingXml, "<xdr:sp[ >].*?</xdr:sp>", RegexOptions.Singleline | RegexOptions.CultureInvariant)
            .Any(shape =>
                Regex.IsMatch(
                    shape.Value,
                    "<a:(prstGeom(?! prst=\"noSuchShape\")|custGeom)[ >/]",
                    RegexOptions.CultureInvariant)
                && Regex.IsMatch(
                    shape.Value,
                    "<a:(solidFill|gradFill|pattFill|blipFill|grpFill|noFill)[ >/]",
                    RegexOptions.CultureInvariant)
                && Regex.IsMatch(shape.Value, "<xdr:txBody[ >]", RegexOptions.CultureInvariant));

    /// <summary>
    /// Each hand-authored <c>SvgTranslate</c> seed, and the markup its <em>Reaches</em> cell in
    /// <c>spec/fuzz-seeds/README.md</c> names — the discriminator
    /// <see cref="No_fixture_svg_part_reaches_what_a_hand_authored_svg_seed_gathers"/> reads.
    /// </summary>
    /// <remarks>
    /// Patterns over the text rather than a parse: what decides whether a committed part could
    /// replace a seed is which constructs it spells, not whether it is well formed. A part that
    /// spells one some other way — a prefixed element, an entity — reads as a miss, which errs
    /// towards keeping the hand-authored seed rather than dropping it. The path-data markers name
    /// command letters only (<c>e</c> is an exponent, not a command), so a number cannot pass for a
    /// relative command.
    /// </remarks>
    private static readonly (string Seed, string[] Markers)[] SvgSeedReach =
    [
        (
            "SvgTranslate/icon-paths.svg",
            [
                "<style[ >]",
                "MsftOfcThm_",
                @"#[A-Za-z][\w-]*\s*\{",
                @"\sd=""[^""]*[Cc]",
                @"\sd=""[^""]*[Ss]",
                @"\sd=""[^""]*[mlhvcsqtaz]",
                @"<g\s[^>]*\btransform=",
            ]),
        (
            "SvgTranslate/shapes-transforms.svg",
            [
                "<rect[ />]",
                "<circle[ />]",
                "<ellipse[ />]",
                "<polygon[ />]",
                "<polyline[ />]",
                "<line[ />]",
                @"rotate\(",
                @"skew[XY]\(",
                @"\spreserveAspectRatio=",
                @"\sstroke-dasharray=""[^""]",
                @"\sstroke-dashoffset=",
            ]),
        (
            "SvgTranslate/use-symbol-clip.svg",
            [
                "<defs[ >]",
                "<symbol[ >]",
                "<use[ />]",
                "<clipPath[ >]",
                @"<svg[\s>][\s\S]*<svg[\s>]",
            ]),
        (
            "SvgTranslate/not-carried.svg",
            [
                "<(linear|radial)Gradient[ >]",
                "<filter[ >]",
                "<text[ >]",
                "<image[ />]",
            ]),
    ];

    /// <summary>
    /// The SVG parts in <c>spec/fixtures/**</c> that fit the corpus on size, and the ones among them
    /// that carry every marker of a hand-authored seed in <see cref="SvgSeedReach"/>.
    /// </summary>
    /// <remarks>
    /// Discovered rather than listed, for the reason <see cref="ShapeInteriorPartsUnderTheCeiling"/>
    /// gives. A part is an SVG part here by its <c>.svg</c> extension; one a package declared
    /// <c>image/svg+xml</c> under another name would be missed, which errs the same way the markers
    /// do — towards keeping the hand-authored seed.
    /// </remarks>
    /// <returns>The parts walked and the ones that would replace a seed.</returns>
    private static SvgPartWalk SvgPartsUnderTheCeiling()
    {
        string fixtures = RepoTree.Absolute("spec/fixtures");

        Directory.Exists(fixtures).ShouldBeTrue("'spec/fixtures' is not in this checkout.");

        List<string> replacing = [];
        int walked = 0;

        foreach (string workbook in Directory
            .EnumerateFiles(fixtures, "*.*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".xlsx" or ".xlsm"))
        {
            using ZipArchive? archive = OpenContainerOrNull(workbook);
            if (archive is null)
            {
                continue;
            }

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.Length >= SeedSizeCeilingBytes
                    || !entry.FullName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                walked++;

                using var reader = new StreamReader(entry.Open());
                string text = reader.ReadToEnd();
                string relative = Path.GetRelativePath(RepoTree.Root(), workbook)
                    .Replace(Path.DirectorySeparatorChar, '/');

                replacing.AddRange(SvgSeedReach
                    .Where(row => row.Markers.All(marker => Regex.IsMatch(text, marker, RegexOptions.CultureInvariant)))
                    .Select(row => $"{relative} ({entry.FullName}, {entry.Length} b) reaches '{row.Seed}'"));
            }
        }

        return new SvgPartWalk(walked, [.. replacing.Order(StringComparer.Ordinal)]);
    }

    /// <summary>What <see cref="SvgPartsUnderTheCeiling"/> saw.</summary>
    /// <param name="UnderTheCeiling">
    /// How many SVG parts fit the seed-size ceiling — the walk's reach, kept so an empty result can
    /// be told apart from an empty search. Not a figure to quote, for the reason
    /// <see cref="DrawingPartWalk"/> gives.
    /// </param>
    /// <param name="Replacing">
    /// <c>&lt;repo-relative workbook&gt; (&lt;part&gt;, &lt;bytes&gt; b) reaches '&lt;seed&gt;'</c>
    /// per part and seed it covers, ordinal-sorted; empty while the premise holds.
    /// </param>
    private sealed record SvgPartWalk(int UnderTheCeiling, string[] Replacing);
}
