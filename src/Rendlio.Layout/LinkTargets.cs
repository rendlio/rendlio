using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>What a link of a sheet comes to (FS-03 §15.1), before a page is asked for.</summary>
internal enum LinkVerdict
{
    /// <summary>A web or mail address the document may carry.</summary>
    Address,

    /// <summary>A place in the workbook.</summary>
    Place,

    /// <summary>An address that is neither, or that is too long for a PDF.</summary>
    NotAllowed,

    /// <summary>No target at all, or a place the workbook does not have.</summary>
    Nowhere,

    /// <summary>A <c>HYPERLINK</c> formula whose address is not worked out here.</summary>
    Unknown,

    /// <summary>A formula that could have made a link and has not: the cell shows something else.</summary>
    NoLink,
}

/// <summary>Where a link leads.</summary>
/// <param name="Verdict">Which of the members below is filled.</param>
/// <param name="Uri">For <see cref="LinkVerdict.Address"/>, the address as the document states it.</param>
/// <param name="Sheet">For <see cref="LinkVerdict.Place"/>, the sheet.</param>
/// <param name="Cell">For <see cref="LinkVerdict.Place"/>, the cell on it.</param>
internal readonly record struct LinkTarget(
    LinkVerdict Verdict,
    string? Uri = null,
    Sheet? Sheet = null,
    CellRef Cell = default);

/// <summary>
/// Reads what a hyperlink or a <c>HYPERLINK</c> formula names as its target (FS-03 §15.1): which addresses
/// are written and how they are spelled, and which cell a place in the workbook is.
/// </summary>
/// <remarks>Pure over the workbook. Nothing is looked up, opened or asked over a network.</remarks>
internal sealed class LinkTargets
{
    private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILookup<string, DefinedName> _names;

    /// <summary>Binds to one workbook.</summary>
    /// <param name="sheets">All its sheets, hidden ones too.</param>
    /// <param name="names">Its defined names.</param>
    internal LinkTargets(IReadOnlyList<Sheet> sheets, IReadOnlyList<DefinedName> names)
    {
        foreach (Sheet sheet in sheets)
        {
            _sheets.TryAdd(sheet.Name, sheet);
        }

        _names = names.ToLookup(static name => name.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The sheet of a name; Excel does not tell capital letters from small ones here.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The sheet, or <see langword="null"/>.</returns>
    internal Sheet? SheetNamed(string name) => _sheets.GetValueOrDefault(name);

    /// <summary>What a hyperlink of a sheet leads to.</summary>
    /// <param name="sheet">The sheet it is on.</param>
    /// <param name="link">The hyperlink.</param>
    /// <returns>The target.</returns>
    internal LinkTarget Of(Sheet sheet, Hyperlink link) => link switch
    {
        { ExternalUri: { } address } => Address(sheet, address, link.Location),
        { Location: { } location } => Place(sheet, location),
        _ => new LinkTarget(LinkVerdict.Nowhere),
    };

    /// <summary>What a cell with a <c>HYPERLINK</c> formula leads to.</summary>
    /// <param name="sheet">The sheet it is on.</param>
    /// <param name="formula">The formula.</param>
    /// <returns>The target.</returns>
    internal LinkTarget Of(Sheet sheet, LinkFormula formula) =>
        !LinkFormulaAddress.TryRead(formula, sheet, this, out string? address) ? new LinkTarget(LinkVerdict.Unknown)
        : address is null ? new LinkTarget(LinkVerdict.NoLink)
        : Address(sheet, address, fragment: null);

    /// <summary>A place in the workbook: a cell or a range, with or without a sheet, or a defined name.</summary>
    private LinkTarget Place(Sheet from, string location) =>
        Area(from, location) is { } area && SheetNamed(area.Sheet) is { } sheet
            ? new LinkTarget(LinkVerdict.Place, Sheet: sheet, Cell: area.Range.From)
            : new LinkTarget(LinkVerdict.Nowhere);

    /// <summary>The cells a reference means: a cell or a range, with or without a sheet, or a defined name.</summary>
    /// <param name="from">The sheet it is written on, for a reference without one and for the names of that sheet.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The first area, whose sheet may not be there; <see langword="null"/> for anything else.</returns>
    internal NameArea? Area(Sheet from, string reference)
    {
        if (DefinedNameGrammar.TryParse(reference, out IReadOnlyList<NameArea>? areas))
        {
            return areas[0];
        }

        string here = "'" + from.Name.Replace("'", "''", StringComparison.Ordinal) + "'!" + reference;
        return DefinedNameGrammar.TryParse(here, out areas) ? areas[0]
            : Named(from, reference) is { IsReferenceUnion: true } name ? name.Areas[0]
            : null;
    }

    /// <summary>The defined name that a sheet means: its own goes before one of the whole workbook.</summary>
    /// <param name="from">The sheet.</param>
    /// <param name="name">The name.</param>
    /// <returns>The defined name, or <see langword="null"/>.</returns>
    internal DefinedName? Named(Sheet from, string name) =>
        _names[name].FirstOrDefault(one => one.LocalSheetId == from.Index)
        ?? _names[name].FirstOrDefault(static one => one.LocalSheetId is null);

    /// <summary>An address, with the place behind it if the link names one.</summary>
    private LinkTarget Address(Sheet from, string address, string? fragment)
    {
        string text = address.Trim();

        // A number sign in front is how HYPERLINK writes a place in the workbook, and how programs that
        // make workbooks do in a hyperlink.
        if (text.StartsWith('#'))
        {
            return Place(from, text[1..]);
        }

        if (IrLinkUri.SchemeOf(text) is not { } scheme)
        {
            return new LinkTarget(LinkVerdict.NotAllowed);
        }

        // Excel keeps what stands behind a number sign apart, and puts it back in place of any other.
        if (fragment is not null)
        {
            int at = text.IndexOf('#', StringComparison.Ordinal);
            text = (at < 0 ? text : text[..at]) + "#" + fragment;
        }

        if (text.AsSpan(scheme.Length).Trim("/\\").IsEmpty)
        {
            return new LinkTarget(LinkVerdict.Nowhere);
        }

        string uri = Spelled(text, slashes: scheme[0] == 'h');
        return IrLinkUri.IsValid(uri)
            ? new LinkTarget(LinkVerdict.Address, uri)
            : new LinkTarget(LinkVerdict.NotAllowed);
    }

    /// <summary>
    /// An address in the characters a PDF may state it in (ISO 32000-1 §12.6.4.7): what RFC 3986 has no
    /// place for is written as its UTF-8 bytes, <c>%C3%BC</c> for ü. What is written that way already stays.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="slashes">
    /// Whether a backslash before the first question mark or number sign is meant as a slash, as every
    /// browser reads it in a web address.
    /// </param>
    /// <returns>The address in visible ASCII characters.</returns>
    private static string Spelled(string address, bool slashes)
    {
        const string plain = "-._~:/?[]@!$&'()*+,;=";

        byte[] bytes = Encoding.UTF8.GetBytes(address);
        var spelled = new StringBuilder(bytes.Length);
        bool path = slashes;
        bool fragment = false;
        for (int at = 0; at < bytes.Length; at++)
        {
            char character = (char)bytes[at];
            path &= character is not ('?' or '#');
            if (character == '\\' && path)
            {
                spelled.Append('/');
            }
            else if (char.IsAsciiLetterOrDigit(character)
                || plain.Contains(character, StringComparison.Ordinal)
                || (character == '#' && !fragment)
                || (character == '%' && at + 2 < bytes.Length && IsHex(bytes[at + 1]) && IsHex(bytes[at + 2])))
            {
                fragment |= character == '#';
                spelled.Append(character);
            }
            else
            {
                spelled.Append('%').Append(Convert.ToHexString(bytes, at, 1));
            }
        }

        return spelled.ToString();
    }

    private static bool IsHex(byte value) => char.IsAsciiHexDigit((char)value);
}
