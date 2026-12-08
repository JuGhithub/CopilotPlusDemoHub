using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CopilotPlusDemoHub.Core;
using Microsoft.Win32;

namespace CopilotPlusDemoHub.UI.Views;

public partial class AvatarStudioView : UserControl, IDisposable
{
    private readonly FoundryClient _foundryClient;
    private LocalizationService _localizer;
    private readonly HardwareTelemetryService _telemetryService = new();
    private readonly Func<string>? _getSelectedDevice;
    private readonly Func<string>? _getEffectiveDevice;
    private readonly Action<string>? _setSelectedDevice;
    private bool _isSyncingDevice = false;

    private string _currentSourcePath = string.Empty;
    private string _lastGeneratedPath = string.Empty;
    private int _currentSeed = 42;
    private Process? _avatarProcess;

    private Process? _daemonProcess;
    private StreamWriter? _daemonWriter;
    private StreamReader? _daemonReader;
    private string _daemonDevice = string.Empty;
    private readonly object _daemonLock = new();
    private volatile bool _isDisposed = false;

    private Process? _webcamProcess;
    private StreamWriter? _webcamWriter;
    private readonly object _webcamLock = new();
    private volatile bool _isWebcamActive = false;
    private volatile bool _autoGenerateAfterCapture = false;

    private static string FindRootFile(string relativePath)
    {
        string direct = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath);
        if (File.Exists(direct)) return direct;

        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 6 && dir != null; i++)
        {
            string candidate = System.IO.Path.Combine(dir, relativePath);
            if (File.Exists(candidate)) return candidate;
            dir = System.IO.Path.GetDirectoryName(dir);
        }

        string full = System.IO.Path.GetFullPath(relativePath);
        if (File.Exists(full)) return full;

        return direct;
    }

    private void WarmupDaemonAsync()
    {
        if (_isDisposed) return;
        string dev = GetSelectedDevice();
        _ = Task.Run(() =>
        {
            if (_isDisposed) return;
            EnsureDaemonRunning(dev);
        });
    }

    private void EnsureDaemonRunning(string targetDevice)
    {
        lock (_daemonLock)
        {
            if (_isDisposed) return;
            if (_daemonProcess != null && !_daemonProcess.HasExited &&
                string.Equals(_daemonDevice, targetDevice, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            KillDaemon();

            try
            {
                string scriptPath = FindRootFile("avatar_service.py");
                string workingDir = System.IO.Path.GetDirectoryName(scriptPath) ?? AppDomain.CurrentDomain.BaseDirectory;
                string args = $"\"{scriptPath}\" --action daemon --device {targetDevice}";

                var psi = new ProcessStartInfo
                {
                    FileName = PythonPathHelper.GetPythonExe(),
                    Arguments = args,
                    WorkingDirectory = workingDir,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                };

                _daemonProcess = Process.Start(psi);
                if (_daemonProcess != null)
                {
                    _daemonProcess.ErrorDataReceived += (_, _) => { };
                    _daemonProcess.BeginErrorReadLine();
                    _daemonWriter = _daemonProcess.StandardInput;
                    _daemonReader = _daemonProcess.StandardOutput;
                    _daemonDevice = targetDevice;

                    // Wait for ready JSON handshake (skipping any non-JSON diagnostic lines)
                    string? readyLine;
                    bool isReady = false;
                    while ((readyLine = _daemonReader.ReadLine()) != null)
                    {
                        string trimmed = readyLine.TrimStart();
                        if (!trimmed.StartsWith("{")) continue;
                        if (trimmed.Contains("\"ready\""))
                        {
                            isReady = true;
                        }
                        break;
                    }
                    if (!isReady)
                    {
                        KillDaemon();
                    }
                }
            }
            catch
            {
                KillDaemon();
            }
        }
    }

    private void KillDaemon()
    {
        lock (_daemonLock)
        {
            try
            {
                if (_daemonWriter != null)
                {
                    _daemonWriter.WriteLine("quit");
                    _daemonWriter.Flush();
                }
                if (_daemonProcess != null && !_daemonProcess.HasExited)
                {
                    _daemonProcess.Kill(entireProcessTree: true);
                    _daemonProcess.Dispose();
                }
            }
            catch { }
            finally
            {
                _daemonProcess = null;
                _daemonWriter = null;
                _daemonReader = null;
                _daemonDevice = string.Empty;
            }
        }
    }

    public AvatarStudioView(
        FoundryClient foundryClient,
        LocalizationService localizer,
        Func<string>? getSelectedDevice = null,
        Func<string>? getEffectiveDevice = null,
        Action<string>? setSelectedDevice = null)
    {
        InitializeComponent();
        _foundryClient = foundryClient;
        _localizer = localizer;
        _getSelectedDevice = getSelectedDevice;
        _getEffectiveDevice = getEffectiveDevice;
        _setSelectedDevice = setSelectedDevice;

        RefreshDeviceUI();

        // Default to sample man portrait
        string sampleMan = FindRootFile(System.IO.Path.Combine("Data", "Images", "portrait_homme.jpg"));
        LoadSourceImage(sampleMan);
        ApplyLocalization(_localizer);

        Loaded += (s, e) => WarmupDaemonAsync();
        Unloaded += (s, e) =>
        {
            StopWebcam(restorePreviousImage: false);
            KillDaemon();
        };
    }

    private void LoadSourceImage(string filePath)
    {
        if (!File.Exists(filePath)) return;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();

            ImgSource.Source = bitmap;
            _currentSourcePath = filePath;
            LblSourceInfo.Text = $"{System.IO.Path.GetFileName(filePath)} ({bitmap.PixelWidth} × {bitmap.PixelHeight})";
            TxtSourcePlaceholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Impossible de charger l'image : {ex.Message}", "Erreur Image", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SourceCard_DragOver(object sender, DragEventArgs e)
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

    private void SourceCard_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            string? img = files.FirstOrDefault(f =>
                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(img))
            {
                StopWebcam(restorePreviousImage: false);
                LoadSourceImage(img);
                if (RadGenderAuto != null) RadGenderAuto.IsChecked = true;
            }
        }
    }

    private void BtnImportImage_Click(object sender, RoutedEventArgs e)
    {
        StopWebcam(restorePreviousImage: true);
        var ofd = new OpenFileDialog
        {
            Title = _localizer.Get("Avatar_ImportDialogTitle"),
            Filter = "Images (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp|Tous les fichiers (*.*)|*.*"
        };

        if (ofd.ShowDialog() == true)
        {
            LoadSourceImage(ofd.FileName);
            if (RadGenderAuto != null) RadGenderAuto.IsChecked = true;
        }
    }

    private void BtnSampleMan_Click(object sender, RoutedEventArgs e)
    {
        StopWebcam(restorePreviousImage: false);
        string sample = FindRootFile(System.IO.Path.Combine("Data", "Images", "portrait_homme.jpg"));
        LoadSourceImage(sample);
        if (RadGenderMale != null) RadGenderMale.IsChecked = true;
    }

    private void BtnSampleWoman_Click(object sender, RoutedEventArgs e)
    {
        StopWebcam(restorePreviousImage: false);
        string sample = FindRootFile(System.IO.Path.Combine("Data", "Images", "portrait_femme.jpg"));
        LoadSourceImage(sample);
        if (RadGenderFemale != null) RadGenderFemale.IsChecked = true;
    }

    private void BtnWebcam_Click(object sender, RoutedEventArgs e)
    {
        if (_isWebcamActive)
        {
            StopWebcam(restorePreviousImage: true);
            return;
        }
        StartWebcamStream();
    }

    private void StartWebcamStream()
    {
        StopWebcam(restorePreviousImage: false);
        _isWebcamActive = true;
        _autoGenerateAfterCapture = false;

        bool isEn = _localizer?.CurrentLanguage == "en";
        BtnWebcam.Content = isEn ? "⏹ Stop Camera" : "⏹ Arrêter Caméra";
        LblSourceInfo.Text = isEn ? "Connecting to webcam..." : "Connexion à la webcam...";
        BadgeWebcamLive.Visibility = Visibility.Visible;
        OverlayWebcamControls.Visibility = Visibility.Visible;

        string scriptPath = FindRootFile("avatar_service.py");
        string workingDir = System.IO.Path.GetDirectoryName(scriptPath) ?? AppDomain.CurrentDomain.BaseDirectory;

        _ = Task.Run(() =>
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = PythonPathHelper.GetPythonExe(),
                    Arguments = $"\"{scriptPath}\" --action webcam_stream",
                    WorkingDirectory = workingDir,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                };

                Process? proc = Process.Start(psi);
                if (proc == null)
                {
                    Dispatcher.BeginInvoke(() => StopWebcam(restorePreviousImage: true));
                    return;
                }

                lock (_webcamLock)
                {
                    _webcamProcess = proc;
                    _webcamWriter = proc.StandardInput;
                }

                proc.ErrorDataReceived += (_, _) => { };
                proc.BeginErrorReadLine();

                string? line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    if (!_isWebcamActive) break;
                    string trimmed = line.TrimStart();
                    if (!trimmed.StartsWith("{")) continue;

                    try
                    {
                        using var doc = JsonDocument.Parse(trimmed);
                        var root = doc.RootElement;
                        string type = root.TryGetProperty("type", out var tp) ? tp.GetString() ?? "" : "";

                        if (type == "webcam_ready")
                        {
                            int w = root.TryGetProperty("width", out var wp) ? wp.GetInt32() : 0;
                            int h = root.TryGetProperty("height", out var hp) ? hp.GetInt32() : 0;
                            Dispatcher.BeginInvoke(() =>
                            {
                                LblSourceInfo.Text = isEn
                                    ? $"Live webcam ({w} × {h}) • Smile and click Capture!"
                                    : $"Webcam en direct ({w} × {h}) • Souriez et cliquez sur Capturer !";
                            });
                        }
                        else if (type == "frame")
                        {
                            string b64 = root.GetProperty("jpeg_b64").GetString() ?? "";
                            if (string.IsNullOrEmpty(b64)) continue;
                            byte[] bytes = Convert.FromBase64String(b64);
                            var bmp = new BitmapImage();
                            using (var ms = new MemoryStream(bytes))
                            {
                                bmp.BeginInit();
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.StreamSource = ms;
                                bmp.EndInit();
                            }
                            bmp.Freeze();
                            Dispatcher.BeginInvoke(() =>
                            {
                                if (_isWebcamActive)
                                {
                                    ImgSource.Source = bmp;
                                    TxtSourcePlaceholder.Visibility = Visibility.Collapsed;
                                }
                            });
                        }
                        else if (type == "captured")
                        {
                            string capturedPath = root.GetProperty("path").GetString() ?? "";
                            bool triggerCartoon = _autoGenerateAfterCapture;
                            Dispatcher.BeginInvoke(async () =>
                            {
                                StopWebcam(restorePreviousImage: false);
                                if (!string.IsNullOrEmpty(capturedPath) && File.Exists(capturedPath))
                                {
                                    LoadSourceImage(capturedPath);
                                    if (RadGenderAuto != null) RadGenderAuto.IsChecked = true;
                                    if (triggerCartoon)
                                    {
                                        _currentSeed = 42;
                                        await RunGenerationAsync(_currentSeed);
                                    }
                                }
                            });
                            break;
                        }
                        else if (type == "error")
                        {
                            string msg = root.TryGetProperty("message", out var mp) ? mp.GetString() ?? "" : "";
                            Dispatcher.BeginInvoke(() =>
                            {
                                StopWebcam(restorePreviousImage: true);
                                string fallbackText = isEn
                                    ? $"{msg}\n\nYou can still import a photo via 'Import Photo' or drag & drop."
                                    : $"{msg}\n\nVous pouvez toujours importer une photo via « Importer une Photo » ou par glisser-déposer.";
                                MessageBox.Show(fallbackText, _localizer?.Get("Avatar_WebcamTitle") ?? "Webcam", MessageBoxButton.OK, MessageBoxImage.Information);
                            });
                            break;
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    StopWebcam(restorePreviousImage: true);
                    MessageBox.Show($"Erreur webcam : {ex.Message}", _localizer?.Get("Avatar_WebcamTitle") ?? "Webcam", MessageBoxButton.OK, MessageBoxImage.Warning);
                });
            }
            finally
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (_isWebcamActive) StopWebcam(restorePreviousImage: true);
                });
            }
        });
    }

    private void RequestWebcamCapture(bool autoRunCartoon)
    {
        if (!_isWebcamActive) return;
        _autoGenerateAfterCapture = autoRunCartoon;
        string outDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "Images", "outputs");
        Directory.CreateDirectory(outDir);
        string capPath = System.IO.Path.Combine(outDir, $"webcam_portrait_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");

        lock (_webcamLock)
        {
            try
            {
                if (_webcamWriter != null && _webcamProcess != null && !_webcamProcess.HasExited)
                {
                    _webcamWriter.WriteLine($"capture:{capPath}");
                    _webcamWriter.Flush();
                }
            }
            catch
            {
                StopWebcam(restorePreviousImage: true);
            }
        }
    }

    private void BtnWebcamSnap_Click(object sender, RoutedEventArgs e)
    {
        RequestWebcamCapture(autoRunCartoon: false);
    }

    private void BtnWebcamSnapAndCartoon_Click(object sender, RoutedEventArgs e)
    {
        RequestWebcamCapture(autoRunCartoon: true);
    }

    private void BtnWebcamCancel_Click(object sender, RoutedEventArgs e)
    {
        StopWebcam(restorePreviousImage: true);
    }

    private void StopWebcam(bool restorePreviousImage)
    {
        bool wasActive = _isWebcamActive;
        _isWebcamActive = false;

        lock (_webcamLock)
        {
            try
            {
                if (_webcamWriter != null)
                {
                    _webcamWriter.WriteLine("quit");
                    _webcamWriter.Flush();
                }
                if (_webcamProcess != null && !_webcamProcess.HasExited)
                {
                    if (!_webcamProcess.WaitForExit(350))
                    {
                        _webcamProcess.Kill(entireProcessTree: true);
                    }
                    _webcamProcess.Dispose();
                }
            }
            catch { }
            finally
            {
                _webcamProcess = null;
                _webcamWriter = null;
            }
        }

        if (Dispatcher.CheckAccess())
        {
            if (BadgeWebcamLive != null) BadgeWebcamLive.Visibility = Visibility.Collapsed;
            if (OverlayWebcamControls != null) OverlayWebcamControls.Visibility = Visibility.Collapsed;
            if (BtnWebcam != null && _localizer != null) BtnWebcam.Content = _localizer.Get("Avatar_BtnWebcam");
            if (wasActive && restorePreviousImage && !string.IsNullOrEmpty(_currentSourcePath) && File.Exists(_currentSourcePath))
            {
                LoadSourceImage(_currentSourcePath);
            }
        }
    }

    private void SliderStrength_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LblStrengthVal != null)
        {
            LblStrengthVal.Text = $"{(int)Math.Round(SliderStrength.Value * 100)}%";
        }
    }

    public void RefreshDeviceUI()
    {
        if (_isSyncingDevice) return;
        _isSyncingDevice = true;
        try
        {
            string eff = _getEffectiveDevice?.Invoke() ?? "GPU";
            if (eff.Equals("CPU", StringComparison.OrdinalIgnoreCase))
            {
                if (RadDeviceCpu != null && RadDeviceCpu.IsChecked != true) RadDeviceCpu.IsChecked = true;
            }
            else
            {
                // GPU Intel Arc est le silicium recommandé pour la diffusion LoRA Cartoon 3D (~0.87s)
                if (RadDeviceGpu != null && RadDeviceGpu.IsChecked != true) RadDeviceGpu.IsChecked = true;
            }
            UpdateDeviceUi();
        }
        finally
        {
            _isSyncingDevice = false;
        }

        if (IsLoaded && !string.Equals(_daemonDevice, GetSelectedDevice(), StringComparison.OrdinalIgnoreCase))
        {
            KillDaemon();
            WarmupDaemonAsync();
        }
    }

    private void Device_Checked(object sender, RoutedEventArgs e)
    {
        if (_isSyncingDevice) return;
        string dev = GetSelectedDevice();
        _setSelectedDevice?.Invoke(dev);
        UpdateDeviceUi();
        if (IsLoaded)
        {
            KillDaemon();
            WarmupDaemonAsync();
        }
    }

    private string GetSelectedDevice()
    {
        if (RadDeviceCpu?.IsChecked == true) return "CPU";
        return "GPU";
    }

    private void UpdateDeviceUi()
    {
        if (BtnGenerateAvatar == null) return;
        string dev = GetSelectedDevice();
        bool isEn = _localizer?.CurrentLanguage == "en";

        if (dev == "CPU")
        {
            BtnGenerateAvatar.Content = isEn
                ? "✨ Transform to Cartoon 3D (💻 Host CPU)"
                : "✨ Transformer en Cartoon 3D (💻 CPU Hôte)";
            BtnGenerateAvatar.ToolTip = isEn
                ? "Run Cartoon 3D LoRA diffusion on Host CPU (~25s comparison mode)"
                : "Lancer la diffusion LoRA Cartoon 3D sur CPU hôte (~25 s, mode comparatif)";
            if (LblResultCardTitle != null)
            {
                LblResultCardTitle.Text = isEn
                    ? "🎬 GENERATED CARTOON 3D AVATAR (HOST CPU)"
                    : "🎬 AVATAR CARTOON 3D GÉNÉRÉ (CPU HÔTE)";
            }
        }
        else
        {
            BtnGenerateAvatar.Content = isEn
                ? $"✨ Transform to Cartoon 3D (🎮 {SiliconDetector.GpuName})"
                : $"✨ Transformer en Cartoon 3D (🎮 {SiliconDetector.GpuName})";
            BtnGenerateAvatar.ToolTip = isEn
                ? $"Run ultra-fast Cartoon 3D LoRA diffusion on {SiliconDetector.GpuName} (~0.9s)"
                : $"Lancer la diffusion LoRA Cartoon 3D ultra-rapide sur {SiliconDetector.GpuName} (~0,9 s)";
            if (LblResultCardTitle != null)
            {
                LblResultCardTitle.Text = isEn
                    ? $"🎬 GENERATED CARTOON 3D AVATAR ({SiliconDetector.GpuName.ToUpperInvariant()})"
                    : $"🎬 AVATAR CARTOON 3D GÉNÉRÉ ({SiliconDetector.GpuName.ToUpperInvariant()})";
            }
        }
    }

    private string GetSelectedGender()
    {
        if (RadGenderMale?.IsChecked == true) return "male";
        if (RadGenderFemale?.IsChecked == true) return "female";
        return "auto";
    }

    private async void BtnGenerateAvatar_Click(object sender, RoutedEventArgs e)
    {
        if (_isWebcamActive)
        {
            RequestWebcamCapture(autoRunCartoon: true);
            return;
        }
        _currentSeed = 42;
        await RunGenerationAsync(_currentSeed);
    }

    private async void BtnVariation_Click(object sender, RoutedEventArgs e)
    {
        _currentSeed = Random.Shared.Next(100, 99999);
        await RunGenerationAsync(_currentSeed);
    }

    private async Task RunGenerationAsync(int seed)
    {
        if (string.IsNullOrWhiteSpace(_currentSourcePath) || !File.Exists(_currentSourcePath))
        {
            MessageBox.Show(_localizer.Get("Avatar_ImageRequired"), _localizer.Get("Avatar_ImageRequiredTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string device = GetSelectedDevice();
        string gender = GetSelectedGender();
        double strength = SliderStrength.Value;
        string scriptPath = FindRootFile("avatar_service.py");
        string workingDir = System.IO.Path.GetDirectoryName(scriptPath) ?? AppDomain.CurrentDomain.BaseDirectory;

        string outDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "Images", "outputs");
        Directory.CreateDirectory(outDir);
        string outPath = System.IO.Path.Combine(outDir, $"cartoon3d_{DateTime.Now:yyyyMMdd_HHmmss}_{device}_{gender}_s{seed}.jpg");

        // UI State: In-Progress
        BtnGenerateAvatar.IsEnabled = false;
        BtnVariation.IsEnabled = false;
        BtnImportImage.IsEnabled = false;
        BtnSampleMan.IsEnabled = false;
        BtnSampleWoman.IsEnabled = false;
        OverlayGenerating.Visibility = Visibility.Visible;
        PanelResultPlaceholder.Visibility = Visibility.Collapsed;

        string devLabel = device == "CPU" ? "CPU" : SiliconDetector.GpuName;
        LblResultStatus.Text = string.Format(_localizer.Get("Avatar_StatusInferring"), devLabel);
        LblGeneratingStatus.Text = string.Format(_localizer.Get("Avatar_StatusInferring"), devLabel);
        BadgeSpeed.Visibility = Visibility.Collapsed;
        BadgeWatts.Visibility = Visibility.Collapsed;

        int inferTimeMs = 0;
        string completedDevice = device;
        string finalOutput = string.Empty;
        string lastError = string.Empty;

        await Task.Run(() =>
        {
            // 1. Try persistent warm daemon first (~0.87s on GPU!)
            try
            {
                EnsureDaemonRunning(device);
                if (_daemonProcess != null && !_daemonProcess.HasExited && _daemonWriter != null && _daemonReader != null)
                {
                    lock (_daemonLock)
                    {
                        var reqObj = new
                        {
                            image = _currentSourcePath,
                            output = outPath,
                            gender = gender,
                            strength = Math.Round(strength, 2),
                            steps = 6,
                            guidance = 1.8,
                            seed = seed,
                            device = device
                        };
                        _daemonWriter.WriteLine(JsonSerializer.Serialize(reqObj));
                        _daemonWriter.Flush();

                        string? respLine;
                        while ((respLine = _daemonReader.ReadLine()) != null)
                        {
                            string trimmed = respLine.TrimStart();
                            if (!trimmed.StartsWith("{")) continue;
                            using var doc = JsonDocument.Parse(trimmed);
                            var root = doc.RootElement;
                            string type = root.TryGetProperty("type", out var tp) ? tp.GetString() ?? "" : "";
                            if (type == "complete")
                            {
                                finalOutput = root.GetProperty("output").GetString() ?? outPath;
                                inferTimeMs = root.GetProperty("infer_time_ms").GetInt32();
                                if (root.TryGetProperty("device", out var dProp))
                                {
                                    completedDevice = dProp.GetString() ?? device;
                                }
                                return;
                            }
                            else if (type == "error")
                            {
                                lastError = root.GetProperty("message").GetString() ?? "Erreur d'inférence";
                                return;
                            }
                        }
                    }
                }
            }
            catch
            {
                KillDaemon();
            }

            // 2. Fallback to one-shot process if daemon failed
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = PythonPathHelper.GetPythonExe(),
                    Arguments = $"\"{scriptPath}\" --image \"{_currentSourcePath}\" --output \"{outPath}\" --style cartoon --gender {gender} --strength {strength.ToString("F2", CultureInfo.InvariantCulture)} --steps 6 --guidance 1.8 --seed {seed} --device {device}",
                    WorkingDirectory = workingDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };

                _avatarProcess = Process.Start(psi);
                if (_avatarProcess != null)
                {
                    var errTask = _avatarProcess.StandardError.ReadToEndAsync();
                    string? line;
                    while ((line = _avatarProcess.StandardOutput.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        try
                        {
                            using var doc = JsonDocument.Parse(line);
                            var root = doc.RootElement;
                            if (root.TryGetProperty("type", out var typeProp))
                            {
                                string type = typeProp.GetString() ?? "";
                                if (type == "complete")
                                {
                                    finalOutput = root.GetProperty("output").GetString() ?? outPath;
                                    inferTimeMs = root.GetProperty("infer_time_ms").GetInt32();
                                    if (root.TryGetProperty("device", out var dProp))
                                    {
                                        completedDevice = dProp.GetString() ?? device;
                                    }
                                }
                                else if (type == "error")
                                {
                                    lastError = root.GetProperty("message").GetString() ?? "Erreur d'inférence";
                                }
                            }
                        }
                        catch { }
                    }

                    string stderr = errTask.GetAwaiter().GetResult();
                    _avatarProcess.WaitForExit();
                    if (_avatarProcess.ExitCode != 0 && string.IsNullOrEmpty(finalOutput))
                    {
                        lastError = !string.IsNullOrWhiteSpace(stderr)
                            ? stderr.Trim()
                            : (string.IsNullOrWhiteSpace(lastError) ? $"Code d'erreur {_avatarProcess.ExitCode}" : lastError);
                    }
                }
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
            finally
            {
                try { _avatarProcess?.Dispose(); } catch { }
                _avatarProcess = null;
            }
        });

        // UI State: Complete
        OverlayGenerating.Visibility = Visibility.Collapsed;
        BtnGenerateAvatar.IsEnabled = true;
        BtnVariation.IsEnabled = true;
        BtnImportImage.IsEnabled = true;
        BtnSampleMan.IsEnabled = true;
        BtnSampleWoman.IsEnabled = true;

        if (!string.IsNullOrEmpty(finalOutput) && File.Exists(finalOutput))
        {
            _lastGeneratedPath = finalOutput;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(finalOutput, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                ImgResult.Source = bitmap;
                BtnSaveAvatar.IsEnabled = true;

                double sec = Math.Round(inferTimeMs / 1000.0, 2);
                TxtInferTime.Text = $"⚡ {sec} s";
                BadgeSpeed.Visibility = Visibility.Visible;

                double liveWatts = 0;
                try
                {
                    var snap = _telemetryService.GetCurrentSnapshot();
                    if (snap != null && snap.DischargeRateWatts > 1.0)
                    {
                        liveWatts = snap.DischargeRateWatts;
                    }
                }
                catch { }

                if (liveWatts > 0)
                {
                    TxtWatts.Text = $"🔋 {liveWatts:F1} W";
                    BadgeWatts.Visibility = Visibility.Visible;
                }
                else
                {
                    TxtWatts.Text = completedDevice.Equals("CPU", StringComparison.OrdinalIgnoreCase) ? "💻 CPU" : "🎮 GPU Arc";
                    BadgeWatts.Visibility = Visibility.Visible;
                }

                string targetName = completedDevice.Equals("CPU", StringComparison.OrdinalIgnoreCase)
                    ? "CPU"
                    : SiliconDetector.GpuName;
                LblResultStatus.Text = string.Format(_localizer.Get("Avatar_StatusSuccess"), sec, targetName);

                _ = EnterpriseTelemetryService.Instance.RecordInferenceAsync(
                    demoName: "Avatar Studio Cartoon 3D",
                    requestedSilicon: device,
                    effectiveSilicon: completedDevice,
                    siliconDeviceName: targetName,
                    latencyMs: inferTimeMs,
                    customPowerWatts: liveWatts > 0 ? liveWatts : null
                );
            }
            catch (Exception ex)
            {
                LblResultStatus.Text = $"Erreur d'affichage : {ex.Message}";
            }
        }
        else
        {
            LblResultStatus.Text = $"⚠️ Échec de la génération : {lastError}";
            MessageBox.Show($"Erreur lors de la génération de l'avatar : {lastError}", "Erreur IA", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnSaveAvatar_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_lastGeneratedPath) || !File.Exists(_lastGeneratedPath)) return;

        var sfd = new SaveFileDialog
        {
            Title = _localizer.Get("Avatar_SaveDialogTitle"),
            FileName = $"avatar_cartoon3d_{DateTime.Now:yyyyMMdd_HHmmss}.jpg",
            Filter = "Image JPEG (*.jpg)|*.jpg|Image PNG (*.png)|*.png"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                File.Copy(_lastGeneratedPath, sfd.FileName, overwrite: true);
                MessageBox.Show(_localizer.Get("Avatar_SaveSuccess"), _localizer.Get("Avatar_SaveTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur lors de la sauvegarde : {ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public void ApplyLocalization(LocalizationService localizer)
    {
        if (localizer == null) return;
        _localizer = localizer;
        bool isEn = _localizer.CurrentLanguage == "en";

        LblAvatarTitle.Text = _localizer.Get("Avatar_Title");
        LblAvatarSub.Text = _localizer.Get("Avatar_Subtitle");
        if (TxtModelBadge != null)
        {
            TxtModelBadge.Text = isEn
                ? "Model: LCM DreamShaper + Cartoon 3D LoRA (GPU)"
                : "Modèle : LCM DreamShaper + LoRA Cartoon 3D (GPU)";
            if (BadgeModelContainer != null)
            {
                BadgeModelContainer.ToolTip = isEn
                    ? "Local Image-to-Image Latent Consistency diffusion with Cartoon 3D LoRA adapter accelerated on Intel Arc GPU (~0.9s)."
                    : "Diffusion Image-to-Image locale LCM avec adaptateur LoRA Cartoon 3D accéléré sur GPU Intel Arc (~0,9 s).";
            }
        }

        BtnImportImage.Content = _localizer.Get("Avatar_BtnImportImage");
        BtnSampleMan.Content = _localizer.Get("Avatar_BtnSampleMan");
        BtnSampleWoman.Content = _localizer.Get("Avatar_BtnSampleWoman");
        BtnWebcam.Content = _localizer.Get("Avatar_BtnWebcam");
        LblAvatarAcceleratorLabel.Text = _localizer.Get("Avatar_LabelAccelerator");
        LblSourceCardTitle.Text = _localizer.Get("Avatar_CardSource");
        TxtSourcePlaceholder.Text = _localizer.Get("Avatar_SourcePlaceholder");
        BtnSaveAvatar.Content = _localizer.Get("Avatar_BtnExport");
        LblGeneratingSub.Text = _localizer.Get("Avatar_GeneratingSub");
        LblPlaceholderTitle.Text = _localizer.Get("Avatar_PlaceholderTitle");
        LblPlaceholderSub.Text = _localizer.Get("Avatar_PlaceholderSub");
        LblTechTitle.Text = _localizer.Get("Avatar_TechTitle");
        LblTechDesc.Text = _localizer.Get("Avatar_TechDesc");

        if (LblCartoonSignature != null)
        {
            LblCartoonSignature.Text = isEn
                ? "Signature effect: High-Fidelity Cartoon 3D Filter (LoRA)"
                : "Effet unique : Filtre Cartoon 3D Haute Fidélité (LoRA)";
        }
        if (LblBannerInfo != null)
        {
            LblBannerInfo.Text = isEn
                ? "Local Cartoon 3D Filter via Latent Diffusion + 3D LoRA • 100% on-device, zero cloud upload"
                : "Filtre Cartoon 3D par Diffusion Latente + LoRA 3D • 100 % local, aucune photo envoyée dans le cloud";
        }
        if (BtnVariation != null)
        {
            BtnVariation.Content = isEn ? "🎲 New Variation" : "🎲 Autre variation";
            BtnVariation.ToolTip = isEn
                ? "Generate a fresh Cartoon 3D variation (new seed) in ~0.9s"
                : "Générer une nouvelle variation Cartoon 3D (autre seed) en ~0,9 s";
        }
        if (RadDeviceGpu != null)
        {
            RadDeviceGpu.Content = isEn ? "🎮 Intel Arc GPU (~0.9 s)" : "🎮 GPU Intel Arc (~0.9 s)";
        }
        if (RadDeviceCpu != null)
        {
            RadDeviceCpu.Content = isEn ? "💻 Host CPU (~25 s)" : "💻 CPU (~25 s)";
        }

        if (string.IsNullOrWhiteSpace(LblResultStatus.Text) ||
            LblResultStatus.Text.StartsWith("Prêt") ||
            LblResultStatus.Text.StartsWith("Ready"))
        {
            LblResultStatus.Text = _localizer.Get("Avatar_StatusReady");
        }

        if (LblAvatarGenderLabel != null)
        {
            LblAvatarGenderLabel.Text = isEn ? "SUBJECT :" : "SUJET :";
        }
        if (RadGenderAuto != null)
        {
            RadGenderAuto.Content = "🤖 Auto";
            RadGenderAuto.ToolTip = isEn
                ? "Smart automatic subject detection & facial likeness preservation"
                : "Détection automatique intelligente du sujet et préservation des traits";
        }
        if (RadGenderMale != null)
        {
            RadGenderMale.Content = isEn ? "👨 Man" : "👨 Homme";
            RadGenderMale.ToolTip = isEn
                ? "Preserve masculine facial features and light stubble"
                : "Préserve fidèlement les traits masculins et la barbe légère";
        }
        if (RadGenderFemale != null)
        {
            RadGenderFemale.Content = isEn ? "👩 Woman" : "👩 Femme";
            RadGenderFemale.ToolTip = isEn
                ? "Preserve feminine facial features, eyes and hair"
                : "Préserve fidèlement les traits féminins, le regard et la chevelure";
        }
        if (LblAvatarIntensityLabel != null)
        {
            LblAvatarIntensityLabel.Text = isEn ? "CARTOON 3D INTENSITY :" : "INTENSITÉ CARTOON 3D :";
            LblAvatarIntensityLabel.ToolTip = isEn
                ? "55% = Ideal balance between photo likeness and authentic Cartoon 3D look"
                : "55% = Équilibre idéal entre ressemblance photo et style Cartoon 3D prononcé";
        }
        if (TxtDocHelp != null) TxtDocHelp.Text = "Guide & Doc";
        if (BtnDocHelp != null) BtnDocHelp.ToolTip = isEn
            ? "Demo Guide, Pitch & Architecture (FR / EN)"
            : "Guide de démonstration, pitch & architecture (FR / EN)";
        if (TxtWebcamLive != null) TxtWebcamLive.Text = isEn ? "● LIVE WEBCAM" : "● WEBCAM EN DIRECT";
        if (BtnWebcamSnap != null) BtnWebcamSnap.Content = isEn ? "📸 Capture" : "📸 Capturer";
        if (BtnWebcamSnapAndCartoon != null) BtnWebcamSnapAndCartoon.Content = isEn ? "✨ Capture & Cartoon 3D" : "✨ Capturer & Cartoon 3D";
        if (BtnWebcamCancel != null) BtnWebcamCancel.Content = isEn ? "✕ Cancel" : "✕ Annuler";
        if (_isWebcamActive && BtnWebcam != null) BtnWebcam.Content = isEn ? "⏹ Stop Camera" : "⏹ Arrêter Caméra";

        UpdateDeviceUi();
    }

    public void Dispose()
    {
        _isDisposed = true;
        StopWebcam(restorePreviousImage: false);
        KillDaemon();
        try
        {
            if (_avatarProcess != null && !_avatarProcess.HasExited)
            {
                _avatarProcess.Kill(entireProcessTree: true);
            }
        }
        catch { }
        finally
        {
            try { _avatarProcess?.Dispose(); } catch { }
            _avatarProcess = null;
        }

        _telemetryService.Dispose();
    }

    private void BtnDocHelp_Click(object sender, RoutedEventArgs e)
    {
        DocumentationWindow.ShowDocumentation(Window.GetWindow(this), "demo_avatar", _localizer?.CurrentLanguage);
    }
}
