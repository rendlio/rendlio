using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What a class name turned out to be, once FS-01 §2.1.1's hook grammar was applied.</summary>
internal enum SvgThemeHookOutcome
{
    /// <summary>
    /// Not a hook at all — an ordinary CSS class, painted the colour the file declares, in silence.
    /// </summary>
    NotAHook,

    /// <summary>
    /// A hook this rule resolved: the workbook theme's colour replaces whatever the file declared.
    /// Status <c>rendered</c>, no entry.
    /// </summary>
    Resolved,

    /// <summary>
    /// A hook inside the grammar whose <b>slot</b> the table does not list. Measured (probe record
    /// §5.4, cell 16): Excel paints the declared value unchanged, so this is <c>rendered</c> and
    /// earns no entry.
    /// </summary>
    UnknownSlot,

    /// <summary>
    /// A hook inside the grammar carrying a transform segment this rule does not resolve —
    /// <c>satMod</c>, <c>tint</c>, <c>shade</c>, <c>alpha</c>. The declared value is painted, with
    /// <b>W4105</b> and status <c>approximated</c>, because the fallback was never read back.
    /// <b>FS-01 OPEN-40</b> carries the measurement that would settle it.
    /// </summary>
    UnresolvedTransform,
}

/// <summary>One class name's classification and, when there is one, the colour it resolved to.</summary>
/// <param name="Outcome">What the name turned out to be.</param>
/// <param name="Color">The theme colour when <paramref name="Outcome"/> is <see cref="SvgThemeHookOutcome.Resolved"/>.</param>
/// <param name="Stroke">
/// Which property the paint lands on, from the name's own <c>_(Fill|Stroke)</c> segment —
/// <see langword="true"/> for <c>_Stroke</c>. §2.1.1: that segment "names the property the paint
/// lands on and not the slot".
/// </param>
internal readonly record struct SvgThemeHookResult(SvgThemeHookOutcome Outcome, Rgba Color, bool Stroke);

/// <summary>
/// FS-01 §2.1.1's <b>MsftOfcThm rule</b> — the one row in the construct table that is not in any
/// specification, and the reason FS-01 rather than a library owns this front (ADR-020).
/// </summary>
/// <remarks>
/// <para>A class name matching
/// <c>MsftOfcThm_&lt;Slot&gt;(_&lt;transform&gt;_&lt;n&gt;)*_(Fill|Stroke)(_v2)?</c> is an Office
/// <b>theme hook</b>, not an ordinary CSS class: Excel resolves it against the workbook theme and
/// <b>ignores the value the file declares for it</b>. That is not a corner case — every one of the
/// 52 <c>class</c> attributes in the 35-workbook census names a hook, as does every one of the 20
/// class selectors in the <c>&lt;style&gt;</c> blocks, so for the common icon the colour the file
/// declares is <em>not</em> the colour Excel prints.</para>
/// <para><b>The grammar recognises more than it resolves, and that is deliberate.</b> A name
/// outside the grammar is an ordinary class and is painted as declared <em>in silence</em>; a name
/// inside it that this rule cannot resolve is painted the same colour <em>with</em> W4105. One of
/// those is a report entry and the other is the silent deviation FS-09 §3 forbids, so family
/// membership is the wider test and resolution the narrower one.</para>
/// <para><b><c>_v2</c> is a suffix of the whole name, not an infix before <c>_(Fill|Stroke)</c>,</b>
/// and it has no effect on the colour. The census is what settles the spelling: of the nine
/// distinct hook names, seven spell <c>_v2</c> last and two carry none, and <b>none</b> spells it
/// before <c>_Fill</c>. A grammar admitting <c>…_v2_Fill</c> instead would fail to recognise 11 of
/// the population's 20 selector occurrences as hooks at all.</para>
/// </remarks>
internal static class SvgThemeHook
{
    /// <summary>The prefix every hook name starts with.</summary>
    internal const string Prefix = "MsftOfcThm";

    /// <summary>
    /// The suffix that may follow <c>_(Fill|Stroke)</c>, and which the probe measured to be inert
    /// (record §5.4 reading 3: <c>MsftOfcThm_Accent1_Fill_v2</c> and <c>MsftOfcThm_Accent1_Fill</c>
    /// resolve identically).
    /// </summary>
    internal const string VersionSuffix = "v2";

    /// <summary>
    /// DrawingML's percentage scale: a <c>&lt;n&gt;</c> segment is a whole percent, and
    /// <c>ST_Percentage</c> counts thousandths of one.
    /// </summary>
    private const int PercentToDrawingMl = DrawingMlColorTransforms.PercentageScale / 100;

    /// <summary>The most digits a <c>&lt;n&gt;</c> segment may carry before it is not a percentage.</summary>
    private const int MaximumTransformDigits = 9;

    /// <summary>
    /// §2.1.1's slot table: <c>Text1</c>→<c>dk1</c>, <c>Text2</c>→<c>dk2</c>,
    /// <c>Background1</c>→<c>lt1</c>, <c>Background2</c>→<c>lt2</c>,
    /// <c>Accent1</c>…<c>Accent6</c>→<c>accent1</c>…<c>accent6</c>.
    /// </summary>
    /// <remarks>
    /// The <c>Text</c>/<c>Background</c> names are the UI's and the <c>dk</c>/<c>lt</c> ones are the
    /// theme part's, which is the same swap <c>ThemeColors.SlotFor</c> exists for on the
    /// SpreadsheetML side. Spelled out rather than computed, because the mapping is a table and not
    /// an arithmetic.
    /// </remarks>
    private static readonly (string Name, ThemeColorSlot Slot)[] Slots =
    [
        ("Text1", ThemeColorSlot.Dark1),
        ("Text2", ThemeColorSlot.Dark2),
        ("Background1", ThemeColorSlot.Light1),
        ("Background2", ThemeColorSlot.Light2),
        ("Accent1", ThemeColorSlot.Accent1),
        ("Accent2", ThemeColorSlot.Accent2),
        ("Accent3", ThemeColorSlot.Accent3),
        ("Accent4", ThemeColorSlot.Accent4),
        ("Accent5", ThemeColorSlot.Accent5),
        ("Accent6", ThemeColorSlot.Accent6),
    ];

    /// <summary>Whether <paramref name="className"/> is inside the hook grammar at all.</summary>
    /// <remarks>
    /// The wider of the two tests. A name that answers <see langword="true"/> here is a hook even
    /// when <see cref="Resolve"/> cannot produce a colour for it, which is what keeps it out of the
    /// ordinary-class row and so out of silence.
    /// </remarks>
    /// <param name="className">One <c>class</c> token.</param>
    /// <returns>Whether the name parses as a hook.</returns>
    internal static bool IsHook(string className) => TryParse(className, out _, out _, out _, out _);

    /// <summary>Classifies and, where the rule can, resolves one class name.</summary>
    /// <param name="className">One <c>class</c> token.</param>
    /// <param name="theme">The workbook theme, or <see langword="null"/> when the package has none.</param>
    /// <returns>What the name is, and the colour when there is one.</returns>
    internal static SvgThemeHookResult Resolve(string className, ResolvedTheme? theme)
    {
        ArgumentNullException.ThrowIfNull(className);

        if (!TryParse(
                className,
                out string slotName,
                out bool stroke,
                out int? luminanceModulation,
                out int? luminanceOffset))
        {
            return new SvgThemeHookResult(SvgThemeHookOutcome.NotAHook, Rgba.Black, false);
        }

        // A transform segment outside lumMod/lumOff makes TryParse answer true with a null slot
        // name: inside the grammar, outside what this rule resolves.
        if (slotName.Length == 0)
        {
            return new SvgThemeHookResult(SvgThemeHookOutcome.UnresolvedTransform, Rgba.Black, stroke);
        }

        ThemeColorSlot? slot = null;
        foreach ((string name, ThemeColorSlot candidate) in Slots)
        {
            if (name.Equals(slotName, StringComparison.Ordinal))
            {
                slot = candidate;
                break;
            }
        }

        if (slot is null)
        {
            return new SvgThemeHookResult(SvgThemeHookOutcome.UnknownSlot, Rgba.Black, stroke);
        }

        Rgba? declared = theme?.Color(slot.Value);
        if (declared is null)
        {
            // The slot is one the table lists and the theme has nothing usable for it — a package
            // with no theme part, or one whose scheme declares the slot in a form FS-01 §6.7.2 gives
            // no rule for. Nothing measured this, and the picture then paints the file's own value
            // where Excel would paint the theme's, so it takes the same graded fall-through as an
            // unresolved transform rather than the silent one an unknown SLOT was measured to take.
            return new SvgThemeHookResult(SvgThemeHookOutcome.UnresolvedTransform, Rgba.Black, stroke);
        }

        Rgba resolved = luminanceModulation is null && luminanceOffset is null
            ? declared.Value
            : DrawingMlColorTransforms.LuminanceModulation(declared.Value, luminanceModulation, luminanceOffset);

        return new SvgThemeHookResult(SvgThemeHookOutcome.Resolved, resolved, stroke);
    }

    /// <summary>
    /// Parses the grammar. The three placeholders are underscore-free runs — <c>&lt;Slot&gt;</c>
    /// and <c>&lt;transform&gt;</c> of letters and digits, <c>&lt;n&gt;</c> of digits — so the
    /// underscores are the grammar's own separators and a name splits on them without ambiguity.
    /// </summary>
    /// <param name="className">The class token.</param>
    /// <param name="slotName">
    /// The slot segment, or the <b>empty string</b> when the name is a hook this rule cannot
    /// resolve — a transform segment it does not know, or a segment value that is not a percentage.
    /// </param>
    /// <param name="stroke">Whether the trailing segment is <c>Stroke</c> rather than <c>Fill</c>.</param>
    /// <param name="luminanceModulation"><c>lumMod</c> in <c>ST_Percentage</c> thousandths, or null.</param>
    /// <param name="luminanceOffset"><c>lumOff</c> in <c>ST_Percentage</c> thousandths, or null.</param>
    /// <returns>Whether the name is inside the grammar.</returns>
    private static bool TryParse(
        string className,
        out string slotName,
        out bool stroke,
        out int? luminanceModulation,
        out int? luminanceOffset)
    {
        slotName = string.Empty;
        stroke = false;
        luminanceModulation = null;
        luminanceOffset = null;

        string[] segments = className.Split('_');

        // MsftOfcThm, the slot, and Fill|Stroke are the three the grammar always has.
        if (segments.Length < 3 || !segments[0].Equals(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        int last = segments.Length - 1;
        if (segments[last].Equals(VersionSuffix, StringComparison.Ordinal))
        {
            last--;
        }

        if (last < 2)
        {
            return false;
        }

        if (segments[last].Equals("Stroke", StringComparison.Ordinal))
        {
            stroke = true;
        }
        else if (!segments[last].Equals("Fill", StringComparison.Ordinal))
        {
            return false;
        }

        // Everything between the slot and the property segment is transform pairs.
        int transformSegments = last - 2;
        if (transformSegments % 2 != 0)
        {
            return false;
        }

        foreach (string segment in segments)
        {
            if (segment.Length == 0)
            {
                return false;
            }
        }

        string slot = segments[1];
        bool resolvable = true;

        for (int i = 2; i < last; i += 2)
        {
            string name = segments[i];
            if (!TryPercentage(segments[i + 1], out int percentage))
            {
                resolvable = false;
                continue;
            }

            // A repeated lumMod or lumOff is a shape nothing measured, and section 6.7.2's
            // L' = L*mod + off applies the pair once. Treated as unresolvable rather than composed.
            if (name.Equals("lumMod", StringComparison.Ordinal) && luminanceModulation is null)
            {
                luminanceModulation = percentage;
            }
            else if (name.Equals("lumOff", StringComparison.Ordinal) && luminanceOffset is null)
            {
                luminanceOffset = percentage;
            }
            else
            {
                resolvable = false;
            }
        }

        // Inside the grammar either way; the empty slot name is how the caller is told that the
        // second fall-through applies rather than the first.
        slotName = resolvable ? slot : string.Empty;
        return true;
    }

    private static bool TryPercentage(string segment, out int thousandthsOfPercent)
    {
        thousandthsOfPercent = 0;

        if (segment.Length is 0 or > MaximumTransformDigits)
        {
            return false;
        }

        foreach (char c in segment)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        if (!int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int percent))
        {
            return false;
        }

        // The multiply is what needs the bound, not the parse: MaximumTransformDigits admits more
        // digits than `int` survives once scaled by a thousand, so an adversarial
        // `..._lumMod_999999999_...` used to wrap to a garbage ST_Percentage in this unchecked
        // context. Nothing threw -- DrawingMlColorTransforms clamps luminance -- so the hook
        // resolved a WRONG COLOUR with no entry, which is the silent arm FS-09 section 3 forbids.
        // Refusing instead sends the slot down the fall-through the unrecognised cases already
        // take. Checked in `long` so the test itself cannot overflow.
        long scaled = (long)percent * PercentToDrawingMl;
        if (scaled > int.MaxValue)
        {
            return false;
        }

        thousandthsOfPercent = (int)scaled;
        return true;
    }
}
