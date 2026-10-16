using System.Globalization;
using System.Text;
using Azure.Storage.Blobs.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The signature <see cref="UserDelegationSasMinter"/> builds, asserted on the URL it produces —
/// with the account's key fabricated, so the FS-16 §6 policy is checked on every build.
/// </summary>
/// <remarks>
/// <para><b>What B2-09 could only leave to staging, and what it no longer has to.</b>
/// <see cref="ArtefactSasPolicyTests"/> pins what the endpoint ASKS for; the half below it — what
/// the signer then puts in the query string — needed a storage account, because a user-delegation
/// key comes from one. It does not need a <em>real</em> key: <c>BlobsModelFactory</c> makes one,
/// and every parameter except <c>sig</c> is then exactly what a real key would have produced. So
/// read-only, one blob, https, the expiry and the wire version are all decided here, on every
/// build, and what is left for the staging leg (B2-18/B2-20) is the one thing a fabricated key
/// cannot answer: whether Azure accepts the signature.</para>
/// <para><b>Not an Azurite test, deliberately.</b> Azurite implements
/// <c>getUserDelegationKey</c> — 3.36.0's handler decodes an <c>oid</c> and a <c>tid</c> out of the
/// bearer token — but only in OAuth mode, which it serves over HTTPS against a real token. Nothing
/// here needs a service at all, so nothing here is skippable.</para>
/// </remarks>
public sealed class UserDelegationSasTests
{
    private const string Account = "placeholderstg";
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly Uri ServiceUri = new("https://" + Account + ".blob.core.windows.net");

    private static readonly DateTimeOffset ExpiresAt = new(2026, 8, 24, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_grant_is_read_only()
    {
        // sp=r, and nothing else. The results container holds every visitor's output, so a write or
        // a delete in this query string would be authority over other people's workbooks handed to
        // whoever holds the link. ArtefactGrant has no permission member, which is what makes this
        // the only value the minter CAN produce — this is that claim measured on the wire.
        Query()["sp"].ToString().ShouldBe("r");
    }

    [Fact]
    public void The_grant_names_one_blob_and_never_the_container()
    {
        // sr=b. A container-scoped SAS (sr=c) on `results` would reach every other job's output.
        Uri signed = Sign(JobBlobs.Result(JobIdentifier));

        QueryOf(signed)["sr"].ToString().ShouldBe("b");
        signed.AbsolutePath.ShouldBe("/" + JobBlobs.ResultsContainer + "/" + JobBlobs.Result(JobIdentifier));
        signed.Host.ShouldBe(Account + ".blob.core.windows.net");
    }

    [Fact]
    public void The_grant_expires_when_the_caller_said_and_carries_no_start()
    {
        // The expiry is the caller's — JobStatusResolver computes now+1h once per GET and hands the
        // same instant to every mint in the response. A signer that recomputed it would give the
        // links in one body different lifetimes.
        StringValues expiry = Query()["se"];

        DateTimeOffset.Parse(
                expiry.ToString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)
            .ShouldBe(ExpiresAt);

        // No `st`: a grant carries an expiry and nothing else, so the URL works from the moment it
        // is minted rather than from a start this service would have to guess a skew for.
        Query().ContainsKey("st").ShouldBeFalse();
    }

    [Fact]
    public void The_grant_is_https_only()
    {
        // spr=https. The URL is a capability — holding it IS the authorisation to read that blob —
        // so one that also worked over plain http would be one a network could lift off the wire.
        Query()["spr"].ToString().ShouldBe("https");
    }

    [Fact]
    public void The_grant_is_signed_with_the_delegation_key_and_not_with_an_account_key()
    {
        // skoid/sktid are the delegation key's object and tenant ids, and they are present ONLY on
        // a user-delegation SAS: an account-key SAS carries a bare `sig` and none of them. This is
        // the mechanism FS-16 §6 requires, asserted rather than asserted-in-prose.
        Dictionary<string, StringValues> query = Query();

        query["skoid"].ToString().ShouldBe("00000000-0000-0000-0000-00000000dead");
        query["sktid"].ToString().ShouldBe("00000000-0000-0000-0000-00000000beef");
        query["sig"].ToString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_sas_version_is_the_one_the_pinned_sdk_emits()
    {
        // A tripwire, not a preference. BlobSasBuilder.Version was set to the store's wire version
        // first and the URL still came back sv=2026-06-06 — 12.29.1 emits its own default whatever
        // a caller assigns, so the SAS version is a property of the pin. Recording it here is what
        // makes the next Azure.Storage.Blobs bump a red test instead of a silent change to the
        // format of a capability URL handed to visitors.
        Query()["sv"].ToString().ShouldBe(UserDelegationSasMinter.EmittedSasVersion);

        // And it is deliberately NOT the store's wire version, which is held down to the ceiling of
        // the oldest emulator this repo names. This one is validated by Azure, which accepts its
        // own current version by construction. Two versions, two audiences.
        UserDelegationSasMinter.EmittedSasVersion.ShouldNotBe(
            BlobJobStore.ServiceVersion.ToString().TrimStart('V').Replace('_', '-'));
    }

    [Fact]
    public void A_cached_delegation_key_always_outlives_the_sas_it_signs()
    {
        // The invariant the minter's key cache rests on: a fetch still in flight is reused without
        // re-checking its window, which is only sound because every key it asks for outlasts every
        // expiry it is asked to cover — by more than the margin and the start skew together. A SAS
        // whose expiry is past its key's is refused when the CALLER uses it, so getting this wrong
        // would hand out links that simply do not work.
        UserDelegationSasMinter.KeyLifetime.ShouldBeGreaterThan(
            JobStatusResolver.SasLifetime
            + UserDelegationSasMinter.KeyMargin
            + UserDelegationSasMinter.KeyStartSkew);
    }

    [Fact]
    public void Every_thumbnail_is_signed_for_its_own_page()
    {
        // One URL per page, each scoped to that page's blob. A signer that reused one signature
        // across the set would be handing out a link that reaches a blob the response did not name.
        string[] paths =
        [
            Sign(JobBlobs.Thumbnail(JobIdentifier, 1)).AbsolutePath,
            Sign(JobBlobs.Thumbnail(JobIdentifier, 2)).AbsolutePath,
        ];

        paths.ShouldBe(
        [
            "/" + JobBlobs.ResultsContainer + "/" + JobIdentifier + "/thumb-1.png",
            "/" + JobBlobs.ResultsContainer + "/" + JobIdentifier + "/thumb-2.png",
        ]);

        QueryOf(Sign(JobBlobs.Thumbnail(JobIdentifier, 1)))["sig"].ToString()
            .ShouldNotBe(QueryOf(Sign(JobBlobs.Thumbnail(JobIdentifier, 2)))["sig"].ToString());
    }

    [Fact]
    public void The_same_grant_and_the_same_key_sign_to_the_same_url_every_time()
    {
        // Determinism pointed at a capability URL. Sign takes a clock reading from nowhere and adds
        // no nonce, so two mints of one grant are one string — which is what makes every other
        // assertion in this class a statement about the signer rather than about the run that
        // happened to produce it. A signer that reached for a clock or a Guid would fail here
        // first, and in front of a visitor it would fail as two links for one blob.
        Sign(JobBlobs.Result(JobIdentifier)).AbsoluteUri
            .ShouldBe(Sign(JobBlobs.Result(JobIdentifier)).AbsoluteUri);
    }

    [Fact]
    public void The_signed_url_is_the_same_string_whatever_culture_minted_it()
    {
        // `se` is a formatted DateTimeOffset and `sig` is an HMAC over a string that contains it, so
        // a signer that formatted with the ambient culture would put a different expiry — and a
        // different signature — in every URL a differently-configured revision minted. Azure parses
        // `se` as ISO-8601 and validates `sig` against the canonical string it rebuilds itself, so
        // that URL is not merely odd: it is one the visitor's browser gets a 403 from.
        //
        // The culture is a clone of the invariant one with hostile separators rather than a named
        // locale, because this lane inherits the repo-wide InvariantGlobalization and has no ICU
        // data to make `de-DE` out of — the same helper, for the same reason, as the engine's
        // IrCultureInvarianceTests.
        string invariant = Sign(JobBlobs.Result(JobIdentifier)).AbsoluteUri;

        string hostile = InHostileCulture(() => Sign(JobBlobs.Result(JobIdentifier)).AbsoluteUri);

        hostile.ShouldBe(invariant);
    }

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that formats dates and numbers unlike the
    /// invariant one, then restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected — and the body below is synchronous, so
    /// it cannot outlive the restore.
    /// </remarks>
    private static T InHostileCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = HostileCulture();

            // Self-check: without it, a culture that stopped being hostile would make the test above
            // pass by asserting that invariant equals invariant.
            ExpiresAt.UtcDateTime.ToString("G", CultureInfo.CurrentCulture).ShouldBe("2026!24!08 13?00?00");
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// A clone of the invariant culture whose dates and numbers read nothing like ISO-8601. Needs no
    /// ICU data, which this lane does not have.
    /// </summary>
    private static CultureInfo HostileCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "!";
        culture.DateTimeFormat.DateSeparator = "!";
        culture.DateTimeFormat.TimeSeparator = "?";
        culture.DateTimeFormat.ShortDatePattern = "yyyy!dd!MM";
        culture.DateTimeFormat.LongTimePattern = "HH?mm?ss";
        return culture;
    }

    /// <summary>A delegation key of the shape the account issues, with a signable value.</summary>
    /// <remarks>
    /// <para>The value is the HMAC key, so it has to be base64 — but it is a credential for nothing:
    /// no account ever issued it and no service will accept a signature made with it.</para>
    /// <para>Positional rather than named, and it has to be: the factory carries two overloads whose
    /// parameters have the SAME names in a different order, so every named call is CS0121. The
    /// order below is the one whose third parameter is a time.</para>
    /// </remarks>
    private static UserDelegationKey Key() =>
        BlobsModelFactory.UserDelegationKey(
            "00000000-0000-0000-0000-00000000dead",                              // signedObjectId
            "00000000-0000-0000-0000-00000000beef",                              // signedTenantId
            ExpiresAt.AddHours(-1),                                              // signedStartsOn
            ExpiresAt.AddHours(5),                                               // signedExpiresOn
            "b",                                                                 // signedService
            UserDelegationSasMinter.EmittedSasVersion,                           // signedVersion
            Convert.ToBase64String(Encoding.UTF8.GetBytes("nothing-accepts-me"))); // value

    private static Uri Sign(string blobName) =>
        UserDelegationSasMinter.Sign(
            ServiceUri,
            Account,
            Key(),
            new ArtefactGrant(JobBlobs.ResultsContainer, blobName, ExpiresAt));

    private static Dictionary<string, StringValues> Query() =>
        QueryOf(Sign(JobBlobs.Result(JobIdentifier)));

    private static Dictionary<string, StringValues> QueryOf(Uri signed) =>
        QueryHelpers.ParseQuery(signed.Query);
}
