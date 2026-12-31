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
/// <para>
/// The strict format's names are told in the same place and for the same reason: a consumer is given
/// the common name of a namespace whichever of the two the part writes, and asks for an attribute by
/// the common one (<see cref="OoxmlNamespaces.Common"/>).
/// </para>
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

    /// <summary>
    /// Wraps a reader in the §2.3 filter without recording anything, describing each element it
    /// skips.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The same overload as <see cref="CreateReader(XmlReader, Action)"/> in every respect that
    /// decides a branch — a caller chooses between them by whether the bare fact of a skip is
    /// enough. It is not enough for a caller that has to say what a skip <em>cost</em>: the
    /// content inside the element is content this engine does not read, and whether skipping it
    /// leaves a measurement short depends on what the element asked for, which is not on the
    /// wrapper but on the <c>mc:Choice</c> branches inside it and on the part's
    /// <c>mc:Ignorable</c>. Neither survives the skip, and neither is reachable afterwards: the
    /// filter has already read past the branches by the time the callback fires, and it is the
    /// only thing that saw them.
    /// </para>
    /// <para>
    /// <see cref="SkippedAlternateContent"/> therefore carries what the filter saw and nothing more.
    /// It reports; it does not judge. FS-01 §2.3 states no rule about a skip whose requirements
    /// the part itself declared ignorable, so no member here says whether a skip was harmless,
    /// and a consumer that wants to treat one as harmless needs that rule written into §2.3
    /// first.
    /// </para>
    /// </remarks>
    /// <param name="inner">
    /// The reader to wrap, from <see cref="GuardedXml.CreateReader(Stream, ResourceGovernor, string)"/>.
    /// The filter takes ownership and disposes it.
    /// </param>
    /// <param name="onSkipped">
    /// Invoked once per skipped <c>mc:AlternateContent</c> element, at the same point in the read
    /// as <see cref="CreateReader(XmlReader, Action)"/>'s callback and on the same elements, with
    /// what that element required. An exception thrown out of it propagates through
    /// <see cref="XmlReader.Read"/>.
    /// </param>
    /// <returns>A reader in which <c>mc:AlternateContent</c> has already been resolved.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <example>
    /// <code>
    /// List&lt;SkippedAlternateContent&gt; skipped = [];
    /// using XmlReader reader = AlternateContent.CreateReader(guarded, skipped.Add);
    /// </code>
    /// </example>
    public static XmlReader CreateReader(XmlReader inner, Action<SkippedAlternateContent> onSkipped) =>
        Create(inner, onSkipped);

    internal static AlternateContentReader Create(
        XmlReader inner,
        ReportBuilder report,
        string partName)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(partName);

        // The description is built and discarded on this path. What that costs is two lists per
        // mc:AlternateContent the filter enters — resolved wrappers included, since which kind a
        // wrapper is is not known until its end tag — plus the record itself per W1029. Worth it:
        // the alternative is a filter that gathers on one side and not the other, which is a
        // second code path through the branch selection — the thing this type exists to not have.
        AlternateContentReader? reader = null;
        reader = new AlternateContentReader(
            inner,
            skipped =>
            {
                if (reader!.InDrawing && IsExcels(skipped))
                {
                    ReportLost(report, partName);
                }
                else
                {
                    ReportSkipped(report, partName);
                }
            });
        return reader;
    }

    internal static AlternateContentReader Create(XmlReader inner, Action onSkipped)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(onSkipped);
        return new AlternateContentReader(inner, _ => onSkipped());
    }

    internal static AlternateContentReader Create(XmlReader inner, Action<SkippedAlternateContent> onSkipped)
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

        foreach (string prefix in SplitRequires(requires))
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
    /// The prefixes an <c>@Requires</c> value names. ECMA-376 Part 3 types the attribute as a
    /// whitespace-separated list of prefixes.
    /// </summary>
    /// <param name="requires">The attribute value.</param>
    /// <returns>The prefixes, in the order the value names them.</returns>
    /// <remarks>
    /// Shared by the branch selection and by the skip description so the two can never disagree
    /// about what a value asked for — one splitting on spaces alone and the other on all
    /// whitespace would differ on exactly the tab-separated value that would then be reported as
    /// one unresolvable prefix.
    /// </remarks>
    internal static string[] SplitRequires(string requires) =>
        requires.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// The record FS-01 §2.3 asks for when an element has neither an understood
    /// <c>mc:Choice</c> nor an <c>mc:Fallback</c> with something in it.
    /// </summary>
    private static void ReportSkipped(ReportBuilder report, string partName)
    {
        // No W1029. §2.3 makes the skip an occurrence and nothing else. The warning said nothing
        // the occurrence does not — same fact, same part, no count and no location the entry
        // lacks — and a report that states one thing twice is not twice as honest. It is the
        // occurrence that is load-bearing here: FS-00 §3 requires the record at the decision
        // point, and `features[]` is where a consumer checking statuses looks. W1029 stays
        // allocated (FS-01's table) and is no longer emitted.
        //
        // Skipping the element discards content the producer wrote, so the entry is not
        // optional:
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
            "An mc:AlternateContent element had no mc:Choice that is understood here, and its mc:Fallback is "
                + "missing or empty; the content inside it is not read.");
    }

    /// <summary>
    /// Whether what a skipped element asked for is Microsoft's own, and so something Excel may know. It
    /// passes over the same element of anybody else, as this reader does.
    /// </summary>
    private static bool IsExcels(SkippedAlternateContent skipped) =>
        skipped.RequiredNamespaces.Count > 0
        && skipped.RequirementsFullyStated
        && skipped.UnresolvedPrefixes.Count == 0
        && skipped.RequiredNamespaces.All(static name =>
            name.StartsWith("http://schemas.microsoft.com/", StringComparison.Ordinal)
            || OoxmlNamespaces.Understood.Contains(name));

    /// <summary>
    /// The same in a drawing part, where the content is a shape, a drawing by hand or a newer kind of chart,
    /// and its absence is seen on the page.
    /// </summary>
    private static void ReportLost(ReportBuilder report, string partName) =>
        report.Add(
            Features.F_PARSE_McCompat,
            FeatureStatus.Unsupported,
            ReportLocation.ForObject(null, partName),
            "A drawing holds something in an mc:AlternateContent element whose mc:Choice asks for more than is "
                + "understood here, and whose mc:Fallback is missing or empty. An Excel that knows it draws it, "
                + "and it is missing from this page.");
}

/// <summary>
/// What an <c>mc:AlternateContent</c> element that FS-01 §2.3 skipped — no understood
/// <c>mc:Choice</c>, and an <c>mc:Fallback</c> that is missing or empty — asked for, as the filter read it.
/// </summary>
/// <remarks>
/// <para>
/// A description, not a verdict. §2.3 says what is skipped and gives it W1029; it says nothing
/// about whether a particular skip costs a consumer anything, so nothing here says so either. In
/// particular, "every namespace in <see cref="RequiredNamespaces"/> is in
/// <see cref="IgnorableNamespaces"/>" is a fact this record makes checkable and not a rule it
/// applies — the producer's own statement that the content may be ignored is evidence for such a
/// rule, and turning evidence into a rule is §2.3's to do.
/// </para>
/// <para>
/// <strong>Read the three requirement members together.</strong> Each alone under-describes the
/// element: a wrapper whose only branch named an undeclared prefix has an empty
/// <see cref="RequiredNamespaces"/> and required something all the same, and one holding markup
/// that is not an <c>mc:Choice</c> at all has no <c>@Requires</c> to read anywhere.
/// </para>
/// </remarks>
/// <param name="RequiredNamespaces">
/// The namespaces the skipped element's <c>mc:Choice</c> branches required — every prefix in
/// every losing <c>@Requires</c>, resolved in the scope of the branch that named it — in the
/// order they were read, without repeats. <strong>What the branches asked for, which is not the
/// same as what this engine could not give them.</strong> A branch loses when <em>any one</em> of
/// its prefixes falls outside <see cref="OoxmlNamespaces.Understood"/>, so an <c>@Requires</c>
/// naming an understood namespace beside an unknown one loses with both, and this list then holds
/// both — three of that set's five members are declared on essentially every part, so the mixed
/// value is ordinary input and not a corner. Subtracting the understood set is the consumer's to
/// do, over a set that is public and where the subtraction can be seen; doing it here would make
/// this member a reading of the skip rather than a record of it. Pinned by
/// <c>AlternateContentReportFreeTests.A_losing_branch_contributes_the_understood_namespaces_it_named_as_well</c>.
/// </param>
/// <param name="UnresolvedPrefixes">
/// Prefixes an <c>@Requires</c> named that no namespace declaration in scope binds, in the order
/// they were read, without repeats. Schema-invalid markup, kept rather than passed over because a
/// requirement that cannot be named as a namespace is still a requirement: silently omitting it
/// would present the element as having asked for less than it did.
/// </param>
/// <param name="RequirementsFullyStated">
/// Whether the two lists above are the whole of what the element asked for. False when the
/// wrapper held a child that stated no requirement to read — an <c>mc:Choice</c> with no
/// <c>@Requires</c> (FS-01 OPEN-16's shape), or a child element that is not an <c>mc:Choice</c>.
/// Both are outside ECMA-376 Part 3's <c>Choice+ Fallback?</c> content model, and both would
/// otherwise present as an element that required nothing.
/// </param>
/// <param name="IgnorableNamespaces">
/// The <c>mc:Ignorable</c> union declared on the elements the filter has surfaced up to this
/// point, ordinally ordered — the namespaces the producer declared a consumer may ignore. Not
/// every element in the part: the capture runs on the stream the consumer sees, so a declaration
/// written on a branch element itself, or inside a subtree that was skipped or drained past, is
/// not in it. A snapshot: a later declaration widens the next skip's set and never this one's.
/// </param>
public sealed record SkippedAlternateContent(
    IReadOnlyList<string> RequiredNamespaces,
    IReadOnlyList<string> UnresolvedPrefixes,
    bool RequirementsFullyStated,
    IReadOnlyList<string> IgnorableNamespaces);

/// <summary>
/// The read-loop half of FS-01 §2.3. Splices the chosen branch into the stream and hides
/// everything else about the <c>mc:AlternateContent</c> element.
/// </summary>
internal sealed class AlternateContentReader : XmlReader, ITextCapped
{
    /// <summary>
    /// The branch elements currently spliced in, innermost last: the depth of each, and for an
    /// <c>mc:Fallback</c> the graphic it stands for. A branch may itself contain an
    /// <c>mc:AlternateContent</c>, so this is a stack and not a flag.
    /// </summary>
    private readonly Stack<(int Depth, DeclinedGraphic? StandsFor)> _branches = new();

    private readonly HashSet<string> _ignorable = new(StringComparer.Ordinal);
    private readonly XmlReader _inner;

    /// <summary>
    /// What the filter does about an element it could not resolve. A delegate rather than a
    /// <see cref="ReportBuilder"/> so the read loop is the same code behind all three factories —
    /// a caller with no compat report changes what is recorded, never how the branch is chosen,
    /// and the two that want less than a <see cref="SkippedAlternateContent"/> discard it here
    /// rather than making the loop build less.
    /// </summary>
    private readonly Action<SkippedAlternateContent> _onSkipped;

    /// <summary>
    /// What is reported if the <c>mc:Fallback</c> just entered ends before it has held an element:
    /// <c>&lt;mc:Fallback&gt;&lt;/mc:Fallback&gt;</c> loses the content as <c>&lt;mc:Fallback/&gt;</c> does.
    /// </summary>
    private SkippedAlternateContent? _unlessFilled;

    /// <summary>The namespace of the part's root element; <see langword="null"/> before it is read.</summary>
    private string? _root;

    internal AlternateContentReader(XmlReader inner, Action<SkippedAlternateContent> onSkipped)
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

    /// <summary>Whether the part is the drawing of a sheet, by its root element.</summary>
    internal bool InDrawing => string.Equals(_root, OoxmlNamespaces.SpreadsheetDrawing, StringComparison.Ordinal);

    /// <summary>Whether the root is SpreadsheetML, a sheet's for one: what <see cref="RequiresVmlAlone"/> asks.</summary>
    private bool InSpreadsheet => string.Equals(_root, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);

    /// <inheritdoc/>
    TextCap ITextCapped.Cap => TextCap.Of(_inner);

    /// <summary>
    /// On an element that is itself the content of an <c>mc:Fallback</c>: the <c>a:graphicData/@uri</c> of the
    /// graphic frame that the declined <c>mc:Choice</c> holds in its place, that frame's own name and whether it
    /// is hidden, and which slicer it shows; otherwise <see langword="null"/>, and so for every element deeper
    /// in the fallback and behind it.
    /// Excel's fallback for a slicer is a text box that says what a slicer is, so whoever reads the fallback has to
    /// know what it stands for (FS-03 §14).
    /// </summary>
    internal DeclinedGraphic? Declined =>
        _branches.TryPeek(out (int Depth, DeclinedGraphic? StandsFor) branch) && _inner.Depth == branch.Depth + 1
            ? branch.StandsFor
            : null;

    public override XmlNodeType NodeType => _inner.NodeType;

    public override string LocalName => _inner.LocalName;

    /// <summary>The namespace by its common name, also where the part writes the strict one (§2.3).</summary>
    public override string NamespaceURI => OoxmlNamespaces.Common(_inner.NamespaceURI);

    public override string Prefix => _inner.Prefix;

    public override string Name => _inner.Name;

    public override string Value => _inner.Value;

    /// <summary>
    /// The depth the consumer sees. Each spliced branch hides two levels — the
    /// <c>mc:AlternateContent</c> wrapper and the <c>mc:Choice</c>/<c>mc:Fallback</c> element —
    /// so subtracting them is what makes the branch's content indistinguishable from content
    /// written inline. A reader that tracks nesting by depth is why this cannot just forward.
    /// </summary>
    public override int Depth => _inner.Depth - (2 * _branches.Count);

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

    public override string? this[string name, string? namespaceURI] => GetAttribute(name, namespaceURI);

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
                _root ??= NamespaceURI;
                _unlessFilled = null;
                CaptureIgnorable();

                if (IsMarkupCompatibility(AlternateContent.AlternateContentElement))
                {
                    EnterOrSkip();
                    continue;
                }
            }

            // The chosen branch's own end tag: pop it, then discard whatever the wrapper still
            // holds (the branches not taken) up to and including its end tag.
            if (_branches.Count > 0
                && _inner.NodeType == XmlNodeType.EndElement
                && _inner.Depth == _branches.Peek().Depth)
            {
                int wrapperDepth = _branches.Pop().Depth - 1;
                if (_unlessFilled is { } empty)
                {
                    _unlessFilled = null;
                    _onSkipped(empty);
                }

                DrainTo(wrapperDepth);
                continue;
            }

            return true;
        }
    }

    public override string? GetAttribute(string name) => _inner.GetAttribute(name);

    public override string? GetAttribute(string name, string? namespaceURI) =>
        _inner.GetAttribute(name, namespaceURI)
            ?? (StrictName(namespaceURI) is { } strict ? _inner.GetAttribute(name, strict) : null);

    public override string GetAttribute(int i) => _inner.GetAttribute(i);

    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);

    public override bool MoveToAttribute(string name, string? ns) =>
        _inner.MoveToAttribute(name, ns)
            || (StrictName(ns) is { } strict && _inner.MoveToAttribute(name, strict));

    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();

    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();

    public override bool MoveToElement() => _inner.MoveToElement();

    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();

    public override string? LookupNamespace(string prefix) =>
        _inner.LookupNamespace(prefix) is { } name ? OoxmlNamespaces.Common(name) : null;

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
        // Per-wrapper scratch, and locals rather than fields on purpose. Nesting alone does not
        // force it — a branch may hold an mc:AlternateContent of its own, but the inner one is
        // entered by a later Read() and never from inside this call. A callback that read on
        // from inside itself would re-enter, though, and a buffer on the reader would then be
        // describing the wrong element.
        List<string> required = [];
        List<string> unresolved = [];
        bool fullyStated = true;
        DeclinedGraphic? declined = null;

        if (_inner.IsEmptyElement)
        {
            // <mc:AlternateContent/> — no Choice and no Fallback, which is the W1029 case with
            // nothing to skip, and so an element that asked for nothing.
            _onSkipped(Skipped(required, unresolved, fullyStated));
            return;
        }

        int wrapperDepth = _inner.Depth;
        while (_inner.Read())
        {
            if (_inner.NodeType == XmlNodeType.EndElement && _inner.Depth == wrapperDepth)
            {
                _onSkipped(Skipped(required, unresolved, fullyStated));
                return;
            }

            if (_inner.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (IsWinningBranch())
            {
                // An empty mc:Fallback gives nothing for the content of the mc:Choice that lost, which is
                // then as lost as without one. An empty mc:Choice that won says there is nothing.
                SkippedAlternateContent? lost = IsMarkupCompatibility(AlternateContent.FallbackElement)
                    ? Skipped(required, unresolved, fullyStated)
                    : null;
                if (_inner.IsEmptyElement)
                {
                    // An empty winner contributes no content, but it is still the winner: the
                    // remaining branches must not be processed in its place.
                    if (lost is not null)
                    {
                        _onSkipped(lost);
                    }

                    DrainTo(wrapperDepth);
                    return;
                }

                _branches.Push((_inner.Depth, IsMarkupCompatibility(AlternateContent.FallbackElement) ? declined : null));
                _unlessFilled = lost;
                return;
            }

            // A Choice whose requirements are not met, or foreign markup. What it asked for is
            // read off it here, before the drain: @Requires is an attribute of this element and
            // its prefixes resolve in this element's scope, and the reader is past both a moment
            // later. Gathered on every losing branch, including in wrappers that go on to
            // resolve — where the winner returns above and the gathering is discarded with the
            // locals — because which of the two a wrapper is is not known until its end tag.
            fullyStated &= GatherRequirement(required, unresolved);

            // Read past its subtree; the loop's end-element check then sees the wrapper's own
            // end tag.
            if (!_inner.IsEmptyElement)
            {
                if (!RequiresVmlAlone())
                {
                    DeclinedGraphic? graphic = Decline(_inner.Depth);
                    declined ??= graphic;
                }
                else if (!DrainTo(_inner.Depth))
                {
                    // The empty branch for VML again, written with two tags.
                    DrainTo(wrapperDepth);
                    return;
                }
            }
        }

        // Unreachable for well-formed XML — an unterminated element is an XmlException from the
        // reader, not a silent EOF. Reported rather than ignored so the element is never
        // dropped without a trace.
        _onSkipped(Skipped(required, unresolved, fullyStated));
    }

    /// <summary>
    /// Positioned on a child of an <c>mc:AlternateContent</c> that did not win: adds what it
    /// required to <paramref name="required"/> or <paramref name="unresolved"/>.
    /// </summary>
    /// <param name="required">Resolved namespaces, appended to in document order.</param>
    /// <param name="unresolved">Prefixes that bind to nothing, appended to in document order.</param>
    /// <returns>Whether this child stated a requirement at all.</returns>
    private bool GatherRequirement(List<string> required, List<string> unresolved)
    {
        // Not an mc:Choice, so there is no @Requires anywhere on it to read. mc:Fallback is not
        // reachable here — it wins — so this is markup outside the Choice+ Fallback? content
        // model, and content whose requirement is genuinely unknown rather than empty.
        if (!IsMarkupCompatibility(AlternateContent.ChoiceElement))
        {
            return false;
        }

        string? requires = _inner.GetAttribute(AlternateContent.RequiresAttribute);
        if (string.IsNullOrWhiteSpace(requires))
        {
            return false;
        }

        foreach (string prefix in AlternateContent.SplitRequires(requires))
        {
            string? resolved = LookupNamespace(prefix);
            List<string> target = resolved is null ? unresolved : required;
            string value = resolved ?? prefix;

            // Two branches of one wrapper may require the same namespace, and a caller comparing
            // this against mc:Ignorable is asking a set question.
            if (!target.Contains(value, StringComparer.Ordinal))
            {
                target.Add(value);
            }
        }

        return true;
    }

    /// <summary>Copies the gathered facts into the record the callback is handed.</summary>
    /// <param name="required">Resolved namespaces, in document order.</param>
    /// <param name="unresolved">Prefixes that bound to nothing, in document order.</param>
    /// <param name="fullyStated">Whether every child stated a requirement.</param>
    /// <returns>The description of this skipped element.</returns>
    /// <remarks>
    /// Copies rather than hands over the lists: the caller keeps whatever it is given, and a
    /// consumer that cast one back to <see cref="List{T}"/> could otherwise edit the filter's own
    /// working state. <c>mc:Ignorable</c> is ordered because it is accumulated in a
    /// <see cref="HashSet{T}"/>, whose enumeration order is not a contract, and FS-00 §3 R4 makes
    /// determinism one.
    /// </remarks>
    private SkippedAlternateContent Skipped(
        List<string> required,
        List<string> unresolved,
        bool fullyStated) =>
        new([.. required], [.. unresolved], fullyStated, [.. _ignorable.Order(StringComparer.Ordinal)]);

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

        if (!IsMarkupCompatibility(AlternateContent.ChoiceElement))
        {
            return false;
        }

        string? requires = _inner.GetAttribute(AlternateContent.RequiresAttribute);
        return AlternateContent.RequiresAreUnderstood(requires, LookupNamespace)
            || (RequiresVmlAlone() && (_inner.IsEmptyElement || InSpreadsheet));
    }

    /// <summary>
    /// Whether this is an <c>mc:Choice</c> that asks for VML and nothing else. Excel takes such a branch
    /// when it is empty, and in a SpreadsheetML part whatever it holds (§2.3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Excel wraps two things of a strict workbook this way. In a sheet the branch holds
    /// <c>legacyDrawing</c> or <c>legacyDrawingHF</c>, the very elements a common sheet carries
    /// unwrapped, and mostly without an <c>mc:Fallback</c>: not taking it would lose the notes and the
    /// header's pictures. In a drawing the branch is <em>empty</em> and the <c>mc:Fallback</c> beside
    /// it draws the box of a note, for a program that has no VML and would show no note at all; taking
    /// the Fallback would print a box that Excel does not.
    /// </para>
    /// <para>
    /// A branch of a drawing that does hold something is the exception that was measured: there Excel
    /// itself takes the Fallback, in both forms of the format.
    /// </para>
    /// </remarks>
    private bool RequiresVmlAlone() =>
        IsMarkupCompatibility(AlternateContent.ChoiceElement)
        && _inner.GetAttribute(AlternateContent.RequiresAttribute) is { } requires
        && !string.IsNullOrWhiteSpace(requires)
        && AlternateContent.SplitRequires(requires).All(prefix =>
            string.Equals(_inner.LookupNamespace(prefix), OoxmlNamespaces.Vml, StringComparison.Ordinal));

    /// <summary>The strict name of a namespace a consumer asks for by its common one.</summary>
    private static string? StrictName(string? name) => name is null ? null : OoxmlNamespaces.Strict(name);

    private bool IsMarkupCompatibility(string localName) =>
        string.Equals(_inner.LocalName, localName, StringComparison.Ordinal)
        && string.Equals(
            _inner.NamespaceURI,
            OoxmlNamespaces.MarkupCompatibility,
            StringComparison.Ordinal);

    /// <summary>
    /// Consumes a branch that is not taken, and keeps the one thing that a later branch does not say:
    /// which graphic it would have put in its place, where its content is a graphic frame.
    /// </summary>
    private DeclinedGraphic? Decline(int depth)
    {
        DeclinedGraphic? graphic = null;
        string? name = null;
        bool hidden = false;
        bool frame = false;
        while (_inner.Read() && !(_inner.NodeType == XmlNodeType.EndElement && _inner.Depth == depth))
        {
            if (_inner.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (_inner.Depth == depth + 1)
            {
                frame = string.Equals(_inner.LocalName, "graphicFrame", StringComparison.Ordinal);
            }
            else if (string.Equals(_inner.LocalName, "cNvPr", StringComparison.Ordinal)
                && string.Equals(NamespaceURI, OoxmlNamespaces.SpreadsheetDrawing, StringComparison.Ordinal))
            {
                name ??= _inner.GetAttribute("name");
                hidden |= _inner.GetAttribute("hidden") is "1" or "true";
            }
            else if (frame
                && string.Equals(_inner.LocalName, "graphicData", StringComparison.Ordinal)
                && string.Equals(NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal)
                && _inner.GetAttribute("uri") is { } uri)
            {
                graphic ??= new DeclinedGraphic(uri, name, hidden);
            }
            else if (graphic is { Shows: null } known && DeclinedGraphic.NameOfSlicer(_inner) is { } shows)
            {
                graphic = known with { Shows = shows };
            }
        }

        return graphic;
    }

    /// <summary>
    /// Reads forward until the end tag at <paramref name="depth"/> has been consumed, and says whether
    /// an element stood before it.
    /// </summary>
    private bool DrainTo(int depth)
    {
        bool held = false;
        while (_inner.Read())
        {
            if (_inner.NodeType == XmlNodeType.EndElement && _inner.Depth == depth)
            {
                break;
            }

            held |= _inner.NodeType == XmlNodeType.Element;
        }

        return held;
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
            string? resolved = LookupNamespace(prefix);
            if (resolved is not null)
            {
                _ignorable.Add(resolved);
            }
        }
    }
}
