using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CopilotPlusDemoHub.Core;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Contrat abstrait pour tous les moteurs d'inférence (Local SLM, Frontier Cloud).
/// </summary>
public interface IInferenceProvider
{
    string ProviderId { get; }
    string ProviderName { get; }
    string SupportedModel { get; }
    bool IsLocal { get; }
    ProviderConnectionState ConnectionState { get; }
    string ConnectionDetails { get; }

    Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default);
    Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default);
    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Fournisseur d'inférence locale exécuté sur le silicium du Copilot+ PC (Foundry Local).
/// </summary>
public sealed class LocalInferenceProvider : IInferenceProvider
{
    private readonly FoundryClient _foundryClient;
    private readonly Func<string> _getEffectiveDeviceFunc;

    public string ProviderId => "local_foundry";
    public string ProviderName => "Microsoft Foundry Local";
    public string SupportedModel => "Phi-4-mini (3.8B)";
    public bool IsLocal => true;
    public ProviderConnectionState ConnectionState => ProviderConnectionState.Connected;
    public string ConnectionDetails => "Inférence locale confinée (NPU/GPU/CPU)";

    public LocalInferenceProvider(FoundryClient foundryClient, Func<string>? getEffectiveDeviceFunc = null)
    {
        _foundryClient = foundryClient;
        _getEffectiveDeviceFunc = getEffectiveDeviceFunc ?? (() => "NPU");
    }

    public async Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        string device = request.TargetDevice ?? _getEffectiveDeviceFunc();
        string preferredModel = !string.IsNullOrWhiteSpace(request.PreferredLocalModel)
            ? request.PreferredLocalModel
            : "phi-4-mini";

        try
        {
            var model = await _foundryClient.GetBestModelAsync(preferredModel, device, cancellationToken);
            var result = await _foundryClient.AskAsync(
                model: model,
                systemPrompt: string.IsNullOrWhiteSpace(request.SystemPrompt)
                    ? "Tu es un assistant technique local haute performance. Règle absolue : réponds exclusivement en français."
                    : request.SystemPrompt,
                userPrompt: request.Prompt,
                temperature: request.Temperature,
                maxTokens: request.MaxTokens,
                cancellationToken: cancellationToken);

            sw.Stop();

            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = !string.IsNullOrWhiteSpace(request.PreferredLocalModel) ? request.PreferredLocalModel : result.ModelId,
                Content = result.Content,
                InputTokens = result.PromptTokens,
                OutputTokens = result.CompletionTokens,
                LatencyMilliseconds = result.LatencyMilliseconds,
                IsLocal = true,
                BytesSent = 0,
                Success = result.Successful,
                ErrorMessage = result.Successful ? null : "Erreur retournée par Foundry Local"
            };
        }
        catch (Exception ex)
        {
            sw.Stop();

            // Repli automatique : si le NPU échoue en raison de la limite matérielle (NPUW_LLM_MAX_PROMPT_LEN 4096), basculer sur GPU
            if (device.Equals("NPU", StringComparison.OrdinalIgnoreCase) &&
                (ex.Message.Contains("NPUW_LLM_MAX_PROMPT_LEN", StringComparison.OrdinalIgnoreCase) ||
                 ex.Message.Contains("longer than configured", StringComparison.OrdinalIgnoreCase) ||
                 ex.Message.Contains("shorten", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var fallbackModel = await _foundryClient.GetBestModelAsync(preferredModel, "GPU", cancellationToken);
                    var fallbackResult = await _foundryClient.AskAsync(fallbackModel, request.SystemPrompt, request.Prompt, request.Temperature, request.MaxTokens, cancellationToken);
                    return new InferenceResult
                    {
                        ProviderName = ProviderName,
                        ModelName = !string.IsNullOrWhiteSpace(request.PreferredLocalModel) ? request.PreferredLocalModel : fallbackResult.ModelId,
                        Content = fallbackResult.Content,
                        InputTokens = fallbackResult.PromptTokens,
                        OutputTokens = fallbackResult.CompletionTokens,
                        LatencyMilliseconds = fallbackResult.LatencyMilliseconds,
                        IsLocal = true,
                        BytesSent = 0,
                        Success = fallbackResult.Successful,
                        ErrorMessage = null
                    };
                }
                catch { }
            }

            int estimatedIn = (request.Prompt.Length + (request.SystemPrompt?.Length ?? 0)) / 4;

            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = $"{preferredModel} ({device})",
                Content = $"[Avertissement Local] Impossible d'exécuter l'inférence via Foundry Local ({preferredModel}) : {ex.Message}\n💡 Vérifiez que le modèle '{preferredModel}' est chargé dans Foundry Local ou sélectionnez Phi-4-mini.",
                InputTokens = estimatedIn,
                OutputTokens = 0,
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = true,
                BytesSent = 0,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        return await _foundryClient.IsServerAvailableAsync(cancellationToken);
    }

    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>
/// Classe de base pour les fournisseurs Frontier Cloud (Gemini, Copilot, Azure OpenAI, Claude).
/// </summary>
public abstract class FrontierProviderBase : IInferenceProvider
{
    public abstract string ProviderId { get; }
    public abstract string ProviderName { get; }
    public abstract string SupportedModel { get; }
    public bool IsLocal => false;

    public virtual ProviderConnectionState ConnectionState { get; protected set; } = ProviderConnectionState.NotConfigured;
    public virtual string ConnectionDetails { get; protected set; } = "Non configuré (Requiert authentification moderne)";

    public virtual async Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        await Task.Delay(350, cancellationToken);

        bool isBankingCase = request.Prompt.Contains("WalletService", StringComparison.OrdinalIgnoreCase) ||
                             request.Prompt.Contains("DebitAndTransfer", StringComparison.OrdinalIgnoreCase);

        string responseContent;
        if (isBankingCase)
        {
            responseContent =
                $"--- [RAPPORT D'EXPERTISE ARCHITECTURALE FRONTIER - {ProviderName.ToUpperInvariant()}] ---\n\n" +
                "1. 🚨 Faille Critique TOCTOU (Race Condition de Solde) :\n" +
                "   Entre la vérification 'user.Balance < amount' et la soustraction, deux requêtes parallèles sur le même compte peuvent être validées simultanément, créant un solde négatif (double dépense / double spending).\n\n" +
                "2. ⚡ Rupture de Cohérence Distribuée (Dual-Write Problem) :\n" +
                "   Si l'API bancaire externe réussit mais que 'SaveChangesAsync()' échoue (crash BD, timeout réseau), l'argent est parti chez le destinataire mais jamais décompté dans la base locale.\n\n" +
                "3. 🔑 Absence de Clé d'Idempotence :\n" +
                "   L'appel HTTP ne transmet aucun en-tête 'Idempotency-Key'. En cas de coupure réseau suivie d'un retry automatique, le client est débité deux fois.\n\n" +
                "4. 💡 Architecture Cible Recommandée (Pattern Outbox & Verrouillage Optimiste) :\n" +
                "   - Verrou pessimiste (SELECT FOR UPDATE) ou contrôle optimiste via 'RowVersion' sur User.\n" +
                "   - Transaction distribuée sécurisée par Transactional Outbox Pattern.\n" +
                "   - Génération d'une clé d'idempotence UUID transmise à la passerelle bancaire avec politique de compensation (Saga).";
        }
        else
        {
            responseContent = $"[Analyse Approfondie Frontier - {ProviderName}] L'analyse croisée du code confirme la complétude technique et la conformité aux standards d'ingénierie logicielle.";
        }

        return new InferenceResult
        {
            ProviderName = ProviderName,
            ModelName = SupportedModel,
            Content = responseContent,
            InputTokens = request.Prompt.Length / 4,
            OutputTokens = responseContent.Length / 4,
            LatencyMilliseconds = 350,
            IsLocal = false,
            BytesSent = Encoding.UTF8.GetByteCount(request.Prompt),
            Success = true,
            ErrorMessage = null
        };
    }

    public virtual async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(400, cancellationToken);
        return ConnectionState == ProviderConnectionState.Connected;
    }

    public virtual async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionState = ProviderConnectionState.Connecting;
        ConnectionDetails = "Initialisation de la négociation sécurisée...";
        await Task.Delay(600, cancellationToken);

        // Reste en NotConfigured / Info car les clés et tokens réels ne sont pas encore demandés (Règle 8 & 11)
        ConnectionState = ProviderConnectionState.NotConfigured;
        ConnectionDetails = "Prêt pour intégration OAuth / Credential Locker.";
    }

    public virtual Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionState = ProviderConnectionState.Disconnected;
        ConnectionDetails = "Déconnecté";
        return Task.CompletedTask;
    }
}

/// <summary>
/// Fournisseur Frontier Google Gemini avec support du déport réel via GoogleAuthSession (OAuth 2.0 PKCE / Session éphémère).
/// </summary>
public sealed class GeminiProvider : FrontierProviderBase
{
    private static readonly HttpClient _geminiHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(75) };
    private static (System.Collections.Generic.List<string> models, string apiVersion)? _cachedModelsResult;
    private static string? _cachedToken;

    public override string ProviderId => "google_gemini";
    public override string ProviderName => "Google Gemini";
    public override string SupportedModel => GoogleAuthSession.Instance.IsAuthenticated
        ? $"Google {GoogleAuthSession.Instance.ActiveModel}"
        : "Gemini 2.0 / 1.5 Flash";

    public override ProviderConnectionState ConnectionState =>
        GoogleAuthSession.Instance.IsAuthenticated
            ? ProviderConnectionState.Connected
            : ProviderConnectionState.NotConfigured;

    public override string ConnectionDetails =>
        GoogleAuthSession.Instance.IsAuthenticated
            ? $"Session Cloud active ({GoogleAuthSession.Instance.RemainingTimeFormatted} restantes)"
            : "Non authentifié (Mode simulation démo étanche)";

    private async Task<(System.Collections.Generic.List<string> models, string apiVersion)> DiscoverLiveModelsAsync(string token, bool isApiKey, CancellationToken cancellationToken)
    {
        if (_cachedModelsResult != null && _cachedToken == token)
        {
            return _cachedModelsResult.Value;
        }

        string[] versions = { "v1", "v1beta" };
        foreach (var ver in versions)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"https://generativelanguage.googleapis.com/{ver}/models");
                if (isApiKey)
                {
                    req.Headers.Add("x-goog-api-key", token);
                }
                else
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }

                using var listCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                listCts.CancelAfter(TimeSpan.FromSeconds(10));

                using var res = await _geminiHttpClient.SendAsync(req, listCts.Token);
                if (res.IsSuccessStatusCode)
                {
                    string json = await res.Content.ReadAsStringAsync(cancellationToken);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("models", out var modelsElem))
                    {
                        var list = new System.Collections.Generic.List<string>();
                        foreach (var m in modelsElem.EnumerateArray())
                        {
                            bool canGenerate = false;
                            if (m.TryGetProperty("supportedGenerationMethods", out var methods))
                            {
                                foreach (var meth in methods.EnumerateArray())
                                {
                                    if (string.Equals(meth.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
                                    {
                                        canGenerate = true;
                                        break;
                                    }
                                }
                            }

                            if (canGenerate && m.TryGetProperty("name", out var nameElem))
                            {
                                string? n = nameElem.GetString();
                                if (!string.IsNullOrEmpty(n))
                                {
                                    list.Add(n);
                                }
                            }
                        }

                        if (list.Count > 0)
                        {
                            _cachedModelsResult = (list, ver);
                            _cachedToken = token;
                            return (list, ver);
                        }
                    }
                }
            }
            catch
            {
                // Continuer vers la version suivante
            }
        }

        return (new System.Collections.Generic.List<string>(), "v1");
    }

    private static int GetGeminiModelPriority(string m)
    {
        string lower = m.ToLowerInvariant();
        if (lower.EndsWith("gemini-2.5-flash")) return 1;
        if (lower.EndsWith("gemini-2.5-flash-lite")) return 2;
        if (lower.EndsWith("gemini-2.5-pro")) return 3;
        if (lower.Contains("2.5-flash-lite")) return 4;
        if (lower.Contains("2.5-flash")) return 5;
        if (lower.Contains("2.5-pro")) return 6;
        if (lower.Contains("1.5-flash")) return 7;
        if (lower.Contains("1.5-pro")) return 8;
        if (lower.Contains("2.0-flash")) return 9;
        if (lower.Contains("flash")) return 10;
        if (lower.Contains("pro")) return 12;
        if (lower.Contains("gemma")) return 20;
        return 50;
    }

    public override async Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        string? token = GoogleAuthSession.Instance.GetEffectiveToken()
                        ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        // Si aucun jeton de session éphémère n'est actif, repli démo
        if (string.IsNullOrWhiteSpace(token))
        {
            return await base.InferAsync(request, cancellationToken);
        }

        var sw = Stopwatch.StartNew();
        try
        {
            bool isApiKey = GoogleAuthSession.Instance.IsAuthenticated
                ? GoogleAuthSession.Instance.IsApiKey
                : true;

            var payload = new
            {
                systemInstruction = new
                {
                    parts = new[] { new { text = string.IsNullOrWhiteSpace(request.SystemPrompt) ? "Tu es un expert senior en ingénierie logicielle." : request.SystemPrompt } }
                },
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[] { new { text = request.Prompt } }
                    }
                },
                generationConfig = new
                {
                    temperature = request.Temperature,
                    maxOutputTokens = request.MaxTokens
                }
            };

            string json = JsonSerializer.Serialize(payload);

            // 1. Découverte dynamique en direct des modèles autorisés sur ce compte via ListModels
            var (liveModels, liveApiVersion) = await DiscoverLiveModelsAsync(token, isApiKey, cancellationToken);

            // 2. Construction de la file d'attente des requêtes par ordre de priorité
            var candidateCalls = new System.Collections.Generic.List<(string ver, string model)>();

            if (liveModels.Count > 0)
            {
                // Filtrer rigoureusement les modèles texte uniquement (exclure images/vision/preview-image qui ont un quota de 0 sur free tier)
                var textModels = liveModels
                    .Where(m =>
                        !m.Contains("image", StringComparison.OrdinalIgnoreCase) &&
                        !m.Contains("vision", StringComparison.OrdinalIgnoreCase) &&
                        !m.Contains("embedding", StringComparison.OrdinalIgnoreCase) &&
                        !m.Contains("banana", StringComparison.OrdinalIgnoreCase) &&
                        !m.Contains("audio", StringComparison.OrdinalIgnoreCase) &&
                        !m.Contains("aqa", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(m => GetGeminiModelPriority(m))
                    .Take(5)
                    .ToList();

                foreach (var lm in textModels)
                {
                    string clean = lm.StartsWith("models/") ? lm.Substring(7) : lm;
                    candidateCalls.Add((liveApiVersion, clean));
                    if (liveApiVersion != "v1") candidateCalls.Add(("v1", clean));
                    if (liveApiVersion != "v1beta") candidateCalls.Add(("v1beta", clean));
                }
            }

            // Fallback avec nos couples officiels GA et beta
            candidateCalls.Add(("v1", "gemini-2.5-flash"));
            candidateCalls.Add(("v1", "gemini-2.5-flash-lite"));
            candidateCalls.Add(("v1", "gemini-2.0-flash"));
            candidateCalls.Add(("v1", "gemini-1.5-flash"));
            candidateCalls.Add(("v1", "gemini-2.5-pro"));
            candidateCalls.Add(("v1", "gemini-1.5-pro"));
            candidateCalls.Add(("v1beta", "gemini-2.5-flash"));
            candidateCalls.Add(("v1beta", "gemini-2.5-flash-lite"));
            candidateCalls.Add(("v1beta", "gemini-2.0-flash"));
            candidateCalls.Add(("v1beta", "gemini-1.5-flash-latest"));
            candidateCalls.Add(("v1beta", "gemini-1.5-pro-latest"));

            int lastStatusCode = 0;
            string lastError = string.Empty;

            var tried = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (apiVersion, modelName) in candidateCalls)
            {
                string comboKey = $"{apiVersion}/{modelName}";
                if (tried.Contains(comboKey)) continue;
                tried.Add(comboKey);

                // URL normalisée Google
                string url = $"https://generativelanguage.googleapis.com/{apiVersion}/models/{modelName}:generateContent";

                using var reqMsg = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };

                if (isApiKey)
                {
                    reqMsg.Headers.Add("x-goog-api-key", token);
                }
                else
                {
                    reqMsg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }

                HttpResponseMessage response;
                string responseBody;

                try
                {
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    attemptCts.CancelAfter(TimeSpan.FromSeconds(45));

                    response = await _geminiHttpClient.SendAsync(reqMsg, attemptCts.Token);
                    responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    lastStatusCode = 408;
                    lastError = $"Le modèle {modelName} ({apiVersion}) a dépassé le délai de réponse (45s). Bascule vers le modèle suivant...";
                    continue;
                }
                catch (HttpRequestException ex)
                {
                    lastStatusCode = 503;
                    lastError = $"Erreur de transport réseau ({modelName}) : {ex.Message}";
                    continue;
                }

                if (response.IsSuccessStatusCode)
                {
                    sw.Stop();
                    GoogleAuthSession.Instance.ActiveApiVersion = apiVersion;
                    GoogleAuthSession.Instance.ActiveModel = modelName;

                    using var doc = JsonDocument.Parse(responseBody);
                    string outputText = doc.RootElement
                        .GetProperty("candidates")[0]
                        .GetProperty("content")
                        .GetProperty("parts")[0]
                        .GetProperty("text").GetString() ?? string.Empty;

                    int inTokens = 0, outTokens = 0;
                    if (doc.RootElement.TryGetProperty("usageMetadata", out var usage))
                    {
                        if (usage.TryGetProperty("promptTokenCount", out var pTokens)) inTokens = pTokens.GetInt32();
                        if (usage.TryGetProperty("candidatesTokenCount", out var cTokens)) outTokens = cTokens.GetInt32();
                    }

                    return new InferenceResult
                    {
                        ProviderName = ProviderName,
                        ModelName = $"Google {modelName} ({apiVersion})",
                        Content = outputText,
                        InputTokens = inTokens > 0 ? inTokens : request.Prompt.Length / 4,
                        OutputTokens = outTokens > 0 ? outTokens : outputText.Length / 4,
                        LatencyMilliseconds = sw.ElapsedMilliseconds,
                        IsLocal = false,
                        BytesSent = Encoding.UTF8.GetByteCount(request.Prompt),
                        Success = true
                    };
                }

                lastStatusCode = (int)response.StatusCode;
                lastError = responseBody;

                // Si c'est 404 (non présent dans cette version d'API) ou 429 (quota ou limite spécifique à ce modèle), continuer sur le modèle suivant
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound ||
                    response.StatusCode == (System.Net.HttpStatusCode)429)
                {
                    continue;
                }

                // Pour toute autre erreur d'authentification bloquante (401 clé invalide, 403 compte bloqué), arrêter
                break;
            }

            sw.Stop();
            string quotaNotice = lastStatusCode == 429
                ? "\n\n⚠️ [Limite de Quota Google AI Studio Free Tier] Votre clé a atteint la limite de requêtes par minute ou par jour autorisée par Google pour le modèle testé. Si vous utilisez le palier gratuit, Google limite le débit. Vous pouvez également tester Microsoft Copilot / OpenAI dans la modale d'authentification."
                : string.Empty;

            string diagModels = liveModels.Count > 0 
                ? $"\n\n[Diagnostic de votre compte Google] Modèles autorisés pour votre clé ({liveApiVersion}) : {string.Join(", ", liveModels)}"
                : "\n\n[Diagnostic] Aucun modèle generateContent n'a été retourné par ListModels pour cette clé.";

            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = $"[Erreur API Google Gemini] HTTP {lastStatusCode} : {lastError}{quotaNotice}{diagModels}",
                IsLocal = false,
                Success = false,
                ErrorMessage = $"HTTP {lastStatusCode}"
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = $"[Échec de communication Google Gemini] {ex.Message}",
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = false,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public override Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(GoogleAuthSession.Instance.IsAuthenticated);
    }

    public override Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        GoogleAuthSession.Instance.Disconnect();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Fournisseur Frontier Microsoft Copilot / GPT-4o avec support du déport réel via CopilotAuthSession.
/// </summary>
public sealed class CopilotProvider : FrontierProviderBase
{
    private static readonly HttpClient _copilotHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

    public override string ProviderId => "ms_copilot";
    public override string ProviderName => "Microsoft Copilot";
    public override string SupportedModel => CopilotAuthSession.Instance.IsAuthenticated
        ? $"Frontier Reasoning ({CopilotAuthSession.Instance.Model})"
        : "Frontier Reasoning / GPT-4o";

    public override ProviderConnectionState ConnectionState =>
        CopilotAuthSession.Instance.IsAuthenticated
            ? ProviderConnectionState.Connected
            : ProviderConnectionState.NotConfigured;

    public override string ConnectionDetails =>
        CopilotAuthSession.Instance.IsAuthenticated
            ? $"Session Copilot active ({CopilotAuthSession.Instance.RemainingTimeFormatted} restantes)"
            : "Non authentifié (Mode simulation démo étanche)";

    public override async Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        string? token = CopilotAuthSession.Instance.GetEffectiveToken()
                        ?? Environment.GetEnvironmentVariable("COPILOT_API_KEY")
                        ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        // Si aucun jeton de session éphémère n'est actif, repli démo
        if (string.IsNullOrWhiteSpace(token))
        {
            return await base.InferAsync(request, cancellationToken);
        }

        var sw = Stopwatch.StartNew();
        try
        {
            string endpoint = CopilotAuthSession.Instance.Endpoint;
            bool isAzure = endpoint.Contains("openai.azure.com", StringComparison.OrdinalIgnoreCase);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
            if (isAzure)
            {
                httpRequest.Headers.Add("api-key", token);
            }
            else
            {
                httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var requestBody = new
            {
                model = CopilotAuthSession.Instance.Model,
                messages = new object[]
                {
                    new
                    {
                        role = "system",
                        content = "Tu es un expert mondial en architecture logicielle, sécurité applicative et code review. Analyse le code soumis et fournis un audit de très haut niveau, rigoureux, précis et actionnable."
                    },
                    new
                    {
                        role = "user",
                        content = request.Prompt
                    }
                },
                temperature = 0.2
            };

            string jsonContent = JsonSerializer.Serialize(requestBody);
            httpRequest.Content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            using var response = await _copilotHttpClient.SendAsync(httpRequest, cancellationToken);
            sw.Stop();

            if (!response.IsSuccessStatusCode)
            {
                string err = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException($"Microsoft Copilot / OpenAI API a renvoyé HTTP {(int)response.StatusCode} : {err}");
            }

            string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(responseJson);

            string extractedText = string.Empty;
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var firstChoice = choices[0];
                if (firstChoice.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contentElem))
                {
                    extractedText = contentElem.GetString() ?? string.Empty;
                }
            }

            int inputTokens = request.Prompt.Length / 4;
            int outputTokens = extractedText.Length / 4;

            if (doc.RootElement.TryGetProperty("usage", out var usage))
            {
                if (usage.TryGetProperty("prompt_tokens", out var pt)) inputTokens = pt.GetInt32();
                if (usage.TryGetProperty("completion_tokens", out var ct)) outputTokens = ct.GetInt32();
            }

            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = extractedText,
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = false,
                BytesSent = Encoding.UTF8.GetByteCount(request.Prompt),
                Success = true,
                ErrorMessage = null
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = $"[Échec de communication Microsoft Copilot] {ex.Message}",
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = false,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public override Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(CopilotAuthSession.Instance.IsAuthenticated);
    }

    public override Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        CopilotAuthSession.Instance.Disconnect();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Fournisseur Frontier d'entreprise Microsoft Azure OpenAI (GPT-4o) avec support de session éphémère en RAM.
/// </summary>
public sealed class AzureOpenAiProvider : FrontierProviderBase
{
    private static readonly HttpClient _azureHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(75) };

    public override string ProviderId => "azure_openai";
    public override string ProviderName => "Microsoft Azure OpenAI";
    public override string SupportedModel => AzureOpenAiAuthSession.Instance.IsAuthenticated
        ? $"Azure OpenAI ({AzureOpenAiAuthSession.Instance.DeploymentName})"
        : "Azure OpenAI (GPT-4o)";

    public override ProviderConnectionState ConnectionState =>
        AzureOpenAiAuthSession.Instance.IsAuthenticated
            ? ProviderConnectionState.Connected
            : ProviderConnectionState.NotConfigured;

    public override string ConnectionDetails =>
        AzureOpenAiAuthSession.Instance.IsAuthenticated
            ? $"Session Azure Entreprise active ({AzureOpenAiAuthSession.Instance.RemainingTimeFormatted} restantes)"
            : "Non configuré (Mode simulation démo étanche)";

    public override async Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        string? apiKey = AzureOpenAiAuthSession.Instance.GetEffectiveToken()
                         ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY");
        string endpoint = AzureOpenAiAuthSession.Instance.Endpoint;
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            endpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT") ?? string.Empty;
        }

        // Si aucun jeton de session éphémère n'est actif, repli démo
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(endpoint))
        {
            return await base.InferAsync(request, cancellationToken);
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
            httpRequest.Headers.Add("api-key", apiKey);

            var requestBody = new
            {
                messages = new object[]
                {
                    new
                    {
                        role = "system",
                        content = "Tu es un expert mondial en architecture logicielle d'entreprise, sécurité applicative et résilience bancaire/distribuée. Analyse le code soumis et fournis un audit de très haut niveau, rigoureux, précis et actionnable."
                    },
                    new
                    {
                        role = "user",
                        content = request.Prompt
                    }
                },
                temperature = request.Temperature,
                max_tokens = Math.Min(request.MaxTokens, 1500)
            };

            string jsonContent = JsonSerializer.Serialize(requestBody);
            httpRequest.Content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            using var response = await _azureHttpClient.SendAsync(httpRequest, cancellationToken);
            sw.Stop();

            if (!response.IsSuccessStatusCode)
            {
                string err = await response.Content.ReadAsStringAsync(cancellationToken);
                return new InferenceResult
                {
                    ProviderName = ProviderName,
                    ModelName = SupportedModel,
                    Content = $"[Erreur Azure OpenAI] HTTP {(int)response.StatusCode} : {err}",
                    IsLocal = false,
                    Success = false,
                    ErrorMessage = $"HTTP {(int)response.StatusCode}"
                };
            }

            string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(responseJson);

            string extractedText = string.Empty;
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var firstChoice = choices[0];
                if (firstChoice.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contentElem))
                {
                    extractedText = contentElem.GetString() ?? string.Empty;
                }
            }

            int inputTokens = request.Prompt.Length / 4;
            int outputTokens = extractedText.Length / 4;

            if (doc.RootElement.TryGetProperty("usage", out var usage))
            {
                if (usage.TryGetProperty("prompt_tokens", out var pt)) inputTokens = pt.GetInt32();
                if (usage.TryGetProperty("completion_tokens", out var ct)) outputTokens = ct.GetInt32();
            }

            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = extractedText,
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = false,
                BytesSent = Encoding.UTF8.GetByteCount(request.Prompt),
                Success = true,
                ErrorMessage = null
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = $"[Échec de communication Azure OpenAI] {ex.Message}",
                LatencyMilliseconds = sw.ElapsedMilliseconds,
                IsLocal = false,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public override Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(AzureOpenAiAuthSession.Instance.IsAuthenticated);
    }

    public override Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        AzureOpenAiAuthSession.Instance.Disconnect();
        return Task.CompletedTask;
    }
}
