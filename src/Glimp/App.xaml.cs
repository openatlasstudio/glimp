using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Glimp;

public partial class App : Application
{
    public static Settings Settings { get; private set; } = new();
    public static HotkeyHook Hook { get; private set; } = null!;

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal, _captureSignal;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log(ex.ExceptionObject as Exception);

        // Eén exemplaar per gebruikerssessie (Local\ = per sessie, dus ook goed op RDS).
        _mutex = new Mutex(true, @"Local\" + AppInfo.Name + "-instance", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + AppInfo.Name + "-show");
        _captureSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + AppInfo.Name + "-capture");
        bool captureArg = e.Args.Any(a => a.Equals("--capture", StringComparison.OrdinalIgnoreCase));
        if (!first)
        {
            // Tweede start: "Glimp.exe --capture" start een schermafbeelding in het draaiende exemplaar,
            // anders gaan de instellingen open (handig vanuit het Startmenu).
            (captureArg ? _captureSignal : _showSignal).Set();
            Shutdown();
            return;
        }

        Settings = Settings.Load();
        L.Apply(Settings.Language);
        bool autostart = e.Args.Any(a => a.Equals("--autostart", StringComparison.OrdinalIgnoreCase)) || Autostart.StartedByStartupTask();
        if (autostart && !Settings.StartWithWindows && !Autostart.IsPackaged) { Shutdown(); return; }

        Hook = new HotkeyHook(Dispatcher);
        Hook.Start();
        ApplyHotkeys();

        _tray = new TrayIcon(this);

        var listener = new Thread(() =>
        {
            var handles = new WaitHandle[] { _showSignal, _captureSignal };
            while (true)
            {
                int i = WaitHandle.WaitAny(handles);
                if (i == 0) Dispatcher.BeginInvoke(ShowSettings);
                else Dispatcher.BeginInvoke(() => CaptureSession.Start(CaptureKind.Region, Settings));
            }
        }) { IsBackground = true, Name = "Glimp signal-listener" };
        listener.Start();

        Autostart.Sync(Settings.StartWithWindows);

        if (captureArg) CaptureSession.Start(CaptureKind.Region, Settings);
        else if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase))) ShowSettings();
        else if (!Settings.WelcomeDone) WelcomeWindow.ShowOnce(this); // eerste start: sneltoets kiezen, testen, uitleg
        else if (!autostart)
            Toast.Show(Settings.HotkeyRegion.IsEmpty
                ? L.F("toast.readyTray", AppInfo.DisplayName)
                : L.F("toast.ready", AppInfo.DisplayName, Settings.HotkeyRegion), true);
    }

    public void ApplyHotkeys()
    {
        var map = new Dictionary<Hotkey, Action>();
        void Bind(Hotkey hk, CaptureKind kind) { if (!hk.IsEmpty && !map.ContainsKey(hk)) map[hk] = () => CaptureSession.Start(kind, Settings); }
        Bind(Settings.HotkeyRegion, CaptureKind.Region);
        Bind(Settings.HotkeyFullscreen, CaptureKind.Fullscreen);
        Bind(Settings.HotkeyRepeatLast, CaptureKind.RepeatLast);
        Bind(Settings.HotkeyOcr, CaptureKind.Ocr);
        if (!Settings.HotkeyDelayed.IsEmpty && !map.ContainsKey(Settings.HotkeyDelayed))
            map[Settings.HotkeyDelayed] = () => CaptureSession.StartDelayed(Settings);
        Hook.SetBindings(map);
        Hook.ScreenshotKeyAction = Settings.KeyboardScreenshotKey ? () => CaptureSession.Start(CaptureKind.Region, Settings) : null;
        _tray?.RefreshTexts();
    }

    public void ShowSettings()
    {
        if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>Andere taal gekozen: teksten wisselen; het instellingenvenster opnieuw opbouwen (code-teksten).</summary>
    public void ApplyLanguage()
    {
        L.Apply(Settings.Language);
        _tray?.RefreshTexts();
        if (_settingsWindow != null)
        {
            var old = _settingsWindow;
            double left = old.Left, top = old.Top;
            _settingsWindow = null;
            old.Close();
            _settingsWindow = new SettingsWindow(this) { WindowStartupLocation = WindowStartupLocation.Manual, Left = left, Top = top };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }
    }

    public void Quit()
    {
        Countdown.Cancel();
        CaptureSession.Current?.Close();
        Settings.Save();
        _tray?.Dispose();
        Hook?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }

    public static void Log(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(Settings.UserDir);
            File.AppendAllText(Path.Combine(Settings.UserDir, "fouten.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
