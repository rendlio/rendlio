using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The Markup Compatibility rule of FS-01 §2.3, as a filter every SpreadsheetML part reader can
/// wrap around its reader once and then forget.
/// </summary>
/// <remarks>
/// Written as an <see cref="XmlReader"/> decorator rather than a helper each reader calls,
/// because a helper is something a reader can forget to call: an <c>mc:AlternateContent</c>
/// wrapper may appear anywhere a SpreadsheetML element may, so any reader that did not handle
/// it would silently drop the content inside it. Wrapped, the chosen branch's children arrive
/// inline at the depth they would have had if the producer had written them directly, and the
/// wrapper, the branch element and the branches not taken never reach the consumer at all.
/// </remarks>
public static class AlternateContent
{
    /// <summary>The <c>mc:AlternateContent</c> element name.</summary>
    public const string AlternateContentElement = "AlternateContent";

    /// <summary>The <c>mc:Choice</c> element name.</summary>
    public const string ChoiceElement = "Choice";

    /// <summary>The <c>mc:Fallback</c> element name.</summary>
    public const string FallbackElement = "Fallback";

    /// <summary>The <c>@Requires</c> attribute: a space-separated list of namespace prefixes.</summary>
    public const string RequiresAttribute = "Requires";

    /// <summary>The <c>mc:Ignorable</c> attribute: prefixes whose unknown content may be ignored.</summary>
    public const string IgnorableAttribute = "Ignorable";

    /// <summary>
    /// Wraps a part reader in the §2.3 filter.
    /// </summary>
    /// <param name="inner">
    /// The part's reader, from <see cref="GuardedXml.CreateReader(Stream, ResourceGovernor, string)"/>.
    /// The filter takes ownership and disposes it.
    /// </param>
    /// <param name="report">
    /// The run accumulator. W1029 (info) and an <c>F-PARSE-mc-compat</c> occurrence are both
    /// recorded here when an element has neither an understood <c>mc:Choice</c> nor an
    /// <c>mc:Fallback</c>.
    /// </param>
    /// <param name="partName">
    /// The OPC part being read. Carried because a feature occurrence needs a location
    /// (FS-09 §2) and a skipped element has no cell or sheet to name.
    /// </param>
    /// <returns>A reader in which <c>mc:AlternateContent</c> has already been resolved.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static XmlReader CreateReader(XmlReader inner, ReportBuilder report, string partName) =>
        Create(inner, report, partName);

    /// <summary>
    /// Wraps a reader in the §2.3 filter without recording anything.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The resolution is the same one <see cref="CreateReader(XmlReader, ReportBuilder, string)"/>
    /// performs — same understood set, same first-satisfiable-<c>mc:Choice</c>-then-<c>mc:Fallback</c>
    /// order, same splice depth, same <c>mc:Ignorable</c> capture. Only the record differs: no
    /// W1029 and no <c>F-PARSE-mc-compat</c> occurrence, and no <see cref="ReportBuilder"/>
    /// anywhere in the signature.
    /// </para>
    /// <para>
    /// A caller that takes this overload is a caller that has no compat report to write to. It is
    /// not a way to render a workbook more quietly: FS-00 §3 requires every deviation from
    /// faithful rendering to be a <see cref="ReportBuilder"/> entry at the moment of decision, so
    /// anything on the conversion path takes the reporting overload. What this one exists for is a
    /// measuring apparatus reading the same bytes — an out-of-band probe that produces no compat
    /// report at all — which would otherwise have to choose between refusing every part that
    /// carries an <c>mc:AlternateContent</c> and re-implementing §2.3 beside it. A second copy of
    /// these semantics that was subtly wrong would be silently wrong, which is the same argument
    /// this type's own remarks make for being a decorator.
    /// </para>
    /// </remarks>
    /// <param name="inner">
    /// The reader to wrap, from <see cref="GuardedXml.CreateReader(Stream, ResourceGovernor, string)"/>.
    /// The filter takes ownership and disposes it.
    /// </param>
    /// <param name="onSkipped">
    /// Invoked once per <c>mc:AlternateContent</c> element that has neither an understood
    /// <c>mc:Choice</c> nor an <c>mc:Fallback</c> — the W1029 case, whose content is not read —
    /// at the same point in the read where the reporting overload records it, so the callbacks
    /// arrive in document order. Not knowing this happened is what makes a measurement quietly
    /// short, so the callback is required rather than optional; a caller that has genuinely
    /// decided to ignore dropped content passes an empty delegate and says so at that call site.
    /// An exception thrown out of it propagates through <see cref="XmlReader.Read"/>.
    /// </param>
    /// <returns>A reader in which <c>mc:AlternateContent</c> has already been resolved.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <example>
    /// <code>
    /// int unresolved = 0;
    /// using XmlReader reader = AlternateContent.CreateReader(guarded, () => unresolved++);
    /// </code>
    /// </example>
    public static XmlReader CreateReader(XmlReader inner, Action onSkipped) =>
        Create(inner, onSkipped);

    internal static AlternateContentReader Create(
        XmlReader inner,
        ReportBuilder report,
        string partName)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(partName);
        return new AlternateContentReader(inner, () => ReportSkipped(report, partName));
    }

    internal static AlternateContentReader Create(XmlReader inner, Action onSkipped)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(onSkipped);
        return new AlternateContentReader(inner, onSkipped);
    }

    /// <summary>
    /// Whether every prefix in an <c>@Requires</c> value resolves into
    /// <see cref="OoxmlNamespaces.Understood"/>.
    /// </summary>
    /// <param name="requires">The attribute value, or <see langword="null"/> when absent.</param>
    /// <param name="resolve">Resolves a prefix to a namespace URI in the current scope.</param>
    /// <returns>Whether the Choice may be taken.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolve"/> is null.</exception>
    internal static bool RequiresAreUnderstood(string? requires, Func<string, string?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);

        // ECMA-376 Part 3 makes @Requires mandatory on mc:Choice and non-empty. A Choice
        // without it states no requirement to check, so it is not "a Choice whose @Requires
        // prefixes all map into the set" and does not win — which leaves mc:Fallback, the
        // safety net the format provides for exactly this, to carry the content.
        if (string.IsNullOrWhiteSpace(requires))
        {
            return false;
        }

        foreach (string prefix in requires.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? resolved = resolve(prefix);
            if (resolved is null || !OoxmlNamespaces.Understood.Contains(resolved))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The record FS-01 §2.3 asks for when an element has neither an understood
    /// <c>mc:Choice</c> nor an <c>mc:Fallback</c>.
    /// </summary>
    private static void ReportSkipped(ReportBuilder report, string partName)
    {
        report.Warn(ParseWarnings.AlternateContentSkipped, WarningSeverity.Info, []);

        // The warning alone is not enough. Skipping the element discards content the producer
        // wrote, and FS-00 §3 requires every deviation from faithful rendering to be a
        // ReportBuilder entry at the decision point — a report whose `features` array is empty
        // tells a consumer checking feature statuses nothing at all.
        //
        // Skipped rather than Unsupported: §2.3 gives W1029 *info* severity, which FS-09 §2
        // reserves for "no fidelity impact", and FS-01 §7 pairs no-visual-impact detections
        // with `skipped` and "never escalate the exit code beyond 1". §2.3 names no status for
        // W1029 at all, so the choice is recorded as FS-01 OPEN-15 rather than assumed.
        // objectId carries the part name for the reason FS-01 OPEN-12 sets out.
        report.Add(
            Features.F_PARSE_McCompat,
            FeatureStatus.Skipped,
            ReportLocation.ForObject(null, partName),
            "AlternateContent element had no understood mc:Choice and no mc:Fallback; the "
                + "content inside it is not read.");
    }
}

/// <summary>
/// The read-loop half of FS-01 §2.3. Splices the chosen branch into the stream and hides
/// everything else about the <c>mc:AlternateContent</c> element.
/// </summary>
internal sealed class AlternateContentReader : XmlReader
{
    /// <summary>
    /// Depths of the branch elements currently spliced in, innermost last. A branch may itself
    /// contain an <c>mc:AlternateContent</c>, so this is a stack and not a flag.
    /// </summary>
    private readonly Stack<int> _branchDepths = new();

    private readonly HashSet<string> _ignorable = new(StringComparer.Ordinal);
    private readonly XmlReader _inner;

    /// <summary>
    /// What the filter does about an element it could not resolve. A delegate rather than a
    /// <see cref="ReportBuilder"/> so the read loop is the same code on both sides of
    /// <see cref="AlternateContent.CreateReader(XmlReader, Action)"/> — a caller with no compat
    /// report changes what is recorded, never how the branch is chosen.
    /// </summary>
    private readonly Action _onSkipped;

    internal AlternateContentReader(XmlReader inner, Action onSkipped)
    {
        _inner = inner;
        _onSkipped = onSkipped;
    }

    /// <summary>
    /// Namespaces the part declared ignorable, as a union over the part.
    /// </summary>
    /// <remarks>
    /// Honouring <c>mc:Ignorable</c> means not complaining about unknown content in these
    /// namespaces, and FS-01 gives no warning code for unknown markup <em>inside</em> a part —
    /// W1009 is about unknown parts — so silence is already what every reader does. The set is
    /// tracked and exposed so that stays a checkable fact rather than a coincidence, and so a
    /// future reader that does warn can consult it. Union rather than scoped-by-subtree because
    /// the only use is suppression: widening it can never turn silence into a warning.
    /// </remarks>
    internal IReadOnlyCollection<string> IgnorableNamespaces => _ignorable;

    public override XmlNodeType NodeType => _inner.NodeType;

    public override string LocalName => _inner.LocalName;

    public override string NamespaceURI => _inner.NamespaceURI;

    public override string Prefix => _inner.Prefix;

    public override string Name => _inner.Name;

    public override string Value => _inner.Value;

    /// <summary>
    /// The depth the consumer sees. Each spliced branch hides two levels — the
    /// <c>mc:AlternateContent</c> wrapper and the <c>mc:Choice</c>/<c>mc:Fallback</c> element —
    /// so subtracting them is what makes the branch's content indistinguishable from content
    /// written inline. A reader that tracks nesting by depth is why this cannot just forward.
    /// </summary>
    public override int Depth => _inner.Depth - (2 * _branchDepths.Count);

    public override string BaseURI => _inner.BaseURI;

    public override bool IsEmptyElement => _inner.IsEmptyElement;

    public override int AttributeCount => _inner.AttributeCount;

    public override bool EOF => _inner.EOF;

    public override ReadState ReadState => _inner.ReadState;

    public override XmlNameTable NameTable => _inner.NameTable;

    public override bool HasValue => _inner.HasValue;

    public override string this[int i] => _inner[i];

    public override string? this[string name] => _inner[name];

    public override string? this[string name, string? namespaceURI] => _inner[name, namespaceURI];

    public override bool Read()
    {
        while (true)
        {
            if (!_inner.Read())
            {
                return false;
            }

            if (_inner.NodeType == XmlNodeType.Element)
            {
                CaptureIgnorable();

                if (IsMarkupCompatibility(AlternateContent.AlternateContentElement))
                {
                    EnterOrSkip();
                    continue;
                }
            }

            // The chosen branch's own end tag: pop it, then discard whatever the wrapper still
            // holds (the branches not taken) up to and including its end tag.
            if (_branchDepths.Count > 0
                && _inner.NodeType == XmlNodeType.EndElement
                && _inner.Depth == _branchDepths.Peek())
            {
                int wrapperDepth = _branchDepths.Pop() - 1;
                DrainTo(wrapperDepth);
                continue;
            }

            return true;
        }
    }

    public override string? GetAttribute(string name) => _inner.GetAttribute(name);

    public override string? GetAttribute(string name, string? namespaceURI) =>
        _inner.GetAttribute(name, namespaceURI);

    public override string GetAttribute(int i) => _inner.GetAttribute(i);

    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);

    public override bool MoveToAttribute(string name, string? ns) => _inner.MoveToAttribute(name, ns);

    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();

    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();

    public override bool MoveToElement() => _inner.MoveToElement();

    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();

    public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);

    public override void ResolveEntity() => _inner.ResolveEntity();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Positioned on <c>mc:AlternateContent</c>: selects a branch and leaves the reader either
    /// on the winning branch element (pushed) or past the whole wrapper (nothing pushed).
    /// </summary>
    private void EnterOrSkip()
    {
        if (_inner.IsEmptyElement)
        {
            // <mc:AlternateContent/> — no Choice and no Fallback, which is the W1029 case with
            // nothing to skip.
            _onSkipped();
            return;
        }

        int wrapperDepth = _inner.Depth;
        while (_inner.Read())
        {
            if (_inner.NodeType == XmlNodeType.EndElement && _inner.Depth == wrapperDepth)
            {
                _onSkipped();
                return;
            }

            if (_inner.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (IsWinningBranch())
            {
                if (_inner.IsEmptyElement)
                {
                    // An empty winner contributes no content, but it is still the winner: the
                    // remaining branches must not be processed in its place.
                    DrainTo(wrapperDepth);
                    return;
                }

                _branchDepths.Push(_inner.Depth);
                return;
            }

            // A Choice whose requirements are not met, or foreign markup. Read past its
            // subtree; the loop's end-element check then sees the wrapper's own end tag.
            if (!_inner.IsEmptyElement)
            {
                DrainTo(_inner.Depth);
            }
        }

        // Unreachable for well-formed XML — an unterminated element is an XmlException from the
        // reader, not a silent EOF. Reported rather than ignored so the element is never
        // dropped without a trace.
        _onSkipped();
    }

    private bool IsWinningBranch()
    {
        if (IsMarkupCompatibility(AlternateContent.FallbackElement))
        {
            // Reached only after every preceding Choice failed: ECMA-376 Part 3 fixes the
            // content model as Choice+ then an optional Fallback, so "otherwise process
            // mc:Fallback" (§2.3) and "the Fallback is last" are the same position.
            //
            // Known limitation, deliberately not closed: a schema-invalid producer that wrote
            // the Fallback *before* a satisfiable Choice loses that Choice. §2.3 words the rule
            // position-independently, so honouring it for such markup would mean buffering the
            // Fallback subtree and reading on — which this filter cannot do and stay streaming
            // (FS-01 §3), and which the content model makes unreachable for a conforming file.
            // Pinned by AlternateContentTests.A_fallback_before_a_satisfiable_choice_still_wins
            // so the limitation is asserted rather than assumed.
            return true;
        }

        return IsMarkupCompatibility(AlternateContent.ChoiceElement)
            && AlternateContent.RequiresAreUnderstood(
                _inner.GetAttribute(AlternateContent.RequiresAttribute),
                _inner.LookupNamespace);
    }

    private bool IsMarkupCompatibility(string localName) =>
        string.Equals(_inner.LocalName, localName, StringComparison.Ordinal)
        && string.Equals(
            _inner.NamespaceURI,
            OoxmlNamespaces.MarkupCompatibility,
            StringComparison.Ordinal);

    /// <summary>Reads forward until the end tag at <paramref name="depth"/> has been consumed.</summary>
    private void DrainTo(int depth)
    {
        while (_inner.Read())
        {
            if (_inner.NodeType == XmlNodeType.EndElement && _inner.Depth == depth)
            {
                return;
            }
        }
    }

    private void CaptureIgnorable()
    {
        string? ignorable = _inner.GetAttribute(
            AlternateContent.IgnorableAttribute,
            OoxmlNamespaces.MarkupCompatibility);
        if (string.IsNullOrWhiteSpace(ignorable))
        {
            return;
        }

        foreach (string prefix in ignorable.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? resolved = _inner.LookupNamespace(prefix);
            if (resolved is not null)
            {
                _ignorable.Add(resolved);
            }
        }
    }
}
