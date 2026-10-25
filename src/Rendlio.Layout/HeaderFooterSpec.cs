namespace Rendlio.Layout;

/// <summary>
/// A sheet's header and footer as FS-03 §11.1 receives them: the six section strings <b>verbatim</b>
/// and the four attributes with §11.1's defaults applied (FS-03 §13, referenced from
/// <see cref="ResolvedPageSetup.Hf"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The strings are raw, and that is the whole design.</b> §11.1's tokenizer — the <c>&amp;L</c> /
/// <c>&amp;C</c> / <c>&amp;R</c> section markers, <c>&amp;&amp;</c>, the <c>&amp;"Family,Style"</c>
/// and <c>&amp;nn</c> font changes, the seven toggles, <c>&amp;K</c> colours — and §11.2's field
/// codes are not applied here, because §11.2's expansions depend on the page being emitted:
/// <c>&amp;P</c> is the logical page number, <c>&amp;N</c> the document's physical total, and §11.3
/// picks which of the six strings a given page even uses. A tokenised carrier would have to be
/// re-expanded per page anyway, so tokenising early would buy nothing and would put §11.1's grammar
/// upstream of the module that owns it.
/// </para>
/// <para>
/// What this type does add over <c>Rendlio.Model.HeaderFooter</c> — which carries the same ten facts
/// — is <em>resolution</em>, and it is exactly the resolution FS-03 owns and the model deliberately
/// declines: the model's members are nullable because "FS-03 owns the defaults, several of which are
/// not the schema's zero", and §11.4's <c>scaleWithDoc</c> and <c>alignWithMargins</c> default to
/// <b>true</b>. Every member below is non-null, so a consumer cannot tell a stated value from an
/// absent one and does not have to.
/// </para>
/// </remarks>
/// <param name="OddHeader">
/// <c>oddHeader</c>, or empty. §11.3: "Empty string = no header/footer", and per §11.3 this one
/// serves every page when <c>differentOddEven</c> is false.
/// </param>
/// <param name="OddFooter"><c>oddFooter</c>, or empty.</param>
/// <param name="EvenHeader">
/// <c>evenHeader</c>, or empty. Selected by the <b>logical</b> page number's parity, and only when
/// <paramref name="DifferentOddEven"/> is set (§11.3).
/// </param>
/// <param name="EvenFooter"><c>evenFooter</c>, or empty.</param>
/// <param name="FirstHeader">
/// <c>firstHeader</c>, or empty. Used for page 1 <em>of the sheet</em> when
/// <paramref name="DifferentFirst"/> is set (§11.3).
/// </param>
/// <param name="FirstFooter"><c>firstFooter</c>, or empty.</param>
/// <param name="DifferentFirst"><c>@differentFirst</c>; §11.1 default <see langword="false"/>.</param>
/// <param name="DifferentOddEven"><c>@differentOddEven</c>; §11.1 default <see langword="false"/>.</param>
/// <param name="ScaleWithDoc">
/// <c>@scaleWithDoc</c>; §11.1 default <see langword="true"/>. §11.4: when set, header and footer
/// font sizes are multiplied by <c>s/100</c>; when clear they are always 100%.
/// </param>
/// <param name="AlignWithMargins">
/// <c>@alignWithMargins</c>; §11.1 default <see langword="true"/>. §11.4 treats <c>false</c> the same
/// as <c>true</c> <b>provisionally</b>, with <c>W3009</c> info, until OPEN-6 measures what it really
/// means — so the value has to reach §11.4 even though it changes no geometry yet, or there is
/// nothing to raise the warning about.
/// </param>
public sealed record HeaderFooterSpec(
    string OddHeader,
    string OddFooter,
    string EvenHeader,
    string EvenFooter,
    string FirstHeader,
    string FirstFooter,
    bool DifferentFirst,
    bool DifferentOddEven,
    bool ScaleWithDoc,
    bool AlignWithMargins)
{
    /// <summary>
    /// The value for a sheet whose <c>headerFooter</c> element is absent, or present and empty: six
    /// empty sections and FS-03 §11.1's four attribute defaults.
    /// </summary>
    /// <remarks>
    /// One instance rather than a constructor call at each of §11's sites, so §11.1's
    /// <c>false, false, true, true</c> is written down once. The record is immutable and holds no
    /// collection, so sharing it is safe; a sheet that states some of the ten facts and not others
    /// takes this as its starting point with a <c>with</c> expression.
    /// </remarks>
    public static HeaderFooterSpec Defaults { get; } = new(
        OddHeader: string.Empty,
        OddFooter: string.Empty,
        EvenHeader: string.Empty,
        EvenFooter: string.Empty,
        FirstHeader: string.Empty,
        FirstFooter: string.Empty,
        DifferentFirst: false,
        DifferentOddEven: false,
        ScaleWithDoc: true,
        AlignWithMargins: true);
}
