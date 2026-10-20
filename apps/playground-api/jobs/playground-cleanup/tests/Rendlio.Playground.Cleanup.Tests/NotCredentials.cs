using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// Connection strings shaped like storage credentials, not one of which is one.
/// </summary>
/// <remarks>
/// <para><b>Why they live alone in a file of their own.</b> This job is nested inside
/// <c>apps/playground-api/</c>, and that lane's <c>LaneCredentialTests</c> reads every committed
/// text file underneath it for the shapes that carry storage key material — so this suite is inside
/// that walk, as it should be. But the job's start-up refusals are refusals <em>about connection
/// strings</em>, and a suite that could not write one down could not test them. So the shapes are
/// gathered here, in the one file of this job the lane exempts by name. The exemption is then a
/// forty-line file whose title says what every literal in it is, rather than a test file that will
/// go on growing rows nobody re-greps: <see cref="CleanupJobTests"/> stays inside the scan, and the
/// lane's <c>The_scan_actually_reads_the_lane</c> asserts that it does.</para>
/// <para><b>The literals stay whole.</b> Breaking them up to stop the pattern matching —
/// <c>"BlobEndpoint" + "="</c>, a <c>nameof</c>, a resource file with an extension the walk does not
/// read — is the one thing that must not happen here. That guard's entire value is that it greps
/// the committed bytes, and a file that defeats it while appearing to comply is worse than the
/// finding it was hiding.</para>
/// </remarks>
internal static class NotCredentials
{
    /// <summary>
    /// A value shaped like an account key, and the whole point of it is that a refusal must not
    /// repeat it back.
    /// </summary>
    internal const string KeyShapedValue = "nOtaRealAccountKeyJustSomethingKeyShaped";

    /// <summary>
    /// Connection strings the storage SDK's own constructor cannot parse.
    /// </summary>
    /// <remarks>
    /// The connection string is the one setting <see cref="CleanupSettings.Read"/> cannot check by
    /// looking at it: parsing it is the SDK's constructor, so a refusal has to come from catching
    /// what that constructor throws. All three shapes were measured against
    /// <c>Azure.Storage.Blobs</c> 12.29.1 — the first two raise <see cref="FormatException"/> ("No
    /// valid combination of account information found"), the third
    /// <see cref="ArgumentNullException"/>. None of them is a storage failure: nothing is sent.
    /// </remarks>
    internal static readonly string[] Unparsable =
    [
        // The ordinary developer typo, in the one setting the whole documented local loop turns on.
        "UseDevelopmentStorage=ture",

        // Well-formed as settings, incomplete as an account: a protocol and a name and no way in.
        "DefaultEndpointsProtocol=https;AccountName=playstore",

        // Carries a key-shaped value, because what the refusal must not do is put it in the log.
        "AccountName=;AccountKey=" + KeyShapedValue,
    ];

    /// <summary>
    /// A connection string pointing at a loopback port nothing is listening on.
    /// </summary>
    /// <returns>The connection string.</returns>
    /// <remarks>
    /// <para>The port comes from binding a socket to port 0 and closing it, so it is one the OS
    /// considered free a moment ago rather than one this file guessed.</para>
    /// <para><b>Not</b> <c>UseDevelopmentStorage=true;DevelopmentStorageProxyUri=…:&lt;port&gt;</c>,
    /// which looks like it would do this and does not: measured, the SDK takes the host out of that
    /// URI and puts Azurite's own 10000 back, so on a developer's machine the row would quietly
    /// sweep the real emulator and pass with exit 0. An explicit <c>BlobEndpoint</c> is the only
    /// form that carries a port.</para>
    /// <para>The signature on it is deliberate nonsense. No request gets far enough to be signed —
    /// the connection is refused — and a real one is a live grant for as long as its hour lasts,
    /// which is precisely why the lane greps for the shape.</para>
    /// </remarks>
    internal static string ClosedEndpointConnection()
    {
        int port;
        using (Socket probe = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
        {
            probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)probe.LocalEndPoint!).Port;
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"BlobEndpoint=http://127.0.0.1:{port}/devstoreaccount1;SharedAccessSignature=sv=2025-05-05&ss=b&srt=o&sp=d&sig=notasignature");
    }
}
