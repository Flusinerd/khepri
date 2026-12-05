using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Khepri
{
    /// <summary>
    /// Tiny localhost-only web server for the planner dashboard (open it on a second monitor).
    /// The game's main thread publishes finished JSON snapshots; this thread only serves them.
    /// Commands from the page (e.g. "set goal") are queued and applied on the main thread.
    /// </summary>
    internal sealed class DashboardServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly Action<string> _log;
        private Thread _thread;
        private volatile bool _running;

        private volatile string _stateJson = "{}";
        private volatile string _dataJson = "{}";
        private readonly byte[] _page;

        public readonly ConcurrentQueue<(string cmd, string arg)> Commands = new ConcurrentQueue<(string, string)>();
        public int Port { get; }
        public string Url => $"http://localhost:{Port}/";

        public DashboardServer(int port, Action<string> log)
        {
            Port = port;
            _log = log;
            _page = LoadPage();
            // Loopback only: the dashboard is never reachable from the network.
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        }

        public bool Start()
        {
            try
            {
                _listener.Start();
            }
            catch (Exception e)
            {
                _log($"Planner dashboard could not start on port {Port}: {e.Message}");
                return false;
            }
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Khepri dashboard" };
            _thread.Start();
            _log($"Planner dashboard: {Url}");
            return true;
        }

        public void PublishState(string json) => _stateJson = json;
        public void PublishData(string json) => _dataJson = json;

        private void Loop()
        {
            while (_running)
            {
                HttpListenerContext ctx;
                try { ctx = _listener.GetContext(); }
                catch { if (!_running) return; continue; }
                try { Handle(ctx); }
                catch (Exception e) { _log("Dashboard request failed: " + e.Message); }
                finally { try { ctx.Response.Close(); } catch { } }
            }
        }

        private void Handle(HttpListenerContext ctx)
        {
            HttpListenerRequest req = ctx.Request;
            HttpListenerResponse res = ctx.Response;
            res.Headers["Cache-Control"] = "no-store";
            string path = req.Url.AbsolutePath.TrimEnd('/');

            switch (path)
            {
                case "":
                case "/index.html":
                    Write(res, "text/html; charset=utf-8", _page);
                    return;
                case "/api/state":
                    Write(res, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(_stateJson));
                    return;
                case "/api/data":
                    Write(res, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(_dataJson));
                    return;
                case "/api/cmd":
                    if (req.HttpMethod != "POST") { res.StatusCode = 405; return; }
                    string cmd = req.QueryString["c"] ?? "";
                    string arg = req.QueryString["a"] ?? "";
                    if (cmd.Length > 0 && cmd.Length < 32 && arg.Length < 64) Commands.Enqueue((cmd, arg));
                    Write(res, "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                    return;
                default:
                    res.StatusCode = 404;
                    return;
            }
        }

        private static void Write(HttpListenerResponse res, string type, byte[] body)
        {
            res.StatusCode = 200;
            res.ContentType = type;
            res.ContentLength64 = body.Length;
            res.OutputStream.Write(body, 0, body.Length);
        }

        private static byte[] LoadPage()
        {
            Assembly asm = typeof(DashboardServer).Assembly;
            using (Stream s = asm.GetManifestResourceStream("Khepri.dashboard.html"))
            {
                if (s == null) return Encoding.UTF8.GetBytes("<h1>Khepri: dashboard page missing from build</h1>");
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); _listener.Close(); } catch { }
        }
    }
}
