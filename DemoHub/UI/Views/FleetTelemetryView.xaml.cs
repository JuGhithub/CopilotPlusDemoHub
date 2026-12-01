using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CopilotPlusDemoHub.Core;
using Microsoft.Win32;

namespace CopilotPlusDemoHub.UI.Views;

public partial class FleetTelemetryView : UserControl, IDisposable
{
    private readonly EnterpriseTelemetryService _telemetry = EnterpriseTelemetryService.Instance;
    private LocalizationService _localizer;

    public FleetTelemetryView(LocalizationService localizer)
    {
        InitializeComponent();
        _localizer = localizer;

        // Initialize hardware labels
        TxtHardwareModel.Text = $"💻 {string.Format(_localizer.Get("Fleet_ModelLabel"), _telemetry.PcManufacturer, _telemetry.PcModel)}";
        TxtHardwareTag.Text = $"🏷️ Tag / S/N : {_telemetry.DeviceSerialNumber}";
        TxtHardwareHost.Text = $"🖥️ Host : {_telemetry.Hostname}";
        TxtHardwareCpu.Text = $"⚙️ {_telemetry.ProcessorName}";
        TxtHardwareNpu.Text = $"⚡ {_telemetry.NpuName}";
        RefreshMxcStatusPill();

        _telemetry.OnRecordAdded += OnRecordAddedHandler;

        ApplyLocalization(_localizer);
        RefreshData();
    }

    private void OnRecordAddedHandler()
    {
        Dispatcher.InvokeAsync(RefreshData);
    }

    public async void RefreshData()
    {
        try
        {
            // 1. Fetch Summary KPIs
            var summary = await _telemetry.GetFleetAnalyticsSummaryAsync();

            TxtKpiNpuAdoptionVal.Text = summary.TotalInferences > 0
                ? $"{summary.NpuAdoptionRatePercent:F1} %"
                : "-- %";
            TxtKpiNpuAdoptionSub.Text = string.Format(
                _localizer.Get("Fleet_KpiNpuSub"),
                summary.NpuInferences,
                summary.TotalInferences
            );

            TxtKpiAnomaliesVal.Text = summary.AnomalyCount > 0
                ? $"{summary.AnomalyCount} " + _localizer.Get("Fleet_AlertWord")
                : "0 " + _localizer.Get("Fleet_AlertWord");
            TxtKpiAnomaliesVal.Foreground = summary.AnomalyCount > 0
                ? (System.Windows.Media.Brush)FindResource("DangerRedBrush")
                : (System.Windows.Media.Brush)FindResource("CopilotCyanBrush");
            TxtKpiAnomaliesSub.Text = summary.AnomalyCount > 0
                ? string.Format(_localizer.Get("Fleet_KpiAnomaliesFound"), summary.AnomalyCount)
                : _localizer.Get("Fleet_KpiAnomaliesZero");

            TxtKpiEsgVal.Text = $"{summary.TotalEnergySavedVsGpuWattHours:F2} Wh";
            TxtKpiEsgSub.Text = string.Format(_localizer.Get("Fleet_KpiEsgSub"), summary.Co2AvoidedGrams);

            TxtKpiTotalVal.Text = summary.TotalInferences.ToString();
            TxtKpiTotalSub.Text = summary.IncludesSampleData
                    ? _localizer.Get("Fleet_SampleDataNotice")
                    : _localizer.Get("Fleet_KpiTotalSub");

            bool isEn = _localizer?.CurrentLanguage == "en";
            var mxcStatus = MxcSandboxService.Instance.GetHostStatus();
            if (TxtKpiMxcVal != null)
            {
                TxtKpiMxcVal.Text = summary.MxcExecutionsCount.ToString();
            }
            if (TxtKpiMxcSub != null)
            {
                TxtKpiMxcSub.Text = summary.MxcExecutionsCount > 0
                    ? (isEn
                        ? $"SDK v{mxcStatus.SdkVersion} • {mxcStatus.PreferredBackend} active"
                        : $"SDK v{mxcStatus.SdkVersion} • {mxcStatus.PreferredBackend} actif")
                    : (isEn
                        ? $"SDK v{mxcStatus.SdkVersion} ready ({(mxcStatus.IsSupported ? mxcStatus.PreferredBackend : "standby")})"
                        : $"SDK v{mxcStatus.SdkVersion} prêt ({(mxcStatus.IsSupported ? mxcStatus.PreferredBackend : "en attente")})");
            }

            // 2. Fetch Filtered Records
            string? demoFilter = (CmbFilterDemo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            string? siliconFilter = (CmbFilterSilicon?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool anomaliesOnly = ChkAnomaliesOnly?.IsChecked == true;
            bool mxcOnly = ChkMxcOnly?.IsChecked == true;

            var records = await _telemetry.GetRecentRecordsAsync(
                limit: 200,
                demoFilter: demoFilter,
                siliconFilter: siliconFilter,
                anomaliesOnly: anomaliesOnly,
                mxcOnly: mxcOnly
            );

            GridAuditLog.ItemsSource = records;
        }
        catch { }
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        RefreshData();
    }

    private void RefreshMxcStatusPill(bool forceRefresh = false)
    {
        if (TxtHardwareMxc == null) return;
        bool isEn = _localizer?.CurrentLanguage == "en";
        var status = MxcSandboxService.Instance.GetHostStatus(forceRefresh);

        if (status.IsSupported)
        {
            TxtHardwareMxc.Text = $"🛡️ MXC v{status.SdkVersion} • {status.PreferredBackend}";
            if (BadgeMxcStatus != null)
            {
                BadgeMxcStatus.ToolTip = isEn
                    ? $"Microsoft Execution Containers Ready\nSDK: v{status.SdkVersion} | Native: {status.NativeVersion}\nBackends: {string.Join(", ", status.AvailableBackends)}\nHost CLI tools: {(status.HostToolsInstalled ? status.HostToolsPath : "Not installed (SDK in-process active)")}"
                    : $"Microsoft Execution Containers opérationnel\nSDK : v{status.SdkVersion} | Natif : {status.NativeVersion}\nBackends : {string.Join(", ", status.AvailableBackends)}\nOutils CLI hôte : {(status.HostToolsInstalled ? status.HostToolsPath : "Non installés (SDK in-process actif)")}";
            }
        }
        else
        {
            TxtHardwareMxc.Text = isEn
                ? $"🛡️ MXC v{status.SdkVersion} • Host Prep Needed"
                : $"🛡️ MXC v{status.SdkVersion} • Préparation hôte requise";
            if (BadgeMxcStatus != null)
            {
                BadgeMxcStatus.ToolTip = isEn
                    ? $"Microsoft Execution Containers SDK v{status.SdkVersion} integrated.\nStatus: {status.SupportReason}"
                    : $"SDK Microsoft Execution Containers v{status.SdkVersion} intégré.\nÉtat : {status.SupportReason}";
            }
        }
    }

    private async void BtnCheckMxcUpdate_Click(object sender, RoutedEventArgs e)
    {
        bool isEn = _localizer?.CurrentLanguage == "en";
        BtnCheckMxcUpdate.IsEnabled = false;
        BtnCheckMxcUpdate.Content = isEn ? "⏳ Checking MXC..." : "⏳ Vérification MXC...";

        try
        {
            RefreshMxcStatusPill(forceRefresh: true);
            var status = MxcSandboxService.Instance.GetHostStatus();
            var update = await MxcSandboxService.Instance.CheckForUpdatesAsync();

            string backendsText = status.AvailableBackends.Count > 0
                ? string.Join(", ", status.AvailableBackends)
                : (isEn ? "None detected" : "Aucun détecté");

            string details = isEn
                ? $"Microsoft Execution Containers (MXC) Diagnostics\n\n" +
                  $"• Installed .NET SDK: v{status.SdkVersion}\n" +
                  $"• Native Runtime (mxc_ffi): {status.NativeVersion}\n" +
                  $"• Policy Schema: {status.LatestSchemaVersion}\n" +
                  $"• Host Support: {(status.IsSupported ? "Supported ✅" : "Not ready ⚠️")}\n" +
                  $"• Backends: {backendsText}\n" +
                  $"• Host Tools (wxc-exec): {(status.HostToolsInstalled ? status.HostToolsPath : "Not detected in .local_tools/mxc")}\n\n" +
                  $"GitHub Update Check (microsoft/mxc):\n{update.Message}"
                : $"Diagnostic Microsoft Execution Containers (MXC)\n\n" +
                  $"• SDK .NET installé : v{status.SdkVersion}\n" +
                  $"• Runtime natif (mxc_ffi) : {status.NativeVersion}\n" +
                  $"• Schéma de politique : {status.LatestSchemaVersion}\n" +
                  $"• Support hôte : {(status.IsSupported ? "Opérationnel ✅" : "Préparation requise ⚠️")}\n" +
                  $"• Backends détectés : {backendsText}\n" +
                  $"• Binaires CLI (wxc-exec) : {(status.HostToolsInstalled ? status.HostToolsPath : "Absents de .local_tools/mxc (SDK in-process actif)")}\n\n" +
                  $"Vérification GitHub (microsoft/mxc) :\n{update.Message}";

            MessageBox.Show(
                details,
                isEn ? "MXC Sandbox Status & Updates" : "État & Mises à jour MXC",
                MessageBoxButton.OK,
                update.Success && !update.IsUpToDate ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        finally
        {
            BtnCheckMxcUpdate.IsEnabled = true;
            BtnCheckMxcUpdate.Content = isEn ? "🛡️ Check MXC" : "🛡️ Vérifier MXC";
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshMxcStatusPill(forceRefresh: true);
        RefreshData();
    }

    private async void BtnExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog
        {
            Title = _localizer.Get("Fleet_ExportCsvTitle"),
            FileName = $"telemetrie_flotte_ia_{DateTime.Now:yyyyMMdd_HHmmss}.csv",
            Filter = "Fichiers CSV (*.csv)|*.csv|Tous les fichiers (*.*)|*.*"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                await _telemetry.ExportToCsvAsync(sfd.FileName);
                MessageBox.Show(
                    string.Format(_localizer.Get("Fleet_ExportCsvSuccess"), sfd.FileName),
                    _localizer.Get("Fleet_ExportSuccessTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur lors de l'export CSV : {ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void BtnSimulateSiem_Click(object sender, RoutedEventArgs e)
    {
        BtnSimulateSiem.IsEnabled = false;
        BtnSimulateSiem.Content = "⏳ " + _localizer.Get("Fleet_SimulatingSync");

        bool ok = await _telemetry.SimulateSiemSyncAsync();

        BtnSimulateSiem.IsEnabled = true;
        BtnSimulateSiem.Content = "🌐 " + _localizer.Get("Fleet_BtnSimulateSiem");

        if (ok)
        {
            MessageBox.Show(
                _localizer.Get("Fleet_SiemSyncNotice"),
                _localizer.Get("Fleet_SiemSyncTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );
        }
    }

    private async void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            _localizer.Get("Fleet_ClearConfirmMsg"),
            _localizer.Get("Fleet_ClearConfirmTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question
        );

        if (res == MessageBoxResult.Yes)
        {
            await _telemetry.ClearAuditLogAsync();
            RefreshData();
        }
    }

    public void ApplyLocalization(LocalizationService localizer)
    {
        _localizer = localizer;

        LblFleetTitle.Text = _localizer.Get("Fleet_Title");
        LblFleetSub.Text = _localizer.Get("Fleet_Subtitle");
        LblDbStatus.Text = _localizer.Get("Fleet_DbStatus");

        LblKpiNpuAdoptionTitle.Text = _localizer.Get("Fleet_KpiNpuTitle");
        LblKpiAnomaliesTitle.Text = _localizer.Get("Fleet_KpiAnomaliesTitle");
        LblKpiEsgTitle.Text = _localizer.Get("Fleet_KpiEsgTitle");
        LblKpiTotalTitle.Text = _localizer.Get("Fleet_KpiTotalTitle");

        LblFilterDemo.Text = _localizer.Get("Fleet_FilterDemo");
        LblFilterSilicon.Text = _localizer.Get("Fleet_FilterSilicon");
        ChkAnomaliesOnly.Content = _localizer.Get("Fleet_ChkAnomaliesOnly");

        bool isEn = _localizer.CurrentLanguage == "en";
        if (LblKpiMxcTitle != null) LblKpiMxcTitle.Text = isEn ? "MXC ISOLATION" : "ISOLATION MXC";
        if (ChkMxcOnly != null) ChkMxcOnly.Content = isEn ? "🛡️ MXC only" : "🛡️ MXC uniquement";
        if (BtnCheckMxcUpdate != null) BtnCheckMxcUpdate.Content = isEn ? "🛡️ Check MXC" : "🛡️ Vérifier MXC";
        RefreshMxcStatusPill();
        if (CmbFilterDemo != null && CmbFilterDemo.Items.Count >= 9)
        {
            ((ComboBoxItem)CmbFilterDemo.Items[0]).Content = isEn ? "All Demos" : "Toutes les démos";
            ((ComboBoxItem)CmbFilterDemo.Items[1]).Content = isEn ? "🧹 Magic Eraser" : "🧹 Gomme Magique";
            ((ComboBoxItem)CmbFilterDemo.Items[2]).Content = isEn ? "🎨 3D Avatar Studio" : "🎨 Studio Avatar 3D";
            ((ComboBoxItem)CmbFilterDemo.Items[3]).Content = isEn ? "🎙️ Audio Whisper Studio" : "🎙️ Audio Studio Whisper";
            ((ComboBoxItem)CmbFilterDemo.Items[4]).Content = isEn ? "🏢 HVAC Operations" : "🏢 Opérations CVC";
            ((ComboBoxItem)CmbFilterDemo.Items[5]).Content = isEn ? "⚙️ RAG Engineering" : "⚙️ Ingénierie RAG";
            ((ComboBoxItem)CmbFilterDemo.Items[6]).Content = isEn ? "📋 Insurance Claims" : "📋 Assurance Sinistres";
            ((ComboBoxItem)CmbFilterDemo.Items[7]).Content = isEn ? "💼 Financial Services" : "💼 Services Financiers";
            ((ComboBoxItem)CmbFilterDemo.Items[8]).Content = isEn ? "🔋 Energy Benchmark" : "🔋 Benchmark Énergie";
        }
        if (CmbFilterSilicon != null && CmbFilterSilicon.Items.Count >= 4)
        {
            ((ComboBoxItem)CmbFilterSilicon.Items[0]).Content = isEn ? "All Chips" : "Toutes les puces";
            ((ComboBoxItem)CmbFilterSilicon.Items[1]).Content = isEn ? "⚡ NPU only" : "⚡ NPU uniquement";
            ((ComboBoxItem)CmbFilterSilicon.Items[2]).Content = isEn ? "🎮 GPU only" : "🎮 GPU uniquement";
            ((ComboBoxItem)CmbFilterSilicon.Items[3]).Content = isEn ? "💻 CPU only" : "💻 CPU uniquement";
        }

        BtnRefresh.Content = "🔄 " + _localizer.Get("Fleet_BtnRefresh");
        BtnExportCsv.Content = "📥 " + _localizer.Get("Fleet_BtnExportCsv");
        BtnExportCsvHeader.Content = "📥 " + _localizer.Get("Fleet_BtnExportCsv");
        BtnSimulateSiem.Content = "🌐 " + _localizer.Get("Fleet_BtnSimulateSiem");
        BtnClearLog.Content = "🗑️ " + _localizer.Get("Fleet_BtnClear");

        LblGovTitle.Text = _localizer.Get("Fleet_GovTitle");
        LblGovDesc.Text = _localizer.Get("Fleet_GovDesc");

        if (TxtDocHelp != null) TxtDocHelp.Text = _localizer.CurrentLanguage == "en" ? "Guide & Doc" : "Guide & Doc";
        if (BtnDocHelp != null) BtnDocHelp.ToolTip = _localizer.CurrentLanguage == "en" 
            ? "Demo Guide, Pitch & Architecture (FR / EN)" 
            : "Guide de démonstration, pitch & architecture (FR / EN)";
        if (TxtModelBadge != null)
        {
            TxtModelBadge.Text = _localizer.CurrentLanguage == "en"
                ? "Supervision: Multi-Model (Phi-4, YOLO, Whisper, LCM)"
                : "Supervision : Multi-Modèles (Phi-4, YOLO, Whisper, LCM)";
            if (BadgeModelContainer != null)
            {
                BadgeModelContainer.ToolTip = _localizer.CurrentLanguage == "en"
                    ? "Governance and auditability dashboard consolidating telemetry across all local AI models."
                    : "Tableau de bord de gouvernance et auditabilité consolidant la télémétrie de l'ensemble des modèles locaux.";
            }
        }
    }

    private void BtnDocHelp_Click(object sender, RoutedEventArgs e)
    {
        DocumentationWindow.ShowDocumentation(Window.GetWindow(this), "demo_telemetry", _localizer?.CurrentLanguage);
    }

    public void Dispose()
    {
        _telemetry.OnRecordAdded -= OnRecordAddedHandler;
    }
}
