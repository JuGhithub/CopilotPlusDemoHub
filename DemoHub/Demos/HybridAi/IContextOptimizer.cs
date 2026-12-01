using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Résultat détaillé d'une passe d'optimisation de contexte pour modèle Frontier.
/// </summary>
public sealed record ContextOptimizationResult
{
    public string OriginalContext { get; init; } = string.Empty;
    public string OptimizedContext { get; init; } = string.Empty;
    public int OriginalTokenCount { get; init; }
    public int OptimizedTokenCount { get; init; }
    public int TokensRemoved => Math.Max(0, OriginalTokenCount - OptimizedTokenCount);

    public double ReductionPercentage => OriginalTokenCount > 0
        ? Math.Round(((double)TokensRemoved / OriginalTokenCount) * 100.0, 1)
        : 0.0;

    public long OriginalBytes { get; init; }
    public long OptimizedBytes { get; init; }
    public IReadOnlyList<string> OptimizationStepsApplied { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Abstraction pour l'élagage, le filtrage et la compression sémantique du contexte avant transmission Frontier.
/// </summary>
public interface IContextOptimizer
{
    string OptimizerName { get; }
    ContextOptimizationResult Optimize(string rawContext, string prompt);
}

/// <summary>
/// Implémentation déterministe de premier niveau (élagage des commentaires verbeux, logs redondants, lignes vides).
/// Conçue pour être étendue par des optimiseurs basés sur Roslyn AST, filtrage SLM ou compression Headroom.
/// </summary>
public sealed class DefaultContextOptimizer : IContextOptimizer
{
    public string OptimizerName => "Heuristic Deterministic Reducer (Comments, TraceLogs & Whitespace)";

    public ContextOptimizationResult Optimize(string rawContext, string prompt)
    {
        if (string.IsNullOrWhiteSpace(rawContext))
        {
            return new ContextOptimizationResult
            {
                OriginalContext = string.Empty,
                OptimizedContext = string.Empty,
                OriginalTokenCount = 0,
                OptimizedTokenCount = 0,
                OriginalBytes = 0,
                OptimizedBytes = 0,
                OptimizationStepsApplied = new[] { "Contexte vide ou nul (aucune transformation requise)" }
            };
        }

        long origBytes = Encoding.UTF8.GetByteCount(rawContext);
        int origTokens = CountTokens(rawContext);

        var steps = new List<string>();
        string current = rawContext;

        // 1. Suppression des répétitions de sauts de ligne et espaces superflus
        int beforeLines = current.Length;
        current = Regex.Replace(current, @"\n{3,}", "\n\n");
        current = Regex.Replace(current, @"[ \t]+$", "", RegexOptions.Multiline);
        if (current.Length < beforeLines)
        {
            steps.Add("Normalisation des sauts de ligne et espaces vides");
        }

        // 2. Élagage des commentaires de licence ou de documentation répétitive
        int beforeComments = current.Length;
        current = Regex.Replace(current, @"/\*.*?(Copyright|License).*?\*/", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        current = Regex.Replace(current, @"^\s*//\s*(Copyright|License|Author:).*?$", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (current.Length < beforeComments)
        {
            steps.Add("Élagage des bandeaux d'en-tête et métadonnées juridiques");
        }

        // 3. Condensation des traces de piles ou logs d'appels volumineux
        int beforeLogs = current.Length;
        current = Regex.Replace(current, @"(at\s+[\w\.]+\(.*?\)\s+in\s+.*?:\w+\s+\d+\s*\n){4,}", "    [... 4+ frames de pile d'appel condensées ...]\n");
        if (current.Length < beforeLogs)
        {
            steps.Add("Condensation des trames d'appels de pile (Stack Traces)");
        }

        long optBytes = Encoding.UTF8.GetByteCount(current);
        int optTokens = CountTokens(current);

        if (steps.Count == 0)
        {
            steps.Add("Analyse syntaxique sans réduction requise (contexte déjà compact)");
        }

        return new ContextOptimizationResult
        {
            OriginalContext = rawContext,
            OptimizedContext = current,
            OriginalTokenCount = origTokens,
            OptimizedTokenCount = optTokens,
            OriginalBytes = origBytes,
            OptimizedBytes = optBytes,
            OptimizationStepsApplied = steps
        };
    }

    public static int CountTokens(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        // Comptage réel et déterministe des tokens lexicaux (mots, identifiants, symboles, ponctuation)
        return Regex.Matches(text, @"\w+|[^\w\s]").Count;
    }
}
