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

    /// <summary>
    /// Applies the FS-08 §6.1 rule 6 number contract: round half-to-even at 1e-4 on the binary64
    /// value, normalize <c>-0</c> to <c>0</c>, and write the shortest round-trip digits positionally
    /// — the canonical form never contains an exponent.
    /// </summary>
    internal static string FormatPt(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new IrFormatException(FormattableString.Invariant(
                $"Cannot serialize the non-finite value {value}: IR geometry must be finite (FS-08 §7). Run IrValidator before serializing."));
        }

        // Why the operand is the binary64 value, not the decimal a producer typed: Math.Round scales
        // by 10^4 in binary64, so 1.00005 (which scales to 10000.500000000002) rounds up while
        // 2.00005 (exactly 20000.5) is a true tie and goes down to even. Math.Round also leaves
        // |x| >= 1e16 untouched, which is exactly right — every double that large is already an
        // integer, hence already a multiple of 1e-4.
        double rounded = Math.Round(value, CanonicalDecimals, MidpointRounding.ToEven);

        // -0 compares equal to 0, so this single test normalizes both zeros to "0".
        if (rounded == 0.0)
        {
            return "0";
        }

        string shortest = rounded.ToString("R", CultureInfo.InvariantCulture);
        return shortest.Contains('E', StringComparison.Ordinal) ? ToPositional(shortest) : shortest;
    }

    /// <summary>
    /// Re-renders the exponential form .NET's <c>R</c> uses above 1e16 into positional notation,
    /// keeping the identical shortest-round-trip digits, so `1e17` writes as
    /// <c>100000000000000000</c> rather than <c>1E+17</c>. This is the form Rust's and Go's default
    /// float printers already produce, which is what makes the canonical bytes reproducible outside
    /// .NET (FS-08 §6.1 rule 6, URS ENG-60).
    /// </summary>
    private static string ToPositional(string shortest)
    {
        int exponentAt = shortest.IndexOf('E', StringComparison.Ordinal);
        int exponent = int.Parse(
            shortest.AsSpan(exponentAt + 1),
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture);

        ReadOnlySpan<char> mantissa = shortest.AsSpan(0, exponentAt);
        string sign = string.Empty;
        if (mantissa[0] is '-' or '+')
        {
            sign = mantissa[0] == '-' ? "-" : string.Empty;
            mantissa = mantissa[1..];
        }

        int pointAt = mantissa.IndexOf('.');
        string digits = pointAt < 0
            ? mantissa.ToString()
            : string.Concat(mantissa[..pointAt], mantissa[(pointAt + 1)..]);
        int integerLength = (pointAt < 0 ? mantissa.Length : pointAt) + exponent;

        if (integerLength >= digits.Length)
        {
            return sign + digits + new string('0', integerLength - digits.Length);
        }

        // Unreachable for a rounded value — anything under 5e-5 in magnitude has become 0 — but the
        // conversion stays total so it can never silently emit a malformed number.
        if (integerLength <= 0)
        {
            return sign + "0." + new string('0', -integerLength) + digits;
        }

        return sign + digits[..integerLength] + "." + digits[integerLength..];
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
    /// §3.2.2.2 so that non-ASCII text stays readable in golden diffs. The one addition is half a
    /// surrogate pair: UTF-8 has no bytes for it, so it is written as its escape (FS-08 §6.1 rule 3).
    /// </summary>
    private void AppendString(string value)
    {
        _sb.Append('"');
        for (int index = 0; index < value.Length; index++)
        {
            char c = value[index];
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
                        // Only C0 controls reach here, so two hex digits always suffice.
                        _sb.Append("\\u00").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                    }
                    else if (!char.IsSurrogate(c))
                    {
                        _sb.Append(c);
                    }
                    else if (char.IsSurrogatePair(value, index))
                    {
                        _sb.Append(c).Append(value[++index]);
                    }
                    else
                    {
                        _sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }

                    break;
            }
        }

        _sb.Append('"');
    }
}
