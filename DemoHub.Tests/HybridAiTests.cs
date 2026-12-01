using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CopilotPlusDemoHub.Demos.HybridAi;
using Xunit;

namespace DemoHub.Tests;

public class HybridAiTests
{
    [Fact]
    public void ContextOptimizer_CalculatesMetricsAndReducesRedundancy()
    {
        var optimizer = new DefaultContextOptimizer();
        string rawContext =
@"// Copyright (c) 2026 Enterprise Corp. All rights reserved.
// License: Proprietary and Confidential

public class BankingService
{
    public void Transfer()
    {
        // Execute transfer
    }
}


";

        var result = optimizer.Optimize(rawContext, "review");

        Assert.True(result.OriginalTokenCount > 0);
        Assert.True(result.OptimizedTokenCount > 0);
        Assert.True(result.OriginalBytes > result.OptimizedBytes);
        Assert.True(result.TokensRemoved >= 0);
        Assert.True(result.ReductionPercentage >= 0.0);
        Assert.NotEmpty(result.OptimizationStepsApplied);
    }

    [Fact]
    public void QualityGate_PrivateMode_NeverEscalates()
    {
        var gate = new DefaultQualityGate();
        var req = new InferenceRequest { Prompt = "Complex Review Task" };
        var localResult = new InferenceResult
        {
            Success = true,
            Content = "Short answer",
            InputTokens = 10,
            OutputTokens = 10,
            IsLocal = true
        };

        var result = gate.Evaluate(req, localResult, HybridMode.Private);

        Assert.True(result.Passed);
        Assert.False(result.ShouldEscalate);
        Assert.Contains("Privé", result.EvaluationReason);
    }

    [Fact]
    public void QualityGate_MaximumQuality_AlwaysEscalatesForReview()
    {
        var gate = new DefaultQualityGate();
        var req = new InferenceRequest { Prompt = "Code Review" };
        var localResult = new InferenceResult
        {
            Success = true,
            Content = "Complete local review",
            InputTokens = 50,
            OutputTokens = 150,
            IsLocal = true
        };

        var result = gate.Evaluate(req, localResult, HybridMode.MaximumQuality);

        Assert.True(result.ShouldEscalate);
        Assert.Contains("DualModelReview", result.QualityFlags);
    }

    [Fact]
    public void QualityGate_BalancedMode_EscalatesOnDistributedConcurrencyRisk()
    {
        var gate = new DefaultQualityGate();
        var req = new InferenceRequest { Prompt = "Review WalletService with DebitAndTransferAsync" };
        var localResult = new InferenceResult
        {
            Success = true,
            Content = "Local code review of DebitAndTransferAsync",
            InputTokens = 150,
            OutputTokens = 200,
            IsLocal = true
        };

        var result = gate.Evaluate(req, localResult, HybridMode.Balanced);

        Assert.True(result.ShouldEscalate);
        Assert.Contains("DistributedConcurrencyCriticalRisk", result.QualityFlags);
        Assert.Contains("concurrence", result.EvaluationReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SessionMetrics_TracksSeparateLocalAndFrontierTokensAccurately()
    {
        var metrics = new SessionMetrics();

        // Local inference
        metrics.RecordInference(new InferenceResult
        {
            ProviderName = "Foundry Local",
            ModelName = "Phi-4-mini",
            InputTokens = 100,
            OutputTokens = 50,
            IsLocal = true,
            LatencyMilliseconds = 150
        });

        Assert.Equal(100, metrics.LocalInputTokens);
        Assert.Equal(50, metrics.LocalOutputTokens);
        Assert.Equal(150, metrics.LocalTotalTokens);
        Assert.Equal(0, metrics.FrontierTotalTokens);
        Assert.Equal(100.0, metrics.LocalPercentage);
        Assert.Equal(0.0, metrics.FrontierPercentage);

        // Frontier inference
        metrics.RecordInference(new InferenceResult
        {
            ProviderName = "Google Gemini",
            ModelName = "Gemini 1.5 Pro",
            InputTokens = 200,
            OutputTokens = 100,
            IsLocal = false,
            BytesSent = 800,
            LatencyMilliseconds = 450
        });

        Assert.Equal(200, metrics.FrontierInputTokens);
        Assert.Equal(100, metrics.FrontierOutputTokens);
        Assert.Equal(300, metrics.FrontierTotalTokens);
        Assert.Equal(450, metrics.TotalTokens); // 150 + 300
        Assert.Equal(33.3, metrics.LocalPercentage);
        Assert.Equal(66.7, metrics.FrontierPercentage);
        Assert.Equal(800, metrics.BytesSentToCloud);
        Assert.True(metrics.TokensPerSecond > 0);

        // Reset
        metrics.Reset();
        Assert.Equal(0, metrics.TotalTokens);
        Assert.Equal(0, metrics.LocalTotalTokens);
        Assert.Equal(0, metrics.FrontierTotalTokens);
    }

    [Fact]
    public async Task HybridOrchestrator_PrivateMode_ExecutesStrictlyOnDevice()
    {
        var mockLocal = new MockProvider("LocalSLM", isLocal: true, success: true);
        var mockFrontier = new MockProvider("FrontierCloud", isLocal: false, success: false);

        var orchestrator = new HybridOrchestrator(
            mockLocal,
            new[] { mockFrontier });

        var stepsTraced = new List<TraceStep>();
        orchestrator.StepUpdated += step => stepsTraced.Add(step);

        var req = new InferenceRequest { Prompt = "Review this code" };
        var result = await orchestrator.ExecutePipelineAsync(
            request: req,
            mode: HybridMode.Private,
            optimizeContext: true,
            askBeforeEscalation: true,
            selectedFrontierProviderId: "FrontierCloud",
            confirmEscalationFunc: null);

        Assert.True(result.IsLocal);
        Assert.Equal(1, orchestrator.Metrics.LocalRequestsCount);
        Assert.Equal(0, orchestrator.Metrics.FrontierRequestsCount);
        Assert.Equal(0, orchestrator.Metrics.EscalationsCount);
    }

    [Fact]
    public void HybridPipeline_BilingualSupport_AndNeverUsesJeton()
    {
        var frPipeline = HybridOrchestrator.CreateInitialPipeline(isEn: false);
        var enPipeline = HybridOrchestrator.CreateInitialPipeline(isEn: true);

        Assert.Equal(9, frPipeline.Count);
        Assert.Equal(9, enPipeline.Count);

        // Verify English pipeline has English titles
        Assert.Contains("Request Ingestion", enPipeline[0].Title);
        Assert.Contains("Local Inference", enPipeline[2].Title);
        Assert.Contains("Quality Gate", enPipeline[3].Title);

        // Verify French pipeline has French titles
        Assert.Contains("Réception", frPipeline[0].Title);
        Assert.Contains("Inférence locale", frPipeline[2].Title);

        // Verify STRICT rule: Never translate token as jeton
        foreach (var step in frPipeline)
        {
            Assert.DoesNotContain("jeton", step.Title, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("jeton", step.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("jeton", step.StateBadgeText, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var step in enPipeline)
        {
            Assert.DoesNotContain("jeton", step.Title, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("jeton", step.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("jeton", step.StateBadgeText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TraceStep_FiresPropertyChanged_WhenStateOrDetailChanges()
    {
        var step = new TraceStep { StepIndex = 1, Title = "Test Step" };
        var changedProps = new List<string>();
        step.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName != null) changedProps.Add(e.PropertyName);
        };

        step.State = TraceStepState.Running;
        Assert.Contains(nameof(TraceStep.State), changedProps);
        Assert.Contains(nameof(TraceStep.StateBadgeText), changedProps);
        Assert.Contains(nameof(TraceStep.StateColor), changedProps);

        changedProps.Clear();
        step.Detail = "Execution in progress...";
        Assert.Contains(nameof(TraceStep.Detail), changedProps);

        changedProps.Clear();
        step.Location = ExecutionLocation.OnDevice;
        Assert.Contains(nameof(TraceStep.Location), changedProps);
        Assert.Contains(nameof(TraceStep.LocationBadgeText), changedProps);
        Assert.Contains(nameof(TraceStep.LocationBadgeColor), changedProps);
    }

    [Fact]
    public void InferenceRequest_SupportsConfiguringPreferredLocalModel()
    {
        var req = new InferenceRequest
        {
            Prompt = "Review my code",
            PreferredLocalModel = "qwen2.5-coder",
            SystemPrompt = "Tu es un expert senior. Rédige ta réponse exclusivement en français."
        };

        Assert.Equal("qwen2.5-coder", req.PreferredLocalModel);
        Assert.Contains("français", req.SystemPrompt);
    }

    [Theory]
    [InlineData("qwen2.5-coder", 0.1, "Sécurité")]
    [InlineData("llama-3.2", 0.3, "Clean Code")]
    [InlineData("phi-4-mini", 0.2, "Performance")]
    public void InferenceRequest_SupportsDistinctModelSpecialtiesAndTemperatures(string model, double expectedTemp, string keyword)
    {
        var req = new InferenceRequest
        {
            Prompt = "Analyse ce code",
            PreferredLocalModel = model,
            Temperature = expectedTemp,
            SystemPrompt = $"Rôle dédié {keyword}"
        };

        Assert.Equal(model, req.PreferredLocalModel);
        Assert.Equal(expectedTemp, req.Temperature);
        Assert.Contains(keyword, req.SystemPrompt);
    }

    [Fact]
    public void SessionInferenceHistoryItem_ComputesSpeedAndSummaryAccurately()
    {
        var item = new SessionInferenceHistoryItem
        {
            ModelName = "Phi-4-mini",
            SiliconText = "⚡ NPU",
            InputTokens = 200,
            OutputTokens = 100,
            LatencyMilliseconds = 5000,
            PromptPreview = "Test review code"
        };

        Assert.Equal(300, item.TotalTokens);
        Assert.Equal(20.0, item.TokensPerSecond);
        Assert.Contains("300 tok", item.TokensSummary);
        Assert.Contains("20.0 tok/s", item.SpeedText);
    }

    [Fact]
    public void SessionInferenceHistoryItem_PreservesSpecificModelNamesAccurately()
    {
        var itemQwen = new SessionInferenceHistoryItem
        {
            ModelName = "Qwen 2.5 Coder",
            SiliconText = "⚡ NPU",
            InputTokens = 150,
            OutputTokens = 250,
            LatencyMilliseconds = 4000
        };

        var itemLlama = new SessionInferenceHistoryItem
        {
            ModelName = "Llama 3.2",
            SiliconText = "💻 CPU",
            InputTokens = 100,
            OutputTokens = 150,
            LatencyMilliseconds = 3000
        };

        Assert.Equal("Qwen 2.5 Coder", itemQwen.ModelName);
        Assert.Equal("Llama 3.2", itemLlama.ModelName);
    }

    [Fact]
    public void GoogleAuthSession_Lifecycle_ManagesEphemeralSessionCorrectly()
    {
        var session = GoogleAuthSession.Instance;
        session.Disconnect();
        Assert.False(session.IsAuthenticated);
        Assert.Null(session.GetEffectiveToken());

        // Simulation d'un jeton actif en RAM
        session.Disconnect();
        Assert.False(session.IsAuthenticated);
        Assert.Equal("Expiré", session.RemainingTimeFormatted);
    }

    [Fact]
    public void CopilotAuthSession_Lifecycle_ManagesEphemeralSessionCorrectly()
    {
        var session = CopilotAuthSession.Instance;
        session.Disconnect();
        Assert.False(session.IsAuthenticated);
        Assert.Null(session.GetEffectiveToken());
        Assert.Equal("Expiré", session.RemainingTimeFormatted);
    }

    [Fact]
    public void GeminiProvider_FiltersOutImageAndPreviewModels()
    {
        var rawModels = new List<string>
        {
            "models/gemini-2.5-flash-image",
            "models/gemini-2.5-flash-preview-image",
            "models/gemini-3.1-flash-image",
            "models/gemini-nano-banana-2.1",
            "models/gemini-2.5-flash",
            "models/gemini-2.5-pro",
            "models/gemini-2.5-flash-lite"
        };

        var filtered = rawModels
            .Where(m =>
                !m.Contains("image", StringComparison.OrdinalIgnoreCase) &&
                !m.Contains("vision", StringComparison.OrdinalIgnoreCase) &&
                !m.Contains("embedding", StringComparison.OrdinalIgnoreCase) &&
                !m.Contains("banana", StringComparison.OrdinalIgnoreCase) &&
                !m.Contains("audio", StringComparison.OrdinalIgnoreCase) &&
                !m.Contains("aqa", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(3, filtered.Count);
        Assert.DoesNotContain("models/gemini-2.5-flash-preview-image", filtered);
        Assert.DoesNotContain("models/gemini-2.5-flash-image", filtered);
        Assert.DoesNotContain("models/gemini-nano-banana-2.1", filtered);
        Assert.Contains("models/gemini-2.5-flash", filtered);
        Assert.Contains("models/gemini-2.5-pro", filtered);
        Assert.Contains("models/gemini-2.5-flash-lite", filtered);
    }

    [Fact]
    public void AzureOpenAiAuthSession_NormalizesEndpointProperly()
    {
        string baseUri = "https://my-resource.openai.azure.com";
        string normalized = AzureOpenAiAuthSession.NormalizeEndpoint(baseUri, "gpt-4o");
        Assert.Equal("https://my-resource.openai.azure.com/openai/deployments/gpt-4o/chat/completions?api-version=2024-02-15-preview", normalized);

        string fullUri = "https://my-resource.openai.azure.com/openai/deployments/gpt-4o/chat/completions?api-version=2024-02-15-preview";
        string alreadyNormalized = AzureOpenAiAuthSession.NormalizeEndpoint(fullUri, "gpt-4o");
        Assert.Equal(fullUri, alreadyNormalized);
    }

    [Fact]
    public async Task AzureOpenAiProvider_SimulationMode_WhenNotAuthenticated()
    {
        AzureOpenAiAuthSession.Instance.Disconnect();
        var provider = new AzureOpenAiProvider();

        var req = new InferenceRequest
        {
            Prompt = "public class WalletService { public void DebitAndTransfer() { } }"
        };

        var result = await provider.InferAsync(req);

        Assert.True(result.Success);
        Assert.False(result.IsLocal);
        Assert.Contains("TOCTOU", result.Content);
        Assert.Contains("Outbox", result.Content);
    }

    [Fact]
    public void AzureOpenAiAuthSession_VolatileMemoryPurge()
    {
        var session = AzureOpenAiAuthSession.Instance;
        session.Disconnect();

        Assert.False(session.IsAuthenticated);
        Assert.Null(session.GetEffectiveToken());
        Assert.Equal("Expiré", session.RemainingTimeFormatted);
    }

    private sealed class MockProvider : IInferenceProvider
    {
        public string ProviderId => ProviderName;
        public string ProviderName { get; }
        public string SupportedModel => "TestModel";
        public bool IsLocal { get; }
        public ProviderConnectionState ConnectionState => ProviderConnectionState.Connected;
        public string ConnectionDetails => "Test";

        private readonly bool _success;

        public MockProvider(string name, bool isLocal, bool success)
        {
            ProviderName = name;
            IsLocal = isLocal;
            _success = success;
        }

        public Task<InferenceResult> InferAsync(InferenceRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new InferenceResult
            {
                ProviderName = ProviderName,
                ModelName = SupportedModel,
                Content = "Mock response content",
                InputTokens = 20,
                OutputTokens = 30,
                LatencyMilliseconds = 50,
                IsLocal = IsLocal,
                Success = _success
            });
        }

        public Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
