using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace DayflowSharp.Services
{
    public sealed class InMemoryMediaServer : IDisposable
    {
        private readonly IMemoryMediaStore _store;
        private readonly HttpListener _listener = new();
        private CancellationTokenSource? _cts;
        private Task? _loop;

        private readonly int _preferredPort;

        public Uri BaseUri { get; private set; }
        public bool IsRunning { get; private set; }

        public InMemoryMediaServer(IMemoryMediaStore store, int port = 32145)
        {
            _store = store;
            _preferredPort = port;
            BaseUri = new Uri($"http://127.0.0.1:{port}/");
        }

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();

            try
            {
                var cts = _cts;
                if (cts == null) return;

                // Try preferred port first, then a small range of fallbacks.
                var started = false;
                for (var attempt = 0; attempt < 10 && !started; attempt++)
                {
                    var port = attempt == 0 ? _preferredPort : _preferredPort + attempt;
                    started = TryStartOnPort(port, out var ex);
                    if (!started && ex != null)
                    {
                        Logger.Warn($"InMemoryMediaServer start attempt failed on port {port}: {ex.Message}");
                    }
                }

                // Last resort: pick a free ephemeral port.
                if (!started)
                {
                    var port = GetFreeTcpPort();
                    started = TryStartOnPort(port, out var ex);
                    if (!started && ex != null)
                    {
                        Logger.Error($"InMemoryMediaServer failed to start (ephemeral port {port}): {ex.Message}");
                    }
                }

                if (!started)
                {
                    Logger.Warn("InMemoryMediaServer disabled (video playback for mem:// will be unavailable).");
                    try { _cts.Cancel(); } catch { }
                    try { _cts.Dispose(); } catch { }
                    _cts = null;
                    IsRunning = false;
                    return;
                }

                IsRunning = true;
                _loop = Task.Run(() => LoopAsync(cts.Token), CancellationToken.None);
                Logger.Info($"InMemoryMediaServer started: {BaseUri}");
            }
            catch (Exception ex)
            {
                Logger.Error($"InMemoryMediaServer unexpected start failure: {ex.Message}");
                try { _cts?.Cancel(); } catch { }
                try { _cts?.Dispose(); } catch { }
                _cts = null;
                IsRunning = false;
            }
        }

        private bool TryStartOnPort(int port, out Exception? exception)
        {
            exception = null;
            try
            {
                var uri = new Uri($"http://127.0.0.1:{port}/");

                _listener.Prefixes.Clear();
                _listener.Prefixes.Add(uri.ToString());

                _listener.Start();
                BaseUri = uri;
                return true;
            }
            catch (Exception ex) when (ex is HttpListenerException || ex is InvalidOperationException)
            {
                exception = ex;
                try { _listener.Stop(); } catch { }
                return false;
            }
        }

        private static int GetFreeTcpPort()
        {
            // Best-effort free port selection; a race is still possible but rare.
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                try { listener.Stop(); } catch { }
            }
        }

        public Uri GetVideoUri(string id)
        {
            id = id?.Trim() ?? string.Empty;
            return new Uri(BaseUri, $"mem/{id}.mp4");
        }

        private async Task LoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                HttpListenerContext? ctx = null;
                try
                {
                    ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Warn($"InMemoryMediaServer listener error: {ex.Message}");
                    continue;
                }

                _ = Task.Run(() => HandleAsync(ctx), CancellationToken.None);
            }
        }

        private async Task HandleAsync(HttpListenerContext ctx)
        {
            try
            {
                var req = ctx.Request;
                var res = ctx.Response;

                // Only GET
                if (!string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    res.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    res.Close();
                    return;
                }

                // /mem/{id}.mp4
                var path = req.Url?.AbsolutePath ?? string.Empty;
                if (!path.StartsWith("/mem/", StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                {
                    res.StatusCode = (int)HttpStatusCode.NotFound;
                    res.Close();
                    return;
                }

                var id = path.Substring("/mem/".Length);
                id = id.Substring(0, id.Length - ".mp4".Length);

                if (!_store.TryGetMp4(id, out var bytes) || bytes.Length == 0)
                {
                    res.StatusCode = (int)HttpStatusCode.NotFound;
                    res.Close();
                    return;
                }

                res.ContentType = "video/mp4";
                res.AddHeader("Accept-Ranges", "bytes");

                var range = req.Headers["Range"];
                if (TryParseRange(range, bytes.LongLength, out var start, out var end))
                {
                    var length = end - start + 1;
                    res.StatusCode = (int)HttpStatusCode.PartialContent;
                    res.AddHeader("Content-Range", $"bytes {start}-{end}/{bytes.LongLength}");
                    res.ContentLength64 = length;
                    await res.OutputStream.WriteAsync(bytes, (int)start, (int)length).ConfigureAwait(false);
                    res.OutputStream.Close();
                    return;
                }

                res.StatusCode = (int)HttpStatusCode.OK;
                res.ContentLength64 = bytes.LongLength;
                await res.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                res.OutputStream.Close();
            }
            catch (Exception ex)
            {
                try
                {
                    ctx.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
                    ctx.Response.Close();
                }
                catch { }

                Logger.Warn($"InMemoryMediaServer request failed: {ex.Message}");
            }
        }

        private static bool TryParseRange(string? rangeHeader, long totalLength, out long start, out long end)
        {
            start = 0;
            end = totalLength - 1;

            if (string.IsNullOrWhiteSpace(rangeHeader)) return false;
            // Example: "bytes=0-1023"
            if (!rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return false;

            var part = rangeHeader.Substring("bytes=".Length).Trim();
            var dash = part.IndexOf('-');
            if (dash < 0) return false;

            var s = part.Substring(0, dash).Trim();
            var e = part.Substring(dash + 1).Trim();

            if (string.IsNullOrEmpty(s))
            {
                // suffix range: "bytes=-500" (last 500 bytes)
                if (!long.TryParse(e, NumberStyles.Integer, CultureInfo.InvariantCulture, out var suffix)) return false;
                if (suffix <= 0) return false;
                if (suffix > totalLength) suffix = totalLength;
                start = totalLength - suffix;
                end = totalLength - 1;
                return true;
            }

            if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out start)) return false;
            if (start < 0) start = 0;
            if (start >= totalLength) return false;

            if (string.IsNullOrEmpty(e))
            {
                end = totalLength - 1;
                return true;
            }

            if (!long.TryParse(e, NumberStyles.Integer, CultureInfo.InvariantCulture, out end)) return false;
            if (end < start) return false;
            if (end >= totalLength) end = totalLength - 1;
            return true;
        }

        public void Dispose()
        {
            try { _cts?.Cancel(); } catch { }
            try { _cts?.Dispose(); } catch { }
            _cts = null;

            IsRunning = false;

            try { _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }

            try { _loop?.Wait(250); } catch { }
            _loop = null;
        }
    }
}
