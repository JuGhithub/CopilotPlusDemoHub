using System;
using System.Collections.Generic;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Composant de métriques de session pour le suivi de la consommation de tokens et des flux hybrides.
/// Conforme à la règle d'intégrité : aucune valeur simulée ou factice.
/// </summary>
public sealed class SessionMetrics
{
    private readonly object _lock = new();

    public int LocalInputTokens { get; private set; }
    public int LocalOutputTokens { get; private set; }
    public int LocalTotalTokens => LocalInputTokens + LocalOutputTokens;

    public int FrontierInputTokens { get; private set; }
    public int FrontierOutputTokens { get; private set; }
    public int FrontierTotalTokens => FrontierInputTokens + FrontierOutputTokens;

    public int TotalTokens => LocalTotalTokens + FrontierTotalTokens;

    public int LocalRequestsCount { get; private set; }
    public int FrontierRequestsCount { get; private set; }
    public int EscalationsCount { get; private set; }
    public long BytesSentToCloud { get; private set; }

    public int ContextTokensBeforeOptimization { get; private set; }
    public int ContextTokensAfterOptimization { get; private set; }
    public long ContextBytesBeforeOptimization { get; private set; }
    public long ContextBytesAfterOptimization { get; private set; }
    public long TotalLatencyMilliseconds { get; private set; }

    private readonly Dictionary<string, int> _tokensByModel = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _tokensByProvider = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, int> TokensByModel
    {
        get
        {
            lock (_lock) return new Dictionary<string, int>(_tokensByModel);
        }
    }

    public IReadOnlyDictionary<string, int> TokensByProvider
    {
        get
        {
            lock (_lock) return new Dictionary<string, int>(_tokensByProvider);
        }
    }

    public double LocalPercentage
    {
        get
        {
            int total = TotalTokens;
            return total > 0 ? Math.Round(((double)LocalTotalTokens / total) * 100.0, 1) : 0.0;
        }
    }

    public double FrontierPercentage
    {
        get
        {
            int total = TotalTokens;
            return total > 0 ? Math.Round(((double)FrontierTotalTokens / total) * 100.0, 1) : 0.0;
        }
    }

    public double ContextReductionPercentage
    {
        get
        {
            if (ContextTokensBeforeOptimization <= 0) return 0.0;
            int removed = Math.Max(0, ContextTokensBeforeOptimization - ContextTokensAfterOptimization);
            return Math.Round(((double)removed / ContextTokensBeforeOptimization) * 100.0, 1);
        }
    }

    /// <summary>
    /// Vitesse moyenne d'inférence en tokens de sortie générés par seconde.
    /// </summary>
    public double TokensPerSecond
    {
        get
        {
            int output = LocalOutputTokens + FrontierOutputTokens;
            double sec = TotalLatencyMilliseconds / 1000.0;
            return sec > 0 && output > 0 ? Math.Round(output / sec, 1) : 0.0;
        }
    }

    public void RecordInference(InferenceResult result)
    {
        lock (_lock)
        {
            if (result.IsLocal)
            {
                LocalInputTokens += result.InputTokens;
                LocalOutputTokens += result.OutputTokens;
                LocalRequestsCount++;
            }
            else
            {
                FrontierInputTokens += result.InputTokens;
                FrontierOutputTokens += result.OutputTokens;
                FrontierRequestsCount++;
                BytesSentToCloud += result.BytesSent;
            }

            TotalLatencyMilliseconds += result.LatencyMilliseconds;

            if (!string.IsNullOrWhiteSpace(result.ModelName))
            {
                _tokensByModel[result.ModelName] = _tokensByModel.GetValueOrDefault(result.ModelName) + result.TotalTokens;
            }

            if (!string.IsNullOrWhiteSpace(result.ProviderName))
            {
                _tokensByProvider[result.ProviderName] = _tokensByProvider.GetValueOrDefault(result.ProviderName) + result.TotalTokens;
            }
        }
    }

    public void RecordOptimization(ContextOptimizationResult opt)
    {
        lock (_lock)
        {
            ContextTokensBeforeOptimization += opt.OriginalTokenCount;
            ContextTokensAfterOptimization += opt.OptimizedTokenCount;
            ContextBytesBeforeOptimization += opt.OriginalBytes;
            ContextBytesAfterOptimization += opt.OptimizedBytes;
        }
    }

    public void RecordEscalation()
    {
        lock (_lock)
        {
            EscalationsCount++;
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            LocalInputTokens = 0;
            LocalOutputTokens = 0;
            FrontierInputTokens = 0;
            FrontierOutputTokens = 0;
            LocalRequestsCount = 0;
            FrontierRequestsCount = 0;
            EscalationsCount = 0;
            BytesSentToCloud = 0;
            ContextTokensBeforeOptimization = 0;
            ContextTokensAfterOptimization = 0;
            ContextBytesBeforeOptimization = 0;
            ContextBytesAfterOptimization = 0;
            TotalLatencyMilliseconds = 0;
            _tokensByModel.Clear();
            _tokensByProvider.Clear();
        }
    }
}
