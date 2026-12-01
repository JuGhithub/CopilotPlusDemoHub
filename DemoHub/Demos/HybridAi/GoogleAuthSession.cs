using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Service d'authentification Google sécurisé, étanche et 100% éphémère en mémoire vive (RAM).
/// Conforme aux standards Google OAuth 2.0 PKCE (RFC 8252, RFC 7636) et sessions éphémères.
/// ZÉRO persistance sur disque, zéro stockage en base de registre, purge automatique.
/// </summary>
public sealed class GoogleAuthSession
{
    private static readonly Lazy<GoogleAuthSession> _instance = new(() => new GoogleAuthSession());
    public static GoogleAuthSession Instance => _instance.Value;

    private static readonly HttpClient _authHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

    // Stockage strictement en mémoire volatile (RAM)
    private string? _ephemeralToken;
    private DateTime? _tokenExpiresAt;
    private bool _isApiKey;
    private string _authMethod = "None";
    private string _activeModel = "gemini-1.5-flash";
    private string _activeApiVersion = "v1";

    public event Action? AuthenticationStateChanged;

    public bool IsAuthenticated =>
        !string.IsNullOrEmpty(_ephemeralToken) &&
        (!_tokenExpiresAt.HasValue || DateTime.UtcNow < _tokenExpiresAt.Value);

    public string AuthMethod => _authMethod;
    public bool IsApiKey => _isApiKey;
    public string ActiveModel
    {
        get => _activeModel;
        set => _activeModel = value;
    }
    public string ActiveApiVersion
    {
        get => _activeApiVersion;
        set => _activeApiVersion = value;
    }
    public DateTime? TokenExpiresAt => _tokenExpiresAt;

    public TimeSpan RemainingTime =>
        (_tokenExpiresAt.HasValue && _tokenExpiresAt.Value > DateTime.UtcNow)
            ? (_tokenExpiresAt.Value - DateTime.UtcNow)
            : TimeSpan.Zero;

    public string RemainingTimeFormatted
    {
        get
        {
            if (!IsAuthenticated) return "Expiré";
            if (!_tokenExpiresAt.HasValue) return "Session active";
            var rem = RemainingTime;
            if (rem.TotalHours >= 1)
            {
                return $"{(int)rem.TotalHours}h {rem.Minutes:D2}m {rem.Seconds:D2}s";
            }
            return $"{rem.Minutes:D2}m {rem.Seconds:D2}s";
        }
    }

    private GoogleAuthSession() { }

    /// <summary>
    /// Récupère le jeton éphémère actif si la session est valide.
    /// </summary>
    public string? GetEffectiveToken()
    {
        return IsAuthenticated ? _ephemeralToken : null;
    }

    /// <summary>
    /// Valide en direct et active un jeton éphémère ou clé d'API pour la durée choisie de la démo.
    /// Stockage strictement en mémoire vive (aucune écriture disque).
    /// </summary>
    public async Task<(bool success, string? errorMessage)> ValidateAndSetEphemeralTokenAsync(
        string tokenOrKey,
        TimeSpan sessionDuration,
        bool isApiKey = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tokenOrKey))
        {
            return (false, "Le jeton ou la clé d'authentification ne peut pas être vide.");
        }

        string cleanToken = tokenOrKey.Trim();

        try
        {
            // Vérification en direct auprès de l'API Google Generative Language (v1 prioritaire puis v1beta)
            string discoveredApiVersion = "v1";
            string resJson = string.Empty;
            HttpResponseMessage? res = null;

            string[] apiVersionsToTry = { "v1", "v1beta" };
            foreach (var apiVer in apiVersionsToTry)
            {
                string testUrl = isApiKey
                    ? $"https://generativelanguage.googleapis.com/{apiVer}/models?key={cleanToken}"
                    : $"https://generativelanguage.googleapis.com/{apiVer}/models";

                using var req = new HttpRequestMessage(HttpMethod.Get, testUrl);
                if (isApiKey)
                {
                    req.Headers.Add("x-goog-api-key", cleanToken);
                }
                else
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanToken);
                }

                var testRes = await _authHttpClient.SendAsync(req, cancellationToken);
                if (testRes.IsSuccessStatusCode)
                {
                    discoveredApiVersion = apiVer;
                    resJson = await testRes.Content.ReadAsStringAsync(cancellationToken);
                    res = testRes;
                    break;
                }
                else if (res == null)
                {
                    res = testRes;
                }
            }

            if (res == null || !res.IsSuccessStatusCode)
            {
                string errBody = res != null ? await res.Content.ReadAsStringAsync(cancellationToken) : "Inaccessible";
                int code = res != null ? (int)res.StatusCode : 0;
                return (false, $"Échec de validation Google (HTTP {code}) : Clé ou jeton invalide.");
            }

            string discoveredModel = "gemini-1.5-flash";
            try
            {
                using var doc = JsonDocument.Parse(resJson);
                if (doc.RootElement.TryGetProperty("models", out var modelsArr))
                {
                    var available = new System.Collections.Generic.List<string>();
                    foreach (var m in modelsArr.EnumerateArray())
                    {
                        if (m.TryGetProperty("name", out var nElem))
                        {
                            string rawName = nElem.GetString() ?? string.Empty;
                            string cleanName = rawName.StartsWith("models/") ? rawName.Substring(7) : rawName;

                            bool supportsGenerate = false;
                            if (m.TryGetProperty("supportedGenerationMethods", out var methods))
                            {
                                foreach (var method in methods.EnumerateArray())
                                {
                                    if (string.Equals(method.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
                                    {
                                        supportsGenerate = true;
                                        break;
                                    }
                                }
                            }

                            if (supportsGenerate)
                            {
                                available.Add(cleanName);
                            }
                        }
                    }

                    string[] preferred = { "gemini-1.5-flash", "gemini-1.5-pro", "gemini-2.0-flash", "gemini-2.0-flash-exp", "gemini-1.5-flash-latest", "gemini-1.5-flash-002", "gemini-1.5-flash-001", "gemini-2.5-flash", "gemini-1.5-pro-latest" };
                    foreach (var pref in preferred)
                    {
                        if (available.Exists(a => string.Equals(a, pref, StringComparison.OrdinalIgnoreCase)))
                        {
                            discoveredModel = pref;
                            break;
                        }
                    }

                    if (available.Count > 0 && !available.Exists(a => string.Equals(a, discoveredModel, StringComparison.OrdinalIgnoreCase)))
                    {
                        discoveredModel = available[0];
                    }
                }
            }
            catch
            {
                // Fallback par défaut silencieux
            }

            // Enregistrement strictement en RAM
            _ephemeralToken = cleanToken;
            _activeModel = discoveredModel;
            _activeApiVersion = discoveredApiVersion;
            _isApiKey = isApiKey;
            _tokenExpiresAt = DateTime.UtcNow.Add(sessionDuration);
            _authMethod = isApiKey ? "SessionKey" : "BearerToken";

            AuthenticationStateChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Impossible de joindre les serveurs d'authentification Google : {ex.Message}");
        }
    }

    /// <summary>
    /// Authentification officielle Google OAuth 2.0 PKCE pour application native (RFC 8252).
    /// Lance le navigateur par défaut, capture le code via loopback local éphémère et échange le token.
    /// </summary>
    public async Task<(bool success, string? errorMessage)> AuthenticateViaOAuthPkceAsync(
        string clientId,
        string? clientSecret = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return (false, "Le Client ID Google Cloud OAuth est requis pour le flux OAuth PKCE.");
        }

        int port = GetAvailableLoopbackPort();
        string redirectUri = $"http://127.0.0.1:{port}/oauth2callback/";

        // 1. Génération PKCE (RFC 7636)
        byte[] verifierBytes = new byte[32];
        RandomNumberGenerator.Fill(verifierBytes);
        string codeVerifier = Base64UrlEncode(verifierBytes);
        byte[] challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        string codeChallenge = Base64UrlEncode(challengeBytes);

        // 2. Démarrage du listener local éphémère
        using var listener = new HttpListener();
        listener.Prefixes.Add(redirectUri);
        try
        {
            listener.Start();
        }
        catch (Exception ex)
        {
            return (false, $"Impossible d'ouvrir le port local pour le retour OAuth : {ex.Message}");
        }

        // 3. Construction de l'URL Google OAuth 2.0
        string authUrl = $"https://accounts.google.com/o/oauth2/v2/auth?" +
                         $"client_id={Uri.EscapeDataString(clientId.Trim())}&" +
                         $"redirect_uri={Uri.EscapeDataString(redirectUri)}&" +
                         $"response_type=code&" +
                         $"scope={Uri.EscapeDataString("https://www.googleapis.com/auth/generative-language")}&" +
                         $"code_challenge={codeChallenge}&" +
                         $"code_challenge_method=S256&" +
                         $"access_type=offline&" +
                         $"prompt=select_account";

        // 4. Ouverture du navigateur par défaut de l'utilisateur
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = authUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            listener.Stop();
            return (false, $"Impossible d'ouvrir le navigateur : {ex.Message}");
        }

        // 5. Attente de la redirection utilisateur (avec timeout de 2 minutes)
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromMinutes(2));

        string authCode;
        try
        {
            var contextTask = listener.GetContextAsync();
            var completedTask = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, cts.Token));
            if (completedTask != contextTask)
            {
                listener.Stop();
                return (false, "Délai d'attente d'authentification dépassé (2 minutes).");
            }

            var context = await contextTask;
            var query = context.Request.QueryString;
            authCode = query["code"] ?? string.Empty;
            string? error = query["error"];

            // Réponse élégante affichée dans le navigateur
            string responseHtml = string.IsNullOrEmpty(error) && !string.IsNullOrEmpty(authCode)
                ? "<html><body style='font-family:Segoe UI,sans-serif;background:#060a12;color:#38bdf8;text-align:center;padding:60px;'>" +
                  "<h1 style='color:#34d399;'>Connexion Google réussie !</h1>" +
                  "<p style='color:#94a3b8;font-size:16px;'>Le jeton éphémère a été transmis en toute sécurité à l'application Copilot+ Demo Hub.<br>Vous pouvez fermer cet onglet.</p>" +
                  "</body></html>"
                : $"<html><body style='font-family:Segoe UI,sans-serif;background:#060a12;color:#ef4444;text-align:center;padding:60px;'>" +
                  $"<h1>Échec d'authentification</h1><p>{error ?? "Code manquant"}</p></body></html>";

            byte[] buffer = Encoding.UTF8.GetBytes(responseHtml);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.OutputStream.Write(buffer, 0, buffer.Length);
            context.Response.OutputStream.Close();

            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(authCode))
            {
                return (false, $"Autorisation refusée par Google : {error ?? "Code d'autorisation manquant"}");
            }
        }
        finally
        {
            try { listener.Stop(); } catch { }
        }

        // 6. Échange du code d'autorisation contre un Access Token Google OAuth 2.0
        try
        {
            var tokenRequestParams = new System.Collections.Generic.Dictionary<string, string>
            {
                { "client_id", clientId.Trim() },
                { "code", authCode },
                { "code_verifier", codeVerifier },
                { "grant_type", "authorization_code" },
                { "redirect_uri", redirectUri }
            };

            if (!string.IsNullOrWhiteSpace(clientSecret))
            {
                tokenRequestParams["client_secret"] = clientSecret.Trim();
            }

            using var tokenReqContent = new FormUrlEncodedContent(tokenRequestParams);
            using var tokenResponse = await _authHttpClient.PostAsync("https://oauth2.googleapis.com/token", tokenReqContent, cancellationToken);
            string tokenJson = await tokenResponse.Content.ReadAsStringAsync(cancellationToken);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                return (false, $"Échec d'échange OAuth : {tokenJson}");
            }

            using var doc = JsonDocument.Parse(tokenJson);
            string accessToken = doc.RootElement.GetProperty("access_token").GetString() ?? string.Empty;
            int expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;

            if (string.IsNullOrEmpty(accessToken))
            {
                return (false, "Réponse Google OAuth invalide (aucun access_token retourné).");
            }

            // Enregistrement éphémère en mémoire vive
            _ephemeralToken = accessToken;
            _isApiKey = false;
            _tokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(300, expiresIn - 60));
            _authMethod = "OAuth_PKCE";

            AuthenticationStateChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Erreur lors de la négociation du jeton : {ex.Message}");
        }
    }

    /// <summary>
    /// Déconnexion immédiate et purge intégrale de la mémoire vive.
    /// </summary>
    public void Disconnect()
    {
        _ephemeralToken = null;
        _tokenExpiresAt = null;
        _isApiKey = false;
        _authMethod = "None";
        AuthenticationStateChanged?.Invoke();
    }

    private static int GetAvailableLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string Base64UrlEncode(byte[] input)
    {
        return Convert.ToBase64String(input)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
