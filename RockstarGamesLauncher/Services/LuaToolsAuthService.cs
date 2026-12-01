// LuaToolsAuthService.cs
// Drop-in replacement for LuaToolsTokenPrompt.cs.
// Full Discord OAuth (PKCE) + 6-char @Luie bot-code sign-in,
// DPAPI session storage, automatic token refresh.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace RockstarGamesLauncher.Services
{
    // -------------------------------------------------------------------------
    // Public status type
    // -------------------------------------------------------------------------
    public record LuaToolsAuthStatus(
        bool    SignedIn,
        string? DisplayName,
        string? Email);

    // -------------------------------------------------------------------------
    // Wire types (file-scoped — not visible outside the assembly)
    // -------------------------------------------------------------------------
    internal record StoredSession(
        [property: JsonPropertyName("access_token")]  string  AccessToken,
        [property: JsonPropertyName("refresh_token")] string  RefreshToken,
        [property: JsonPropertyName("expires_at")]    long    ExpiresAt,
        [property: JsonPropertyName("display_name")]  string? DisplayName,
        [property: JsonPropertyName("email")]         string? Email);

    internal record SupabaseSession(
        [property: JsonPropertyName("access_token")]  string         AccessToken,
        [property: JsonPropertyName("refresh_token")] string         RefreshToken,
        [property: JsonPropertyName("expires_in")]    long           ExpiresIn,
        [property: JsonPropertyName("user")]          SupabaseUser?  User);

    internal record SupabaseUser(
        [property: JsonPropertyName("email")]         string?       Email,
        [property: JsonPropertyName("user_metadata")] UserMetadata? Metadata);

    internal record UserMetadata(
        [property: JsonPropertyName("full_name")]      string?       FullName,
        [property: JsonPropertyName("name")]           string?       Name,
        [property: JsonPropertyName("custom_claims")]  CustomClaims? Claims);

    internal record CustomClaims(
        [property: JsonPropertyName("global_name")]    string? GlobalName);

    internal record CodeRedeemResponse(
        [property: JsonPropertyName("token")]          string Token);

    // -------------------------------------------------------------------------
    // LuaToolsAuthService — singleton, used by GamesViewModel and settings VM
    // -------------------------------------------------------------------------
    public sealed class LuaToolsAuthService
    {
        public static readonly LuaToolsAuthService Instance = new();

        // Supabase project constants
        private const string SupabaseUrl  = "https://db.lua.tools";
        private const string SupabaseAnon = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpYXQiOjE3NzYwMzkzNzYsImV4cCI6MTg5MzQ1NjAwMCwicm9sZSI6ImFub24iLCJpc3MiOiJzdXBhYmFzZSJ9.f_-K38u3odjltP-g_67FVmG32Vg-_-k-lNBvIaVUVBM";
        private const string CallbackUrl  = "http://127.0.0.1:53789/callback";
        private const int    CallbackPort = 53789;
        private const int    AuthTimeoutSeconds = 300;

        private static readonly string SessionPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ViceStarLauncher", "luatools_auth.dat");

        private static readonly HttpClient Http = new();

        private CancellationTokenSource? _oauthCancel;

        private LuaToolsAuthService() { }

        // ---------------------------------------------------------------------
        // Status
        // ---------------------------------------------------------------------
        public LuaToolsAuthStatus Status()
        {
            var s = LoadSession();
            return s is null ? new(false, null, null) : new(true, s.DisplayName, s.Email);
        }

        // ---------------------------------------------------------------------
        // Discord OAuth — opens browser, local callback on port 53789
        // ---------------------------------------------------------------------
        public async Task<LuaToolsAuthStatus> SignInWithDiscordAsync()
        {
            var verifierBytes = new byte[48];
            RandomNumberGenerator.Fill(verifierBytes);
            string verifier  = Base64UrlEncode(verifierBytes);
            string challenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

            var stateBytes = new byte[32];
            RandomNumberGenerator.Fill(stateBytes);
            string state = Base64UrlEncode(stateBytes);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                BuildAuthorizeUrl(challenge, state))
            {
                UseShellExecute = true
            });

            _oauthCancel = new CancellationTokenSource();
            string code;
            try
            {
                code = await WaitForCallbackAsync(state, _oauthCancel.Token)
                    .WaitAsync(TimeSpan.FromSeconds(AuthTimeoutSeconds));
            }
            catch (OperationCanceledException)
            {
                throw new Exception("LuaTools sign-in was cancelled.");
            }
            catch (TimeoutException)
            {
                throw new Exception("LuaTools sign-in timed out after 5 minutes.");
            }
            finally
            {
                _oauthCancel.Dispose();
                _oauthCancel = null;
            }

            return await ExchangeCodeAsync(code, verifier);
        }

        public void CancelSignIn() => _oauthCancel?.Cancel();

        // ---------------------------------------------------------------------
        // 6-char code from @Luie /login in Discord
        // ---------------------------------------------------------------------
        public async Task<LuaToolsAuthStatus> SignInWithCodeAsync(string code)
        {
            code = code.Trim().ToUpperInvariant();
            if (code.Length != 6 || !IsAlphanumeric(code))
                throw new Exception("Enter the 6-character code from @Luie /login in Discord.");

            var redeemResp = await Http.PostAsJsonAsync(
                "https://lua.tools/api/auth/code/redeem",
                new { code });

            if (!redeemResp.IsSuccessStatusCode)
            {
                throw new Exception((int)redeemResp.StatusCode switch
                {
                    400 or 404 => "The code is invalid or has already been used.",
                    410        => "The code expired — generate a new one with /login.",
                    _          => $"Code redemption returned HTTP {(int)redeemResp.StatusCode}."
                });
            }

            var redeemed = await redeemResp.Content.ReadFromJsonAsync<CodeRedeemResponse>()
                ?? throw new Exception("Could not parse the LuaTools code response.");

            if (string.IsNullOrWhiteSpace(redeemed.Token))
                throw new Exception("LuaTools returned an empty login token.");

            var verifyResp = await Http.SendAsync(new HttpRequestMessage(
                HttpMethod.Post,
                $"{SupabaseUrl}/auth/v1/verify")
            {
                Headers = { { "apikey", SupabaseAnon } },
                Content = JsonContent.Create(new
                {
                    type       = "magiclink",
                    token_hash = redeemed.Token
                })
            });

            if (!verifyResp.IsSuccessStatusCode)
                throw new Exception($"Code verification returned HTTP {(int)verifyResp.StatusCode}.");

            var session = await verifyResp.Content.ReadFromJsonAsync<SupabaseSession>()
                ?? throw new Exception("Could not parse the verified LuaTools session.");

            return PersistSession(session);
        }

        // ---------------------------------------------------------------------
        // Sign out
        // ---------------------------------------------------------------------
        public void SignOut()
        {
            if (File.Exists(SessionPath))
                File.Delete(SessionPath);
        }

        // ---------------------------------------------------------------------
        // Returns a valid access token, refreshing if needed.
        // Throws if not signed in.
        // ---------------------------------------------------------------------
        public async Task<string> ValidAccessTokenAsync()
        {
            var session = LoadSession()
                ?? throw new Exception("Not signed in to LuaTools.");

            if (session.ExpiresAt > NowUnix() + 120)
                return session.AccessToken;

            var resp = await Http.SendAsync(new HttpRequestMessage(
                HttpMethod.Post,
                $"{SupabaseUrl}/auth/v1/token?grant_type=refresh_token")
            {
                Headers = { { "apikey", SupabaseAnon } },
                Content = JsonContent.Create(new { refresh_token = session.RefreshToken })
            });

            if (!resp.IsSuccessStatusCode)
            {
                SignOut();
                throw new Exception("The LuaTools session expired. Sign in again from Settings > LuaTools.");
            }

            var refreshed = await resp.Content.ReadFromJsonAsync<SupabaseSession>()
                ?? throw new Exception("Could not parse the refreshed LuaTools session.");

            var stored = StoredFromSession(refreshed) with
            {
                DisplayName = refreshed.User?.Metadata?.Claims?.GlobalName
                              ?? refreshed.User?.Metadata?.FullName
                              ?? refreshed.User?.Metadata?.Name
                              ?? session.DisplayName,
                Email = refreshed.User?.Email ?? session.Email
            };

            SaveSession(stored);
            return stored.AccessToken;
        }

        // ---------------------------------------------------------------------
        // Returns null instead of throwing when not signed in.
        // GamesViewModel uses this for the free-fallback path.
        // ---------------------------------------------------------------------
        public async Task<string?> TryGetAccessTokenAsync()
        {
            try   { return await ValidAccessTokenAsync(); }
            catch (Exception ex)
            {
                DevLogService.Warning($"LuaTools session could not provide an access token; continuing with the anonymous path. {ex.Message}");
                return null;
            }
        }

        // ---------------------------------------------------------------------
        // Internals
        // ---------------------------------------------------------------------
        private static string BuildAuthorizeUrl(string challenge, string state)
        {
            string redirectTo = Uri.EscapeDataString($"{CallbackUrl}?state={state}");
            return $"{SupabaseUrl}/auth/v1/authorize" +
                   $"?provider=discord" +
                   $"&redirect_to={redirectTo}" +
                   $"&code_challenge={challenge}" +
                   $"&code_challenge_method=s256";
        }

        private static async Task<string> WaitForCallbackAsync(string state, CancellationToken ct)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{CallbackPort}/");
            listener.Start();
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var ctx  = await listener.GetContextAsync().WaitAsync(ct);
                    var req  = ctx.Request;
                    var resp = ctx.Response;

                    string? reqState = req.QueryString["state"];
                    string? code     = req.QueryString["code"];
                    string? error    = req.QueryString["error_description"];

                    if (req.Url?.AbsolutePath != "/callback" || reqState != state)
                    {
                        await WriteCallbackHtml(resp, 400, false,
                            "Invalid sign-in state. Close this tab and try again.");
                        continue;
                    }

                    if (error is not null)
                    {
                        await WriteCallbackHtml(resp, 400, false, "LuaTools sign-in was denied.");
                        throw new Exception($"LuaTools sign-in failed: {error}");
                    }

                    if (!string.IsNullOrEmpty(code))
                    {
                        await WriteCallbackHtml(resp, 200, true,
                            "Signed in. You can close this tab and return to the launcher.");
                        return code;
                    }

                    await WriteCallbackHtml(resp, 400, false, "Missing code.");
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        private const string LogoBase64 =
            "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";

        private static async Task WriteCallbackHtml(
            HttpListenerResponse resp, int status, bool ok, string message)
        {
            string encodedMessage = WebUtility.HtmlEncode(message);
            string subtext = ok
                ? "or click Register as CEO to explore this WIP website modeled after SecuroServ"
                : "Close this tab and try again from the launcher.";

            string body = $$"""
                <!doctype html>
                <html>
                <head>
                <meta charset="utf-8">
                <title>ViceStar</title>
                <style>
                  :root {font-family:Inter,system-ui,Avenir,Helvetica,Arial,sans-serif;}
                  body {background-color:#192b2f;margin:0;padding:0;display:grid;justify-content:center;}
                  .login--menu {display:grid;justify-content:center;}
                  .login--menu_info {display:grid;justify-content:center;width:500px;background-color:#0d0d0d;border-top:5px solid #c52622;margin-top:200px;}
                  .login--menu_logo {width:180px;margin-left:160px;margin-top:30px;}
                  .login--menu_login {color:#cbcbcb;text-align:center;font-weight:600;letter-spacing:3px;}
                  .login--menu_text {color:#cbcbcb;font-size:14px;line-height:1.6;text-align:left;width:380px;margin:0 0 10px 30px;}
                  .login--menu_subtext {color:#9a9a9a;font-size:13px;text-align:left;width:380px;margin:0 0 0 30px;line-height:1.5;}
                  .login--menu_bottom {display:flex;align-items:center;width:500px;margin-top:20px;margin-bottom:20px;}
                  .login--menu_bottom-text-version {color:#777676;margin-left:30px;font-size:14px;}
                  .login--menu_bottom-button {background-color:#c52622;border:none;color:#cbcbcb;height:30px;padding:0 14px;white-space:nowrap;margin-left:auto;margin-right:20px;font-weight:600;cursor:pointer;font-family:inherit;font-size:13px;text-decoration:none;display:inline-flex;align-items:center;}
                  .login--menu_bottom-button:hover {background-color:#631b1c;color:#c08d8a;}
                </style>
                </head>
                <body>
                  <div class="login--menu">
                    <div class="login--menu_info">
                      <img src="data:image/png;base64,{{LogoBase64}}" class="login--menu_logo" alt="SecuroServ" />
                      <h3 class="login--menu_login">SECUROSERV</h3>
                      <p class="login--menu_text">{{encodedMessage}}</p>
                      <p class="login--menu_subtext">{{WebUtility.HtmlEncode(subtext)}}</p>
                      <div class="login--menu_bottom">
                        <span class="login--menu_bottom-text-version">VERSION 1.2.5</span>
                        {{(ok ? "<a href=\"http://localhost:5173/?ceo\" class=\"login--menu_bottom-button\">Register as CEO</a>" : "")}}
                      </div>
                    </div>
                  </div>
                </body>
                </html>
                """;

            byte[] bytes = Encoding.UTF8.GetBytes(body);
            resp.StatusCode      = status;
            resp.ContentType     = "text/html; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes);
            resp.Close();
        }

        private async Task<LuaToolsAuthStatus> ExchangeCodeAsync(string code, string verifier)
        {
            var resp = await Http.SendAsync(new HttpRequestMessage(
                HttpMethod.Post,
                $"{SupabaseUrl}/auth/v1/token?grant_type=pkce")
            {
                Headers = { { "apikey", SupabaseAnon } },
                Content = JsonContent.Create(new
                {
                    auth_code     = code,
                    code_verifier = verifier
                })
            });

            if (!resp.IsSuccessStatusCode)
            {
                string detail = await resp.Content.ReadAsStringAsync();
                throw new Exception($"Token exchange returned HTTP {(int)resp.StatusCode}: {detail}");
            }

            var session = await resp.Content.ReadFromJsonAsync<SupabaseSession>()
                ?? throw new Exception("Could not parse the LuaTools login response.");

            return PersistSession(session);
        }

        private LuaToolsAuthStatus PersistSession(SupabaseSession session)
        {
            var stored = StoredFromSession(session);
            SaveSession(stored);
            return new(true, stored.DisplayName, stored.Email);
        }

        private static StoredSession StoredFromSession(SupabaseSession s)
        {
            string? displayName = s.User?.Metadata?.Claims?.GlobalName
                                  ?? s.User?.Metadata?.FullName
                                  ?? s.User?.Metadata?.Name;
            return new(s.AccessToken, s.RefreshToken,
                       NowUnix() + s.ExpiresIn, displayName, s.User?.Email);
        }

        private static StoredSession? LoadSession()
        {
            if (!File.Exists(SessionPath)) return null;
            try
            {
                byte[] encrypted = File.ReadAllBytes(SessionPath);
                byte[] plain     = ProtectedData.Unprotect(
                    encrypted, null, DataProtectionScope.CurrentUser);
                return JsonSerializer.Deserialize<StoredSession>(plain);
            }
            catch { return null; }
        }

        private static void SaveSession(StoredSession session)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SessionPath)!);
            byte[] plain     = JsonSerializer.SerializeToUtf8Bytes(session);
            byte[] encrypted = ProtectedData.Protect(
                plain, null, DataProtectionScope.CurrentUser);
            string tmp = SessionPath + ".tmp";
            File.WriteAllBytes(tmp, encrypted);
            File.Move(tmp, SessionPath, overwrite: true);
        }

        private static long NowUnix() =>
            DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        private static string Base64UrlEncode(byte[] bytes) =>
            Convert.ToBase64String(bytes)
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        private static bool IsAlphanumeric(string s)
        {
            foreach (char c in s)
                if (!char.IsAsciiLetterOrDigit(c)) return false;
            return true;
        }
    }
}
