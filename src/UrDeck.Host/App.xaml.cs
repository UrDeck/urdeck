// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Patrick Bigler

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using UrDeck.Engine.Config;
using UrDeck.Engine.Data;
using UrDeck.Engine.Diagnostics;
using UrDeck.Engine.Display;
using UrDeck.Engine.Startup;
using UrDeck.Engine.Updates;

namespace UrDeck.Host;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Disposed when the main window closes, the shutdown hook.")]
public partial class App : Application
{
    private HostContext? _host;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private Editor.EditorWindow? _settings;
    private SettingsSoak? _soak;
    private DispatcherQueueTimer? _memTimer;
    private readonly RunKeyAutostart _autostart = new();
    private UpdateService? _updates;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => UrDeckLog.Error("Unhandled UI exception", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Opt-in diagnostics: URDECK_MEMLOG=1 logs process/GC memory 10 s after startup.
        if (Environment.GetEnvironmentVariable("URDECK_MEMLOG") == "1")
        {
            _memTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _memTimer.Interval = TimeSpan.FromSeconds(10);
            _memTimer.IsRepeating = false;
            _memTimer.Tick += (_, _) =>
            {
                using var proc = System.Diagnostics.Process.GetCurrentProcess();
                UrDeckLog.Info($"MEM ws={proc.WorkingSet64 / 1048576.0:0.#}MB private={proc.PrivateMemorySize64 / 1048576.0:0.#}MB " +
                              $"gcHeap={GC.GetTotalMemory(false) / 1048576.0:0.#}MB gcCommitted={GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576.0:0.#}MB");
            };
            _memTimer.Start();
        }

        // --demo: the providers that carry a sample run as it, from now on; the configuration is never written.
        bool demo = Array.IndexOf(Environment.GetCommandLineArgs(), "--demo") >= 0;
        _host = new HostContext(
            Program.Data,
            saveConfiguration: !demo,
            demo: demo ? new SampleClock(() => DateTime.Now, DateTime.Now) : null);
        _window = new MainWindow(_host.Config, _host.Plugins, _host.Themes, _host.Shaders, _host.Data, _host.RememberDisplay)
        {
            AutostartOn = () => _autostart.State == AutostartState.On,
            SetAutostart = on =>
            {
                if ((_autostart.State == AutostartState.On) != on)
                    ToggleAutostart();
            },
        };
        _host.Plugins.Launcher.ProviderSettingsHandler = OpenProviderSettings;
        _window.Closed += (_, _) =>
        {
            // Quitting closes Settings too: it holds the host, which is disposed next.
            _settings?.Close();
            // An update that is ready but was not chosen is applied once this process has exited, without a restart.
            _updates?.ApplyOnQuit();
            _updates?.Dispose();
            _updates = null;
            _tray?.Dispose();
            _tray = null;
            _host.Dispose();
            _host = null;
        };
        // AppContext.BaseDirectory below is the application folder: the icon ships with the executable.
        // The tray icon is the way to close the app: the window never takes focus and has no taskbar button.
        var window = _window;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        // Opening a window is queued, not done inside the tray's window procedure or the menu's message loop.
        void OpenSettingsLater() => dispatcher.TryEnqueue(() => OpenSettings());
        _tray = new TrayIcon(
            (TrayMenuEntry[])[
                new TrayMenuEntry(
                    "Restart to update",
                    RestartToUpdate,
                    IsShown: () => _updates?.ReadyVersion is not null,
                    GetLabel: () => $"Restart to update to {_updates?.ReadyVersion}"),
                new TrayMenuEntry("Settings", OpenSettingsLater),
                new TrayMenuEntry("Open data folder", OpenDataFolder),
                new TrayMenuEntry("Start with Windows", ToggleAutostart, () => _autostart.State == AutostartState.On),
                new TrayMenuEntry("Quit", window.Close),
            ],
            Path.Combine(AppContext.BaseDirectory, "urdeck.ico"));
        _tray.Selected += OpenSettingsLater;

        StartUpdates();

        // --quit sets an event; closing the window on the UI thread is what the tray's Quit does.
        Program.Instance?.ListenForQuit(() =>
        {
            UrDeckLog.Info("--quit received; closing");
            dispatcher.TryEnqueue(window.Close);
        });

        // The window is not shown here: placement shows it once its display is connected, and hides it while it is not.
        window.PlacementChanged += (state, display) => _tray?.SetTooltip(
            state == PlacementState.Absent ? $"UrDeck: waiting for {display ?? "a display"}" : "UrDeck");
        window.Start();

        // First run (data-folder, "First Run"): the deck shows the sample page; the editor opens with the welcome.
        if (_host.Config.CreatedOnFirstRun)
            dispatcher.TryEnqueue(() => OpenSettings(welcome: true));

        // Opt-in measurement: URDECK_SETTINGS_SOAK=1 opens and closes the settings window 20 times and logs memory;
        // =hold opens it once, five seconds after start, and leaves it open.
        string? soak = Environment.GetEnvironmentVariable("URDECK_SETTINGS_SOAK");
        if (soak is "1" or "hold")
        {
            _soak = new SettingsSoak(dispatcher, () => OpenSettings(), () => _settings?.Close(), cycles: soak == "1" ? 20 : 0);
            _soak.Start();
        }
    }

    // Only a copy the installer installed checks for updates; a build output or a plain publish makes no request.
    private void StartUpdates()
    {
        var backend = VelopackUpdateBackend.TryCreate(Program.Version);
        if (backend is null)
        {
            UrDeckLog.Info("Updates: not an installed copy; no update check");
            return;
        }

        // Asked at every tick, so a configuration reload takes effect without a restart.
        _updates = new UpdateService(backend, () => UpdatesSetting.IsEnabled(_host?.Config.Config.Updates));
        _updates.Start();
    }

    private void RestartToUpdate() => _updates?.ApplyAndRestart();

    /// <summary>Opens the settings window, or brings the open one forward: there is at most one.</summary>
    private void OpenSettings(bool welcome = false)
    {
        if (_window is null)
            return;
        if (_settings is not null)
        {
            _settings.BringForward();
            return;
        }

        var settings = new Editor.EditorWindow(_window, Path.Combine(AppContext.BaseDirectory, "urdeck.ico"));
        // Detached when it runs: the window holds its handlers from native code, and this one leads back to the window.
        Windows.Foundation.TypedEventHandler<object, WindowEventArgs>? closed = null;
        closed = (_, _) =>
        {
            settings.Closed -= closed;
            if (ReferenceEquals(_settings, settings))
                _settings = null;
        };
        settings.Closed += closed;
        _settings = settings;
        settings.Open();
        if (welcome)
            settings.ShowWelcome();
    }

    /// <summary>
    /// A widget's tap on <c>urdeck://settings/providers/&lt;id&gt;</c>: the editor (opened if it is closed, brought forward if not)
    /// on that provider in the Providers section.
    /// </summary>
    private bool OpenProviderSettings(string providerId)
    {
        OpenSettings();
        if (_settings is null)
            return false;
        _settings.ShowProviders(providerId);
        return true;
    }

    /// <summary>Shows the data folder in File Explorer, creating it first if it is missing; a failure is logged.</summary>
    private void OpenDataFolder()
    {
        string root = Program.Data.Root;
        try
        {
            Directory.CreateDirectory(root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{root}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            UrDeckLog.Warn($"Could not open the data folder {root}: {ex.Message}");
        }
    }

    private void ToggleAutostart()
    {
        var before = _autostart.State;
        string? replaced = before == AutostartState.AnotherCopy ? _autostart.RegisteredExecutable : null;
        if (before == AutostartState.On)
            _autostart.SwitchOff();
        else
            _autostart.SwitchOn();

        UrDeckLog.Info($"Start with Windows: {before} -> {_autostart.State}" + (replaced is null ? "" : $" (replaced {replaced})"));
    }
}
