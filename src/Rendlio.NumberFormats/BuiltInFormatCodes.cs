using System.Collections.Frozen;

namespace Rendlio.NumberFormats;

/// <summary>
/// Which step of FS-01 §6.3's ladder answered an effective <c>numFmtId</c>, and therefore what the
/// caller owes the compat report.
/// </summary>
public enum NumberFormatOrigin
{
    /// <summary>
    /// The workbook's own <c>numFmts</c> table (§6.3 step 1). Valid per ECMA-376 even when it
    /// redefines a built-in id, and silent — no warning, no occurrence.
    /// </summary>
    Custom,

    /// <summary>
    /// One of the 36 ids FS-02 §16 pins a code for (step 2). Nothing was substituted, so this step
    /// raises nothing on its own; how the code itself renders is FS-02's to grade, not this
    /// ladder's. Thirteen of the 36 are <b>machine-composed</b> even so — see
    /// <see cref="EffectiveNumberFormat.MachineComposed"/>, which is a separate question from this
    /// one and is answered separately.
    /// </summary>
    BuiltIn,

    /// <summary>
    /// A reserved id, which §16 resolves by <b>aliasing another built-in id</b>
    /// (<see cref="BuiltInFormatCodes.ReservedAliases"/>) rather than by naming a code of its own.
    /// The caller emits <b>W2103</b> once per distinct id per conversion and records
    /// <c>F-NUM-builtin</c> as <c>approximated</c> (§16).
    /// </summary>
    Approximated,

    /// <summary>
    /// No table names the id (step 3). The caller emits FS-01's <b>W2001</b> and
    /// <see cref="BuiltInFormatCodes.General"/> applies.
    /// </summary>
    Unknown,
}

/// <summary>
/// The outcome of FS-01 §6.3's effective-id resolution for one <c>numFmtId</c>.
/// </summary>
/// <param name="Id">The <c>numFmtId</c> that was resolved.</param>
/// <param name="Code">
/// The format code to compile. Never null and never empty: every arm of the ladder ends in a code,
/// the reserved arm in the code of the id it aliases and the last in
/// <see cref="BuiltInFormatCodes.General"/>.
/// </param>
/// <param name="Origin">Which step answered, and so which report entry the caller owes.</param>
/// <param name="MachineComposed">
/// <para>True when the code above is one Excel composes from the authoring machine's regional
/// settings rather than one it holds fixed — FS-02 §16 point 4's thirteen ids, plus every reserved
/// id that aliases one of them. Measured, not suspected: varying <c>sCurrency</c>,
/// <c>sShortDate</c>, <c>sShortTime</c> and <c>sTimeFormat</c> on a live Excel moved exactly these
/// and nothing else (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §6, at build
/// 16.0.20326.20100).</para>
/// <para>Rendlio has no machine to read — FS-00 §3 R4 forbids one — so §16 pins one string per id,
/// and this flag is how that choice stops being <b>silent</b>: the caller emits <b>W2112</b> once
/// per distinct id and records <c>F-NUM-builtin</c> as <c>approximated</c>. Orthogonal to
/// <paramref name="Origin"/> on purpose. A reserved id that aliases a machine-composed one is both
/// approximated and machine-composed, and owes both warnings — they are two different facts about
/// it, and FS-02 OPEN-25 (c) says so of ids 32–35 in as many words.</para>
/// <para>Still true — and still the reason W2112 or W2113 is owed — when a
/// <see cref="RegionalProfile"/> composed the code: the id's dependence on a machine is a fact
/// about Excel, not about whether this run happened to be told what that machine was. Which of the
/// two happened is <paramref name="ComposedFrom"/>.</para>
/// </param>
/// <param name="ComposedFrom">
/// <para>The <see cref="RegionalProfile.Name"/> that composed <paramref name="Code"/>, or
/// <see langword="null"/> when FS-02 §16's pinned string stands — which is every resolution the
/// host passed no profile for, and every machine-composed id a profile cannot answer (15–17, per
/// FS-02 OPEN-27).</para>
/// <para>This is what separates the two reports §16.3 owes. Null with
/// <paramref name="MachineComposed"/> set is the pin, and the caller emits <b>W2112</b> and records
/// <c>F-NUM-builtin</c> <c>approximated</c>; non-null is a composition from a value the host
/// supplied, and the caller emits <b>W2113</b> and grades that id <c>rendered</c> — nothing was
/// approximated, the machine's own answer was used.</para>
/// </param>
public sealed record EffectiveNumberFormat(
    int Id,
    string Code,
    NumberFormatOrigin Origin,
    bool MachineComposed = false,
    string? ComposedFrom = null);

/// <summary>
/// FS-02 §16's built-in <c>numFmtId</c> table and FS-01 §6.3's effective-id ladder over it.
/// </summary>
/// <remarks>
/// <para><b>What §16 pins, and how.</b> §16 declares itself "the complete index for the id space
/// 0–58". It answers that space two ways and no third: 36 ids carry a pinned code
/// (<see cref="Pinned"/>), and every reserved id <b>aliases</b> one of them
/// (<see cref="ReservedAliases"/>) — 23–26 onto id 0, 27–31/36/50–58 onto id 14, and <b>32–35 onto
/// id 21</b>, the long-time id. The alias arm emits <b>W2103</b> once per id and reports
/// <c>approximated</c>; M5 replaces it with real CJK data.</para>
/// <para><b>The aliases are ids, not strings, because that is what was measured.</b> Excel's own
/// writer renumbers the reserved ids onto those three built-in ids when it saves a workbook that
/// uses them — a literal pin in Excel's own file format, read on an <c>en-US</c> box with no
/// language pack in play (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §4). Spelling an
/// alias as a code string would lose that: it would let id 21's code and ids 32–35's drift apart,
/// when the measurement says they are one answer reached twice.</para>
/// <para><b>Thirteen pinned codes are machine-composed</b>, and they are why
/// <see cref="EffectiveNumberFormat.MachineComposed"/> exists. See
/// <see cref="MachineComposedIds"/>.</para>
/// <para><b>Why the ladder lives in this module.</b> The rule is FS-01 §6.3's — "custom table
/// first, then the FS-02 §16 built-in table, else W2001 + General" — but its second step is this
/// section's table, and <c>Rendlio.Model</c> may not reference this leaf library (FS-00 §4). Hosting
/// it here keeps one copy of §16's code strings in the repo and lets both consumers reach it:
/// <c>Rendlio.Ooxml</c>'s style read, which is where FS-02 §5's carrier table puts the W2103 and
/// W2112 emitters ("it fires at id → code resolution, which is upstream of <c>Compile</c>"), and
/// the later layout stage that compiles the code this returns. FS-01 owns the rule; FS-02 owns the
/// table; neither gets a second copy.</para>
/// <para><b>This module still reports nothing.</b> <see cref="Resolve"/> returns
/// <see cref="NumberFormatOrigin"/> and a flag, and no <c>Rendlio.Report</c> type crosses the
/// boundary, so FS-02 §1's leaf-library contract holds — the same shape as <c>ColorResolver</c>
/// returning deviation flags for <c>ColorReader</c> to map. Both codes are deliberately absent from
/// <c>DiagnosticKind</c> (§1, §5's carrier table): they fire before any <c>CompiledFormat</c>
/// exists.</para>
/// </remarks>
public static class BuiltInFormatCodes
{
    /// <summary>
    /// Id 0's code, and the code §6.3's step 3 substitutes for an id no table names.
    /// </summary>
    public const string General = "General";

    /// <summary>
    /// Id 14's pinned code, which is what the reserved <b>date</b> ids 27–31, 36 and 50–58 alias to
    /// (<see cref="ReservedAliases"/>).
    /// </summary>
    /// <remarks>
    /// A documented fallback, not a claim about what those ids render as in any locale — and id 14
    /// is itself one of <see cref="MachineComposedIds"/>, so every id aliasing it inherits that too.
    /// The per-locale codes are FS-01 <b>OPEN-37</b>'s, which needs a rig with the language packs;
    /// §16's "M5 replaces this with real CJK data" is where that overlay lands.
    /// </remarks>
    public const string ReservedDateFallback = "m/d/yyyy";

    /// <summary>
    /// Id 21's pinned code, which is what the reserved <b>time</b> ids 32–35 alias to.
    /// </summary>
    /// <remarks>
    /// These four were the sharpest single correction RE-34's probe forced: §16 used to call the
    /// whole 27–36 block dates, and Excel's own writer files 32–35 under id 21 — a long <b>time</b>
    /// — so the old fallback printed a date for a cell Excel resolves to a time. Id 21 is
    /// machine-composed, so this string is a pinned answer to a question the machine would otherwise
    /// answer, and these four inherit that: FS-02 OPEN-25 (c) is explicit that the string may not be
    /// pinned for them as if it had been measured for them.
    /// </remarks>
    public const string ReservedTimeFallback = "h:mm:ss";

    /// <summary>
    /// The 36 ids FS-02 §16 prints a code for, transcribed verbatim from that table.
    /// </summary>
    /// <remarks>
    /// <para>Ids <b>37–40</b> carry a <c>_)</c> skip and <b>47</b> a colon, both against ECMA-376
    /// §18.8.30's rows, which is where every other string here comes from. §16 says which it pins
    /// and why: Rendlio matches Excel's print, the two spellings render differently (§17 reads a
    /// literal space as content; id 47's colon is a printed character), and the regional sweep
    /// established that neither difference is a locale variant. Both are load-bearing and must
    /// survive a reformat.</para>
    /// <para>Ids <b>41–44</b> are the accounting formats, read off a live Excel rather than
    /// transcribed — <c>OPEN-12</c>'s task named that as a sanctioned route. The strings are the
    /// probe record's §3.1 <c>Range.NumberFormat</c> column, the same column the other 32 rows were
    /// checked against; Excel's saved file (record §4) carries the same four codes in its own
    /// escaped-and-quoted spelling, <c>_("$"* \(#,##0\)…</c> where this table has
    /// <c>_($* (#,##0)…</c>, which §16.1 explains and ids <b>5–8</b> show the same way. 42 and 44
    /// embed the machine's currency symbol and are in <see cref="MachineComposedIds"/> because of
    /// it; 41 and 43 do not and are not.</para>
    /// </remarks>
    public static IReadOnlyDictionary<int, string> Pinned { get; } = new Dictionary<int, string>
    {
        [0] = General,
        [1] = "0",
        [2] = "0.00",
        [3] = "#,##0",
        [4] = "#,##0.00",
        [5] = "$#,##0_);($#,##0)",
        [6] = "$#,##0_);[Red]($#,##0)",
        [7] = "$#,##0.00_);($#,##0.00)",
        [8] = "$#,##0.00_);[Red]($#,##0.00)",
        [9] = "0%",
        [10] = "0.00%",
        [11] = "0.00E+00",
        [12] = "# ?/?",
        [13] = "# ??/??",
        [14] = ReservedDateFallback,
        [15] = "d-mmm-yy",
        [16] = "d-mmm",
        [17] = "mmm-yy",
        [18] = "h:mm AM/PM",
        [19] = "h:mm:ss AM/PM",
        [20] = "h:mm",
        [21] = ReservedTimeFallback,
        [22] = "m/d/yy h:mm",
        [37] = "#,##0_);(#,##0)",
        [38] = "#,##0_);[Red](#,##0)",
        [39] = "#,##0.00_);(#,##0.00)",
        [40] = "#,##0.00_);[Red](#,##0.00)",
        [41] = "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)",
        [42] = "_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)",
        [43] = "_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)",
        [44] = "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)",
        [45] = "mm:ss",
        [46] = "[h]:mm:ss",
        [47] = "mm:ss.0",
        [48] = "##0.0E+0",
        [49] = "@",
    }.ToFrozenDictionary();

    /// <summary>
    /// Every reserved id in §16's index space, and the <b>built-in id</b> it resolves as.
    /// </summary>
    /// <remarks>
    /// <para>23–26 → id 0, 27–31/36/50 → id 14 and 32–35 → id 21 are Excel's own writer's
    /// renumbering, read out of a saved file (probe record §4). Ids <b>51–57</b> were reached by no
    /// probe input in either direction — the sweep workbook carries 50 and 58 and nothing between —
    /// and id <b>58</b>, which it does carry, was read there as a declared <c>numFmt</c> and never as
    /// a reserved id, so the whole of 51–58 keeps §16's standing grouping with 50 until FS-01
    /// <b>OPEN-37</b>'s rig can measure it. That is a documented fallback, and the alias arm reports
    /// it as one.</para>
    /// <para>Every value here is a key of <see cref="Pinned"/>, and no key here is: an id is pinned
    /// or aliased, never both, which is what makes §16 an index rather than two overlapping tables.
    /// <c>BuiltInFormatCodesTests</c> asserts both halves of that.</para>
    /// </remarks>
    public static IReadOnlyDictionary<int, int> ReservedAliases { get; } =
        BuildReservedAliases().ToFrozenDictionary();

    /// <summary>
    /// The thirteen pinned ids whose code Excel composes from the authoring machine's regional
    /// settings, so that §16 pinning one string for them is a choice rather than a transcription.
    /// </summary>
    /// <remarks>
    /// <para>Six follow the currency symbol (5–8, 42, 44) and seven the short-date and time
    /// patterns (14–17, 20–22). Measured on the one lever that separates a locale rule from a
    /// transcription error: the probe varied those four <c>HKCU</c> settings and watched 24 ids, of
    /// which exactly these moved (probe record §6). Ids 18, 19, 37–41, 43 and 45–47 sat on the same
    /// sweep and did not move, which is why §16's disagreement with Excel over 37–40 and 47 is a
    /// transcription question and not this one.</para>
    /// <para>Membership is by <b>pinned</b> id. A reserved id inherits it through
    /// <see cref="ReservedAliases"/> instead — see <see cref="IsMachineComposed"/> — so this set
    /// stays the measurement and the inheritance stays derived from it.</para>
    /// </remarks>
    public static IReadOnlySet<int> MachineComposedIds { get; } =
        new HashSet<int> { 5, 6, 7, 8, 14, 15, 16, 17, 20, 21, 22, 42, 44 }.ToFrozenSet();

    /// <summary>
    /// Whether the code §16 resolves <paramref name="id"/> to is one Excel composes from the
    /// authoring machine's regional settings — directly, or through the id it aliases.
    /// </summary>
    /// <param name="id">
    /// A <c>numFmtId</c>. Ids outside §16's index space are never machine-composed.
    /// </param>
    /// <returns>
    /// True when the caller owes <b>W2112</b> for this id. Says nothing about whether the workbook
    /// overrode it: <see cref="Resolve"/> answers that, and a custom code is the file's own and
    /// never machine-composed.
    /// </returns>
    public static bool IsMachineComposed(int id) =>
        MachineComposedIds.Contains(id)
        || (ReservedAliases.TryGetValue(id, out int alias) && MachineComposedIds.Contains(alias));

    /// <summary>
    /// The codes a <see cref="RegionalProfile"/> answers, composed from it — FS-02 §16.3's ids, as
    /// <c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §6.1 measured them.
    /// </summary>
    /// <param name="profile">One machine's regional settings, carried as a value.</param>
    /// <returns>
    /// <para>Id → composed code, for <b>ten</b> of <see cref="MachineComposedIds"/>' thirteen: the
    /// six currency ids (5–8, 42, 44), the short date (14), the two times (20, 21) and the
    /// date-time (22).</para>
    /// <para>Ids <b>15, 16 and 17 are not in it</b>, and their absence is the point. §6.2 records
    /// that their separator moves with the regional lever <em>and</em> that "the function from
    /// settings to separator is not established by this probe" — so composing them would pin a
    /// second guess on top of §16's. They keep §16's string and keep reporting it as a pin
    /// (FS-02 OPEN-27).
    /// </para>
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A pattern on the profile carries a field §16.3's measurement does not translate — an era
    /// designator, a one- or three-character year, a time with no hour. The message names the field
    /// and the character; FS-10 §2 turns it into a usage error rather than rendering something
    /// invented.
    /// </exception>
    /// <remarks>
    /// Pure, and deliberately not cached: a run resolves one profile and the host composes it once
    /// to validate it, so a cache would hold exactly one entry for the life of a process that never
    /// asks twice.
    /// </remarks>
    public static RegionalComposition Compose(RegionalProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new RegionalComposition(profile, RegionalComposer.Compose(profile));
    }

    /// <summary>
    /// Applies FS-01 §6.3's effective-id ladder: the workbook's own <c>numFmts</c> first, then
    /// FS-02 §16's built-in table, else <see cref="General"/>.
    /// </summary>
    /// <param name="customFormats">
    /// The workbook's <c>numFmts</c> as id → code (FS-01 §6.3), or <see langword="null"/> when it
    /// declared none. A custom entry <b>wins</b> over a built-in id it collides with, silently.
    /// </param>
    /// <param name="id">The <c>numFmtId</c> a cell format names.</param>
    /// <param name="composed">
    /// <para>The run's composed codes — <see cref="Compose"/>'s output — or <see langword="null"/>
    /// when the host passed no <c>--regional-profile</c>, which is the default and reproduces this
    /// method's behaviour byte for byte.</para>
    /// <para>Composed once by the host and passed in, rather than a <see cref="RegionalProfile"/>
    /// composed per call: id → code resolution runs once per referenced id per conversion and per
    /// cell in the layout, and re-deriving thirteen strings at each of those would be work with one
    /// possible answer. It is also what keeps this module a pure function of its arguments.</para>
    /// </param>
    /// <returns>
    /// The code to compile, the step that supplied it, whether that code is machine-composed, and
    /// which of §16.3's two answers it took. Together they say what the caller owes the report;
    /// this method records nothing itself.
    /// </returns>
    public static EffectiveNumberFormat Resolve(
        IReadOnlyDictionary<int, string>? customFormats,
        int id,
        RegionalComposition? composed = null)
    {
        if (customFormats is not null && customFormats.TryGetValue(id, out string? custom))
        {
            // The file said what it wanted, so nothing was substituted and nothing was composed
            // from a machine — even on an id §16 would otherwise have answered from settings, and
            // even under a profile. §16's override sentence is over the whole section.
            return new EffectiveNumberFormat(id, custom, NumberFormatOrigin.Custom);
        }

        if (Pinned.TryGetValue(id, out string? pinned))
        {
            return Built(id, pinned, NumberFormatOrigin.BuiltIn, id, composed);
        }

        if (ReservedAliases.TryGetValue(id, out int alias))
        {
            // §16's reserved arm, composed rather than spelled: the id resolves as another built-in
            // id, and takes that id's code and its machine-dependence with it. Excel's own writer
            // does the same renumbering, which is what makes this an alias rather than a guess at a
            // string — and it is why ids 32–35 print a time. What the per-locale answer is stays
            // FS-01 OPEN-37's, and §16's "M5 replaces this with real CJK data" is where it lands.
            //
            // A profile reaches an alias through the id it aliases, for the same reason §16.2 gives
            // for everything else it inherits: "an alias is a code, not a second table", so a
            // reserved id takes the aliased id's code AND everything true of that code. It stays
            // `Approximated` regardless — the CJK data is still missing, and a profile answers a
            // different question from the one W2103 asks.
            return Built(id, Pinned[alias], NumberFormatOrigin.Approximated, alias, composed);
        }

        return new EffectiveNumberFormat(id, General, NumberFormatOrigin.Unknown);
    }

    /// <summary>
    /// One built-in arm's result: §16's pin, or the profile's composition of the id that answers it.
    /// </summary>
    /// <param name="id">The id being resolved — what the result reports itself as.</param>
    /// <param name="pinned">§16's string for <paramref name="source"/>.</param>
    /// <param name="origin">Which arm of the ladder this is.</param>
    /// <param name="source">
    /// The id the code comes from: <paramref name="id"/> itself on the pinned arm, and the aliased
    /// id on the reserved one. Both the machine-composed test and the composition lookup are over
    /// this, which is what makes a reserved id inherit them rather than re-derive them.
    /// </param>
    /// <param name="composed">The run's composition, or null when the host passed no profile.</param>
    private static EffectiveNumberFormat Built(
        int id,
        string pinned,
        NumberFormatOrigin origin,
        int source,
        RegionalComposition? composed)
    {
        bool machineComposed = MachineComposedIds.Contains(source);

        return composed is not null && composed.Codes.TryGetValue(source, out string? fromProfile)
            ? new EffectiveNumberFormat(id, fromProfile, origin, machineComposed, composed.Name)
            : new EffectiveNumberFormat(id, pinned, origin, machineComposed);
    }

    /// <summary>
    /// §16's reserved blocks, spelled as the ranges the section states them in so a reader can
    /// check this against the prose without counting keys.
    /// </summary>
    private static Dictionary<int, int> BuildReservedAliases()
    {
        var aliases = new Dictionary<int, int>();

        foreach (int id in Enumerable.Range(23, 4))
        {
            aliases[id] = 0;
        }

        foreach (int id in (int[])[.. Enumerable.Range(27, 5), 36, .. Enumerable.Range(50, 9)])
        {
            aliases[id] = 14;
        }

        foreach (int id in Enumerable.Range(32, 4))
        {
            aliases[id] = 21;
        }

        return aliases;
    }
}
