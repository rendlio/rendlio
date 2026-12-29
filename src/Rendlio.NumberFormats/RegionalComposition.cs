namespace Rendlio.NumberFormats;

/// <summary>
/// A run's <see cref="RegionalProfile"/> and the FS-02 §16.3 codes composed from it — the one value
/// that travels from the host into id → code resolution.
/// </summary>
/// <remarks>
/// <para><b>Composed once, by the host, and carried.</b> Id → code resolution runs once per
/// referenced id at the style read and again per cell in layout, and the composition is a pure
/// function of the profile, so deriving it at each call would be work with one possible answer.
/// Carrying the profile beside the codes is what lets a caller name the profile in the report
/// (<b>W2113</b>) without a second lookup, and what makes this one argument rather than two that
/// can disagree.</para>
/// <para><b>Absent is the default, everywhere.</b> Every consumer takes this as a nullable with a
/// <see langword="null"/> default: a run with no <c>--regional-profile</c> resolves exactly as it
/// did before this type existed, which is the property FS-02 §16.4 states and
/// <c>BuiltInFormatCodesTests</c> pins.</para>
/// </remarks>
/// <param name="Profile">The machine the codes were composed from.</param>
/// <param name="Codes">
/// Id → composed code, for the ten of FS-02 §16.3's thirteen ids a profile can answer. See
/// <see cref="BuiltInFormatCodes.Compose"/> for why 15–17 are not among them.
/// </param>
public sealed record RegionalComposition(RegionalProfile Profile, IReadOnlyDictionary<int, string> Codes)
{
    /// <summary>The profile's name, which is what <b>W2113</b> reports.</summary>
    public string Name => Profile.Name;

    /// <summary>
    /// The code this machine prints <c>[$-F800]</c> with — its long date — or
    /// <see langword="null"/> when the pattern has a field no format code spells (FS-02 §15 rule 2).
    /// </summary>
    public string? SystemLongDate { get; } = RegionalComposer.SystemLongDate(Profile);

    /// <summary>
    /// The code this machine prints <c>[$-F400]</c> with — its time — or <see langword="null"/>, as
    /// for <see cref="SystemLongDate"/>.
    /// </summary>
    public string? SystemTime { get; } = RegionalComposer.SystemTime(Profile);
}
