using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CopilotPlusDemoHub.Core;

namespace CopilotPlusDemoHub.UI.Views;

public partial class DocumentationWindow : Window
{
    public const string SiliconMatrixTopicKey = "global_silicon_matrix";

    private static DocumentationWindow? _currentInstance;
    private string _currentLanguage = "fr";
    private string _currentTopicKey = "global_overview";
    private string _matrixCategoryFilter = "all";
    private readonly Dictionary<string, RadioButton> _navButtons = new();

    private sealed class SiliconMatrixRowVm
    {
        public string DemoTitle { get; init; } = string.Empty;
        public string Models { get; init; } = string.Empty;
        public string CpuText { get; init; } = string.Empty;
        public string GpuText { get; init; } = string.Empty;
        public string NpuText { get; init; } = string.Empty;
        public string Recommendation { get; init; } = string.Empty;
        public string Pitch { get; init; } = string.Empty;
        public Brush RowBackground { get; init; } = Brushes.Transparent;
        public Brush BadgeBg { get; init; } = Brushes.Transparent;
        public Brush BadgeBorder { get; init; } = Brushes.Transparent;
        public Brush BadgeFg { get; init; } = Brushes.White;
    }

    public DocumentationWindow()
    {
        InitializeComponent();
        BuildNavigation();
        SetLanguage("fr");
        SelectTopic("global_overview");
        ThemeManager.ApplyCurrentThemeTo(this);
        ThemeManager.ThemeChanged += OnGlobalThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnGlobalThemeChanged;
    }

    private void OnGlobalThemeChanged(AppThemeMode _)
    {
        Dispatcher.Invoke(() =>
        {
            ThemeManager.ApplyCurrentThemeTo(this);
            if (_currentTopicKey == SiliconMatrixTopicKey)
            {
                RefreshSiliconMatrixRows();
            }
        });
    }

    public static void ShowDocumentation(Window? owner, string? topicKey = null, string? lang = null)
    {
        if (_currentInstance == null || !_currentInstance.IsLoaded)
        {
            _currentInstance = new DocumentationWindow();
            if (owner != null && owner.IsVisible)
            {
                _currentInstance.Owner = owner;
            }
        }

        if (!string.IsNullOrEmpty(lang))
        {
            _currentInstance.SetLanguage(lang);
        }

        if (!string.IsNullOrEmpty(topicKey))
        {
            _currentInstance.SelectTopic(topicKey);
        }

        ThemeManager.ApplyCurrentThemeTo(_currentInstance);

        _currentInstance.Show();
        _currentInstance.Activate();
        if (_currentInstance.WindowState == WindowState.Minimized)
        {
            _currentInstance.WindowState = WindowState.Normal;
        }
    }

    private void BuildNavigation()
    {
        PanelGlobalNav.Children.Clear();
        PanelDemoNav.Children.Clear();
        _navButtons.Clear();

        // 0. Entrée dédiée Matrice CPU / GPU / NPU (en tête de l'aide globale)
        var matrixRb = new RadioButton
        {
            GroupName = "DocNavGrp",
            Content = "⚡  Matrice CPU / GPU / NPU (14 démos)",
            Tag = SiliconMatrixTopicKey,
            Style = (Style)FindResource("NavButtonStyle"),
            Margin = new Thickness(0, 0, 0, 4),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold
        };
        matrixRb.Click += (_, _) => SelectTopic(SiliconMatrixTopicKey);
        PanelGlobalNav.Children.Add(matrixRb);
        _navButtons[SiliconMatrixTopicKey] = matrixRb;

        // 1. Global topics
        foreach (var topic in DocumentationService.Instance.GetGlobalTopics())
        {
            var btn = CreateNavButton(topic);
            PanelGlobalNav.Children.Add(btn);
            _navButtons[topic.Key] = btn;
        }

        // 2. Demo topics
        foreach (var topic in DocumentationService.Instance.GetDemoTopics())
        {
            var btn = CreateNavButton(topic);
            PanelDemoNav.Children.Add(btn);
            _navButtons[topic.Key] = btn;
        }
    }

    private RadioButton CreateNavButton(DocTopic topic)
    {
        var rb = new RadioButton
        {
            GroupName = "DocNavGrp",
            Content = $"{topic.Icon}  {topic.GetTitle(_currentLanguage)}",
            Tag = topic.Key,
            Style = (Style)FindResource("NavButtonStyle"),
            Margin = new Thickness(0, 0, 0, 3),
            FontSize = 11.5
        };

        rb.Click += (s, e) =>
        {
            if (rb.Tag is string key)
            {
                SelectTopic(key);
            }
        };

        return rb;
    }

    public void SelectTopic(string topicKey)
    {
        _currentTopicKey = topicKey;

        if (_navButtons.TryGetValue(topicKey, out var rb))
        {
            rb.IsChecked = true;
        }

        if (topicKey == SiliconMatrixTopicKey)
        {
            ScrollDetails.Visibility = Visibility.Collapsed;
            PanelSiliconMatrix.Visibility = Visibility.Visible;
            RefreshSiliconMatrixRows();
            return;
        }

        PanelSiliconMatrix.Visibility = Visibility.Collapsed;
        ScrollDetails.Visibility = Visibility.Visible;

        var topic = DocumentationService.Instance.GetTopic(topicKey)
                    ?? DocumentationService.Instance.GetTopic("global_overview");

        if (topic == null) return;

        // Render topic content
        TxtTopicIcon.Text = topic.Icon;
        TxtTopicTitle.Text = topic.GetTitle(_currentLanguage);
        TxtTopicSubtitle.Text = topic.GetSubtitle(_currentLanguage);

        TxtBadgeAccelerator.Text = topic.Accelerator;
        TxtBadgeLatencyPower.Text = topic.GetLatencyPower(_currentLanguage);

        TxtSectionPitch.Text = topic.GetPitch(_currentLanguage);
        TxtSectionDesc.Text = topic.GetDescription(_currentLanguage);
        TxtSectionTech.Text = topic.GetTechnicalSpecs(_currentLanguage);
        TxtSectionBinaries.Text = topic.GetBinariesAndModels(_currentLanguage);
        TxtSectionHowTo.Text = topic.GetHowToRun(_currentLanguage);

        ScrollDetails.ScrollToTop();
    }

    public void SetLanguage(string lang)
    {
        _currentLanguage = lang.ToLowerInvariant() == "en" ? "en" : "fr";

        if (_currentLanguage == "en")
        {
            if (RadLangEn.IsChecked != true) RadLangEn.IsChecked = true;
            ApplyWindowLocalizationEn();
        }
        else
        {
            if (RadLangFr.IsChecked != true) RadLangFr.IsChecked = true;
            ApplyWindowLocalizationFr();
        }

        // Update nav buttons text
        foreach (var kvp in _navButtons)
        {
            if (kvp.Key == SiliconMatrixTopicKey)
            {
                kvp.Value.Content = _currentLanguage == "en"
                    ? "⚡  CPU / GPU / NPU Matrix (14 Demos)"
                    : "⚡  Matrice CPU / GPU / NPU (14 démos)";
                continue;
            }

            var topic = DocumentationService.Instance.GetTopic(kvp.Key);
            if (topic != null)
            {
                kvp.Value.Content = $"{topic.Icon}  {topic.GetTitle(_currentLanguage)}";
            }
        }

        // Refresh current topic or matrix text
        SelectTopic(_currentTopicKey);
    }

    private void ApplyWindowLocalizationFr()
    {
        Title = "Documentation & Architecture Technique • Copilot+ Demo Hub";
        TxtHeaderTitle.Text = "CENTRE DE DOCUMENTATION & ARCHITECTURE TECHNIQUE";
        TxtHeaderSub.Text = "Spécifications matérielles, matrice CPU/GPU/NPU, guides pas-à-pas et pitchs de démonstration";

        LblNavGlobalHeader.Text = "DOCUMENTATION GLOBALE DU PROJET";
        LblNavDemosHeader.Text = "GUIDES DES DÉMONSTRATIONS";
        TxtBadgeOffline.Text = "🔒 100% Hors-Ligne & Souverain";

        LblSectionPitch.Text = "PITCH DE PRÉSENTATION EN DIRECT (2 MINUTES)";
        LblSectionDesc.Text = "DESCRIPTION DU CAS D'USAGE & VALEUR MÉTIER";
        LblSectionTech.Text = "ARCHITECTURE TECHNIQUE & PIPELINE D'INFÉRENCE";
        LblSectionBinaries.Text = "BINAIRES, MODÈLES & FICHIERS CLÉS";
        LblSectionHowTo.Text = "GUIDE PAS-À-PAS : COMMENT EXÉCUTER CETTE DÉMO";

        // Matrix localization FR
        LblMatrixTitle.Text = "⚡ MATRICE COMPARATIVE CPU / GPU / NPU — 14 DÉMOS";
        LblMatrixSubtitle.Text = "Intérêt concret de chaque accélérateur matériel et argumentaire client pour chaque scénario du Demo Hub";
        BtnOpenHtmlMatrix.Content = "🌐 Ouvrir en plein écran (HTML)";
        LblCardCpuTitle.Text = "💻 CPU — Logique & Déterminisme";
        LblCardCpuDesc.Text = "Calculs exacts (assurance F03, ratios financiers, SQLite, MXC). Secours universel mais énergivore sur l'IA lourde.";
        LblCardGpuTitle.Text = "🎮 GPU — Vitesse Brute & Rafales";
        LblCardGpuDesc.Text = "Pics ponctuels : diffusion d'images, OCR par lots, très longs prompts RAG. Rapide mais 20–35 W.";
        LblCardNpuTitle.Text = "⚡ NPU — IA Continue & Mobile";
        LblCardNpuDesc.Text = "IA soutenue toute la journée (Phi-4, Whisper, vision Always-On) : 3–8 W, silencieux, autonomie maximale.";
        RadMatAll.Content = "✨ Toutes (14)";
        RadMatBusiness.Content = "🏢 Métiers (6)";
        RadMatSilicon.Content = "⚡ Silicium (7)";
        RadMatGovernance.Content = "🛡️ Gouvernance (1)";
        ColHdrDemo.Text = "DÉMO & MOTEURS";
        ColHdrCpu.Text = "💻 INTÉRÊT CPU";
        ColHdrGpu.Text = "🎮 INTÉRÊT GPU";
        ColHdrNpu.Text = "⚡ INTÉRÊT NPU";
        ColHdrRec.Text = "🏆 RECOMMANDATION & PITCH";

        TxtFooterConfidential.Text = "🔒 Fiches techniques certifiées Microsoft Foundry Local • Confinement 100% sur l'appareil";
        BtnCopyDoc.Content = "📋 Copier la Fiche";
        BtnCloseTop.Content = "✕ Fermer";
        BtnCloseBottom.Content = "Fermer";
    }

    private void ApplyWindowLocalizationEn()
    {
        Title = "Documentation & Technical Architecture • Copilot+ Demo Hub";
        TxtHeaderTitle.Text = "DOCUMENTATION HUB & TECHNICAL ARCHITECTURE";
        TxtHeaderSub.Text = "Hardware specifications, CPU/GPU/NPU matrix, step-by-step guides, and demo pitch scripts";

        LblNavGlobalHeader.Text = "GLOBAL PROJECT DOCUMENTATION";
        LblNavDemosHeader.Text = "DEMONSTRATION GUIDES";
        TxtBadgeOffline.Text = "🔒 100% Offline & Sovereign";

        LblSectionPitch.Text = "LIVE DEMO PITCH SCRIPT (2 MINUTES)";
        LblSectionDesc.Text = "USE CASE OVERVIEW & ENTERPRISE VALUE";
        LblSectionTech.Text = "TECHNICAL ARCHITECTURE & INFERENCE PIPELINE";
        LblSectionBinaries.Text = "BINARIES, NEURAL MODELS & FILE ASSETS";
        LblSectionHowTo.Text = "STEP-BY-STEP GUIDE: HOW TO RUN THIS DEMO";

        // Matrix localization EN
        LblMatrixTitle.Text = "⚡ CPU / GPU / NPU COMPARISON MATRIX — 14 DEMOS";
        LblMatrixSubtitle.Text = "Concrete value of each hardware accelerator and customer pitch across all Demo Hub scenarios";
        BtnOpenHtmlMatrix.Content = "🌐 Open Fullscreen (HTML)";
        LblCardCpuTitle.Text = "💻 CPU — Logic & Determinism";
        LblCardCpuDesc.Text = "Exact calculations (insurance F03, financial ratios, SQLite, MXC). Universal fallback, but power-hungry on heavy AI.";
        LblCardGpuTitle.Text = "🎮 GPU — Peak Speed & Bursts";
        LblCardGpuDesc.Text = "Short heavy bursts: image diffusion, batch OCR, very long RAG prompts. Fast, but 20–35 W draw.";
        LblCardNpuTitle.Text = "⚡ NPU — Always-On & Mobile AI";
        LblCardNpuDesc.Text = "Sustained all-day AI (Phi-4, Whisper, Always-On vision): 3–8 W, silent fan, maximum battery life.";
        RadMatAll.Content = "✨ All (14)";
        RadMatBusiness.Content = "🏢 Business (6)";
        RadMatSilicon.Content = "⚡ Silicon (7)";
        RadMatGovernance.Content = "🛡️ Governance (1)";
        ColHdrDemo.Text = "DEMO & ENGINES";
        ColHdrCpu.Text = "💻 CPU VALUE";
        ColHdrGpu.Text = "🎮 GPU VALUE";
        ColHdrNpu.Text = "⚡ NPU VALUE";
        ColHdrRec.Text = "🏆 RECOMMENDATION & PITCH";

        TxtFooterConfidential.Text = "🔒 Microsoft Foundry Local certified technical briefs • 100% on-device containment";
        BtnCopyDoc.Content = "📋 Copy Brief";
        BtnCloseTop.Content = "✕ Close";
        BtnCloseBottom.Content = "Close";
    }

    private void MatrixFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (RadMatBusiness.IsChecked == true) _matrixCategoryFilter = "business";
        else if (RadMatSilicon.IsChecked == true) _matrixCategoryFilter = "silicon";
        else if (RadMatGovernance.IsChecked == true) _matrixCategoryFilter = "governance";
        else _matrixCategoryFilter = "all";

        RefreshSiliconMatrixRows();
    }

    private void RefreshSiliconMatrixRows()
    {
        if (LstSiliconMatrixRows == null) return;
        bool isEn = _currentLanguage == "en";
        bool isLight = ThemeManager.CurrentTheme == AppThemeMode.Light;

        var filtered = SiliconComparisonData.Entries
            .Where(e => _matrixCategoryFilter == "all" || e.Category.Equals(_matrixCategoryFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var altRowBg = isLight
            ? new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC))
            : new SolidColorBrush(Color.FromRgb(0x16, 0x20, 0x33));

        var rows = new List<SiliconMatrixRowVm>();
        for (int i = 0; i < filtered.Count; i++)
        {
            var e = filtered[i];
            (Brush bg, Brush border, Brush fg) = e.PrimarySilicon switch
            {
                "NPU" => isLight
                    ? (new SolidColorBrush(Color.FromRgb(0xEC, 0xFD, 0xF5)), new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69)), new SolidColorBrush(Color.FromRgb(0x04, 0x78, 0x57)))
                    : (new SolidColorBrush(Color.FromRgb(0x06, 0x4E, 0x3B)), new SolidColorBrush(Color.FromRgb(0x10, 0xB9, 0x81)), new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7))),
                "GPU" => isLight
                    ? (new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEB)), new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)), new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)))
                    : (new SolidColorBrush(Color.FromRgb(0x45, 0x1A, 0x03)), new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)), new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A))),
                _ => isLight
                    ? (new SolidColorBrush(Color.FromRgb(0xEE, 0xF2, 0xFF)), new SolidColorBrush(Color.FromRgb(0x4F, 0x46, 0xE5)), new SolidColorBrush(Color.FromRgb(0x43, 0x38, 0xCA)))
                    : (new SolidColorBrush(Color.FromRgb(0x1E, 0x1B, 0x4B)), new SolidColorBrush(Color.FromRgb(0x81, 0x8C, 0xF8)), new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xFE)))
            };

            rows.Add(new SiliconMatrixRowVm
            {
                DemoTitle = isEn ? $"{e.Icon} {e.NameEn}" : $"{e.Icon} {e.NameFr}",
                Models = e.Models,
                CpuText = isEn ? e.CpuEn : e.CpuFr,
                GpuText = isEn ? e.GpuEn : e.GpuFr,
                NpuText = isEn ? e.NpuEn : e.NpuFr,
                Recommendation = isEn ? e.RecommendationEn : e.RecommendationFr,
                Pitch = isEn ? $"\"{e.PitchEn}\"" : $"« {e.PitchFr} »",
                RowBackground = (i % 2 == 1) ? altRowBg : Brushes.Transparent,
                BadgeBg = bg,
                BadgeBorder = border,
                BadgeFg = fg
            });
        }

        LstSiliconMatrixRows.ItemsSource = rows;
    }

    private void BtnOpenHtmlMatrix_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = FindMatrixHtmlPath();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            else
            {
                bool isEn = _currentLanguage == "en";
                MessageBox.Show(
                    isEn ? "HTML matrix file not found in docs/Tableau_Comparatif_CPU_GPU_NPU.html." : "Fichier HTML introuvable dans docs/Tableau_Comparatif_CPU_GPU_NPU.html.",
                    "Copilot+ Demo Hub",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Copilot+ Demo Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string? FindMatrixHtmlPath()
    {
        string fileName = Path.Combine("docs", "Tableau_Comparatif_CPU_GPU_NPU.html");
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 6 && dir != null; i++)
        {
            string test = Path.Combine(dir, fileName);
            if (File.Exists(test)) return test;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private void Language_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (RadLangEn.IsChecked == true)
        {
            if (_currentLanguage != "en") SetLanguage("en");
        }
        else
        {
            if (_currentLanguage != "fr") SetLanguage("fr");
        }
    }

    private void BtnCopyDoc_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _currentLanguage == "en";
        string content;

        if (_currentTopicKey == SiliconMatrixTopicKey)
        {
            content = SiliconComparisonData.ToMarkdown(isEn);
        }
        else
        {
            var topic = DocumentationService.Instance.GetTopic(_currentTopicKey);
            if (topic == null) return;

            content =
                $"# {topic.GetTitle(_currentLanguage)}\n" +
                $"_{topic.GetSubtitle(_currentLanguage)}_\n\n" +
                $"**Silicium / Hardware:** {topic.Accelerator}\n" +
                $"**Performance & Énergie:** {topic.GetLatencyPower(_currentLanguage)}\n\n" +
                $"## 1. PITCH (2 MIN)\n{topic.GetPitch(_currentLanguage)}\n\n" +
                $"## 2. DESCRIPTION\n{topic.GetDescription(_currentLanguage)}\n\n" +
                $"## 3. ARCHITECTURE TECHNIQUE\n{topic.GetTechnicalSpecs(_currentLanguage)}\n\n" +
                $"## 4. BINAIRES & MODÈLES\n{topic.GetBinariesAndModels(_currentLanguage)}\n\n" +
                $"## 5. MODE D'EMPLOI\n{topic.GetHowToRun(_currentLanguage)}\n";
        }

        try
        {
            Clipboard.SetText(content);
            BtnCopyDoc.Content = isEn ? "✅ Copied!" : "✅ Copié !";
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, ev) =>
            {
                BtnCopyDoc.Content = isEn ? "📋 Copy Brief" : "📋 Copier la Fiche";
                timer.Stop();
            };
            timer.Start();
        }
        catch { }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
