using System.Text;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The read-loop half of FS-12 §4: a delegating <see cref="XmlReader"/> that counts depth,
/// bounds string lengths, checkpoints the governor, and turns a prohibited DOCTYPE into
/// W8009. The hardening that <see cref="XmlReaderSettings"/> can express lives in
/// <see cref="GuardedXml.CreateSettings"/>; everything it cannot express lives here.
/// </summary>
internal sealed class GuardedXmlReader : XmlReader, ITextCapped
{
    private readonly XmlReader _inner;
    private readonly Stream _source;
    private readonly ResourceGovernor _governor;
    private readonly string _partName;
    private int _nodesSinceCheckpoint;

    internal GuardedXmlReader(XmlReader inner, Stream source, ResourceGovernor governor, string partName)
    {
        _inner = inner;
        _source = source;
        _governor = governor;
        _partName = partName;
    }

    /// <inheritdoc/>
    TextCap ITextCapped.Cap => Cap;

    private TextCap Cap => new(_governor.Limits.MaxStringLength, _partName);

    public override XmlNodeType NodeType => _inner.NodeType;

    public override string LocalName => _inner.LocalName;

    public override string NamespaceURI => _inner.NamespaceURI;

    public override string Prefix => _inner.Prefix;

    public override string Name => _inner.Name;

    public override string Value => _inner.Value;

    public override int Depth => _inner.Depth;

    public override string BaseURI => _inner.BaseURI;

    public override bool IsEmptyElement => _inner.IsEmptyElement;

    public override int AttributeCount => _inner.AttributeCount;

    public override bool EOF => _inner.EOF;

    public override ReadState ReadState => _inner.ReadState;

    public override XmlNameTable NameTable => _inner.NameTable;

    public override bool HasValue => _inner.HasValue;

    public override XmlSpace XmlSpace => _inner.XmlSpace;

    public override string this[int i] => _inner[i];

    public override string? this[string name] => _inner[name];

    public override string? this[string name, string? namespaceURI] => _inner[name, namespaceURI];

    public override bool Read()
    {
        bool read;
        try
        {
            read = _inner.Read();
        }
        catch (XmlException)
        {
            // DtdProcessing.Prohibit refuses the DOCTYPE, but its XmlException is not
            // distinguishable from an ordinary syntax error on the public surface — and W8009
            // (exit 3, "DTD prohibited") and FS-01's W1004 (exit 3, "malformed XML") are
            // different report entries. Classifying it needs the bytes, so the prolog is
            // scanned only here, on the error path, where the cost cannot matter.
            if (PrologDeclaresDoctype())
            {
                throw InvalidContainerException.Security(SecurityWarnings.DtdProhibited, _partName);
            }

            // Bare rethrow: FS-01 §1.4 hands this exception to W1004 reporting, and throwing
            // the caught instance by value would reset its stack trace to this frame and lose
            // the parse location that makes the report useful.
            throw;
        }

        if (!read)
        {
            return false;
        }

        // FS-12 §4.2: XmlReaderSettings has no depth limit, so the guard reads the depth the
        // reader reports at every node.
        if (_inner.Depth > _governor.Limits.MaxXmlDepth)
        {
            throw new ResourceLimitException(LimitKind.XmlDepth, _governor.Limits.MaxXmlDepth, _partName);
        }

        CheckStringLengths();

        if (++_nodesSinceCheckpoint >= ResourceGovernor.XmlNodeCheckpointInterval)
        {
            _nodesSinceCheckpoint = 0;
            _governor.Checkpoint(PipelineStage.Parse);
        }

        return true;
    }

    public override string? GetAttribute(string name) => _inner.GetAttribute(name);

    public override string? GetAttribute(string name, string? namespaceURI) => _inner.GetAttribute(name, namespaceURI);

    public override string GetAttribute(int i) => _inner.GetAttribute(i);

    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);

    public override bool MoveToAttribute(string name, string? ns) => _inner.MoveToAttribute(name, ns);

    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();

    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();

    public override bool MoveToElement() => _inner.MoveToElement();

    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();

    public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);

    // Unreachable by construction: DtdProcessing.Prohibit means no entity reference ever
    // surfaces, so there is nothing to resolve. Delegated rather than thrown so the wrapper
    // stays a faithful XmlReader if that ever changes.
    public override void ResolveEntity() => _inner.ResolveEntity();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // CloseInput is set, so disposing the inner reader closes the part stream too; the
            // field is kept for the prolog scan and released with it.
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private void CheckStringLengths()
    {
        TextCap cap = Cap;

        // FS-12 §4.3 bounds "any single cell string, shared-string item, or attribute value".
        // Text, CDATA and whitespace are the node types those arrive as. A string that arrives in
        // several of them is held to the same cap where it is put together (TextCap). An escape in a
        // text counts as the one character it stands for, because no node says whether its escapes
        // will be read; where they are not, the text is held to the cap as it stands (XmlText.Read).
        if (_inner.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
        {
            cap.CheckDecoded(_inner.Value);
        }

        if (_inner.NodeType != XmlNodeType.Element || _inner.AttributeCount == 0)
        {
            return;
        }

        for (int index = 0; index < _inner.AttributeCount; index++)
        {
            cap.Check(_inner.GetAttribute(index).Length);
        }
    }

    // A DOCTYPE may only appear between the XML declaration and the root element, so the scan
    // walks the prolog and stops at the first thing that is neither a declaration, a PI, nor a
    // comment. Only the encodings FS-01 §1.4 admits are decoded; on anything else the scan
    // declines to guess and the original XmlException stands.
    private bool PrologDeclaresDoctype()
    {
        if (!_source.CanSeek)
        {
            return false;
        }

        const int prologWindow = 64 * 1024;
        long resume = _source.Position;
        try
        {
            _source.Position = 0;
            byte[] buffer = new byte[(int)Math.Min(prologWindow, _source.Length)];
            int read = _source.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return ScanPrologForDoctype(Decode(buffer.AsSpan(0, read)));
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            _source.Position = resume;
        }
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            bytes = bytes[3..];
        }

        return Encoding.UTF8.GetString(bytes);
    }

    internal static bool ScanPrologForDoctype(string prolog)
    {
        int index = 0;
        while (index < prolog.Length)
        {
            if (char.IsWhiteSpace(prolog[index]))
            {
                index++;
                continue;
            }

            if (prolog[index] != '<')
            {
                return false;
            }

            if (Match(prolog, index, "<!DOCTYPE"))
            {
                return true;
            }

            int close;
            if (Match(prolog, index, "<!--"))
            {
                close = prolog.IndexOf("-->", index, StringComparison.Ordinal);
                index = close < 0 ? prolog.Length : close + 3;
                continue;
            }

            if (Match(prolog, index, "<?"))
            {
                close = prolog.IndexOf("?>", index, StringComparison.Ordinal);
                index = close < 0 ? prolog.Length : close + 2;
                continue;
            }

            // The root element: the prolog is over and no DOCTYPE was in it.
            return false;
        }

        return false;
    }

    private static bool Match(string text, int index, string token) =>
        text.AsSpan(index).StartsWith(token, StringComparison.Ordinal);
}
