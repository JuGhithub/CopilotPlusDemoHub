using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Service d'authentification Microsoft Azure OpenAI sécurisé, étanche et 100% éphémère en mémoire vive (RAM).
/// Dédié aux souscriptions Azure d'entreprise (ressource Azure OpenAI Service).
/// ZÉRO persistance sur disque, zéro registre, purge immédiate à la fermeture.
/// </summary>
public sealed class AzureOpenAiAuthSession
{
    private static readonly Lazy<AzureOpenAiAuthSession> _instance = new(() => new AzureOpenAiAuthSession());
    public static AzureOpenAiAuthSession Instance => _instance.Value;

    private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

    private string? _ephemeralApiKey;
    private string _endpoint = string.Empty;
    private string _deploymentName = "gpt-4o";
    private DateTime? _tokenExpiresAt;

    public event Action? AuthenticationStateChanged;

    public bool IsAuthenticated =>
        !string.IsNullOrEmpty(_ephemeralApiKey) &&
        (!_tokenExpiresAt.HasValue || DateTime.UtcNow < _tokenExpiresAt.Value);

    public string DeploymentName => _deploymentName;
    public string Endpoint => _endpoint;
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

    private AzureOpenAiAuthSession() { }

    /// <summary>
    /// Récupère la clé éphémère active si la session est valide.
    /// </summary>
    public string? GetEffectiveToken()
    {
        return IsAuthenticated ? _ephemeralApiKey : null;
    }

    /// <summary>
    /// Normalise l'URL du point de terminaison Azure OpenAI.
    /// </summary>
    public static string NormalizeEndpoint(string rawEndpoint, string deploymentName)
    {
        string trimmed = rawEndpoint.Trim().TrimEnd('/');
        if (trimmed.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        // Si l'utilisateur a entré "https://mon-instance.openai.azure.com"
        return $"{trimmed}/openai/deployments/{deploymentName}/chat/completions?api-version=2024-02-15-preview";
    }

    /// <summary>
    /// Valide en direct et active une session Azure OpenAI pour la durée choisie de la démo.
    /// Stockage strictement en mémoire vive (RAM uniquement).
    /// </summary>
    public async Task<(bool success, string? errorMessage)> ValidateAndSetEphemeralSessionAsync(
        string rawEndpoint,
        string deploymentName,
        string apiKey,
        TimeSpan sessionDuration = default,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawEndpoint))
        {
            return (false, "L'URL du point de terminaison Azure OpenAI est requise.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return (false, "La clé d'API Azure OpenAI est requise.");
        }

        string cleanDeployment = string.IsNullOrWhiteSpace(deploymentName) ? "gpt-4o" : deploymentName.Trim();
        string cleanKey = apiKey.Trim();
        string normalizedEndpoint = NormalizeEndpoint(rawEndpoint, cleanDeployment);

        if (sessionDuration <= TimeSpan.Zero)
        {
            sessionDuration = TimeSpan.FromHours(1);
        }

        try
        {
            // Vérification en direct par un test ping minimal vers Azure OpenAI
            using var req = new HttpRequestMessage(HttpMethod.Post, normalizedEndpoint);
            req.Headers.Add("api-key", cleanKey);

            var testPayload = new
            {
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
                return (false, $"Échec de validation Azure OpenAI (HTTP {(int)res.StatusCode}) : Vérifiez votre endpoint, clé et déploiement.");
            }

            // Enregistrement strictement en RAM
            _ephemeralApiKey = cleanKey;
            _endpoint = normalizedEndpoint;
            _deploymentName = cleanDeployment;
            _tokenExpiresAt = DateTime.UtcNow.Add(sessionDuration);

            AuthenticationStateChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Impossible de joindre le service Azure OpenAI : {ex.Message}");
        }
    }

    /// <summary>
    /// Déconnexion immédiate et purge totale de la mémoire vive.
    /// </summary>
    public void Disconnect()
    {
        _ephemeralApiKey = null;
        _tokenExpiresAt = null;
        _endpoint = string.Empty;
        AuthenticationStateChanged?.Invoke();
    }
}
