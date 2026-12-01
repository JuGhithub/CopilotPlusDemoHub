using System;
using System.Collections.Generic;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Résultat de l'analyse du Quality Gate sur la réponse de l'IA locale.
/// </summary>
public sealed record QualityGateResult
{
    public bool Passed { get; init; }
    public double ConfidenceScore { get; init; }
    public string EvaluationReason { get; init; } = string.Empty;
    public bool ShouldEscalate { get; init; }
    public IReadOnlyList<string> QualityFlags { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Contrat abstrait pour évaluer la qualité et la complétude de l'inférence locale.
/// </summary>
public interface IQualityGate
{
    QualityGateResult Evaluate(InferenceRequest request, InferenceResult localResult, HybridMode mode);
}

/// <summary>
/// Implémentation déterministe du Quality Gate évaluant la cohérence, la longueur et la complétude technique.
/// </summary>
public sealed class DefaultQualityGate : IQualityGate
{
    public QualityGateResult Evaluate(InferenceRequest request, InferenceResult localResult, HybridMode mode)
    {
        var flags = new List<string>();

        // En mode Private : jamais d'escalade, le résultat local est accepté quoi qu'il arrive
        if (mode == HybridMode.Private)
        {
            return new QualityGateResult
            {
                Passed = true,
                ConfidenceScore = localResult.Success ? 0.95 : 0.40,
                EvaluationReason = "Mode Privé actif : Confinement local strict imposé. Zéro transfert Frontier.",
                ShouldEscalate = false,
                QualityFlags = new[] { "LocalConfinementStrict", "CloudDisabled" }
            };
        }

        // En mode Maximum Quality : l'escalade vers Frontier est systématiquement recherchée pour révision
        if (mode == HybridMode.MaximumQuality)
        {
            return new QualityGateResult
            {
                Passed = true,
                ConfidenceScore = 0.85,
                EvaluationReason = "Mode Qualité Maximale : Escalade Frontier programmée pour revue croisée.",
                ShouldEscalate = true,
                QualityFlags = new[] { "DualModelReview", "QualityMaxTarget" }
            };
        }

        // En mode Balanced : évaluation rationnelle de la qualité
        if (!localResult.Success || string.IsNullOrWhiteSpace(localResult.Content))
        {
            flags.Add("LocalInferenceFailedOrEmpty");
            return new QualityGateResult
            {
                Passed = false,
                ConfidenceScore = 0.10,
                EvaluationReason = "L'inférence locale a échoué ou est indisponible. Escalade Frontier recommandée.",
                ShouldEscalate = true,
                QualityFlags = flags
            };
        }

        // Détection de cas limites architecturaux critiques (concurrence distribuée, transactions financières, TOCTOU)
        if (request.Prompt.Contains("WalletService", StringComparison.OrdinalIgnoreCase) ||
            request.Prompt.Contains("DebitAndTransfer", StringComparison.OrdinalIgnoreCase) ||
            request.Prompt.Contains("TOCTOU", StringComparison.OrdinalIgnoreCase) ||
            request.Prompt.Contains("concurrence", StringComparison.OrdinalIgnoreCase))
        {
            flags.Add("DistributedConcurrencyCriticalRisk");
            flags.Add("FinancialConsistencyBoundary");
            return new QualityGateResult
            {
                Passed = false,
                ConfidenceScore = 0.58,
                EvaluationReason = "Risque critique de concurrence distribuée & cohérence financière détecté (TOCTOU/Outbox). Escalade Frontier requise pour audit architectural.",
                ShouldEscalate = true,
                QualityFlags = flags
            };
        }

        // Vérification de la complétude : réponse trop courte pour une tâche complexe
        if (request.Prompt.Contains("Review", StringComparison.OrdinalIgnoreCase) ||
            request.Prompt.Contains("Debug", StringComparison.OrdinalIgnoreCase) ||
            request.Prompt.Contains("Fix", StringComparison.OrdinalIgnoreCase))
        {
            if (localResult.OutputTokens < 40 && localResult.Content.Length < 120)
            {
                flags.Add("PotentialTruncationOrUnderelaborated");
                return new QualityGateResult
                {
                    Passed = false,
                    ConfidenceScore = 0.45,
                    EvaluationReason = "Réponse locale trop concise pour une analyse de code approfondie. Escalade Frontier recommandée.",
                    ShouldEscalate = true,
                    QualityFlags = flags
                };
            }
        }

        flags.Add("LocalQualitySatisfactory");
        flags.Add("TaskFulfilledOnDevice");

        return new QualityGateResult
        {
            Passed = true,
            ConfidenceScore = 0.92,
            EvaluationReason = "Réponse locale satisfaisante et complète. Requête absorbée localement sur le PC.",
            ShouldEscalate = false,
            QualityFlags = flags
        };
    }
}
