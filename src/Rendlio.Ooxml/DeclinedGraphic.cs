using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The graphic of an <c>mc:Choice</c> that was not taken, for whoever reads the <c>mc:Fallback</c> beside it (FS-03 §14).
/// </summary>
/// <param name="Uri"><c>a:graphicData/@uri</c>: what kind of graphic it is.</param>
/// <param name="Name">The frame's own name.</param>
/// <param name="Hidden">Whether the frame is hidden.</param>
internal readonly record struct DeclinedGraphic(string Uri, string? Name, bool Hidden)
{
    /// <summary>The <c>@uri</c> of a slicer, and the namespace of the element that names it.</summary>
    internal const string SlicerUri = "http://schemas.microsoft.com/office/drawing/2010/slicer";

    /// <summary>The same of a timeline.</summary>
    internal const string TimelineUri = "http://schemas.microsoft.com/office/drawing/2012/timeslicer";

    /// <summary>The slicer or timeline that the graphic shows: <c>sle:slicer/@name</c> or <c>tsle:timeslicer/@name</c>.</summary>
    internal string? Shows { get; init; }

    /// <summary>That name, where the reader stands on the element that states it.</summary>
    internal static string? NameOfSlicer(XmlReader reader) => (reader.LocalName, reader.NamespaceURI) switch
    {
        ("slicer", SlicerUri) or ("timeslicer", TimelineUri) =>
            reader.GetAttribute("name") is { } name ? XStringEscapes.Decode(name) : null,
        _ => null,
    };
}
