using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace Gumption.Sharing;

/// <summary>What a web server answered, read whole, and the time its <c>Date</c> header gave, if any.</summary>
internal sealed record WebAnswer(HttpStatusCode Status, string? Reason, string? ETag, byte[] Body, DateTimeOffset? Date = null)
{
    public bool Ok => (int)Status is >= 200 and <= 299;
}

/// <summary>
/// One request to a web server, its answer read whole, given up when the transfer stops
/// moving rather than when it has taken a while.
/// </summary>
/// <remarks>
/// A whole-request timeout cannot tell a slow line from a dead one: one long enough for a
/// large site over a store's connection leaves a station waiting minutes on a server that
/// will never answer, and one short enough for that never lets the site arrive. So the
/// clock restarts each time data moves, either way.
/// </remarks>
internal static class WebTransfer
{
    /// <summary>How long a transfer may go without moving a byte before it is given up.</summary>
    public static readonly TimeSpan DefaultIdle = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The most an answer may hold: a snapshot at its limit, with room for its zip's own
    /// headers, a few hundred bytes a file. Nothing a shared site holds is larger, and an
    /// answer is read whole, so one without end would fill the station's memory.
    /// </summary>
    public static readonly long DefaultMost = SiteSnapshot.MaxSize + (16L * 1024 * 1024);

    private const int Chunk = 64 * 1024;

    /// <summary>A client for <see cref="SendAsync"/>: no timeout of its own, which <see cref="SendAsync"/> keeps instead.</summary>
    public static HttpClient Client(SocketsHttpHandler handler) => new(handler) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Send <paramref name="request"/>, with <paramref name="body"/> if any, and read the
    /// whole answer. Disposes the request. Throws <see cref="SiteRemoteException"/> when
    /// the server cannot be reached, breaks off, or goes <paramref name="idle"/> without
    /// moving anything, or sends more than <paramref name="most"/> bytes;
    /// <see cref="UntrustedKeyException"/> when it presented a certificate this machine does
    /// not trust, as <paramref name="presented"/> then says.
    /// </summary>
    public static async Task<WebAnswer> SendAsync(
        HttpClient http,
        HttpRequestMessage request,
        byte[]? body,
        string? contentType,
        TimeSpan idle,
        long most,
        string display,
        Func<string?> presented,
        CancellationToken ct)
    {
        using var stall = new Stall(idle, ct);
        try
        {
            if (body is not null)
            {
                request.Content = new MovingContent(body, stall);
                if (contentType is not null)
                {
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                }
            }

            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            stall.Moved();
            if (response.Content.Headers.ContentLength > most)
            {
                throw TooLarge(display, most);
            }

            using Stream stream = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            using var read = new MemoryStream();
            byte[] buffer = new byte[Chunk];
            int n;
            while ((n = await stream.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                if (read.Length + n > most)
                {
                    throw TooLarge(display, most);
                }

                read.Write(buffer, 0, n);
                stall.Moved();
            }

            return new WebAnswer(response.StatusCode, response.ReasonPhrase, response.Headers.ETag?.ToString(), read.ToArray(), response.Headers.Date);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new SiteRemoteException(string.Create(CultureInfo.InvariantCulture, $"{display} stopped answering: nothing came or went for {idle.TotalSeconds:0} s"), ex);
        }
        catch (HttpRequestException) when (presented() is { } key)
        {
            throw new UntrustedKeyException(display, key);
        }
        catch (HttpRequestException ex)
        {
            throw new SiteRemoteException($"{display} could not be reached: {ex.Message}", ex);
        }
        catch (IOException ex) when (ex is not SiteRemoteException)
        {
            throw new SiteRemoteException($"{display} broke off: {ex.Message}", ex);
        }
        finally
        {
            request.Dispose();
        }
    }

    private static SiteRemoteException TooLarge(string display, long most) =>
        new(string.Create(CultureInfo.InvariantCulture,
            $"{display} sent more than the {(most >= 1024 * 1024 ? $"{most / (1024 * 1024)} MB" : $"{most} bytes")} any shared setup can be, so it was not read"));

    /// <summary>A cancellation that comes only after <c>idle</c> with nothing moving.</summary>
    private sealed class Stall : IDisposable
    {
        private readonly CancellationTokenSource _cts;
        private readonly TimeSpan _idle;

        public Stall(TimeSpan idle, CancellationToken ct)
        {
            _idle = idle;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _cts.CancelAfter(idle);
        }

        public CancellationToken Token => _cts.Token;

        /// <summary>Data moved: the clock starts again.</summary>
        public void Moved()
        {
            try
            {
                _cts.CancelAfter(_idle);
            }
            catch (ObjectDisposedException)
            {
                // Finished already.
            }
        }

        public void Dispose() => _cts.Dispose();
    }

    /// <summary>A body sent a chunk at a time, each chunk restarting the clock.</summary>
    private sealed class MovingContent(byte[] bytes, Stall stall) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            for (int at = 0; at < bytes.Length; at += Chunk)
            {
                await stream.WriteAsync(bytes.AsMemory(at, Math.Min(Chunk, bytes.Length - at)), cancellationToken).ConfigureAwait(false);
                stall.Moved();
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = bytes.Length;
            return true;
        }
    }
}
