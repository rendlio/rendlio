using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The FS-16 §3.1 <c>options</c> object: <c>{ "pdfa": bool=false, "email": string?,
/// "marketingOptIn": bool=false, "corpusOptIn": bool=false }</c>, and nothing else.
/// </summary>
/// <remarks>
/// <para><b>Strict, in three separate ways, because §3.1 says "unknown fields rejected".</b> An
/// unmapped member is refused (<see cref="JsonUnmappedMemberHandling.Disallow"/>); property names
/// are matched case-sensitively, so <c>PDFA</c> is an unknown field rather than a lenient spelling
/// of a known one; and a member of the wrong JSON type is a parse failure rather than a coerced
/// value. All three make the same guarantee: what the caller sent is what the queue message
/// carries, or the request is refused — never something in between that the caller cannot see.</para>
/// <para><b>The defaults are §3.1's own.</b> An absent <c>options</c> field, an empty one and
/// <c>{}</c> all mean the same thing: <c>pdfa</c>, <c>marketingOptIn</c> and <c>corpusOptIn</c>
/// false, no email. <c>corpusOptIn</c> in particular is the URS COR-03/PLAY-22 checkbox and
/// defaults to <b>false</b> — a consent that defaulted to true would be no consent at all.</para>
/// <para><b>The email is validated and never logged.</b> It travels in the §4 queue message and
/// nowhere else in this service: not to a log line, not to a metric label, not into the blob's
/// metadata (FS-16 §8.2 and the lane's privacy rule).</para>
/// <para><b>The parse is identical on both POST routes; one rule after it is not.</b> §3.4 gives the
/// diagnose ladder "identical fields" and the same <c>options</c> object, and adds exactly one
/// refusal to it — see <see cref="IsAllowedIn"/>. Everything above stays mode-blind, which is what
/// makes "identical" a property of this type rather than of two call sites agreeing.</para>
/// </remarks>
internal sealed class ConversionOptions
{
    /// <summary>
    /// The longest address §3.1 accepts. 254 is the RFC 5321 maximum for a whole
    /// <c>local@domain</c> path, which is what §3.1 names.
    /// </summary>
    internal const int MaxEmailLength = 254;

    /// <summary>Everything false and no email — what an absent <c>options</c> field means.</summary>
    internal static readonly ConversionOptions Defaults = new();

    private static readonly JsonSerializerOptions ParseOptions = new(JsonSerializerDefaults.General)
    {
        // Case-SENSITIVE (the General defaults, spelled out because Web's would be the opposite):
        // with insensitive matching, `PDFA` would bind to `pdfa` and the "unknown fields rejected"
        // rule below would never see it. Two settings, one decision.
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,

        // A number where a bool belongs is a rejection, not a 1-means-true. Off is the default;
        // stated because it is part of what "strict" means here.
        NumberHandling = JsonNumberHandling.Strict,
    };

    /// <summary>Whether the caller asked for PDF/A-2b output. <see langword="false"/> by default.</summary>
    [JsonPropertyName("pdfa")]
    public bool Pdfa { get; init; }

    /// <summary>Where the result link is emailed, or <see langword="null"/>.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>Whether the caller opted in to marketing. <see langword="false"/> by default.</summary>
    [JsonPropertyName("marketingOptIn")]
    public bool MarketingOptIn { get; init; }

    /// <summary>
    /// The URS COR-03 / PLAY-22 checkbox: whether the workbook may join the compatibility corpus.
    /// <see langword="false"/> by default.
    /// </summary>
    [JsonPropertyName("corpusOptIn")]
    public bool CorpusOptIn { get; init; }

    /// <summary>
    /// Parses the <c>options</c> form field — FS-16 §3.1 step 8.
    /// </summary>
    /// <param name="json">
    /// The field's value, or <see langword="null"/> when the form did not carry one. Absent, empty
    /// and whitespace all yield <see cref="Defaults"/>: §3.1 makes the field optional, and a caller
    /// who sent nothing asked for the defaults rather than for a rejection.
    /// </param>
    /// <param name="options">The parsed options when this returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the value is not the object §3.1 specifies.</returns>
    internal static bool TryParse(string? json, out ConversionOptions options)
    {
        options = Defaults;

        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        ConversionOptions? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<ConversionOptions>(json, ParseOptions);
        }
        catch (JsonException)
        {
            // Malformed JSON, an unknown member, a wrong type, a trailing comma — every one of them
            // arrives here, and every one of them is the same 400 to the caller. The exception is
            // not logged: it carries the offending JSON, which is caller content.
            return false;
        }

        // `null` is legal JSON and deserialises to a null reference rather than to a default — the
        // field carrying the four-character literal is not the field being absent.
        if (parsed is null)
        {
            return false;
        }

        if (parsed.Email is { } email && !IsPlausibleEmail(email))
        {
            return false;
        }

        options = parsed;
        return true;
    }

    /// <summary>
    /// FS-16 §3.4's one addition to step 8: whether these options are ones the given pipeline
    /// accepts.
    /// </summary>
    /// <param name="mode">Which ladder is asking.</param>
    /// <returns>
    /// <see langword="false"/> only for a diagnose request that asked for PDF/A — which is
    /// <c>400 bad_options</c>, §3.1's own code for step 8.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mode"/> is not one of the two pipelines FS-16 defines.
    /// </exception>
    /// <remarks>
    /// <para><b><c>pdfa: false</c> is accepted, and only a <c>true</c> is refused.</b> §3.4 says
    /// "<c>options.pdfa</c> is rejected (400 <c>bad_options</c>)" without saying whether the MEMBER
    /// or the REQUEST is what is rejected. The reading here is the request: a diagnose run "is
    /// produced from structure only; no PDF, no thumbnails, no cell content is ever rendered or
    /// stored", so there is nothing for PDF/A-2b to be a conformance level OF — while a
    /// <c>pdfa: false</c> says exactly what a diagnose job does anyway. It also lets the island post
    /// one options object to both routes, which is what a single upload form on
    /// <c>rendlio.com</c> naturally serialises. Recorded as an FS-16 §3.4 <c>[OPEN]</c> in the lane
    /// README; the stricter reading is one <c>||</c> away if FS-16 answers otherwise.</para>
    /// <para><b>Separate from <see cref="TryParse"/> on purpose.</b> That method is §3.1's parse and
    /// is the same on both routes — mode-blind, so no future call site can get a DIFFERENT parse by
    /// passing a different mode. This is the one rule that is not, and it reads as one rung with it
    /// (see <c>Endpoints.UploadLadder</c> step 8), sharing its code, its message and its §9
    /// <c>reason</c> so a caller cannot tell which of the two refused.</para>
    /// <para><b>Exhaustive, and a third mode throws.</b> Written as
    /// <c>mode != Diagnose || !Pdfa</c> this would hand a future third <see cref="Jobs.JobMode"/> the
    /// PERMISSIVE arm by inheritance — in a file whose neighbour argues at length that defaulting is
    /// the leaking direction (<see cref="ConvertJobMessage"/>'s <c>Wire</c>). Two modes today, so
    /// nothing was wrong; the asymmetry was. Throwing rather than returning
    /// <see langword="false"/> for the unknown arm, because <see langword="false"/> is a
    /// CALLER-facing <c>400 bad_options</c> and a mode this service does not understand is not the
    /// caller's mistake — it would also put step 8 in front of <c>Wire</c>'s honest 500 and hide the
    /// fault behind a nonsense refusal. Same exception, same reasoning, one rung earlier.</para>
    /// </remarks>
    internal bool IsAllowedIn(Jobs.JobMode mode) => mode switch
    {
        Jobs.JobMode.Convert => true,
        Jobs.JobMode.Diagnose => !Pdfa,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "not an FS-16 pipeline"),
    };

    /// <summary>
    /// FS-16 §3.1 step 8's "≤254 chars and a basic RFC 5322 shape".
    /// </summary>
    /// <remarks>
    /// <para><b>Deliberately basic, and deliberately not a regular expression.</b> §3.1 asks for a
    /// shape check, not for RFC 5322 in full — which admits quoted local parts, comments and
    /// bracketed address literals, and which no service should be parsing to decide whether to put
    /// a string in a queue message. The rule here is the one an address has to satisfy for the
    /// mail step downstream to have anything to try: one <c>@</c>, something before it, a dotted
    /// domain after it, no whitespace or control characters anywhere.</para>
    /// <para>A hand-written scan rather than a pattern because an email regular expression is the
    /// canonical catastrophic-backtracking sink, and this one runs on an unauthenticated request
    /// before the rate limit has been repaid.</para>
    /// <para>The address is never echoed and never logged, so a rejection tells the caller only
    /// that it was rejected.</para>
    /// </remarks>
    private static bool IsPlausibleEmail(string email)
    {
        if (email.Length is 0 or > MaxEmailLength)
        {
            return false;
        }

        int at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != email.LastIndexOf('@') || at == email.Length - 1)
        {
            return false;
        }

        foreach (char character in email)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                return false;
            }
        }

        ReadOnlySpan<char> domain = email.AsSpan(at + 1);

        // A dot with a label either side. Rules out `a@b`, `a@.com`, `a@com.` and `a@b..com`,
        // which is as far as a shape check can honestly go without resolving the name.
        int dot = domain.IndexOf('.');
        return dot > 0
            && dot < domain.Length - 1
            && !domain.Contains("..", StringComparison.Ordinal)
            && domain[^1] != '.';
    }
}
