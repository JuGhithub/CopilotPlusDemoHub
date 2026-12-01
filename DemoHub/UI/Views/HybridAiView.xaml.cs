using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CopilotPlusDemoHub.Core;
using CopilotPlusDemoHub.Demos.HybridAi;

namespace CopilotPlusDemoHub.UI.Views;

public partial class HybridAiView : UserControl, IDisposable
{
    private readonly FoundryClient _foundryClient;
    private readonly Func<string> _getDeviceFunc;
    private readonly Func<string> _getEffectiveDeviceFunc;
    private LocalizationService? _localizer;

    private readonly LocalInferenceProvider _localProvider;
    private readonly AzureOpenAiProvider _azureProvider;
    private readonly HybridOrchestrator _orchestrator;

    private readonly ObservableCollection<TraceStep> _traceSteps = new();
    private readonly ObservableCollection<SessionInferenceHistoryItem> _sessionHistory = new();
    private TaskCompletionSource<bool>? _escalationApprovalTcs;
    private CancellationTokenSource? _pipelineCts;
    private readonly DispatcherTimer _authCountdownTimer;
    private bool _isDisposed;
    private bool _isInitialized;

    private const string SampleCodeReviewTextEn =
@"Review the selected C# code.
Identify correctness, performance, security, and maintainability issues.
Prioritize the issues by severity and propose concrete fixes.
Do not modify the code yet.

// Target Code Snippet:
public async Task<string> ProcessUserDataAsync(int userId)
{
    var user = _repository.Users.FirstOrDefault(u => u.Id == userId);
    if (user == null) return null;
    var hash = System.Security.Cryptography.MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(user.Password));
    return Convert.ToBase64String(hash);
}";

    private const string SampleCodeReviewTextFr =
@"Examinez le code C# sélectionné.
Identifiez les problèmes d'exactitude, de performance, de sécurité et de maintenabilité.
Hiérarchisez les problèmes par gravité et proposez des correctifs concrets.
Ne modifiez pas encore le code.
Rédigez votre analyse et vos recommandations exclusivement en français.

// Extrait de code cible :
public async Task<string> ProcessUserDataAsync(int userId)
{
    var user = _repository.Users.FirstOrDefault(u => u.Id == userId);
    if (user == null) return null;
    var hash = System.Security.Cryptography.MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(user.Password));
    return Convert.ToBase64String(hash);
}";

    private const string SampleDebugFixTextEn =
@"Analyze the selected C# code and its test results.
Identify the root cause of the failures and propose the smallest safe correction.
Explain why the issue occurs and generate the corrected code.
The final solution must compile and pass all tests.

// Failing Test Output:
// System.NullReferenceException: Object reference not set to an instance of an object
// at BankingService.TransferFunds(Account from, Account to, decimal amount) in BankingService.cs:line 42";

    private const string SampleDebugFixTextFr =
@"Analysez le code C# sélectionné et les résultats des tests.
Identifiez la cause racine des échecs et proposez la correction minimale sécurisée.
Expliquez pourquoi le problème survient et générez le code corrigé.
La solution finale doit compiler et réussir tous les tests.
Rédigez votre analyse et vos explications exclusivement en français.

// Sortie du test en échec :
// System.NullReferenceException: Object reference not set to an instance of an object
// at BankingService.TransferFunds(Account from, Account to, decimal amount) in BankingService.cs:line 42";

    private const string SampleConcurrencyEscalationTextEn =
@"Review this critical banking debit and transfer service.
Analyze concurrency, data consistency, and network fault tolerance risks.
Provide a security audit and long-term architectural refactoring recommendations.
Write your analysis and recommendations strictly in English.

// Critical Snippet: Wallet & Banking Debit Service
public class WalletService
{
    private readonly DbContext _db;
    private readonly HttpClient _paymentGateway;

    // Account debit and external bank transfer
    public async Task<bool> DebitAndTransferAsync(int userId, decimal amount, string destinationIban)
    {
        var user = await _db.Users.FindAsync(userId);
        
        // 1. Balance verification
        if (user.Balance < amount)
            return false;

        // 2. External banking gateway call
        var response = await _paymentGateway.PostAsJsonAsync(""https://api.bank.com/transfer"", new { Iban = destinationIban, Amount = amount });
        if (!response.IsSuccessStatusCode)
            return false;

        // 3. Balance deduction
        user.Balance -= amount;
        await _db.SaveChangesAsync();

        return true;
    }
}";

    private const string SampleConcurrencyEscalationTextFr =
@"Examinez ce service bancaire critique de virement et de débit.
Analysez les risques de concurrence, de consistance des données et de tolérance aux pannes réseau.
Proposez un audit de sécurité et une architecture de refactoring pérenne.
Rédigez votre analyse et vos recommandations exclusivement en français.

// Extrait critique : Service de Portefeuille & Débit Bancaire
public class WalletService
{
    private readonly DbContext _db;
    private readonly HttpClient _paymentGateway;

    // Débit du compte et virement bancaire externe
    public async Task<bool> DebitAndTransferAsync(int userId, decimal amount, string destinationIban)
    {
        var user = await _db.Users.FindAsync(userId);
        
        // 1. Contrôle du solde
        if (user.Balance < amount)
            return false;

        // 2. Appel passerelle bancaire externe
        var response = await _paymentGateway.PostAsJsonAsync(""https://api.bank.com/transfer"", new { Iban = destinationIban, Amount = amount });
        if (!response.IsSuccessStatusCode)
            return false;

        // 3. Débit du solde
        user.Balance -= amount;
        await _db.SaveChangesAsync();

        return true;
    }
}";

    public HybridAiView(
        FoundryClient foundryClient,
        LocalizationService localizer,
        Func<string> getDeviceFunc,
        Func<string> getEffectiveDeviceFunc)
    {
        _foundryClient = foundryClient;
        _localizer = localizer;
        _getDeviceFunc = getDeviceFunc;
        _getEffectiveDeviceFunc = getEffectiveDeviceFunc;

        _localProvider = new LocalInferenceProvider(_foundryClient, _getEffectiveDeviceFunc);
        _azureProvider = new AzureOpenAiProvider();

        _orchestrator = new HybridOrchestrator(
            _localProvider,
            new IInferenceProvider[] { _azureProvider });

        InitializeComponent();

        _orchestrator.StepUpdated += OnOrchestratorStepUpdated;

        LstTraceSteps.ItemsSource = _traceSteps;
        ResetTraceSteps();

        LstSessionHistory.ItemsSource = _sessionHistory;
        UpdateSessionHistoryUi();

        // Preset initial sample prompt
        TxtPromptEditor.Text = _localizer?.CurrentLanguage == "en" ? SampleCodeReviewTextEn : SampleCodeReviewTextFr;
        UpdatePromptStats();

        TxtPromptEditor.TextChanged += (s, e) => UpdatePromptStats();

        _authCountdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _authCountdownTimer.Tick += (s, e) => UpdateFrontierAuthBadgeUi();

        ApplyLocalization(_localizer);
        RefreshDeviceUI();

        AzureOpenAiAuthSession.Instance.AuthenticationStateChanged += () =>
        {
            Dispatcher.Invoke(UpdateFrontierAuthBadgeUi);
        };
        UpdateFrontierAuthBadgeUi();
        _isInitialized = true;
    }

    private void ResetTraceSteps()
    {
        _traceSteps.Clear();
        bool isEn = _localizer?.CurrentLanguage == "en";
        foreach (var st in HybridOrchestrator.CreateInitialPipeline(isEn))
        {
            _traceSteps.Add(st);
        }
    }

    private void OnOrchestratorStepUpdated(TraceStep step)
    {
        Dispatcher.Invoke(() =>
        {
            var existing = _traceSteps.FirstOrDefault(s => s.StepIndex == step.StepIndex);
            if (existing != null)
            {
                existing.IsEnglish = _localizer?.CurrentLanguage == "en";
                existing.Title = step.Title;
                existing.Detail = step.Detail;
                existing.Location = step.Location;
                existing.ElapsedMilliseconds = step.ElapsedMilliseconds;
                existing.State = step.State;
            }

            bool isEn = _localizer?.CurrentLanguage == "en";
            string stepPrefix = isEn ? "Step" : "Étape";
            LblPipelineStatus.Text = $"{stepPrefix} {step.StepIndex}/9 : {step.Title} ({step.StateBadgeText})";

            // Actualisation dynamique immédiate du visuel des cartes de la trace
            LstTraceSteps.Items.Refresh();

            // Actualisation progressive en direct du tableau de bord et du compteur d'optimisation
            if (step.StepIndex >= 3)
            {
                UpdateDashboardMetrics();
            }
        });
    }

    public void RefreshDeviceUI()
    {
        string device = _getEffectiveDeviceFunc();
        try
        {
            var snap = HardwareTelemetryService.Instance.GetCurrentSnapshot();
            LblSiliconBadge.Text = $"⚡ Local First • {device} (NPU {snap.NpuUsagePercent:F0}% • GPU {snap.GpuUsagePercent:F0}% • CPU {snap.CpuUsagePercent:F0}%)";
        }
        catch
        {
            LblSiliconBadge.Text = $"⚡ Local First • {device}";
        }
    }

    public void ApplyLocalization(LocalizationService? localizer)
    {
        if (localizer == null) return;
        _localizer = localizer;
        bool isEn = _localizer.CurrentLanguage == "en";
        _orchestrator.IsEnglish = isEn;

        // 0. Header
        LblTitle.Text = isEn
            ? "HYBRID AI ARCHITECTURE : LOCAL SILICON & FRONTIER"
            : "ARCHITECTURE IA HYBRIDE : SILICIUM LOCAL & FRONTIER";

        LblSubtitle.Text = isEn
            ? "Local-First on Copilot+ PC : The local model processes the request first. Frontier models (Cloud) are invoked only when needed."
            : "Local-First sur Copilot+ PC : Le modèle local traite la requête en priorité. Recours aux modèles Frontier (Cloud) uniquement si nécessaire.";

        LblCloudBadge.Text = isEn ? "Frontier Gate Active" : "Passerelle Frontier Active";
        TxtDocHelp.Text = isEn ? "Architecture Guide" : "Guide Architecture";
        BtnDocHelp.ToolTip = isEn ? "Hybrid AI Architecture Guide" : "Guide d'architecture Hybride IA";

        // 1. Modes & Controls
        LblModePrompt.Text = isEn ? "HYBRID MODE :" : "MODE HYBRIDE :";
        RadModePrivate.Content = isEn ? "🔒 Private (100% Local)" : "🔒 Privé (100% Local)";
        RadModePrivate.ToolTip = isEn
            ? "Local AI only. Zero cloud emission, total privacy."
            : "IA Locale uniquement. Zéro émission cloud, confidentialité totale.";

        RadModeBalanced.Content = isEn ? "⚖️ Balanced (Local First + Escalation)" : "⚖️ Équilibré (Local First + Escalade)";
        RadModeBalanced.ToolTip = isEn
            ? "Local first. Frontier escalation only if Quality Gate requires it (Default)."
            : "Local d'abord. Escalade Frontier uniquement si le Quality Gate l'exige (Défaut).";

        RadModeMaxQuality.Content = isEn ? "⭐ Maximum Quality (Frontier Review)" : "⭐ Qualité Maximale (Revue Frontier)";
        RadModeMaxQuality.ToolTip = isEn
            ? "Local model produces an initial result, reviewed or enhanced by a Frontier model."
            : "Le modèle local émet un résultat initial, révisé ou amélioré par un modèle Frontier.";

        UpdateModeExplanation();
        UpdateContextOptStatusUi();

        ChkContextOptimization.ToolTip = isEn
            ? "Reduce the amount of context sent to Frontier while preserving relevant code, errors and conversation context."
            : "Réduire le volume de contexte envoyé au modèle Frontier tout en préservant le code pertinent, les erreurs et le contexte.";

        TxtEscalationConsentHeader.Text = isEn ? "🛡️ Require confirmation before Frontier escalation" : "🛡️ Demander confirmation avant envoi Frontier";
        TxtEscalationConsentSub.Text = isEn ? " (Data Governance)" : " (Gouvernance des données)";
        ChkAskBeforeEscalation.ToolTip = isEn ? "Explicit user consent before any external cloud call." : "Consentement explicite avant tout transfert cloud.";

        LblFrontierProviderHeader.Text = isEn ? "Frontier Provider : " : "Provider Frontier : ";
        LblLocalModelHeader.Text = isEn ? "Local Model : " : "Modèle Local : ";
        UpdateModelSpecialtyBadge();
        UpdateFrontierAuthBadgeUi();

        // 2. Prompt Editor & Samples
        LblPromptHeader.Text = isEn ? "📝 TECHNICAL PROMPT EDITOR" : "📝 ÉDITEUR DE REQUÊTE TECHNIQUE";
        LblPromptSub.Text = isEn ? " (Free-form input or ready-to-use samples)" : " (Saisie libre ou exemples prêts à l'emploi)";
        LblQuickSamplesHeader.Text = isEn ? "Samples : " : "Exemples : ";
        TxtSampleCodeReview.Text = isEn ? "🔍 Code Review" : "🔍 Revue de Code";
        TxtSampleDebugFix.Text = isEn ? "🐛 Debug & Fix" : "🐛 Débogage & Correctif";
        TxtSampleEscalation.Text = isEn ? "🏦 Concurrency & Frontier" : "🏦 Concurrence & Frontier";
        TxtClearPrompt.Text = isEn ? "Clear" : "Effacer";
        TxtRunButton.Text = isEn ? "Run Hybrid Inference" : "Lancer l'Inférence Hybride";
        UpdatePromptStats();

        // 3. Escalation Confirmation Banner
        LblEscalationHeader.Text = isEn ? "FRONTIER ESCALATION APPROVAL REQUIRED" : "AUTORISATION D'ESCALADE FRONTIER REQUISE";
        TxtStayLocal.Text = isEn ? "🔒 Stay Local (Decline)" : "🔒 Rester en Local (Refuser)";
        TxtApproveFrontier.Text = isEn ? "☁️ Forward to Frontier" : "☁️ Transmettre à Frontier";

        // 4. Live Trace
        LblTraceHeader.Text = isEn ? "📡 LIVE HYBRID INFERENCE TRACE (9 STEPS)" : "📡 TRACE D'INFÉRENCE HYBRIDE EN TEMPS RÉEL (9 ÉTAPES)";
        LblTraceSub.Text = isEn ? " • On-Device vs Cloud Visualization" : " • Visualisation On-Device vs Cloud";
        LblPipelineStatus.Text = isEn ? "Ready • Waiting for launch" : "Prêt • En attente de lancement";

        // 5. Output
        LblOutputHeader.Text = isEn ? "💡 INFERENCE RESULT" : "💡 RÉSULTAT DE L'INFÉRENCE";
        TxtCopyResult.Text = isEn ? "📋 Copy" : "📋 Copier";
        if (TxtResultOutput.Text == "En attente de soumission d'une requête..." || TxtResultOutput.Text == "Waiting for request submission...")
        {
            TxtResultOutput.Text = isEn ? "Waiting for request submission..." : "En attente de soumission d'une requête...";
        }

        // 6. Context Optimization & Dashboard
        LblOptHeader.Text = isEn ? "⚡ CONTEXT OPTIMIZATION (IContextOptimizer)" : "⚡ OPTIMISATION DU CONTEXTE (IContextOptimizer)";
        LblOptBeforeTitle.Text = isEn ? "Initial Context" : "Contexte Initial";
        LblOptAfterTitle.Text = isEn ? "Optimized Context" : "Contexte Optimisé";
        LblOptGainTitle.Text = isEn ? "Context Gain : " : "Gain de Contexte : ";
        LblOptAppliedTitle.Text = isEn ? "Applied Transformations :" : "Transformations Appliquées :";

        LblDashboardHeader.Text = isEn ? "📊 SESSION DASHBOARD (TOKENS & LATENCY)" : "📊 TABLEAU DE BORD DE SESSION (TOKENS & LATENCE)";
        LblDashboardTokensTitle.Text = isEn ? "Consumed tokens breakdown :" : "Répartition des tokens consommés :";
        LblCardTotalTokens.Text = isEn ? "Total Tokens" : "Total Tokens";
        LblCardEscalations.Text = isEn ? "Cloud Escalations" : "Escalades Cloud";
        LblCardLatency.Text = isEn ? "Speed & Time" : "Vitesse & Temps";
        LblHistoryHeader.Text = isEn ? "🕒 SESSION HISTORY (VOLATILE)" : "🕒 HISTORIQUE DE SESSION (VOLATILE)";
        TxtClearHistory.Text = isEn ? "Clear" : "Effacer";
        BtnClearHistory.ToolTip = isEn ? "Clear this session's history" : "Effacer l'historique de cette session";
        UpdateSessionHistoryUi();

        // 7. Frontier Providers
        LblProvidersHeader.Text = isEn ? "☁️ FRONTIER AI PROVIDER (ENTERPRISE CLOUD INFRASTRUCTURE)" : "☁️ FOURNISSEUR FRONTIER AI (INFRASTRUCTURE CLOUD D'ENTREPRISE)";
        TxtAzureOpenAiDesc.Text = isEn
            ? "Audit Model : GPT-4o Enterprise • Dedicated Azure Endpoint • HTTPS Encryption & Zero Disk Persistence"
            : "Modèle d'audit : GPT-4o Entreprise • Point de terminaison dédié Azure • Chiffrement HTTPS & Zéro persistance disque";
        TxtAzureConnect.Text = isEn ? "Configure Azure" : "Configurer l'accès Azure";
        TxtAzureTest.Text = isEn ? "Test Connection" : "Tester la connexion";
        TxtAzureDisconnect.Text = isEn ? "Disconnect" : "Déconnecter";

        // Refresh pipeline steps titles & details according to language
        ResetTraceSteps();
        UpdateDashboardMetrics();
    }

    private void UpdateModeExplanation()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        var mode = GetSelectedMode();
        TxtModeExplanation.Text = mode switch
        {
            HybridMode.Private => isEn
                ? "Private : 100% on device silicon (Zero cloud transmission)"
                : "Privé : 100% sur le silicium du PC (Zéro transmission cloud)",
            HybridMode.MaximumQuality => isEn
                ? "Max Quality : Local model + in-depth Frontier review"
                : "Qualité Max : Modèle local + Révision approfondie Frontier",
            _ => isEn
                ? "Default : Local First with quality gate and conditional escalation"
                : "Défaut : Local First avec contrôle qualité et escalade conditionnelle"
        };
    }

    private void UpdatePromptStats()
    {
        if (LblPromptStats == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        string text = TxtPromptEditor.Text ?? string.Empty;
        int chars = text.Length;
        int tokens = DefaultContextOptimizer.CountTokens(text);
        LblPromptStats.Text = isEn
            ? $"{chars} characters • {tokens} tokens"
            : $"{chars} caractères • {tokens} tokens";
    }

    private HybridMode GetSelectedMode()
    {
        if (RadModePrivate.IsChecked == true) return HybridMode.Private;
        if (RadModeMaxQuality.IsChecked == true) return HybridMode.MaximumQuality;
        return HybridMode.Balanced;
    }

    private void ModeRadio_Click(object sender, RoutedEventArgs e)
    {
        UpdateModeExplanation();
    }

    private void ChkContextOptimization_Changed(object sender, RoutedEventArgs e)
    {
        UpdateContextOptStatusUi();
    }

    private void UpdateContextOptStatusUi()
    {
        if (TxtContextOptStatus == null || TxtContextOptDesc == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        bool isChecked = ChkContextOptimization.IsChecked == true;

        TxtContextOptStatus.Text = isEn
            ? (isChecked ? "⚡ Context Optimization [ON]" : "⚡ Context Optimization [OFF]")
            : (isChecked ? "⚡ Optimisation de Contexte [ON]" : "⚡ Optimisation de Contexte [OFF]");

        if (!isChecked)
        {
            TxtContextOptDesc.Text = isEn ? " (disabled)" : " (désactivé)";
            TxtContextOptDesc.Foreground = (Brush)FindResource("TextMutedBrush");
            return;
        }

        var m = _orchestrator?.Metrics;
        if (m != null && m.ContextTokensBeforeOptimization > 0)
        {
            int removedTokens = Math.Max(0, m.ContextTokensBeforeOptimization - m.ContextTokensAfterOptimization);
            long removedBytes = Math.Max(0, m.ContextBytesBeforeOptimization - m.ContextBytesAfterOptimization);
            string byteUnit = isEn ? "bytes" : "octets";
            TxtContextOptDesc.Text = isEn
                ? $" (-{m.ContextReductionPercentage:F1}% actual • -{removedTokens} tokens / -{removedBytes} {byteUnit})"
                : $" (-{m.ContextReductionPercentage:F1}% réel • -{removedTokens} tokens / -{removedBytes} {byteUnit})";
            TxtContextOptDesc.Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        }
        else
        {
            TxtContextOptDesc.Text = string.Empty;
        }
    }

    private void CmbLocalModel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateModelSpecialtyBadge();
    }

    private void UpdateModelSpecialtyBadge()
    {
        if (TxtLocalModelSpecialty == null || CmbLocalModel == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        string tag = (CmbLocalModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "phi-4-mini";

        switch (tag)
        {
            case "qwen2.5-coder":
                TxtLocalModelSpecialty.Text = isEn ? "Focus : 🛡️ Security & Vulnerabilities" : "Focus : 🛡️ Sécurité & Vulnérabilités";
                TxtLocalModelSpecialty.Foreground = (System.Windows.Media.Brush)FindResource("GpuAmberBrush");
                break;
            case "llama-3.2":
                TxtLocalModelSpecialty.Text = isEn ? "Focus : 🧹 Clean Code & Maintainability" : "Focus : 🧹 Clean Code & Maintenabilité";
                TxtLocalModelSpecialty.Foreground = (System.Windows.Media.Brush)FindResource("CopilotCyanBrush");
                break;
            default:
                TxtLocalModelSpecialty.Text = isEn ? "Focus : ⚡ Silicon Efficiency & Speed" : "Focus : ⚡ Performance & Silicium";
                TxtLocalModelSpecialty.Foreground = (System.Windows.Media.Brush)FindResource("NpuGreenBrush");
                break;
        }
    }

    private void BtnSampleCodeReview_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        TxtPromptEditor.Text = isEn ? SampleCodeReviewTextEn : SampleCodeReviewTextFr;
    }

    private void BtnSampleDebugFix_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        TxtPromptEditor.Text = isEn ? SampleDebugFixTextEn : SampleDebugFixTextFr;
        UpdatePromptStats();
    }

    private void BtnSampleEscalation_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        TxtPromptEditor.Text = isEn ? SampleConcurrencyEscalationTextEn : SampleConcurrencyEscalationTextFr;
        UpdatePromptStats();
    }

    private void BtnClearPrompt_Click(object sender, RoutedEventArgs e)
    {
        TxtPromptEditor.Text = string.Empty;
    }

    private async void BtnRunInference_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        string prompt = TxtPromptEditor.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(prompt))
        {
            string msg = isEn ? "Please enter a prompt or select a technical sample." : "Veuillez saisir un prompt ou sélectionner un exemple technique.";
            string title = isEn ? "Prompt Required" : "Prompt Requis";
            MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        BtnRunInference.IsEnabled = false;
        PnlEscalationBanner.Visibility = Visibility.Collapsed;
        ResetTraceSteps();

        _pipelineCts = new CancellationTokenSource();
        var mode = GetSelectedMode();
        bool optimizeContext = ChkContextOptimization.IsChecked == true;
        bool askBeforeEscalation = ChkAskBeforeEscalation.IsChecked == true;

        string targetLocalModel = (CmbLocalModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "phi-4-mini";
        string targetFrontierId = (CmbFrontierProvider.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "azure_openai";

        _orchestrator.IsEnglish = isEn;

        string effectiveSystemPrompt;
        string promptDirective;
        double modelTemperature;

        switch (targetLocalModel)
        {
            case "qwen2.5-coder":
                modelTemperature = 0.1;
                effectiveSystemPrompt = isEn
                    ? "You are Qwen 2.5 Coder, an elite cybersecurity auditor and secure code engineering specialist.\n" +
                      "YOUR MANDATORY FOCUS: You evaluate code strictly from a SECURITY and VULNERABILITY perspective (OWASP, CWE, injection risks, cryptographic weakness, permission escalation, insecure system calls, credential leaks).\n" +
                      "STRUCTURE YOUR RESPONSE EXACTLY AS FOLLOWS:\n" +
                      "1. 🛡️ SECURITY AUDIT & THREAT LEVEL (Critical / High / Medium / Low)\n" +
                      "2. ⚠️ DETECTED VULNERABILITIES & EXPLOITATION RISKS\n" +
                      "3. 🔧 HARDENED CODE REFACTORING & SECURITY PATCH (concrete corrected code with comments)\n" +
                      "MANDATORY RULE: Write your entire analysis and response strictly in ENGLISH."
                    : "Tu es Qwen 2.5 Coder, un auditeur d'élite en cybersécurité logicielle et ingénierie de code sécurisé.\n" +
                      "TON OBJECTIF ET ANGLE UNIQUE : Tu analyses le code ou le script EXCLUSIVEMENT sous l'angle de la SÉCURITÉ et des VULNÉRABILITÉS (risques OWASP, CWE, injections, faiblesses cryptographiques, élévation de privilèges, manipulation système non sécurisée, fuites de secrets).\n" +
                      "STRUCTURE IMPÉRATIVEMENT TA RÉPONSE AINSI :\n" +
                      "1. 🛡️ AUDIT DE SÉCURITÉ & NIVEAU DE RISQUE (Critique / Élevé / Moyen / Faible)\n" +
                      "2. ⚠️ VULNÉRABILITÉS DÉTECTÉES & SCÉNARIOS DE COMPROMISSION\n" +
                      "3. 🔧 REFACTORING DE DURCISSEMENT & CORRECTIF SÉCURISÉ (code corrigé complet et commenté)\n" +
                      "CONSIGNE ABSOLUE : Rédige l'intégralité de ton audit et de tes explications EXCLUSIVEMENT EN FRANÇAIS.";
                promptDirective = isEn
                    ? "\n\n(Mandatory: Act as Qwen 2.5 Coder security auditor. Provide a strict security and vulnerability review in English.)"
                    : "\n\n(Consigne impérative : Agis en tant qu'auditeur sécurité Qwen 2.5 Coder. Rédige un audit axé sur la sécurité, les failles et le durcissement exclusivement en français.)";
                break;

            case "llama-3.2":
                modelTemperature = 0.3;
                effectiveSystemPrompt = isEn
                    ? "You are Llama 3.2, a senior software architect focused on Clean Code, design patterns, and long-term maintainability.\n" +
                      "YOUR MANDATORY FOCUS: You evaluate code strictly from a MAINTAINABILITY, READABILITY, and REFACTORING perspective (SOLID principles, DRY, cognitive complexity, naming conventions, testability, and edge-case handling).\n" +
                      "STRUCTURE YOUR RESPONSE EXACTLY AS FOLLOWS:\n" +
                      "1. 🧹 CLEAN CODE & READABILITY DIAGNOSTIC (clarity, naming, structural smells)\n" +
                      "2. 🧩 ARCHITECTURE & TESTABILITY (coupling, cohesion, unit-testing strategy)\n" +
                      "3. 📋 REFACTORING RECOMMENDATIONS & BEST PRACTICES (modular, readable, clean code sample)\n" +
                      "MANDATORY RULE: Write your entire analysis and response strictly in ENGLISH."
                    : "Tu es Llama 3.2, un architecte logiciel senior dédié au Clean Code, aux design patterns et à la maintenabilité pérenne.\n" +
                      "TON OBJECTIF ET ANGLE UNIQUE : Tu analyses le code ou le script EXCLUSIVEMENT sous l'angle de la MAINTENABILITÉ, de la LISIBILITÉ et du CLEAN CODE (principes SOLID, DRY, complexité cyclomatique, conventions de nommage, testabilité et robustesse opérationnelle).\n" +
                      "STRUCTURE IMPÉRATIVEMENT TA RÉPONSE AINSI :\n" +
                      "1. 🧹 DIAGNOSTIC CLEAN CODE & LISIBILITÉ (clarté, nommage, dette technique)\n" +
                      "2. 🧩 ARCHITECTURE & TESTABILITÉ (découplage, modularité, stratégie de tests unitaires)\n" +
                      "3. 📋 PLAN DE REFACTORING & BONNES PRATIQUES (code propre, documenté et modulaire)\n" +
                      "CONSIGNE ABSOLUE : Rédige l'intégralité de ton analyse et de tes explications EXCLUSIVEMENT EN FRANÇAIS.";
                promptDirective = isEn
                    ? "\n\n(Mandatory: Act as Llama 3.2 Clean Code architect. Provide a maintainability, readability, and design review in English.)"
                    : "\n\n(Consigne impérative : Agis en tant qu'architecte Llama 3.2. Rédige une revue axée sur le Clean Code, la lisibilité et la maintenabilité exclusivement en français.)";
                break;

            default: // phi-4-mini
                modelTemperature = 0.2;
                effectiveSystemPrompt = isEn
                    ? "You are Phi-4-mini, a high-performance system and runtime optimization engineer for Copilot+ PC on-device AI.\n" +
                      "YOUR MANDATORY FOCUS: You evaluate code strictly from a PERFORMANCE, HARDWARE EFFICIENCY, and SYSTEM ARCHITECTURE perspective (algorithmic complexity, memory allocation/GC pressure, CPU/GPU/NPU offloading, async execution, latency bottlenecks).\n" +
                      "STRUCTURE YOUR RESPONSE EXACTLY AS FOLLOWS:\n" +
                      "1. ⚡ PERFORMANCE & LATENCY BOTTLENECK ANALYSIS (hot paths, Big-O complexity, blocking operations)\n" +
                      "2. 💻 MEMORY FOOTPRINT & SILICON OFFLOADING (allocations, cache locality, resource utilization)\n" +
                      "3. 🚀 HIGH-PERFORMANCE CODE OPTIMIZATION (optimized code implementation with measurable gains)\n" +
                      "MANDATORY RULE: Write your entire analysis and response strictly in ENGLISH."
                    : "Tu es Phi-4-mini, un ingénieur expert en haute performance, optimisation système et efficience d'exécution sur Copilot+ PC.\n" +
                      "TON OBJECTIF ET ANGLE UNIQUE : Tu analyses le code ou le script EXCLUSIVEMENT sous l'angle de la PERFORMANCE, de l'EFFICIENCE MATÉRIELLE et de l'ARCHITECTURE SYSTÈME (complexité algorithmique, allocations mémoire / pression GC, délestage CPU/GPU/NPU, exécution asynchrone, goulots d'étranglement).\n" +
                      "STRUCTURE IMPÉRATIVEMENT TA RÉPONSE AINSI :\n" +
                      "1. ⚡ ANALYSE DE PERFORMANCE & GOULOTS D'ÉTRANGLEMENT (chemins critiques, complexité, opérations bloquantes)\n" +
                      "2. 💻 EMPREINTE MÉMOIRE & EFFICIENCE SILICIUM (allocations, caches, exploitation matérielle)\n" +
                      "3. 🚀 OPTIMISATION HAUTE PERFORMANCE (code optimisé à haut débit avec gains attendus)\n" +
                      "CONSIGNE ABSOLUE : Rédige l'intégralité de ton analyse et de tes explications EXCLUSIVEMENT EN FRANÇAIS.";
                promptDirective = isEn
                    ? "\n\n(Mandatory: Act as Phi-4-mini performance engineer. Provide a performance and resource optimization review in English.)"
                    : "\n\n(Consigne impérative : Agis en tant qu'ingénieur performance Phi-4-mini. Rédige une analyse axée sur la vitesse, l'efficience matérielle et la mémoire exclusivement en français.)";
                break;
        }

        string effectivePrompt = prompt.Trim() + promptDirective;

        try
        {
            var req = new InferenceRequest
            {
                Prompt = effectivePrompt,
                SystemPrompt = effectiveSystemPrompt,
                Temperature = modelTemperature,
                TargetDevice = _getEffectiveDeviceFunc(),
                MaxTokens = 900,
                PreferredLocalModel = targetLocalModel
            };

            var result = await _orchestrator.ExecutePipelineAsync(
                request: req,
                mode: mode,
                optimizeContext: optimizeContext,
                askBeforeEscalation: askBeforeEscalation,
                selectedFrontierProviderId: targetFrontierId,
                confirmEscalationFunc: PromptUserForEscalationAsync,
                cancellationToken: _pipelineCts.Token);

            TxtResultOutput.Text = result.Content;
            double sec = result.LatencyMilliseconds / 1000.0;
            double tps = sec > 0 && result.OutputTokens > 0 ? (result.OutputTokens / sec) : 0.0;
            string tpsStr = tps > 0 ? $" • {tps:F1} tokens/s" : string.Empty;
            LblResultMeta.Text = $"({result.ProviderName} • {result.TotalTokens} tokens ({result.InputTokens} in / {result.OutputTokens} out){tpsStr} • {sec:F1} s)";

            // Enregistrement dans l'historique volatile de session (en mémoire vive uniquement)
            string rawDevice = _getEffectiveDeviceFunc();
            string siliconText;
            string siliconBg;
            string siliconFg;

            if (result.IsLocal)
            {
                siliconText = rawDevice.ToUpperInvariant() switch
                {
                    "NPU" => "⚡ NPU",
                    "GPU" => "🎮 GPU",
                    _ => "💻 CPU"
                };
                siliconBg = rawDevice.ToUpperInvariant() switch
                {
                    "NPU" => "#064E3B",
                    "GPU" => "#78350F",
                    _ => "#1E293B"
                };
                siliconFg = rawDevice.ToUpperInvariant() switch
                {
                    "NPU" => "#34D399",
                    "GPU" => "#FBBF24",
                    _ => "#94A3B8"
                };
            }
            else
            {
                siliconText = "☁️ CLOUD";
                siliconBg = "#1E3A8A";
                siliconFg = "#60A5FA";
            }

            string modelShort;
            if (result.IsLocal)
            {
                modelShort = targetLocalModel switch
                {
                    "qwen2.5-coder" => "Qwen 2.5 Coder",
                    "llama-3.2" => "Llama 3.2",
                    _ => "Phi-4-mini"
                };
            }
            else
            {
                string raw = result.ModelName ?? targetFrontierId;
                if (raw.Contains("gemini", StringComparison.OrdinalIgnoreCase)) modelShort = "Gemini 1.5";
                else if (raw.Contains("copilot", StringComparison.OrdinalIgnoreCase)) modelShort = "MS Copilot";
                else modelShort = raw;
            }

            var historyItem = new SessionInferenceHistoryItem
            {
                Timestamp = DateTime.Now,
                ModelName = modelShort,
                SiliconText = siliconText,
                SiliconBadgeColor = siliconBg,
                SiliconBadgeForeground = siliconFg,
                InputTokens = result.InputTokens,
                OutputTokens = result.OutputTokens,
                LatencyMilliseconds = result.LatencyMilliseconds,
                PromptPreview = prompt.Length > 90 ? prompt.Substring(0, 87) + "..." : prompt
            };

            _sessionHistory.Insert(0, historyItem);
            UpdateSessionHistoryUi();

            UpdateDashboardMetrics();
        }
        catch (OperationCanceledException)
        {
            TxtResultOutput.Text = isEn ? "Hybrid inference cancelled by user." : "Inférence hybride interrompue par l'utilisateur.";
        }
        catch (Exception ex)
        {
            TxtResultOutput.Text = isEn ? $"Error during hybrid pipeline execution : {ex.Message}" : $"Erreur lors de l'exécution du pipeline hybride : {ex.Message}";
        }
        finally
        {
            BtnRunInference.IsEnabled = true;
            PnlEscalationBanner.Visibility = Visibility.Collapsed;
        }
    }

    private Task<bool> PromptUserForEscalationAsync(CloudEscalationPrompt prompt)
    {
        _escalationApprovalTcs = new TaskCompletionSource<bool>();
        bool isEn = _localizer?.CurrentLanguage == "en";

        Dispatcher.Invoke(() =>
        {
            TxtEscalationReason.Text = isEn ? $"Escalation reason : {prompt.Reason}" : $"Raison d'escalade : {prompt.Reason}";
            string byteUnit = isEn ? "bytes" : "octets";
            string catLabel = isEn ? "Categories" : "Catégories";
            string provLabel = isEn ? "Provider" : "Fournisseur";
            string ctxLabel = isEn ? "Context" : "Contexte";
            TxtEscalationDetails.Text = $"{provLabel} : {prompt.SelectedProvider} • {ctxLabel} : {prompt.EstimatedTokens} tokens ({prompt.EstimatedBytes} {byteUnit}) • {catLabel} : {string.Join(", ", prompt.DataCategories)}";
            LblPipelineStatus.Text = isEn ? "⚠️ ACTION REQUIRED : Frontier Escalation Authorization" : "⚠️ ACTION REQUISE : Autorisation d'escalade requise";
            PnlEscalationBanner.Visibility = Visibility.Visible;
        });

        return _escalationApprovalTcs.Task;
    }

    private void BtnStayLocal_Click(object sender, RoutedEventArgs e)
    {
        PnlEscalationBanner.Visibility = Visibility.Collapsed;
        _escalationApprovalTcs?.TrySetResult(false);
    }

    private void BtnApproveFrontier_Click(object sender, RoutedEventArgs e)
    {
        PnlEscalationBanner.Visibility = Visibility.Collapsed;
        _escalationApprovalTcs?.TrySetResult(true);
    }

    private void UpdateDashboardMetrics()
    {
        if (TxtOptBeforeTokens == null) return;
        var m = _orchestrator.Metrics;
        bool isEn = _localizer?.CurrentLanguage == "en";
        string byteUnit = isEn ? "bytes" : "octets";

        // Context Optimization UI
        if (m.ContextTokensBeforeOptimization > 0)
        {
            TxtOptBeforeTokens.Text = $"{m.ContextTokensBeforeOptimization} tokens";
            TxtOptBeforeBytes.Text = $"{m.ContextBytesBeforeOptimization} {byteUnit}";
            TxtOptAfterTokens.Text = $"{m.ContextTokensAfterOptimization} tokens";
            TxtOptAfterBytes.Text = $"{m.ContextBytesAfterOptimization} {byteUnit}";
            int removed = Math.Max(0, m.ContextTokensBeforeOptimization - m.ContextTokensAfterOptimization);
            long bytesRemoved = Math.Max(0, m.ContextBytesBeforeOptimization - m.ContextBytesAfterOptimization);
            TxtOptReductionGain.Text = $"-{m.ContextReductionPercentage:F1}% (-{removed} tokens • -{bytesRemoved} {byteUnit})";
            TxtOptAppliedSteps.Text = isEn
                ? "Applied pruning : Comments, blank lines, condensed stack traces"
                : "Élagage appliqué : Commentaires, espaces vides, trames de pile condensées";
        }
        else
        {
            TxtOptBeforeTokens.Text = "N/A";
            TxtOptBeforeBytes.Text = isEn ? "0 bytes" : "0 octet";
            TxtOptAfterTokens.Text = "N/A";
            TxtOptAfterBytes.Text = isEn ? "0 bytes" : "0 octet";
            TxtOptReductionGain.Text = isEn ? "Waiting for optimization run" : "En attente de l'optimisation";
            TxtOptAppliedSteps.Text = isEn ? "No cloud escalation triggered on this query" : "Aucune escalade cloud déclenchée sur cette requête";
        }

        UpdateContextOptStatusUi();

        // Token Dashboard
        TxtLocalVsFrontierRatio.Text = $"Local {m.LocalPercentage:F0}% • Frontier {m.FrontierPercentage:F0}%";
        PrgLocalRatio.Value = m.TotalTokens > 0 ? m.LocalPercentage : 100;

        TxtStatTotalTokens.Text = m.TotalTokens.ToString("N0");
        TxtStatLocalTokens.Text = $"Local: {m.LocalTotalTokens:N0} ({m.LocalInputTokens} in / {m.LocalOutputTokens} out)";

        string escUnit = isEn ? "escalation(s)" : "escalade(s)";
        string sentUnit = isEn ? "KB sent" : "Ko envoyés";
        string zeroSent = isEn ? "0 bytes sent" : "0 octet envoyé";
        string reqUnit = isEn ? "request(s)" : "requête(s)";

        TxtStatEscalations.Text = $"{m.EscalationsCount} {escUnit}";
        TxtStatCloudBytes.Text = m.BytesSentToCloud > 0 ? $"{m.BytesSentToCloud / 1024.0:F1} {sentUnit}" : zeroSent;

        double totalSec = m.TotalLatencyMilliseconds / 1000.0;
        double speed = m.TokensPerSecond;
        TxtStatLatency.Text = speed > 0 ? $"{speed:F1} tokens/s" : "— tokens/s";
        TxtStatRequests.Text = $"{totalSec:F1} s ({m.TotalLatencyMilliseconds} ms) • {m.LocalRequestsCount + m.FrontierRequestsCount} {reqUnit}";
    }

    private void BtnCopyResult_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(TxtResultOutput.Text))
        {
            bool isEn = _localizer?.CurrentLanguage == "en";
            Clipboard.SetText(TxtResultOutput.Text);
            string msg = isEn ? "Result copied to clipboard." : "Résultat copié dans le presse-papier.";
            string title = isEn ? "Copied" : "Copié";
            MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void UpdateSessionHistoryUi()
    {
        if (TxtHistoryCount == null || TxtEmptyHistory == null || ScrSessionHistory == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        TxtHistoryCount.Text = $" ({_sessionHistory.Count})";
        if (_sessionHistory.Count > 0)
        {
            TxtEmptyHistory.Visibility = Visibility.Collapsed;
            ScrSessionHistory.Visibility = Visibility.Visible;
        }
        else
        {
            TxtEmptyHistory.Visibility = Visibility.Visible;
            ScrSessionHistory.Visibility = Visibility.Collapsed;
            TxtEmptyHistory.Text = isEn
                ? "No request recorded in this session (history is reset when app closes)"
                : "Aucune requête enregistrée dans cette session (l'historique est réinitialisé à la fermeture)";
        }
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _sessionHistory.Clear();
        UpdateSessionHistoryUi();
    }

    // --- Gestion des Providers Frontier (Section 8) ---
    private void CmbFrontierProvider_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        UpdateFrontierAuthBadgeUi();
    }

    private void UpdateFrontierAuthBadgeUi()
    {
        if (TxtFrontierAuthBadge == null || DotFrontierAuth == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";

        var greenBrush = TryFindResource("NpuGreenBrush") as System.Windows.Media.Brush 
                         ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
        var mutedBrush = TryFindResource("TextMutedBrush") as System.Windows.Media.Brush 
                         ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));

        bool isCurrentActive = AzureOpenAiAuthSession.Instance.IsAuthenticated;
        string remainingFormatted = AzureOpenAiAuthSession.Instance.RemainingTimeFormatted;

        // 1. Header quick auth badge & button
        if (isCurrentActive)
        {
            DotFrontierAuth.Fill = greenBrush;
            TxtFrontierAuthBadge.Text = isEn
                ? $"Azure OpenAI Connected ({remainingFormatted})"
                : $"Azure OpenAI Connecté ({remainingFormatted})";
            TxtFrontierAuthBadge.Foreground = greenBrush;
            if (BtnDisconnectAuth != null) BtnDisconnectAuth.Visibility = Visibility.Visible;
            if (TxtBtnOpenAuth != null) TxtBtnOpenAuth.Text = "⚙️ Azure";
        }
        else
        {
            DotFrontierAuth.Fill = mutedBrush;
            TxtFrontierAuthBadge.Text = isEn
                ? "Azure OpenAI (Demo Mode)"
                : "Azure OpenAI (Mode simulation)";
            TxtFrontierAuthBadge.Foreground = mutedBrush;
            if (BtnDisconnectAuth != null) BtnDisconnectAuth.Visibility = Visibility.Collapsed;
            if (TxtBtnOpenAuth != null) TxtBtnOpenAuth.Text = isEn ? "🔑 Connect Azure" : "🔑 Connexion Azure";
        }

        // 2. Section 7 bottom card
        if (TxtAzureOpenAiState != null)
        {
            if (isCurrentActive)
            {
                TxtAzureOpenAiState.Text = isEn
                    ? $"Connected ({remainingFormatted})"
                    : $"Connecté ({remainingFormatted})";
                TxtAzureOpenAiState.Foreground = greenBrush;
                if (TxtAzureConnect != null) TxtAzureConnect.Text = isEn ? "Configure Azure" : "Configurer l'accès Azure";
            }
            else
            {
                TxtAzureOpenAiState.Text = isEn ? "Not configured (Simulation mode)" : "Non configuré (Mode simulation)";
                TxtAzureOpenAiState.Foreground = mutedBrush;
                if (TxtAzureConnect != null) TxtAzureConnect.Text = isEn ? "Configure Azure Access" : "Configurer l'accès Azure";
            }
        }

        // 3. Countdown timer management
        if (isCurrentActive)
        {
            if (_authCountdownTimer != null && !_authCountdownTimer.IsEnabled)
            {
                _authCountdownTimer.Start();
            }
        }
        else
        {
            if (_authCountdownTimer != null && _authCountdownTimer.IsEnabled)
            {
                _authCountdownTimer.Stop();
            }
        }
    }

    public void OpenAuthModal(string? targetProvider = null)
    {
        PnlAuthStatusAlert.Visibility = Visibility.Collapsed;
        PnlGoogleAuthModal.Visibility = Visibility.Visible;
    }

    private void BtnOpenAuthModal_Click(object sender, RoutedEventArgs e)
    {
        OpenAuthModal();
    }

    private void BtnCloseAuthModal_Click(object sender, RoutedEventArgs e)
    {
        PnlGoogleAuthModal.Visibility = Visibility.Collapsed;
    }

    private void PnlGoogleAuthModal_BackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        PnlGoogleAuthModal.Visibility = Visibility.Collapsed;
    }

    private void PnlGoogleAuthCard_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void BtnDisconnectAuth_Click(object sender, RoutedEventArgs e)
    {
        AzureOpenAiAuthSession.Instance.Disconnect();
        UpdateFrontierAuthBadgeUi();
    }

    private async void BtnAzureTest_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        bool ok = await _azureProvider.TestConnectionAsync();
        string msg = ok
            ? (isEn ? "Azure OpenAI connection is active and valid!" : "La passerelle Azure OpenAI est active et opérationnelle !")
            : (isEn ? "Azure OpenAI is not configured or offline. Click 'Configure Azure' to enter your credentials." : "Azure OpenAI n'est pas configuré. Cliquez sur 'Configurer l'accès Azure' pour activer votre session.");
        MessageBox.Show(msg, "Azure OpenAI", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void BtnSubmitAuth_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        BtnSubmitAuth.IsEnabled = false;
        PnlAuthStatusAlert.Visibility = Visibility.Visible;
        TxtAuthStatusAlert.Foreground = (System.Windows.Media.Brush)FindResource("CopilotCyanBrush");

        TimeSpan duration = RadDuration30m.IsChecked == true ? TimeSpan.FromMinutes(30) :
                            RadDuration2h.IsChecked == true ? TimeSpan.FromHours(2) :
                            TimeSpan.FromHours(1);

        try
        {
            string endpoint = TxtAzureEndpointInput.Text?.Trim() ?? string.Empty;
            string deployment = TxtAzureDeploymentInput.Text?.Trim() ?? "gpt-4o";
            string key = TxtAzureKeyInput.Password?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                TxtAuthStatusAlert.Foreground = (System.Windows.Media.Brush)FindResource("GpuAmberBrush");
                TxtAuthStatusAlert.Text = isEn ? "Please enter your Azure OpenAI endpoint URL." : "Veuillez saisir l'URL du point de terminaison Azure OpenAI.";
                return;
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                TxtAuthStatusAlert.Foreground = (System.Windows.Media.Brush)FindResource("GpuAmberBrush");
                TxtAuthStatusAlert.Text = isEn ? "Please enter your Azure OpenAI API key." : "Veuillez saisir votre clé d'API Azure OpenAI.";
                return;
            }

            TxtAuthStatusAlert.Text = isEn ? "Verifying credentials with Azure OpenAI..." : "Vérification en direct auprès de votre instance Azure OpenAI...";

            var (success, errorMsg) = await AzureOpenAiAuthSession.Instance.ValidateAndSetEphemeralSessionAsync(
                endpoint,
                deployment,
                key,
                duration);

            if (success)
            {
                TxtAzureKeyInput.Password = string.Empty;
                PnlGoogleAuthModal.Visibility = Visibility.Collapsed;
                UpdateFrontierAuthBadgeUi();
                string okMsg = isEn 
                    ? "Azure OpenAI session activated successfully! (Volatile in-memory only)." 
                    : "Session Microsoft Azure OpenAI activée avec succès ! (Stockage éphémère en RAM uniquement).";
                MessageBox.Show(okMsg, "Microsoft Azure OpenAI", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                TxtAuthStatusAlert.Foreground = System.Windows.Media.Brushes.IndianRed;
                TxtAuthStatusAlert.Text = errorMsg ?? "Échec de connexion à Azure OpenAI.";
            }
        }
        catch (Exception ex)
        {
            TxtAuthStatusAlert.Foreground = System.Windows.Media.Brushes.IndianRed;
            TxtAuthStatusAlert.Text = $"Erreur inattendue : {ex.Message}";
        }
        finally
        {
            BtnSubmitAuth.IsEnabled = true;
        }
    }

    private void BtnDocHelp_Click(object sender, RoutedEventArgs e)
    {
        DocumentationWindow.ShowDocumentation(Window.GetWindow(this), "demo_hybrid_ai", _localizer?.CurrentLanguage);
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _authCountdownTimer?.Stop();
        AzureOpenAiAuthSession.Instance.Disconnect();
        GoogleAuthSession.Instance.Disconnect();
        CopilotAuthSession.Instance.Disconnect();
        _pipelineCts?.Cancel();
        _pipelineCts?.Dispose();
    }
}
