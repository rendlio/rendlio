using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// Excel's own themes (FS-01 §6.7.3): the one a workbook names by its <c>defaultThemeVersion</c>, and the one it
/// gives to a workbook that names none and holds none.
/// </summary>
/// <remarks>
/// Read out of desktop Excel 16.0.20625 on 2026-12-31: it was given one workbook without a theme for each version and
/// asked to save it, which makes it write down the theme it took. They stand here in the words of the theme part,
/// colours, typefaces and style lists as Excel wrote them, and <see cref="ThemeReader"/> reads them like any other.
/// </remarks>
internal static class OfficeThemes
{
    private static readonly Lazy<ResolvedTheme> Office2007First = new(static () => ThemeReader.ReadOwn(Theme(
        Colors2007, "Cambria", "Calibri", Styles2007First)));

    private static readonly Lazy<ResolvedTheme> Office2007 = new(static () => ThemeReader.ReadOwn(Theme(
        Colors2007, "Cambria", "Calibri", Styles2007)));

    private static readonly Lazy<ResolvedTheme> Office2013 = new(static () => ThemeReader.ReadOwn(Theme(
        Colors2013, "Calibri Light", "Calibri", Styles2013(6350, 12700, 19050))));

    private static readonly Lazy<ResolvedTheme> Office2023 = new(static () => ThemeReader.ReadOwn(Theme(
        Colors2023, "Aptos Display", "Aptos Narrow", Styles2013(12700, 19050, 25400))));

    /// <summary>The theme of a workbook that names no version Excel knows and holds no theme part.</summary>
    internal static ResolvedTheme Default => Office2023.Value;

    /// <summary>The theme Excel keeps for a version.</summary>
    /// <param name="version"><c>workbookPr/@defaultThemeVersion</c>, or <see langword="null"/> when it is not stated.</param>
    /// <returns>
    /// The theme, or <see langword="null"/> for every other number: Excel then reads the workbook's theme part. 153222
    /// and 164011, which real workbooks state, are such numbers.
    /// </returns>
    internal static ResolvedTheme? OfVersion(int? version) => version switch
    {
        123820 => Office2007First.Value,
        124226 => Office2007.Value,
        153223 or 166925 => Office2013.Value,
        202300 => Office2023.Value,
        _ => null,
    };

    /// <summary>The colours in the order of <c>a:clrScheme</c>, after its <c>dk1</c> and <c>lt1</c>, which are the same in all.</summary>
    private const string Colors2007 = "1F497D EEECE1 4F81BD C0504D 9BBB59 8064A2 4BACC6 F79646 0000FF 800080";
    private const string Colors2013 = "44546A E7E6E6 4472C4 ED7D31 A5A5A5 FFC000 5B9BD5 70AD47 0563C1 954F72";
    private const string Colors2023 = "0E2841 E8E8E8 156082 E97132 196B24 0F9ED5 A02B93 4EA72E 467886 96607D";

    private static readonly string[] ColorNames =
        ["dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    private static string Theme(string colors, string major, string minor, string styles) =>
        $"""
        <a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}"><a:themeElements>
          <a:clrScheme><a:dk1><a:sysClr val="windowText"/></a:dk1><a:lt1><a:sysClr val="window"/></a:lt1>
            {string.Concat(ColorNames.Zip(colors.Split(' '), static (name, rgb) => $"<a:{name}><a:srgbClr val=\"{rgb}\"/></a:{name}>"))}
          </a:clrScheme>
          <a:fontScheme>
            <a:majorFont><a:latin typeface="{major}"/></a:majorFont><a:minorFont><a:latin typeface="{minor}"/></a:minorFont>
          </a:fontScheme>
          <a:fmtScheme>{styles}</a:fmtScheme>
        </a:themeElements></a:theme>
        """;

    private const string Styles2007First =
        """
        <a:fillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="50000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="35000"><a:schemeClr val="phClr"><a:tint val="37000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:tint val="15000"/><a:satMod val="350000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="16200000" scaled="1"/></a:gradFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:shade val="40000"/><a:satMod val="155000"/></a:schemeClr></a:gs>
              <a:gs pos="65000"><a:schemeClr val="phClr"><a:shade val="85000"/><a:satMod val="155000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="95000"/><a:satMod val="155000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="16200000" scaled="0"/></a:gradFill>
        </a:fillStyleLst>
        <a:lnStyleLst>
          <a:ln w="6350" cap="rnd" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"><a:shade val="95000"/><a:satMod val="105000"/></a:schemeClr></a:solidFill><a:prstDash val="solid"/></a:ln>
          <a:ln w="25400" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>
          <a:ln w="34925" cap="rnd" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>
        </a:lnStyleLst>
        <a:effectStyleLst>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="50800" algn="tl" rotWithShape="0"><a:srgbClr val="000000"><a:alpha val="64000"/></a:srgbClr></a:outerShdw></a:effectLst>
              </a:effectStyle>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="39000" dist="25400" dir="5400000"><a:srgbClr val="000000"><a:alpha val="35000"/></a:srgbClr></a:outerShdw></a:effectLst>
              </a:effectStyle>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="39000" dist="25400" dir="5400000"><a:srgbClr val="000000"><a:alpha val="35000"/></a:srgbClr></a:outerShdw></a:effectLst>
              <a:scene3d><a:camera prst="orthographicFront" fov="0"><a:rot lat="0" lon="0" rev="0"/></a:camera><a:lightRig rig="threePt" dir="t"><a:rot lat="0" lon="0" rev="0"/></a:lightRig></a:scene3d>
              <a:sp3d prstMaterial="matte"><a:bevelT h="22225"/></a:sp3d></a:effectStyle>
        </a:effectStyleLst>
        <a:bgFillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:shade val="50000"/><a:satMod val="155000"/></a:schemeClr></a:gs>
              <a:gs pos="35000"><a:schemeClr val="phClr"><a:shade val="75000"/><a:satMod val="155000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:tint val="80000"/><a:satMod val="255000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="16200000" scaled="0"/></a:gradFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="80000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="30000"/><a:satMod val="200000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path></a:gradFill>
        </a:bgFillStyleLst>
        """;

    private const string Styles2007 =
        """
        <a:fillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="50000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="35000"><a:schemeClr val="phClr"><a:tint val="37000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:tint val="15000"/><a:satMod val="350000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="16200000" scaled="1"/></a:gradFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:shade val="51000"/><a:satMod val="130000"/></a:schemeClr></a:gs>
              <a:gs pos="80000"><a:schemeClr val="phClr"><a:shade val="93000"/><a:satMod val="130000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="94000"/><a:satMod val="135000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="16200000" scaled="0"/></a:gradFill>
        </a:fillStyleLst>
        <a:lnStyleLst>
          <a:ln w="9525" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"><a:shade val="95000"/><a:satMod val="105000"/></a:schemeClr></a:solidFill><a:prstDash val="solid"/></a:ln>
          <a:ln w="25400" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>
          <a:ln w="38100" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>
        </a:lnStyleLst>
        <a:effectStyleLst>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="40000" dist="20000" dir="5400000" rotWithShape="0"><a:srgbClr val="000000"><a:alpha val="38000"/></a:srgbClr></a:outerShdw></a:effectLst>
              </a:effectStyle>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="40000" dist="23000" dir="5400000" rotWithShape="0"><a:srgbClr val="000000"><a:alpha val="35000"/></a:srgbClr></a:outerShdw></a:effectLst>
              </a:effectStyle>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="40000" dist="23000" dir="5400000" rotWithShape="0"><a:srgbClr val="000000"><a:alpha val="35000"/></a:srgbClr></a:outerShdw></a:effectLst>
              <a:scene3d><a:camera prst="orthographicFront"><a:rot lat="0" lon="0" rev="0"/></a:camera><a:lightRig rig="threePt" dir="t"><a:rot lat="0" lon="0" rev="1200000"/></a:lightRig></a:scene3d>
              <a:sp3d><a:bevelT w="63500" h="25400"/></a:sp3d></a:effectStyle>
        </a:effectStyleLst>
        <a:bgFillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="40000"/><a:satMod val="350000"/></a:schemeClr></a:gs>
              <a:gs pos="40000"><a:schemeClr val="phClr"><a:tint val="45000"/><a:shade val="99000"/><a:satMod val="350000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="20000"/><a:satMod val="255000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:path path="circle"><a:fillToRect l="50000" t="-80000" r="50000" b="180000"/></a:path></a:gradFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="80000"/><a:satMod val="300000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="30000"/><a:satMod val="200000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path></a:gradFill>
        </a:bgFillStyleLst>
        """;

    /// <summary>The style lists of 2013 and 2023, which differ in how wide the three lines are.</summary>
    private static string Styles2013(int thin, int medium, int thick) =>
        $"""
        <a:fillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:lumMod val="110000"/><a:satMod val="105000"/><a:tint val="67000"/></a:schemeClr></a:gs>
              <a:gs pos="50000"><a:schemeClr val="phClr"><a:lumMod val="105000"/><a:satMod val="103000"/><a:tint val="73000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:lumMod val="105000"/><a:satMod val="109000"/><a:tint val="81000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="5400000" scaled="0"/></a:gradFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:satMod val="103000"/><a:lumMod val="102000"/><a:tint val="94000"/></a:schemeClr></a:gs>
              <a:gs pos="50000"><a:schemeClr val="phClr"><a:satMod val="110000"/><a:lumMod val="100000"/><a:shade val="100000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:lumMod val="99000"/><a:satMod val="120000"/><a:shade val="78000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="5400000" scaled="0"/></a:gradFill>
        </a:fillStyleLst>
        <a:lnStyleLst>
          {Line(thin)}
          {Line(medium)}
          {Line(thick)}
        </a:lnStyleLst>
        <a:effectStyleLst>
          <a:effectStyle><a:effectLst/></a:effectStyle>
          <a:effectStyle><a:effectLst/></a:effectStyle>
          <a:effectStyle><a:effectLst><a:outerShdw blurRad="57150" dist="19050" dir="5400000" algn="ctr" rotWithShape="0"><a:srgbClr val="000000"><a:alpha val="63000"/></a:srgbClr></a:outerShdw></a:effectLst>
              </a:effectStyle>
        </a:effectStyleLst>
        <a:bgFillStyleLst>
          <a:solidFill><a:schemeClr val="phClr"/></a:solidFill>
          <a:solidFill><a:schemeClr val="phClr"><a:tint val="95000"/><a:satMod val="170000"/></a:schemeClr></a:solidFill>
          <a:gradFill rotWithShape="1"><a:gsLst>
              <a:gs pos="0"><a:schemeClr val="phClr"><a:tint val="93000"/><a:satMod val="150000"/><a:shade val="98000"/><a:lumMod val="102000"/></a:schemeClr></a:gs>
              <a:gs pos="50000"><a:schemeClr val="phClr"><a:tint val="98000"/><a:satMod val="130000"/><a:shade val="90000"/><a:lumMod val="103000"/></a:schemeClr></a:gs>
              <a:gs pos="100000"><a:schemeClr val="phClr"><a:shade val="63000"/><a:satMod val="120000"/></a:schemeClr></a:gs>
              </a:gsLst>
              <a:lin ang="5400000" scaled="0"/></a:gradFill>
        </a:bgFillStyleLst>
        """;

    private static string Line(int width) => FormattableString.Invariant(
        $"""<a:ln w="{width}" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/><a:miter lim="800000"/></a:ln>""");
}
