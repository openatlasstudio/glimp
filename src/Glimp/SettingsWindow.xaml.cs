using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glimp;

public partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly Settings _s = App.Settings;
    private bool _loading = true;
    private Button? _recording;
    private Func<Hotkey>? _recordingGet;

    private readonly (string label, Func<Hotkey> get, Action<Hotkey> set)[] _hotkeys;

    public SettingsWindow(App app)
    {
        _app = app;
        InitializeComponent();

        var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/glimp.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        HeaderIcon.Source = decoder.Frames.OrderBy(f => f.PixelWidth).Last();
        Icon = decoder.Frames.FirstOrDefault(f => f.PixelWidth == 32) ?? decoder.Frames[0];

        _hotkeys = new (string, Func<Hotkey>, Action<Hotkey>)[]
        {
            (L.T("hk.region"), () => _s.HotkeyRegion, h => _s.HotkeyRegion = h),
            (L.T("hk.full"), () => _s.HotkeyFullscreen, h => _s.HotkeyFullscreen = h),
            (L.T("hk.repeat"), () => _s.HotkeyRepeatLast, h => _s.HotkeyRepeatLast = h),
            (L.T("hk.delayed"), () => _s.HotkeyDelayed, h => _s.HotkeyDelayed = h),
            (L.T("hk.ocr"), () => _s.HotkeyOcr, h => _s.HotkeyOcr = h),
        };
        BuildHotkeyRows();

        FolderBox.Text = _s.SaveFolder;
        PatternBox.Text = _s.EffectiveFileNamePattern;
        (_s.Format == "jpg" ? FmtJpg : _s.Format == "bmp" ? FmtBmp : FmtPng).IsChecked = true;
        RememberFolder.IsChecked = _s.RememberLastFolder;
        QuickSave.IsChecked = _s.QuickSave;
        StartWithWindows.IsChecked = _s.StartWithWindows;
        DetectWindows.IsChecked = _s.DetectWindows;
        ShowNotifications.IsChecked = _s.ShowNotifications;
        KeyboardScreenshotKey.IsChecked = _s.KeyboardScreenshotKey;
        (_s.DelaySeconds >= 10 ? Delay10 : _s.DelaySeconds >= 5 ? Delay5 : Delay3).IsChecked = true;
        (_s.Language switch { "nl" => LangNl, "en" => LangEn, "de" => LangDe, _ => LangAuto }).IsChecked = true;
        BuildHelp();
        UpdateFolderPlaceholder();
        UpdatePatternPreview();

        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionRun.Text = L.F("set.version", v?.ToString(3) ?? "");
        FolderLink.ToolTip = Settings.UserDir;
        _loading = false;

        // Nooit hoger dan het scherm (laptops, RDS-sessies met lage resolutie): dan scrollt de inhoud.
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        SourceInitialized += (_, _) => FitToMonitor();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FitToMonitor, System.Windows.Threading.DispatcherPriority.Loaded);

        Deactivated += (_, _) => CancelRecording();
        Closed += (_, _) => { App.Hook.CancelRecord(); App.Hook.Suspended = false; _s.Save(); };
    }

    /// <summary>Maximale hoogte = werkgebied van de monitor waar het venster staat (niet alleen het hoofdscherm).</summary>
    private void FitToMonitor()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var wa = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        double top = wa.Top / dpi.DpiScaleY, height = wa.Height / dpi.DpiScaleY;
        MaxHeight = Math.Max(300, height - 40);
        if (Top + Math.Min(ActualHeight, MaxHeight) > top + height || Top < top)
            Top = top + Math.Max(0, (height - Math.Min(ActualHeight, MaxHeight)) / 2);
    }

    private void OpenUserFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Settings.UserDir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Settings.UserDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { App.Log(ex); }
    }

    // ---------------------------------------------------------------- sneltoetsen

    private void BuildHotkeyRows()
    {
        for (int i = 0; i < _hotkeys.Length; i++)
        {
            var (label, get, set) = _hotkeys[i];
            int row = i * 2;
            HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tb = new TextBlock { Text = label, Style = (Style)FindResource("RowLabel") };
            var btn = new Button { Style = (Style)FindResource("HotkeyButton"), Margin = new Thickness(0, 5, 0, 5), ToolTip = L.T("set.hkTip") };
            var clear = new Button { Content = "✕", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(4, 5, 0, 5), ToolTip = L.T("set.hkClear") };
            _clearButtons[btn] = clear;
            SetKeycaps(btn, get());
            Grid.SetRow(tb, row); Grid.SetRow(btn, row); Grid.SetRow(clear, row);
            Grid.SetColumn(btn, 1); Grid.SetColumn(clear, 2);

            btn.Click += (_, _) => StartRecording(btn, get, set);
            clear.Click += (_, _) => { CancelRecording(); set(Hotkey.None); SetKeycaps(btn, Hotkey.None); Changed(); };

            HotkeyGrid.Children.Add(tb);
            HotkeyGrid.Children.Add(btn);
            HotkeyGrid.Children.Add(clear);

            if (i < _hotkeys.Length - 1)
            {
                var line = new System.Windows.Shapes.Rectangle { Style = (Style)FindResource("RowDivider") };
                Grid.SetRow(line, row + 1); Grid.SetColumnSpan(line, 3);
                HotkeyGrid.Children.Add(line);
            }
        }
    }

    private readonly System.Collections.Generic.Dictionary<Button, Button> _clearButtons = new();

    /// <summary>Toont een sneltoets als losse toetsjes: [Ctrl] [Shift] [S]. Het ✕ alleen als er iets te wissen valt.</summary>
    private void SetKeycaps(Button btn, Hotkey hk)
    {
        if (_clearButtons.TryGetValue(btn, out var clear)) clear.Visibility = hk.IsEmpty ? Visibility.Hidden : Visibility.Visible;
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        if (hk.IsEmpty)
        {
            panel.Children.Add(new TextBlock { Text = L.T("set.notSet"), Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA8)), Margin = new Thickness(4, 1, 0, 1) });
        }
        else
        {
            foreach (var part in hk.ToString().Split(new[] { " + " }, StringSplitOptions.None))
            {
                panel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xCD, 0xD1, 0xD6)),
                    BorderThickness = new Thickness(1, 1, 1, 2),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(7, 1, 7, 1),
                    Margin = new Thickness(0, 0, 4, 0),
                    Child = new TextBlock { Text = part, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x28)) },
                });
            }
        }
        btn.Content = panel;
    }

    private void StartRecording(Button btn, Func<Hotkey> get, Action<Hotkey> set)
    {
        if (_recording != null) return;
        _recording = btn;
        _recordingGet = get;
        btn.Content = new TextBlock { Text = L.T("set.press"), Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(4, 1, 0, 1) };
        btn.BorderBrush = (Brush)FindResource("Accent");
        App.Hook.Suspended = true;
        App.Hook.Record(hk =>
        {
            if (_recording != btn) return; // intussen geannuleerd
            _recording = null;
            App.Hook.Suspended = false;
            btn.ClearValue(Button.BorderBrushProperty);
            if (hk != null) { set(hk); Changed(); }
            SetKeycaps(btn, get());
        });
    }

    /// <summary>Stopt een lopende opname (✕ geklikt of venster verlaten), zodat de volgende toets elders niet wordt ingeslikt.</summary>
    private void CancelRecording()
    {
        var btn = _recording;
        if (btn == null) return;
        _recording = null;
        App.Hook.CancelRecord();
        App.Hook.Suspended = false;
        btn.ClearValue(Button.BorderBrushProperty);
        if (_recordingGet != null) SetKeycaps(btn, _recordingGet());
    }

    private void Changed()
    {
        var used = _hotkeys.Select(h => h.get()).Where(h => !h.IsEmpty).ToList();
        var dupes = used.GroupBy(h => h).Where(g => g.Count() > 1).Select(g => g.Key.ToString()).ToList();
        HotkeyWarning.Text = dupes.Count > 0 ? L.F("set.dupes", string.Join(", ", dupes)) : "";
        HotkeyWarning.Visibility = dupes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _app.ApplyHotkeys();
        _s.Save();
    }

    // ---------------------------------------------------------------- opslaan

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderPicker.Pick(this, L.T("set.browseTitle"), _s.EffectiveSaveFolder);
        if (folder != null) FolderBox.Text = folder;
    }

    private void Folder_Changed(object sender, TextChangedEventArgs e)
    {
        UpdateFolderPlaceholder();
        if (_loading) return;
        _s.SaveFolder = FolderBox.Text.Trim();
        _s.LastFolder = "";
        _s.Save();
    }

    private void UpdateFolderPlaceholder() =>
        FolderPlaceholder.Visibility = string.IsNullOrEmpty(FolderBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private void Pattern_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        // Een standaardnaam (in welke taal ook) wordt als "leeg" bewaard, zodat hij de taal blijft volgen.
        _s.FileNamePattern = Settings.IsDefaultPattern(PatternBox.Text) ? "" : PatternBox.Text;
        UpdatePatternPreview();
        _s.Save();
    }

    private void UpdatePatternPreview() =>
        PatternPreview.Text = L.F("set.example", _s.BuildFileName("Outlook"));

    private void Format_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _s.Format = FmtJpg.IsChecked == true ? "jpg" : FmtBmp.IsChecked == true ? "bmp" : "png";
        UpdatePatternPreview();
        _s.Save();
    }

    // ---------------------------------------------------------------- algemeen

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _s.RememberLastFolder = RememberFolder.IsChecked == true;
        _s.QuickSave = QuickSave.IsChecked == true;
        bool autostartChanged = _s.StartWithWindows != (StartWithWindows.IsChecked == true);
        _s.StartWithWindows = StartWithWindows.IsChecked == true;
        _s.DetectWindows = DetectWindows.IsChecked == true;
        _s.ShowNotifications = ShowNotifications.IsChecked == true;
        if (_s.KeyboardScreenshotKey != (KeyboardScreenshotKey.IsChecked == true))
        {
            _s.KeyboardScreenshotKey = KeyboardScreenshotKey.IsChecked == true;
            _app.ApplyHotkeys();
        }
        if (autostartChanged) Autostart.Sync(_s.StartWithWindows, byUser: true);
        _s.Save();
    }

    private void Delay_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _s.DelaySeconds = Delay10.IsChecked == true ? 10 : Delay5.IsChecked == true ? 5 : 3;
        _s.Save();
        _app.ApplyHotkeys(); // ververst ook de tekst in het systeemvakmenu
    }

    private void Language_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var lang = LangNl.IsChecked == true ? "nl" : LangEn.IsChecked == true ? "en" : LangDe.IsChecked == true ? "de" : "auto";
        if (lang == _s.Language) return;
        _s.Language = lang;
        _s.Save();
        Dispatcher.BeginInvoke(_app.ApplyLanguage); // venster wordt opnieuw opgebouwd in de nieuwe taal
    }

    /// <summary>Overzicht "Tijdens het bewerken": toetsen vet, uitleg in de gekozen taal.</summary>
    private void BuildHelp()
    {
        string c = L.T("key.ctrl");
        var lines = new[]
        {
            new[] { ($"{c}+C", "help.copy"), ($"{c}+S", "help.save"), ($"{c}+P", "help.print"), ($"{c}+T", "help.ocr") },
            new[] { ($"{c}+Z", "help.undo"), ($"{c}+Y", "help.redo"), ($"{L.T("key.shift")}+X", "help.privacy"), ("Esc", "help.close") },
            new[] { ("P", "help.pen"), ("L", "help.line"), ("A", "help.arrow"), ("R", "help.rect"), ("E", "help.ellipse"), ("M", "help.marker") },
            new[] { ("T", "help.text"), ("N", "help.number"), ("B", "help.blur"), ("X", "help.redact"), ("G", "help.eraser") },
        };
        var ink = new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x28));
        HelpText.Inlines.Clear();
        foreach (var line in lines)
        {
            for (int i = 0; i < line.Length; i++)
            {
                if (i > 0) HelpText.Inlines.Add(new System.Windows.Documents.Run("  ·  "));
                HelpText.Inlines.Add(new System.Windows.Documents.Run(line[i].Item1) { FontWeight = FontWeights.SemiBold, Foreground = ink });
                HelpText.Inlines.Add(new System.Windows.Documents.Run(" " + L.T(line[i].Item2)));
            }
            HelpText.Inlines.Add(new System.Windows.Documents.LineBreak());
        }
        HelpText.Inlines.Add(new System.Windows.Documents.Run(L.T("help.tail")));
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
