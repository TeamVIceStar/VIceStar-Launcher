using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace RockstarGamesLauncher.Services
{
    /// <summary>
    /// Serves the built SecuroServ React app (dist/) as a static HTTP server on
    /// localhost:5173.  No Node.js required at runtime — build once with
    /// "npm run build" in the SecuroServ project folder.
    ///
    /// Falls back to spawning "npm run dev" when dist/ is not present so the dev
    /// workflow still works without a manual build step.
    /// </summary>
    public static class SecuroServHost
    {
        public const int Port = 5173;

        private static HttpListener? _listener;
        private static Process?     _devProcess;
        private static readonly object Lock = new();

        // ── Path helpers ──────────────────────────────────────────────────────

        public static string? ProjectPath
        {
            get
            {
                var configured = LauncherSettings.GetString("securoServPath");
                if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
                    return configured;

                var fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    "SecuroServ-master");
                return Directory.Exists(fallback) ? fallback : null;
            }
        }

        private static string? DistPath =>
            ProjectPath is { } p ? Path.Combine(p, "dist") : null;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public static void Start()
        {
            if (IsPortInUse(Port)) return;   // already something serving — don't double-up

            var dist = DistPath;
            if (dist is not null && Directory.Exists(dist) &&
                File.Exists(Path.Combine(dist, "index.html")))
            {
                StartStaticServer(dist);
            }
            else
            {
                StartDevServer();
            }
        }

        public static void Stop()
        {
            lock (Lock)
            {
                try { _listener?.Stop(); }  catch { }
                try { _devProcess?.Kill(entireProcessTree: true); } catch { }
                _listener   = null;
                _devProcess = null;
            }
        }

        // ── Static file server ────────────────────────────────────────────────

        private static void StartStaticServer(string distPath)
        {
            lock (Lock)
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://localhost:{Port}/");
                try { _listener.Start(); }
                catch { _listener = null; return; }
            }

            // Run on a background thread — does not block the UI
            _ = Task.Run(() => ServeStaticAsync(distPath));
        }

        private static async Task ServeStaticAsync(string distPath)
        {
            HttpListener? listener;
            lock (Lock) { listener = _listener; }
            if (listener is null) return;

            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch { break; }

                _ = Task.Run(() => HandleStaticRequest(ctx, distPath));
            }
        }

        private static void HandleStaticRequest(HttpListenerContext ctx, string distPath)
        {
            try
            {
                var req  = ctx.Request;
                var resp = ctx.Response;

                // Strip leading slash, decode URL
                var rel  = Uri.UnescapeDataString(req.Url?.AbsolutePath.TrimStart('/') ?? "");
                var path = Path.GetFullPath(Path.Combine(distPath, rel));

                // Safety: reject path-traversal attempts
                if (!path.StartsWith(distPath, StringComparison.OrdinalIgnoreCase))
                {
                    resp.StatusCode = 403;
                    resp.Close();
                    return;
                }

                // Directory → index.html inside it
                if (Directory.Exists(path))
                    path = Path.Combine(path, "index.html");

                // SPA fallback: unknown routes serve index.html
                if (!File.Exists(path))
                    path = Path.Combine(distPath, "index.html");

                byte[] body;
                try { body = File.ReadAllBytes(path); }
                catch
                {
                    resp.StatusCode = 500;
                    resp.Close();
                    return;
                }

                resp.StatusCode  = 200;
                resp.ContentType = MimeType(path);
                resp.ContentLength64 = body.Length;
                try { resp.OutputStream.Write(body, 0, body.Length); } catch { }
                resp.Close();
            }
            catch { ctx.Response.Abort(); }
        }

        // ── Dev server fallback ───────────────────────────────────────────────

        private static void StartDevServer()
        {
            var projectPath = ProjectPath;
            if (projectPath is null) return;

            lock (Lock)
            {
                if (_devProcess is { HasExited: false }) return;

                string npm = OperatingSystem.IsWindows() ? "npm.cmd" : "npm";
                var si = new ProcessStartInfo(npm, "run dev")
                {
                    WorkingDirectory      = projectPath,
                    UseShellExecute       = false,
                    CreateNoWindow        = true,
                    RedirectStandardOutput = false,
                    RedirectStandardError  = false
                };

                try { _devProcess = Process.Start(si); }
                catch { /* npm not installed — skip */ }
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static bool IsPortInUse(int port)
        {
            try
            {
                using var tcp = new TcpClient();
                tcp.Connect(IPAddress.Loopback, port);
                return true;
            }
            catch (SocketException) { return false; }
        }

        private static string MimeType(string path) =>
            Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".html" or ".htm" => "text/html; charset=utf-8",
                ".js"             => "application/javascript",
                ".mjs"            => "application/javascript",
                ".css"            => "text/css",
                ".json"           => "application/json",
                ".png"            => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".svg"            => "image/svg+xml",
                ".ico"            => "image/x-icon",
                ".woff"           => "font/woff",
                ".woff2"          => "font/woff2",
                ".ttf"            => "font/ttf",
                ".webp"           => "image/webp",
                _                 => "application/octet-stream"
            };
    }
}
