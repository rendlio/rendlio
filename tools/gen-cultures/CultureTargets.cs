namespace Rendlio.Tools.GenCultures;

/// <summary>
/// FS-02 §15.4's snapshot coverage list, transcribed pair for pair and in the FS's own order.
/// </summary>
/// <remarks>
/// <para>This list is the tool's entire input: the snapshot covers exactly these 27 LCIDs and
/// nothing else, because §15.4 says so and §15 rule 3 is the documented fallback for everything
/// else. Adding a 27th culture is an FS-02 edit first, then a regeneration — never a quiet extra
/// entry here. <c>CultureTargetsTests</c> reads §15.4 out of the FS and compares it to this array,
/// so the two cannot drift.</para>
/// <para>The LCIDs come from the FS, never from <c>CultureInfo.LCID</c>. The runtime's own LCID
/// mapping is a host-dependent lookup — the exact class of thing FS-02 §1 exists to keep out of
/// the engine — and on a machine where it disagreed with §15.4 the snapshot would be keyed by the
/// host's opinion instead of by the specification.</para>
/// </remarks>
internal static class CultureTargets
{
    /// <summary>The 27 (LCID, BCP-47) pairs of FS-02 §15.4, in the order the FS prints them.</summary>
    internal static readonly CultureTarget[] All =
    [
        new(0x0409, "en-US"),
        new(0x0809, "en-GB"),
        new(0x0C09, "en-AU"),
        new(0x1009, "en-CA"),
        new(0x0407, "de-DE"),
        new(0x0807, "de-CH"),
        new(0x040C, "fr-FR"),
        new(0x100C, "fr-CH"),
        new(0x0410, "it-IT"),
        new(0x0810, "it-CH"),
        new(0x0C0A, "es-ES"),
        new(0x0416, "pt-BR"),
        new(0x0413, "nl-NL"),
        new(0x0419, "ru-RU"),
        new(0x0415, "pl-PL"),
        new(0x041D, "sv-SE"),
        new(0x0406, "da-DK"),
        new(0x0414, "nb-NO"),
        new(0x040B, "fi-FI"),
        new(0x0411, "ja-JP"),
        new(0x0412, "ko-KR"),
        new(0x0804, "zh-CN"),
        new(0x0404, "zh-TW"),
        new(0x0439, "hi-IN"),
        new(0x0401, "ar-SA"),
        new(0x041F, "tr-TR"),
        new(0x0418, "ro-RO"),
    ];

    /// <summary>The engine default (FS-02 §1, §15 rule 4): en-US, LCID <c>0x0409</c>.</summary>
    internal const string EngineDefaultTag = "en-US";
}

/// <summary>One row of FS-02 §15.4.</summary>
/// <param name="LocaleId">The LCID as §15.4 prints it, e.g. <c>0x0439</c> for hi-IN.</param>
/// <param name="Bcp47">The BCP-47 tag, e.g. <c>hi-IN</c>.</param>
internal readonly record struct CultureTarget(int LocaleId, string Bcp47);
