using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Mxc.Sdk.V1;

namespace CopilotPlusDemoHub.Core;

public sealed record MxcHostStatus
{
    public string SdkVersion { get; init; } = "Unknown";
    public string NativeVersion { get; init; } = "Unavailable";
    public string LatestSchemaVersion { get; init; } = string.Empty;
    public bool IsSupported { get; init; }
    public string SupportReason { get; init; } = string.Empty;
    public string PreferredBackend { get; init; } = "None";
    public string PreferredTier { get; init; } = "Unknown";
    public IReadOnlyList<string> AvailableBackends { get; init; } = Array.Empty<string>();
    public bool HostToolsInstalled { get; init; }
    public string? HostToolsPath { get; init; }
}

public sealed record MxcExecutionOptions
{
    public string DemoName { get; init; } = "MXC Sandbox";
    public string Command { get; init; } = string.Empty;
    public string? WorkingDirectory { get; init; }
    public string PolicyName { get; init; } = "strict-zero-net";
    public IReadOnlyList<string> ReadonlyPaths { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ReadwritePaths { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> DeniedPaths { get; init; } = Array.Empty<string>();
    public bool AllowNetwork { get; init; } = false;
    public uint TimeoutMs { get; init; } = 15_000;
    public bool RecordTelemetry { get; init; } = true;
}

public sealed record MxcExecutionOutcome
{
    public bool Success { get; init; }
    public int ExitCode { get; init; }
    public bool TimedOut { get; init; }
    public string Stdout { get; init; } = string.Empty;
    public string Stderr { get; init; } = string.Empty;
    public int LatencyMs { get; init; }
    public string BackendUsed { get; init; } = "ProcessContainer";
    public string IsolationTier { get; init; } = "Unknown";
    public string PolicyName { get; init; } = "strict-zero-net";
    public string SdkVersion { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

public sealed record MxcUpdateCheckResult
{
    public bool Success { get; init; }
    public string InstalledSdkVersion { get; init; } = string.Empty;
    public string InstalledNativeVersion { get; init; } = string.Empty;
    public string? LatestGitHubTag { get; init; }
    public string? ReleaseUrl { get; init; }
    public bool IsUpToDate { get; init; }
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Service backend centralisant l'isolation par conteneurs d'exécution Microsoft MXC (Microsoft.Mxc.Sdk).
/// Fournit la découverte des capacités de l'hôte, l'exécution confinée (default-deny) et la traçabilité
/// automatique dans EnterpriseTelemetryService.
/// </summary>
public sealed class MxcSandboxService
{
    private static readonly Lazy<MxcSandboxService> _instance = new(() => new MxcSandboxService());
    public static MxcSandboxService Instance => _instance.Value;

    private static readonly HttpClient _updateHttpClient = CreateUpdateHttpClient();

    private MxcHostStatus? _cachedStatus;
    private readonly object _statusLock = new();

    public string SdkVersion { get; }

    private MxcSandboxService()
    {
        var ver = typeof(MxcContainer).Assembly.GetName().Version;
        SdkVersion = ver != null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "1.1.0";
    }

    private static HttpClient CreateUpdateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CopilotPlusDemoHub-MXC-Checker/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// Interroge le runtime natif MXC (mxc_ffi) et retourne l'état de support de la machine hôte.
    /// </summary>
    public MxcHostStatus GetHostStatus(bool forceRefresh = false)
    {
        lock (_statusLock)
        {
            if (_cachedStatus != null && !forceRefresh)
            {
                return _cachedStatus;
            }

            string nativeVersion = "Unavailable";
            string latestSchema = string.Empty;
            bool isSupported = false;
            string reason = string.Empty;
            var backendsList = new List<string>();
            string preferredBackend = "None";
            string preferredTier = "Unknown";

            try
            {
                latestSchema = SchemaVersions.LatestStable ?? string.Empty;
            }
            catch { }

            try
            {
                nativeVersion = MxcPlatform.NativeVersion ?? SdkVersion;
                var support = MxcPlatform.GetPlatformSupport();
                isSupported = support.IsSupported;
                reason = support.Reason ?? string.Empty;

                var backends = MxcPlatform.GetAvailableBackends();
                if (backends != null && backends.Count > 0)
                {
                    foreach (var b in backends)
                    {
                        string tierLabel = b.Tier.HasValue ? $" ({b.Tier.Value})" : string.Empty;
                        backendsList.Add($"{b.Backend}{tierLabel}");
                    }

                    var primary = backends.FirstOrDefault(b => b.Backend == ContainmentBackend.ProcessContainer)
                                  ?? backends[0];
                    preferredBackend = primary.Backend.ToString();
                    preferredTier = primary.Tier?.ToString() ?? "Default";
                }
                else if (support.AvailableMethods != null && support.AvailableMethods.Count > 0)
                {
                    foreach (var m in support.AvailableMethods)
                    {
                        backendsList.Add(m.ToString());
                    }
                    preferredBackend = support.AvailableMethods[0].ToString();
                }
            }
            catch (Exception ex)
            {
                isSupported = false;
                reason = $"Runtime natif MXC indisponible : {ex.Message}";
            }

            var (toolsInstalled, toolsPath) = DetectHostBinaries();

            _cachedStatus = new MxcHostStatus
            {
                SdkVersion = SdkVersion,
                NativeVersion = nativeVersion,
                LatestSchemaVersion = latestSchema,
                IsSupported = isSupported,
                SupportReason = reason,
                PreferredBackend = preferredBackend,
                PreferredTier = preferredTier,
                AvailableBackends = backendsList,
                HostToolsInstalled = toolsInstalled,
                HostToolsPath = toolsPath
            };

            return _cachedStatus;
        }
    }

    /// <summary>
    /// Vérifie si une requête MXC est compatible avec l'hôte sans lancer de conteneur.
    /// </summary>
    public (bool compatible, string tier, string? error) Probe(MxcExecutionOptions options)
    {
        try
        {
            var req = BuildContainerRequest(options);
            var probe = MxcContainer.Probe(req);
            bool ok = string.IsNullOrWhiteSpace(probe.Error) && probe.Tier.HasValue;
            return (ok, probe.Tier?.ToString() ?? "None", probe.Error);
        }
        catch (Exception ex)
        {
            return (false, "Error", ex.Message);
        }
    }

    /// <summary>
    /// Exécute une commande dans un conteneur d'exécution Microsoft MXC isolé et journalise
    /// automatiquement l'événement dans EnterpriseTelemetryService.
    /// </summary>
    public async Task<MxcExecutionOutcome> ExecuteSandboxedAsync(
        MxcExecutionOptions options,
        CancellationToken cancellationToken = default)
    {
        if (options == null || string.IsNullOrWhiteSpace(options.Command))
        {
            throw new ArgumentException("La commande MXC ne peut pas être vide.", nameof(options));
        }

        var hostStatus = GetHostStatus();
        var sw = Stopwatch.StartNew();

        try
        {
            var request = BuildContainerRequest(options);
            string resolvedTier = hostStatus.PreferredTier;
            try
            {
                var probe = MxcContainer.Probe(request);
                if (probe.Tier.HasValue)
                {
                    resolvedTier = probe.Tier.Value.ToString();
                }
            }
            catch { }

            ExecutionResult execResult = await MxcContainer.RunAsync(request, new RunOptions(), cancellationToken);
            sw.Stop();

            var outcome = new MxcExecutionOutcome
            {
                Success = !execResult.TimedOut && execResult.ExitCode == 0,
                ExitCode = execResult.ExitCode,
                TimedOut = execResult.TimedOut,
                Stdout = execResult.Stdout ?? string.Empty,
                Stderr = execResult.Stderr ?? string.Empty,
                LatencyMs = (int)sw.ElapsedMilliseconds,
                BackendUsed = hostStatus.PreferredBackend == "None" ? "ProcessContainer" : hostStatus.PreferredBackend,
                IsolationTier = resolvedTier,
                PolicyName = options.PolicyName,
                SdkVersion = SdkVersion,
                Warnings = execResult.Warnings ?? Array.Empty<string>()
            };

            if (options.RecordTelemetry)
            {
                await RecordMxcTelemetryAsync(options, outcome);
            }

            return outcome;
        }
        catch (MxcException mxcEx)
        {
            sw.Stop();
            string errDetail = string.IsNullOrWhiteSpace(mxcEx.Remediation)
                ? $"[{mxcEx.Code}] {mxcEx.Message}"
                : $"[{mxcEx.Code}] {mxcEx.Message} ({mxcEx.Remediation})";

            var outcome = new MxcExecutionOutcome
            {
                Success = false,
                ExitCode = -1,
                LatencyMs = (int)sw.ElapsedMilliseconds,
                BackendUsed = hostStatus.PreferredBackend,
                IsolationTier = hostStatus.PreferredTier,
                PolicyName = options.PolicyName,
                SdkVersion = SdkVersion,
                ErrorMessage = errDetail
            };

            if (options.RecordTelemetry)
            {
                await RecordMxcTelemetryAsync(options, outcome);
            }

            return outcome;
        }
        catch (Exception ex)
        {
            sw.Stop();
            var outcome = new MxcExecutionOutcome
            {
                Success = false,
                ExitCode = -1,
                LatencyMs = (int)sw.ElapsedMilliseconds,
                BackendUsed = hostStatus.PreferredBackend,
                IsolationTier = hostStatus.PreferredTier,
                PolicyName = options.PolicyName,
                SdkVersion = SdkVersion,
                ErrorMessage = ex.Message
            };

            if (options.RecordTelemetry)
            {
                await RecordMxcTelemetryAsync(options, outcome);
            }

            return outcome;
        }
    }

    /// <summary>
    /// Construit le dictionnaire de métadonnées normalisé MXC pour EnterpriseTelemetryService.
    /// </summary>
    public static Dictionary<string, object> BuildTelemetryMetadata(
        bool mxcUsed,
        string sdkVersion,
        string backend,
        string tier,
        string policyName,
        int exitCode,
        bool networkBlocked,
        bool timedOut = false,
        string? error = null)
    {
        var meta = new Dictionary<string, object>
        {
            ["mxc_used"] = mxcUsed,
            ["mxc_version"] = sdkVersion,
            ["mxc_backend"] = backend,
            ["mxc_tier"] = tier,
            ["mxc_policy"] = policyName,
            ["mxc_exit_code"] = exitCode,
            ["mxc_network_blocked"] = networkBlocked,
            ["mxc_timed_out"] = timedOut
        };

        if (!string.IsNullOrWhiteSpace(error))
        {
            meta["mxc_error"] = error;
        }

        return meta;
    }

    /// <summary>
    /// Vérifie à la demande si une version plus récente de microsoft/mxc existe sur GitHub Releases.
    /// Ne bloque jamais en mode hors-ligne.
    /// </summary>
    public async Task<MxcUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var status = GetHostStatus();
        try
        {
            using var response = await _updateHttpClient.GetAsync(
                "https://api.github.com/repos/microsoft/mxc/releases/latest",
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new MxcUpdateCheckResult
                {
                    Success = false,
                    InstalledSdkVersion = status.SdkVersion,
                    InstalledNativeVersion = status.NativeVersion,
                    Message = $"GitHub API HTTP {(int)response.StatusCode}"
                };
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            string tag = doc.RootElement.TryGetProperty("tag_name", out var tagEl)
                ? (tagEl.GetString() ?? string.Empty)
                : string.Empty;
            string url = doc.RootElement.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? "https://github.com/microsoft/mxc/releases")
                : "https://github.com/microsoft/mxc/releases";

            bool upToDate = CompareSemVerIsUpToDate(status.SdkVersion, tag);
            return new MxcUpdateCheckResult
            {
                Success = true,
                InstalledSdkVersion = status.SdkVersion,
                InstalledNativeVersion = status.NativeVersion,
                LatestGitHubTag = tag,
                ReleaseUrl = url,
                IsUpToDate = upToDate,
                Message = upToDate
                    ? $"À jour (SDK v{status.SdkVersion} / GitHub {tag})"
                    : $"Nouvelle release disponible : {tag} (installée : v{status.SdkVersion})"
            };
        }
        catch (Exception ex)
        {
            return new MxcUpdateCheckResult
            {
                Success = false,
                InstalledSdkVersion = status.SdkVersion,
                InstalledNativeVersion = status.NativeVersion,
                Message = $"Vérification en ligne indisponible (mode hors-ligne ou réseau restreint) : {ex.Message}"
            };
        }
    }

    public static bool CompareSemVerIsUpToDate(string installedVersion, string latestTag)
    {
        if (string.IsNullOrWhiteSpace(latestTag)) return true;

        string cleanInstalled = StripVersionPrefixAndSuffix(installedVersion);
        string cleanLatest = StripVersionPrefixAndSuffix(latestTag);

        if (Version.TryParse(cleanInstalled, out var vInstalled) &&
            Version.TryParse(cleanLatest, out var vLatest))
        {
            return vInstalled >= vLatest;
        }

        return string.Equals(cleanInstalled, cleanLatest, StringComparison.OrdinalIgnoreCase);
    }

    private static string StripVersionPrefixAndSuffix(string raw)
    {
        string s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            s = s.Substring(1);
        }
        int dashIdx = s.IndexOf('-');
        if (dashIdx > 0)
        {
            s = s.Substring(0, dashIdx);
        }
        return s;
    }

    private static ContainerRequest BuildContainerRequest(MxcExecutionOptions options)
    {
        var fs = new FilesystemPolicy();
        foreach (var ro in options.ReadonlyPaths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            fs.ReadonlyPaths.Add(ro);
        }
        foreach (var rw in options.ReadwritePaths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            fs.ReadwritePaths.Add(rw);
        }
        foreach (var deny in options.DeniedPaths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            fs.DeniedPaths.Add(deny);
        }

        var network = new NetworkPolicy
        {
            Egress = new NetworkEgressPolicy
            {
                Default = options.AllowNetwork ? NetworkAction.Allow : NetworkAction.Deny
            },
            Ingress = new NetworkIngressPolicy
            {
                Default = options.AllowNetwork ? NetworkAction.Allow : NetworkAction.Deny
            }
        };

        var request = new ContainerRequest(options.Command)
        {
            Filesystem = fs,
            Network = network,
            TimeoutMs = options.TimeoutMs,
            Containment = new Containment.Process()
        };

        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
        {
            request.WorkingDirectory = options.WorkingDirectory;
        }

        return request;
    }

    private static async Task RecordMxcTelemetryAsync(MxcExecutionOptions options, MxcExecutionOutcome outcome)
    {
        var metadata = BuildTelemetryMetadata(
            mxcUsed: true,
            sdkVersion: outcome.SdkVersion,
            backend: outcome.BackendUsed,
            tier: outcome.IsolationTier,
            policyName: outcome.PolicyName,
            exitCode: outcome.ExitCode,
            networkBlocked: !options.AllowNetwork,
            timedOut: outcome.TimedOut,
            error: outcome.ErrorMessage);

        await EnterpriseTelemetryService.Instance.RecordInferenceAsync(
            demoName: options.DemoName,
            requestedSilicon: "CPU",
            effectiveSilicon: "CPU",
            siliconDeviceName: $"MXC Sandbox ({outcome.BackendUsed})",
            latencyMs: Math.Max(1, outcome.LatencyMs),
            tokensPerSecond: 0.0,
            customPowerWatts: null,
            status: outcome.Success ? "SUCCESS" : "MXC_BLOCKED_OR_ERROR",
            metadata: metadata);
    }

    private static (bool installed, string? path) DetectHostBinaries()
    {
        try
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, ".local_tools", "mxc", "wxc-exec.exe"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".local_tools", "mxc", "wxc-exec.exe")),
                Path.Combine(Environment.CurrentDirectory, ".local_tools", "mxc", "wxc-exec.exe")
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c))
                {
                    return (true, Path.GetDirectoryName(c));
                }
            }

            // Check PATH
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (var dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string candidate = Path.Combine(dir.Trim(), "wxc-exec.exe");
                    if (File.Exists(candidate))
                    {
                        return (true, dir.Trim());
                    }
                }
            }
        }
        catch { }

        return (false, null);
    }
}
