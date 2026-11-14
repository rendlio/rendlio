using System.Globalization;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §8.1's dates: the one spelling a PDF date takes in this front, and the one instant
/// deterministic mode pins them to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing here reads a clock, and that is structural rather than careful.</b> FS-00 §3 R4 makes
/// determinism a product feature and FS-00 §9's RENDLIO002 makes <c>DateTime.Now</c> a build error
/// anywhere under <c>src/Rendlio.*</c>; FS-07 §8.6 says non-deterministic mode differs from
/// deterministic mode <em>only</em> in real UTC timestamps and a random document id, and that both
/// arrive from the boundary. So this type formats an instant it is handed and owns exactly one
/// instant of its own — <see cref="DeterministicInstant"/>, which is a constant of the spec and not
/// a reading of anything.
/// </para>
/// <para>
/// <b>Why the pinned instant is published rather than kept private.</b> Whoever builds
/// <see cref="PdfDocMeta"/> — <c>Rendlio.Engine</c>, from the CLI's <c>--deterministic</c> — needs
/// the same value the emitter writes, and FS-07 §7 row 2 requires DocInfo and XMP to agree about
/// it. A second spelling of <c>2000-01-01T00:00:00Z</c> in the caller is a second answer to one
/// question, so there is one.
/// </para>
/// <para>
/// <b>The <c>Z</c> spelling is a decision, taken here, and ADR-001 Addendum A §A.6 instruction 6 is
/// the instruction to take it.</b> FS-07 §8.1 asks for <c>D:20000101000000Z</c>; PdfSharp's
/// <c>PdfDocumentInformation.CreationDate</c> setter formats a <see cref="DateTime"/> and writes
/// <c>D:20000101000000+00'00'</c>, which denotes the same instant and is equally legal under ISO
/// 32000-1 §7.9.4. Instruction 6 offers two ways out — take the offset spelling into the clause, or
/// fix it up after the save — and forbids letting it default. <b>Neither was taken:</b> the emitter
/// writes <c>/CreationDate</c> and <c>/ModDate</c> as PDF strings itself, through
/// <c>Info.Elements</c>, so the bytes in the file are the clause's own and there is no rewrite to
/// get right. <see cref="PdfSharpEmitter"/>'s remarks record that route as measured; the assertion
/// that it survives the save is
/// <c>Fs07DeterministicEmissionTests.DocInfo_carries_FS_07_8_1s_date_spelling</c>.
/// </para>
/// </remarks>
public static class PdfDates
{
    /// <summary>
    /// FS-07 §8.1's deterministic date, in the exact byte form the clause writes it:
    /// <c>D:20000101000000Z</c>.
    /// </summary>
    /// <remarks>
    /// Held as text as well as as an instant because the clause states the text, and because a
    /// fixture asserting DocInfo has one thing to compare against. The two are tied by
    /// <c>Fs07DeterministicEmissionTests.The_pinned_instant_formats_to_the_pinned_text</c> — a
    /// constant nobody checks against its own formatter is two constants.
    /// </remarks>
    public const string DeterministicText = "D:20000101000000Z";

    /// <summary>
    /// FS-07 §8.1's deterministic instant, 2000-01-01T00:00:00Z: what <c>--deterministic</c> puts in
    /// both <see cref="PdfDocMeta.CreationDate"/> and <see cref="PdfDocMeta.ModDate"/>.
    /// </summary>
    public static DateTimeOffset DeterministicInstant => new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Formats one instant as an ISO 32000-1 §7.9.4 date string, in UTC with the <c>Z</c> suffix
    /// FS-07 §8.1 spells.
    /// </summary>
    /// <param name="instant">The instant. Converted to UTC first, so an offset-bearing value written by a caller in another zone still lands as the same bytes.</param>
    /// <returns>The date string, e.g. <c>D:20000101000000Z</c>.</returns>
    /// <remarks>
    /// <see cref="CultureInfo.InvariantCulture"/> is named rather than defaulted: the format string
    /// is all-numeric so no month or day name can reach it, but a calendar can — a
    /// <see cref="CultureInfo"/> whose <c>Calendar</c> is not Gregorian formats <c>yyyy</c>
    /// differently, and FS-00's repo-wide <c>InvariantGlobalization</c> is inert for a library, so
    /// this assembly can be loaded by a host that has real cultures. CA1305 makes it an error to
    /// leave it out in any case.
    /// </remarks>
    public static string Format(DateTimeOffset instant) =>
        "D:" + instant.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";
}
