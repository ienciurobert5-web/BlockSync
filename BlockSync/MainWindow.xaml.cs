
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Button = System.Windows.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using System.Windows.Threading;
using BlockSync.Detection;
using BlockSync.Models;
using BlockSync.Providers;
using BlockSync.Services;
using System.Runtime.InteropServices;

namespace BlockSync
{
    public partial class MainWindow : Window
    {
        private readonly ModrinthProvider modrinthProvider = new();
        private readonly ProcessDetector processDetector = new();
        private readonly ModInstaller modInstaller = new();
        private readonly ManifestReader manifestReader = new();
        private readonly SyncComparisonService syncComparisonService = new();
        private readonly ModStagingService modStagingService = new();
        private readonly ModApplyService modApplyService = new();

        private BlockSyncManifest? pendingManifest;
        private SyncComparisonResult? pendingComparison;
        private MinecraftInstance? pendingInstance;
        private MinecraftInstance? instanceToLaunch;
        private CompletionWindow? completionWindow;
        private ModStagingResult? pendingStaging;
        private bool applyWhenMinecraftCloses;
        private bool applyInProgress;

        private readonly ObservableCollection<ModrinthProject> searchResults = new();
        private readonly ObservableCollection<MinecraftInstance> instances = new();

        private readonly DispatcherTimer detectionTimer = new();
        private readonly TcpBridgeService tcpBridgeService = new();
        private readonly TrayIconService trayIconService;

        private ModrinthProject? selectedProject;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);


        private void LaunchOriginalLauncher()
        {
            if (instanceToLaunch == null)
            {
                StatusText.Text = "No Minecraft instance selected for launch.";
                return;
            }

            try
            {
                var launchers = processDetector.DetectLaunchers();

                foreach (var item in launchers)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"LAUNCHER: {item.Name} | PID: {item.ProcessId} | Running: {item.IsRunning}");
                }

                System.Diagnostics.Debug.WriteLine(
    $"INSTANCE LAUNCHER: {instanceToLaunch.Launcher}");

                var launcher = launchers.FirstOrDefault(x =>
                    x.Name == instanceToLaunch.Launcher);

                if (launcher == null)
                {
                    StatusText.Text = "Could not identify the original launcher.";
                    return;
                }

                if (launcher.IsRunning && launcher.ProcessId > 0)
                {
                    using var process =
                        System.Diagnostics.Process.GetProcessById(
                            launcher.ProcessId);

                    IntPtr handle = process.MainWindowHandle;

                    if (handle != IntPtr.Zero)
                    {
                        ShowWindow(handle, 9);
                        SetForegroundWindow(handle);

                        StatusText.Text =
                            $"{instanceToLaunch.Launcher} focused successfully.";

                        return;
                    }
                }

                if (instanceToLaunch.Launcher == "Modrinth App")
                {
                    string path = Path.Combine(
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.LocalApplicationData),
                        "Modrinth App",
                        "Modrinth App.exe");

                    if (File.Exists(path))
                    {
                        System.Diagnostics.Process.Start(path);
                        StatusText.Text = "Modrinth App opened.";
                        return;
                    }
                }

                StatusText.Text =
                    $"Could not open {instanceToLaunch.Launcher}.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Launch failed: " + ex.Message;
            }
        }
        private void ShowCompletionWindow()
        {
            completionWindow?.Close();

            completionWindow = new CompletionWindow(
    () => LaunchOriginalLauncher());

            completionWindow.Show();
        }

        public MainWindow()
        {
            System.Diagnostics.Debug.WriteLine(
    $"MAINWINDOW CONSTRUCTOR: {GetHashCode()}");
            InitializeComponent();


            trayIconService = new TrayIconService(this);

            tcpBridgeService.ServerAddressReceived += address =>
            {
                Dispatcher.Invoke(() =>
                {
                    StatusText.Text = $"Minecraft connected to: {address}";
                });
            };
            tcpBridgeService.MessageReceived += OnBridgeMessageReceived;

            System.Diagnostics.Debug.WriteLine(
    "ABOUT TO START TCP BRIDGE");

            try
            {
                tcpBridgeService.Start();
                StatusText.Text = "Ready — listening for BlockSync Companion.";
            }

            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "BRIDGE START ERROR:");
                System.Diagnostics.Debug.WriteLine(ex.ToString());

                StatusText.Text = "Communication bridge error: " + ex.Message;
            }
            System.Diagnostics.Debug.WriteLine(
    "TCP BRIDGE STARTED SUCCESSFULLY");

            SearchResultsList.ItemsSource = searchResults;
            InstanceBox.ItemsSource = instances;

            detectionTimer.Interval = TimeSpan.FromSeconds(3);
            detectionTimer.Tick += (_, _) => RefreshDetection();

            RefreshDetection();
            detectionTimer.Start();
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            await SearchModsAsync();
        }

        private async void SearchBox_PreviewKeyDown(
            object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await SearchModsAsync();
            }
        }

        private async Task SearchModsAsync()
        {
            if (!SearchButton.IsEnabled)
                return;

            string query = SearchBox.Text.Trim();

            string gameVersion =
                (VersionBox.SelectedItem as ComboBoxItem)?
                .Tag?.ToString() ?? "";

            string loader =
                (LoaderBox.SelectedItem as ComboBoxItem)?
                .Tag?.ToString() ?? "";

            SearchButton.IsEnabled = false;
            SearchButton.Content = "Searching...";
            StatusText.Text = "Contacting Modrinth...";

            searchResults.Clear();
            ClearSelectedMod();

            EmptyState.Visibility = Visibility.Visible;
            EmptyState.Text = "Loading mods...";

            try
            {
                var results = await modrinthProvider.SearchModsAsync(
                    query, gameVersion, loader, 30);

                foreach (var project in results)
                    searchResults.Add(project);

                if (results.Count == 0)
                {
                    EmptyState.Text = "No mods found.";
                    StatusText.Text = "No results found.";
                }
                else
                {
                    EmptyState.Visibility = Visibility.Collapsed;
                    StatusText.Text =
                        $"Showing {results.Count} Modrinth projects.";
                }
            }
            catch (Exception ex)
            {
                EmptyState.Text = "Could not retrieve Modrinth results.";
                StatusText.Text = "Search error: " + ex.Message;
            }
            finally
            {
                SearchButton.IsEnabled = true;
                SearchButton.Content = "Search";
            }
        }

        private async void SelectMod_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.Tag is not ModrinthProject project)
                return;

            string gameVersion =
                (VersionBox.SelectedItem as ComboBoxItem)?
                .Tag?.ToString() ?? "";

            string loader =
                (LoaderBox.SelectedItem as ComboBoxItem)?
                .Tag?.ToString() ?? "";

            if (string.IsNullOrWhiteSpace(gameVersion) ||
                string.IsNullOrWhiteSpace(loader))
            {
                StatusText.Text =
                    "Choose a specific Minecraft version and loader first.";

                return;
            }

            selectedProject = project;

            SelectedModText.Text = project.Title;
            AvailableVersionBox.ItemsSource = null;
            AvailableVersionBox.IsEnabled = false;
            InstallButton.IsEnabled = false;

            StatusText.Text = $"Loading versions for {project.Title}...";

            try
            {
                var versions = await modrinthProvider.GetVersionsAsync(
                    project.ProjectId, gameVersion, loader);

                AvailableVersionBox.ItemsSource = versions;

                if (versions.Count > 0)
                {
                    AvailableVersionBox.SelectedIndex = 0;
                    AvailableVersionBox.IsEnabled = true;
                    InstallButton.IsEnabled = true;

                    StatusText.Text =
                        $"{versions.Count} compatible versions found.";
                }
                else
                {
                    StatusText.Text =
                        "No compatible versions found for these filters.";
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = "Version lookup failed: " + ex.Message;
            }
        }

        private async void InstallButton_Click(
            object sender, RoutedEventArgs e)
        {
            if (selectedProject == null ||
                AvailableVersionBox.SelectedItem is not ModrinthVersion version)
            {
                StatusText.Text = "Select a mod version first.";
                return;
            }

            if (InstanceBox.SelectedItem is not MinecraftInstance instance)
            {
                StatusText.Text = "Select a Minecraft instance first.";
                return;
            }

            if (string.IsNullOrWhiteSpace(instance.GameDirectory) ||
                !Directory.Exists(instance.GameDirectory))
            {
                StatusText.Text = "The selected game directory is invalid.";
                return;
            }

            // Do not change files while this Minecraft instance is running.
            var runningInstances =
                processDetector.DetectMinecraftInstances();

            bool isRunning = runningInstances.Any(x =>
                !string.IsNullOrWhiteSpace(x.GameDirectory) &&
                string.Equals(
                    Path.GetFullPath(x.GameDirectory),
                    Path.GetFullPath(instance.GameDirectory),
                    StringComparison.OrdinalIgnoreCase));

            if (isRunning)
            {
                StatusText.Text =
                    "Close this Minecraft instance before installing mods.";
                return;
            }

            InstallButton.IsEnabled = false;
            SearchButton.IsEnabled = false;
            StatusText.Text = $"Installing {selectedProject.Title}...";

            try
            {
                string installedPath = await modInstaller.InstallAsync(
                    version, instance.GameDirectory);

                StatusText.Text =
                    $"Installed successfully: {Path.GetFileName(installedPath)}";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Installation failed: " + ex.Message;
            }
            finally
            {
                InstallButton.IsEnabled = true;
                SearchButton.IsEnabled = true;
            }
        }

        // First engine diagnostic: press Ctrl+Shift+M to choose a BlockHost manifest
        // and compare it with the selected Minecraft instance. This is read-only.
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.M &&
                Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                _ = CheckSyncAsync();
                return;
            }

            base.OnPreviewKeyDown(e);
        }

        private async Task CheckSyncAsync()
        {
            if (InstanceBox.SelectedItem is not MinecraftInstance instance)
            {
                StatusText.Text = "Select a Minecraft instance before checking synchronization.";
                MessageBox.Show(this,
                    "Select a Minecraft instance first.",
                    "BlockSync", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            OpenFileDialog dialog = new()
            {
                Title = "Select the BlockHost synchronization manifest",
                Filter = "BlockSync manifest (blocksync-manifest.json)|blocksync-manifest.json|JSON files (*.json)|*.json|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != true)
                return;

            SearchButton.IsEnabled = false;
            InstallButton.IsEnabled = false;
            StatusText.Text = "BlockSync is comparing mod files...";

            try
            {
                BlockSyncManifest manifest = await manifestReader.LoadAsync(dialog.FileName);
                SyncComparisonResult result = await syncComparisonService.CompareAsync(
                    manifest, instance.GameDirectory);

                string state = result.IsInSync
                    ? "Required client files match the server manifest."
                    : "The client does not yet match the server manifest.";

                string details = string.Join(Environment.NewLine,
                    result.Files
                        .Where(x => x.Status != SyncFileStatus.Matching)
                        .Take(20)
                        .Select(x => $"{x.Status}: {x.FileName}"));

                if (string.IsNullOrWhiteSpace(details))
                    details = "No missing, modified, or extra JAR files were found.";
                else if (result.Files.Count(x => x.Status != SyncFileStatus.Matching) > 20)
                    details += Environment.NewLine + "...and more. See the counts above.";

                string summary =
                    $"Server: {result.ServerName}\n" +
                    $"Minecraft: {result.MinecraftVersion}\n" +
                    $"Software: {result.Software}\n" +
                    $"Matching: {result.MatchingCount}\n" +
                    $"Missing: {result.MissingCount}\n" +
                    $"Modified: {result.ModifiedCount}\n" +
                    $"Extra: {result.ExtraCount}\n\n" +
                    state + "\n\n" + details +
                    "\n\nNo files were downloaded, changed, or deleted.";

                StatusText.Text = result.IsInSync
                    ? $"BlockSync check complete: {result.MatchingCount} matching mod(s)."
                    : $"BlockSync check: {result.MissingCount} missing, {result.ModifiedCount} modified, {result.ExtraCount} extra.";

                MessageBox.Show(this, summary, "BlockSync — Read-only comparison",
                    MessageBoxButton.OK,
                    result.IsInSync ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                StatusText.Text = "BlockSync check failed: " + ex.Message;
                MessageBox.Show(this, ex.Message, "BlockSync comparison failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SearchButton.IsEnabled = true;
                InstallButton.IsEnabled = selectedProject != null &&
                    AvailableVersionBox.SelectedItem is ModrinthVersion;
            }
        }

        private void ClearSelectedMod()
        {
            selectedProject = null;
            SelectedModText.Text = "Choose a mod below";
            AvailableVersionBox.ItemsSource = null;
            AvailableVersionBox.IsEnabled = false;
            InstallButton.IsEnabled = false;
        }


        private async void RefreshDetection()
        {
            try
            {
                var launchers = processDetector.DetectLaunchers();
                var detectedInstances =
                    processDetector.DetectMinecraftInstances();

                bool tlauncher = launchers.Any(x =>
                    x.Name == "TLauncher" && x.IsRunning);

                bool modrinth = launchers.Any(x =>
                    x.Name == "Modrinth App" && x.IsRunning);

                DetectionText.Text =
                    $"TLauncher: {(tlauncher ? "Running" : "Off")}  •  " +
                    $"Modrinth App: {(modrinth ? "Running" : "Off")}  •  " +
                    $"Minecraft: {detectedInstances.Count} instance(s)";

                foreach (var detected in detectedInstances)
                {
                    if (string.IsNullOrWhiteSpace(detected.GameDirectory))
                        continue;

                    bool alreadyAdded = instances.Any(x =>
                        string.Equals(
                            x.GameDirectory,
                            detected.GameDirectory,
                            StringComparison.OrdinalIgnoreCase));

                    if (!alreadyAdded)
                        instances.Add(detected);
                }

                if (InstanceBox.SelectedItem == null && instances.Count == 1)
                    InstanceBox.SelectedIndex = 0;

                // Apply staged mods after Minecraft has completely closed.
                if (applyWhenMinecraftCloses &&
                    !applyInProgress &&
                    pendingStaging != null &&
                    !detectedInstances.Any(x =>
                        string.Equals(
                            x.GameDirectory,
                            pendingStaging.GameDirectory,
                            StringComparison.OrdinalIgnoreCase)))
                {
                    applyInProgress = true;
                    applyWhenMinecraftCloses = false;

                    try
                    {
                        StatusText.Text = "Applying verified mods...";

                        var result = await modApplyService.ApplyAsync(
                            pendingManifest!,
                            pendingStaging,
                            gameDirectory => processDetector
                                .DetectMinecraftInstances()
                                .Any(x => string.Equals(
                                    x.GameDirectory,
                                    gameDirectory,
                                    StringComparison.OrdinalIgnoreCase)));

                        instanceToLaunch = pendingInstance;
                        ShowCompletionWindow();

                        StatusText.Text =
                            $"Successfully applied {result.AppliedFiles.Count} mods! " +
                            "You can now launch Minecraft.";


                        System.Diagnostics.Debug.WriteLine(
                            $"BlockSync applied {result.AppliedFiles.Count} mods. " +
                            $"Backup: {result.BackupDirectory}");

                        pendingStaging = null;
                        pendingComparison = null;
                        pendingManifest = null;
                        pendingInstance = null;
                    }
                    catch (Exception ex)
                    {
                        applyWhenMinecraftCloses = true;

                        StatusText.Text =
                            "Mod application failed: " + ex.Message;

                        System.Diagnostics.Debug.WriteLine(
                            $"BlockSync apply failed: {ex}");
                    }
                    finally
                    {
                        applyInProgress = false;
                    }
                }
            }
            catch (Exception ex)
            {
                DetectionText.Text = "Launcher detection unavailable.";

                System.Diagnostics.Debug.WriteLine(
                    $"Detection error: {ex}");
            }
        }


        protected override void OnClosed(EventArgs e)
        {
            detectionTimer.Stop();
            tcpBridgeService.Dispose();
            trayIconService.Dispose();
            base.OnClosed(e);
        }


        private void OnServerAddressReceived(string address)
        {
            System.Diagnostics.Debug.WriteLine(
    "🔥 TCP BRIDGE: Server address event received!");
            Dispatcher.Invoke(() =>
            {
                System.Diagnostics.Debug.WriteLine(
                    $"BlockSync received server address: {address}");
            });
        }



        private void OnBridgeMessageReceived(
            System.Text.Json.JsonElement message)
        {
            if (!message.TryGetProperty("type", out var typeElement))
                return;

            string? type = typeElement.GetString();

            // Minecraft approved synchronization.
            if (type == "sync_approved")
            {
                Dispatcher.InvokeAsync(async () =>
                {
                    await StageApprovedModsAsync();
                });

                return;
            }

            // Server manifest received.
            if (type != "manifest_received")
                return;

            if (!message.TryGetProperty("manifest", out var manifestElement))
                return;

            string? manifestJson = manifestElement.GetString();

            if (string.IsNullOrWhiteSpace(manifestJson))
                return;

            // Identify the exact Minecraft process.
            if (!message.TryGetProperty("processId", out var processIdElement) ||
                !processIdElement.TryGetInt32(out int processId))
            {
                StatusText.Dispatcher.Invoke(() =>
                {
                    StatusText.Text =
                        "Manifest received, but Minecraft process ID is missing or invalid.";
                });

                return;
            }

            Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    pendingManifest =
                        System.Text.Json.JsonSerializer.Deserialize<BlockSyncManifest>(
                            manifestJson);

                    if (pendingManifest == null)
                        throw new InvalidDataException(
                            "The received manifest is invalid.");

                    var detectedInstances =
                        processDetector.DetectMinecraftInstances();

                    pendingInstance = detectedInstances
                        .FirstOrDefault(x => x.ProcessId == processId &&
                            !string.IsNullOrWhiteSpace(x.GameDirectory));

                    if (pendingInstance == null)
                    {
                        StatusText.Text =
                            $"Manifest received, but Minecraft process {processId} was not detected.";

                        return;
                    }

                    StatusText.Text =
                        $"Comparing mods with {pendingManifest.ServerName}...";

                    pendingComparison =
                        await syncComparisonService.CompareAsync(
                            pendingManifest,
                            pendingInstance.GameDirectory);

                    StatusText.Text =
                        $"Sync check complete: {pendingComparison.MissingCount} missing, " +
                        $"{pendingComparison.ModifiedCount} modified, " +
                        $"{pendingComparison.ExtraCount} extra.";

                    await SendSyncRequiredAsync(pendingComparison);
                }
                catch (Exception ex)
                {
                    StatusText.Text =
                        "Automatic sync check failed: " + ex.Message;

                    System.Diagnostics.Debug.WriteLine(
                        $"Automatic sync check failed: {ex}");
                }
            });
        }


        private async Task StageApprovedModsAsync()
        {
            if (pendingManifest == null ||
                pendingComparison == null ||
                pendingInstance == null)
            {
                StatusText.Text =
                    "Cannot synchronize: required session information is missing.";
                return;
            }

            try
            {
                StatusText.Text = "Preparing approved mod downloads...";

                await SendStatusUpdateAsync(
    "Preparing approved mod downloads...");

                long lastReportedBytes = 0;
                string? lastReportedFile = null;

                var progress = new Progress<SyncDownloadProgress>(value =>
                {
                    StatusText.Text =
                        $"Downloading {value.FileName} " +
                        $"({value.CurrentFile}/{value.TotalFiles})";

                    if (value.FileName != lastReportedFile)
                    {
                        lastReportedFile = value.FileName;
                        lastReportedBytes = 0;
                    }

                    if (value.BytesReceived - lastReportedBytes >= 262144 ||
                        (value.TotalBytes.HasValue &&
                         value.BytesReceived >= value.TotalBytes.Value))
                    {
                        lastReportedBytes = value.BytesReceived;
                        _ = SendDownloadProgressAsync(value);
                    }
                });

                ModStagingResult result =
                    await modStagingService.StageApprovedAsync(
                        pendingManifest,
                        pendingComparison.Files,
                        pendingInstance.GameDirectory,
                        progress);

                // Remember the staged files for the apply stage.
                pendingStaging = result;
                applyWhenMinecraftCloses = true;

                await tcpBridgeService.SendMessageAsync(new
                {
                    type = "downloads_complete",
                    stagedCount = result.StagedFiles.Count
                });

                StatusText.Text =
                    $"Downloads verified and staged: {result.StagedFiles.Count} mods. " +
                    "Close Minecraft to apply them.";
                await SendStatusUpdateAsync(
    $"Downloads verified and staged: {result.StagedFiles.Count} mods. " +
    "Close Minecraft to apply them.");

            }
            catch (Exception ex)
            {
                StatusText.Text = "Mod download failed: " + ex.Message;
                await SendStatusUpdateAsync(
    "Mod download failed: " + ex.Message);

                System.Diagnostics.Debug.WriteLine(
                    $"BlockSync staging failed: {ex}");
            }
        }

        private async Task SendStatusUpdateAsync(string message)
        {
            try
            {
                await tcpBridgeService.SendMessageAsync(new
                {
                    type = "status_update",
                    message = message
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Could not send status update: {ex.Message}");
            }
        }

        private async Task SendDownloadProgressAsync(
    SyncDownloadProgress progress)
        {
            try
            {
                await tcpBridgeService.SendMessageAsync(new
                {
                    type = "download_progress",
                    fileName = progress.FileName,
                    currentFile = progress.CurrentFile,
                    totalFiles = progress.TotalFiles,
                    bytesReceived = progress.BytesReceived,
                    totalBytes = progress.TotalBytes
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Could not send download progress: {ex.Message}");
            }
        }

        private async Task SendSyncRequiredAsync(
            SyncComparisonResult comparison)
        {
            var missing = comparison.Files
                .Where(x => x.Status == SyncFileStatus.Missing)
                .Select(x => new
                {
                    fileName = x.FileName,
                    title = x.Title
                })
                .ToList();

            var modified = comparison.Files
                .Where(x => x.Status == SyncFileStatus.Modified)
                .Select(x => new
                {
                    fileName = x.FileName,
                    title = x.Title
                })
                .ToList();

            var extra = comparison.Files
                .Where(x => x.Status == SyncFileStatus.Extra)
                .Select(x => new
                {
                    fileName = x.FileName,
                    title = x.Title
                })
                .ToList();

            await tcpBridgeService.SendMessageAsync(new
            {
                type = "sync_required",
                serverName = comparison.ServerName,
                minecraftVersion = comparison.MinecraftVersion,
                missing,
                modified,
                extra,
                missingCount = comparison.MissingCount,
                modifiedCount = comparison.ModifiedCount,
                extraCount = comparison.ExtraCount
            });
        }



    }
}
