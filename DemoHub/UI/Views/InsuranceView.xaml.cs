using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using CopilotPlusDemoHub.Core;
using CopilotPlusDemoHub.Demos.Insurance;

namespace CopilotPlusDemoHub.UI.Views;

public partial class InsuranceView : UserControl
{
    private readonly FoundryClient _foundryClient;
    private readonly Func<string> _getDeviceFunc;
    private readonly Func<string> _getEffectiveDeviceFunc;
    private LocalizationService _localizer;

    private List<DamagePhotoInfo> _samplePhotos = new();
    private DamagePhotoInfo? _currentPhoto;
    private InsuranceDecisionResult? _lastDecision;
    private string _lastAiSynthesisText = string.Empty;
    private string _currentDossierId = "JA-2026-S031";
    private string _currentPolicyholder = "Claire Moreau";
    private bool _isLoadingPreset = false;
    private bool _isRunning = false;

    private Stopwatch? _stopwatch;
    private DispatcherTimer? _liveTimer;
    private int _tokenCount = 0;
    private double _firstTokenTimeSeconds = 0;
    private bool _hasReceivedFirstToken = false;

    private static readonly SolidColorBrush BrushStepInactiveBg = new(Color.FromRgb(0x1E, 0x29, 0x3B));
    private static readonly SolidColorBrush BrushStepInactiveFg = new(Color.FromRgb(0x64, 0x74, 0x8B));
    private static readonly SolidColorBrush BrushStepActiveBg = new(Color.FromRgb(0x0C, 0x4A, 0x6E));
    private static readonly SolidColorBrush BrushStepActiveFg = new(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush BrushStepDoneBg = new(Color.FromRgb(0x06, 0x4E, 0x3B));
    private static readonly SolidColorBrush BrushStepDoneFg = new(Color.FromRgb(0x10, 0xB9, 0x81));

    private static readonly SolidColorBrush BrushOkBg = new(Color.FromRgb(0x06, 0x4E, 0x3B));
    private static readonly SolidColorBrush BrushOkBorder = new(Color.FromRgb(0x10, 0xB9, 0x81));
    private static readonly SolidColorBrush BrushOkFg = new(Color.FromRgb(0x34, 0xD3, 0x99));

    private static readonly SolidColorBrush BrushRefusedBg = new(Color.FromRgb(0x45, 0x0A, 0x0A));
    private static readonly SolidColorBrush BrushRefusedBorder = new(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly SolidColorBrush BrushRefusedFg = new(Color.FromRgb(0xFC, 0xA5, 0xA5));

    private static readonly SolidColorBrush BrushWarnBg = new(Color.FromRgb(0x45, 0x1A, 0x03));
    private static readonly SolidColorBrush BrushWarnBorder = new(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush BrushWarnFg = new(Color.FromRgb(0xFD, 0xE6, 0x8A));

    private static readonly SolidColorBrush BrushNeutralBg = new(Color.FromRgb(0x1E, 0x29, 0x3B));
    private static readonly SolidColorBrush BrushNeutralBorder = new(Color.FromRgb(0x64, 0x74, 0x8B));
    private static readonly SolidColorBrush BrushNeutralFg = new(Color.FromRgb(0xCB, 0xD5, 0xE1));

    private sealed record ComboOption<T>(T Value, string Display)
    {
        public override string ToString() => Display;
    }

    public InsuranceView(
        FoundryClient foundryClient,
        LocalizationService localizer,
        Func<string> getDeviceFunc,
        Func<string> getEffectiveDeviceFunc)
    {
        InitializeComponent();
        _foundryClient = foundryClient;
        _localizer = localizer;
        _getDeviceFunc = getDeviceFunc;
        _getEffectiveDeviceFunc = getEffectiveDeviceFunc;

        _samplePhotos = DamagePhotoAnalyzer.GetDefaultSamplePhotos();

        PopulateDropdowns();
        ApplyLocalization(_localizer);

        // Démarrer à vide tant qu'aucun scénario n'a été choisi par l'utilisateur
        ClearToBlankSelection();
    }

    private void PopulateDropdowns()
    {
        _isLoadingPreset = true;
        try
        {
            bool isEn = _localizer?.CurrentLanguage == "en";

            // Scénarios prédéfinis avec invite explicite en 1ère position
            var presetItems = new List<ComboOption<string>>
            {
                new("NONE", isEn
                    ? "— Select a demo claim scenario (or enter a free case) —"
                    : "— Sélectionner un cas de démo sinistre (ou saisir librement) —")
            };
            presetItems.AddRange(JulienAssurancesCorpus.Presets
                .Select(p => new ComboOption<string>(p.Id, isEn ? p.ShortTitleEn : p.ShortTitleFr)));
            presetItems.Add(new ComboOption<string>("FREE", isEn
                ? "✍️ Free Case (Custom Question & Contract)"
                : "✍️ Cas libre (Saisie manuelle & photo au choix)"));

            string? previousPreset = (CmbScenarioPreset.SelectedItem as ComboOption<string>)?.Value;
            CmbScenarioPreset.ItemsSource = presetItems;
            CmbScenarioPreset.SelectedItem = presetItems.FirstOrDefault(x => x.Value == previousPreset) ?? presetItems[0];

            // Produits
            var previousProduct = (CmbProduct.SelectedItem as ComboOption<InsuranceProduct>)?.Value ?? InsuranceProduct.Unknown;
            var products = new List<ComboOption<InsuranceProduct>>
            {
                new(InsuranceProduct.Unknown, isEn ? "Unspecified (Rule A08)" : "Non précisé (Test règle A08)"),
                new(InsuranceProduct.Habitation, isEn ? "🏠 HOME (HABITATION)" : "🏠 HABITATION (MRH)"),
                new(InsuranceProduct.Auto, "🚗 AUTO")
            };
            CmbProduct.ItemsSource = products;
            CmbProduct.SelectedItem = products.FirstOrDefault(x => x.Value == previousProduct) ?? products[0];

            // Formules
            var previousFormula = (CmbFormula.SelectedItem as ComboOption<InsuranceFormula>)?.Value ?? InsuranceFormula.Unknown;
            var formulas = new List<ComboOption<InsuranceFormula>>
            {
                new(InsuranceFormula.Unknown, isEn ? "Unspecified (Rule A01/A08)" : "Non précisée (Test règle A01/A08)"),
                new(InsuranceFormula.HabEssentielle, "🏠 HABITATION ESSENTIELLE"),
                new(InsuranceFormula.HabConfort, "🏠 HABITATION CONFORT"),
                new(InsuranceFormula.HabSerenite, "🏠 HABITATION SÉRÉNITÉ"),
                new(InsuranceFormula.AutoBase, "🚗 AUTO BASE"),
                new(InsuranceFormula.AutoEquilibre, "🚗 AUTO ÉQUILIBRE"),
                new(InsuranceFormula.AutoPremium, "🚗 AUTO PREMIUM")
            };
            CmbFormula.ItemsSource = formulas;
            CmbFormula.SelectedItem = formulas.FirstOrDefault(x => x.Value == previousFormula) ?? formulas[0];
        }
        finally
        {
            _isLoadingPreset = false;
        }
    }

    public void ApplyLocalization(LocalizationService localizer)
    {
        _localizer = localizer;
        bool isEn = _localizer.CurrentLanguage == "en";

        LblHeaderTitle.Text = isEn
            ? "CLAIMS HANDLER WORKSTATION • JULIEN ASSURANCES"
            : "POSTE GESTIONNAIRE SINISTRES • JULIEN ASSURANCES";
        LblHeaderCorpusTag.Text = isEn ? "JA-OPS-2026-V1 • SYNTHETIC" : "JA-OPS-2026-V1 • FICTIF";
        LblHeaderSub.Text = isEn
            ? "Local AI on Copilot+ PC (NPU/GPU/CPU) • Water Damage, Auto & Home • Deterministic Rules Engine + Local Phi-4"
            : "IA Locale sur Copilot+ PC (NPU/GPU/CPU) • Dégâts des eaux, Auto & Habitation • Moteur de règles déterministe + Phi-4 local";
        LblLocalBadge.Text = isEn ? "🔒 100% Local • GDPR A07" : "🔒 100% Local • RGPD A07";
        TxtBtnReferentiel.Text = isEn ? "📄 Policy Reference" : "📄 Référentiel Contrat";
        TxtDocHelpLabel.Text = isEn ? "? Guide" : "? Guide";

        LblPresetSection.Text = isEn
            ? "1. READY-TO-RUN INSURANCE USE CASES"
            : "1. CAS D'USAGE PRÊTS À L'EMPLOI (DÉMO ASSUREUR)";
        BtnFreeCase.Content = isEn ? "✍️ New free case" : "✍️ Nouveau cas libre";
        BtnQuickS031.Content = isEn ? "💧 Pipe Leak & Parquet" : "💧 Fuite & Parquet";
        BtnQuickS058.Content = isEn ? "💧 Neighbor Impacted" : "💧 Voisin impacté";
        BtnQuickS041.Content = isEn ? "🏠 Sliding Glass Door" : "🏠 Baie vitrée";
        BtnQuickS045.Content = isEn ? "🏠 Power Surge €4,200" : "🏠 Surtension 4 200 €";
        BtnQuickS054.Content = isEn ? "🏠 Undeclared Jewelry" : "🏠 Bijou non déclaré";
        BtnQuickS001.Content = isEn ? "🚗 SUV Collision (Premium)" : "🚗 Choc SUV (Premium)";
        BtnQuickS002.Content = isEn ? "🚗 Pillar Hit (Base)" : "🚗 Choc seul (Base)";

        LblContractSection.Text = isEn
            ? "2. POLICY PARAMETERS (EDITABLE)"
            : "2. CONTRAT & PARAMÈTRES (MODIFIABLES EN DIRECT)";
        LblProduct.Text = isEn ? "Product" : "Produit";
        LblFormula.Text = isEn ? "Policy Formula" : "Formule souscrite";
        LblAmount.Text = isEn ? "Claimed Quote (€)" : "Montant devis (€)";
        LblFurnitureAge.Text = isEn ? "Furniture Age (yrs)" : "Âge mobilier (ans)";
        ChkBeforeEffectiveDate.Content = isEn ? "Before effective date (A02)" : "Avant date d'effet (A02)";

        LblPhotoSection.Text = isEn
            ? "3. PHOTOGRAPHIC EVIDENCE (DRAG & DROP OR UPLOAD)"
            : "3. PREUVE PHOTOGRAPHIQUE (GLISSER-DÉPOSER OU IMPORTER)";
        TxtUploadPhoto.Text = isEn ? "📁 Upload photo..." : "📁 Importer photo...";
        BtnRemovePhoto.Content = isEn ? "✕ Remove photo" : "✕ Retirer la photo";

        LblCircumstances.Text = isEn
            ? "4. CLAIM CIRCUMSTANCES (DECLARATION)"
            : "4. CIRCONSTANCES DU SINISTRE (DÉCLARATION)";
        LblQuestion.Text = isEn
            ? "5. QUESTION / INSTRUCTION FOR LOCAL AI ASSISTANT"
            : "5. QUESTION / INSTRUCTION POUR L'ASSISTANT IA LOCAL";

        BtnChipCovered.Content = isEn ? "✅ Covered or not?" : "✅ Couvert ou non ?";
        BtnChipDocs.Content = isEn ? "📋 Docs & Next Steps" : "📋 Pièces & Suite";
        BtnChipCalc.Content = isEn ? "💶 Indemnity & Deductible" : "💶 Calcul & Franchise";
        BtnChipClient.Content = isEn ? "✉️ Client Draft (D09)" : "✉️ Message client (D09)";

        TxtBtnRun.Text = isEn
            ? "▶ Qualify Claim Locally (Rules Engine + Phi-4 NPU)"
            : "▶ Qualifier le Sinistre en Local (Moteur Règles + Phi-4)";

        LblFinDeclaredHdr.Text = isEn ? "CLAIMED" : "DÉCLARÉ";
        LblFinCapHdr.Text = isEn ? "CAP / DEPRECIATION" : "PLAFOND / VÉTUSTÉ";
        LblFinDeductibleHdr.Text = isEn ? "DEDUCTIBLE" : "FRANCHISE";
        LblFinEstimateHdr.Text = isEn ? "NET ESTIMATE (F03)" : "ESTIMATION NETTE (F03)";

        LblRequiredDocsHdr.Text = isEn ? "📋 REQUIRED DOCUMENTS (A03)" : "📋 PIÈCES NÉCESSAIRES (A03)";
        LblNextStepHdr.Text = isEn ? "🎯 NEXT OPERATIONAL STEPS" : "🎯 SUITE DES OPÉRATIONS";
        TxtHumanValidation.Text = isEn ? "⚠️ Human validation required (D10)" : "⚠️ Validation humaine requise (D10)";

        LblLatencyHeader.Text = isEn ? "LATENCY" : "CHRONO";
        LblTokensHeader.Text = isEn ? "TOKENS PRODUCED" : "TOKENS PRODUITS";
        LblPrivacyHeader.Text = isEn ? "EXECUTION" : "EXÉCUTION";
        LblPrivacyValue.Text = isEn ? "🔒 100% LOCAL" : "🔒 100% LOCAL";

        TxtStep1.Text = isEn ? "1. Photo & Claim" : "1. Photo & Dossier";
        TxtStep2.Text = isEn ? "2. Rules & RAG Clauses" : "2. Règles & RAG Clauses";
        TxtStep3.Text = isEn ? "3. Local AI (Phi-4)" : "3. IA Locale (Phi-4)";
        TxtStep4.Text = isEn ? "4. Auditable Output (D10)" : "4. Audit Traçable (D10)";

        TabAiSynthesis.Content = isEn ? "📝 Local AI Synthesis" : "📝 Synthèse IA Locale";
        TabClientMessage.Content = isEn ? "✉️ Client Message (D09)" : "✉️ Message Client (D09)";
        TabAuditJson.Content = isEn ? "{ } Audit JSON (p.114)" : "{ } Audit JSON (p.114)";
        TxtBtnCopy.Text = isEn ? "📋 Copy" : "📋 Copier";

        LblFooterNotice.Text = isEn
            ? "⚠️ Synthetic showcase corpus Julien Assurances (JA-OPS-2026-V1) • Local deterministic engine + 100% on-device AI (GDPR A07) • Human validation required (D10)."
            : "⚠️ Simulation métier fictive Julien Assurances (JA-OPS-2026-V1) • Calculs déterministes locaux + IA générative 100 % on-device (RGPD A07) • Validation humaine obligatoire (D10).";

        RefreshDeviceUI();
        PopulateDropdowns();
        if (_lastDecision != null)
        {
            EvaluateAndRenderDeterministicVerdict();
        }
        else
        {
            ResetAnalysisState();
        }
    }

    public void RefreshDeviceUI()
    {
        string raw = _getDeviceFunc();
        string effective = _getEffectiveDeviceFunc();
        string chipTag = raw.Equals("AUTO", StringComparison.OrdinalIgnoreCase) ? $"Auto: {effective}" : effective;
        bool isEn = _localizer?.CurrentLanguage == "en";
        LblThroughputHeader.Text = isEn ? $"SPEED ({chipTag})" : $"DÉBIT ({chipTag})";
    }

    private void LoadScenarioPreset(string presetId)
    {
        var preset = JulienAssurancesCorpus.Presets.FirstOrDefault(p => p.Id.Equals(presetId, StringComparison.OrdinalIgnoreCase));
        if (preset == null) return;

        bool isEn = _localizer?.CurrentLanguage == "en";
        _isLoadingPreset = true;
        try
        {
            _currentDossierId = preset.DossierId;
            _currentPolicyholder = preset.PolicyholderName;

            if (CmbScenarioPreset.ItemsSource is IEnumerable<ComboOption<string>> presetItems)
            {
                CmbScenarioPreset.SelectedItem = presetItems.FirstOrDefault(x => x.Value == preset.Id);
            }
            if (CmbProduct.ItemsSource is IEnumerable<ComboOption<InsuranceProduct>> prodItems)
            {
                CmbProduct.SelectedItem = prodItems.FirstOrDefault(x => x.Value == preset.Product);
            }
            if (CmbFormula.ItemsSource is IEnumerable<ComboOption<InsuranceFormula>> formItems)
            {
                CmbFormula.SelectedItem = formItems.FirstOrDefault(x => x.Value == preset.Formula);
            }

            TxtClaimedAmount.Text = preset.ClaimedAmountEur.HasValue ? preset.ClaimedAmountEur.Value.ToString("0", CultureInfo.InvariantCulture) : string.Empty;
            TxtFurnitureAge.Text = preset.FurnitureAgeYears.HasValue ? preset.FurnitureAgeYears.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
            ChkBeforeEffectiveDate.IsChecked = preset.EventBeforeEffectiveDate;

            ChkOptContenuAuto.IsChecked = preset.OptionContenuAuto;
            ChkOptPanne.IsChecked = preset.OptionAssistancePanne;
            ChkOptValeurMajoree.IsChecked = preset.OptionValeurMajoree;
            ChkOptHebergement.IsChecked = preset.OptionHebergement;
            ChkOptValeurANeuf.IsChecked = preset.OptionValeurANeuf;

            TxtCircumstances.Text = isEn ? preset.CircumstancesEn : preset.CircumstancesFr;
            TxtInstruction.Text = isEn ? preset.DefaultQuestionEn : preset.DefaultQuestionFr;

            var matchedPhoto = DamagePhotoAnalyzer.FindSamplePhotoByFileName(_samplePhotos, preset.DefaultPhotoFileName);
            SelectPhoto(matchedPhoto);
        }
        finally
        {
            _isLoadingPreset = false;
        }

        UpdateOptionsVisibility();
        UpdateSamplePhotoButtonsVisibility(preset.DefaultPhotoFileName, isFreeMode: false);
        ResetAnalysisState();
    }

    private void UpdateSamplePhotoButtonsVisibility(string? allowedSampleFileName, bool isFreeMode)
    {
        // En mode scénario prédéfini : n'afficher que la photo cohérente avec le scénario (impossible de coller une baie vitrée sur un dégât des eaux !)
        // En mode cas libre : afficher toutes les photos d'exemple + import libre.
        Button[] sampleButtons = [BtnPhotoWater, BtnPhotoGlass, BtnPhotoSuv, BtnPhotoAdas];
        foreach (var btn in sampleButtons)
        {
            bool visible = isFreeMode ||
                           (!string.IsNullOrEmpty(allowedSampleFileName) &&
                            btn.Tag is string tag &&
                            tag.Equals(allowedSampleFileName, StringComparison.OrdinalIgnoreCase));
            btn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ClearToBlankSelection()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        _isLoadingPreset = true;
        try
        {
            _currentDossierId = "JA-2026-EN-ATTENTE";
            _currentPolicyholder = isEn ? "Unspecified" : "Non renseigné";

            if (CmbScenarioPreset.ItemsSource is IEnumerable<ComboOption<string>> presetItems)
                CmbScenarioPreset.SelectedItem = presetItems.FirstOrDefault(x => x.Value == "NONE");
            if (CmbProduct.ItemsSource is IEnumerable<ComboOption<InsuranceProduct>> prodItems)
                CmbProduct.SelectedItem = prodItems.FirstOrDefault(x => x.Value == InsuranceProduct.Unknown);
            if (CmbFormula.ItemsSource is IEnumerable<ComboOption<InsuranceFormula>> formItems)
                CmbFormula.SelectedItem = formItems.FirstOrDefault(x => x.Value == InsuranceFormula.Unknown);

            TxtClaimedAmount.Text = string.Empty;
            TxtFurnitureAge.Text = string.Empty;
            ChkBeforeEffectiveDate.IsChecked = false;
            ChkOptContenuAuto.IsChecked = false;
            ChkOptPanne.IsChecked = false;
            ChkOptValeurMajoree.IsChecked = false;
            ChkOptHebergement.IsChecked = false;
            ChkOptValeurANeuf.IsChecked = false;

            TxtCircumstances.Text = string.Empty;
            TxtInstruction.Text = string.Empty;

            SelectPhoto(null);
        }
        finally
        {
            _isLoadingPreset = false;
        }

        UpdateOptionsVisibility();
        UpdateSamplePhotoButtonsVisibility(null, isFreeMode: true);
        ResetAnalysisState();
    }

    private void BtnFreeCase_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        _isLoadingPreset = true;
        try
        {
            _currentDossierId = $"JA-2026-LIBRE-{DateTime.Now:HHmm}";
            _currentPolicyholder = isEn ? "Insured (Free Case)" : "Assuré (Cas libre)";

            if (CmbScenarioPreset.ItemsSource is IEnumerable<ComboOption<string>> presetItems)
                CmbScenarioPreset.SelectedItem = presetItems.FirstOrDefault(x => x.Value == "FREE");
            if (CmbProduct.ItemsSource is IEnumerable<ComboOption<InsuranceProduct>> prodItems)
                CmbProduct.SelectedItem = prodItems.FirstOrDefault(x => x.Value == InsuranceProduct.Habitation);
            if (CmbFormula.ItemsSource is IEnumerable<ComboOption<InsuranceFormula>> formItems)
                CmbFormula.SelectedItem = formItems.FirstOrDefault(x => x.Value == InsuranceFormula.HabConfort);

            TxtClaimedAmount.Text = string.Empty;
            TxtFurnitureAge.Text = string.Empty;
            ChkBeforeEffectiveDate.IsChecked = false;
            ChkOptContenuAuto.IsChecked = false;
            ChkOptPanne.IsChecked = false;
            ChkOptValeurMajoree.IsChecked = false;
            ChkOptHebergement.IsChecked = false;
            ChkOptValeurANeuf.IsChecked = false;

            TxtCircumstances.Text = string.Empty;
            TxtInstruction.Text = isEn
                ? "Is this claim covered? List required documents, deductible, and next steps."
                : "Ce sinistre est-il couvert ? Indiquez les clauses applicables, les pièces nécessaires et la suite des opérations.";

            SelectPhoto(null);
        }
        finally
        {
            _isLoadingPreset = false;
        }

        UpdateOptionsVisibility();
        UpdateSamplePhotoButtonsVisibility(null, isFreeMode: true);
        ResetAnalysisState();
    }

    private void CmbScenarioPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingPreset) return;
        if (CmbScenarioPreset.SelectedItem is ComboOption<string> opt)
        {
            if (opt.Value == "NONE")
            {
                ClearToBlankSelection();
            }
            else if (opt.Value == "FREE")
            {
                BtnFreeCase_Click(sender, e);
            }
            else
            {
                LoadScenarioPreset(opt.Value);
            }
        }
    }

    private void BtnQuickPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string presetId)
        {
            LoadScenarioPreset(presetId);
        }
    }

    private void ContractParam_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingPreset) return;

        // Si le produit change, synchroniser une formule cohérente automatiquement (sauf si l'utilisateur a choisi "Non précisée")
        if (sender == CmbProduct && CmbProduct.SelectedItem is ComboOption<InsuranceProduct> prod && CmbFormula.ItemsSource is IEnumerable<ComboOption<InsuranceFormula>> forms)
        {
            var currentFormula = (CmbFormula.SelectedItem as ComboOption<InsuranceFormula>)?.Value ?? InsuranceFormula.Unknown;
            if (prod.Value == InsuranceProduct.Auto && currentFormula is InsuranceFormula.HabEssentielle or InsuranceFormula.HabConfort or InsuranceFormula.HabSerenite)
            {
                _isLoadingPreset = true;
                CmbFormula.SelectedItem = forms.FirstOrDefault(x => x.Value == InsuranceFormula.AutoPremium);
                _isLoadingPreset = false;
            }
            else if (prod.Value == InsuranceProduct.Habitation && currentFormula is InsuranceFormula.AutoBase or InsuranceFormula.AutoEquilibre or InsuranceFormula.AutoPremium)
            {
                _isLoadingPreset = true;
                CmbFormula.SelectedItem = forms.FirstOrDefault(x => x.Value == InsuranceFormula.HabConfort);
                _isLoadingPreset = false;
            }
        }

        UpdateOptionsVisibility();
        ResetAnalysisState();
    }

    private void ContractText_Changed(object sender, TextChangedEventArgs e)
    {
        if (_isLoadingPreset) return;
        ResetAnalysisState();
    }

    private void ContractCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPreset) return;
        ResetAnalysisState();
    }

    private void UpdateOptionsVisibility()
    {
        var product = (CmbProduct.SelectedItem as ComboOption<InsuranceProduct>)?.Value ?? InsuranceProduct.Unknown;
        bool showAuto = product is InsuranceProduct.Auto or InsuranceProduct.Unknown;
        bool showHab = product is InsuranceProduct.Habitation or InsuranceProduct.Unknown;

        ChkOptContenuAuto.Visibility = showAuto ? Visibility.Visible : Visibility.Collapsed;
        ChkOptPanne.Visibility = showAuto ? Visibility.Visible : Visibility.Collapsed;
        ChkOptValeurMajoree.Visibility = showAuto ? Visibility.Visible : Visibility.Collapsed;
        ChkOptHebergement.Visibility = showHab ? Visibility.Visible : Visibility.Collapsed;
        ChkOptValeurANeuf.Visibility = showHab ? Visibility.Visible : Visibility.Collapsed;
    }

    private InsuranceClaimInput BuildCurrentClaimInput()
    {
        var product = (CmbProduct.SelectedItem as ComboOption<InsuranceProduct>)?.Value ?? InsuranceProduct.Unknown;
        var formula = (CmbFormula.SelectedItem as ComboOption<InsuranceFormula>)?.Value ?? InsuranceFormula.Unknown;

        decimal? claimedAmount = null;
        string rawAmount = TxtClaimedAmount.Text.Replace(" ", "").Replace("€", "").Replace(',', '.').Trim();
        if (decimal.TryParse(rawAmount, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsedAmt) && parsedAmt >= 0)
        {
            claimedAmount = parsedAmt;
        }

        int? furnitureAge = null;
        if (int.TryParse(TxtFurnitureAge.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedAge) && parsedAge >= 0)
        {
            furnitureAge = parsedAge;
        }

        return new InsuranceClaimInput
        {
            DossierId = _currentDossierId,
            PolicyholderName = _currentPolicyholder,
            Product = product,
            Formula = formula,
            OptionContenuAuto = ChkOptContenuAuto.IsChecked == true,
            OptionAssistancePanne = ChkOptPanne.IsChecked == true,
            OptionValeurMajoree = ChkOptValeurMajoree.IsChecked == true,
            OptionHebergement = ChkOptHebergement.IsChecked == true,
            OptionValeurANeuf = ChkOptValeurANeuf.IsChecked == true,
            EventBeforeEffectiveDate = ChkBeforeEffectiveDate.IsChecked == true,
            ClaimedAmountEur = claimedAmount,
            FurnitureAgeYears = furnitureAge,
            Circumstances = TxtCircumstances.Text.Trim(),
            Question = TxtInstruction.Text.Trim(),
            AttachedPhoto = _currentPhoto
        };
    }

    private static string FormatEuro(decimal amount, bool isEn)
    {
        var culture = isEn ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("fr-FR");
        return $"{amount.ToString("N0", culture)} €";
    }

    private void ResetAnalysisState()
    {
        _lastDecision = null;
        _lastAiSynthesisText = string.Empty;

        bool isEn = _localizer?.CurrentLanguage == "en";

        BorderVerdictBadge.Background = BrushNeutralBg;
        BorderVerdictBadge.BorderBrush = BrushNeutralBorder;
        TxtVerdictStatus.Foreground = BrushNeutralFg;
        TxtVerdictStatus.Text = isEn ? "⏸ PENDING ANALYSIS" : "⏸ EN ATTENTE D'ANALYSE";

        TxtVerdictEvent.Text = isEn
            ? "Click 'Qualify Claim Locally' to evaluate coverage, clauses, and indemnity"
            : "Cliquez sur « Qualifier le Sinistre en Local » pour évaluer la garantie, les clauses et le chiffrage";
        TxtVerdictEvent.Foreground = BrushNeutralFg;

        PanelClauses.Children.Clear();
        BorderSafetyBanner.Visibility = Visibility.Collapsed;
        BorderEscalationBanner.Visibility = Visibility.Collapsed;

        var mutedBrush = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        TxtFinDeclared.Text = "--";
        TxtFinDeclared.Foreground = mutedBrush;
        TxtFinCapVetuste.Text = "--";
        TxtFinCapVetuste.Foreground = mutedBrush;
        TxtFinDeductible.Text = "--";
        TxtFinDeductible.Foreground = mutedBrush;
        TxtFinEstimate.Text = "--";
        TxtFinEstimate.Foreground = mutedBrush;

        TxtRequiredDocs.Text = isEn
            ? "• Determined once local qualification is executed."
            : "• Sera listé lors du lancement de la qualification locale.";
        TxtNextActor.Text = isEn ? "Waiting for analysis..." : "En attente d'analyse...";
        TxtNextAction.Text = isEn
            ? "Rules engine + local Phi-4 model have not run yet on this claim."
            : "Le moteur de règles et l'IA locale Phi-4 n'ont pas encore été exécutés sur ce dossier.";

        if (!_isRunning)
        {
            LblLatency.Text = "-- ms";
            LblThroughput.Text = "-- tok/s";
            LblTokens.Text = "-- tok";
            SetPipelineStep(0, isEn
                ? "Ready • Configure the claim on the left and click 'Qualify Claim Locally'."
                : "Prêt • Paramétrez le sinistre à gauche puis cliquez sur « Qualifier le Sinistre en Local ».");
        }

        DisplayActiveOutputTab();
    }

    private void SetVerdictAnalyzingState()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";

        BorderVerdictBadge.Background = BrushStepActiveBg;
        BorderVerdictBadge.BorderBrush = BrushStepActiveFg;
        TxtVerdictStatus.Foreground = BrushStepActiveFg;
        TxtVerdictStatus.Text = isEn ? "⚙️ ANALYZING LOCALLY..." : "⚙️ ANALYSE LOCALE EN COURS...";

        TxtVerdictEvent.Text = isEn
            ? "Evaluating Julien Assurances clauses (JA-OPS-2026-V1) & running Phi-4 on local silicon..."
            : "Vérification des clauses Julien Assurances (JA-OPS-2026-V1) & inférence Phi-4 sur silicium local...";
        TxtVerdictEvent.Foreground = BrushNeutralFg;

        PanelClauses.Children.Clear();
        BorderSafetyBanner.Visibility = Visibility.Collapsed;
        BorderEscalationBanner.Visibility = Visibility.Collapsed;

        var mutedBrush = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        TxtFinDeclared.Text = "...";
        TxtFinDeclared.Foreground = mutedBrush;
        TxtFinCapVetuste.Text = "...";
        TxtFinCapVetuste.Foreground = mutedBrush;
        TxtFinDeductible.Text = "...";
        TxtFinDeductible.Foreground = mutedBrush;
        TxtFinEstimate.Text = "...";
        TxtFinEstimate.Foreground = mutedBrush;

        TxtRequiredDocs.Text = isEn ? "• Extracting required documents..." : "• Identification des pièces justificatives...";
        TxtNextActor.Text = isEn ? "Computing workflow..." : "Calcul de l'orientation...";
        TxtNextAction.Text = isEn ? "Please wait while local AI completes qualification." : "Veuillez patienter pendant la qualification locale.";
    }

    private InsuranceDecisionResult EvaluateAndRenderDeterministicVerdict()
    {
        var input = BuildCurrentClaimInput();
        var decision = InsuranceRulesEngine.Evaluate(input);
        RenderDeterministicVerdict(decision);
        return decision;
    }

    private void RenderDeterministicVerdict(InsuranceDecisionResult decision)
    {
        _lastDecision = decision;

        bool isEn = _localizer?.CurrentLanguage == "en";

        // 1. Badge statut coloré
        switch (decision.Statut)
        {
            case InsuranceDecisionStatus.PrisEnChargeEnPrincipe:
                BorderVerdictBadge.Background = BrushOkBg;
                BorderVerdictBadge.BorderBrush = BrushOkBorder;
                TxtVerdictStatus.Foreground = BrushOkFg;
                TxtVerdictStatus.Text = "✅ " + JulienAssurancesCorpus.GetStatusDisplay(decision.Statut, isEn);
                break;
            case InsuranceDecisionStatus.NonPrisEnCharge:
                BorderVerdictBadge.Background = BrushRefusedBg;
                BorderVerdictBadge.BorderBrush = BrushRefusedBorder;
                TxtVerdictStatus.Foreground = BrushRefusedFg;
                TxtVerdictStatus.Text = "❌ " + JulienAssurancesCorpus.GetStatusDisplay(decision.Statut, isEn);
                break;
            case InsuranceDecisionStatus.AConfirmer:
                BorderVerdictBadge.Background = BrushWarnBg;
                BorderVerdictBadge.BorderBrush = BrushWarnBorder;
                TxtVerdictStatus.Foreground = BrushWarnFg;
                TxtVerdictStatus.Text = "⏳ " + JulienAssurancesCorpus.GetStatusDisplay(decision.Statut, isEn);
                break;
            default:
                BorderVerdictBadge.Background = BrushNeutralBg;
                BorderVerdictBadge.BorderBrush = BrushNeutralBorder;
                TxtVerdictStatus.Foreground = BrushNeutralFg;
                TxtVerdictStatus.Text = "ℹ️ " + JulienAssurancesCorpus.GetStatusDisplay(decision.Statut, isEn);
                break;
        }

        TxtVerdictEvent.Text = decision.Evenement;
        TxtVerdictEvent.Foreground = Brushes.White;

        // 2. Pills des clauses citées
        PanelClauses.Children.Clear();
        foreach (string code in decision.Clauses)
        {
            var pill = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 0, 5, 2)
            };
            pill.Child = new TextBlock
            {
                Text = code,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC))
            };
            PanelClauses.Children.Add(pill);
        }

        // 3. Bandeaux Urgence D07 & Escalade D08
        if (!string.IsNullOrWhiteSpace(decision.ConsigneUrgenceSecurite))
        {
            BorderSafetyBanner.Visibility = Visibility.Visible;
            TxtSafetyBanner.Text = decision.ConsigneUrgenceSecurite;
        }
        else
        {
            BorderSafetyBanner.Visibility = Visibility.Collapsed;
        }

        if (decision.EscaladeRequise && !string.IsNullOrWhiteSpace(decision.MotifEscalade))
        {
            BorderEscalationBanner.Visibility = Visibility.Visible;
            TxtEscalationBanner.Text = isEn
                ? $"🔺 Specialist Escalation Required (D08): {decision.MotifEscalade}"
                : $"🔺 Escalade gestionnaire spécialisé requise (D08) : {decision.MotifEscalade}";
        }
        else
        {
            BorderEscalationBanner.Visibility = Visibility.Collapsed;
        }

        // 4. Bandeau chiffrage déterministe F03
        TxtFinDeclared.Foreground = Brushes.White;
        TxtFinDeclared.Text = decision.MontantDeclareEur.HasValue
            ? FormatEuro(decision.MontantDeclareEur.Value, isEn)
            : (isEn ? "N/A" : "Non saisi");

        TxtFinCapVetuste.Foreground = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
        if (decision.PlafondAppliqueEur.HasValue && decision.VetustePourcent.HasValue)
        {
            TxtFinCapVetuste.Text = $"{FormatEuro(decision.PlafondAppliqueEur.Value, isEn)} / -{decision.VetustePourcent.Value:0}%";
        }
        else if (decision.VetustePourcent.HasValue)
        {
            TxtFinCapVetuste.Text = isEn ? $"Depr. -{decision.VetustePourcent.Value:0}%" : $"Vétusté -{decision.VetustePourcent.Value:0}%";
        }
        else if (decision.PlafondAppliqueEur.HasValue)
        {
            TxtFinCapVetuste.Text = FormatEuro(decision.PlafondAppliqueEur.Value, isEn);
        }
        else
        {
            TxtFinCapVetuste.Text = "—";
        }

        TxtFinDeductible.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        TxtFinDeductible.Text = decision.FranchiseEur.HasValue
            ? FormatEuro(decision.FranchiseEur.Value, isEn)
            : "—";

        if (decision.MontantEstimeEur.HasValue)
        {
            TxtFinEstimate.Text = FormatEuro(decision.MontantEstimeEur.Value, isEn);
            TxtFinEstimate.Foreground = Brushes.White;
        }
        else if (decision.Statut == InsuranceDecisionStatus.NonPrisEnCharge)
        {
            TxtFinEstimate.Text = "0 €";
            TxtFinEstimate.Foreground = BrushRefusedFg;
        }
        else
        {
            TxtFinEstimate.Text = isEn ? "Pending (A08)" : "Non déterminable (A08)";
            TxtFinEstimate.Foreground = BrushWarnFg;
        }

        // 5. Pièces & Prochaine étape
        TxtRequiredDocs.Text = string.Join("\n", decision.PiecesManquantes.Select(p => $"• {p}"));
        TxtNextActor.Text = decision.ProchainActeur;
        TxtNextAction.Text = decision.ProchaineAction;

        // Mettre à jour l'onglet actif si Message Client ou JSON est affiché
        if (TabClientMessage.IsChecked == true || TabAuditJson.IsChecked == true)
        {
            DisplayActiveOutputTab();
        }
    }

    private void RefreshOutputAreaPlaceholder()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        TxtOutput.FontFamily = new FontFamily("Segoe UI");
        TxtOutput.Text = isEn
            ? "Waiting for local claim qualification...\n\n" +
              "1. Pick a ready-to-run scenario (Water Damage, Auto, Home) or edit the policy & circumstances.\n" +
              "2. Optionally upload or drag-and-drop a damage photo.\n" +
              "3. Click 'Qualify Claim Locally' to run the Julien Assurances rules engine + local Phi-4 model on your Copilot+ PC."
            : "En attente de lancement de la qualification locale...\n\n" +
              "1. Sélectionnez un scénario prêt à l'emploi (Dégât des eaux, Auto, Habitation) ou modifiez le contrat et les circonstances.\n" +
              "2. Ajoutez ou glissez-déposez une photo du sinistre si souhaité.\n" +
              "3. Cliquez sur « Qualifier le Sinistre en Local » pour exécuter le moteur de règles Julien Assurances + Phi-4 en local sur votre PC Copilot+.";
    }

    private void OutputTab_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        DisplayActiveOutputTab();
    }

    private void DisplayActiveOutputTab()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";

        if (_lastDecision == null)
        {
            if (TabAuditJson.IsChecked == true)
            {
                TxtOutput.FontFamily = new FontFamily("Consolas");
                TxtOutput.Text = isEn
                    ? "// Run local claim qualification first to generate the auditable JSON output (p.114)."
                    : "// Lancez d'abord la qualification locale pour générer la sortie JSON auditable (p.114).";
            }
            else if (TabClientMessage.IsChecked == true)
            {
                TxtOutput.FontFamily = new FontFamily("Segoe UI");
                TxtOutput.Text = isEn
                    ? "Run local claim qualification first to generate the client communication draft (D09)."
                    : "Lancez d'abord la qualification locale pour générer la proposition de message client (D09).";
            }
            else
            {
                RefreshOutputAreaPlaceholder();
            }
            return;
        }

        if (TabAuditJson.IsChecked == true)
        {
            TxtOutput.FontFamily = new FontFamily("Consolas");
            TxtOutput.Text = _lastDecision.ToAuditJson();
        }
        else if (TabClientMessage.IsChecked == true)
        {
            TxtOutput.FontFamily = new FontFamily("Segoe UI");
            TxtOutput.Text = _lastDecision.MessageClientSuggere;
        }
        else
        {
            TxtOutput.FontFamily = new FontFamily("Segoe UI");
            if (!string.IsNullOrWhiteSpace(_lastAiSynthesisText))
            {
                TxtOutput.Text = _lastAiSynthesisText;
            }
            else
            {
                RefreshOutputAreaPlaceholder();
            }
        }
    }

    private void BtnCopyOutput_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(TxtOutput.Text))
            {
                Clipboard.SetText(TxtOutput.Text);
                bool isEn = _localizer?.CurrentLanguage == "en";
                LblLiveStatus.Text = isEn ? "✅ Copied to clipboard." : "✅ Contenu copié dans le presse-papiers.";
            }
        }
        catch
        {
        }
    }

    private void SelectPhoto(DamagePhotoInfo? photo)
    {
        _currentPhoto = photo;
        bool isEn = _localizer?.CurrentLanguage == "en";

        if (photo == null)
        {
            ImgPhotoPreview.Source = null;
            TxtNoPhotoIcon.Visibility = Visibility.Visible;
            TxtPhotoTitle.Text = isEn ? "No photo attached" : "Aucune photo sélectionnée";
            TxtPhotoSub.Text = isEn
                ? "Drag & drop a claim photo here or pick an example below."
                : "Glissez-déposez une photo de sinistre ici ou sélectionnez un exemple ci-dessous.";
        }
        else
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(photo.FilePath, UriKind.Absolute);
                bitmap.DecodePixelWidth = 360;
                bitmap.EndInit();
                ImgPhotoPreview.Source = bitmap;
                TxtNoPhotoIcon.Visibility = Visibility.Collapsed;
            }
            catch
            {
                ImgPhotoPreview.Source = null;
                TxtNoPhotoIcon.Visibility = Visibility.Visible;
            }

            TxtPhotoTitle.Text = photo.Title;
            TxtPhotoSub.Text = $"{photo.Description} ({photo.Width}x{photo.Height} px)";
        }

        HighlightPhotoButtons(photo?.FileName);
    }

    private void HighlightPhotoButtons(string? activeFileName)
    {
        var cyanBrush = (Brush)FindResource("CopilotCyanBrush");
        var dimBorder = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
        var activeBg = new SolidColorBrush(Color.FromRgb(0x0C, 0x4A, 0x6E));
        var normalBg = new SolidColorBrush(Color.FromRgb(0x16, 0x20, 0x32));

        Button[] sampleButtons = [BtnPhotoWater, BtnPhotoGlass, BtnPhotoSuv, BtnPhotoAdas];
        foreach (var btn in sampleButtons)
        {
            bool active = !string.IsNullOrEmpty(activeFileName)
                          && btn.Tag is string tag
                          && tag.Equals(activeFileName, StringComparison.OrdinalIgnoreCase);
            btn.Background = active ? activeBg : normalBg;
            btn.BorderBrush = active ? cyanBrush : dimBorder;
        }

        bool noneActive = string.IsNullOrEmpty(activeFileName);
        BtnRemovePhoto.Background = noneActive ? activeBg : normalBg;
        BtnRemovePhoto.BorderBrush = noneActive ? cyanBrush : dimBorder;
    }

    private void BtnSamplePhoto_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string fileName)
        {
            // Si aucun scénario/circonstance n'est encore renseigné, charger automatiquement le scénario correspondant à la photo
            if (string.IsNullOrWhiteSpace(TxtCircumstances.Text))
            {
                string? matchingPresetId = fileName.ToLowerInvariant() switch
                {
                    "baie_vitree_brisee.jpg" => "S041",
                    "degat_des_eaux_parquet.jpg" => "S031",
                    "choc_arriere_suv.jpg" => "S001",
                    "capteur_radar_adas.jpg" => "S001",
                    _ => null
                };

                if (matchingPresetId != null)
                {
                    LoadScenarioPreset(matchingPresetId);
                    var selectedPhoto = DamagePhotoAnalyzer.FindSamplePhotoByFileName(_samplePhotos, fileName);
                    SelectPhoto(selectedPhoto);
                    return;
                }
            }

            var photo = DamagePhotoAnalyzer.FindSamplePhotoByFileName(_samplePhotos, fileName);
            SelectPhoto(photo);
            ResetAnalysisState();
        }
    }

    private void BtnRemovePhoto_Click(object sender, RoutedEventArgs e)
    {
        SelectPhoto(null);
        ResetAnalysisState();
    }

    private void BtnUploadPhoto_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        var dlg = new OpenFileDialog
        {
            Title = isEn ? "Select a claim photo (Local Analysis)" : "Importer une photo de sinistre (Traitement 100 % local)",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp;*.webp)|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All files (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            LoadCustomPhotoFromPath(dlg.FileName);
        }
    }

    private void PhotoDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void PhotoDropZone_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            string file = files[0];
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp")
            {
                LoadCustomPhotoFromPath(file);
            }
        }
    }

    private void LoadCustomPhotoFromPath(string filePath)
    {
        try
        {
            var customPhoto = DamagePhotoAnalyzer.AnalyzeCustomPhoto(filePath);
            SelectPhoto(customPhoto);
            bool isEn = _localizer?.CurrentLanguage == "en";
            LblLiveStatus.Text = isEn
                ? $"📷 Local photo attached: {customPhoto.FileName} ({customPhoto.Width}x{customPhoto.Height} px) — stays 100% on-device 🔒"
                : $"📷 Photo locale jointe : {customPhoto.FileName} ({customPhoto.Width}x{customPhoto.Height} px) — reste 100 % sur ce PC 🔒";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur d'importation photo : {ex.Message}", "Julien Assurances", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnQuickQuestion_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string mode) return;
        bool isEn = _localizer?.CurrentLanguage == "en";

        TxtInstruction.Text = mode switch
        {
            "COVERED" => isEn
                ? "Is this claim covered under the selected policy? Cite exact clauses, exclusions, and conditions."
                : "Ce sinistre est-il couvert selon la formule choisie ? Citer les clauses exactes, exclusions et réserves.",
            "DOCS" => isEn
                ? "List all mandatory documents (A03), next operational actions, actor, and any D07/D08 alerts."
                : "Lister toutes les pièces justificatives indispensables (A03), la prochaine étape gestionnaire et les éventuelles alertes D07/D08.",
            "CALC" => isEn
                ? "Detail the deterministic financial calculation (depreciation C12, cap, deductible, net estimate or rule A08 if incomplete)."
                : "Détailler le calcul financier déterministe (vétusté C12, plafond, franchise, estimation nette ou règle A08 si incomplet).",
            "CLIENT" => isEn
                ? "Draft a clear, empathetic, non-committal response to the policyholder (rule D09) summarizing coverage and required documents."
                : "Rédiger une réponse client claire, empathique et sans engagement définitif (règle D09) précisant l'orientation et les pièces à fournir.",
            _ => TxtInstruction.Text
        };
    }

    private void SetPipelineStep(int activeStep, string description)
    {
        Dispatcher.Invoke(() =>
        {
            if (LblLiveStatus != null) LblLiveStatus.Text = description;
            UpdateStepPill(PillStep1, TxtStep1, activeStep, 1);
            UpdateStepPill(PillStep2, TxtStep2, activeStep, 2);
            UpdateStepPill(PillStep3, TxtStep3, activeStep, 3);
            UpdateStepPill(PillStep4, TxtStep4, activeStep, 4);
        });
    }

    private static void UpdateStepPill(Border? pill, TextBlock? text, int currentActiveStep, int pillStepNumber)
    {
        if (pill == null || text == null) return;
        if (currentActiveStep == pillStepNumber)
        {
            pill.Background = BrushStepActiveBg;
            text.Foreground = BrushStepActiveFg;
        }
        else if (currentActiveStep > pillStepNumber)
        {
            pill.Background = BrushStepDoneBg;
            text.Foreground = BrushStepDoneFg;
        }
        else
        {
            pill.Background = BrushStepInactiveBg;
            text.Foreground = BrushStepInactiveFg;
        }
    }

    private async void BtnRun_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning) return;

        bool isEn = _localizer?.CurrentLanguage == "en";

        if (string.IsNullOrWhiteSpace(TxtCircumstances.Text))
        {
            LblLiveStatus.Text = isEn
                ? "⚠️ Please select a demo scenario above or describe the claim circumstances first."
                : "⚠️ Veuillez d'abord sélectionner un cas d'usage ci-dessus ou décrire les circonstances du sinistre.";
            TxtOutput.Text = isEn
                ? "No claim selected yet.\n\nPlease pick one of the ready-to-run scenarios (Water Damage, Sliding Glass Door, Auto Accident, Power Surge, Jewelry...) or click 'New free case' to type your own claim."
                : "Aucun sinistre sélectionné pour le moment.\n\nVeuillez choisir l'un des scénarios prêts à l'emploi (Dégât des eaux, Baie vitrée, Accident Auto, Surtension, Bijou...) ou cliquer sur « Nouveau cas libre » pour saisir votre propre cas.";
            return;
        }

        _isRunning = true;
        BtnRun.IsEnabled = false;
        PrgBusy.Visibility = Visibility.Visible;

        // S'assurer d'afficher l'onglet Synthèse IA et mettre le bandeau verdict en mode "Analyse en cours" (sans spoiler)
        TabAiSynthesis.IsChecked = true;
        TxtOutput.FontFamily = new FontFamily("Segoe UI");
        _lastAiSynthesisText = string.Empty;
        _lastDecision = null;
        TxtOutput.Text = string.Empty;
        SetVerdictAnalyzingState();

        string targetDevice = _getDeviceFunc();
        _tokenCount = 0;
        _hasReceivedFirstToken = false;
        _firstTokenTimeSeconds = 0;
        _stopwatch = Stopwatch.StartNew();

        LblLatency.Text = "0.0 s";
        LblThroughput.Text = "-- tok/s";
        LblTokens.Text = "0 tok";

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _liveTimer.Tick += (_, _) =>
        {
            if (_stopwatch != null)
            {
                double elapsedSec = _stopwatch.Elapsed.TotalSeconds;
                LblLatency.Text = $"{elapsedSec:F1} s";
                if (_hasReceivedFirstToken && _tokenCount > 0)
                {
                    double genElapsed = Math.Max(0.1, elapsedSec - _firstTokenTimeSeconds);
                    LblThroughput.Text = $"{_tokenCount / genElapsed:F1} tok/s";
                    LblTokens.Text = $"{_tokenCount} tok";
                }
            }
        };
        _liveTimer.Start();

        InsuranceDecisionResult? evaluatedDecision = null;

        try
        {
            // Étape 1 : Ingestion dossier & photo
            SetPipelineStep(1, isEn
                ? "📁 Ingesting claim facts & local photographic evidence..."
                : "📁 Ingestion du dossier sinistre & de la pièce photographique locale...");

            var claimInput = BuildCurrentClaimInput();
            evaluatedDecision = InsuranceRulesEngine.Evaluate(claimInput);

            // Étape 2 : Moteur de règles + RAG clauses + Pré-remplissage NPU/GPU/CPU
            SetPipelineStep(2, isEn
                ? "⚖️ Matching Julien Assurances clauses (RAG) & preparing local Phi-4..."
                : "⚖️ Sélection RAG des clauses Julien Assurances & préparation Phi-4 local...");

            var selectedModel = await _foundryClient.GetBestModelAsync("phi-4-mini", targetDevice);
            string effective = selectedModel.TargetDevice ?? _getEffectiveDeviceFunc();
            string chipTag = targetDevice.Equals("AUTO", StringComparison.OrdinalIgnoreCase) ? $"Auto: {effective}" : effective;

            string languageInstruction = _localizer?.Get("Language_ResponseInstruction")
                ?? (isEn ? "Respond in English." : "Réponds en français.");
            string systemPrompt = InsurancePromptBuilder.BuildJulienAssurancesSystemPrompt(languageInstruction, isEn);
            string userPrompt = InsurancePromptBuilder.BuildJulienAssurancesUserPrompt(claimInput, evaluatedDecision, _currentPhoto, languageInstruction, isEn);

            SetPipelineStep(2, isEn
                ? $"⚡ Local silicon prefill ({effective}) on Julien Assurances clauses..."
                : $"⚡ Pré-remplissage silicium local ({effective}) sur les clauses Julien Assurances...");

            var result = await _foundryClient.AskStreamingAsync(
                selectedModel,
                systemPrompt,
                userPrompt,
                chunk =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (!_hasReceivedFirstToken)
                        {
                            _hasReceivedFirstToken = true;
                            _firstTokenTimeSeconds = _stopwatch?.Elapsed.TotalSeconds ?? 0;

                            // Révéler le bandeau verdict déterministe en synchronisation avec le début de la réponse IA locale
                            if (evaluatedDecision != null)
                            {
                                RenderDeterministicVerdict(evaluatedDecision);
                            }

                            SetPipelineStep(3, isEn
                                ? $"✍️ Streaming local insurer analysis (TTFT: {_firstTokenTimeSeconds:F2}s)..."
                                : $"✍️ Rédaction gestionnaire en local (1er token à {_firstTokenTimeSeconds:F2}s)...");
                        }

                        _tokenCount += Math.Max(1, chunk.Length / 4);
                        _lastAiSynthesisText += chunk;
                        if (TabAiSynthesis.IsChecked == true)
                        {
                            TxtOutput.AppendText(chunk);
                            ScrollerOutput.ScrollToEnd();
                        }
                    });
                },
                temperature: 0.0,
                maxTokens: 650);

            _liveTimer?.Stop();
            _liveTimer = null;
            _stopwatch?.Stop();

            Dispatcher.Invoke(() =>
            {
                if (_lastDecision == null && evaluatedDecision != null)
                {
                    RenderDeterministicVerdict(evaluatedDecision);
                }

                LblLatency.Text = $"{result.LatencyMilliseconds} ms ({result.LatencyMilliseconds / 1000.0:F1}s)";
                LblThroughput.Text = $"{result.TokensPerSecond:F1} tok/s";
                LblThroughputHeader.Text = isEn ? $"SPEED ({chipTag})" : $"DÉBIT ({chipTag})";
                LblTokens.Text = $"{result.CompletionTokens} tok";

                SetPipelineStep(4, isEn
                    ? $"✅ Claim qualified locally ({result.CompletionTokens} tokens in {result.LatencyMilliseconds / 1000.0:F1}s) • 100% GDPR A07 🔒"
                    : $"✅ Dossier qualifié en local ({result.CompletionTokens} tokens en {result.LatencyMilliseconds / 1000.0:F1}s) • 100% RGPD A07 🔒");
            });

            _ = EnterpriseTelemetryService.Instance.RecordInferenceAsync(
                demoName: "Julien Assurances (Sinistres)",
                requestedSilicon: targetDevice,
                effectiveSilicon: result.TargetDevice,
                siliconDeviceName: result.ModelId,
                latencyMs: (int)result.LatencyMilliseconds,
                tokensPerSecond: result.TokensPerSecond);
        }
        catch (Exception ex)
        {
            _liveTimer?.Stop();
            _liveTimer = null;
            _stopwatch?.Stop();

            Dispatcher.Invoke(() =>
            {
                if (evaluatedDecision != null)
                {
                    RenderDeterministicVerdict(evaluatedDecision);
                }

                string fallback = _lastDecision != null
                    ? $"\n\n--- Synthèse déterministe locale disponible (hors LLM) ---\n" +
                      $"Statut : {JulienAssurancesCorpus.GetStatusDisplay(_lastDecision.Statut, isEn)}\n" +
                      $"Clauses : {string.Join(", ", _lastDecision.Clauses)}\n" +
                      $"Calcul : {_lastDecision.CalculDetaille}\n" +
                      $"Motif : {_lastDecision.ExplicationDeterministe}"
                    : string.Empty;

                TxtOutput.Text = (isEn
                    ? $"⚠️ Local LLM unavailable ({ex.Message}). The deterministic Julien Assurances rules engine remains operational:{fallback}"
                    : $"⚠️ Moteur IA local indisponible ({ex.Message}). Le moteur de règles déterministe Julien Assurances reste pleinement opérationnel :{fallback}");

                LblLiveStatus.Text = isEn
                    ? $"⚠️ Foundry Local error: {ex.Message}"
                    : $"⚠️ Erreur Foundry Local : {ex.Message}";
            });
        }
        finally
        {
            _isRunning = false;
            Dispatcher.Invoke(() =>
            {
                BtnRun.IsEnabled = true;
                PrgBusy.Visibility = Visibility.Collapsed;
            });
        }
    }

    private void BtnViewReferentiel_Click(object sender, RoutedEventArgs e)
    {
        string fileName = "Julien_Assurances_JA-OPS-2026-V1.md";
        string candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "Documents", fileName);
        if (!File.Exists(candidate))
        {
            string? dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6 && dir != null; i++)
            {
                string test = Path.Combine(dir, "Data", "Documents", fileName);
                if (File.Exists(test))
                {
                    candidate = test;
                    break;
                }
                dir = Path.GetDirectoryName(dir);
            }
        }

        string content = File.Exists(candidate)
            ? File.ReadAllText(candidate)
            : "Référentiel Julien Assurances (JA-OPS-2026-V1) introuvable.";

        bool isEn = _localizer?.CurrentLanguage == "en";
        SourceDocumentViewerWindow.ShowDocument(
            owner: Window.GetWindow(this),
            title: isEn
                ? "Julien Assurances • Operational Policy Reference (JA-OPS-2026-V1)"
                : "Julien Assurances • Référentiel Opérationnel Sinistres (JA-OPS-2026-V1)",
            content: content,
            format: "MARKDOWN",
            filePath: File.Exists(candidate) ? candidate : null,
            localizer: _localizer,
            icon: "📄");
    }

    private void BtnDocHelp_Click(object sender, RoutedEventArgs e)
    {
        DocumentationWindow.ShowDocumentation(Window.GetWindow(this), "demo_insurance", _localizer?.CurrentLanguage);
    }
}
