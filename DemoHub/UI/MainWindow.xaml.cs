using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CopilotPlusDemoHub.Core;
using CopilotPlusDemoHub.UI.Views;

namespace CopilotPlusDemoHub.UI;

public sealed class DemoCatalogItem
{
    public string Id { get; init; } = string.Empty;
    public string Category { get; init; } = "business";
    public string Icon { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string TagText { get; init; } = string.Empty;
    public string Keywords { get; init; } = string.Empty;
    public bool IsActive { get; set; }
    public string ActiveBadgeText { get; init; } = "ACTIF";
    public string LaunchCueText { get; init; } = "Ouvrir →";

    public Visibility ActiveBadgeVisibility => IsActive ? Visibility.Visible : Visibility.Collapsed;
    public Brush DrawerItemBackground => IsActive
        ? (ThemeManager.CurrentTheme == AppThemeMode.Light
            ? new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE))
            : new SolidColorBrush(Color.FromRgb(0x13, 0x29, 0x45)))
        : Brushes.Transparent;
    public Brush DrawerItemBorderBrush => IsActive
        ? new SolidColorBrush(Color.FromRgb(0x02, 0x84, 0xC7))
        : (Category == "governance"
            ? (ThemeManager.CurrentTheme == AppThemeMode.Light
                ? new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1))
                : new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x5F)))
            : Brushes.Transparent);
    public Thickness DrawerItemBorderThickness => IsActive
        ? new Thickness(3, 1, 1, 1)
        : (Category == "governance" ? new Thickness(1) : new Thickness(1));
}

public partial class MainWindow : Window
{
    private readonly FoundryClient _foundryClient;
    private readonly LocalizationService _localizer;
    private bool _isInitialized;
    private bool _isTrueFullscreen;
    private WindowStyle _previousStyle = WindowStyle.SingleBorderWindow;

    private string _autoResolvedDevice = "NPU";
    private string _activeDemoId = "home";
    private List<DemoCatalogItem> _allCatalogItems = new();

    private WelcomeView? _welcomeView;
    private OperationsView? _operationsView;
    private EngineeringView? _engineeringView;
    private InsuranceView? _insuranceView;
    private FinancialView? _financialView;
    private BenchmarkView? _benchmarkView;
    private AudioStudioView? _audioStudioView;
    private AvatarStudioView? _avatarStudioView;
    private MagicEraserStudioView? _magicEraserStudioView;
    private PdfStudioView? _pdfStudioView;
    private SecurityAccessView? _securityAccessView;
    private FleetTelemetryView? _fleetTelemetryView;
    private OliveLabView? _oliveLabView;
    private AiParadigmsView? _aiParadigmsView;
    private HybridAiView? _hybridAiView;
    private DispatcherTimer? _telemetryTimer;

    public MainWindow()
    {
        _foundryClient = new FoundryClient();
        _localizer = new LocalizationService();
        InitializeComponent();
        _isInitialized = true;

        UpdateLanguageToggleUi();

        Loaded += (s, e) =>
        {
            _ = EnterpriseTelemetryService.Instance;
            ApplyLocalization();
            SelectDemo("home", closeOverlay: true);
            CheckServerStatusAsync();
            UpdateWindowStateUi();
            StartHardwareTelemetryTimer();
        };

        Closed += (s, e) =>
        {
            _telemetryTimer?.Stop();
        };

        StateChanged += (s, e) => UpdateWindowStateUi();

        PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                ToggleCatalogOverlay();
                e.Handled = true;
            }
            else if (e.Key == Key.F11)
            {
                ToggleFullscreen();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (CatalogOverlay != null && CatalogOverlay.Visibility == Visibility.Visible)
                {
                    CloseCatalogOverlay();
                    e.Handled = true;
                }
                else if (_isTrueFullscreen)
                {
                    ToggleFullscreen();
                    e.Handled = true;
                }
            }
        };
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
            }
            else
            {
                try
                {
                    DragMove();
                }
                catch
                {
                    // Ignore transient mouse capture errors
                }
            }
        }
    }

    private void BrandLogo_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        ToggleCatalogOverlay();
    }

    private void BtnOpenCatalog_Click(object sender, RoutedEventArgs e)
    {
        ToggleCatalogOverlay();
    }

    private void BtnCloseCatalog_Click(object sender, RoutedEventArgs e)
    {
        CloseCatalogOverlay();
    }

    private void CatalogOverlay_BackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        CloseCatalogOverlay();
    }

    private void CatalogCardContainer_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private bool _isDrawerOpen;

    private void ToggleCatalogOverlay()
    {
        if (CatalogOverlay == null) return;
        if (_isDrawerOpen)
        {
            CloseCatalogOverlay();
        }
        else
        {
            OpenCatalogOverlay();
        }
    }

    private void OpenCatalogOverlay()
    {
        if (CatalogOverlay == null) return;
        _isDrawerOpen = true;
        RebuildCatalogItems();
        CatalogOverlay.Visibility = Visibility.Visible;
        if (TxtCatalogToggleIcon != null) TxtCatalogToggleIcon.Text = "✕";

        if (DrawerTransform != null)
        {
            var slideIn = new DoubleAnimation
            {
                From = -330,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            DrawerTransform.BeginAnimation(TranslateTransform.XProperty, slideIn);
        }

        if (TxtCatalogSearch != null)
        {
            TxtCatalogSearch.Text = string.Empty;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ThemeManager.ApplyCurrentThemeTo(BurgerDrawerPanel)));
    }

    private void CloseCatalogOverlay()
    {
        if (CatalogOverlay == null) return;
        _isDrawerOpen = false;
        if (TxtCatalogToggleIcon != null) TxtCatalogToggleIcon.Text = "☰";

        if (CatalogOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        if (DrawerTransform != null)
        {
            var slideOut = new DoubleAnimation
            {
                To = -330,
                Duration = TimeSpan.FromMilliseconds(150),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            slideOut.Completed += (_, _) =>
            {
                if (!_isDrawerOpen)
                {
                    CatalogOverlay.Visibility = Visibility.Collapsed;
                }
            };
            DrawerTransform.BeginAnimation(TranslateTransform.XProperty, slideOut);
        }
        else
        {
            CatalogOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void TxtCatalogSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        string query = TxtCatalogSearch?.Text ?? string.Empty;
        if (TxtCatalogSearchPlaceholder != null)
        {
            TxtCatalogSearchPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;
        }
        ApplyCatalogFilter(query);
    }

    private void TxtCatalogSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            string query = TxtCatalogSearch?.Text?.Trim() ?? string.Empty;
            var firstMatch = FilterCatalogItems(query).FirstOrDefault();
            if (firstMatch != null)
            {
                SelectDemo(firstMatch.Id, closeOverlay: true);
                e.Handled = true;
            }
        }
    }

    private void CatalogItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string demoId)
        {
            SelectDemo(demoId, closeOverlay: true);
        }
    }

    private void BtnDrawerHome_Click(object sender, RoutedEventArgs e)
    {
        SelectDemo("home", closeOverlay: true);
    }

    private void RebuildCatalogItems()
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        string activeLabel = isEn ? "ACTIVE" : "ACTIF";
        string launchCue = isEn ? "Launch →" : "Ouvrir →";

        _allCatalogItems = new List<DemoCatalogItem>
        {
            // Business Use Cases
            new()
            {
                Id = "operations",
                Category = "business",
                Icon = "🏢",
                Title = isEn ? "Operations & HVAC" : "Opérations & CVC",
                Description = isEn
                    ? "Offline predictive diagnostics & field maintenance guidance on local NPU."
                    : "Diagnostic prédictif hors-ligne & procédures terrain sur NPU local.",
                TagText = "Phi-4-mini • NPU • 100% Offline",
                Keywords = "operations hvac cvc maintenance terrain predictive phi4",
                IsActive = _activeDemoId == "operations",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "engineering",
                Category = "business",
                Icon = "⚙️",
                Title = isEn ? "Engineering & RAG" : "Ingénierie & RAG",
                Description = isEn
                    ? "Local retrieval-augmented technical Q&A across confidential documentation."
                    : "Recherche RAG technique souveraine sur documentation industrielle interne.",
                TagText = "RAG Local • Citations • NPU",
                Keywords = "engineering ingenierie rag documentation technique specs",
                IsActive = _activeDemoId == "engineering",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "insurance",
                Category = "business",
                Icon = "📋",
                Title = isEn ? "Insurance Claims (Julien Assurances)" : "Assurance Sinistres (Julien Assurances)",
                Description = isEn
                    ? "Water damage, auto & home claims qualification (JA-OPS-2026-V1) with photo upload & deterministic indemnity."
                    : "Dégâts des eaux, auto & habitation (JA-OPS-2026-V1) : upload photo, garantie, pièces & calcul déterministe.",
                TagText = "JA-OPS-2026-V1 • RGPD A07 • NPU",
                Keywords = "insurance assurance sinistres claims degat des eaux auto habitation photo julien rgpd",
                IsActive = _activeDemoId == "insurance",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "financial",
                Category = "business",
                Icon = "💼",
                Title = isEn ? "Financial Services" : "Services Financiers",
                Description = isEn
                    ? "Deterministic risk calculations, portfolio synthesis & compliance review."
                    : "Calculs financiers déterministes, synthèse de portefeuille & conformité.",
                TagText = "Deterministe • Finance • NPU",
                Keywords = "financial finance banque portefeuille risque conformite",
                IsActive = _activeDemoId == "financial",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "ai_paradigms",
                Category = "business",
                Icon = "🩺",
                Title = isEn ? "Medical Consultation" : "Consultation Médicale",
                Description = isEn
                    ? "Compare SLM, NLU & Agentic AI workflows on sensitive patient records."
                    : "Comparatif SLM, NLU & IA Agentique sur dossier patient confidentiel.",
                TagText = "SLM • NLU • Agentic AI",
                Keywords = "medical sante consultation slm nlu agentique paradigms",
                IsActive = _activeDemoId == "ai_paradigms",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "hybrid_ai",
                Category = "business",
                Icon = "🔀",
                Title = isEn ? "Hybrid AI (Local & Frontier)" : "IA Hybride (Local & Frontier)",
                Description = isEn
                    ? "Local-First quality gate with governed escalation to Microsoft Azure OpenAI."
                    : "Local-First avec Quality Gate et escalade gouvernée vers Azure OpenAI.",
                TagText = "Phi-4 Local + Azure OpenAI",
                Keywords = "hybrid hybride cloud frontier azure openai gpt4o code review",
                IsActive = _activeDemoId == "hybrid_ai",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },

            // Silicon Demonstrations
            new()
            {
                Id = "benchmark",
                Category = "silicon",
                Icon = "🔋",
                Title = isEn ? "Power & Energy Benchmark" : "Benchmark Watts & Énergie",
                Description = isEn
                    ? "Live NPU vs GPU vs CPU energy, throughput & battery efficiency comparison."
                    : "Comparatif temps réel NPU vs GPU vs CPU (Watts, Joules, tok/s).",
                TagText = "Watts • Joules • NPU vs GPU",
                Keywords = "benchmark watts energie batterie power npu gpu cpu",
                IsActive = _activeDemoId == "benchmark",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "olive_lab",
                Category = "silicon",
                Icon = "🧪",
                Title = isEn ? "Olive AI Optimization Lab" : "Laboratoire Olive AI",
                Description = isEn
                    ? "Quantization & hardware graph compilation workbench (INT4 / OpenVINO)."
                    : "Atelier de quantification & compilation silicium (Microsoft Olive).",
                TagText = "Microsoft Olive • INT4 • ONNX",
                Keywords = "olive optimization quantification onnx int4 compilation",
                IsActive = _activeDemoId == "olive_lab",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "audio",
                Category = "silicon",
                Icon = "🎙️",
                Title = isEn ? "Voice Transcription (Whisper)" : "Transcription Vocale (Whisper)",
                Description = isEn
                    ? "Real-time speech-to-text, speaker diarization & meeting summary offline."
                    : "Transcription temps réel, diarisation et synthèse vocale hors-ligne.",
                TagText = "Whisper • Diarisation • Audio",
                Keywords = "audio voix voice whisper transcription diarisation micro",
                IsActive = _activeDemoId == "audio",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "avatar",
                Category = "silicon",
                Icon = "🎨",
                Title = isEn ? "Cartoon 3D Avatar Studio" : "Studio Avatar Cartoon 3D",
                Description = isEn
                    ? "On-device generative stylization powered by local diffusion models."
                    : "Stylisation générative locale par modèle de diffusion sur le PC.",
                TagText = "Diffusion LCM • GPU / NPU",
                Keywords = "avatar cartoon 3d image diffusion generative studio",
                IsActive = _activeDemoId == "avatar",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "eraser",
                Category = "silicon",
                Icon = "🧹",
                Title = isEn ? "Magic Eraser & Inpainting" : "Gomme Magique & Inpainting",
                Description = isEn
                    ? "Local object segmentation (YOLO) and seamless neural background rebuild."
                    : "Détection d'objet (YOLO) et reconstruction d'image 100 % locale.",
                TagText = "YOLO • Inpainting • Vision",
                Keywords = "eraser gomme magique inpainting yolo image vision",
                IsActive = _activeDemoId == "eraser",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "pdf_studio",
                Category = "silicon",
                Icon = "📑",
                Title = isEn ? "Sovereign PDF & OCR Studio" : "Studio PDF & OCR Souverain",
                Description = isEn
                    ? "High-accuracy local OCR & structured extraction for scanned documents."
                    : "OCR haute précision et extraction structurée sur documents scannés.",
                TagText = "OCR Local • PDF • DirectML",
                Keywords = "pdf ocr document scan extraction souverain",
                IsActive = _activeDemoId == "pdf_studio",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },
            new()
            {
                Id = "security_access",
                Category = "silicon",
                Icon = "🛡️",
                Title = isEn ? "Access Control & Anti-Spoof" : "Contrôle d'Accès & Démineur",
                Description = isEn
                    ? "Biometric anti-spoofing & local vision security checks with zero cloud upload."
                    : "Contrôle d'accès sécurisé & détection anti-spoofing en vision locale.",
                TagText = "Vision • Sécurité • Edge AI",
                Keywords = "security securite acces anti-spoof demineur vision camera",
                IsActive = _activeDemoId == "security_access",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            },

            // Governance & IT Control
            new()
            {
                Id = "fleet_telemetry",
                Category = "governance",
                Icon = "🛡️",
                Title = isEn ? "Fleet Telemetry, Audit & MXC Isolation" : "Télémétrie, Audit Flotte & Isolation MXC",
                Description = isEn
                    ? "Executive CIO/CISO governance console: SQLite audit log, NPU adoption, ESG carbon savings, SIEM export & Microsoft MXC container tracking."
                    : "Console de gouvernance DSI/RSSI : journal SQLite, adoption NPU, bilan ESG, export SIEM et suivi d'isolation Microsoft MXC.",
                TagText = "SQLite • CSV / SIEM • MXC v" + MxcSandboxService.Instance.SdkVersion,
                Keywords = "telemetry telemetrie audit gouvernance dsi rssi siem esg mxc sandbox monitoring",
                IsActive = _activeDemoId == "fleet_telemetry",
                ActiveBadgeText = activeLabel,
                LaunchCueText = launchCue
            }
        };

        ApplyCatalogFilter(TxtCatalogSearch?.Text ?? string.Empty);
        if (_localizer != null) _welcomeView?.UpdateCatalog(_allCatalogItems, _localizer);
        UpdateActiveDemoHeaderPill();
    }

    private List<DemoCatalogItem> FilterCatalogItems(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _allCatalogItems;
        }

        string q = query.Trim();
        return _allCatalogItems.Where(i =>
            i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            i.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            i.TagText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            i.Keywords.Contains(q, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void ApplyCatalogFilter(string query)
    {
        var matched = FilterCatalogItems(query);
        var business = matched.Where(i => i.Category == "business").ToList();
        var silicon = matched.Where(i => i.Category == "silicon").ToList();
        var governance = matched.Where(i => i.Category == "governance").ToList();

        if (LstCatalogBusiness != null) LstCatalogBusiness.ItemsSource = business;
        if (LstCatalogSilicon != null) LstCatalogSilicon.ItemsSource = silicon;
        if (LstCatalogGovernance != null) LstCatalogGovernance.ItemsSource = governance;

        if (PnlSectionBusiness != null) PnlSectionBusiness.Visibility = business.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (PnlSectionSilicon != null) PnlSectionSilicon.Visibility = silicon.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (PnlSectionGovernance != null) PnlSectionGovernance.Visibility = governance.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (SepSilicon != null) SepSilicon.Visibility = (business.Count > 0 && silicon.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        if (SepGovernance != null) SepGovernance.Visibility = ((business.Count > 0 || silicon.Count > 0) && governance.Count > 0) ? Visibility.Visible : Visibility.Collapsed;

        if (TxtCatalogEmpty != null)
        {
            TxtCatalogEmpty.Visibility = matched.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdateActiveDemoHeaderPill()
    {
        if (TxtActiveDemoTitle == null) return;
        if (_activeDemoId == "home")
        {
            bool isEn = _localizer?.CurrentLanguage == "en";
            TxtActiveDemoTitle.Text = isEn ? "🏠 Home • Select a scenario" : "🏠 Accueil • Choisir un scénario";
            return;
        }
        var active = _allCatalogItems.FirstOrDefault(i => i.Id == _activeDemoId);
        if (active != null)
        {
            TxtActiveDemoTitle.Text = $"{active.Icon} {active.Title}";
        }
    }

    public void SelectDemo(string demoId, bool closeOverlay = true)
    {
        if (!_isInitialized || ViewContainer == null) return;
        _activeDemoId = demoId;

        switch (demoId)
        {
            case "home":
                _welcomeView ??= new WelcomeView(_localizer, id => SelectDemo(id, closeOverlay: true));
                _welcomeView.UpdateCatalog(_allCatalogItems, _localizer);
                ViewContainer.Content = _welcomeView;
                break;
            case "operations":
                ShowOperationsView();
                break;
            case "engineering":
                _engineeringView ??= new EngineeringView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                ViewContainer.Content = _engineeringView;
                break;
            case "insurance":
                _insuranceView ??= new InsuranceView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                ViewContainer.Content = _insuranceView;
                break;
            case "financial":
                _financialView ??= new FinancialView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                ViewContainer.Content = _financialView;
                break;
            case "ai_paradigms":
                _aiParadigmsView ??= new AiParadigmsView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                _aiParadigmsView.ApplyLocalization(_localizer);
                _aiParadigmsView.RefreshDeviceUI();
                ViewContainer.Content = _aiParadigmsView;
                break;
            case "hybrid_ai":
                _hybridAiView ??= new HybridAiView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                _hybridAiView.ApplyLocalization(_localizer);
                _hybridAiView.RefreshDeviceUI();
                ViewContainer.Content = _hybridAiView;
                break;
            case "benchmark":
                _benchmarkView ??= new BenchmarkView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
                ViewContainer.Content = _benchmarkView;
                break;
            case "olive_lab":
                _oliveLabView ??= new OliveLabView(GetEffectiveDevice, SetSelectedDevice, _foundryClient);
                _oliveLabView.ApplyLocalization(_localizer);
                _oliveLabView.RefreshDeviceUI();
                ViewContainer.Content = _oliveLabView;
                break;
            case "audio":
                _audioStudioView ??= new AudioStudioView(_foundryClient, _localizer);
                ViewContainer.Content = _audioStudioView;
                break;
            case "avatar":
                _avatarStudioView ??= new AvatarStudioView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice, SetSelectedDevice);
                _avatarStudioView.RefreshDeviceUI();
                ViewContainer.Content = _avatarStudioView;
                break;
            case "eraser":
                _magicEraserStudioView ??= new MagicEraserStudioView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice, SetSelectedDevice);
                _magicEraserStudioView.RefreshDeviceUI();
                ViewContainer.Content = _magicEraserStudioView;
                break;
            case "pdf_studio":
                _pdfStudioView ??= new PdfStudioView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice, SetSelectedDevice);
                _pdfStudioView.ApplyLocalization(_localizer);
                _pdfStudioView.RefreshDeviceUI();
                ViewContainer.Content = _pdfStudioView;
                break;
            case "security_access":
                _securityAccessView ??= new SecurityAccessView(GetEffectiveDevice, SetSelectedDevice);
                _securityAccessView.ApplyLocalization(_localizer);
                _securityAccessView.RefreshDeviceUI();
                ViewContainer.Content = _securityAccessView;
                break;
            case "fleet_telemetry":
                _fleetTelemetryView ??= new FleetTelemetryView(_localizer);
                _fleetTelemetryView.RefreshData();
                ViewContainer.Content = _fleetTelemetryView;
                break;
            default:
                ShowOperationsView();
                break;
        }

        RebuildCatalogItems();

        if (ViewContainer.Content is DependencyObject viewRoot)
        {
            ThemeManager.ApplyCurrentThemeTo(viewRoot);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ThemeManager.ApplyCurrentThemeTo(viewRoot)));
        }

        if (closeOverlay)
        {
            CloseCatalogOverlay();
        }
    }

    private void BtnWindowToggle_Click(object sender, RoutedEventArgs e)
    {
        ToggleFullscreen();
    }

    private void ToggleMaximize()
    {
        if (WindowState == WindowState.Maximized || _isTrueFullscreen)
        {
            if (_isTrueFullscreen)
            {
                WindowStyle = _previousStyle;
                _isTrueFullscreen = false;
            }
            WindowState = WindowState.Normal;
        }
        else
        {
            WindowState = WindowState.Maximized;
        }
        UpdateWindowStateUi();
    }

    private void ToggleFullscreen()
    {
        if (!_isTrueFullscreen && WindowState != WindowState.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
        else if (!_isTrueFullscreen && WindowState == WindowState.Maximized)
        {
            _previousStyle = WindowStyle;
            WindowStyle = WindowStyle.None;
            _isTrueFullscreen = true;
        }
        else
        {
            WindowStyle = _previousStyle;
            WindowState = WindowState.Normal;
            _isTrueFullscreen = false;
        }
        UpdateWindowStateUi();
    }

    private void UpdateWindowStateUi()
    {
        if (IconWindowToggle == null || _localizer == null) return;

        bool isExpanded = (WindowState == WindowState.Maximized) || _isTrueFullscreen;
        IconWindowToggle.Text = isExpanded ? "🗗" : "🗖";
        if (BtnWindowToggle != null)
        {
            BtnWindowToggle.ToolTip = isExpanded
                ? (_localizer.CurrentLanguage == "en" ? "Restore windowed mode (F11)" : "Revenir en mode fenêtré (F11)")
                : (_localizer.CurrentLanguage == "en" ? "Switch to fullscreen (F11)" : "Passer en plein écran (F11)");
        }
    }

    private static bool _modelsWarmedUp;

    private void BtnLanguageToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _localizer == null) return;

        string nextLang = _localizer.CurrentLanguage.Equals("en", StringComparison.OrdinalIgnoreCase) ? "fr" : "en";
        _localizer.SetLanguage(nextLang);
        ApplyLocalization();
    }

    private void UpdateLanguageToggleUi()
    {
        if (BtnLanguageToggle == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        if (TxtLangFlag != null) TxtLangFlag.Text = isEn ? "🇬🇧" : "🇫🇷";
        if (TxtLangCurrent != null) TxtLangCurrent.Text = isEn ? "EN" : "FR";
        if (TxtLangOther != null) TxtLangOther.Text = isEn ? "FR" : "EN";
        BtnLanguageToggle.ToolTip = isEn
            ? "Switch language to French (FR)"
            : "Basculer la langue en Anglais (EN)";
    }

    private void ApplyLocalization()
    {
        if (!_isInitialized || _localizer == null) return;
        bool isEn = _localizer.CurrentLanguage == "en";

        if (LblAccelerator != null) LblAccelerator.Text = isEn ? "SILICON :" : "SILICIUM :";
        if (LblCatalogSwitcherCaption != null) LblCatalogSwitcherCaption.Text = _localizer.Get("Menu_Title");
        if (BtnOpenCatalog != null) BtnOpenCatalog.ToolTip = isEn ? "Open Demo Menu (Ctrl+K)" : "Ouvrir le menu des démos (Ctrl+K)";

        if (LblCatalogTitle != null) LblCatalogTitle.Text = isEn
            ? "USE CASES & DEMOS"
            : "CAS D'USAGE & DÉMOS";
        if (TxtDrawerHomeLabel != null) TxtDrawerHomeLabel.Text = isEn
            ? "Home • All Scenarios"
            : "Accueil • Tous les scénarios";
        if (TxtCatalogSearchPlaceholder != null) TxtCatalogSearchPlaceholder.Text = isEn
            ? "Filter (NPU, RAG, Audio, MXC...)"
            : "Filtrer (NPU, RAG, Audio, MXC...)";
        if (TxtCatalogEmpty != null) TxtCatalogEmpty.Text = isEn
            ? "No matching demo."
            : "Aucun résultat.";
        if (LblCatalogShortcuts != null) LblCatalogShortcuts.Text = isEn
            ? "Ctrl+K: Menu  •  Esc: Close  •  F11: Fullscreen"
            : "Ctrl+K : Menu  •  Échap : Fermer  •  F11 : Plein écran";

        if (LblNavBusiness != null) LblNavBusiness.Text = _localizer.Get("Nav_BusinessCases");
        if (LblNavSilicon != null) LblNavSilicon.Text = _localizer.Get("Nav_SiliconDemos");
        if (LblNavGovernance != null) LblNavGovernance.Text = _localizer.Get("Nav_Governance");

        if (TxtHeaderTelemetry1 != null) TxtHeaderTelemetry1.Text = isEn ? "Audit" : "Audit";
        if (BtnHeaderTelemetry != null) BtnHeaderTelemetry.ToolTip = isEn
            ? "Open Fleet Governance, Telemetry & MXC Console"
            : "Ouvrir la console de Gouvernance, Télémétrie Flotte & MXC";
        if (BtnHeaderDoc != null) BtnHeaderDoc.ToolTip = isEn
            ? "Project Documentation: Prerequisites, Architecture, Binaries & Tech Stack (FR / EN)"
            : "Documentation globale du projet, prérequis, architecture, binaires & technologies (FR / EN)";
        if (LblSecurityTitle != null) LblSecurityTitle.Text = _localizer.Get("Security_Title");
        if (LblSecurityDesc != null) LblSecurityDesc.Text = _localizer.Get("Security_Description");
        if (LblStatusFooter != null) LblStatusFooter.Text = _localizer.Get("Status_Footer");
        if (RadAuto != null) RadAuto.ToolTip = isEn
            ? "Foundry Local automatically selects the best accelerator (NPU prioritized)"
            : "Foundry Local sélectionne automatiquement le meilleur accélérateur (priorité NPU)";

        RebuildCatalogItems();
        UpdateWindowStateUi();
        UpdateAcceleratorUi();

        _operationsView?.ApplyLocalization(_localizer);
        _engineeringView?.ApplyLocalization(_localizer);
        _insuranceView?.ApplyLocalization(_localizer);
        _financialView?.ApplyLocalization(_localizer);
        _benchmarkView?.ApplyLocalization(_localizer);
        _oliveLabView?.ApplyLocalization(_localizer);
        _audioStudioView?.ApplyLocalization(_localizer);
        _avatarStudioView?.ApplyLocalization(_localizer);
        _magicEraserStudioView?.ApplyLocalization(_localizer);
        _pdfStudioView?.ApplyLocalization(_localizer);
        _securityAccessView?.ApplyLocalization(_localizer);
        _fleetTelemetryView?.ApplyLocalization(_localizer);
        _aiParadigmsView?.ApplyLocalization(_localizer);
        _hybridAiView?.ApplyLocalization(_localizer);

        UpdateLanguageToggleUi();
        UpdateThemeToggleUi();

        CheckServerStatusAsync();
    }

    private void BtnThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.ToggleTheme();
        RebuildCatalogItems();
        UpdateThemeToggleUi();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ThemeManager.ApplyCurrentThemeTo(this)));
    }

    private void UpdateThemeToggleUi()
    {
        if (BtnThemeToggle == null || IconThemeToggle == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        bool isLight = ThemeManager.CurrentTheme == AppThemeMode.Light;
        IconThemeToggle.Text = isLight ? "🌙" : "☀️";
        BtnThemeToggle.ToolTip = isLight
            ? (isEn ? "Switch to Dark Theme" : "Passer en Thème Sombre")
            : (isEn ? "Switch to Light Theme" : "Passer en Thème Clair");
    }

    private async void CheckServerStatusAsync()
    {
        try
        {
            if (!FoundryClient.IsFoundryInstalled())
            {
                Dispatcher.Invoke(() =>
                {
                    LblServerStatus.Text = _localizer?.CurrentLanguage == "en"
                        ? "⚠️ Microsoft Foundry Local not installed (run Installer_Prerequis.ps1)"
                        : "⚠️ Microsoft Foundry Local non installé (lancez Installer_Prerequis.ps1)";
                    UpdateAcceleratorUi();
                });
                return;
            }

            bool available = await _foundryClient.IsServerAvailableAsync();
            if (!available)
            {
                await FoundryClient.TryStartServerAsync();
                available = await _foundryClient.IsServerAvailableAsync();
            }

            if (available)
            {
                try
                {
                    var bestModel = await _foundryClient.GetBestModelAsync("phi-4-mini", "AUTO");
                    if (!string.IsNullOrWhiteSpace(bestModel.TargetDevice))
                    {
                        _autoResolvedDevice = bestModel.TargetDevice.ToUpperInvariant();
                    }
                }
                catch { }

                Dispatcher.Invoke(() =>
                {
                    LblServerStatus.Text = string.Format(_localizer.Get("Status_Connected"), _foundryClient.BaseUrl, "phi-4-mini");
                    UpdateAcceleratorUi();
                });

                if (!_modelsWarmedUp)
                {
                    _modelsWarmedUp = true;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await FoundryClient.TryLoadModelAsync("phi-4-mini-instruct-openvino-npu");
                            await FoundryClient.TryLoadModelAsync("phi-4-mini-instruct-openvino-gpu");
                            var warmModel = await _foundryClient.GetBestModelAsync("phi-4-mini", "AUTO");
                            await _foundryClient.AskAsync("System ping", "Hi", warmModel.Parent, warmModel.TargetDevice, maxTokens: 2);
                        }
                        catch { }
                    });
                }
            }
            else
            {
                Dispatcher.Invoke(() =>
                {
                    LblServerStatus.Text = _localizer?.CurrentLanguage == "en"
                        ? "⚠️ Foundry Local service stopped (launch via Lancer_DemoHub.ps1)"
                        : "⚠️ Service Foundry Local arrêté (lancez via Lancer_DemoHub.ps1)";
                    UpdateAcceleratorUi();
                });
            }
        }
        catch
        {
            Dispatcher.Invoke(() =>
            {
                LblServerStatus.Text = "⚠️ " + _localizer.Get("Operations_ConnectionError");
                UpdateAcceleratorUi();
            });
        }
    }

    public string GetSelectedDevice()
    {
        if (RadNpu.IsChecked == true) return "NPU";
        if (RadGpu.IsChecked == true) return "GPU";
        if (RadCpu.IsChecked == true) return "CPU";
        return "AUTO";
    }

    public void SetSelectedDevice(string device)
    {
        if (!_isInitialized) return;
        if (string.Equals(device, "GPU", StringComparison.OrdinalIgnoreCase))
        {
            if (RadGpu != null && RadGpu.IsChecked != true) RadGpu.IsChecked = true;
        }
        else if (string.Equals(device, "CPU", StringComparison.OrdinalIgnoreCase))
        {
            if (RadCpu != null && RadCpu.IsChecked != true) RadCpu.IsChecked = true;
        }
        else if (string.Equals(device, "AUTO", StringComparison.OrdinalIgnoreCase))
        {
            if (RadAuto != null && RadAuto.IsChecked != true) RadAuto.IsChecked = true;
        }
        else
        {
            if (RadNpu != null && RadNpu.IsChecked != true) RadNpu.IsChecked = true;
        }
    }

    public string GetEffectiveDevice()
    {
        string selected = GetSelectedDevice();
        return selected.Equals("AUTO", StringComparison.OrdinalIgnoreCase)
            ? _autoResolvedDevice
            : selected;
    }

    private void UpdateAcceleratorUi()
    {
        if (!_isInitialized || RadAuto == null || TxtArchitecture == null || DotArchitecture == null) return;

        var npuBrush = (Brush)FindResource("NpuGreenBrush");
        var gpuBrush = (Brush)FindResource("GpuAmberBrush");
        var cpuBrush = (Brush)FindResource("CpuIndigoBrush");

        RadAuto.Content = "🤖 Auto";

        if (RadAuto.IsChecked == true)
        {
            string autoName = _autoResolvedDevice.Equals("GPU", StringComparison.OrdinalIgnoreCase)
                ? SiliconDetector.GpuName
                : _autoResolvedDevice.Equals("CPU", StringComparison.OrdinalIgnoreCase)
                    ? SiliconDetector.CpuName
                    : SiliconDetector.NpuName;

            RadAuto.ToolTip = _localizer.CurrentLanguage == "en"
                ? $"Automatic selection: Foundry Local dynamically chose {_autoResolvedDevice} ({autoName})"
                : $"Sélection automatique : Foundry Local a dynamiquement sélectionné {_autoResolvedDevice} ({autoName})";

            TxtArchitecture.Text = $"Auto ➔ {_autoResolvedDevice}";
            TxtArchitecture.ToolTip = $"Auto ➔ {_autoResolvedDevice} ({autoName})";
            DotArchitecture.Fill = _autoResolvedDevice.Equals("GPU", StringComparison.OrdinalIgnoreCase)
                ? gpuBrush
                : _autoResolvedDevice.Equals("CPU", StringComparison.OrdinalIgnoreCase)
                    ? cpuBrush
                    : npuBrush;
        }
        else if (RadNpu.IsChecked == true)
        {
            TxtArchitecture.Text = SiliconDetector.NpuName;
            TxtArchitecture.ToolTip = SiliconDetector.NpuName;
            DotArchitecture.Fill = npuBrush;
        }
        else if (RadGpu.IsChecked == true)
        {
            TxtArchitecture.Text = SiliconDetector.GpuName;
            TxtArchitecture.ToolTip = SiliconDetector.GpuName;
            DotArchitecture.Fill = gpuBrush;
        }
        else if (RadCpu.IsChecked == true)
        {
            TxtArchitecture.Text = SiliconDetector.CpuName;
            TxtArchitecture.ToolTip = SiliconDetector.CpuName;
            DotArchitecture.Fill = cpuBrush;
        }

        _benchmarkView?.RefreshDeviceUI();
        _operationsView?.RefreshDeviceUI();
        _engineeringView?.RefreshDeviceUI();
        _insuranceView?.RefreshDeviceUI();
        _financialView?.RefreshDeviceUI();
        _oliveLabView?.RefreshDeviceUI();
        _avatarStudioView?.RefreshDeviceUI();
        _magicEraserStudioView?.RefreshDeviceUI();
        _pdfStudioView?.RefreshDeviceUI();
        _securityAccessView?.RefreshDeviceUI();
        _aiParadigmsView?.RefreshDeviceUI();
        _hybridAiView?.RefreshDeviceUI();
    }

    private void Accelerator_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        UpdateAcceleratorUi();
    }

    private void BtnHeaderTelemetry_Click(object sender, RoutedEventArgs e)
    {
        SelectDemo("fleet_telemetry", closeOverlay: true);
    }

    private void BtnHeaderDoc_Click(object sender, RoutedEventArgs e)
    {
        DocumentationWindow.ShowDocumentation(this, "global_overview", _localizer?.CurrentLanguage);
    }

    private void ShowOperationsView()
    {
        if (ViewContainer == null) return;
        _operationsView ??= new OperationsView(_foundryClient, _localizer, GetSelectedDevice, GetEffectiveDevice);
        ViewContainer.Content = _operationsView;
    }

    private void StartHardwareTelemetryTimer()
    {
        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _telemetryTimer.Tick += (s, e) => UpdateRealTimeHardwareUsage();
        _telemetryTimer.Start();
        UpdateRealTimeHardwareUsage();
    }

    private void UpdateRealTimeHardwareUsage()
    {
        try
        {
            var snap = HardwareTelemetryService.Instance.GetCurrentSnapshot();
            TxtRealtimeNpu.Text = $"{snap.NpuUsagePercent:F0}%";
            TxtRealtimeGpu.Text = $"{snap.GpuUsagePercent:F0}%";
            TxtRealtimeCpu.Text = $"{snap.CpuUsagePercent:F0}%";

            RadNpu.ToolTip = $"⚡ NPU • Intel AI Boost (Usage: {snap.NpuUsagePercent:F0}%)";
            RadGpu.ToolTip = $"🎮 GPU • Intel Arc Graphics (Usage: {snap.GpuUsagePercent:F0}%)";
            RadCpu.ToolTip = $"💻 CPU • Coeurs Hybrides (Usage: {snap.CpuUsagePercent:F0}%)";
        }
        catch
        {
            // Ignore transient sampling errors
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        try { _benchmarkView?.Dispose(); } catch { }
        try { _audioStudioView?.Dispose(); } catch { }
        try { _avatarStudioView?.Dispose(); } catch { }
        try { _magicEraserStudioView?.Dispose(); } catch { }
        try { _pdfStudioView?.Dispose(); } catch { }
        try { _securityAccessView?.Dispose(); } catch { }
        try { _fleetTelemetryView?.Dispose(); } catch { }
        try { _hybridAiView?.Dispose(); } catch { }
        try { _foundryClient.Dispose(); } catch { }
    }
}
