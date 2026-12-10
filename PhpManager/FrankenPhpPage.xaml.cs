using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PhpManager;

public partial class FrankenPhpPage : UserControl
{
    private FrankenPhpServiceRecord? _editingRecord;

    public FrankenPhpPage()
    {
        InitializeComponent();
        _presets = FrankenPresets.For(Environment.ProcessorCount);
        PresetCombo.ItemsSource = _presets.Select(p => p.Name).ToList();
        PresetCombo.SelectedIndex = 0;
        PresetCombo.SelectionChanged += (_, _) => PresetDescText.Text = SelectedPreset()?.Description ?? "";
        PresetDescText.Text = SelectedPreset()?.Description ?? "";
        Loaded += async (_, _) =>
        {
            RefreshAll();
            await LoadBuildsAsync();
        };
    }

    private readonly List<FrankenPresets.Preset> _presets;

    private FrankenPresets.Preset? SelectedPreset() =>
        PresetCombo.SelectedIndex >= 0 && PresetCombo.SelectedIndex < _presets.Count ? _presets[PresetCombo.SelectedIndex] : null;

    private void ApplyPreset_Click(object sender, RoutedEventArgs e)
    {
        var preset = SelectedPreset();
        if (preset == null)
            return;

        WorkersBox.Text = preset.Workers.ToString();
        MaxRequestsBox.Text = preset.MaxRequests.ToString();
        DevModeCheck.IsChecked = preset.DevMode;
        StatusBar.SetStatus($"Preset '{preset.Name}' filled into the form ({preset.Workers} worker(s), max requests {preset.MaxRequests}). Click Save Service to apply.");
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        var record = ServicesGrid.SelectedItem as FrankenPhpServiceRecord;
        if (record == null)
        {
            StatusBar.SetStatus("Select a service to restart.");
            return;
        }

        SetButtonsEnabled(false);
        StatusBar.SetStatus($"Restarting '{record.ServiceName}'...", true);
        try
        {
            var progress = new Progress<string>(msg => Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true)));
            if (PhpService.IsServiceRunning(record.ServiceName))
                await PhpService.StopFrankenPhpServiceAsync(record, progress);
            await PhpService.StartFrankenPhpServiceAsync(record, progress);
            StatusBar.SetStatus($"Service '{record.ServiceName}' restarted.");
            LoadServices();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private void ViewLog_Click(object sender, RoutedEventArgs e)
    {
        var record = ServicesGrid.SelectedItem as FrankenPhpServiceRecord;
        if (record == null)
        {
            StatusBar.SetStatus("Select a service to view its log.");
            return;
        }

        var window = new TextViewerWindow($"Log: {record.ServiceName}", () => FeatureService.ReadServiceLog(record.ServiceName))
        {
            Owner = Window.GetWindow(this)
        };
        window.Show();
    }

    private void ShowPhpUsed()
    {
        var active = PhpService.GetActiveVersion();
        PhpUsedText.Text = string.IsNullOrEmpty(active)
            ? "No active PHP version. A service uses the php.ini of the PHP that is active when it is saved."
            : $"A service uses the php.ini of the PHP that was active when it was saved. Active now: {active} ({PhpService.IniPathFor(active)}). " +
              "After switching versions or changing php.ini, restart the service (re-save it to point it at a different PHP).";
    }

    private void RefreshAll()
    {
        ShowPhpUsed();
        LoadStatus();
        CheckServy();
        LoadServices();
        ClearForm();
    }

    private void CheckServy()
    {
        if (!PhpService.IsServyInstalled())
        {
            var result = MessageBox.Show(
                "servy-cli is required for FrankenPHP service management.\n\nInstall it now?",
                "servy-cli Not Found",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                SetButtonsEnabled(false);
                StatusBar.SetStatus("Installing servy-cli...", true);
                try
                {
                    PhpService.InstallServyAsync(new Progress<string>(msg =>
                        Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true)))).Wait();
                    StatusBar.SetStatus("servy-cli installed. You may need to restart the application.");
                }
                catch (Exception ex)
                {
                    StatusBar.SetStatus($"Failed to install servy-cli: {ex.Message}");
                }
                finally
                {
                    SetButtonsEnabled(true);
                }
            }
            else
            {
                StatusBar.SetStatus("servy-cli is required. Service management will not work without it.");
            }
        }
    }

    private void LoadStatus()
    {
        var installed = PhpService.IsFrankenPhpInstalled();
        var version = PhpService.GetFrankenPhpVersion();
        FrankenPhpStatus.Text = installed
            ? $"Installed at {PhpService.FrankenPhpPath}\nVersion: {version}"
            : "Not installed. Click 'Install / Update Runtime' to download.";
    }

    private void LoadServices()
    {
        FrankenPhpDatabase.Initialize();
        var services = FrankenPhpDatabase.GetAll();
        foreach (var svc in services)
            svc.IsRunning = PhpService.IsServiceRunning(svc.ServiceName);

        ServicesGrid.ItemsSource = null;
        ServicesGrid.ItemsSource = services;
    }

    private void ClearForm()
    {
        _editingRecord = null;
        FormTitle.Text = "New Service";
        ServiceNameBox.Text = "";
        DisplayNameBox.Text = "";
        AppPathBox.Text = "";
        PortBox.Text = "8001";
        AdminPortBox.Text = "2020";
        WorkersBox.Text = "2";
        MaxRequestsBox.Text = "250";
        HealthPathBox.Text = "/up";
        FirewallRuleNameBox.Text = "";
        DevModeCheck.IsChecked = false;
        DeleteBtn.Visibility = Visibility.Collapsed;
    }

    private void LoadForm(FrankenPhpServiceRecord record)
    {
        _editingRecord = record;
        FormTitle.Text = $"Editing: {record.ServiceName}";
        ServiceNameBox.Text = record.ServiceName;
        DisplayNameBox.Text = record.DisplayName;
        AppPathBox.Text = record.AppPath;
        PortBox.Text = record.Port.ToString();
        AdminPortBox.Text = record.AdminPort.ToString();
        WorkersBox.Text = record.Workers.ToString();
        MaxRequestsBox.Text = record.MaxRequests.ToString();
        HealthPathBox.Text = record.HealthPath;
        FirewallRuleNameBox.Text = record.FirewallRuleName;
        DevModeCheck.IsChecked = record.IsDevelopment;
        DeleteBtn.Visibility = Visibility.Visible;
    }

    private FrankenPhpServiceRecord FormToRecord()
    {
        return new FrankenPhpServiceRecord
        {
            Id = _editingRecord?.Id ?? 0,
            ServiceName = ServiceNameBox.Text.Trim(),
            DisplayName = DisplayNameBox.Text.Trim(),
            Description = "",
            AppPath = AppPathBox.Text.Trim(),
            Port = int.TryParse(PortBox.Text, out var p) ? p : 8001,
            AdminPort = int.TryParse(AdminPortBox.Text, out var ap) ? ap : 2020,
            Workers = int.TryParse(WorkersBox.Text, out var w) ? w : 2,
            MaxRequests = int.TryParse(MaxRequestsBox.Text, out var mr) ? mr : 250,
            HealthPath = HealthPathBox.Text.Trim(),
            FirewallRuleName = FirewallRuleNameBox.Text.Trim(),
            IsDevelopment = DevModeCheck.IsChecked == true
        };
    }

    private void ServicesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ServicesGrid.SelectedItem is FrankenPhpServiceRecord record)
            LoadForm(record);
    }

    private void BrowseAppPath_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Laravel Application Directory",
            Multiselect = false
        };
        if (dialog.ShowDialog() == true)
            AppPathBox.Text = dialog.FolderName;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var record = FormToRecord();

        if (string.IsNullOrEmpty(record.ServiceName))
        {
            StatusBar.SetStatus("Service name is required.");
            return;
        }
        if (string.IsNullOrEmpty(record.AppPath))
        {
            StatusBar.SetStatus("Application path is required.");
            return;
        }
        if (!File.Exists(Path.Combine(record.AppPath, "artisan")))
        {
            StatusBar.SetStatus("Laravel artisan not found at the specified path.");
            return;
        }

        SetButtonsEnabled(false);
        StatusBar.SetStatus($"Saving service '{record.ServiceName}'...", true);
        try
        {
            await PhpService.InstallFrankenPhpServiceAsync(record, new Progress<string>(msg =>
                Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            StatusBar.SetStatus($"Service '{record.ServiceName}' saved successfully.");
            LoadServices();
            ClearForm();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        ClearForm();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_editingRecord == null) return;

        var result = MessageBox.Show(
            $"Delete service '{_editingRecord.ServiceName}'?\nThis will uninstall the Windows service.",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        SetButtonsEnabled(false);
        StatusBar.SetStatus($"Deleting service '{_editingRecord.ServiceName}'...", true);
        try
        {
            await PhpService.RemoveFrankenPhpServiceAsync(_editingRecord, new Progress<string>(msg =>
                Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            StatusBar.SetStatus($"Service '{_editingRecord.ServiceName}' deleted.");
            LoadServices();
            ClearForm();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        var record = ServicesGrid.SelectedItem as FrankenPhpServiceRecord;
        if (record == null)
        {
            StatusBar.SetStatus("Select a service to start.");
            return;
        }

        SetButtonsEnabled(false);
        StatusBar.SetStatus($"Starting '{record.ServiceName}'...", true);
        try
        {
            await PhpService.StartFrankenPhpServiceAsync(record, new Progress<string>(msg =>
                Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            StatusBar.SetStatus($"Service '{record.ServiceName}' started.");
            LoadServices();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        var record = ServicesGrid.SelectedItem as FrankenPhpServiceRecord;
        if (record == null)
        {
            StatusBar.SetStatus("Select a service to stop.");
            return;
        }

        SetButtonsEnabled(false);
        StatusBar.SetStatus($"Stopping '{record.ServiceName}'...", true);
        try
        {
            await PhpService.StopFrankenPhpServiceAsync(record, new Progress<string>(msg =>
                Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            StatusBar.SetStatus($"Service '{record.ServiceName}' stopped.");
            LoadServices();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshAll();
    }

    // --- FrankenPHP per PHP version ---------------------------------------------------------------

    private List<FrankenBuild> _builds = [];
    private bool _loadingBuilds;

    private async Task LoadBuildsAsync()
    {
        _loadingBuilds = true;
        RefreshBuildsBtn.IsEnabled = false;
        BuildInfoText.Text = "Loading the available builds...";
        try
        {
            _builds = await FrankenPhpBuilds.FetchAsync();
            var installed = FrankenPhpInstall.ReadInstalled(PhpService.FrankenPhpPath);
            var minors = FrankenReleaseCatalog.PhpMinors(_builds);

            PhpMinorCombo.ItemsSource = minors;
            // open on the PHP line that is installed now, else the newest
            var installedMinor = installed.Php == null ? null : string.Join('.', installed.Php.Split('.').Take(2));
            PhpMinorCombo.SelectedItem = installedMinor != null && minors.Contains(installedMinor) ? installedMinor : minors.FirstOrDefault();

            BuildInfoText.Text = _builds.Count == 0
                ? "No FrankenPHP builds have been published yet. They are built by the \"Build FrankenPHP per PHP version\" workflow."
                : DescribeInstalled(installed);
        }
        catch (Exception ex)
        {
            PhpMinorCombo.ItemsSource = null;
            BuildCombo.ItemsSource = null;
            BuildInfoText.Text = $"Could not load the builds: {ex.Message}";
        }
        finally
        {
            _loadingBuilds = false;
            RefreshBuildsBtn.IsEnabled = true;
            UpdateInstallBuildButton();
        }
    }

    private static string DescribeInstalled((string? Frankenphp, string? Php) installed) =>
        installed.Frankenphp == null && installed.Php == null
            ? "No FrankenPHP is installed yet."
            : $"Installed now: FrankenPHP {installed.Frankenphp ?? "?"} with PHP {installed.Php ?? "?"}.";

    private void PhpMinorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PhpMinorCombo.SelectedItem is not string minor)
        {
            BuildCombo.ItemsSource = null;
            return;
        }

        var forMinor = FrankenReleaseCatalog.ForMinor(_builds, minor);
        BuildCombo.ItemsSource = forMinor;
        BuildCombo.SelectedIndex = forMinor.Count > 0 ? 0 : -1;
        UpdateInstallBuildButton();
    }

    private void BuildCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateInstallBuildButton();

    private void UpdateInstallBuildButton()
    {
        if (BuildCombo.SelectedItem is not FrankenBuild build)
        {
            InstallBuildBtn.IsEnabled = false;
            InstallBuildBtn.Content = "Install This Build";
            return;
        }

        var installed = FrankenPhpInstall.ReadInstalled(PhpService.FrankenPhpPath);
        var already = FrankenReleaseCatalog.IsInstalled(build, installed.Frankenphp, installed.Php);
        InstallBuildBtn.Content = already ? "Reinstall This Build" : "Install This Build";
        InstallBuildBtn.IsEnabled = !_loadingBuilds;
    }

    private async void RefreshBuilds_Click(object sender, RoutedEventArgs e) => await LoadBuildsAsync();

    private async void InstallBuild_Click(object sender, RoutedEventArgs e)
    {
        if (BuildCombo.SelectedItem is not FrankenBuild build)
            return;

        var installed = FrankenPhpInstall.ReadInstalled(PhpService.FrankenPhpPath);
        if (installed.Frankenphp != null || installed.Php != null)
        {
            var answer = MessageBox.Show(
                $"Replace FrankenPHP {installed.Frankenphp ?? "?"} (PHP {installed.Php ?? "?"}) with FrankenPHP {build.Frankenphp} (PHP {build.Php})?" +
                $"{Environment.NewLine}{Environment.NewLine}Only one FrankenPHP is kept. Services, Servy and php.ini are preserved.",
                "Replace FrankenPHP", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;
        }

        SetButtonsEnabled(false);
        InstallBuildBtn.IsEnabled = false;
        RefreshBuildsBtn.IsEnabled = false;
        StatusBar.SetStatus($"Installing FrankenPHP {build.Frankenphp} for PHP {build.Php}...", true);
        try
        {
            var message = await FrankenPhpBuilds.InstallAsync(build,
                new Progress<string>(msg => Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            LoadStatus();
            BuildInfoText.Text = DescribeInstalled(FrankenPhpInstall.ReadInstalled(PhpService.FrankenPhpPath));
            StatusBar.SetStatus(message);
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
            RefreshBuildsBtn.IsEnabled = true;
            UpdateInstallBuildButton();
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        SetButtonsEnabled(false);
        StatusBar.SetStatus("Installing FrankenPHP...", true);
        try
        {
            await PhpService.InstallFrankenPhpAsync(progress: new Progress<string>(msg =>
                Dispatcher.Invoke(() => StatusBar.SetStatus(msg, true))));
            StatusBar.SetStatus("FrankenPHP installed successfully.");
            LoadStatus();
        }
        catch (Exception ex)
        {
            StatusBar.SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetButtonsEnabled(true);
        }
    }

    private void SetPath_Click(object sender, RoutedEventArgs e)
    {
        if (PhpService.IsRunningAsAdmin())
        {
            PhpService.UpdateFrankenPhpSystemPath();
            StatusBar.SetStatus("FrankenPHP added to system PATH.");
        }
        else
        {
            var success = PhpService.RunElevated("--set-frankenphp-path");
            StatusBar.SetStatus(success ? "FrankenPHP added to system PATH." : "System PATH update cancelled (admin required).");
        }
    }

    private void SetButtonsEnabled(bool enabled)
    {
        InstallBtn.IsEnabled = enabled;
        SetPathBtn.IsEnabled = enabled;
        SaveBtn.IsEnabled = enabled;
        DeleteBtn.IsEnabled = enabled;
        StartBtn.IsEnabled = enabled;
        StopBtn.IsEnabled = enabled;
        RestartBtn.IsEnabled = enabled;
        RefreshBtn.IsEnabled = enabled;
    }
}
