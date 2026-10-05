using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Model;

/// <summary>
/// One slot of a theme's <c>a:clrScheme</c>, in the theme order FS-01 §6.7.2 lists
/// (<c>dk1, lt1, dk2, lt2, accent1..accent6, hlink, folHlink</c>).
/// </summary>
/// <remarks>
/// This is the <em>theme's</em> order, which is <b>not</b> the order SpreadsheetML's
/// <c>@theme</c> attribute indexes — the two differ by the dk/lt swap of §6.7.2. Map an
/// attribute value with <see cref="ThemeColors.SlotFor(int)"/> and never by casting.
/// </remarks>
public enum ThemeColorSlot
{
    /// <summary><c>a:dk1</c> — the first dark slot. Addressed by <c>@theme="1"</c>.</summary>
    Dark1,

    /// <summary><c>a:lt1</c> — the first light slot. Addressed by <c>@theme="0"</c>.</summary>
    Light1,

    /// <summary><c>a:dk2</c> — the second dark slot. Addressed by <c>@theme="3"</c>.</summary>
    Dark2,

    /// <summary><c>a:lt2</c> — the second light slot. Addressed by <c>@theme="2"</c>.</summary>
    Light2,

    /// <summary><c>a:accent1</c>. Addressed by <c>@theme="4"</c>.</summary>
    Accent1,

    /// <summary><c>a:accent2</c>. Addressed by <c>@theme="5"</c>.</summary>
    Accent2,

    /// <summary><c>a:accent3</c>. Addressed by <c>@theme="6"</c>.</summary>
    Accent3,

    /// <summary><c>a:accent4</c>. Addressed by <c>@theme="7"</c>.</summary>
    Accent4,

    /// <summary><c>a:accent5</c>. Addressed by <c>@theme="8"</c>.</summary>
    Accent5,

    /// <summary><c>a:accent6</c>. Addressed by <c>@theme="9"</c>.</summary>
    Accent6,

    /// <summary><c>a:hlink</c> — hyperlink text. Addressed by <c>@theme="10"</c>.</summary>
    Hyperlink,

    /// <summary><c>a:folHlink</c> — followed-hyperlink text. Addressed by <c>@theme="11"</c>.</summary>
    FollowedHyperlink,
}

/// <summary>
/// What <c>xl/theme/theme1.xml</c> contributes to the model: the twelve resolved
/// <c>a:clrScheme</c> slots and the <c>a:fontScheme</c> major/minor latin typefaces
/// (FS-01 §6.7.2, §6.4).
/// </summary>
/// <remarks>
/// <para>A slot is <see langword="null"/> when the theme declares nothing for it, or declares it
/// in a form §6.7.2 gives no rule for. There is <b>no default colour scheme</b>: §6.7.2 names
/// none, so inventing one would be guessing at Excel's built-in theme. A colour that references
/// an absent slot therefore falls to §6.7's rule 5 — the context default — which is what
/// <see cref="ColorResolver"/> does, and reports.</para>
/// <para>A class rather than a record: the type is a lookup table, and a record's generated
/// equality over an <see cref="ImmutableArray{T}"/> field would compare array references while
/// reading as value equality.</para>
/// </remarks>
public sealed class ResolvedTheme
{
    /// <summary>How many slots an <c>a:clrScheme</c> declares (FS-01 §6.7.2).</summary>
    public const int SlotCount = 12;

    private readonly ImmutableArray<Rgba?> _slots;
    private readonly IReadOnlyList<Rgba?> _slotsView;

    /// <summary>Creates a resolved theme.</summary>
    /// <param name="slots">
    /// The twelve slots indexed by <see cref="ThemeColorSlot"/>, each <see langword="null"/> when
    /// the theme declares nothing usable for it.
    /// </param>
    /// <param name="majorLatinTypeface">
    /// <c>a:fontScheme/a:majorFont/a:latin/@typeface</c>, or <see langword="null"/> when absent.
    /// </param>
    /// <param name="minorLatinTypeface">
    /// <c>a:fontScheme/a:minorFont/a:latin/@typeface</c>, or <see langword="null"/> when absent.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="slots"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="slots"/> does not hold <see cref="SlotCount"/> entries.
    /// </exception>
    public ResolvedTheme(IReadOnlyList<Rgba?> slots, string? majorLatinTypeface, string? minorLatinTypeface)
    {
        ArgumentNullException.ThrowIfNull(slots);
        if (slots.Count != SlotCount)
        {
            throw new ArgumentException(
                $"A colour scheme has exactly {SlotCount} slots (FS-01 §6.7.2); got {slots.Count}.",
                nameof(slots));
        }

        _slots = [.. slots];

        // Boxed once: returning the ImmutableArray through IReadOnlyList allocates on every access.
        _slotsView = _slots;
        MajorLatinTypeface = majorLatinTypeface;
        MinorLatinTypeface = minorLatinTypeface;
    }

    /// <summary>
    /// The theme major latin typeface, or <see langword="null"/> when the part declares none. A
    /// font carrying <c>scheme/@val="major"</c> takes this typeface (§6.4).
    /// </summary>
    public string? MajorLatinTypeface { get; }

    /// <summary>
    /// The theme minor latin typeface, or <see langword="null"/> when the part declares none. A
    /// font carrying <c>scheme/@val="minor"</c> takes this typeface (§6.4).
    /// </summary>
    public string? MinorLatinTypeface { get; }

    /// <summary>The twelve slots in <see cref="ThemeColorSlot"/> order; entries may be null.</summary>
    public IReadOnlyList<Rgba?> Slots => _slotsView;

    /// <summary>One slot's colour.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>
    /// The colour, or <see langword="null"/> when the theme declares nothing usable for the slot.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slot"/> is not a declared slot.</exception>
    public Rgba? Color(ThemeColorSlot slot)
    {
        int index = (int)slot;
        if (index is < 0 or >= SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "Not a colour-scheme slot.");
        }

        return _slots[index];
    }
}

/// <summary>
/// FS-01 §6.7.2's two pinned tables: the <c>@theme</c> index → slot mapping with its dk/lt swap,
/// and the <c>a:sysClr</c> name → sRGB palette.
/// </summary>
public static class ThemeColors
{
    // The @theme → slot mapping of §6.7.2, indexed by attribute value. The swap is the whole
    // point of the table: @theme="0" is lt1 and @theme="1" is dk1, the reverse of the theme's own
    // order; 2 and 3 swap the same way; 4 upward run straight through the accents and the two
    // hyperlink slots.
    private static readonly ImmutableArray<ThemeColorSlot> IndexToSlot =
    [
        ThemeColorSlot.Light1,
        ThemeColorSlot.Dark1,
        ThemeColorSlot.Light2,
        ThemeColorSlot.Dark2,
        ThemeColorSlot.Accent1,
        ThemeColorSlot.Accent2,
        ThemeColorSlot.Accent3,
        ThemeColorSlot.Accent4,
        ThemeColorSlot.Accent5,
        ThemeColorSlot.Accent6,
        ThemeColorSlot.Hyperlink,
        ThemeColorSlot.FollowedHyperlink,
    ];

    // FS-01 §6.7.2's a:sysClr/@val table, verbatim and in its reading order.
    //
    // PINNED CONSTANTS, NOT A SYSTEM-PALETTE QUERY. Excel derives these from the host's Windows
    // theme, so the same file renders differently on a dark-themed machine — Rendlio must not
    // reproduce that, because deterministic output is normative (FS-00 §3 R4) and a renderer
    // whose colours depended on the operator's desktop theme would not be reproducible. These
    // are the Windows 11 light-theme values the FS-13 oracle rig runs. Measured on Excel
    // 16.0.20228.20190; evidence in docs/internal/oracle-probes/FS-01-open-1-6-7-9.md §4
    // (FS-01 OPEN-6, resolved).
    private static readonly ImmutableArray<KeyValuePair<string, Rgba>> SystemColorRows =
    [
        new("window", Rgba.FromRgb(0xFF_FFFFu)),
        new("windowText", Rgba.FromRgb(0x00_0000u)),
        new("btnFace", Rgba.FromRgb(0xF0_F0F0u)),
        new("btnShadow", Rgba.FromRgb(0xA0_A0A0u)),
        new("highlight", Rgba.FromRgb(0x00_78D4u)),
        new("grayText", Rgba.FromRgb(0x6D_6D6Du)),
        new("infoBk", Rgba.FromRgb(0xFF_FFE1u)),
        new("infoText", Rgba.FromRgb(0x00_0000u)),
        new("menuText", Rgba.FromRgb(0x00_0000u)),
        new("3dDkShadow", Rgba.FromRgb(0x69_6969u)),
        new("hotLight", Rgba.FromRgb(0x00_66CCu)),
        new("captionText", Rgba.FromRgb(0x00_0000u)),
        new("menuHighlight", Rgba.FromRgb(0x00_78D4u)),
        new("appWorkspace", Rgba.FromRgb(0xAB_ABABu)),
    ];

    // Ordinal: @val is an XML enumeration token (ECMA-376 ST_SystemColorVal), which is
    // case-sensitive, so "WindowText" is not "windowText" and must not resolve.
    private static readonly FrozenDictionary<string, Rgba> SystemColorsByName =
        SystemColorRows.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The colour §6.7.2 substitutes for an <c>a:sysClr/@val</c> it does not name — with
    /// <b>W2002</b>, never silently.
    /// </summary>
    public static Rgba UnknownSystemColorFallback => Rgba.Black;

    /// <summary>The §6.7.2 system-colour table in the order the FS prints it.</summary>
    public static IReadOnlyList<KeyValuePair<string, Rgba>> SystemColors => SystemColorRows;

    /// <summary>The <c>@theme</c> → slot mapping of §6.7.2, in attribute-value order.</summary>
    public static IReadOnlyList<ThemeColorSlot> ThemeIndexSlots => IndexToSlot;

    /// <summary>Maps a SpreadsheetML <c>@theme</c> attribute value to a colour-scheme slot (§6.7.2).</summary>
    /// <param name="themeIndex">The attribute value.</param>
    /// <returns>
    /// The slot, or <see langword="null"/> when the index addresses no slot — the table runs 0–11
    /// and §6.7.2 states no meaning for anything outside it (FS-01 OPEN-21).
    /// </returns>
    public static ThemeColorSlot? SlotFor(int themeIndex) =>
        themeIndex >= 0 && themeIndex < IndexToSlot.Length ? IndexToSlot[themeIndex] : null;

    /// <summary>Resolves an <c>a:sysClr/@val</c> through §6.7.2's pinned table.</summary>
    /// <param name="value">The attribute value, case-sensitive.</param>
    /// <param name="color">
    /// The colour, or <see cref="UnknownSystemColorFallback"/> when the name is not in the table.
    /// </param>
    /// <returns>
    /// Whether the name is one of the fourteen §6.7.2 names. <see langword="false"/> is the
    /// <b>W2002</b> path — including for a <c>@val</c> outside <c>ST_SystemColorVal</c> entirely,
    /// which is a deliberate deviation: Excel refuses to open such a file, and Rendlio renders it
    /// with the substitution reported.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <remarks>
    /// <c>@lastClr</c> takes no part. §6.7.2 is explicit that <c>@val</c> decides and
    /// <c>@lastClr</c> is ignored even when present and disagreeing, so this method does not
    /// accept it — a caller cannot pass it by mistake (FS-01 OPEN-6, resolved).
    /// </remarks>
    public static bool TryGetSystemColor(string value, out Rgba color)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (SystemColorsByName.TryGetValue(value, out color))
        {
            return true;
        }

        color = UnknownSystemColorFallback;
        return false;
    }
}
