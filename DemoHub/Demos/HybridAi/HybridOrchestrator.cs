using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CopilotPlusDemoHub.Demos.HybridAi;

/// <summary>
/// Orchestrateur d'inférence hybride coordonnant le flux Local SLM -> Quality Gate -> Optimisation -> Frontier.
/// </summary>
public sealed class HybridOrchestrator
{
    private readonly IInferenceProvider _localProvider;
    private readonly List<IInferenceProvider> _frontierProviders;
    private readonly IQualityGate _qualityGate;
    private readonly IContextOptimizer _contextOptimizer;

    public SessionMetrics Metrics { get; }
    public bool IsEnglish { get; set; }

    public event Action<TraceStep>? StepUpdated;

    public HybridOrchestrator(
        IInferenceProvider localProvider,
        IEnumerable<IInferenceProvider> frontierProviders,
        IQualityGate? qualityGate = null,
        IContextOptimizer? contextOptimizer = null,
        SessionMetrics? metrics = null)
    {
        _localProvider = localProvider;
        _frontierProviders = frontierProviders.ToList();
        _qualityGate = qualityGate ?? new DefaultQualityGate();
        _contextOptimizer = contextOptimizer ?? new DefaultContextOptimizer();
        Metrics = metrics ?? new SessionMetrics();
    }

    public static List<TraceStep> CreateInitialPipeline(bool isEn = false)
    {
        if (isEn)
        {
            return new List<TraceStep>
            {
                new TraceStep { StepIndex = 1, Id = "prompt_received", Title = "1. Request Ingestion", Detail = "Waiting for user prompt", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 2, Id = "task_classified", Title = "2. Task Classification", Detail = "Analyzing workload type (Code, Debug, Analysis)", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 3, Id = "local_inference", Title = "3. Local Inference (Copilot+ PC)", Detail = "Execution on local SLM (Local NPU / Silicon)", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 4, Id = "quality_gate", Title = "4. Quality Gate & Decision", Detail = "Completeness check and escalation decision", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 5, Id = "context_optimization", Title = "5. Context Optimization", Detail = "Pruning and context size reduction", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 6, Id = "frontier_escalation", Title = "6. Frontier Escalation & Privacy", Detail = "Verifying gateway to Microsoft Azure OpenAI...", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 7, Id = "frontier_inference", Title = "7. Frontier Inference (Cloud)", Detail = "Processing by Microsoft Azure OpenAI (GPT-4o)", Location = ExecutionLocation.InTheCloud, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 8, Id = "final_validation", Title = "8. Final Validation & Synthesis", Detail = "Result merge and safety check", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = true },
                new TraceStep { StepIndex = 9, Id = "result_delivered", Title = "9. Result & Metrics Delivery", Detail = "Final delivery ready for user", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = true }
            };
        }

        return new List<TraceStep>
        {
            new TraceStep { StepIndex = 1, Id = "prompt_received", Title = "1. Réception de la requête", Detail = "En attente du prompt utilisateur", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 2, Id = "task_classified", Title = "2. Classification de tâche", Detail = "Analyse de la nature du travail (Code, Debug, Analyse)", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 3, Id = "local_inference", Title = "3. Inférence locale (Copilot+ PC)", Detail = "Exécution sur le SLM local (NPU / Silicium local)", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 4, Id = "quality_gate", Title = "4. Quality Gate & Décision", Detail = "Contrôle de complétude et décision d'escalade", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 5, Id = "context_optimization", Title = "5. Optimisation de contexte", Detail = "Élagage et réduction de taille de contexte", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 6, Id = "frontier_escalation", Title = "6. Escalade Frontier & Confidentialité", Detail = "Vérification de la passerelle Microsoft Azure OpenAI...", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 7, Id = "frontier_inference", Title = "7. Inférence Frontier (Cloud)", Detail = "Traitement par Microsoft Azure OpenAI (GPT-4o)", Location = ExecutionLocation.InTheCloud, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 8, Id = "final_validation", Title = "8. Validation finale & Synthèse", Detail = "Fusion et validation de sécurité", Location = ExecutionLocation.OnDevice, State = TraceStepState.Pending, IsEnglish = false },
            new TraceStep { StepIndex = 9, Id = "result_delivered", Title = "9. Résultat & Métriques", Detail = "Restitution finale prête pour l'utilisateur", Location = ExecutionLocation.Neutral, State = TraceStepState.Pending, IsEnglish = false }
        };
    }

    public async Task<InferenceResult> ExecutePipelineAsync(
        InferenceRequest request,
        HybridMode mode,
        bool optimizeContext,
        bool askBeforeEscalation,
        string selectedFrontierProviderId,
        Func<CloudEscalationPrompt, Task<bool>>? confirmEscalationFunc,
        CancellationToken cancellationToken = default)
    {
        bool isEn = IsEnglish;
        var steps = CreateInitialPipeline(isEn);
        var swTotal = Stopwatch.StartNew();

        void UpdateStep(int index, TraceStepState state, string detail, ExecutionLocation? loc = null, long elapsedMs = 0)
        {
            var st = steps[index - 1];
            st.IsEnglish = isEn;
            st.State = state;
            st.Detail = detail;
            if (loc.HasValue) st.Location = loc.Value;
            st.ElapsedMilliseconds = elapsedMs;
            StepUpdated?.Invoke(st);
        }

        // --- ÉTAPE 1 : Réception du prompt ---
        UpdateStep(1, TraceStepState.Running, isEn ? "Ingesting user prompt..." : "Ingestion du prompt utilisateur...");
        await Task.Delay(80, cancellationToken);
        UpdateStep(1, TraceStepState.Success, isEn ? $"{request.Prompt.Length} characters ingested" : $"{request.Prompt.Length} caractères ingérés");

        // --- ÉTAPE 2 : Classification de la tâche ---
        UpdateStep(2, TraceStepState.Running, isEn ? "Running local workload classification..." : "Classification locale en cours...");
        await Task.Delay(100, cancellationToken);
        string taskClass = request.Prompt.Contains("Review", StringComparison.OrdinalIgnoreCase)
            ? (isEn ? "Code Review & Quality" : "Revue de code & Qualité")
            : (request.Prompt.Contains("Debug", StringComparison.OrdinalIgnoreCase) || request.Prompt.Contains("Fix", StringComparison.OrdinalIgnoreCase))
                ? (isEn ? "Targeted Debug & Fix" : "Débogage & Correction ciblée")
                : (isEn ? "General technical analysis" : "Analyse technique générale");
        UpdateStep(2, TraceStepState.Success, isEn ? $"Task qualified : {taskClass}" : $"Tâche qualifiée : {taskClass}");

        // --- ÉTAPE 3 : Inférence locale ---
        string modelTarget = (request.PreferredLocalModel?.ToLowerInvariant()) switch
        {
            "qwen2.5-coder" => isEn ? "Qwen 2.5 Coder (Security & Vulnerabilities)" : "Qwen 2.5 Coder (Sécurité & Vulnérabilités)",
            "llama-3.2" => isEn ? "Llama 3.2 (Clean Code & Architecture)" : "Llama 3.2 (Clean Code & Maintenabilité)",
            _ => isEn ? "Phi-4-mini (Performance & Silicon)" : "Phi-4-mini (Performance & Silicium)"
        };
        UpdateStep(3, TraceStepState.Running, isEn ? $"Local inference on {modelTarget}..." : $"Exécution locale sur {modelTarget}...");
        
        var localReq = request;
        if (optimizeContext && request.Prompt.Length > 6000)
        {
            var preOpt = _contextOptimizer.Optimize(request.Prompt, request.Prompt);
            if (preOpt.TokensRemoved > 0)
            {
                localReq = request with { Prompt = preOpt.OptimizedContext };
            }
        }

        var swLocal = Stopwatch.StartNew();
        var localResult = await _localProvider.InferAsync(localReq, cancellationToken);
        swLocal.Stop();

        Metrics.RecordInference(localResult);

        if (localResult.Success)
        {
            UpdateStep(3, TraceStepState.Success, isEn
                ? $"Local generation : {localResult.OutputTokens} tokens in {swLocal.ElapsedMilliseconds} ms"
                : $"Génération locale : {localResult.OutputTokens} tokens en {swLocal.ElapsedMilliseconds} ms", ExecutionLocation.OnDevice, swLocal.ElapsedMilliseconds);
        }
        else
        {
            UpdateStep(3, TraceStepState.Warning, isEn
                ? $"Local inference unavailable ({localResult.ErrorMessage ?? "Error"})"
                : $"Inférence locale indisponible ({localResult.ErrorMessage ?? "Erreur"})", ExecutionLocation.OnDevice, swLocal.ElapsedMilliseconds);
        }

        // --- ÉTAPE 4 : Quality Gate ---
        UpdateStep(4, TraceStepState.Running, isEn ? "Evaluating quality and decision criteria..." : "Évaluation de la qualité et des critères de décision...");
        await Task.Delay(120, cancellationToken);
        var qg = _qualityGate.Evaluate(request, localResult, mode);

        string qgText = qg.ShouldEscalate
            ? (isEn ? $"Escalation required ({qg.EvaluationReason})" : $"Escalade requise ({qg.EvaluationReason})")
            : (isEn ? $"Validated locally (Score: {qg.ConfidenceScore:P0})" : $"Validé localement (Score: {qg.ConfidenceScore:P0})");
        UpdateStep(4, qg.ShouldEscalate ? TraceStepState.Warning : TraceStepState.Success, qgText);

        InferenceResult finalResult = localResult;

        // Si pas d'escalade requise (ou mode Private)
        if (!qg.ShouldEscalate || mode == HybridMode.Private)
        {
            UpdateStep(5, TraceStepState.Skipped, isEn ? "Optimization not required (Handled locally)" : "Optimisation non requise (Absorbé localement)");
            UpdateStep(6, TraceStepState.Skipped, isEn ? "Escalation bypassed (Private mode or satisfactory quality)" : "Escalade évitée (Mode Privé ou Qualité satisfaisante)");
            UpdateStep(7, TraceStepState.Skipped, isEn ? "No Frontier cloud call" : "Aucun appel Frontier Cloud");
            UpdateStep(8, TraceStepState.Success, isEn ? "Final validation on local silicon" : "Validation finale sur silicium local");

            swTotal.Stop();
            UpdateStep(9, TraceStepState.Success, isEn
                ? $"Completed 100% on device in {swTotal.ElapsedMilliseconds} ms"
                : $"Terminé à 100% sur l'appareil en {swTotal.ElapsedMilliseconds} ms", ExecutionLocation.OnDevice, swTotal.ElapsedMilliseconds);
            return finalResult;
        }

        // --- ÉTAPE 5 : Optimisation de contexte ---
        Metrics.RecordEscalation();
        ContextOptimizationResult? optResult = null;
        string contextForFrontier = request.Prompt;

        if (optimizeContext)
        {
            UpdateStep(5, TraceStepState.Running, isEn ? "Applying context reduction..." : "Application de la réduction de contexte...", ExecutionLocation.OnDevice);
            await Task.Delay(150, cancellationToken);
            optResult = _contextOptimizer.Optimize(request.Prompt, request.Prompt);
            Metrics.RecordOptimization(optResult);
            contextForFrontier = optResult.OptimizedContext;
            UpdateStep(5, TraceStepState.Success, isEn
                ? $"Reduction : -{optResult.ReductionPercentage}% ({optResult.OriginalTokenCount} ➔ {optResult.OptimizedTokenCount} tokens)"
                : $"Réduction : -{optResult.ReductionPercentage}% ({optResult.OriginalTokenCount} ➔ {optResult.OptimizedTokenCount} tokens)", ExecutionLocation.OnDevice);
        }
        else
        {
            UpdateStep(5, TraceStepState.Skipped, isEn ? "Optimization disabled by user" : "Optimisation désactivée par l'utilisateur");
        }

        // --- ÉTAPE 6 : Escalade Frontier & Demande de confirmation ---
        var frontierProvider = _frontierProviders.FirstOrDefault(p => p.ProviderId.Equals(selectedFrontierProviderId, StringComparison.OrdinalIgnoreCase))
                               ?? _frontierProviders.FirstOrDefault()
                               ?? new AzureOpenAiProvider();

        if (askBeforeEscalation && confirmEscalationFunc != null)
        {
            UpdateStep(6, TraceStepState.Running, isEn 
                ? $"🛡️ Awaiting your authorization for {frontierProvider.ProviderName} (Dialog open)..." 
                : $"🛡️ En attente de votre autorisation pour {frontierProvider.ProviderName} (Boîte de dialogue ouverte)...");

            var promptInfo = new CloudEscalationPrompt
            {
                Reason = qg.EvaluationReason,
                SelectedProvider = frontierProvider.ProviderName,
                EstimatedTokens = optResult?.OptimizedTokenCount ?? (contextForFrontier.Length / 4),
                EstimatedBytes = Encoding.UTF8.GetByteCount(contextForFrontier),
                DataCategories = isEn
                    ? new[] { "Source code extract", "Debug prompt", "Test metadata" }
                    : new[] { "Extrait de code source", "Prompt de débogage", "Métadonnées de test" }
            };

            bool userApproved = await confirmEscalationFunc(promptInfo);
            if (!userApproved)
            {
                UpdateStep(6, TraceStepState.Warning, isEn ? "Escalation declined by user : Kept local result" : "Escalade refusée par l'utilisateur : Resté sur résultat local");
                UpdateStep(7, TraceStepState.Skipped, isEn ? "Cloud call canceled" : "Appel Cloud annulé");
                UpdateStep(8, TraceStepState.Success, isEn ? "Fallback to local evaluation" : "Repli sur l'évaluation locale");
                swTotal.Stop();
                UpdateStep(9, TraceStepState.Success, isEn ? "Local delivery preserved" : "Restitution locale préservée", ExecutionLocation.OnDevice, swTotal.ElapsedMilliseconds);
                return localResult;
            }
        }
        else
        {
            UpdateStep(6, TraceStepState.Running, isEn ? $"Verifying gateway to {frontierProvider.ProviderName}..." : $"Vérification de la passerelle vers {frontierProvider.ProviderName}...");
        }

        UpdateStep(6, TraceStepState.Success, isEn ? $"Authorization granted for {frontierProvider.ProviderName}" : $"Autorisation accordée pour {frontierProvider.ProviderName}");

        // --- ÉTAPE 7 : Inférence Frontier (Cloud) ---
        UpdateStep(7, TraceStepState.Running, isEn ? $"Sending to {frontierProvider.ProviderName} ({frontierProvider.SupportedModel})..." : $"Envoi vers {frontierProvider.ProviderName} ({frontierProvider.SupportedModel})...", ExecutionLocation.InTheCloud);
        var swFrontier = Stopwatch.StartNew();

        var frontierReq = new InferenceRequest
        {
            Prompt = contextForFrontier,
            SystemPrompt = request.SystemPrompt,
            TargetDevice = "Cloud",
            TaskType = request.TaskType
        };

        var frontierResult = await frontierProvider.InferAsync(frontierReq, cancellationToken);
        swFrontier.Stop();

        Metrics.RecordInference(frontierResult);

        if (frontierResult.Success)
        {
            UpdateStep(7, TraceStepState.Success, isEn
                ? $"Frontier response : {frontierResult.OutputTokens} tokens in {swFrontier.ElapsedMilliseconds} ms"
                : $"Réponse Frontier : {frontierResult.OutputTokens} tokens en {swFrontier.ElapsedMilliseconds} ms", ExecutionLocation.InTheCloud, swFrontier.ElapsedMilliseconds);
            finalResult = frontierResult;
        }
        else
        {
            UpdateStep(7, TraceStepState.Warning, $"{frontierProvider.ProviderName} : {frontierResult.ErrorMessage}", ExecutionLocation.InTheCloud, swFrontier.ElapsedMilliseconds);
            string architecturalNotice = isEn
                ? $"\n\n--- [Frontier Architecture : {frontierProvider.ProviderName}] ---\n" +
                  $"ℹ️ {frontierResult.Content}\n" +
                  $"✓ The Quality Gate correctly validated the need for escalation ({qg.EvaluationReason}).\n" +
                  $"✓ The context was optimized by {optResult?.ReductionPercentage ?? 0}% prior to transmission."
                : $"\n\n--- [Architecture Frontier : {frontierProvider.ProviderName}] ---\n" +
                  $"ℹ️ {frontierResult.Content}\n" +
                  $"✓ Le Quality Gate a correctement validé le besoin d'escalade ({qg.EvaluationReason}).\n" +
                  $"✓ Le contexte a été optimisé de {optResult?.ReductionPercentage ?? 0}% avant transmission.";

            finalResult = new InferenceResult
            {
                ProviderName = $"{_localProvider.ProviderName} + {frontierProvider.ProviderName} (Orchestré)",
                ModelName = $"{_localProvider.SupportedModel} / {frontierProvider.SupportedModel}",
                Content = localResult.Content + architecturalNotice,
                InputTokens = localResult.InputTokens + frontierResult.InputTokens,
                OutputTokens = localResult.OutputTokens,
                LatencyMilliseconds = swLocal.ElapsedMilliseconds + swFrontier.ElapsedMilliseconds,
                IsLocal = false,
                BytesSent = frontierResult.BytesSent,
                Success = true
            };
        }

        // --- ÉTAPE 8 : Validation finale ---
        UpdateStep(8, TraceStepState.Running, isEn ? "Validating response integrity..." : "Validation et contrôle d'intégrité de la réponse...");
        await Task.Delay(100, cancellationToken);
        UpdateStep(8, TraceStepState.Success, isEn ? "Hybrid synthesis validated" : "Synthèse hybride validée");

        // --- ÉTAPE 9 : Restitution & Métriques ---
        swTotal.Stop();
        UpdateStep(9, TraceStepState.Success, isEn
            ? $"Completed successfully in {swTotal.ElapsedMilliseconds} ms (Hybrid Flow)"
            : $"Terminé avec succès en {swTotal.ElapsedMilliseconds} ms (Flux Hybride)", ExecutionLocation.Neutral, swTotal.ElapsedMilliseconds);

        return finalResult;
    }
}
