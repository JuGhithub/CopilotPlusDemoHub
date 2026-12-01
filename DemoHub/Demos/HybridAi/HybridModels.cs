using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Mode d'orchestration hybride de l'inférence.
/// </summary>
public enum HybridMode
{
    /// <summary>
    /// IA Locale uniquement. Zéro émission cloud, confidentialité absolue.
    /// </summary>
    Private,

    /// <summary>
    /// IA Locale en première intention, escalade Frontier si le Quality Gate le requiert.
    /// </summary>
    Balanced,

    /// <summary>
    /// Résultat initial local enrichi et révisé par un modèle Frontier.
    /// </summary>
    MaximumQuality
}

/// <summary>
/// État de connexion d'un fournisseur d'inférence.
/// </summary>
public enum ProviderConnectionState
{
    NotConfigured,
    Disconnected,
    Connecting,
    Connected,
    Error
}

/// <summary>
/// Emplacement d'exécution d'une étape de la trace hybride.
/// </summary>
public enum ExecutionLocation
{
    Neutral,
    OnDevice,
    InTheCloud
}

/// <summary>
/// Statut d'une étape dans la trace d'inférence.
/// </summary>
public enum TraceStepState
{
    Pending,
    Running,
    Success,
    Warning,
    Failed,
    Skipped
}

/// <summary>
/// Requête d'inférence soumise à un fournisseur.
/// </summary>
public sealed record InferenceRequest
{
    public string Prompt { get; init; } = string.Empty;
    public string SystemPrompt { get; init; } = string.Empty;
    public string? ContextData { get; init; }
    public double Temperature { get; init; } = 0.2;
    public int MaxTokens { get; init; } = 800;
    public string? TargetDevice { get; init; }
    public string TaskType { get; init; } = "General";
    public string? PreferredLocalModel { get; init; } = "phi-4-mini";
}

/// <summary>
/// Résultat d'inférence normalisé issu d'un fournisseur local ou frontier.
/// </summary>
public sealed record InferenceResult
{
    public string ProviderName { get; init; } = string.Empty;
    public string ModelName { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
    public int TotalTokens => InputTokens + OutputTokens;
    public long LatencyMilliseconds { get; init; }
    public bool IsLocal { get; init; }
    public long BytesSent { get; init; }
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Étape du pipeline de trace hybride visualisée en temps réel.
/// Implémente INotifyPropertyChanged pour réactivité dynamique dans l'interface WPF.
/// </summary>
public sealed class TraceStep : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public int StepIndex { get; init; }
    public string Id { get; init; } = string.Empty;

    private string _title = string.Empty;
    public string Title
    {
        get => _title;
        set
        {
            if (_title != value)
            {
                _title = value;
                OnPropertyChanged();
            }
        }
    }

    private string _detail = string.Empty;
    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail != value)
            {
                _detail = value;
                OnPropertyChanged();
            }
        }
    }

    private ExecutionLocation _location = ExecutionLocation.Neutral;
    public ExecutionLocation Location
    {
        get => _location;
        set
        {
            if (_location != value)
            {
                _location = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(LocationBadgeText));
                OnPropertyChanged(nameof(LocationBadgeColor));
                OnPropertyChanged(nameof(LocationBadgeForeground));
            }
        }
    }

    private TraceStepState _state = TraceStepState.Pending;
    public TraceStepState State
    {
        get => _state;
        set
        {
            if (_state != value)
            {
                _state = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StateBadgeText));
                OnPropertyChanged(nameof(StateColor));
            }
        }
    }

    private long _elapsedMilliseconds;
    public long ElapsedMilliseconds
    {
        get => _elapsedMilliseconds;
        set
        {
            if (_elapsedMilliseconds != value)
            {
                _elapsedMilliseconds = value;
                OnPropertyChanged();
            }
        }
    }

    private bool _isEnglish;
    public bool IsEnglish
    {
        get => _isEnglish;
        set
        {
            if (_isEnglish != value)
            {
                _isEnglish = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(LocationBadgeText));
                OnPropertyChanged(nameof(StateBadgeText));
            }
        }
    }

    public string LocationBadgeText => Location switch
    {
        ExecutionLocation.OnDevice => "⚡ ON DEVICE",
        ExecutionLocation.InTheCloud => "☁️ CLOUD FRONTIER",
        _ => IsEnglish ? "⚙️ ORCHESTRATOR" : "⚙️ ORCHESTRATEUR"
    };

    public string LocationBadgeColor => Location switch
    {
        ExecutionLocation.OnDevice => "#064E3B",
        ExecutionLocation.InTheCloud => "#1E3A8A",
        _ => "#1E293B"
    };

    public string LocationBadgeForeground => Location switch
    {
        ExecutionLocation.OnDevice => "#34D399",
        ExecutionLocation.InTheCloud => "#60A5FA",
        _ => "#94A3B8"
    };

    public string StateBadgeText => State switch
    {
        TraceStepState.Pending => IsEnglish ? "Pending" : "En attente",
        TraceStepState.Running => IsEnglish ? "Running..." : "En cours...",
        TraceStepState.Success => IsEnglish ? "Success" : "Validé",
        TraceStepState.Warning => IsEnglish ? "Warning" : "Vigilance",
        TraceStepState.Failed => IsEnglish ? "Failed" : "Échec",
        TraceStepState.Skipped => IsEnglish ? "Skipped" : "Ignoré",
        _ => State.ToString()
    };

    public string StateColor => State switch
    {
        TraceStepState.Pending => "#475569",
        TraceStepState.Running => "#0284C7",
        TraceStepState.Success => "#10B981",
        TraceStepState.Warning => "#F59E0B",
        TraceStepState.Failed => "#EF4444",
        TraceStepState.Skipped => "#64748B",
        _ => "#475569"
    };
}

/// <summary>
/// Demande d'autorisation de transfert Cloud avant escalade.
/// </summary>
public sealed record CloudEscalationPrompt
{
    public string Reason { get; init; } = string.Empty;
    public string SelectedProvider { get; init; } = string.Empty;
    public int EstimatedTokens { get; init; }
    public long EstimatedBytes { get; init; }
    public IReadOnlyList<string> DataCategories { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Élément d'historique d'inférence en mémoire vive de session (strictement volatile, jamais sauvegardé sur disque).
/// </summary>
public sealed class SessionInferenceHistoryItem
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public string TimeText => Timestamp.ToString("HH:mm:ss");
    public string ModelName { get; init; } = string.Empty;
    public string SiliconText { get; init; } = "⚡ NPU";
    public string SiliconBadgeColor { get; init; } = "#064E3B";
    public string SiliconBadgeForeground { get; init; } = "#34D399";
    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
    public int TotalTokens => InputTokens + OutputTokens;
    public string TokensSummary => $"{TotalTokens:N0} tok ({InputTokens} in / {OutputTokens} out)";
    public long LatencyMilliseconds { get; init; }
    public double TokensPerSecond => LatencyMilliseconds > 0 && OutputTokens > 0
        ? Math.Round(OutputTokens / (LatencyMilliseconds / 1000.0), 1)
        : 0.0;
    public string SpeedText => TokensPerSecond > 0
        ? $"{TokensPerSecond:F1} tok/s • {LatencyMilliseconds / 1000.0:F1}s"
        : $"{LatencyMilliseconds / 1000.0:F1}s";
    public string PromptPreview { get; init; } = string.Empty;
}
