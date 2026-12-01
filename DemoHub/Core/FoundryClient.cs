using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopilotPlusDemoHub.Core;

public sealed class FoundryClient : IDisposable
{
    private const string DefaultBaseUrl =
        "http://127.0.0.1:52594";

    private const string ModelsEndpoint =
        "/v1/models";

    private const string ChatCompletionsEndpoint =
        "/v1/chat/completions";

    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonOptions;
    private string _currentBaseUrl;
    private readonly string? _configuredBaseUrl;
    private bool _disposed;

    public FoundryClient(
        string? baseUrl = null)
    {
        _configuredBaseUrl = baseUrl;
        _currentBaseUrl = ResolveBaseUrl(baseUrl);

        if (!AppConfig.Current.ValidateEndpoint(_currentBaseUrl, out var error))
        {
            throw new InvalidOperationException($"Endpoint d'inférence non conforme à la politique de sécurité locale : {error}");
        }

        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(5)
        };

        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };
    }

    public string BaseUrl => _currentBaseUrl;

    /// <summary>
    /// Indique si l'inférence est strictement confinée au poste local (adresse de boucle locale).
    /// </summary>
    public bool IsLocalEndpoint
    {
        get
        {
            if (Uri.TryCreate(_currentBaseUrl, UriKind.Absolute, out var uri))
            {
                return uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
    }

    public Uri GetEndpointUri(string endpoint)
    {
        string baseUrl = _currentBaseUrl.TrimEnd('/');
        string rel = endpoint.StartsWith('/') ? endpoint : "/" + endpoint;
        return new Uri(baseUrl + rel);
    }

    public bool RefreshBaseUrl()
    {
        string? candidate = null;
        string? activeUrl = GetActiveServerUrl();
        if (!string.IsNullOrWhiteSpace(activeUrl))
        {
            candidate = activeUrl;
        }
        else
        {
            string? envUrl =
                Environment.GetEnvironmentVariable("FOUNDRY_BASE_URL")
                ?? Environment.GetEnvironmentVariable("FOUNDRY_URL");

            if (!string.IsNullOrWhiteSpace(envUrl))
            {
                candidate = envUrl;
            }
        }

        if (candidate != null && AppConfig.Current.ValidateEndpoint(candidate, out _))
        {
            _currentBaseUrl = candidate;
            return true;
        }

        return false;
    }

    public async Task<bool> EnsureServerReadyAsync(CancellationToken cancellationToken = default)
    {
        // 1. Essai sur l'URL actuelle
        try
        {
            using var ping1 = await _httpClient.GetAsync(GetEndpointUri(ModelsEndpoint), cancellationToken);
            if (ping1.IsSuccessStatusCode) return true;
        }
        catch { }

        // 2. Détection du port dynamique actif
        if (RefreshBaseUrl())
        {
            try
            {
                using var ping2 = await _httpClient.GetAsync(GetEndpointUri(ModelsEndpoint), cancellationToken);
                if (ping2.IsSuccessStatusCode) return true;
            }
            catch { }
        }

        // 3. Auto-démarrage du serveur si Foundry est installé
        if (await TryStartServerAsync(cancellationToken))
        {
            RefreshBaseUrl();
            try
            {
                using var ping3 = await _httpClient.GetAsync(GetEndpointUri(ModelsEndpoint), cancellationToken);
                return ping3.IsSuccessStatusCode;
            }
            catch { }
        }

        return false;
    }

    public static string? GetActiveServerUrl()
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = FindFoundryExecutable(),
                Arguments = "server status -o json",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            if (process.Start())
            {
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();
                if (process.WaitForExit(2000))
                {
                    string json = stdoutTask.GetAwaiter().GetResult();

                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("running", out var runningProp) && !runningProp.GetBoolean())
                        {
                            return null;
                        }

                        if (doc.RootElement.TryGetProperty("webUrls", out var urls) &&
                            urls.GetArrayLength() > 0)
                        {
                            string? firstUrl = urls[0].GetString();
                            if (!string.IsNullOrWhiteSpace(firstUrl) && AppConfig.Current.ValidateEndpoint(firstUrl, out _))
                            {
                                return firstUrl;
                            }
                        }
                    }
                }
                else
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                }
            }
        }
        catch { }

        return null;
    }

    private static string ResolveBaseUrl(string? baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl) && baseUrl != DefaultBaseUrl)
        {
            return baseUrl;
        }

        string? envUrl =
            Environment.GetEnvironmentVariable("FOUNDRY_BASE_URL")
            ?? Environment.GetEnvironmentVariable("FOUNDRY_URL");

        if (!string.IsNullOrWhiteSpace(envUrl))
        {
            return envUrl;
        }

        string? activeUrl = GetActiveServerUrl();
        if (!string.IsNullOrWhiteSpace(activeUrl))
        {
            return activeUrl;
        }

        return !string.IsNullOrWhiteSpace(baseUrl)
            ? baseUrl
            : DefaultBaseUrl;
    }

    public async Task<bool> IsServerAvailableAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        try
        {
            using HttpResponseMessage response =
                await _httpClient.GetAsync(
                    GetEndpointUri(ModelsEndpoint),
                    cancellationToken);

            if (response.IsSuccessStatusCode) return true;
        }
        catch { }

        // Si le port dynamique a changé, rafraîchir l'URL
        if (RefreshBaseUrl())
        {
            try
            {
                using HttpResponseMessage response =
                    await _httpClient.GetAsync(
                        GetEndpointUri(ModelsEndpoint),
                        cancellationToken);

                return response.IsSuccessStatusCode;
            }
            catch { }
        }

        return false;
    }

    public async Task<IReadOnlyList<FoundryModel>> GetModelsAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        HttpResponseMessage? response = null;
        try
        {
            response =
                await _httpClient.GetAsync(
                    GetEndpointUri(ModelsEndpoint),
                    cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            // Tentative de récupération automatique : port dynamique ou serveur éteint
            bool recovered = await EnsureServerReadyAsync(cancellationToken);
            if (recovered)
            {
                response =
                    await _httpClient.GetAsync(
                        GetEndpointUri(ModelsEndpoint),
                        cancellationToken);
            }
            else
            {
                throw CreateConnectionException(ex);
            }
        }

        string responseJson =
            await response.Content.ReadAsStringAsync(
                cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new FoundryClientException(
                "Foundry Local could not return the loaded models.",
                (int)response.StatusCode,
                responseJson);
        }

        ModelsApiResponse? modelsResponse =
            JsonSerializer.Deserialize<ModelsApiResponse>(
                responseJson,
                _jsonOptions);

        if (modelsResponse == null ||
            modelsResponse.Data == null)
        {
            throw new FoundryClientException(
                "The Foundry Local models response is invalid.");
        }

        var models =
            new List<FoundryModel>();

        foreach (ModelApiItem modelItem in modelsResponse.Data)
        {
            if (string.IsNullOrWhiteSpace(modelItem.Id))
            {
                continue;
            }

            models.Add(
                new FoundryModel
                {
                    Id = modelItem.Id,
                    Parent = modelItem.Parent ?? string.Empty,
                    Owner = modelItem.OwnedBy ?? string.Empty,
                    TargetDevice =
                        DetectTargetDevice(modelItem.Id),
                    ExecutionProvider =
                        DetectExecutionProvider(modelItem.Id)
                });
        }

        return models;
    }

    public async Task<IReadOnlyList<string>> GetAvailableDevicesAsync(
        string? preferredParentModel = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        IReadOnlyList<FoundryModel> availableModels =
            await GetModelsAsync(cancellationToken);

        IEnumerable<FoundryModel> candidates = availableModels;

        if (!string.IsNullOrWhiteSpace(preferredParentModel))
        {
            List<FoundryModel> preferredCandidates =
                availableModels
                    .Where(
                        model =>
                            string.Equals(
                                model.Parent,
                                preferredParentModel,
                                StringComparison.OrdinalIgnoreCase) ||
                            model.Id.Contains(
                                preferredParentModel,
                                StringComparison.OrdinalIgnoreCase))
                    .ToList();

            if (preferredCandidates.Count > 0)
            {
                candidates = preferredCandidates;
            }
        }

        return candidates
            .Select(model => model.TargetDevice)
            .Where(device => !string.IsNullOrWhiteSpace(device) && !device.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetDevicePriority)
            .ToList();
    }

    public async Task<FoundryModel> GetBestModelAsync(
        string? preferredParentModel = null,
        string? preferredDevice = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        IReadOnlyList<FoundryModel> availableModels =
            await GetModelsAsync(cancellationToken);

        if (availableModels.Count == 0)
        {
            throw new FoundryClientException(
                "Foundry Local does not expose any loaded model.");
        }

        IEnumerable<FoundryModel> candidates =
            availableModels;

        if (!string.IsNullOrWhiteSpace(
                preferredParentModel))
        {
            List<FoundryModel> preferredCandidates =
                availableModels
                    .Where(
                        model =>
                            string.Equals(
                                model.Parent,
                                preferredParentModel,
                                StringComparison.OrdinalIgnoreCase) ||
                            model.Id.Contains(
                                preferredParentModel,
                                StringComparison.OrdinalIgnoreCase))
                    .ToList();

            if (preferredCandidates.Count > 0)
            {
                candidates = preferredCandidates;
            }
        }

        if (!string.IsNullOrWhiteSpace(preferredDevice) &&
            !preferredDevice.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
        {
            List<FoundryModel> deviceCandidates =
                candidates
                    .Where(
                        model =>
                            string.Equals(
                                model.TargetDevice,
                                preferredDevice,
                                StringComparison.OrdinalIgnoreCase))
                    .ToList();

            if (deviceCandidates.Count > 0)
            {
                candidates = deviceCandidates;
            }
            else
            {
                // Fallback matériel universel : si le device demandé (ex: NPU) n'a pas de modèle chargé,
                // on bascule de manière fluide sur le meilleur modèle disponible (GPU puis CPU) au lieu de lever une exception.
                System.Diagnostics.Debug.WriteLine(
                    $"[FoundryClient] Périphérique '{preferredDevice}' indisponible pour ce modèle. Repli automatique sur le matériel actif.");
            }
        }

        FoundryModel? selectedModel =
            candidates
                .OrderBy(
                    model =>
                        GetDevicePriority(
                            model.TargetDevice))
                .ThenBy(
                    model => model.Id,
                    StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

        if (selectedModel == null)
        {
            throw new FoundryClientException(
                "No compatible Foundry Local model was found.");
        }

        return selectedModel;
    }

    public async Task<FoundryInferenceResult> AskAsync(
        string systemPrompt,
        string userPrompt,
        string? preferredParentModel = "phi-4-mini",
        string? preferredDevice = null,
        double temperature = 0.2,
        int maxTokens = 700,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            throw new ArgumentException(
                "The system prompt cannot be empty.",
                nameof(systemPrompt));
        }

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            throw new ArgumentException(
                "The user prompt cannot be empty.",
                nameof(userPrompt));
        }
        int estimatedInputTokens = (systemPrompt.Length + userPrompt.Length) / 3;
        if (estimatedInputTokens > 3400)
        {
            var (clampedPrompt, safeTokens) = AutoClampContextForFoundry(systemPrompt, userPrompt, "NPUW_LLM_MAX_PROMPT_LEN: 4096", maxTokens);
            userPrompt = clampedPrompt;
            maxTokens = safeTokens;
        }
        else if (estimatedInputTokens + maxTokens > 4096)
        {
            maxTokens = Math.Max(200, 4096 - estimatedInputTokens - 40);
        }

        FoundryModel selectedModel =
            await GetBestModelAsync(
                preferredParentModel,
                preferredDevice,
                cancellationToken);

        return await AskAsync(
            selectedModel,
            systemPrompt,
            userPrompt,
            temperature,
            maxTokens,
            cancellationToken);
    }

    public async Task<FoundryInferenceResult> AskStreamingAsync(
        string systemPrompt,
        string userPrompt,
        Action<string> onChunkReceived,
        string? preferredParentModel = "phi-4-mini",
        string? preferredDevice = null,
        double temperature = 0.2,
        int maxTokens = 700,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            throw new ArgumentException(
                "The system prompt cannot be empty.",
                nameof(systemPrompt));
        }

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            throw new ArgumentException(
                "The user prompt cannot be empty.",
                nameof(userPrompt));
        }

        if (onChunkReceived == null)
        {
            throw new ArgumentNullException(
                nameof(onChunkReceived));
        }
        int estimatedInputTokens = (systemPrompt.Length + userPrompt.Length) / 3;
        if (estimatedInputTokens > 3400)
        {
            var (clampedPrompt, safeTokens) = AutoClampContextForFoundry(systemPrompt, userPrompt, "NPUW_LLM_MAX_PROMPT_LEN: 4096", maxTokens);
            userPrompt = clampedPrompt;
            maxTokens = safeTokens;
        }
        else if (estimatedInputTokens + maxTokens > 4096)
        {
            maxTokens = Math.Max(200, 4096 - estimatedInputTokens - 40);
        }

        FoundryModel selectedModel =
            await GetBestModelAsync(
                preferredParentModel,
                preferredDevice,
                cancellationToken);

        return await AskStreamingAsync(
            selectedModel,
            systemPrompt,
            userPrompt,
            onChunkReceived,
            temperature,
            maxTokens,
            cancellationToken);
    }

    public static string FindFoundryExecutable()
    {
        // 1. AppExecutionAlias (WindowsApps)
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string windowsAppsExe = Path.Combine(localAppData, "Microsoft", "WindowsApps", "foundry.exe");
        if (File.Exists(windowsAppsExe))
        {
            return windowsAppsExe;
        }

        // 2. Program Files
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pfExe = Path.Combine(programFiles, "Microsoft Foundry", "foundry.exe");
        if (File.Exists(pfExe))
        {
            return pfExe;
        }

        // 3. System and User PATH
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (var part in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(part.Trim(), "foundry.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch { }
            }
        }

        return "foundry.exe";
    }

    public static async Task<bool> TryLoadModelAsync(string modelId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return false;
        }

        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = FindFoundryExecutable(),
                    UseShellExecute = false,
                    CreateNoWindow = true
                    // Sortie non redirigée volontairement : un tampon stdout/stderr jamais lu bloque le processus.
                }
            };
            proc.StartInfo.ArgumentList.Add("model");
            proc.StartInfo.ArgumentList.Add("load");
            proc.StartInfo.ArgumentList.Add(modelId);
            if (proc.Start())
            {
                await proc.WaitForExitAsync(cancellationToken);
                return proc.ExitCode == 0;
            }
        }
        catch { }
        return false;
    }

    public static bool IsFoundryInstalled()
    {
        string exe = FindFoundryExecutable();
        if (File.Exists(exe)) return true;
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "where.exe",
                Arguments = "foundry",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            });
            if (p != null)
            {
                p.WaitForExit(1000);
                return p.ExitCode == 0;
            }
        }
        catch { }
        return false;
    }

    public static async Task<bool> TryStartServerAsync(CancellationToken cancellationToken = default)
    {
        if (!IsFoundryInstalled())
        {
            return false;
        }

        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = FindFoundryExecutable(),
                    Arguments = "server start",
                    UseShellExecute = false,
                    CreateNoWindow = true
                    // Sortie non redirigée volontairement : le démon peut hériter des tubes et bloquer la lecture.
                }
            };
            if (proc.Start())
            {
                await proc.WaitForExitAsync(cancellationToken);

                // Attente active jusqu'à 6 secondes que le démon soit prêt avec une URL valide
                for (int i = 0; i < 12; i++)
                {
                    await Task.Delay(500, cancellationToken);
                    string? url = GetActiveServerUrl();
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        return true;
                    }
                }

                return proc.ExitCode == 0;
            }
        }
        catch { }
        return false;
    }

    public static FoundryClientException CreateConnectionException(Exception inner)
    {
        if (!IsFoundryInstalled())
        {
            return new FoundryClientException(
                "Microsoft Foundry Local n'est pas installé sur cet ordinateur.\n\n" +
                "💡 Pour l'installer automatiquement avec tous les prérequis, exécutez dans PowerShell :\n" +
                "   .\\Installer_Prerequis.ps1\n\n" +
                "Ou installez manuellement le package officiel :\n" +
                "   winget install Microsoft.FoundryLocal",
                inner);
        }

        return new FoundryClientException(
            "Impossible d'établir la connexion avec le service Microsoft Foundry Local (127.0.0.1).\n\n" +
            "💡 Le démon d'inférence local n'est pas encore actif.\n" +
            "1. Démarrez l'application via le lanceur : .\\Lancer_DemoHub.ps1\n" +
            "2. Ou démarrez manuellement le serveur dans PowerShell : foundry server start",
            inner);
    }

    private static (string adjustedPrompt, int adjustedMaxTokens) AutoClampContextForFoundry(
        string systemPrompt,
        string userPrompt,
        string errorDetails,
        int requestedMaxTokens)
    {
        int maxContext = 4096;
        int inputTokens = (systemPrompt.Length + userPrompt.Length) / 3;

        try
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                errorDetails,
                @"(\d+)\s+input\s+\+\s+(\d+)\s+output.*?(\d+)\s+tokens",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (match.Success)
            {
                inputTokens = int.Parse(match.Groups[1].Value);
                int parsedMaxContext = int.Parse(match.Groups[3].Value);
                if (parsedMaxContext > 1000)
                {
                    maxContext = parsedMaxContext;
                }
            }
            else
            {
                var npuMatch = System.Text.RegularExpressions.Regex.Match(
                    errorDetails,
                    @"NPUW_LLM_MAX_PROMPT_LEN[\\""\s:]+(\d+)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (npuMatch.Success && int.TryParse(npuMatch.Groups[1].Value, out int npuMax) && npuMax > 1000)
                {
                    maxContext = npuMax;
                }
            }
        }
        catch { }

        // Si la limite NPU (4096) ou le contexte maximal est dépassé
        if (inputTokens > maxContext - 500 ||
            errorDetails.Contains("NPUW_LLM_MAX_PROMPT_LEN", StringComparison.OrdinalIgnoreCase) ||
            errorDetails.Contains("longer than configured", StringComparison.OrdinalIgnoreCase) ||
            errorDetails.Contains("shorten the prompt", StringComparison.OrdinalIgnoreCase))
        {
            // Troncature sécurisée pour tenir confortablement sous la limite NPU (~2500 tokens = ~7500 chars)
            int targetChars = Math.Min(userPrompt.Length, 7500);
            int half = (targetChars - 180) / 2;
            string head = userPrompt.Substring(0, Math.Min(half, userPrompt.Length));
            string tail = userPrompt.Substring(Math.Max(0, userPrompt.Length - half));
            string truncated = head + "\n\n[... Contexte automatiquement condensé pour respecter la limite matérielle NPU (4096 tokens) ...]\n\n" + tail;

            return (truncated, Math.Min(requestedMaxTokens, 500));
        }

        int safeTokens = Math.Clamp(maxContext - inputTokens - 50, 150, requestedMaxTokens);
        return (userPrompt, safeTokens);
    }

    public async Task<FoundryInferenceResult> AskAsync(
        FoundryModel model,
        string systemPrompt,
        string userPrompt,
        double temperature = 0.2,
        int maxTokens = 700,
        CancellationToken cancellationToken = default,
        bool isRetry = false)
    {
        ThrowIfDisposed();

        if (model == null)
        {
            throw new ArgumentNullException(
                nameof(model));
        }

        if (string.IsNullOrWhiteSpace(model.Id))
        {
            throw new ArgumentException(
                "The selected model does not contain an ID.",
                nameof(model));
        }

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            throw new ArgumentException(
                "The system prompt cannot be empty.",
                nameof(systemPrompt));
        }

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            throw new ArgumentException(
                "The user prompt cannot be empty.",
                nameof(userPrompt));
        }

        var request = new ChatCompletionApiRequest
        {
            Model = model.Id,
            Temperature = temperature,
            MaxTokens = maxTokens,
            Stream = false,
            Messages = new List<ChatMessageApiItem>
            {
                new ChatMessageApiItem
                {
                    Role = "system",
                    Content = systemPrompt
                },
                new ChatMessageApiItem
                {
                    Role = "user",
                    Content = userPrompt
                }
            }
        };

        string requestJson =
            JsonSerializer.Serialize(
                request,
                _jsonOptions);

        using var requestContent =
            new StringContent(
                requestJson,
                Encoding.UTF8,
                "application/json");

        DateTime startedUtc =
            DateTime.UtcNow;

        var stopwatch =
            Stopwatch.StartNew();

        HttpResponseMessage? response = null;

        try
        {
            try
            {
                response =
                    await _httpClient.PostAsync(
                        GetEndpointUri(ChatCompletionsEndpoint),
                        requestContent,
                        cancellationToken);
            }
            catch (Exception ex) when (!isRetry && (ex is HttpRequestException || ex is IOException || ex.Message.Contains("ResponseEnded", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("prematurely", StringComparison.OrdinalIgnoreCase)))
            {
                // Si la connexion a été refusée (serveur éteint ou port dynamique)
                if (ex is HttpRequestException)
                {
                    bool recovered = await EnsureServerReadyAsync(cancellationToken);
                    if (recovered)
                    {
                        return await AskAsync(model, systemPrompt, userPrompt, temperature, maxTokens, cancellationToken, isRetry: true);
                    }
                    throw CreateConnectionException(ex);
                }

                bool loaded = await TryLoadModelAsync(model.Id, cancellationToken);
                if (loaded)
                {
                    return await AskAsync(model, systemPrompt, userPrompt, temperature, maxTokens, cancellationToken, isRetry: true);
                }

                throw new FoundryClientException(
                    $"Le modèle local '{model.Id}' n'a pas répondu ({ex.Message}). Le modèle n'était probablement pas chargé en mémoire vive.",
                    ex);
            }

            string responseJson =
                await response.Content.ReadAsStringAsync(
                    cancellationToken);

            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                if (!isRetry && (responseJson.Contains("not loaded", StringComparison.OrdinalIgnoreCase) || responseJson.Contains("Please load the model", StringComparison.OrdinalIgnoreCase)))
                {
                    bool loaded = await TryLoadModelAsync(model.Id, cancellationToken);
                    if (loaded)
                    {
                        return await AskAsync(model, systemPrompt, userPrompt, temperature, maxTokens, cancellationToken, isRetry: true);
                    }
                }

                if (!isRetry && (responseJson.Contains("maximum context length", StringComparison.OrdinalIgnoreCase) ||
                                 responseJson.Contains("exceeds the model's", StringComparison.OrdinalIgnoreCase) ||
                                 responseJson.Contains("shorten your input", StringComparison.OrdinalIgnoreCase) ||
                                 responseJson.Contains("NPUW_LLM_MAX_PROMPT_LEN", StringComparison.OrdinalIgnoreCase) ||
                                 responseJson.Contains("shorten the prompt", StringComparison.OrdinalIgnoreCase) ||
                                 responseJson.Contains("longer than configured", StringComparison.OrdinalIgnoreCase)))
                {
                    var (adjustedPrompt, safeTokens) = AutoClampContextForFoundry(systemPrompt, userPrompt, responseJson, maxTokens);
                    return await AskAsync(model, systemPrompt, adjustedPrompt, temperature, safeTokens, cancellationToken, isRetry: true);
                }

                throw new FoundryClientException(
                    "Foundry Local returned an inference error.",
                    (int)response.StatusCode,
                    responseJson);
            }

            ChatCompletionApiResponse? completion =
                JsonSerializer.Deserialize<ChatCompletionApiResponse>(
                    responseJson,
                    _jsonOptions);

            if (completion == null)
            {
                throw new FoundryClientException(
                    "The Foundry Local response could not be parsed.");
            }

            string answer =
                ExtractAnswer(completion);

            int promptTokens =
                completion.Usage?.PromptTokens ?? 0;

            int completionTokens =
                completion.Usage?.CompletionTokens ?? 0;

            int totalTokens =
                completion.Usage?.TotalTokens ?? 0;

            double elapsedSeconds =
                stopwatch.Elapsed.TotalSeconds;

            double tokensPerSecond =
                elapsedSeconds > 0 &&
                completionTokens > 0
                    ? completionTokens / elapsedSeconds
                    : 0;

            string returnedModelId =
                string.IsNullOrWhiteSpace(completion.Model)
                    ? model.Id
                    : completion.Model;

            return new FoundryInferenceResult
            {
                Successful = true,
                Content = answer,
                ModelId = returnedModelId,
                ParentModel = model.Parent,
                TargetDevice =
                    DetectTargetDevice(returnedModelId),
                ExecutionProvider =
                    DetectExecutionProvider(returnedModelId),
                InferenceLocation = "Local device",
                EndpointType = "Loopback",
                StartedUtc = startedUtc,
                CompletedUtc = DateTime.UtcNow,
                LatencyMilliseconds =
                    stopwatch.ElapsedMilliseconds,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens,
                TokensPerSecond =
                    Math.Round(tokensPerSecond, 1),
                RawResponseJson = responseJson
            };
        }
        finally
        {
            response?.Dispose();

            if (stopwatch.IsRunning)
            {
                stopwatch.Stop();
            }
        }
    }

    public async Task<FoundryInferenceResult> AskStreamingAsync(
        FoundryModel model,
        string systemPrompt,
        string userPrompt,
        Action<string> onChunkReceived,
        double temperature = 0.2,
        int maxTokens = 700,
        CancellationToken cancellationToken = default,
        bool isRetry = false)
    {
        ThrowIfDisposed();

        if (model == null)
        {
            throw new ArgumentNullException(
                nameof(model));
        }

        if (string.IsNullOrWhiteSpace(model.Id))
        {
            throw new ArgumentException(
                "The selected model does not contain an ID.",
                nameof(model));
        }

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            throw new ArgumentException(
                "The system prompt cannot be empty.",
                nameof(systemPrompt));
        }

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            throw new ArgumentException(
                "The user prompt cannot be empty.",
                nameof(userPrompt));
        }

        if (onChunkReceived == null)
        {
            throw new ArgumentNullException(
                nameof(onChunkReceived));
        }

        var request = new ChatCompletionApiRequest
        {
            Model = model.Id,
            Temperature = temperature,
            MaxTokens = maxTokens,
            Stream = true,
            Messages = new List<ChatMessageApiItem>
            {
                new ChatMessageApiItem
                {
                    Role = "system",
                    Content = systemPrompt
                },
                new ChatMessageApiItem
                {
                    Role = "user",
                    Content = userPrompt
                }
            }
        };

        string requestJson =
            JsonSerializer.Serialize(
                request,
                _jsonOptions);

        using var requestMessage =
            new HttpRequestMessage(
                HttpMethod.Post,
                GetEndpointUri(ChatCompletionsEndpoint))
            {
                Content = new StringContent(
                    requestJson,
                    Encoding.UTF8,
                    "application/json")
            };

        DateTime startedUtc =
            DateTime.UtcNow;

        var stopwatch =
            Stopwatch.StartNew();

        HttpResponseMessage? response = null;

        try
        {
            try
            {
                response =
                    await _httpClient.SendAsync(
                        requestMessage,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken);
            }
            catch (Exception ex) when (!isRetry && (ex is HttpRequestException || ex is IOException || ex.Message.Contains("ResponseEnded", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("prematurely", StringComparison.OrdinalIgnoreCase)))
            {
                // Si la connexion a été refusée (serveur éteint ou port dynamique)
                if (ex is HttpRequestException)
                {
                    bool recovered = await EnsureServerReadyAsync(cancellationToken);
                    if (recovered)
                    {
                        return await AskStreamingAsync(model, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                    }
                    throw CreateConnectionException(ex);
                }

                // Modèle non chargé ou fermeture abrupte du flux par Foundry Local
                bool loaded = await TryLoadModelAsync(model.Id, cancellationToken);
                if (loaded)
                {
                    return await AskStreamingAsync(model, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                }

                // Repli automatique sur un modèle actif (ex: NPU ou GPU déjà en mémoire) si le modèle demandé ne peut pas être chargé
                try
                {
                    var fallbackCandidates = await GetModelsAsync(cancellationToken);
                    var fallback = fallbackCandidates.FirstOrDefault(m => !string.Equals(m.Id, model.Id, StringComparison.OrdinalIgnoreCase));
                    if (fallback != null)
                    {
                        onChunkReceived($"[Note: Modèle '{model.Id}' non chargé en mémoire. Bascule automatique sur {fallback.TargetDevice} ({fallback.Id})...]\n\n");
                        return await AskStreamingAsync(fallback, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                    }
                }
                catch { }

                throw new FoundryClientException(
                    $"Le modèle local '{model.Id}' n'a pas répondu ({ex.Message}).\n" +
                    "Le modèle n'était probablement pas encore chargé en mémoire vive par Microsoft Foundry Local.\n" +
                    "💡 Vous pouvez basculer sur le NPU ou le GPU dans la barre de sélection ou précharger le modèle (`foundry model load " + model.Id + "`).",
                    ex);
            }

            if (!response.IsSuccessStatusCode)
            {
                string errorBody =
                    await response.Content.ReadAsStringAsync(
                        cancellationToken);

                stopwatch.Stop();

                if (!isRetry && (errorBody.Contains("not loaded", StringComparison.OrdinalIgnoreCase) || errorBody.Contains("Please load the model", StringComparison.OrdinalIgnoreCase)))
                {
                    bool loaded = await TryLoadModelAsync(model.Id, cancellationToken);
                    if (loaded)
                    {
                        return await AskStreamingAsync(model, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                    }
                }

                if (!isRetry && (errorBody.Contains("maximum context length", StringComparison.OrdinalIgnoreCase) ||
                                 errorBody.Contains("exceeds the model's", StringComparison.OrdinalIgnoreCase) ||
                                 errorBody.Contains("shorten your input", StringComparison.OrdinalIgnoreCase) ||
                                 errorBody.Contains("NPUW_LLM_MAX_PROMPT_LEN", StringComparison.OrdinalIgnoreCase) ||
                                 errorBody.Contains("shorten the prompt", StringComparison.OrdinalIgnoreCase) ||
                                 errorBody.Contains("longer than configured", StringComparison.OrdinalIgnoreCase)))
                {
                    var (adjustedPrompt, safeTokens) = AutoClampContextForFoundry(systemPrompt, userPrompt, errorBody, maxTokens);
                    return await AskStreamingAsync(model, systemPrompt, adjustedPrompt, onChunkReceived, temperature, safeTokens, cancellationToken, isRetry: true);
                }

                throw new FoundryClientException(
                    "Foundry Local returned an inference error.",
                    (int)response.StatusCode,
                    errorBody);
            }

            using var responseStream =
                await response.Content.ReadAsStreamAsync(
                    cancellationToken);

            using var reader =
                new StreamReader(
                    responseStream,
                    Encoding.UTF8);

            var accumulatedContent =
                new StringBuilder();

            var rawResponseBuilder =
                new StringBuilder();

            string returnedModelId =
                model.Id;

            int promptTokens = 0;
            int completionTokens = 0;
            int totalTokens = 0;
            bool isPartial = false;
            string? interruptionReason = null;

            while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
            {
                string? line;
                try
                {
                    line = await reader.ReadLineAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is IOException || ex.Message.Contains("ResponseEnded", StringComparison.OrdinalIgnoreCase))
                {
                    if (accumulatedContent.Length > 0)
                    {
                        // Some content was already streamed to the UI; finish gracefully with partial notice
                        isPartial = true;
                        interruptionReason = "Flux interrompu avant complétion intégrale";
                        onChunkReceived("\n\n[⚠️ Note : Flux interrompu avant complétion intégrale]");
                        break;
                    }

                    if (!isRetry)
                    {
                        bool loaded = await TryLoadModelAsync(model.Id, cancellationToken);
                        if (loaded)
                        {
                            return await AskStreamingAsync(model, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                        }

                        try
                        {
                            var fallbackCandidates = await GetModelsAsync(cancellationToken);
                            var fallback = fallbackCandidates.FirstOrDefault(m => !string.Equals(m.Id, model.Id, StringComparison.OrdinalIgnoreCase));
                            if (fallback != null)
                            {
                                onChunkReceived($"\n\n[Note: Flux interrompu. Bascule automatique sur {fallback.TargetDevice} ({fallback.Id})...]\n\n");
                                return await AskStreamingAsync(fallback, systemPrompt, userPrompt, onChunkReceived, temperature, maxTokens, cancellationToken, isRetry: true);
                            }
                        }
                        catch { }
                    }

                    throw new FoundryClientException(
                        $"Le modèle local '{model.Id}' n'a pas pu démarrer dans Microsoft Foundry Local (flux interrompu avant le premier token).\n" +
                        "Le modèle n'était probablement pas encore chargé en mémoire ou en cours d'allocation NPU/GPU.\n" +
                        "💡 Si le problème persiste, basculez sur un autre accélérateur dans la barre supérieure.",
                        ex);
                }

                if (line == null)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                rawResponseBuilder.AppendLine(line);

                if (!line.StartsWith("data: ", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string payload =
                    line.Substring("data: ".Length).Trim();

                if (payload.Equals("[DONE]", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                try
                {
                    ChatCompletionApiResponse? chunk =
                        JsonSerializer.Deserialize<ChatCompletionApiResponse>(
                            payload,
                            _jsonOptions);

                    if (chunk != null)
                    {
                        if (!string.IsNullOrWhiteSpace(chunk.Model))
                        {
                            returnedModelId = chunk.Model;
                        }

                        if (chunk.Choices != null && chunk.Choices.Count > 0)
                        {
                            ChatChoiceApiItem choice =
                                chunk.Choices[0];

                            string delta =
                                choice.Delta?.Content ??
                                choice.Message?.Content ??
                                string.Empty;

                            if (!string.IsNullOrEmpty(delta))
                            {
                                accumulatedContent.Append(delta);
                                onChunkReceived(delta);
                            }
                        }

                        if (chunk.Usage != null)
                        {
                            if (chunk.Usage.PromptTokens > 0)
                            {
                                promptTokens = chunk.Usage.PromptTokens;
                            }

                            if (chunk.Usage.CompletionTokens > 0)
                            {
                                completionTokens = chunk.Usage.CompletionTokens;
                            }

                            if (chunk.Usage.TotalTokens > 0)
                            {
                                totalTokens = chunk.Usage.TotalTokens;
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore non-json frames if any
                }
            }

            stopwatch.Stop();

            double elapsedSeconds =
                stopwatch.Elapsed.TotalSeconds;

            bool tokensEstimated = false;
            if (completionTokens == 0 && accumulatedContent.Length > 0)
            {
                completionTokens = Math.Max(1, accumulatedContent.Length / 4);
                totalTokens = promptTokens + completionTokens;
                tokensEstimated = true;
            }

            double tokensPerSecond =
                elapsedSeconds > 0 && completionTokens > 0
                    ? completionTokens / elapsedSeconds
                    : 0;

            if (cancellationToken.IsCancellationRequested && accumulatedContent.Length > 0)
            {
                isPartial = true;
                interruptionReason = "Génération interrompue par l'utilisateur ou timeout";
            }

            return new FoundryInferenceResult
            {
                Successful = !isPartial,
                IsPartial = isPartial,
                InterruptionReason = interruptionReason,
                Content = accumulatedContent.ToString(),
                ModelId = returnedModelId,
                ParentModel = model.Parent,
                TargetDevice =
                    DetectTargetDevice(returnedModelId),
                ExecutionProvider =
                    DetectExecutionProvider(returnedModelId),
                InferenceLocation = IsLocalEndpoint ? "Local device" : "Remote endpoint",
                EndpointType = IsLocalEndpoint ? "Loopback" : "Network",
                StartedUtc = startedUtc,
                CompletedUtc = DateTime.UtcNow,
                LatencyMilliseconds =
                    stopwatch.ElapsedMilliseconds,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens,
                IsTokensEstimated = tokensEstimated,
                TokensPerSecond =
                    Math.Round(tokensPerSecond, 1),
                RawResponseJson = rawResponseBuilder.ToString()
            };
        }
        finally
        {
            response?.Dispose();

            if (stopwatch.IsRunning)
            {
                stopwatch.Stop();
            }
        }
    }

    public async Task<string> SaveTelemetryAsync(
        FoundryInferenceResult result,
        string scenarioName,
        string logDirectory = "Logs",
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (result == null)
        {
            throw new ArgumentNullException(
                nameof(result));
        }

        if (string.IsNullOrWhiteSpace(scenarioName))
        {
            scenarioName = "Unknown scenario";
        }

        string fullLogDirectory =
            Path.GetFullPath(logDirectory);

        Directory.CreateDirectory(
            fullLogDirectory);

        string timestamp =
            DateTime.UtcNow.ToString(
                "yyyyMMdd-HHmmss");

        string safeScenarioName =
            CreateSafeFileName(scenarioName);

        string telemetryFile =
            Path.Combine(
                fullLogDirectory,
                safeScenarioName +
                "-telemetry-" +
                timestamp +
                ".json");

        string responseFile =
            Path.Combine(
                fullLogDirectory,
                safeScenarioName +
                "-response-" +
                timestamp +
                ".json");

        var telemetry = new FoundryTelemetryRecord
        {
            TimestampUtc = DateTime.UtcNow,
            Scenario = scenarioName,
            Successful = result.Successful,
            ModelId = result.ModelId,
            ParentModel = result.ParentModel,
            TargetDevice = result.TargetDevice,
            ExecutionProvider = result.ExecutionProvider,
            InferenceLocation = result.InferenceLocation,
            EndpointType = result.EndpointType,
            FoundryBaseUrl = BaseUrl,
            StartedUtc = result.StartedUtc,
            CompletedUtc = result.CompletedUtc,
            LatencyMilliseconds =
                result.LatencyMilliseconds,
            PromptTokens = result.PromptTokens,
            CompletionTokens =
                result.CompletionTokens,
            TotalTokens = result.TotalTokens,
            TokensPerSecond =
                result.TokensPerSecond,
            ResponseCharacters =
                result.Content.Length
        };

        string telemetryJson =
            JsonSerializer.Serialize(
                telemetry,
                _jsonOptions);

        await File.WriteAllTextAsync(
            telemetryFile,
            telemetryJson,
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(
                result.RawResponseJson))
        {
            await File.WriteAllTextAsync(
                responseFile,
                result.RawResponseJson,
                cancellationToken);
        }

        return telemetryFile;
    }

    public static void DisplayTelemetry(
        FoundryInferenceResult result)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("LOCAL AI TELEMETRY");
        Console.ResetColor();

        Console.WriteLine(
            "--------------------------------------------------");

        Console.WriteLine(
            "Model              : " +
            result.ModelId);

        Console.WriteLine(
            "Parent model       : " +
            result.ParentModel);

        Console.WriteLine(
            "Target device      : " +
            result.TargetDevice);

        Console.WriteLine(
            "Execution provider : " +
            result.ExecutionProvider);

        Console.WriteLine(
            "Inference location : " +
            result.InferenceLocation);

        Console.WriteLine(
            "Endpoint           : " +
            result.EndpointType);

        Console.WriteLine(
            "Prompt tokens      : " +
            result.PromptTokens);

        Console.WriteLine(
            "Completion tokens  : " +
            result.CompletionTokens);

        Console.WriteLine(
            "Total tokens       : " +
            result.TotalTokens);

        Console.WriteLine(
            "Total latency      : " +
            result.LatencyMilliseconds +
            " ms");

        Console.WriteLine(
            "Average throughput : " +
            result.TokensPerSecond.ToString("F1") +
            " tokens/s");

        Console.WriteLine(
            "--------------------------------------------------");
    }

    private static string ExtractAnswer(
        ChatCompletionApiResponse completion)
    {
        if (completion.Choices == null ||
            completion.Choices.Count == 0)
        {
            return string.Empty;
        }

        ChatChoiceApiItem firstChoice =
            completion.Choices[0];

        if (!string.IsNullOrWhiteSpace(
                firstChoice.Message?.Content))
        {
            return firstChoice.Message.Content;
        }

        if (!string.IsNullOrWhiteSpace(
                firstChoice.Delta?.Content))
        {
            return firstChoice.Delta.Content;
        }

        return string.Empty;
    }

    private static int GetDevicePriority(
        string targetDevice)
    {
        if (targetDevice.Equals(
                "NPU",
                StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (targetDevice.Equals(
                "GPU",
                StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (targetDevice.Equals(
                "CPU",
                StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        return 99;
    }

    private static string DetectTargetDevice(
        string modelId)
    {
        if (modelId.Contains("-npu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("_npu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("/npu", StringComparison.OrdinalIgnoreCase) ||
            modelId.EndsWith("npu", StringComparison.OrdinalIgnoreCase))
        {
            return "NPU";
        }

        if (modelId.Contains("-gpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("_gpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("/gpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("cuda", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("directml", StringComparison.OrdinalIgnoreCase) ||
            modelId.EndsWith("gpu", StringComparison.OrdinalIgnoreCase))
        {
            return "GPU";
        }

        if (modelId.Contains("-cpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("_cpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("/cpu", StringComparison.OrdinalIgnoreCase) ||
            modelId.EndsWith("cpu", StringComparison.OrdinalIgnoreCase))
        {
            return "CPU";
        }

        return "Unknown";
    }

    private static string DetectExecutionProvider(
        string modelId)
    {
        if (modelId.Contains(
                "openvino",
                StringComparison.OrdinalIgnoreCase))
        {
            return "OpenVINOExecutionProvider";
        }

        if (modelId.Contains(
                "vitis",
                StringComparison.OrdinalIgnoreCase))
        {
            return "VitisExecutionProvider";
        }

        if (modelId.Contains(
                "qnn",
                StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains(
                "qualcomm",
                StringComparison.OrdinalIgnoreCase))
        {
            return "QualcommExecutionProvider";
        }

        if (modelId.Contains(
                "cuda",
                StringComparison.OrdinalIgnoreCase))
        {
            return "CUDAExecutionProvider";
        }

        if (modelId.Contains(
                "generic-gpu",
                StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains(
                "webgpu",
                StringComparison.OrdinalIgnoreCase))
        {
            return "WebGpuExecutionProvider";
        }

        if (modelId.Contains(
                "cpu",
                StringComparison.OrdinalIgnoreCase))
        {
            return "CPUExecutionProvider";
        }

        return "Reported by Foundry Local";
    }

    private static string CreateSafeFileName(
        string value)
    {
        char[] invalidCharacters =
            Path.GetInvalidFileNameChars();

        var builder =
            new StringBuilder();

        foreach (char character in value)
        {
            if (invalidCharacters.Contains(character))
            {
                builder.Append('-');
            }
            else if (char.IsWhiteSpace(character))
            {
                builder.Append('-');
            }
            else
            {
                builder.Append(
                    char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(
                nameof(FoundryClient));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _httpClient.Dispose();
        _disposed = true;
    }
}

public sealed class FoundryModel
{
    public string Id { get; set; } =
        string.Empty;

    public string Parent { get; set; } =
        string.Empty;

    public string Owner { get; set; } =
        string.Empty;

    public string TargetDevice { get; set; } =
        string.Empty;

    public string ExecutionProvider { get; set; } =
        string.Empty;
}

public sealed class FoundryInferenceResult
{
    public bool Successful { get; set; }

    public bool IsPartial { get; set; }

    public string? InterruptionReason { get; set; }

    public string Content { get; set; } =
        string.Empty;

    public string ModelId { get; set; } =
        string.Empty;

    public string ParentModel { get; set; } =
        string.Empty;

    public string TargetDevice { get; set; } =
        string.Empty;

    public string ExecutionProvider { get; set; } =
        string.Empty;

    public string InferenceLocation { get; set; } =
        string.Empty;

    public string EndpointType { get; set; } =
        string.Empty;

    public DateTime StartedUtc { get; set; }

    public DateTime CompletedUtc { get; set; }

    public long LatencyMilliseconds { get; set; }

    public int PromptTokens { get; set; }

    public int CompletionTokens { get; set; }

    public int TotalTokens { get; set; }

    public bool IsTokensEstimated { get; set; }

    public double TokensPerSecond { get; set; }

    public string RawResponseJson { get; set; } =
        string.Empty;
}

public sealed class FoundryClientException : Exception
{
    public FoundryClientException(
        string message)
        : base(message)
    {
    }

    public FoundryClientException(
        string message,
        Exception innerException)
        : base(message, innerException)
    {
    }

    public FoundryClientException(
        string message,
        int statusCode,
        string responseBody)
        : base(
            message +
            Environment.NewLine +
            "HTTP status: " +
            statusCode +
            Environment.NewLine +
            responseBody)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public int? StatusCode { get; }

    public string? ResponseBody { get; }
}

internal sealed class ModelsApiResponse
{
    [JsonPropertyName("data")]
    public List<ModelApiItem> Data { get; set; } =
        new List<ModelApiItem>();
}

internal sealed class ModelApiItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } =
        string.Empty;

    [JsonPropertyName("parent")]
    public string? Parent { get; set; }

    [JsonPropertyName("owned_by")]
    public string? OwnedBy { get; set; }
}

internal sealed class ChatCompletionApiRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } =
        string.Empty;

    [JsonPropertyName("messages")]
    public List<ChatMessageApiItem> Messages { get; set; } =
        new List<ChatMessageApiItem>();

    [JsonPropertyName("temperature")]
    public double Temperature { get; set; }

    [JsonPropertyName("max_tokens")]
    public int MaxTokens { get; set; }

    [JsonPropertyName("stream")]
    public bool Stream { get; set; }
}

internal sealed class ChatMessageApiItem
{
    [JsonPropertyName("role")]
    public string Role { get; set; } =
        string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } =
        string.Empty;
}

internal sealed class ChatCompletionApiResponse
{
    [JsonPropertyName("model")]
    public string Model { get; set; } =
        string.Empty;

    [JsonPropertyName("choices")]
    public List<ChatChoiceApiItem> Choices { get; set; } =
        new List<ChatChoiceApiItem>();

    [JsonPropertyName("usage")]
    public UsageApiItem? Usage { get; set; }
}

internal sealed class ChatChoiceApiItem
{
    [JsonPropertyName("message")]
    public ChatMessageApiItem? Message { get; set; }

    [JsonPropertyName("delta")]
    public ChatMessageApiItem? Delta { get; set; }

    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}

internal sealed class UsageApiItem
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; set; }

    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; set; }

    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; set; }
}

internal sealed class FoundryTelemetryRecord
{
    public DateTime TimestampUtc { get; set; }

    public string Scenario { get; set; } =
        string.Empty;

    public bool Successful { get; set; }

    public string ModelId { get; set; } =
        string.Empty;

    public string ParentModel { get; set; } =
        string.Empty;

    public string TargetDevice { get; set; } =
        string.Empty;

    public string ExecutionProvider { get; set; } =
        string.Empty;

    public string InferenceLocation { get; set; } =
        string.Empty;

    public string EndpointType { get; set; } =
        string.Empty;

    public string FoundryBaseUrl { get; set; } =
        string.Empty;

    public DateTime StartedUtc { get; set; }

    public DateTime CompletedUtc { get; set; }

    public long LatencyMilliseconds { get; set; }

    public int PromptTokens { get; set; }

    public int CompletionTokens { get; set; }

    public int TotalTokens { get; set; }

    public bool IsTokensEstimated { get; set; }

    public double TokensPerSecond { get; set; }

    public int ResponseCharacters { get; set; }
}