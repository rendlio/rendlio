using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// A loopback stand-in for the public-read <c>samples</c> container: GET only, from a directory,
/// with the content type and the long-lived cache headers FS-16 §3.3 asks that container to serve.
/// </summary>
/// <remarks>
/// <para><b>Why a socket rather than <see cref="HttpListener"/>.</b> On Windows that class is
/// backed by <c>http.sys</c> and a prefix needs a URL ACL an unelevated test process does not have,
/// so the row would pass on Linux and fail here — the platform-sensitivity class this repository
/// keeps a checklist for (docs/DEVELOPMENT.md §6). A <see cref="TcpListener"/> on
/// <see cref="IPAddress.Loopback"/> port 0 needs no permission on either platform and lets the
/// response headers be asserted exactly, which is the point of the row.</para>
/// <para><b>Why a server at all.</b> "A cold-cache render passes" is a claim about fetching the
/// document and then every asset it names, over HTTP, with nothing warm — and the only way to make
/// that non-vacuous is to serve the tree and fetch it. Nothing here reaches a network:
/// <c>apps-ci.yml</c>'s header forbids a cloud endpoint, and this listens on 127.0.0.1.</para>
/// </remarks>
internal sealed class LocalAssetServer : IDisposable
{
    /// <summary>
    /// The cache policy the samples container is configured with: FS-16 §3.3's "long-lived cache
    /// headers". A year, and <c>immutable</c>, which is what a release-time asset tree can promise.
    /// </summary>
    internal const string CacheControl = "public, max-age=31536000, immutable";

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _accepting;
    private readonly string _root;

    private LocalAssetServer(TcpListener listener, string root)
    {
        _listener = listener;
        _root = root;
        _accepting = Task.Run(() => AcceptAsync(_stopping.Token));
    }

    /// <summary>The origin this server answers on, ending in <c>/</c>.</summary>
    internal Uri Origin { get; private set; } = new("http://127.0.0.1/");

    /// <summary>How many requests have been answered — the row's own non-vacuity check.</summary>
    internal int Served => _served;

    private int _served;

    /// <summary>Starts a server over a directory.</summary>
    /// <param name="root">The directory to serve.</param>
    /// <returns>The running server.</returns>
    internal static LocalAssetServer Start(string root)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var server = new LocalAssetServer(listener, root)
        {
            Origin = new Uri(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/")),
        };

        return server;
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            using (client)
            {
                try
                {
                    await AnswerAsync(client, cancellationToken).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // A client that hung up mid-response is not this server's problem to report.
                }
            }
        }
    }

    private async Task AnswerAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using NetworkStream stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);

        string? requestLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (requestLine is null)
        {
            return;
        }

        // Drain the headers. Not parsed: this server exists to answer a plain GET, and a request
        // whose headers changed the answer would be a cache the row is meant to be doing without.
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 })
        {
        }

        string[] parts = requestLine.Split(' ');
        if (parts.Length < 2 || !string.Equals(parts[0], "GET", StringComparison.Ordinal))
        {
            await WriteAsync(stream, 405, "text/plain", [], cancellationToken).ConfigureAwait(false);
            return;
        }

        string path = Uri.UnescapeDataString(parts[1].Split('?')[0]).TrimStart('/');
        string file = Path.GetFullPath(Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar)));

        // The traversal guard the real container gets for free from blob naming. Cheap here, and a
        // row that could read outside its own tree would be asserting nothing about the tree.
        if (!file.StartsWith(Path.GetFullPath(_root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !File.Exists(file))
        {
            await WriteAsync(stream, 404, "text/plain", [], cancellationToken).ConfigureAwait(false);
            return;
        }

        Interlocked.Increment(ref _served);
        await WriteAsync(
            stream,
            200,
            ContentTypeOf(file),
            await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The content type the samples container serves each asset kind as.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The media type.</returns>
    internal static string ContentTypeOf(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            _ => "application/octet-stream",
        };

    /// <summary>The reason phrase for the three statuses this server answers with.</summary>
    private static string Reason(int status) => status switch
    {
        200 => " OK",
        404 => " Not Found",
        _ => " Method Not Allowed",
    };

    private static async Task WriteAsync(
        Stream stream,
        int status,
        string contentType,
        byte[] body,
        CancellationToken cancellationToken)
    {
        // Concatenated rather than interpolated: an interpolated-string handler needs one literal,
        // and the two numbers here have to be formatted invariantly whatever the host's culture.
        string head =
            "HTTP/1.1 " + status.ToString(CultureInfo.InvariantCulture) + Reason(status) + "\r\n"
            + "Content-Type: " + contentType + "\r\n"
            + "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n"
            + "Cache-Control: " + CacheControl + "\r\n"
            + "Connection: close\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stopping.Cancel();
        _listener.Stop();
        try
        {
            _accepting.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The accept loop ends by having its listener stopped from under it; that is the exit
            // path, not a failure.
        }

        _stopping.Dispose();
    }
}
