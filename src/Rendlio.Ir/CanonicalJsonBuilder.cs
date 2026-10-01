using System.Globalization;
using System.Text;

namespace Rendlio.Ir;

/// <summary>
/// The canonical JSON text layout of FS-08 §6: LF line endings, two-space indent, one member or
/// element per line, <c>[]</c> / <c>{}</c> for empty containers, minimal string escaping, and
/// point values rounded to 1e-4 with negative zero normalized. Key order is the caller's
/// responsibility — this type never sorts or reorders.
/// </summary>
internal sealed class CanonicalJsonBuilder
{
    /// <summary>Decimal places kept before serialization: 1e-4 pt (FS-08 §6). Single source: <see cref="IrJson.CanonicalDecimalPlaces"/>.</summary>
    internal const int CanonicalDecimals = IrJson.CanonicalDecimalPlaces;

    private const int IndentWidth = 2;
    private const string LowerHexDigits = "0123456789abcdef";

    private readonly StringBuilder _sb = new();
    private readonly List<bool> _hasChild = [];
    private bool _valueIsNamed;

    internal void StartObject()
    {
        BeginValue();
        _sb.Append('{');
        _hasChild.Add(false);
    }

    internal void EndObject() => End('}');

    internal void StartArray()
    {
        BeginValue();
        _sb.Append('[');
        _hasChild.Add(false);
    }

    internal void EndArray() => End(']');

    internal void Name(string name)
    {
        BeginValue();
        AppendString(name);
        _sb.Append(": ");
        _valueIsNamed = true;
    }

    internal void String(string value)
    {
        BeginValue();
        AppendString(value);
    }

    internal void Null()
    {
        BeginValue();
        _sb.Append("null");
    }

    internal void Bool(bool value)
    {
        BeginValue();
        _sb.Append(value ? "true" : "false");
    }

    internal void Integer(long value)
    {
        BeginValue();
        _sb.Append(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes a point value under the FS-08 §6 rounding and negative-zero rules.</summary>
    internal void Pt(double value)
    {
        BeginValue();
        _sb.Append(FormatPt(value));
    }

    /// <summary>Rounds to 1e-4, normalizes -0 to 0 and formats shortest-round-trip (FS-08 §6).</summary>
    internal static string FormatPt(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"Cannot serialize the non-finite value {value}: IR geometry must be finite (FS-08 §7). Run IrValidator before serializing."));
        }

        double rounded = Math.Round(value, CanonicalDecimals, MidpointRounding.ToEven);

        // -0 compares equal to 0, so this single test normalizes both zeros to "0".
        return rounded == 0.0 ? "0" : rounded.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Closes the document: appends the single trailing LF required by FS-08 §6.</summary>
    internal string ToDocumentString()
    {
        if (_hasChild.Count != 0)
        {
            throw new IrFormatException("Internal error: the canonical JSON document was not closed.");
        }

        _sb.Append('\n');
        return _sb.ToString();
    }

    private void End(char close)
    {
        bool hadChild = _hasChild[^1];
        _hasChild.RemoveAt(_hasChild.Count - 1);
        if (hadChild)
        {
            AppendNewLineIndent();
        }

        _sb.Append(close);
    }

    private void BeginValue()
    {
        if (_valueIsNamed)
        {
            _valueIsNamed = false;
            return;
        }

        if (_hasChild.Count == 0)
        {
            return;
        }

        int top = _hasChild.Count - 1;
        if (_hasChild[top])
        {
            _sb.Append(',');
        }

        _hasChild[top] = true;
        AppendNewLineIndent();
    }

    private void AppendNewLineIndent() => _sb.Append('\n').Append(' ', IndentWidth * _hasChild.Count);

    /// <summary>
    /// Escapes only what JSON requires — quote, backslash and C0 controls — matching RFC 8785
    /// §3.2.2.2 so that non-ASCII text stays readable in golden diffs.
    /// </summary>
    private void AppendString(string value)
    {
        _sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    _sb.Append("\\\"");
                    break;
                case '\\':
                    _sb.Append("\\\\");
                    break;
                case '\b':
                    _sb.Append("\\b");
                    break;
                case '\f':
                    _sb.Append("\\f");
                    break;
                case '\n':
                    _sb.Append("\\n");
                    break;
                case '\r':
                    _sb.Append("\\r");
                    break;
                case '\t':
                    _sb.Append("\\t");
                    break;
                default:
                    if (c < ' ')
                    {
                        _sb.Append("\\u00")
                           .Append(LowerHexDigits[(c >> 4) & 0xF])
                           .Append(LowerHexDigits[c & 0xF]);
                    }
                    else
                    {
                        _sb.Append(c);
                    }

                    break;
            }
        }

        _sb.Append('"');
    }
}
