using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the pictures of a sheet's headers and footers out of the VML part its <c>legacyDrawingHF</c> names
/// (FS-01 §4.12).
/// </summary>
/// <remarks>
/// Of that part only the shapes a <c>&amp;G</c> can stand for are read: the eighteen whose id says which
/// section of which header they belong to. A part that cannot be read costs the workbook its logo and
/// nothing else.
/// </remarks>
internal static class HeaderPictureReader
{
    private const string Vml = "urn:schemas-microsoft-com:vml";
    private const string VmlOffice = "urn:schemas-microsoft-com:office:office";

    /// <summary>The size of a shape that states none, in VML's own units: 1000 pixels of the display.</summary>
    private const double UnstatedSizePt = 1000.0 * 72.0 / 168.0;

    /// <summary>The longest side that is kept, in points: past every paper Excel prints on.</summary>
    private const double MaxSizePt = 20_000.0;

    /// <summary>A whole in VML's fractions: <c>32768f</c> is a half.</summary>
    private const double FractionUnits = 65_536.0;

    /// <summary>A whole in the thousandths of a percent the model keeps a crop and a brightness in.</summary>
    private const double Whole = 100_000.0;

    /// <summary>Half the samples' range, where Excel draws the line between black and white.</summary>
    private const int BlackAndWhiteThreshold = 50_000;

    /// <summary>The ids a picture can have, each with the section, the band and the pages it is for.</summary>
    internal static IReadOnlyList<string> Places { get; } =
    [
        .. from pages in (string[])[string.Empty, "EVEN", "FIRST"]
           from band in "HF"
           from section in "LCR"
           select string.Concat(section.ToString(), band.ToString(), pages),
    ];

    /// <summary>Reads the pictures of one worksheet's headers and footers.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 lands here.</param>
    /// <param name="worksheetPart">The name of the worksheet part.</param>
    /// <param name="relationshipId">The <c>legacyDrawingHF/@r:id</c>, or <see langword="null"/> when the sheet states none.</param>
    /// <returns>
    /// The pictures in the order of the part, one for each place at most. For a part the package does not hold or
    /// that is no XML, every place with <see cref="PictureSource.Dangling"/>: the sheet has pictures, and none can
    /// be read.
    /// </returns>
    internal static IReadOnlyList<HeaderFooterPicture> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string worksheetPart,
        string? relationshipId)
    {
        if (relationshipId is null)
        {
            return [];
        }

        if (graph.Related(worksheetPart, relationshipId) is not { Role: PartRole.VmlDrawing, Part: { } part })
        {
            return Unreadable();
        }

        try
        {
            // The graph never follows a VML part (§2.2), so its relationships are read here.
            IReadOnlyList<OpcRelationship> relationships =
                OpcPartGraph.ReadRelationships(package, governor, report, part.Name, PartRequirement.Optional);
            return PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.Optional,
                reader => Parse(reader, id => Resolve(package, part.Name, relationships, id)),
                applyMarkupCompatibility: false) ?? Unreadable();
        }
        catch (InvalidContainerException refused) when (refused.Fault.Code == ParseWarnings.MalformedRequiredPart)
        {
            // An encoding §1.4 does not honour ends the run for every other part. This one was never opened
            // before it had a logo to give, and a logo is not worth a workbook.
            report.Warn(ParseWarnings.MalformedOptionalPart, WarningSeverity.Warn, [part.Name]);
            return Unreadable();
        }
    }

    /// <summary>Reads one VML part.</summary>
    /// <param name="reader">A guarded reader at the start of the part.</param>
    /// <param name="resolve">What the part's own relationship of an id leads to.</param>
    /// <returns>The pictures, one for each place at most: the first.</returns>
    internal static IReadOnlyList<HeaderFooterPicture> Parse(
        XmlReader reader,
        Func<string, (PictureSource Source, string? PartName)> resolve)
    {
        var pictures = new List<HeaderFooterPicture>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "shape"
                && reader.NamespaceURI == Vml
                && Place(reader.GetAttribute("id")) is { } place
                && !pictures.Exists(picture => picture.Place == place))
            {
                pictures.Add(Shape(reader, place, resolve));
            }
        }

        return pictures;
    }

    private static HeaderFooterPicture Shape(
        XmlReader reader,
        string place,
        Func<string, (PictureSource Source, string? PartName)> resolve)
    {
        (double? width, double? height) = Size(reader.GetAttribute("style"));
        List<string> unread = [];
        if (IsTrue(reader.GetAttribute("stroked")))
        {
            unread.Add("v:shape/@stroked");
        }

        if (IsTrue(reader.GetAttribute("filled")))
        {
            unread.Add("v:shape/@filled");
        }

        (PictureSource Source, string? PartName) image = (PictureSource.None, null);
        PictureCrop crop = default;
        PictureRecolour? recolour = null;

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            bool seen = false;
            while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (seen || reader.NodeType != XmlNodeType.Element
                    || reader.LocalName != "imagedata" || reader.NamespaceURI != Vml)
                {
                    continue;
                }

                seen = true;
                string? id = reader.GetAttribute("relid", VmlOffice)
                    ?? reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);
                image = id is null ? image : resolve(id);
                crop = new PictureCrop(
                    Thousandths(reader.GetAttribute("cropleft")),
                    Thousandths(reader.GetAttribute("croptop")),
                    Thousandths(reader.GetAttribute("cropright")),
                    Thousandths(reader.GetAttribute("cropbottom")));
                recolour = Recolour(reader, unread);
            }
        }

        return new HeaderFooterPicture(
            place,
            width ?? UnstatedSizePt,
            height ?? UnstatedSizePt,
            image.Source,
            image.PartName,
            crop == default ? null : crop,
            unread.Count == 0 && recolour is null ? null : new PictureConstructs(unread, recolour));
    }

    /// <summary>What <c>v:imagedata</c> does to the picture's colours, as the blip effects that do the same.</summary>
    private static PictureRecolour? Recolour(XmlReader reader, List<string> unread)
    {
        PictureColourKey? key = null;
        if (reader.GetAttribute("chromakey") is { } keyed)
        {
            if (keyed.StartsWith('#') && Rgba.TryParseRgb(keyed.AsSpan(1), out Rgba from))
            {
                key = new PictureColourKey(from, new Rgba(from.Value & 0xFFFF_FF00u));
            }
            else
            {
                unread.Add("v:imagedata/@chromakey");
            }
        }

        bool twoLevels = IsTrue(reader.GetAttribute("bilevel"));
        double gain = Fraction(reader.GetAttribute("gain")) ?? 1.0;
        double black = Fraction(reader.GetAttribute("blacklevel")) ?? 0.0;
        if ((Fraction(reader.GetAttribute("gamma")) ?? 1.0) is not 1.0)
        {
            unread.Add("v:imagedata/@gamma");
        }

        // blacklevel is half of a:lum/@bright, and the gain is the slope a:lum/@contrast gives.
        gain = Math.Max(gain, 0.0);
        var luminance = new PictureLuminance(
            (int)Math.Round(Math.Clamp(black * 2.0, -1.0, 1.0) * Whole),
            (int)Math.Min(Math.Round((gain <= 1.0 ? gain - 1.0 : 1.0 - (1.0 / gain)) * Whole), Whole - 1.0));

        var recolour = new PictureRecolour(
            key,
            Greyscale: !twoLevels && IsTrue(reader.GetAttribute("grayscale")),
            twoLevels ? BlackAndWhiteThreshold : null,
            luminance == default ? null : luminance);
        return recolour == new PictureRecolour() ? null : recolour;
    }

    /// <summary>The place a shape's id names, in capitals; <see langword="null"/> for a shape no <c>&amp;G</c> stands for.</summary>
    private static string? Place(string? id)
    {
        foreach (string place in Places)
        {
            if (string.Equals(place, id, StringComparison.OrdinalIgnoreCase))
            {
                return place;
            }
        }

        return null;
    }

    private static (double? WidthPt, double? HeightPt) Size(string? style)
    {
        double? width = null;
        double? height = null;
        for (ReadOnlySpan<char> rest = style; !rest.IsEmpty;)
        {
            int end = rest.IndexOf(';');
            ReadOnlySpan<char> declaration = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            int colon = declaration.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            ReadOnlySpan<char> name = declaration[..colon].Trim();
            if (name.Equals("width", StringComparison.OrdinalIgnoreCase))
            {
                width = Points(declaration[(colon + 1)..].Trim());
            }
            else if (name.Equals("height", StringComparison.OrdinalIgnoreCase))
            {
                height = Points(declaration[(colon + 1)..].Trim());
            }
        }

        return (width, height);
    }

    /// <summary>A length in points; one without a unit is in pixels of 96 to the inch.</summary>
    private static double? Points(ReadOnlySpan<char> text)
    {
        double unit = 0.75;
        if (text.Length > 2 && char.IsAsciiLetter(text[^1]))
        {
            unit = text[^2..] switch
            {
                "pt" => 1.0,
                "px" => 0.75,
                "in" => 72.0,
                "cm" => 72.0 / 2.54,
                "mm" => 7.2 / 2.54,
                "pc" => 12.0,
                _ => double.NaN,
            };
            text = text[..^2];
        }

        return Number(text) is { } number && double.IsFinite(number * unit)
            ? Math.Clamp(number * unit, 0.0, MaxSizePt)
            : null;
    }

    /// <summary><c>16384f</c> or <c>.25</c>: a fraction, and <see langword="null"/> for anything else.</summary>
    private static double? Fraction(string? text) =>
        text is null ? null
        : text.EndsWith('f') ? Number(text.AsSpan(0, text.Length - 1)) / FractionUnits
        : Number(text);

    /// <summary>A crop in thousandths of a percent, held to ten times the picture on either side.</summary>
    private static int Thousandths(string? text) =>
        (int)Math.Round(Math.Clamp(Fraction(text) ?? 0.0, -10.0, 10.0) * Whole);

    private static double? Number(ReadOnlySpan<char> text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
            ? number
            : null;

    private static bool IsTrue(string? value) => value is "t" or "true" or "1" or "T" or "True";

    private static (PictureSource Source, string? PartName) Resolve(
        GuardedPackage package,
        string source,
        IReadOnlyList<OpcRelationship> relationships,
        string id)
    {
        foreach (OpcRelationship relationship in relationships)
        {
            if (relationship.Id == id)
            {
                return relationship.External ? (PictureSource.Linked, null)
                    : OpcRelationships.TryResolveTarget(source, relationship.Target, out string? target)
                        && package.TryGetPart(target, out OpcPart? part) ? (PictureSource.Embedded, part.Name)
                    : (PictureSource.Dangling, null);
            }
        }

        return (PictureSource.Dangling, null);
    }

    private static IReadOnlyList<HeaderFooterPicture> Unreadable() =>
        [.. Places.Select(static place => new HeaderFooterPicture(place, 0.0, 0.0, PictureSource.Dangling, null))];
}
