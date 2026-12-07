using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CopilotPlusDemoHub.Core;

namespace CopilotPlusDemoHub.UI.Views;

public partial class WelcomeView : UserControl
{
    private readonly Action<string> _onSelectScenario;
    private LocalizationService _localizer;
    private List<DemoCatalogItem> _items = new();
    private string _selectedCategory = "all";

    public WelcomeView(LocalizationService localizer, Action<string> onSelectScenario)
    {
        InitializeComponent();
        _localizer = localizer;
        _onSelectScenario = onSelectScenario;
        ApplyLocalization(_localizer);
    }

    public void UpdateCatalog(IEnumerable<DemoCatalogItem> items, LocalizationService localizer)
    {
        _localizer = localizer;
        _items = items.ToList();
        ApplyLocalization(_localizer);
    }

    public void ApplyLocalization(LocalizationService localizer)
    {
        _localizer = localizer;
        bool isEn = _localizer?.CurrentLanguage == "en";

        LblWelcomeBadge.Text = isEn
            ? "⚡ COPILOT+ PC • MICROSOFT FOUNDRY LOCAL"
            : "⚡ COPILOT+ PC • MICROSOFT FOUNDRY LOCAL";
        LblPrivacyBadge.Text = isEn
            ? "🔒 100% ON-DEVICE AI ON SILICON (NPU / GPU / CPU)"
            : "🔒 IA 100 % LOCALE SUR SILICIUM (NPU / GPU / CPU)";

        int count = _items.Count > 0 ? _items.Count : 14;
        LblScenarioCountBadge.Text = isEn
            ? $"{count} AVAILABLE SCENARIOS"
            : $"{count} SCÉNARIOS DISPONIBLES";

        LblWelcomeTitle.Text = isEn
            ? "Welcome to the Copilot+ PC Demo Hub"
            : "Bienvenue sur le Copilot+ PC Demo Hub";
        LblWelcomeSubtitle.Text = isEn
            ? "Showcase real-world on-device AI powered by local NPU, GPU, and CPU silicon with complete data privacy. Select a business, silicon, or governance scenario below to begin."
            : "Démontrez la valeur concrète de l'IA embarquée (NPU, GPU, CPU) en toute confidentialité. Choisissez un scénario métier, silicium ou gouvernance ci-dessous pour démarrer.";

        RadFilterAll.Content = isEn ? "✨ All" : "✨ Tous";
        RadFilterBusiness.Content = isEn ? "🏢 Business" : "🏢 Métiers";
        RadFilterSilicon.Content = isEn ? "⚡ Silicon" : "⚡ Silicium";
        RadFilterGovernance.Content = isEn ? "🛡️ Governance" : "🛡️ Gouvernance";

        TxtWelcomeSearchPlaceholder.Text = isEn
            ? "Search a scenario (Insurance, RAG, Audio...)"
            : "Rechercher un scénario (Assurance, RAG, Audio...)";

        LblSecBusinessTitle.Text = isEn ? "🏢 BUSINESS USE CASES" : "🏢 CAS D'USAGE MÉTIERS";
        LblSecBusinessSub.Text = isEn
            ? "• Local AI assistants grounded in enterprise data"
            : "• Assistants IA locaux ancrés sur vos données d'entreprise";

        LblSecSiliconTitle.Text = isEn ? "⚡ SILICON & MULTIMODAL DEMOS" : "⚡ DÉMONSTRATIONS SILICIUM & MULTIMODAL";
        LblSecSiliconSub.Text = isEn
            ? "• NPU power efficiency, vision, audio, OCR & quantization"
            : "• Performance énergétique NPU, vision, audio, OCR & optimisation";

        LblSecGovernanceTitle.Text = isEn ? "🛡️ GOVERNANCE, AUDIT & IT CONTROL" : "🛡️ GOUVERNANCE, AUDIT & CONTRÔLE IT";
        LblSecGovernanceSub.Text = isEn
            ? "• Fleet telemetry, CIO/CISO compliance & Microsoft MXC isolation"
            : "• Télémétrie flotte, conformité DSI/RSSI & isolation Microsoft MXC";

        TxtWelcomeEmpty.Text = isEn
            ? "No scenario matches your search."
            : "Aucun scénario ne correspond à votre recherche.";

        LblWelcomeFooterTip.Text = isEn
            ? "💡 Presenter tip: click ☰ (or press Ctrl+K) anytime to switch scenarios or return to this welcome hub, and press F11 for fullscreen."
            : "💡 Astuce présentation : utilisez le bouton ☰ (ou Ctrl+K) à tout moment pour changer de scénario ou revenir sur cet écran d'accueil, et F11 pour passer en plein écran.";

        RefreshFilteredLists();
    }

    private void CategoryFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (RadFilterBusiness.IsChecked == true) _selectedCategory = "business";
        else if (RadFilterSilicon.IsChecked == true) _selectedCategory = "silicon";
        else if (RadFilterGovernance.IsChecked == true) _selectedCategory = "governance";
        else _selectedCategory = "all";

        RefreshFilteredLists();
    }

    private void TxtWelcomeSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        string q = TxtWelcomeSearch.Text ?? string.Empty;
        TxtWelcomeSearchPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        RefreshFilteredLists();
    }

    private void RefreshFilteredLists()
    {
        string q = TxtWelcomeSearch?.Text?.Trim() ?? string.Empty;
        IEnumerable<DemoCatalogItem> filtered = _items;

        if (_selectedCategory != "all")
        {
            filtered = filtered.Where(i => i.Category.Equals(_selectedCategory, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            filtered = filtered.Where(i =>
                i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.TagText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Keywords.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        var matched = filtered.ToList();
        var business = matched.Where(i => i.Category == "business").ToList();
        var silicon = matched.Where(i => i.Category == "silicon").ToList();
        var governance = matched.Where(i => i.Category == "governance").ToList();

        LstWelcomeBusiness.ItemsSource = business;
        LstWelcomeSilicon.ItemsSource = silicon;
        LstWelcomeGovernance.ItemsSource = governance;

        SectionBusiness.Visibility = business.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SectionSilicon.Visibility = silicon.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SectionGovernance.Visibility = governance.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtWelcomeEmpty.Visibility = matched.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ScenarioCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string demoId && !string.IsNullOrWhiteSpace(demoId))
        {
            _onSelectScenario(demoId);
        }
    }
}
