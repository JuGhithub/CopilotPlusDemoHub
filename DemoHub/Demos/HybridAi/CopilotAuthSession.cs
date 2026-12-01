using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Service d'authentification Microsoft Copilot / OpenAI Frontier sécurisé, étanche et 100% éphémère en mémoire vive (RAM).
/// Permet la configuration de jetons éphémères (OpenAI GPT-4o, Azure OpenAI, ou Microsoft Copilot API).
/// ZÉRO persistance sur disque, zéro registre, purge immédiate à la fermeture.
/// </summary>
public sealed class CopilotAuthSession
{
    private static readonly Lazy<CopilotAuthSession> _instance = new(() => new CopilotAuthSession());
    public static CopilotAuthSession Instance => _instance.Value;

    private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

    private string? _ephemeralToken;
    private string? _endpoint;
    private string _model = "gpt-4o";
    private DateTime? _tokenExpiresAt;
    private string _authMethod = "None";

    public event Action? AuthenticationStateChanged;

    public bool IsAuthenticated =>
        !string.IsNullOrEmpty(_ephemeralToken) &&
        (!_tokenExpiresAt.HasValue || DateTime.UtcNow < _tokenExpiresAt.Value);

    public string AuthMethod => _authMethod;
    public string Model => _model;
    public string Endpoint => !string.IsNullOrWhiteSpace(_endpoint) ? _endpoint : "https://api.openai.com/v1/chat/completions";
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

    private CopilotAuthSession() { }

    /// <summary>
    /// Récupère le jeton éphémère actif si la session est valide.
    /// </summary>
    public string? GetEffectiveToken()
    {
        return IsAuthenticated ? _ephemeralToken : null;
    }

    /// <summary>
    /// Valide en direct et active un jeton éphémère pour la durée choisie de la démo.
    /// Stockage strictement en mémoire vive (aucune écriture disque).
    /// </summary>
    public async Task<(bool success, string? errorMessage)> ValidateAndSetEphemeralTokenAsync(
        string tokenOrKey,
        string? customEndpoint = null,
        string? model = null,
        TimeSpan sessionDuration = default,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tokenOrKey))
        {
            return (false, "Le jeton ou la clé d'authentification ne peut pas être vide.");
        }

        if (sessionDuration <= TimeSpan.Zero)
        {
            sessionDuration = TimeSpan.FromHours(1);
        }

        string cleanToken = tokenOrKey.Trim();
        string cleanModel = string.IsNullOrWhiteSpace(model) ? "gpt-4o" : model.Trim();
        string targetEndpoint = string.IsNullOrWhiteSpace(customEndpoint)
            ? "https://api.openai.com/v1/chat/completions"
            : customEndpoint.Trim();

        bool isAzure = targetEndpoint.Contains("openai.azure.com", StringComparison.OrdinalIgnoreCase);
        if (isAzure && !targetEndpoint.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            string baseUri = targetEndpoint.TrimEnd('/');
            targetEndpoint = $"{baseUri}/openai/deployments/{cleanModel}/chat/completions?api-version=2024-02-15-preview";
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, targetEndpoint);
            if (isAzure)
            {
                req.Headers.Add("api-key", cleanToken);
            }
            else
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanToken);
            }

            // Payload minimal pour tester la validité du jeton
            var testPayload = new
            {
                model = cleanModel,
                messages = new[]
                {
                    new { role = "user", content = "ping" }
                },
                max_tokens = 2
            };

            req.Content = new StringContent(JsonSerializer.Serialize(testPayload), Encoding.UTF8, "application/json");

            using var res = await _httpClient.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                string errBody = await res.Content.ReadAsStringAsync(cancellationToken);
                return (false, $"Échec de validation Frontier (HTTP {(int)res.StatusCode}) : Clé ou jeton invalide.");
            }

            // Enregistrement strictement en RAM
            _ephemeralToken = cleanToken;
            _endpoint = targetEndpoint;
            _model = cleanModel;
            _tokenExpiresAt = DateTime.UtcNow.Add(sessionDuration);
            _authMethod = isAzure ? "AzureOpenAI" : "OpenAI_Copilot";

            AuthenticationStateChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Impossible de joindre le point de terminaison Frontier : {ex.Message}");
        }
    }

    /// <summary>
    /// Déconnexion immédiate et purge totale de la mémoire vive.
    /// </summary>
    public void Disconnect()
    {
        _ephemeralToken = null;
        _tokenExpiresAt = null;
        _endpoint = null;
        _authMethod = "None";
        AuthenticationStateChanged?.Invoke();
    }
}
